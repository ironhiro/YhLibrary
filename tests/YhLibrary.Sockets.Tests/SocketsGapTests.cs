using System.Net;
using System.Net.Sockets;
using YhLibrary.Framing;

namespace YhLibrary.Sockets.Tests;

[TestClass]
public sealed class TcpFramedClientGapTests
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(5);

    [TestMethod]
    public void Connected_FalseBeforeConnect()
    {
        using var client = new TcpFramedClient(new LengthPrefixedFrameCodec());
        Assert.IsFalse(client.Connected);
    }

    [TestMethod]
    public async Task Connected_TrueAfterConnect()
    {
        using var cts = new CancellationTokenSource(TestTimeout);
        var codec = new LengthPrefixedFrameCodec();
        using var server = new TcpFramedServer(new IPEndPoint(IPAddress.Loopback, 0), codec);
        server.Start();
        var port = server.LocalEndPoint.Port;

        var acceptTask = server.AcceptAsync(cts.Token);
        using var client = new TcpFramedClient(codec);
        await client.ConnectAsync("127.0.0.1", port, cts.Token);
        using var connection = await acceptTask;

        Assert.IsTrue(client.Connected);
    }

    [TestMethod]
    public async Task ConnectAsync_UnreachablePort_Throws()
    {
        using var client = new TcpFramedClient(new LengthPrefixedFrameCodec());
        // Port 1 is virtually never accepting connections
        using var cts = new CancellationTokenSource(TestTimeout);

        await Assert.ThrowsExactlyAsync<SocketException>(
            () => client.ConnectAsync("127.0.0.1", 1, cts.Token));
    }

    [TestMethod]
    public async Task ReceiveFrameAsync_AfterRemoteClose_ThrowsEndOfStream()
    {
        using var cts = new CancellationTokenSource(TestTimeout);
        var codec = new LengthPrefixedFrameCodec();
        using var server = new TcpFramedServer(new IPEndPoint(IPAddress.Loopback, 0), codec);
        server.Start();
        var port = server.LocalEndPoint.Port;

        var acceptTask = server.AcceptAsync(cts.Token);
        using var client = new TcpFramedClient(codec);
        await client.ConnectAsync("127.0.0.1", port, cts.Token);
        var connection = await acceptTask;

        connection.Dispose();

        await Assert.ThrowsExactlyAsync<EndOfStreamException>(() => client.ReceiveFrameAsync(cts.Token));
    }

    [TestMethod]
    public void Dispose_TwiceDoesNotThrow()
    {
        var client = new TcpFramedClient(new LengthPrefixedFrameCodec());
        client.Dispose();
        client.Dispose();
    }
}

[TestClass]
public sealed class TcpFramedServerGapTests
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(5);

    [TestMethod]
    public async Task AcceptAsync_PreCancelledToken_Throws()
    {
        var codec = new LengthPrefixedFrameCodec();
        using var server = new TcpFramedServer(new IPEndPoint(IPAddress.Loopback, 0), codec);
        server.Start();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() => server.AcceptAsync(cts.Token));
    }

    [TestMethod]
    public async Task MultipleSequentialClients_AllAccepted()
    {
        using var cts = new CancellationTokenSource(TestTimeout);
        var codec = new LengthPrefixedFrameCodec();
        using var server = new TcpFramedServer(new IPEndPoint(IPAddress.Loopback, 0), codec);
        server.Start();
        var port = server.LocalEndPoint.Port;

        for (var i = 0; i < 3; i++)
        {
            var acceptTask = server.AcceptAsync(cts.Token);
            using var c = new TcpFramedClient(codec);
            await c.ConnectAsync("127.0.0.1", port, cts.Token);
            using var conn = await acceptTask;
            Assert.IsTrue(c.Connected);
        }
    }
}

[TestClass]
public sealed class UdpDatagramClientGapTests
{
    [TestMethod]
    public void IPEndPointConstructor_BindsToProvidedAddress()
    {
        using var udp = new UdpDatagramClient(new IPEndPoint(IPAddress.Loopback, 0));
        Assert.IsNotNull(udp.LocalEndPoint);
        Assert.AreEqual(IPAddress.Loopback, udp.LocalEndPoint!.Address);
    }

    [TestMethod]
    public void DefaultConstructor_BindsEphemeralPort()
    {
        using var udp = new UdpDatagramClient();
        Assert.IsNotNull(udp.LocalEndPoint);
        Assert.IsGreaterThan(0, udp.LocalEndPoint!.Port);
    }

    [TestMethod]
    public async Task SendAsync_ReturnsBytesTransferred()
    {
        using var receiver = new UdpDatagramClient(0);
        using var sender = new UdpDatagramClient();
        var payload = new byte[] { 0xAA, 0xBB, 0xCC, 0xDD };

        var sent = await sender.SendAsync(payload, new IPEndPoint(IPAddress.Loopback, receiver.LocalEndPoint!.Port));

        Assert.AreEqual(payload.Length, sent);
    }

    [TestMethod]
    public async Task EmptyDatagram_RoundTrips()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var receiver = new UdpDatagramClient(0);
        using var sender = new UdpDatagramClient();

        var receiveTask = receiver.ReceiveAsync(cts.Token);
        await sender.SendAsync(ReadOnlyMemory<byte>.Empty, new IPEndPoint(IPAddress.Loopback, receiver.LocalEndPoint!.Port), cts.Token);

        var result = await receiveTask;
        Assert.IsEmpty(result.Buffer);
    }

    [TestMethod]
    public void Dispose_TwiceDoesNotThrow()
    {
        var udp = new UdpDatagramClient(0);
        udp.Dispose();
        udp.Dispose();
    }
}
