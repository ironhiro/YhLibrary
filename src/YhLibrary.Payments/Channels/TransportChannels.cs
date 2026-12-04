using System.Net.Sockets;
using YhLibrary.Framing;
using YhLibrary.Serial;

namespace YhLibrary.Payments.Channels;

/// <summary>RS-232 단말기 채널. <see cref="SerialPortClient"/> 위에 결제사 코덱으로 프레이밍한다.</summary>
public sealed class SerialFramedChannel : StreamFramedChannel
{
    private readonly SerialPortSettings _settings;
    private SerialPortClient? _port;

    public SerialFramedChannel(string name, SerialPortSettings settings, IFrameCodec codec) : base(name, codec)
    {
        ArgumentNullException.ThrowIfNull(settings);

        // 응답 타임아웃은 채널이 직접 관리하므로 포트 자체 ReadTimeout은 무한으로 둔다.
        // (SerialPort ReadTimeout이 짧으면 카드 투입 대기 중에 IOException이 난다.)
        _settings = settings with { ReadTimeout = Timeout.InfiniteTimeSpan };
    }

    protected override bool IsTransportConnected => _port?.IsOpen == true;

    // SerialPort.Open()은 블로킹(BT SPP는 수 초)이므로 호출자(UI) 스레드가 아니라 스레드 풀에서 연다.
    protected override Task<Stream> OpenTransportAsync(CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            var port = new SerialPortClient(_settings);
            try
            {
                port.Open();
                port.DiscardBuffers();
            }
            catch
            {
                port.Dispose();
                throw;
            }

            _port = port;
            return port.Stream;
        }, cancellationToken);

    protected override ValueTask CloseTransportAsync()
    {
        var port = _port;
        _port = null;
        port?.Dispose();
        return ValueTask.CompletedTask;
    }
}

/// <summary>LAN 단말기·VAN 중계기용 TCP 채널.</summary>
public sealed class TcpFramedChannel : StreamFramedChannel
{
    private readonly string _host;
    private readonly int _port;
    private readonly TimeSpan _connectTimeout;
    private TcpClient? _tcp;

    public TcpFramedChannel(string name, string host, int port, IFrameCodec codec, TimeSpan? connectTimeout = null)
        : base(name, codec)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(host);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(port);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, 65535);
        _host = host;
        _port = port;
        _connectTimeout = connectTimeout ?? TimeSpan.FromSeconds(5);
    }

    protected override bool IsTransportConnected => _tcp?.Connected == true;

    protected override async Task<Stream> OpenTransportAsync(CancellationToken cancellationToken)
    {
        _tcp = new TcpClient { NoDelay = true };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_connectTimeout);
        try
        {
            await _tcp.ConnectAsync(_host, _port, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new IOException($"connect to {_host}:{_port} timed out after {_connectTimeout.TotalSeconds:0.#}s");
        }

        return _tcp.GetStream();
    }

    protected override ValueTask CloseTransportAsync()
    {
        var tcp = _tcp;
        _tcp = null;
        tcp?.Dispose();
        return ValueTask.CompletedTask;
    }
}

/// <summary>스트림 팩토리를 받는 범용 채널. 테스트·시뮬레이터·커스텀 전송(USB HID 등)용.</summary>
public sealed class DelegateFramedChannel(
    string name,
    IFrameCodec codec,
    Func<CancellationToken, Task<Stream>> openStream) : StreamFramedChannel(name, codec)
{
    private Stream? _stream;

    protected override bool IsTransportConnected => _stream is { CanRead: true, CanWrite: true };

    protected override async Task<Stream> OpenTransportAsync(CancellationToken cancellationToken)
    {
        _stream = await openStream(cancellationToken).ConfigureAwait(false);
        return _stream;
    }

    protected override ValueTask CloseTransportAsync()
    {
        _stream = null;
        return ValueTask.CompletedTask;
    }
}

/// <summary>온라인 PG 채널. HTTP는 연결 상태가 없으므로 Open/Close는 사용 가능 여부 플래그만 바꾼다.</summary>
public sealed class HttpPaymentChannel : IHttpChannel
{
    private readonly bool _ownsClient;
    private bool _open;

    public HttpPaymentChannel(string name, Uri baseAddress, TimeSpan? timeout = null)
        : this(name, new HttpClient { BaseAddress = baseAddress, Timeout = timeout ?? TimeSpan.FromSeconds(30) }, ownsClient: true)
    {
    }

    /// <param name="ownsClient">true면 채널 Dispose 시 <paramref name="http"/>도 정리한다. IHttpClientFactory에서 받은 클라이언트면 false.</param>
    public HttpPaymentChannel(string name, HttpClient http, bool ownsClient = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(http);
        Name = name;
        Http = http;
        _ownsClient = ownsClient;
    }

    public string Name { get; }

    public HttpClient Http { get; }

    public bool IsOpen => _open;

    public Task OpenAsync(CancellationToken cancellationToken = default)
    {
        _open = true;
        return Task.CompletedTask;
    }

    public Task CloseAsync(CancellationToken cancellationToken = default)
    {
        _open = false;
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        _open = false;
        if (_ownsClient) Http.Dispose();
        return ValueTask.CompletedTask;
    }
}
