using YhLibrary.Framing;

namespace YhLibrary.Payments.Channels;

public enum FrameDirection
{
    Sent,
    Received,
}

/// <summary>
/// <see cref="Stream"/> 위에서 동작하는 <see cref="IFramedChannel"/> 베이스. Serial / TCP / 인메모리 채널이 상속한다.
/// <list type="bullet">
/// <item>모든 송수신은 하나의 잠금 안에서 실행되므로 카드·QR이 같은 포트를 공유해도 프레임이 섞이지 않는다.</item>
/// <item>대화 중 예외(타임아웃, I/O 오류, 프로토콜 오류 등 종류 불문)가 나면 스트림 상태를 믿을 수 없으므로 채널을 닫고, 다음 호출 때 다시 연다.</item>
/// <item>전송 계층을 열지 못하면 <see cref="ChannelOpenException"/>을 던진다 (요청이 나가지 않았음이 확실).</item>
/// </list>
/// </summary>
public abstract class StreamFramedChannel : IFramedChannel
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly IFrameCodec _codec;
    private Stream? _stream;
    private FramedStreamClient? _frames;
    private int _disposed;

    protected StreamFramedChannel(string name, IFrameCodec codec)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(codec);
        Name = name;
        _codec = codec;
    }

    public string Name { get; }

    public bool IsOpen => _frames is not null && IsTransportConnected;

    /// <summary>송수신한 프레임 페이로드(코덱 적용 전/후 원문 아님)를 관찰한다. 테스트 툴·로깅용.</summary>
    public event Action<FrameDirection, ReadOnlyMemory<byte>>? FrameTraced;

    /// <summary>하위 전송 계층(포트, 소켓)이 아직 연결돼 있는지.</summary>
    protected abstract bool IsTransportConnected { get; }

    protected abstract Task<Stream> OpenTransportAsync(CancellationToken cancellationToken);

    protected abstract ValueTask CloseTransportAsync();

    public async Task OpenAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // 잠금을 기다리는 동안 Dispose됐을 수 있다. 닫힌 채널을 다시 열면 포트가 영영 안 닫힌다.
            ThrowIfDisposed();
            await EnsureOpenCoreAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task CloseAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (Volatile.Read(ref _disposed) != 0) return;
            await ResetCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task<byte[]> ExchangeAsync(ReadOnlyMemory<byte> request, TimeSpan timeout, CancellationToken cancellationToken = default) =>
        ConverseAsync(async (conversation, ct) =>
        {
            await conversation.SendAsync(request, ct).ConfigureAwait(false);
            return await conversation.ReceiveAsync(timeout, ct).ConfigureAwait(false);
        }, cancellationToken);

    public async Task<T> ConverseAsync<T>(
        Func<IFrameConversation, CancellationToken, Task<T>> conversation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        ThrowIfDisposed();

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        var session = new Conversation(this);
        try
        {
            // 잠금을 기다리는 동안 Dispose됐을 수 있다.
            ThrowIfDisposed();
            await EnsureOpenCoreAsync(cancellationToken).ConfigureAwait(false);
            return await conversation(session, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // 대화 도중 어떤 예외든(프로토콜 오류 포함) 스트림에 아직 안 읽은 프레임이 남아 있을 수 있다.
            // 공유 채널의 다음 대화가 이전 주문의 응답을 읽지 않도록 다음 호출에서 새로 연다.
            session.Faulted = true;
            throw;
        }
        finally
        {
            session.Closed = true;
            try
            {
                if (session.Faulted)
                {
                    await ResetCoreAsync().ConfigureAwait(false);
                }
            }
            finally
            {
                _gate.Release();
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            await ResetCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            // _gate는 Dispose하지 않는다: 대기 중이던 호출이 깨어나 _disposed를 보고 Release할 수 있어야 한다.
            // (AvailableWaitHandle을 쓰지 않는 SemaphoreSlim은 비관리 리소스가 없다.)
            _gate.Release();
        }

        GC.SuppressFinalize(this);
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

    private async Task EnsureOpenCoreAsync(CancellationToken cancellationToken)
    {
        if (IsOpen) return;
        await ResetCoreAsync().ConfigureAwait(false);
        Stream stream;
        try
        {
            stream = await OpenTransportAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await ResetCoreAsync().ConfigureAwait(false);
            throw;
        }
        catch (Exception ex)
        {
            // 열기 실패 = 요청이 나가지 않았음이 확실. 호출자가 잠금 안에서 그 사실을 구분할 수 있게 감싼다.
            await ResetCoreAsync().ConfigureAwait(false);
            throw new ChannelOpenException(Name, ex);
        }

        _stream = stream;
        _frames = new FramedStreamClient(stream, _codec);
    }

    /// <summary>최선 노력 정리. 절대 던지지 않으며 항상 필드를 비운다 (분리된 USB 시리얼은 Dispose에서 예외를 던질 수 있다).</summary>
    private async ValueTask ResetCoreAsync()
    {
        _frames = null;
        var stream = _stream;
        _stream = null;
        if (stream is not null)
        {
            try
            {
                await stream.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception)
            {
                // 이미 끊긴 스트림 정리 중 오류(IOException, UnauthorizedAccessException, ObjectDisposedException 등)는 무시.
            }
        }

        try
        {
            await CloseTransportAsync().ConfigureAwait(false);
        }
        catch (Exception)
        {
            // 위와 같음. 전송 계층 필드는 각 CloseTransportAsync가 Dispose 전에 비운다.
        }
    }

    private sealed class Conversation(StreamFramedChannel owner) : IFrameConversation
    {
        public bool Faulted { get; set; }

        public bool Closed { get; set; }

        public async Task SendAsync(ReadOnlyMemory<byte> frame, CancellationToken cancellationToken = default)
        {
            var frames = GetFrames();
            await frames.SendFrameAsync(frame, cancellationToken).ConfigureAwait(false);
            owner.FrameTraced?.Invoke(FrameDirection.Sent, frame);
        }

        public async Task<byte[]> ReceiveAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
        {
            var frames = GetFrames();
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var readTask = frames.ReceiveFrameAsync(linked.Token);
            var timeoutTask = Task.Delay(timeout, linked.Token);

            var completed = await Task.WhenAny(readTask, timeoutTask).ConfigureAwait(false);
            if (completed == readTask)
            {
                await linked.CancelAsync().ConfigureAwait(false);
                var payload = await readTask.ConfigureAwait(false);
                owner.FrameTraced?.Invoke(FrameDirection.Received, payload);
                return payload;
            }

            // 일부 스트림(SerialPort.BaseStream)은 취소 토큰을 무시하므로 읽기를 버리고 채널을 리셋한다.
            await linked.CancelAsync().ConfigureAwait(false);
            _ = readTask.ContinueWith(static t => _ = t.Exception, TaskScheduler.Default);
            Faulted = true;
            cancellationToken.ThrowIfCancellationRequested();
            throw new TimeoutException($"channel '{owner.Name}': no frame within {timeout.TotalMilliseconds:0} ms");
        }

        private FramedStreamClient GetFrames()
        {
            if (Closed) throw new InvalidOperationException("conversation is no longer active");

            // 타임아웃 뒤에도 버려진 읽기가 같은 버퍼에서 돌고 있으므로 더 이상의 송수신은 허용하지 않는다.
            if (Faulted) throw new InvalidOperationException($"channel '{owner.Name}': conversation ended after a receive timeout; the channel will be reset");
            return owner._frames ?? throw new InvalidOperationException($"channel '{owner.Name}' is not open");
        }
    }
}
