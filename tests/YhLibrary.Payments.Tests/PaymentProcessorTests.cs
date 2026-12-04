using System.Net;
using System.Text;
using YhLibrary.Payments.Channels;
using YhLibrary.Payments.Configuration;
using YhLibrary.Payments.Testing.FakePg;

namespace YhLibrary.Payments.Tests;

[TestClass]
public sealed class PaymentProcessorTests
{
    private static (PaymentProcessor Processor, ScriptedHandler Handler, StubChannel Channel) Create(bool queryOnUnknown = true, bool channelOpen = true)
    {
        var handler = new ScriptedHandler();
        var channel = new StubChannel { IsOpen = channelOpen };
        var processor = new PaymentProcessor(
            new ScriptedProvider(handler),
            new StubPaymentMethod(PaymentMethodId.Card, PaymentMode.Online, channel),
            new PaymentProcessorOptions { QueryOnUnknown = queryOnUnknown });
        return (processor, handler, channel);
    }

    private static PaymentRequest Pay(long amount = 1000, string orderId = "O-1", int installment = 0) =>
        new() { OrderId = orderId, Amount = Money.Krw(amount), Installment = installment };

    private static CancelRequest Cancel(string tx = "T-1", long amount = 1000) => new() { TransactionId = tx, Amount = Money.Krw(amount) };

    private static Func<PaymentRequest, CancellationToken, Task<PaymentResult>> Throwing(Exception ex) => (_, _) => Task.FromException<PaymentResult>(ex);

    // ---- channel open ---------------------------------------------------

    [TestMethod]
    public async Task PayAsync_ChannelOpenFails_ReturnsFailedAndNeverCallsHandler()
    {
        var (processor, handler, channel) = Create(channelOpen: false);
        channel.OnOpen = _ => throw new IOException("COM9 busy");

        var result = await processor.PayAsync(Pay());

        Assert.AreEqual(PaymentStatus.Failed, result.Status);
        Assert.AreEqual(PaymentErrorCodes.ChannelUnavailable, result.ErrorCode);
        StringAssert.Contains(result.Message, "COM9 busy");
        Assert.AreEqual(0, handler.PayCalls);
        Assert.AreEqual(0, handler.QueryCalls);
    }

    [TestMethod]
    public async Task PayAsync_ChannelOpenCancelledByCaller_Throws()
    {
        var (processor, handler, channel) = Create(channelOpen: false);
        using var cts = new CancellationTokenSource();
        channel.OnOpen = ct =>
        {
            cts.Cancel();
            ct.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        };

        await Assert.ThrowsAsync<OperationCanceledException>(() => processor.PayAsync(Pay(), cts.Token));
        Assert.AreEqual(0, handler.PayCalls);
    }

    [TestMethod]
    public async Task PayAsync_ChannelClosed_OpensOnceThenCallsHandler()
    {
        var (processor, handler, channel) = Create(channelOpen: false);

        var first = await processor.PayAsync(Pay());
        var second = await processor.PayAsync(Pay(orderId: "O-2"));

        Assert.AreEqual(PaymentStatus.Approved, first.Status);
        Assert.AreEqual(PaymentStatus.Approved, second.Status);
        Assert.AreEqual(1, channel.OpenCalls);
        Assert.AreEqual(2, handler.PayCalls);
    }

    [TestMethod]
    public async Task QueryAsync_ChannelOpenFails_ReturnsFailedChannelUnavailable()
    {
        var (processor, _, channel) = Create(channelOpen: false);
        channel.OnOpen = _ => throw new InvalidOperationException("no port");

        var result = await processor.QueryAsync("O-1");

        Assert.AreEqual(PaymentStatus.Failed, result.Status);
        Assert.AreEqual(PaymentErrorCodes.ChannelUnavailable, result.ErrorCode);
    }

    // ---- Unknown vs Failed classification -------------------------------

    [TestMethod]
    public async Task PayAsync_HandlerTimeout_ReturnsUnknownNoResponse()
    {
        var (processor, handler, _) = Create(queryOnUnknown: false);
        handler.Pay = Throwing(new TimeoutException("no frame"));

        var result = await processor.PayAsync(Pay());

        Assert.AreEqual(PaymentStatus.Unknown, result.Status);
        Assert.AreEqual(PaymentErrorCodes.NoResponse, result.ErrorCode);
        Assert.IsFalse(result.IsSuccess);
    }

