namespace YhLibrary.Framing.Tests;

[TestClass]
public sealed class FramedStreamClientTests
{
    [TestMethod]
    public async Task SendFrameAsync_WritesEncodedFrameToStream()
    {
        var stream = new DuplexMemoryStream();
        var client = new FramedStreamClient(stream, new DelimiterFrameCodec((byte)'\n'));

        await client.SendFrameAsync(new byte[] { 0x01, 0x02, 0x03 });

        CollectionAssert.AreEqual(new byte[] { 0x01, 0x02, 0x03, (byte)'\n' }, stream.Written);
    }

    [TestMethod]
    public async Task ReceiveFrameAsync_DecodesFrameFromStream()
    {
        var stream = new DuplexMemoryStream();
        stream.EnqueueRead(0x01, 0x02, 0x03, (byte)'\n');
        var client = new FramedStreamClient(stream, new DelimiterFrameCodec((byte)'\n'));

        var payload = await client.ReceiveFrameAsync();

        CollectionAssert.AreEqual(new byte[] { 0x01, 0x02, 0x03 }, payload);
    }

    [TestMethod]
    public async Task ReceiveFrameAsync_HandlesMultipleFramesInBuffer()
    {
        var stream = new DuplexMemoryStream();
        stream.EnqueueRead(0xAA, (byte)'\n', 0xBB, 0xCC, (byte)'\n');
        var client = new FramedStreamClient(stream, new DelimiterFrameCodec((byte)'\n'));

        var first = await client.ReceiveFrameAsync();
        var second = await client.ReceiveFrameAsync();

        CollectionAssert.AreEqual(new byte[] { 0xAA }, first);
        CollectionAssert.AreEqual(new byte[] { 0xBB, 0xCC }, second);
    }

    [TestMethod]
    public async Task ReceiveFrameAsync_ThrowsOnStreamEnd()
    {
        var stream = new DuplexMemoryStream();
        stream.EnqueueRead(0x01, 0x02);
        var client = new FramedStreamClient(stream, new DelimiterFrameCodec((byte)'\n'));

        await Assert.ThrowsExactlyAsync<EndOfStreamException>(() => client.ReceiveFrameAsync());
    }

    [TestMethod]
    public async Task ReceiveFrameAsync_LengthPrefixedRoundtrip()
    {
        var stream = new DuplexMemoryStream();
        var codec = new LengthPrefixedFrameCodec();
        var encoded = codec.Encode([0xDE, 0xAD, 0xBE, 0xEF]);
        stream.EnqueueRead(encoded);
        var client = new FramedStreamClient(stream, codec);

        var payload = await client.ReceiveFrameAsync();

        CollectionAssert.AreEqual(new byte[] { 0xDE, 0xAD, 0xBE, 0xEF }, payload);
    }

    [TestMethod]
    public async Task ReceiveFrameAsync_FixedSizeRoundtrip()
    {
        var stream = new DuplexMemoryStream();
        stream.EnqueueRead(0x11, 0x22, 0x33, 0x44, 0x55);
        var client = new FramedStreamClient(stream, new FixedSizeFrameCodec(size: 5));

        var payload = await client.ReceiveFrameAsync();

        CollectionAssert.AreEqual(new byte[] { 0x11, 0x22, 0x33, 0x44, 0x55 }, payload);
    }
}
