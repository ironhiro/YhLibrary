namespace YhLibrary.Mdb.Tests;

[TestClass]
public sealed class MdbChecksumTests
{
    [TestMethod]
    public void Calculate_SumsBytesModulo256()
    {
        var checksum = MdbChecksum.Calculate([0x10, 0x20, 0x30]);
        Assert.AreEqual((byte)0x60, checksum);
    }

    [TestMethod]
    public void Calculate_WrapsAt256()
    {
        // 0xFF + 0x02 = 0x101 -> low byte 0x01
        var checksum = MdbChecksum.Calculate([0xFF, 0x02]);
        Assert.AreEqual((byte)0x01, checksum);
    }

    [TestMethod]
    public void Calculate_EmptyBufferIsZero()
    {
        var checksum = MdbChecksum.Calculate(ReadOnlySpan<byte>.Empty);
        Assert.AreEqual((byte)0x00, checksum);
    }

    [TestMethod]
    public void Calculate_AddressPlusDataMatchesCombinedSum()
    {
        var withAddress = MdbChecksum.Calculate(0x30, [0x05, 0x01]);
        var combined = MdbChecksum.Calculate([0x30, 0x05, 0x01]);
        Assert.AreEqual(combined, withAddress);
    }
}
