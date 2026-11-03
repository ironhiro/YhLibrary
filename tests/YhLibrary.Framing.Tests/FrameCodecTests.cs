namespace YhLibrary.Framing.Tests;

[TestClass]
public sealed class DelimiterFrameCodecTests
{
    [TestMethod]
    public void Encode_AppendsDelimiter()
    {
        var codec = new DelimiterFrameCodec((byte)'\n');
        var frame = codec.Encode([0x01, 0x02, 0x03]);
        CollectionAssert.AreEqual(new byte[] { 0x01, 0x02, 0x03, (byte)'\n' }, frame);
    }

    [TestMethod]
    public void TryDecode_ExtractsPayloadBeforeDelimiter()
    {
        var codec = new DelimiterFrameCodec((byte)'\n');
        var result = codec.TryDecode([0x01, 0x02, 0x03, (byte)'\n']);

        Assert.IsTrue(result.IsComplete);
        CollectionAssert.AreEqual(new byte[] { 0x01, 0x02, 0x03 }, result.Payload);
        Assert.AreEqual(4, result.Consumed);
    }

    [TestMethod]
    public void TryDecode_IncompleteWithoutDelimiter()
    {
        var codec = new DelimiterFrameCodec((byte)'\n');
        var result = codec.TryDecode([0x01, 0x02, 0x03]);
        Assert.IsFalse(result.IsComplete);
    }

    [TestMethod]
    public void TryDecode_StopsAtFirstFrameWhenBufferHasMore()
    {
        var codec = new DelimiterFrameCodec((byte)'\n');
        var result = codec.TryDecode([0x01, (byte)'\n', 0x02, 0x03, (byte)'\n']);
        Assert.IsTrue(result.IsComplete);
        CollectionAssert.AreEqual(new byte[] { 0x01 }, result.Payload);
        Assert.AreEqual(2, result.Consumed);
    }

    [TestMethod]
    public void MultiByteDelimiter_Roundtrips()
    {
        var codec = new DelimiterFrameCodec([0x0D, 0x0A]);
        var frame = codec.Encode([0xAB, 0xCD]);
        var result = codec.TryDecode(frame);

        Assert.IsTrue(result.IsComplete);
        CollectionAssert.AreEqual(new byte[] { 0xAB, 0xCD }, result.Payload);
    }
}

[TestClass]
public sealed class LengthPrefixedFrameCodecTests
{
    [TestMethod]
    public void Encode_PrependsBigEndianLength()
    {
        var codec = new LengthPrefixedFrameCodec(prefixLength: 2, bigEndian: true);
        var frame = codec.Encode([0x01, 0x02, 0x03]);
        CollectionAssert.AreEqual(new byte[] { 0x00, 0x03, 0x01, 0x02, 0x03 }, frame);
    }

    [TestMethod]
    public void Encode_PrependsLittleEndianLength()
    {
        var codec = new LengthPrefixedFrameCodec(prefixLength: 2, bigEndian: false);
        var frame = codec.Encode([0x01, 0x02, 0x03]);
        CollectionAssert.AreEqual(new byte[] { 0x03, 0x00, 0x01, 0x02, 0x03 }, frame);
    }

    [TestMethod]
    public void TryDecode_RoundTrips()
    {
        var codec = new LengthPrefixedFrameCodec();
        var frame = codec.Encode([0xDE, 0xAD, 0xBE, 0xEF]);
        var result = codec.TryDecode(frame);

        Assert.IsTrue(result.IsComplete);
        CollectionAssert.AreEqual(new byte[] { 0xDE, 0xAD, 0xBE, 0xEF }, result.Payload);
        Assert.AreEqual(6, result.Consumed);
    }

    [TestMethod]
    public void TryDecode_IncompleteWhenPayloadShort()
    {
        var codec = new LengthPrefixedFrameCodec();
        var result = codec.TryDecode([0x00, 0x05, 0x01, 0x02]);
        Assert.IsFalse(result.IsComplete);
    }

    [TestMethod]
    public void TryDecode_IncompleteWhenPrefixShort()
    {
        var codec = new LengthPrefixedFrameCodec();
        var result = codec.TryDecode([0x00]);
        Assert.IsFalse(result.IsComplete);
    }

    [TestMethod]
    public void OneBytePrefix_HandlesUpToByteMax()
    {
        var codec = new LengthPrefixedFrameCodec(prefixLength: 1);
        var payload = new byte[10];
        var frame = codec.Encode(payload);
        Assert.HasCount(11, frame);
        Assert.AreEqual(10, frame[0]);
    }
}

[TestClass]
public sealed class FixedSizeFrameCodecTests
{
    [TestMethod]
    public void Encode_RequiresExactSize()
    {
        var codec = new FixedSizeFrameCodec(size: 4);
        Assert.ThrowsExactly<ArgumentException>(() => codec.Encode([0x01, 0x02, 0x03]));
    }

    [TestMethod]
    public void TryDecode_ExtractsExactlyNBytes()
    {
        var codec = new FixedSizeFrameCodec(size: 3);
        var result = codec.TryDecode([0xAA, 0xBB, 0xCC, 0xDD, 0xEE]);

        Assert.IsTrue(result.IsComplete);
        CollectionAssert.AreEqual(new byte[] { 0xAA, 0xBB, 0xCC }, result.Payload);
        Assert.AreEqual(3, result.Consumed);
    }

    [TestMethod]
    public void TryDecode_IncompleteWhenBufferShort()
    {
        var codec = new FixedSizeFrameCodec(size: 4);
        var result = codec.TryDecode([0xAA, 0xBB]);
        Assert.IsFalse(result.IsComplete);
    }
}
