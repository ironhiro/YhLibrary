namespace YhLibrary.Framing.Tests;

[TestClass]
public sealed class FramedStreamClientGapTests
{
    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void Constructor_InvalidBufferSize_Throws(int bufferSize)
    {
        var stream = new DuplexMemoryStream();
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => _ = new FramedStreamClient(stream, new DelimiterFrameCodec((byte)'\n'), bufferSize));
    }

    [TestMethod]
    public async Task ReceiveFrameAsync_BufferExhaustedWithoutDelimiter_Throws()
    {
        var stream = new DuplexMemoryStream();
        stream.EnqueueRead(new byte[] { 0x01, 0x02, 0x03, 0x04 });
        var client = new FramedStreamClient(stream, new DelimiterFrameCodec((byte)'\n'), bufferSize: 4);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => client.ReceiveFrameAsync());
    }

    [TestMethod]
    public async Task ReceiveFrameAsync_AssemblesAcrossMultipleReads()
    {
        var stream = new DuplexMemoryStream();
        stream.EnqueueRead(0x01, 0x02);
        var client = new FramedStreamClient(stream, new DelimiterFrameCodec((byte)'\n'));

        var receiveTask = client.ReceiveFrameAsync();

        stream.EnqueueRead(0x03, (byte)'\n');
        var payload = await receiveTask;

        CollectionAssert.AreEqual(new byte[] { 0x01, 0x02, 0x03 }, payload);
    }

    [TestMethod]
    public async Task SendFrameAsync_PreCancelledToken_Throws()
    {
        var stream = new DuplexMemoryStream();
        var client = new FramedStreamClient(stream, new DelimiterFrameCodec((byte)'\n'));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsExactlyAsync<TaskCanceledException>(
            () => client.SendFrameAsync(new byte[] { 0x01 }, cts.Token));
    }

    [TestMethod]
    public async Task ReceiveFrameAsync_PreCancelledToken_Throws()
    {
        var stream = new DuplexMemoryStream();
        var client = new FramedStreamClient(stream, new DelimiterFrameCodec((byte)'\n'));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsExactlyAsync<TaskCanceledException>(() => client.ReceiveFrameAsync(cts.Token));
    }

    [TestMethod]
    public async Task ReceiveFrameAsync_LengthPrefixed_AssemblesAcrossReads()
    {
        var stream = new DuplexMemoryStream();
        var codec = new LengthPrefixedFrameCodec();
        stream.EnqueueRead(0x00);
        var client = new FramedStreamClient(stream, codec);

        var receiveTask = client.ReceiveFrameAsync();
        stream.EnqueueRead(0x03, 0xAA);
        stream.EnqueueRead(0xBB, 0xCC);

        var payload = await receiveTask;
        CollectionAssert.AreEqual(new byte[] { 0xAA, 0xBB, 0xCC }, payload);
    }
}
