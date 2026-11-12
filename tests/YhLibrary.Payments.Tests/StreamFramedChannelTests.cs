using System.Text;
using YhLibrary.Framing;
using YhLibrary.Payments.Channels;
using YhLibrary.Payments.Configuration;
using YhLibrary.Payments.Testing.FakeVan;

namespace YhLibrary.Payments.Tests;

/// <summary>Exercised through <see cref="DelegateFramedChannel"/> over <c>InMemoryDuplexStream</c>.</summary>
[TestClass]
public sealed class StreamFramedChannelTests
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan Generous = TimeSpan.FromMilliseconds(500);

    private static byte[] Ascii(string s) => Encoding.ASCII.GetBytes(s);

    [TestMethod]
    public async Task ExchangeAsync_EchoPeer_ReturnsResponseAndTracesBothDirections()
    {
        var line = new ScriptedLine((_, peer) => ScriptedLine.EchoAsync(peer));
        await using var channel = line.Channel;
        var traced = new List<(FrameDirection, string)>();
        channel.FrameTraced += (d, p) => traced.Add((d, Encoding.ASCII.GetString(p.Span)));

        var response = await channel.ExchangeAsync(Ascii("PING"), Generous);

        CollectionAssert.AreEqual(Ascii("PING"), response);
        CollectionAssert.AreEqual(new[] { (FrameDirection.Sent, "PING"), (FrameDirection.Received, "PING") }, traced);
        Assert.IsTrue(channel.IsOpen);
    }

    [TestMethod]
    public async Task OpenAsync_CalledTwice_OpensTransportOnce()
    {
        var line = new ScriptedLine((_, peer) => ScriptedLine.EchoAsync(peer));
        await using var channel = line.Channel;

        await channel.OpenAsync();
        await channel.OpenAsync();
        await channel.ExchangeAsync(Ascii("A"), Generous);

        Assert.AreEqual(1, line.Opens);
    }

    [TestMethod]
    public async Task CloseAsync_ThenExchange_Reopens()
    {
        var line = new ScriptedLine((_, peer) => ScriptedLine.EchoAsync(peer));
        await using var channel = line.Channel;
        await channel.ExchangeAsync(Ascii("A"), Generous);

        await channel.CloseAsync();
        Assert.IsFalse(channel.IsOpen);
        await channel.ExchangeAsync(Ascii("B"), Generous);

        Assert.AreEqual(2, line.Opens);
    }

    [TestMethod]
    public async Task ExchangeAsync_NoResponse_ThrowsTimeoutAndResetsChannel()
    {
        // connection 0 swallows the request; later connections echo.
        var line = new ScriptedLine(async (index, peer) =>
        {
            if (index == 0)
            {
                await peer.ReceiveFrameAsync();
                await Task.Delay(Timeout.InfiniteTimeSpan);
            }

            await ScriptedLine.EchoAsync(peer);
        });
        await using var channel = line.Channel;

        await Assert.ThrowsExactlyAsync<TimeoutException>(() => channel.ExchangeAsync(Ascii("LOST"), Short));
        Assert.IsFalse(channel.IsOpen);

        var response = await channel.ExchangeAsync(Ascii("NEXT"), Generous);

        CollectionAssert.AreEqual(Ascii("NEXT"), response);
        Assert.AreEqual(2, line.Opens);
    }

    [TestMethod]
    public async Task ExchangeAsync_PeerClosesStream_ThrowsIOExceptionAndResets()
    {
        var codec = FakeVanProtocol.CreateCodec();
        var opens = 0;
        await using var channel = new DelegateFramedChannel("line", codec, openToken =>
        {
            opens++;
            var (client, device) = Testing.InMemoryDuplexStream.CreatePair();
            _ = Task.Run(async () =>
            {
                await new FramedStreamClient(device, codec).ReceiveFrameAsync();
                await device.DisposeAsync(); // device hangs up instead of answering
            });
            return Task.FromResult<Stream>(client);
        });

        await Assert.ThrowsAsync<IOException>(() => channel.ExchangeAsync(Ascii("X"), Generous));

        Assert.IsFalse(channel.IsOpen);
        await Assert.ThrowsAsync<IOException>(() => channel.ExchangeAsync(Ascii("Y"), Generous));
        Assert.AreEqual(2, opens);
    }

    [TestMethod]
    public async Task ConverseAsync_CallerCancels_ThrowsAndResetsChannel()
    {
        var line = new ScriptedLine(async (_, peer) =>
        {
            await peer.ReceiveFrameAsync();
            await Task.Delay(Timeout.InfiniteTimeSpan);
        });
        await using var channel = line.Channel;
        using var cts = new CancellationTokenSource();

        await Assert.ThrowsAsync<OperationCanceledException>(() => channel.ConverseAsync(async (c, ct) =>
        {
            await c.SendAsync(Ascii("REQ"), ct);
            cts.Cancel();
            return await c.ReceiveAsync(Generous, ct);
        }, cts.Token));

        Assert.IsFalse(channel.IsOpen);
    }

    [TestMethod]
    public async Task ConverseAsync_TwoConversations_FramesDoNotInterleave()
    {
        var received = new List<string>();
        var line = new ScriptedLine(async (_, peer) =>
        {
            while (true)
            {
                var frame = await peer.ReceiveFrameAsync();
                lock (received) received.Add(Encoding.ASCII.GetString(frame));
                await peer.SendFrameAsync(frame);
            }
        });
        await using var channel = line.Channel;
        var releaseA = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var aStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var a = channel.ConverseAsync(async (c, ct) =>
        {
            await c.SendAsync(Ascii("A1"), ct);
            await c.ReceiveAsync(Generous, ct);
            aStarted.SetResult();
            await releaseA.Task;
            await c.SendAsync(Ascii("A2"), ct);
            return await c.ReceiveAsync(Generous, ct);
        });
        await aStarted.Task;

        var b = channel.ConverseAsync(async (c, ct) =>
        {
            await c.SendAsync(Ascii("B1"), ct);
            return await c.ReceiveAsync(Generous, ct);
        });

        Assert.IsFalse(b.IsCompleted, "B must wait for A to release the channel");
        releaseA.SetResult();
        var aLast = await a;
        var bOnly = await b;

        CollectionAssert.AreEqual(Ascii("A2"), aLast);
        CollectionAssert.AreEqual(Ascii("B1"), bOnly);
        lock (received) CollectionAssert.AreEqual(new[] { "A1", "A2", "B1" }, received);
    }

    [TestMethod]
    public async Task ConverseAsync_ConversationUsedAfterReturn_Throws()
    {
        var line = new ScriptedLine((_, peer) => ScriptedLine.EchoAsync(peer));
        await using var channel = line.Channel;

        var leaked = await channel.ConverseAsync((c, _) => Task.FromResult(c));

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => leaked.SendAsync(Ascii("LATE")));
    }

    [TestMethod]
    public async Task ConverseAsync_AfterDispose_ThrowsObjectDisposed()
    {
        var line = new ScriptedLine((_, peer) => ScriptedLine.EchoAsync(peer));
        var channel = line.Channel;
        await channel.DisposeAsync();

        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => channel.ExchangeAsync(Ascii("A"), Short));
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => channel.OpenAsync());
    }

    [TestMethod]
    public async Task DisposeAsync_CalledTwice_DoesNotThrow()
    {
        var line = new ScriptedLine((_, peer) => ScriptedLine.EchoAsync(peer));
        var channel = line.Channel;
        await channel.OpenAsync();

        await channel.DisposeAsync();
        await channel.DisposeAsync();

        Assert.IsFalse(channel.IsOpen);
    }

    /// <summary>
    /// A malformed frame mid-conversation leaves the stream in an untrusted state just like a timeout does.
    /// If the channel is not reset, the late frame of order #1 is read as the answer to order #2.
    /// </summary>
    [TestMethod]
    public async Task ConverseAsync_ProtocolErrorFollowedByLateFrame_NextPayDoesNotReadStaleResponse()
    {
        var requests = 0;
        var line = new ScriptedLine(async (_, peer) =>
        {
            while (true)
            {
                await peer.ReceiveFrameAsync();
                var n = Interlocked.Increment(ref requests);
                if (n == 1)
                {
                    await peer.SendFrameAsync(new byte[] { 0x00, 0xFF, 0x13 });
                    await peer.SendFrameAsync(FakeVanProtocol.Encode("OK", "T1", "A1", "20260101000000"));
                }
                else
                {
                    await peer.SendFrameAsync(FakeVanProtocol.Encode("OK", $"T{n}", $"A{n}", "20260101000000"));
                }
            }
        });
        await using var channel = line.Channel;
        var processor = new PaymentProcessor(
            new FakeVanProvider(Generous),
            new StubPaymentMethod(PaymentMethodId.Card, PaymentMode.Offline, channel),
            new PaymentProcessorOptions { QueryOnUnknown = false });

        var first = await processor.PayAsync(new PaymentRequest { OrderId = "O-1", Amount = Money.Krw(1000) });
        var second = await processor.PayAsync(new PaymentRequest { OrderId = "O-2", Amount = Money.Krw(2000) });

        Assert.AreEqual(PaymentStatus.Unknown, first.Status);
        Assert.AreEqual(PaymentErrorCodes.ProtocolError, first.ErrorCode);
        Assert.AreEqual(PaymentStatus.Approved, second.Status);
        Assert.AreEqual("T2", second.TransactionId, "order O-2 was answered with order O-1's late response");
    }
}
