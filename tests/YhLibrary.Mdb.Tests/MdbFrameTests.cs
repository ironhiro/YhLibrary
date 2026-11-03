namespace YhLibrary.Mdb.Tests;

[TestClass]
public sealed class MdbFrameTests
{
    [TestMethod]
    public void ToBytes_ProducesAddressDataChecksum()
    {
        var frame = new MdbFrame(MdbPeripheralAddress.BillValidator, new byte[] { 0x05, 0x01 });
        var bytes = frame.ToBytes();

        // address=0x30, data=0x05 0x01, checksum=0x36
        CollectionAssert.AreEqual(new byte[] { 0x30, 0x05, 0x01, 0x36 }, bytes);
    }

    [TestMethod]
    public void ToBytes_AddressOnlyFrame()
    {
        var frame = new MdbFrame(MdbPeripheralAddress.CoinChanger, ReadOnlyMemory<byte>.Empty);
        var bytes = frame.ToBytes();

        // address=0x08, no data, checksum=0x08
        CollectionAssert.AreEqual(new byte[] { 0x08, 0x08 }, bytes);
    }

    [TestMethod]
    public void FromBytes_RoundTripsValidFrame()
    {
        var original = new MdbFrame(MdbPeripheralAddress.BillValidator, new byte[] { 0x05, 0x01 });
        var bytes = original.ToBytes();
        var parsed = MdbFrame.FromBytes(bytes);

        Assert.AreEqual(original, parsed);
        Assert.AreEqual(0x30, parsed.Address);
        CollectionAssert.AreEqual(new byte[] { 0x05, 0x01 }, parsed.Data.ToArray());
    }

    [TestMethod]
    public void FromBytes_ThrowsOnChecksumMismatch()
    {
        var ex = Assert.ThrowsExactly<MdbChecksumException>(
            () => _ = MdbFrame.FromBytes([0x30, 0x05, 0x01, 0xFF]));

        Assert.AreEqual(0xFF, ex.Received);
        Assert.AreEqual(0x36, ex.Expected);
    }

    [TestMethod]
    public void FromBytes_ThrowsOnTooShort()
    {
        Assert.ThrowsExactly<ArgumentException>(() => _ = MdbFrame.FromBytes([0x30]));
    }

    [TestMethod]
    public void Checksum_MatchesSumOfAddressAndData()
    {
        var frame = new MdbFrame(0xAB, new byte[] { 0x10, 0x20 });
        Assert.AreEqual((byte)(0xAB + 0x10 + 0x20), frame.Checksum);
    }

    [TestMethod]
    public void Equals_ReturnsTrueForSameAddressAndData()
    {
        var a = new MdbFrame(0x08, new byte[] { 0x01, 0x02 });
        var b = new MdbFrame(0x08, new byte[] { 0x01, 0x02 });

        Assert.AreEqual(a, b);
        Assert.IsTrue(a == b);
    }

    [TestMethod]
    public void Equals_ReturnsFalseForDifferentData()
    {
        var a = new MdbFrame(0x08, new byte[] { 0x01, 0x02 });
        var b = new MdbFrame(0x08, new byte[] { 0x01, 0x03 });

        Assert.AreNotEqual(a, b);
    }
}