    [TestMethod]
    public async Task PayAsync_HandlerIOException_ReturnsUnknown()
    {
        var (processor, handler, _) = Create(queryOnUnknown: false);
        handler.Pay = Throwing(new EndOfStreamException("line dropped"));

        var result = await processor.PayAsync(Pay());

        Assert.AreEqual(PaymentStatus.Unknown, result.Status);
        Assert.AreEqual(PaymentErrorCodes.NoResponse, result.ErrorCode);
    }

    [TestMethod]
    public async Task PayAsync_HandlerHttpRequestException_ReturnsUnknown()
    {
        var (processor, handler, _) = Create(queryOnUnknown: false);
        handler.Pay = Throwing(new HttpRequestException("PG returned 502"));

        var result = await processor.PayAsync(Pay());

        Assert.AreEqual(PaymentStatus.Unknown, result.Status);
    }

    [TestMethod]
    public async Task PayAsync_HandlerFormatException_ReturnsUnknownProtocolError()
    {
        var (processor, handler, _) = Create(queryOnUnknown: false);
        handler.Pay = Throwing(new FormatException("bad frame"));

        var result = await processor.PayAsync(Pay());

        Assert.AreEqual(PaymentStatus.Unknown, result.Status);
        Assert.AreEqual(PaymentErrorCodes.ProtocolError, result.ErrorCode);
    }

    [TestMethod]
    public async Task PayAsync_CallerCancelsWhileWaiting_ReturnsUnknownNotException()
    {
        var (processor, handler, _) = Create(queryOnUnknown: false);
        using var cts = new CancellationTokenSource();
        handler.Pay = (_, ct) =>
        {
            cts.Cancel();
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(new PaymentResult { Status = PaymentStatus.Approved });
        };

        var result = await processor.PayAsync(Pay(), cts.Token);

        Assert.AreEqual(PaymentStatus.Unknown, result.Status);
        Assert.AreEqual(PaymentErrorCodes.NoResponse, result.ErrorCode);
    }

    [TestMethod]
    public async Task PayAsync_DeclinedResult_IsReturnedAsIsWithoutQuery()
    {
        var (processor, handler, _) = Create();
        handler.Pay = (_, _) => Task.FromResult(new PaymentResult { Status = PaymentStatus.Declined, ErrorCode = "51" });

        var result = await processor.PayAsync(Pay());

        Assert.AreEqual(PaymentStatus.Declined, result.Status);
        Assert.AreEqual("51", result.ErrorCode);
        Assert.AreEqual(0, handler.QueryCalls);
    }

    // ---- reconcile-by-query ---------------------------------------------

    [TestMethod]
    public async Task PayAsync_UnknownThenQueryApproved_ReturnsApprovedFromQuery()
    {
        var (processor, handler, _) = Create();
        handler.Pay = Throwing(new TimeoutException());
        handler.Query = (orderId, _) => Task.FromResult(new PaymentResult { Status = PaymentStatus.Approved, TransactionId = "T-" + orderId });

        var result = await processor.PayAsync(Pay(orderId: "O-42"));

        Assert.AreEqual(PaymentStatus.Approved, result.Status);
        Assert.AreEqual("T-O-42", result.TransactionId);
        Assert.AreEqual(1, handler.QueryCalls);
    }

    [TestMethod]
    public async Task PayAsync_UnknownThenQueryCancelled_StaysUnknownNotSuccess()
    {
        // 조회의 Cancelled는 같은 주문번호의 이전 거래일 수 있으므로 이번 결제의 결과로 확정하지 않는다.
        var (processor, handler, _) = Create();
        handler.Pay = Throwing(new TimeoutException());
        handler.Query = (_, _) => Task.FromResult(new PaymentResult { Status = PaymentStatus.Cancelled, TransactionId = "T-1" });

        var result = await processor.PayAsync(Pay());

        Assert.AreEqual(PaymentStatus.Unknown, result.Status);
        Assert.IsFalse(result.IsSuccess);
        StringAssert.Contains(result.Message, "reconcile query: Cancelled");
    }

