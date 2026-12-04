using System.Text;
using YhLibrary.Payments.Testing;
using YhLibrary.Payments.Testing.FakePg;
using YhLibrary.Payments.Testing.FakeVan;
using YhLibrary.Payments.Testing.Scenarios;

namespace YhLibrary.Payments.Tests;

[TestClass]
public sealed class FakeVanProtocolTests
{
    [TestMethod]
    public void EncodeDecode_RoundTrips()
    {
        var fields = FakeVanProtocol.Decode(FakeVanProtocol.Encode("PAY", "O-1", "1000", "KRW", "card", "0"));

        CollectionAssert.AreEqual(new[] { "PAY", "O-1", "1000", "KRW", "card", "0" }, fields);
    }

    [TestMethod]
    public void Encode_FieldContainsSeparator_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => FakeVanProtocol.Encode("PAY", "O|1"));
    }

    [TestMethod]
    public void Decode_Empty_ThrowsFormat()
    {
        Assert.ThrowsExactly<FormatException>(() => FakeVanProtocol.Decode([]));
    }

    [TestMethod]
    public void Decode_NonPrintableByte_ThrowsFormat()
    {
        Assert.ThrowsExactly<FormatException>(() => FakeVanProtocol.Decode([(byte)'O', 0x00, (byte)'K']));
    }

    [TestMethod]
    public void Timestamp_RoundTripsToTheSecond()
    {
        var at = new DateTimeOffset(2026, 11, 13, 9, 30, 15, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 11, 13)));

        Assert.AreEqual(at, FakeVanProtocol.ParseTimestamp(FakeVanProtocol.FormatTimestamp(at)));
    }
}

[TestClass]
public sealed class FakeTerminalTests
{
    private static readonly PaymentRequest Pay7000 = new() { OrderId = "CAN-1", Amount = Money.Krw(7000) };

    [TestMethod]
    public async Task CancelAsync_AmountMismatch_DeclinedC03AndOriginalStillQueryableAsApproved()
    {
        await using var env = SimulatorEnvironment.Create();
        var card = env.Van(PaymentMethodId.Card);
        var pay = await card.PayAsync(Pay7000);

        var cancel = await card.CancelAsync(new CancelRequest { TransactionId = pay.TransactionId!, Amount = Money.Krw(6000) });
        var query = await card.QueryAsync(Pay7000.OrderId);

        Assert.AreEqual(PaymentStatus.Declined, cancel.Status);
        Assert.AreEqual("C03", cancel.ErrorCode);
        Assert.AreEqual(PaymentStatus.Approved, query.Status);
    }

    [TestMethod]
    public async Task CancelAsync_UnknownTransaction_DeclinedC01()
    {
        await using var env = SimulatorEnvironment.Create();

        var cancel = await env.Van(PaymentMethodId.Card).CancelAsync(new CancelRequest { TransactionId = "T99999999", Amount = Money.Krw(1000) });

        Assert.AreEqual(PaymentStatus.Declined, cancel.Status);
        Assert.AreEqual("C01", cancel.ErrorCode);
    }

    [TestMethod]
    public async Task QueryAsync_AfterCancel_ReturnsCancelled()
    {
        await using var env = SimulatorEnvironment.Create();
        var card = env.Van(PaymentMethodId.Card);
        var pay = await card.PayAsync(Pay7000);
        await card.CancelAsync(new CancelRequest { TransactionId = pay.TransactionId!, Amount = Money.Krw(7000) });

        var query = await card.QueryAsync(Pay7000.OrderId);

        Assert.AreEqual(PaymentStatus.Cancelled, query.Status);
        Assert.AreEqual(pay.TransactionId, query.TransactionId);
    }

    [TestMethod]
    public async Task QueryAsync_UnknownOrder_UnknownNotFound()
    {
        await using var env = SimulatorEnvironment.Create();

        var query = await env.Van(PaymentMethodId.QrCode).QueryAsync("never-paid");

        Assert.AreEqual(PaymentStatus.Unknown, query.Status);
        Assert.AreEqual(PaymentErrorCodes.NotFound, query.ErrorCode);
        StringAssert.StartsWith(query.Message, "NF:");
    }

    [TestMethod]
    public async Task PayAsync_ManyProgressFrames_SkipsWaitFrames()
    {
        await using var env = SimulatorEnvironment.Create(terminalOptions: new FakeTerminalOptions { ProgressFrames = 5, ResponseDelay = TimeSpan.Zero });

        var result = await env.Van(PaymentMethodId.Card).PayAsync(new PaymentRequest { OrderId = "W-1", Amount = Money.Krw(1000) });

        Assert.AreEqual(PaymentStatus.Approved, result.Status);
        Assert.HasCount(1, env.Terminal.Ledger);
        Assert.AreEqual(result.TransactionId, env.Terminal.Ledger.Single().TransactionId);
    }

    [TestMethod]
    public async Task ClearLedger_ForgetsTransactions()
    {
        await using var env = SimulatorEnvironment.Create();
        var card = env.Van(PaymentMethodId.Card);
        await card.PayAsync(Pay7000);

        env.Terminal.ClearLedger();
        var query = await card.QueryAsync(Pay7000.OrderId);

        Assert.HasCount(0, env.Terminal.Ledger);
        Assert.AreEqual(PaymentErrorCodes.NotFound, query.ErrorCode);
    }

