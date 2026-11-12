using System.Text.Json;
using YhLibrary.Payments.Channels;
using YhLibrary.Payments.Configuration;

namespace YhLibrary.Payments;

/// <summary>
/// <see cref="IPaymentProcessor"/> 기본 구현. 결제사 핸들러에 위임하면서 공통 정책을 적용한다.
/// <list type="bullet">
/// <item>채널을 열지 못하면 <see cref="PaymentStatus.Failed"/> (요청이 나가지 않았음이 확실). 핸들러 안에서 채널이 다시 열리다
/// 실패한 경우(<see cref="ChannelOpenException"/>)도 같다.</item>
/// <item>핸들러를 호출한 뒤의 예외는 <see cref="ArgumentException"/> 계열을 빼고 모두 <see cref="PaymentStatus.Unknown"/>
/// (승인됐을 수 있음): 타임아웃(HttpClient.Timeout 포함), I/O 오류, 호출자 취소, 프로토콜 오류(Format/Json) 등.</item>
/// <item><see cref="PaymentProcessorOptions.QueryOnUnknown"/>이면 Unknown일 때 한 번 조회해서 확정을 시도한다.
/// 조회 결과가 <see cref="PaymentStatus.Approved"/>일 때만 확정하고, 그 밖(거절·취소·없음)은 Unknown으로 남긴다.</item>
/// </list>
/// 그래서 Pay/Cancel은 인자 검증 예외와 채널을 열기 전 취소 외에는 예외를 던지지 않는다.
/// </summary>
public sealed class PaymentProcessor : IPaymentProcessor
{
    private readonly IPaymentHandler _handler;
    private readonly PaymentProcessorOptions _options;

    public PaymentProcessor(IPaymentProvider provider, IPaymentMethod method, PaymentProcessorOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(method);

        Provider = provider.Descriptor;
        Method = method;
        _options = options ?? new PaymentProcessorOptions();
        _handler = provider.CreateHandler(method);
    }

    public ProviderDescriptor Provider { get; }

    public IPaymentMethod Method { get; }

    public async Task<PaymentResult> PayAsync(PaymentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.OrderId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.Amount.MinorUnits);
        ArgumentOutOfRangeException.ThrowIfNegative(request.Installment);

        var opened = await TryOpenAsync(cancellationToken).ConfigureAwait(false);
        if (opened is not null) return opened;

        var result = await GuardAsync(ct => _handler.PayAsync(request, ct), cancellationToken).ConfigureAwait(false);
        if (result.Status == PaymentStatus.Unknown && _options.QueryOnUnknown)
        {
            result = await ReconcileAsync(request.OrderId, result).ConfigureAwait(false);
        }

        return result;
    }

    public async Task<PaymentResult> CancelAsync(CancelRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.TransactionId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.Amount.MinorUnits);

        var opened = await TryOpenAsync(cancellationToken).ConfigureAwait(false);
        if (opened is not null) return opened;

        return await GuardAsync(ct => _handler.CancelAsync(request, ct), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PaymentResult> QueryAsync(string orderId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(orderId);

        var opened = await TryOpenAsync(cancellationToken).ConfigureAwait(false);
        if (opened is not null) return opened;

        // 조회가 상태를 확인하지 못하면 Unknown 그대로 둔다. Failed는 "결제가 나가지 않았음이 확실"이라는 뜻이라
        // 앱이 미결제로 오인할 수 있다.
        return await GuardAsync(ct => _handler.QueryAsync(orderId, ct), cancellationToken).ConfigureAwait(false);
    }

    private async Task<PaymentResult?> TryOpenAsync(CancellationToken cancellationToken)
    {
        if (Method.Channel.IsOpen) return null;
        try
        {
            await Method.Channel.OpenAsync(cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return PaymentResult.Fail(PaymentErrorCodes.ChannelUnavailable, $"channel '{Method.Channel.Name}': {ex.Message}");
        }
    }

    private static async Task<PaymentResult> GuardAsync(
        Func<CancellationToken, Task<PaymentResult>> call,
        CancellationToken cancellationToken)
    {
        try
        {
            return await call(cancellationToken).ConfigureAwait(false);
        }
        catch (ChannelOpenException ex)
        {
            // 공유 채널이 다른 호출 때문에 리셋된 뒤 잠금 안에서 다시 열다 실패: 아무것도 보내지 않았다.
            return PaymentResult.Fail(PaymentErrorCodes.ChannelUnavailable, $"channel '{ex.ChannelName}': {ex.Message}");
        }
        catch (TimeoutException ex)
        {
            return PaymentResult.Indeterminate(ex.Message);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return PaymentResult.Indeterminate("cancelled by caller while waiting for the provider");
        }
        catch (OperationCanceledException ex)
        {
            // 호출자 취소가 아닌 취소 = HttpClient.Timeout 만료나 Dispose된 HttpClient 등. 요청은 나갔을 수 있다.
            return PaymentResult.Indeterminate(ex.Message);
        }
        catch (Exception ex) when (ex is FormatException or JsonException)
        {
            return PaymentResult.Indeterminate(ex.Message) with { ErrorCode = PaymentErrorCodes.ProtocolError };
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or HttpRequestException)
        {
            return PaymentResult.Indeterminate(ex.Message);
        }
        catch (ArgumentException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // 핸들러가 호출된 뒤에는 요청이 나갔을 수 있으므로 알 수 없는 예외도 Unknown으로 돌려준다.
            return PaymentResult.Indeterminate($"{ex.GetType().Name}: {ex.Message}");
        }
    }

    private async Task<PaymentResult> ReconcileAsync(string orderId, PaymentResult unknown)
    {
        // 호출자 토큰이 이미 취소됐을 수 있으므로 조회는 별도 토큰 없이 채널 타임아웃에 맡긴다.
        // 결제 확정은 Approved만 인정한다. 조회의 거절·없음(NF)은 단말기가 아직 처리 중이라는 뜻일 수 있고,
        // Cancelled는 같은 주문번호의 이전 거래일 수 있어 이번 결제의 결과로 볼 수 없다.
        var query = await GuardAsync(ct => _handler.QueryAsync(orderId, ct), CancellationToken.None).ConfigureAwait(false);
        return query.Status == PaymentStatus.Approved
            ? query
            : unknown with { Message = $"{unknown.Message}; reconcile query: {query.Status} {query.ErrorCode} {query.Message}".Trim() };
    }
}
