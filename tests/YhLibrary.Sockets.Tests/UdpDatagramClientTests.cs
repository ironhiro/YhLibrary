using System.Net;

namespace YhLibrary.Sockets.Tests;

[TestClass]
public sealed class UdpDatagramClientTests
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(5);

    [TestMethod]
    public async Task Send_ThenReceive_DeliversDatagramOnLoopback()
    {
        using var cts = new CancellationTokenSource(TestTimeout);

        using var receiver = new UdpDatagramClient(0);
        using var sender = new UdpDatagramClient();

        var receiverPort = receiver.LocalEndPoint!.Port;
        var receiveTask = receiver.ReceiveAsync(cts.Token);

        var payload = new byte[] { 0xAA, 0xBB, 0xCC };
        await sender.SendAsync(payload, new IPEndPoint(IPAddress.Loopback, receiverPort), cts.Token);

        var result = await receiveTask;
        CollectionAssert.AreEqual(payload, result.Buffer);
        Assert.AreEqual(IPAddress.Loopback, result.RemoteEndPoint.Address);
    }

    [TestMethod]
    public void LocalEndPoint_ExposesBoundPort()
    {
        using var udp = new UdpDatagramClient(0);
        Assert.IsNotNull(udp.LocalEndPoint);
        Assert.IsGreaterThan(0, udp.LocalEndPoint!.Port);
    }

    [TestMethod]
    public async Task ReceiveAsync_RespectsCancellation()
    {
        using var udp = new UdpDatagramClient(0);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() => udp.ReceiveAsync(cts.Token));
    }

    [TestMethod]
    public async Task BidirectionalExchange_BothEndsCanSendAndReceive()
    {
        using var cts = new CancellationTokenSource(TestTimeout);

        using var alice = new UdpDatagramClient(0);
        using var bob = new UdpDatagramClient(0);

        var alicePort = alice.LocalEndPoint!.Port;
        var bobPort = bob.LocalEndPoint!.Port;

        var bobReceive = bob.ReceiveAsync(cts.Token);
        await alice.SendAsync(new byte[] { 0x01 }, new IPEndPoint(IPAddress.Loopback, bobPort), cts.Token);
        var fromAlice = await bobReceive;
        CollectionAssert.AreEqual(new byte[] { 0x01 }, fromAlice.Buffer);

        var aliceReceive = alice.ReceiveAsync(cts.Token);
        await bob.SendAsync(new byte[] { 0x02 }, new IPEndPoint(IPAddress.Loopback, alicePort), cts.Token);
        var fromBob = await aliceReceive;
        CollectionAssert.AreEqual(new byte[] { 0x02 }, fromBob.Buffer);
    }
}