    [TestMethod]
    [DataRow(1000L, TerminalBehavior.Approve)]
    [DataRow(1001L, TerminalBehavior.Decline)]
    [DataRow(1002L, TerminalBehavior.ApproveSilently)]
    [DataRow(1003L, TerminalBehavior.NoResponse)]
    [DataRow(1004L, TerminalBehavior.Garbage)]
    [DataRow(1009L, TerminalBehavior.Approve)]
    public void TerminalRules_ByLastDigit(long amount, TerminalBehavior expected)
    {
        Assert.AreEqual(expected, TerminalRules.ByLastDigit(amount));
    }
}

[TestClass]
public sealed class FakePgServerTests
{
    [TestMethod]
    public async Task CancelAsync_BeforeCheckoutCompleted_DeclinedNotCancellable()
    {
        await using var env = SimulatorEnvironment.Create();
        var online = env.Online(PaymentMethodId.Card);
        await online.PayAsync(new PaymentRequest { OrderId = "PG-1", Amount = Money.Krw(15000) });

        var cancel = await online.CancelAsync(new CancelRequest { TransactionId = "PG00000001", Amount = Money.Krw(15000) });

        Assert.AreEqual(PaymentStatus.Declined, cancel.Status);
        Assert.AreEqual("NOT_CANCELLABLE", cancel.ErrorCode);
    }

    [TestMethod]
    public async Task QueryAsync_UnknownOrder_UnknownNotFound()
    {
        await using var env = SimulatorEnvironment.Create();

        var query = await env.Online(PaymentMethodId.Card).QueryAsync("ghost");

        Assert.AreEqual(PaymentStatus.Unknown, query.Status);
        Assert.AreEqual(PaymentErrorCodes.NotFound, query.ErrorCode);
        StringAssert.Contains(query.Message, "NOT_FOUND");
    }

    [TestMethod]
    public async Task CompleteCheckout_Twice_SecondReturnsFalse()
    {
        await using var env = SimulatorEnvironment.Create();
        await env.Online(PaymentMethodId.Card).PayAsync(new PaymentRequest { OrderId = "PG-2", Amount = Money.Krw(2000) });

        Assert.IsTrue(env.Pg.CompleteCheckout("PG-2"));
        Assert.IsFalse(env.Pg.CompleteCheckout("PG-2"));
        Assert.IsFalse(env.Pg.CompleteCheckout("unknown"));
    }

    [TestMethod]
    public async Task PayAsync_ServerErrorThenQueryNotFound_StaysUnknown()
    {
        // PG가 주문을 저장하기 전에 500이 났을 수 있으므로 조회의 "없음"을 미승인으로 확정하지 않는다.
        await using var env = SimulatorEnvironment.Create(queryOnUnknown: true);

        var result = await env.Online(PaymentMethodId.Card).PayAsync(new PaymentRequest { OrderId = "PG-500", Amount = Money.Krw(5005) });

        Assert.AreEqual(PaymentStatus.Unknown, result.Status);
        Assert.AreEqual(PaymentErrorCodes.NoResponse, result.ErrorCode);
        StringAssert.Contains(result.Message, PaymentErrorCodes.NotFound);
    }
}

[TestClass]
public sealed class InMemoryDuplexStreamTests
{
    [TestMethod]
    public async Task WriteOnA_ReadOnB_InChunks()
    {
        var (a, b) = InMemoryDuplexStream.CreatePair();
        await a.WriteAsync(Encoding.ASCII.GetBytes("HELLO"));

        var buffer = new byte[3];
        var first = await b.ReadAsync(buffer);
        var head = Encoding.ASCII.GetString(buffer, 0, first);
        var second = await b.ReadAsync(buffer);
        var tail = Encoding.ASCII.GetString(buffer, 0, second);

        Assert.AreEqual("HELLO", head + tail);
        Assert.AreEqual(3, first);
    }

    [TestMethod]
    public async Task ReadAsync_PeerDisposed_ReturnsZero()
    {
        var (a, b) = InMemoryDuplexStream.CreatePair();
        await a.DisposeAsync();

        Assert.AreEqual(0, await b.ReadAsync(new byte[4]));
    }

    [TestMethod]
    public async Task ReadAsync_Cancelled_Throws()
    {
        var (_, b) = InMemoryDuplexStream.CreatePair();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => b.ReadAsync(new byte[4], cts.Token).AsTask());
    }

    [TestMethod]
    public async Task ReadAsync_AfterOwnDispose_ThrowsObjectDisposed()
    {
        var (_, b) = InMemoryDuplexStream.CreatePair();
        await b.DisposeAsync();

        Assert.IsFalse(b.CanRead);
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => b.ReadAsync(new byte[4]).AsTask());
    }

    [TestMethod]
    public async Task WriteAsync_PeerDisposed_ThrowsIOException()
    {
        var (a, b) = InMemoryDuplexStream.CreatePair();
        await b.DisposeAsync();

        await Assert.ThrowsExactlyAsync<IOException>(() => a.WriteAsync(new byte[] { 1 }).AsTask());
    }
}
