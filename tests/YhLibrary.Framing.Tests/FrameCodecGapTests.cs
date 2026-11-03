namespace YhLibrary.Framing.Tests;

[TestClass]
public sealed class DelimiterFrameCodecGapTests
{
    [TestMethod]
    public void Constructor_EmptyDelimiter_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => _ = new DelimiterFrameCodec(Array.Empty<byte>()));
    }

    [TestMethod]
    public void Constructor_ClonesDelimiter_MutationDoesNotAffectCodec()
    {
        var delimiter = new byte[] { 0x0D, 0x0A };
        var codec = new DelimiterFrameCodec(delimiter);
        delimiter[0] = 0xFF;

        var frame = codec.Encode([0xAB]);
        CollectionAssert.AreEqual(new byte[] { 0xAB, 0x0D, 0x0A }, frame);
    }

    [TestMethod]
    public void Encode_EmptyPayload_ReturnsDelimiterOnly()
    {
        var codec = new DelimiterFrameCodec((byte)'\n');
        var frame = codec.Encode([]);
        CollectionAssert.AreEqual(new byte[] { (byte)'\n' }, frame);
    }

    [TestMethod]
    public void TryDecode_EmptyBuffer_Incomplete()
    {
        var codec = new DelimiterFrameCodec((byte)'\n');
        var result = codec.TryDecode([]);
        Assert.IsFalse(result.IsComplete);
    }

    [TestMethod]
    public void TryDecode_DelimiterAtIndexZero_EmptyPayload()
    {
        var codec = new DelimiterFrameCodec((byte)'\n');
        var result = codec.TryDecode([(byte)'\n', 0xAA]);

        Assert.IsTrue(result.IsComplete);
        CollectionAssert.AreEqual(Array.Empty<byte>(), result.Payload);
        Assert.AreEqual(1, result.Consumed);
    }

    [TestMethod]
    public void TryDecode_MultiByteDelimiter_ConsumedIncludesFullDelimiter()
    {
        var codec = new DelimiterFrameCodec([0x0D, 0x0A]);
        var result = codec.TryDecode([0xAB, 0xCD, 0x0D, 0x0A, 0xEE]);

        Assert.IsTrue(result.IsComplete);
        CollectionAssert.AreEqual(new byte[] { 0xAB, 0xCD }, result.Payload);
        Assert.AreEqual(4, result.Consumed);
    }
}

[TestClass]
public sealed class LengthPrefixedFrameCodecGapTests
{
    [TestMethod]
    [DataRow(0)]
    [DataRow(3)]
    [DataRow(8)]
    public void Constructor_InvalidPrefixLength_Throws(int prefixLength)
    {
        Assert.ThrowsExactly<ArgumentException>(() => _ = new LengthPrefixedFrameCodec(prefixLength));
    }

    [TestMethod]
    public void OneBytePrefix_PayloadOverflow_Throws()
    {
        var codec = new LengthPrefixedFrameCodec(prefixLength: 1);
        var payload = new byte[256];
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => codec.Encode(payload));
    }

    [TestMethod]
    public void FourBytePrefix_BigEndian_RoundTrips()
    {
        var codec = new LengthPrefixedFrameCodec(prefixLength: 4, bigEndian: true);
        var frame = codec.Encode([0xDE, 0xAD, 0xBE, 0xEF]);
        CollectionAssert.AreEqual(new byte[] { 0x00, 0x00, 0x00, 0x04, 0xDE, 0xAD, 0xBE, 0xEF }, frame);

        var result = codec.TryDecode(frame);
        Assert.IsTrue(result.IsComplete);
        CollectionAssert.AreEqual(new byte[] { 0xDE, 0xAD, 0xBE, 0xEF }, result.Payload);
        Assert.AreEqual(8, result.Consumed);
    }

    [TestMethod]
    public void TwoBytePrefix_LittleEndian_DecodesCorrectly()
    {
        var codec = new LengthPrefixedFrameCodec(prefixLength: 2, bigEndian: false);
        var result = codec.TryDecode([0x03, 0x00, 0x01, 0x02, 0x03]);

        Assert.IsTrue(result.IsComplete);
        CollectionAssert.AreEqual(new byte[] { 0x01, 0x02, 0x03 }, result.Payload);
    }

    [TestMethod]
    public void ZeroLengthPayload_RoundTrips()
    {
        var codec = new LengthPrefixedFrameCodec();
        var frame = codec.Encode([]);
        var result = codec.TryDecode(frame);

        Assert.IsTrue(result.IsComplete);
        CollectionAssert.AreEqual(Array.Empty<byte>(), result.Payload);
        Assert.AreEqual(2, result.Consumed);
    }

    [TestMethod]
    public void TryDecode_EmptyBuffer_Incomplete()
    {
        var codec = new LengthPrefixedFrameCodec();
        var result = codec.TryDecode([]);
        Assert.IsFalse(result.IsComplete);
    }
}

[TestClass]
public sealed class FixedSizeFrameCodecGapTests
{
    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void Constructor_InvalidSize_Throws(int size)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new FixedSizeFrameCodec(size));
    }

    [TestMethod]
    public void Encode_ExactLengthPayload_ReturnsCopy()
    {
        var codec = new FixedSizeFrameCodec(size: 3);
        var payload = new byte[] { 0x01, 0x02, 0x03 };
        var frame = codec.Encode(payload);

        CollectionAssert.AreEqual(payload, frame);
        Assert.AreNotSame(payload, frame);
    }

    [TestMethod]
    public void Encode_OversizePayload_Throws()
    {
        var codec = new FixedSizeFrameCodec(size: 2);
        Assert.ThrowsExactly<ArgumentException>(() => codec.Encode([0x01, 0x02, 0x03]));
    }

    [TestMethod]
    public void TryDecode_EmptyBuffer_Incomplete()
    {
        var codec = new FixedSizeFrameCodec(size: 4);
        var result = codec.TryDecode([]);
        Assert.IsFalse(result.IsComplete);
    }

    [TestMethod]
    public void TryDecode_ExactBufferLength_ReturnsFullPayload()
    {
        var codec = new FixedSizeFrameCodec(size: 3);
        var result = codec.TryDecode([0xAA, 0xBB, 0xCC]);

        Assert.IsTrue(result.IsComplete);
        CollectionAssert.AreEqual(new byte[] { 0xAA, 0xBB, 0xCC }, result.Payload);
        Assert.AreEqual(3, result.Consumed);
    }
}