    [TestMethod]
    public async Task PayAsync_UnknownThenQueryDeclined_StaysUnknown()
    {
        // 조회 시점에 기록이 없거나 거절로 보여도 단말기가 늦게 승인할 수 있다.
        var (processor, handler, _) = Create();
        handler.Pay = Throwing(new IOException());
        handler.Query = (_, _) => Task.FromResult(new PaymentResult { Status = PaymentStatus.Declined, ErrorCode = "NF" });

        var result = await processor.PayAsync(Pay());

        Assert.AreEqual(PaymentStatus.Unknown, result.Status);
        Assert.AreEqual(PaymentErrorCodes.NoResponse, result.ErrorCode);
        StringAssert.Contains(result.Message, "reconcile query: Declined NF");
    }

    [TestMethod]
    public async Task PayAsync_UnknownThenQueryTimesOut_StaysUnknownWithReconcileNote()
    {
        var (processor, handler, _) = Create();
        handler.Pay = Throwing(new TimeoutException("pay timed out"));
        handler.Query = (_, _) => Task.FromException<PaymentResult>(new TimeoutException("query timed out"));

        var result = await processor.PayAsync(Pay());

        Assert.AreEqual(PaymentStatus.Unknown, result.Status);
        Assert.AreEqual(PaymentErrorCodes.NoResponse, result.ErrorCode);
        StringAssert.Contains(result.Message, "pay timed out");
        StringAssert.Contains(result.Message, "reconcile query");
    }

    [TestMethod]
    public async Task PayAsync_UnknownThenQueryNotSupported_StaysUnknown()
    {
        var (processor, handler, _) = Create();
        handler.Pay = Throwing(new TimeoutException());

        var result = await processor.PayAsync(Pay());

        Assert.AreEqual(PaymentStatus.Unknown, result.Status);
        StringAssert.Contains(result.Message, PaymentErrorCodes.NotSupported);
    }

    [TestMethod]
    public async Task PayAsync_UnknownThenQueryRequiresAction_StaysUnknown()
    {
        var (processor, handler, _) = Create();
        handler.Pay = Throwing(new TimeoutException());
        handler.Query = (_, _) => Task.FromResult(new PaymentResult { Status = PaymentStatus.RequiresAction });

        var result = await processor.PayAsync(Pay());

        Assert.AreEqual(PaymentStatus.Unknown, result.Status);
    }

    [TestMethod]
    public async Task PayAsync_QueryOnUnknownDisabled_DoesNotQuery()
    {
        var (processor, handler, _) = Create(queryOnUnknown: false);
        handler.Pay = Throwing(new TimeoutException());

        await processor.PayAsync(Pay());

        Assert.AreEqual(0, handler.QueryCalls);
    }

    [TestMethod]
    public async Task PayAsync_CallerCancelled_ReconcileQueryStillRunsWithUncancelledToken()
    {
        var (processor, handler, _) = Create();
        using var cts = new CancellationTokenSource();
        handler.Pay = (_, ct) =>
        {
            cts.Cancel();
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(new PaymentResult { Status = PaymentStatus.Approved });
        };
        handler.Query = (_, _) => Task.FromResult(new PaymentResult { Status = PaymentStatus.Approved, TransactionId = "T-9" });

        var result = await processor.PayAsync(Pay(), cts.Token);

        Assert.AreEqual(1, handler.QueryCalls);
        Assert.IsFalse(handler.LastQueryToken.IsCancellationRequested);
        Assert.AreEqual(PaymentStatus.Approved, result.Status);
    }

    // ---- cancel / query rules -------------------------------------------

    [TestMethod]
    public async Task CancelAsync_Timeout_ReturnsUnknownAndDoesNotReconcile()
    {
        var (processor, handler, _) = Create();
        handler.Cancel = (_, _) => Task.FromException<PaymentResult>(new TimeoutException());

        var result = await processor.CancelAsync(Cancel());

        Assert.AreEqual(PaymentStatus.Unknown, result.Status);
        Assert.AreEqual(0, handler.QueryCalls);
    }

    [TestMethod]
    public async Task CancelAsync_ChannelOpenFails_ReturnsFailed()
    {
        var (processor, handler, channel) = Create(channelOpen: false);
        channel.OnOpen = _ => throw new IOException("unplugged");

        var result = await processor.CancelAsync(Cancel());

        Assert.AreEqual(PaymentStatus.Failed, result.Status);
        Assert.AreEqual(0, handler.CancelCalls);
    }

