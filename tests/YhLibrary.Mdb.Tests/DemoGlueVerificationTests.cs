using System.Linq;

namespace YhLibrary.Mdb.Tests;

/// <summary>
/// Verifies helper logic in MdbTab.xaml.cs:
///   BuildFrame (hex data parsing + MdbFrame construction),
///   FormatFrame (address/data/checksum display),
///   OnComputeChecksumClick (calls frame.Checksum and ToBytes()).
/// All extracted verbatim from the tab's private methods.
/// </summary>
[TestClass]
public sealed class MdbTabDemoGlueTests
{
    // --- helpers mirrored from MdbTab ---

    private static MdbFrame BuildFrame(MdbPeripheralAddress address, string hexData)
    {
        var data = string.IsNullOrWhiteSpace(hexData)
            ? Array.Empty<byte>()
            : hexData.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => Convert.ToByte(s, 16))
                .ToArray();
        return new MdbFrame(address, data);
    }

    private static string FormatFrame(MdbFrame frame)
    {
        var data = string.Join(' ', frame.Data.ToArray().Select(b => b.ToString("X2")));
        return $"addr=0x{frame.Address:X2}  data=[{data}]  cks=0x{frame.Checksum:X2}";
    }

    // --- tests ---

    [TestMethod]
    public void BuildFrame_EmptyData_ProducesAddressOnlyFrame()
    {
        var frame = BuildFrame(MdbPeripheralAddress.CoinChanger, "");
        Assert.AreEqual((byte)MdbPeripheralAddress.CoinChanger, frame.Address);
        Assert.AreEqual(0, frame.Data.Length);
    }

    [TestMethod]
    public void BuildFrame_WithHexData_ParsesCorrectly()
    {
        var frame = BuildFrame(MdbPeripheralAddress.BillValidator, "01 02 03");
        CollectionAssert.AreEqual(new byte[] { 0x01, 0x02, 0x03 }, frame.Data.ToArray());
    }

    [TestMethod]
    public void Checksum_AddressOnly_EqualsMdbSpec()
    {
        // CoinChanger = 0x08; checksum of just address = 0x08
        var frame = BuildFrame(MdbPeripheralAddress.CoinChanger, "");
        Assert.AreEqual(0x08, frame.Checksum);
    }

    [TestMethod]
    public void Checksum_WithData_IsLowByteOfSum()
    {
        // address=0x08, data=[0x01,0x02], sum=0x0B, checksum=0x0B
        var frame = BuildFrame(MdbPeripheralAddress.CoinChanger, "01 02");
        Assert.AreEqual(0x0B, frame.Checksum);
    }

    [TestMethod]
    public void ToBytes_IncludesAddressDataChecksum()
    {
        var frame = BuildFrame(MdbPeripheralAddress.CoinChanger, "01");
        var bytes = frame.ToBytes();
        // [address, data..., checksum]
        CollectionAssert.AreEqual(new byte[] { 0x08, 0x01, 0x09 }, bytes);
    }

    [TestMethod]
    public void FormatFrame_ContainsAddressAndChecksum()
    {
        var frame = BuildFrame(MdbPeripheralAddress.CoinChanger, "");
        var result = FormatFrame(frame);
        StringAssert.Contains(result, "addr=0x08");
        StringAssert.Contains(result, "cks=0x08");
    }

    [TestMethod]
    public void FormatFrame_WithData_ShowsDataInHex()
    {
        var frame = BuildFrame(MdbPeripheralAddress.BillValidator, "AA BB");
        var result = FormatFrame(frame);
        StringAssert.Contains(result, "data=[AA BB]");
    }

    [TestMethod]
    public void FormatFrame_EmptyData_ShowsEmptyBrackets()
    {
        var frame = BuildFrame(MdbPeripheralAddress.Display, "");
        var result = FormatFrame(frame);
        StringAssert.Contains(result, "data=[]");
    }

    [TestMethod]
    public void ChecksumLabel_Format_IsCorrect()
    {
        // mirrors OnComputeChecksumClick: $"0x{frame.Checksum:X2}  (full frame: {string.Join(' ', frame.ToBytes()...)})"
        var frame = BuildFrame(MdbPeripheralAddress.CoinChanger, "");
        var label = $"0x{frame.Checksum:X2}  (full frame: {string.Join(' ', frame.ToBytes().Select(b => b.ToString("X2")))})";
        Assert.AreEqual("0x08  (full frame: 08 08)", label);
    }
}
