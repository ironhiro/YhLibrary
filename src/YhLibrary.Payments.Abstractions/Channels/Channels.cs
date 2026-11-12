namespace YhLibrary.Payments.Channels;

/// <summary>
/// 결제수단이 쓰는 통신 채널. 여러 결제수단이 같은 채널을 공유할 수 있다 (예: 카드·QR이 같은 단말기 포트).
/// 수명은 레지스트리가 관리한다. 한 번도 열리지 않은 채널의 <see cref="IAsyncDisposable.DisposeAsync"/>는
/// 동기적으로 완료돼야 한다 (레지스트리 빌드 실패 시 동기 경로에서 정리된다).
/// </summary>
public interface IPaymentChannel : IAsyncDisposable
{
    string Name { get; }

    bool IsOpen { get; }

    /// <summary>이미 열려 있으면 아무것도 하지 않는다 (멱등).</summary>
    Task OpenAsync(CancellationToken cancellationToken = default);

    Task CloseAsync(CancellationToken cancellationToken = default);
}

/// <summary>Serial / TCP / MDB처럼 바이트 프레임으로 주고받는 채널. 프레이밍 규칙은 결제사의 <c>FrameCodec</c>이 정한다.</summary>
public interface IFramedChannel : IPaymentChannel
{
    /// <summary>
    /// 요청 프레임을 보내고 응답 프레임 하나를 받는다. 채널을 공유하는 다른 호출과 섞이지 않게 원자적으로 실행된다.
    /// </summary>
    /// <exception cref="TimeoutException">전송은 됐으나 <paramref name="timeout"/> 안에 응답이 없을 때.</exception>
    Task<byte[]> ExchangeAsync(ReadOnlyMemory<byte> request, TimeSpan timeout, CancellationToken cancellationToken = default);

    /// <summary>
    /// 여러 프레임이 오가는 대화(ACK, 진행 상태, 최종 응답 등)를 채널 잠금 안에서 실행한다.
    /// 대화 델리게이트에서 빠져나온 예외는 종류와 관계없이 채널을 리셋시킨다 (다음 호출 때 다시 연다).
    /// </summary>
    /// <exception cref="ChannelOpenException">전송 계층을 열지 못했을 때. 아무것도 보내지 않았다.</exception>
    Task<T> ConverseAsync<T>(Func<IFrameConversation, CancellationToken, Task<T>> conversation, CancellationToken cancellationToken = default);
}

/// <summary><see cref="IFramedChannel.ConverseAsync{T}"/> 안에서만 유효한 송수신 핸들.</summary>
public interface IFrameConversation
{
    Task SendAsync(ReadOnlyMemory<byte> frame, CancellationToken cancellationToken = default);

    /// <summary>
    /// 프레임 하나를 받는다. 타임아웃이 나면 대화는 끝난다: 이후 같은 대화에서 송수신하면
    /// <see cref="InvalidOperationException"/>이 나므로 재시도(ENQ/NAK 등)는 새 대화에서 해야 한다.
    /// </summary>
    /// <exception cref="TimeoutException"><paramref name="timeout"/> 안에 프레임이 없을 때.</exception>
    Task<byte[]> ReceiveAsync(TimeSpan timeout, CancellationToken cancellationToken = default);
}

/// <summary>
/// 채널의 전송 계층(포트, 소켓)을 열지 못했다. 요청이 결제사에 전달되지 않았음이 확실하다.
/// 원인 예외는 <see cref="Exception.InnerException"/>에 있다.
/// </summary>
public sealed class ChannelOpenException : IOException
{
    public ChannelOpenException(string channelName, Exception innerException)
        : base(innerException?.Message ?? $"channel '{channelName}' could not be opened", innerException)
    {
        ChannelName = channelName;
    }

    public string ChannelName { get; }
}

/// <summary>온라인 PG용 채널. 결제사 구현은 이 <see cref="HttpClient"/>로 필요하면 <c>YhLibrary.Http.ApiClient</c>를 만들어 쓴다.</summary>
public interface IHttpChannel : IPaymentChannel
{
    HttpClient Http { get; }
}