    [TestMethod]
    public async Task QueryAsync_HandlerTimeout_ReturnsUnknownNotFailed()
    {
        // Failed는 "결제가 나가지 않았음이 확실"이라는 뜻이므로 상태를 모르는 조회 결과에 쓰면 안 된다.
        var (processor, handler, _) = Create();
        handler.Query = (_, _) => Task.FromException<PaymentResult>(new TimeoutException());

        var result = await processor.QueryAsync("O-1");

        Assert.AreEqual(PaymentStatus.Unknown, result.Status);
        Assert.AreEqual(PaymentErrorCodes.NoResponse, result.ErrorCode);
    }

    // ---- argument validation --------------------------------------------

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    public async Task PayAsync_BlankOrderId_Throws(string orderId)
    {
        var (processor, handler, _) = Create();

        await Assert.ThrowsAsync<ArgumentException>(() => processor.PayAsync(Pay(orderId: orderId)));
        Assert.AreEqual(0, handler.PayCalls);
    }

    [TestMethod]
    public async Task PayAsync_ZeroAmount_Throws()
    {
        var (processor, _, _) = Create();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => processor.PayAsync(Pay(amount: 0)));
    }

    [TestMethod]
    public async Task PayAsync_NegativeInstallment_Throws()
    {
        var (processor, _, _) = Create();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => processor.PayAsync(Pay(installment: -1)));
    }

    [TestMethod]
    public async Task CancelAsync_BlankTransactionId_Throws()
    {
        var (processor, handler, _) = Create();

        await Assert.ThrowsAsync<ArgumentException>(() => processor.CancelAsync(Cancel(tx: " ")));
        Assert.AreEqual(0, handler.CancelCalls);
    }

    [TestMethod]
    public async Task CancelAsync_ZeroAmount_Throws()
    {
        var (processor, _, _) = Create();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => processor.CancelAsync(Cancel(amount: 0)));
    }

    [TestMethod]
    public async Task QueryAsync_BlankOrderId_Throws()
    {
        var (processor, _, _) = Create();

        await Assert.ThrowsAsync<ArgumentException>(() => processor.QueryAsync(""));
    }

    [TestMethod]
    public void Ctor_UnsupportedMethod_Throws()
    {
        var method = new StubPaymentMethod(PaymentMethodId.Cash, PaymentMode.Online, new StubChannel());

        Assert.ThrowsExactly<NotSupportedException>(() => new PaymentProcessor(new ScriptedProvider(), method));
    }

    // ---- online PG transport failures must not escape as exceptions ------

    [TestMethod]
    public async Task PayAsync_OnlineHttpClientTimeout_ReturnsUnknownInsteadOfThrowing()
    {
        using var handler = new RespondingHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("https://pg.test/v1/"), Timeout = TimeSpan.FromMilliseconds(100) };
        await using var channel = new HttpPaymentChannel("pg", http, ownsClient: true);
        var processor = new PaymentProcessor(
            new FakePgProvider(),
            new StubPaymentMethod(PaymentMethodId.Card, PaymentMode.Online, channel),
            new PaymentProcessorOptions { QueryOnUnknown = false });

        var result = await processor.PayAsync(Pay());

        Assert.AreEqual(PaymentStatus.Unknown, result.Status);
    }

    [TestMethod]
    public async Task PayAsync_OnlinePgReturnsNonJsonBody_ReturnsUnknownInsteadOfThrowing()
    {
        using var handler = new RespondingHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("<html>gateway</html>", Encoding.UTF8, "application/json"),
        }));
        var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("https://pg.test/v1/") };
        await using var channel = new HttpPaymentChannel("pg", http, ownsClient: true);
        var processor = new PaymentProcessor(
            new FakePgProvider(),
            new StubPaymentMethod(PaymentMethodId.Card, PaymentMode.Online, channel),
            new PaymentProcessorOptions { QueryOnUnknown = false });

        var result = await processor.PayAsync(Pay());

        Assert.AreEqual(PaymentStatus.Unknown, result.Status);
    }

    private sealed class RespondingHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            respond(request, cancellationToken);
    }
}
