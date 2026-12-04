using System.Diagnostics.CodeAnalysis;
using YhLibrary.Framing;
using YhLibrary.Payments.Channels;

namespace YhLibrary.Payments;

/// <summary>결제수단 = 무엇으로(Id) + 어디로(Channel). 장비마다 다른 건 채널 설정값뿐이다.</summary>
public interface IPaymentMethod
{
    PaymentMethodId Id { get; }

    PaymentMode Mode { get; }

    IPaymentChannel Channel { get; }
}

/// <summary>결제사 메타데이터. 국가·수단 필터링은 Attribute 리플렉션 대신 이 데이터로 한다.</summary>
public sealed record ProviderDescriptor
{
    /// <summary>소문자 식별자 ("kicc", "toss" …).</summary>
    public required string Id { get; init; }

    public string DisplayName { get; init; } = "";

    public required PaymentMode Mode { get; init; }

    public required IReadOnlySet<RegionCode> Regions { get; init; }

    public required IReadOnlySet<PaymentMethodId> Methods { get; init; }

    public bool Supports(RegionCode region) => Regions.Contains(region);

    public bool Supports(PaymentMethodId method) => Methods.Contains(method);
}

/// <summary>
/// 결제사 × 결제수단 한 조합의 실제 전문 처리.
/// <para>
/// 예외 규칙: 결과를 알 수 있으면 예외 대신 <see cref="PaymentResult"/>를 돌려준다. 예외를 던지면 프로세서가 이렇게 분류한다.
/// <list type="bullet">
/// <item><see cref="ChannelOpenException"/>: 요청을 보내지 못했음이 확실 → <see cref="PaymentStatus.Failed"/>
/// (<see cref="PaymentErrorCodes.ChannelUnavailable"/>).</item>
/// <item><see cref="ArgumentException"/>(파생 포함): 호출자 버그로 보고 그대로 전파한다. I/O 전에만 던질 것.</item>
/// <item>그 밖의 모든 예외(<see cref="TimeoutException"/>, <see cref="IOException"/>, <see cref="OperationCanceledException"/>,
/// <see cref="FormatException"/>, JSON 파싱 오류, 응답 인덱싱 오류 등): 요청이 나갔을 수 있으므로
/// <see cref="PaymentStatus.Unknown"/>. Format/Json 계열은 <see cref="PaymentErrorCodes.ProtocolError"/>.</item>
/// </list>
/// </para>
/// </summary>
public interface IPaymentHandler
{
    /// <exception cref="ChannelOpenException">채널을 열지 못해 아무것도 보내지 않았을 때.</exception>
    Task<PaymentResult> PayAsync(PaymentRequest request, CancellationToken cancellationToken = default);

    /// <exception cref="ChannelOpenException">채널을 열지 못해 아무것도 보내지 않았을 때.</exception>
    Task<PaymentResult> CancelAsync(CancelRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// 주문번호로 거래 상태 조회. <see cref="PaymentStatus.Unknown"/> 정리용. 결제사가 조회를 지원하지 않으면
    /// <see cref="PaymentErrorCodes.NotSupported"/> 코드로 <see cref="PaymentStatus.Failed"/>를 돌려준다.
    /// 해당 주문의 거래 기록이 (아직) 없으면 <see cref="PaymentStatus.Declined"/>가 아니라
    /// <see cref="PaymentErrorCodes.NotFound"/> 코드로 <see cref="PaymentStatus.Unknown"/>을 돌려준다
    /// (단말기·PG가 아직 처리 중이거나 늦게 승인할 수 있다).
    /// 조회 자체가 실패해 상태를 알 수 없을 때도 <see cref="PaymentStatus.Unknown"/>이다.
    /// </summary>
    Task<PaymentResult> QueryAsync(string orderId, CancellationToken cancellationToken = default);
}

/// <summary>결제사 = 무엇을 어떤 형식으로 보내는가 (전문 + 프레이밍).</summary>
public interface IPaymentProvider
{
    ProviderDescriptor Descriptor { get; }

    /// <summary>오프라인 결제사의 프레임 코덱. 온라인(HTTP) 결제사는 null.</summary>
    IFrameCodec? FrameCodec { get; }

    /// <exception cref="NotSupportedException">이 결제사가 해당 결제수단을 지원하지 않을 때.</exception>
    /// <exception cref="InvalidOperationException">결제수단의 채널 종류가 맞지 않을 때.</exception>
    IPaymentHandler CreateHandler(IPaymentMethod method);
}

/// <summary>앱이 쓰는 최상위 진입점. 결제사 핸들러와 결제수단(채널)을 하나로 묶는다.</summary>
public interface IPaymentProcessor
{
    ProviderDescriptor Provider { get; }

    IPaymentMethod Method { get; }

    Task<PaymentResult> PayAsync(PaymentRequest request, CancellationToken cancellationToken = default);

    Task<PaymentResult> CancelAsync(CancelRequest request, CancellationToken cancellationToken = default);

    Task<PaymentResult> QueryAsync(string orderId, CancellationToken cancellationToken = default);
}

public interface IPaymentRegistry : IAsyncDisposable
{
    IReadOnlyList<ProviderDescriptor> Providers { get; }

    IReadOnlyList<IPaymentProcessor> Processors { get; }

    /// <summary>국가·수단·모드로 결제사를 찾는다. 기존 Flags Attribute 필터링을 대체한다.</summary>
    IEnumerable<ProviderDescriptor> FindProviders(RegionCode region, PaymentMethodId? method = null, PaymentMode? mode = null);

    /// <summary>
    /// 결제수단에 바인딩된 프로세서. 같은 수단이 여러 결제사에 바인딩됐으면 <paramref name="providerId"/>가 필요하다.
    /// </summary>
    /// <exception cref="KeyNotFoundException">바인딩이 없을 때.</exception>
    /// <exception cref="InvalidOperationException">여러 결제사가 바인딩됐는데 providerId를 주지 않았을 때.</exception>
    IPaymentProcessor Resolve(PaymentMethodId method, string? providerId = null);

    bool TryResolve(PaymentMethodId method, string? providerId, [NotNullWhen(true)] out IPaymentProcessor? processor);
}
