using System.Globalization;
using YhLibrary.Payments.Channels;

namespace YhLibrary.Payments.Testing.FakeVan;

/// <summary>
/// 가상 오프라인 VAN 결제사. 카드·QR을 같은 단말기(채널)로 처리한다. 실제 결제사 구현의 레퍼런스 역할도 한다.
/// </summary>
public sealed class FakeVanProvider : PaymentProviderBase
{
    public const string ProviderId = "fakevan";

    public FakeVanProvider(TimeSpan? responseTimeout = null)
        : base(ProviderId, PaymentMode.Offline, [RegionCode.KR, RegionCode.JP], FakeVanProtocol.CreateCodec(), "Fake VAN (simulator)")
    {
        var timeout = responseTimeout ?? TimeSpan.FromSeconds(10);
        Register(PaymentMethodId.Card, m => new FakeVanHandler(ChannelAs<IFramedChannel>(m), m.Id, timeout));
        Register(PaymentMethodId.QrCode, m => new FakeVanHandler(ChannelAs<IFramedChannel>(m), m.Id, timeout));
    }
}

internal sealed class FakeVanHandler(IFramedChannel channel, PaymentMethodId method, TimeSpan timeout) : IPaymentHandler
{
    public Task<PaymentResult> PayAsync(PaymentRequest request, CancellationToken cancellationToken = default) =>
        channel.ConverseAsync(async (conversation, ct) =>
        {
            await conversation.SendAsync(FakeVanProtocol.Encode(
                "PAY",
                request.OrderId,
                request.Amount.MinorUnits.ToString(CultureInfo.InvariantCulture),
                request.Amount.Currency,
                method.Value,
                request.Installment.ToString(CultureInfo.InvariantCulture)), ct);

            return await ReceiveFinalAsync(conversation, ct);
        }, cancellationToken);

    public Task<PaymentResult> CancelAsync(CancelRequest request, CancellationToken cancellationToken = default) =>
        channel.ConverseAsync(async (conversation, ct) =>
        {
            await conversation.SendAsync(FakeVanProtocol.Encode(
                "CAN",
                request.TransactionId,
                request.Amount.MinorUnits.ToString(CultureInfo.InvariantCulture),
                request.Amount.Currency,
                request.ApprovalNumber ?? ""), ct);

            return await ReceiveFinalAsync(conversation, ct);
        }, cancellationToken);

    public async Task<PaymentResult> QueryAsync(string orderId, CancellationToken cancellationToken = default)
    {
        var response = await channel.ExchangeAsync(FakeVanProtocol.Encode("QRY", orderId), timeout, cancellationToken);
        return Parse(response);
    }

    /// <summary>WAIT(진행 상태) 프레임을 건너뛰고 최종 응답을 받는다. WAIT가 올 때마다 타임아웃이 다시 시작된다.</summary>
    private async Task<PaymentResult> ReceiveFinalAsync(IFrameConversation conversation, CancellationToken ct)
    {
        while (true)
        {
            var frame = await conversation.ReceiveAsync(timeout, ct);
            var fields = FakeVanProtocol.Decode(frame);
            if (fields[0] != "WAIT") return Parse(frame);
        }
    }

    internal static PaymentResult Parse(byte[] frame)
    {
        var f = FakeVanProtocol.Decode(frame);
        return f switch
        {
            ["OK", var tx, var approval, var at] => new PaymentResult
            {
                Status = PaymentStatus.Approved,
                TransactionId = tx,
                ApprovalNumber = approval,
                ApprovedAt = FakeVanProtocol.ParseTimestamp(at),
                RawResponse = frame,
            },
            ["NG", var code, var message] => new PaymentResult
            {
                Status = PaymentStatus.Declined, ErrorCode = code, Message = message, RawResponse = frame,
            },
            ["CX", var tx] => new PaymentResult { Status = PaymentStatus.Cancelled, TransactionId = tx, RawResponse = frame },
            // 기록 없음 ≠ 거절: 단말기가 아직 처리 중이거나 늦게 승인할 수 있다.
            ["NF", var orderId] => new PaymentResult
            {
                Status = PaymentStatus.Unknown, ErrorCode = PaymentErrorCodes.NotFound, Message = $"NF: no transaction for order '{orderId}'", RawResponse = frame,
            },
            _ => throw new FormatException($"unexpected FakeVan response: {string.Join('|', f)}"),
        };
    }
}
