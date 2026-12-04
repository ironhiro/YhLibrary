using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using YhLibrary.Payments.Channels;

namespace YhLibrary.Payments.Testing.FakePg;

/// <summary>
/// 가상 온라인 PG. 결제 요청은 <see cref="PaymentStatus.RequiresAction"/>(체크아웃 URL)을 돌려주고,
/// 사용자가 인증을 마치면(<see cref="FakePgServer.CompleteCheckout"/>) 조회 결과가 Approved가 된다.
/// </summary>
public sealed class FakePgProvider : PaymentProviderBase
{
    public const string ProviderId = "fakepg";

    public FakePgProvider()
        : base(ProviderId, PaymentMode.Online, [RegionCode.KR, RegionCode.US], displayName: "Fake PG (in-memory)")
    {
        Register(PaymentMethodId.Card, m => new FakePgHandler(ChannelAs<IHttpChannel>(m)));
        Register(PaymentMethodId.QrCode, m => new FakePgHandler(ChannelAs<IHttpChannel>(m)));
    }
}

internal sealed record FakePgPayment(string OrderId, long Amount, string Currency);

internal sealed record FakePgResponse(string Status, string? TransactionId, string? ApprovalNumber, string? CheckoutUrl, string? Code, string? Message);

internal sealed class FakePgHandler(IHttpChannel channel) : IPaymentHandler
{
    public async Task<PaymentResult> PayAsync(PaymentRequest request, CancellationToken cancellationToken = default)
    {
        using var response = await channel.Http.PostAsJsonAsync(
            "payments", new FakePgPayment(request.OrderId, request.Amount.MinorUnits, request.Amount.Currency), cancellationToken);
        return await MapAsync(response, cancellationToken);
    }

    public async Task<PaymentResult> CancelAsync(CancelRequest request, CancellationToken cancellationToken = default)
    {
        using var response = await channel.Http.PostAsync($"payments/tx/{Uri.EscapeDataString(request.TransactionId)}/cancel", null, cancellationToken);
        return await MapAsync(response, cancellationToken);
    }

    public async Task<PaymentResult> QueryAsync(string orderId, CancellationToken cancellationToken = default)
    {
        using var response = await channel.Http.GetAsync($"payments/{Uri.EscapeDataString(orderId)}", cancellationToken);
        return await MapAsync(response, cancellationToken);
    }

    private static async Task<PaymentResult> MapAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.StatusCode >= HttpStatusCode.InternalServerError)
        {
            throw new HttpRequestException($"PG returned {(int)response.StatusCode}");
        }

        var body = await response.Content.ReadFromJsonAsync<FakePgResponse>(ct)
                   ?? throw new FormatException("empty PG response");
        return body.Status switch
        {
            "approved" => new PaymentResult { Status = PaymentStatus.Approved, TransactionId = body.TransactionId, ApprovalNumber = body.ApprovalNumber, ApprovedAt = DateTimeOffset.Now },
            "requires_action" => new PaymentResult { Status = PaymentStatus.RequiresAction, NextAction = new PaymentAction(PaymentAction.Redirect, body.CheckoutUrl ?? "") },
            "cancelled" => new PaymentResult { Status = PaymentStatus.Cancelled, TransactionId = body.TransactionId },
            "declined" => new PaymentResult { Status = PaymentStatus.Declined, ErrorCode = body.Code, Message = body.Message },

            // 주문 기록 없음 ≠ 거절: PG가 아직 주문을 저장하지 않았을 수 있다.
            "not_found" => new PaymentResult { Status = PaymentStatus.Unknown, ErrorCode = PaymentErrorCodes.NotFound, Message = $"{body.Code}: {body.Message}" },
            _ => throw new FormatException($"unknown PG status '{body.Status}'"),
        };
    }
}

/// <summary>
/// 인메모리 PG 서버. <see cref="CreateClient"/>로 만든 <see cref="HttpClient"/>를 <see cref="HttpPaymentChannel"/>에 넣어 쓴다.
/// 금액 끝자리 1 → 거절, 5 → HTTP 500.
/// </summary>
public sealed class FakePgServer : HttpMessageHandler
{
    private readonly ConcurrentDictionary<string, Entry> _orders = new();
    private int _sequence;

    private sealed class Entry(string orderId, long amount)
    {
        public string OrderId { get; } = orderId;

        public long Amount { get; } = amount;

        public string Status { get; set; } = "requires_action";

        public string? TransactionId { get; set; }

        public string? ApprovalNumber { get; set; }
    }

    public HttpClient CreateClient() => new(this, disposeHandler: false) { BaseAddress = new Uri("https://fakepg.local/v1/") };

    /// <summary>사용자가 체크아웃 페이지에서 인증을 마친 것처럼 처리한다.</summary>
    public bool CompleteCheckout(string orderId)
    {
        if (!_orders.TryGetValue(orderId, out var entry) || entry.Status != "requires_action") return false;
        var seq = Interlocked.Increment(ref _sequence);
        entry.Status = "approved";
        entry.TransactionId = $"PG{seq:D8}";
        entry.ApprovalNumber = $"{seq * 7919 % 100_000_000:D8}";
        return true;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var segments = request.RequestUri!.AbsolutePath.Trim('/').Split('/');

        // POST /v1/payments
        if (request.Method == HttpMethod.Post && segments is ["v1", "payments"])
        {
            var payment = await request.Content!.ReadFromJsonAsync<FakePgPayment>(cancellationToken)
                          ?? throw new InvalidOperationException("missing body");
            if (payment.Amount % 10 == 5) return new HttpResponseMessage(HttpStatusCode.InternalServerError);
            if (payment.Amount % 10 == 1) return Json(new FakePgResponse("declined", null, null, null, "LIMIT", "card limit exceeded"));

            _orders[payment.OrderId] = new Entry(payment.OrderId, payment.Amount);
            return Json(new FakePgResponse("requires_action", null, null, $"https://fakepg.local/checkout/{payment.OrderId}", null, null));
        }

        // GET /v1/payments/{orderId}
        if (request.Method == HttpMethod.Get && segments is ["v1", "payments", var orderId])
        {
            return _orders.TryGetValue(Uri.UnescapeDataString(orderId), out var e)
                ? Json(new FakePgResponse(e.Status, e.TransactionId, e.ApprovalNumber, null, null, null))
                : Json(new FakePgResponse("not_found", null, null, null, "NOT_FOUND", "unknown order"), HttpStatusCode.NotFound);
        }

        // POST /v1/payments/tx/{tx}/cancel
        if (request.Method == HttpMethod.Post && segments is ["v1", "payments", "tx", var tx, "cancel"])
        {
            var entry = _orders.Values.FirstOrDefault(o => o.TransactionId == Uri.UnescapeDataString(tx));
            if (entry is null || entry.Status != "approved")
            {
                return Json(new FakePgResponse("declined", null, null, null, "NOT_CANCELLABLE", "transaction is not approved"));
            }

            entry.Status = "cancelled";
            return Json(new FakePgResponse("cancelled", entry.TransactionId, null, null, null, null));
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private static HttpResponseMessage Json(FakePgResponse body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = JsonContent.Create(body) };
}
