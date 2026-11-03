using System.Net;
using YhLibrary.Framing;

namespace YhLibrary.Sockets.Tests;

[TestClass]
public sealed class TcpFramedTests
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(5);

    [TestMethod]
    public async Task ClientToServer_SendAndReceiveSingleFrame()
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

        await client.SendFrameAsync(new byte[] { 0xDE, 0xAD, 0xBE, 0xEF }, cts.Token);
        var received = await connection.ReceiveFrameAsync(cts.Token);

        CollectionAssert.AreEqual(new byte[] { 0xDE, 0xAD, 0xBE, 0xEF }, received);
    }

    [TestMethod]
    public async Task ServerToClient_SendAndReceive()
    {
        using var cts = new CancellationTokenSource(TestTimeout);
        var codec = new DelimiterFrameCodec((byte)'\n');

        using var server = new TcpFramedServer(new IPEndPoint(IPAddress.Loopback, 0), codec);
        server.Start();
        var port = server.LocalEndPoint.Port;

        var acceptTask = server.AcceptAsync(cts.Token);
        using var client = new TcpFramedClient(codec);
        await client.ConnectAsync("127.0.0.1", port, cts.Token);
        using var connection = await acceptTask;

        await connection.SendFrameAsync(new byte[] { 0x01, 0x02 }, cts.Token);
        var received = await client.ReceiveFrameAsync(cts.Token);

        CollectionAssert.AreEqual(new byte[] { 0x01, 0x02 }, received);
    }

    [TestMethod]
    public async Task MultipleFramesInSequence_AllArrive()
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

        await client.SendFrameAsync(new byte[] { 0x11 }, cts.Token);
        await client.SendFrameAsync(new byte[] { 0x22, 0x23 }, cts.Token);
        await client.SendFrameAsync(new byte[] { 0x33 }, cts.Token);

        CollectionAssert.AreEqual(new byte[] { 0x11 }, await connection.ReceiveFrameAsync(cts.Token));
        CollectionAssert.AreEqual(new byte[] { 0x22, 0x23 }, await connection.ReceiveFrameAsync(cts.Token));
        CollectionAssert.AreEqual(new byte[] { 0x33 }, await connection.ReceiveFrameAsync(cts.Token));
    }

    [TestMethod]
    public void Frames_BeforeConnect_Throws()
    {
        var client = new TcpFramedClient(new LengthPrefixedFrameCodec());
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = client.Frames);
    }

    [TestMethod]
    public async Task LocalEndPoint_ReflectsBoundPort()
    {
        var codec = new LengthPrefixedFrameCodec();
        using var server = new TcpFramedServer(new IPEndPoint(IPAddress.Loopback, 0), codec);
        server.Start();

        Assert.IsGreaterThan(0, server.LocalEndPoint.Port);
        Assert.AreEqual(IPAddress.Loopback, server.LocalEndPoint.Address);
        await Task.CompletedTask;
    }
}
