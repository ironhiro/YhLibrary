using System.Text;

namespace YhLibrary.Serialization.Tests;

/// <summary>
/// Verifies the helper logic that lives in SerializationTab.xaml.cs
/// (FormatHex / ParseHex / round-trip flow) without launching WPF.
/// Extracted verbatim from the tab's private static methods.
/// </summary>
[TestClass]
public sealed class DemoGlueVerificationTests
{
    // ---------- helpers mirrored from SerializationTab ----------

    private static string FormatHex(byte[] data)
    {
        var sb = new StringBuilder();
        sb.Append($"[{data.Length} bytes]\n");
        for (var i = 0; i < data.Length; i++)
        {
            sb.Append($"{data[i]:X2}");
            sb.Append((i + 1) % 16 == 0 ? '\n' : ' ');
        }
        return sb.ToString();
    }

    private static byte[] ParseHex(string input)
    {
        var hexOnly = string.Concat(input
            .Split('\n')
            .Where(line => !line.TrimStart().StartsWith('['))
            .SelectMany(line => line.Where(c => !char.IsWhiteSpace(c))));

        if (hexOnly.Length % 2 != 0)
            throw new FormatException($"hex input has odd length ({hexOnly.Length}); expected pairs");

        var bytes = new byte[hexOnly.Length / 2];
        for (var i = 0; i < bytes.Length; i++)
            bytes[i] = Convert.ToByte(hexOnly.Substring(i * 2, 2), 16);
        return bytes;
    }

    // ---------- SerialTab helpers (also tested here for coverage) ----------

    private static byte[] ParseHexSerial(string input) =>
        input.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
             .Select(s => Convert.ToByte(s, 16))
             .ToArray();

    private static string FormatBytes(byte[] bytes)
    {
        var hex = string.Join(' ', bytes.Select(b => b.ToString("X2")));
        var ascii = new string(bytes.Select(b => b is >= 0x20 and < 0x7F ? (char)b : '.').ToArray());
        return $"[{bytes.Length}] {hex}  |  {ascii}";
    }

    // ---- SerializationTab.FormatHex / ParseHex round-trip ----

    [TestMethod]
    public void FormatHex_ThenParseHex_RoundTripsBytes()
    {
        var original = new byte[] { 0xDE, 0xAD, 0xBE, 0xEF };
        var formatted = FormatHex(original);
        var parsed = ParseHex(formatted);
        CollectionAssert.AreEqual(original, parsed);
    }

    [TestMethod]
    public void FormatHex_HeaderLineIsStripped()
    {
        var data = new byte[] { 0x01, 0x02 };
        var formatted = FormatHex(data);
        Assert.IsTrue(formatted.StartsWith("[2 bytes]"), "Header line expected");
        var parsed = ParseHex(formatted);
        CollectionAssert.AreEqual(data, parsed);
    }

    [TestMethod]
    public void FormatHex_16ByteRow_StartsNewLine()
    {
        // 16 bytes: each pair is 2 chars + 1 separator (space or newline).
        // The 16th byte gets a newline instead of a space, so the data line is
        // "XX XX XX ... XX" = 16*2 + 15 spaces = 47 chars, then a \n starts the next row.
        var data = new byte[16];
        var formatted = FormatHex(data);
        var lines = formatted.Split('\n');
        // lines[0] = header "[16 bytes]", lines[1] = the one data row (47 chars), lines[2] = ""
        Assert.AreEqual(3, lines.Length, $"Expected header+datarow+empty, got {lines.Length} lines");
        Assert.AreEqual(47, lines[1].Length, $"16 pairs + 15 spaces = 47 chars; got {lines[1].Length}");
    }

    [TestMethod]
    public void ParseHex_OddLengthInput_ThrowsFormatException()
    {
        Assert.ThrowsExactly<FormatException>(() => ParseHex("ABC"));
    }

    [TestMethod]
    public void ParseHex_EmptyInput_ReturnsEmptyArray()
    {
        var result = ParseHex("");
        Assert.AreEqual(0, result.Length);
    }

    // ---- SerializationTab Protobuf round-trip via glue ----

    [TestMethod]
    public void Protobuf_FormatHexRoundTrip_ViaGlue()
    {
        var sut = new ProtobufSerializer();
        var original = "Alice/30";
        var bytes = sut.Serialize(original);
        var formatted = FormatHex(bytes);
        var parsed = ParseHex(formatted);
        var decoded = sut.Deserialize<string>(parsed);
        Assert.AreEqual(original, decoded);
    }

    // ---- SerializationTab MessagePack round-trip via glue ----

    public class Person
    {
        public string Name { get; set; } = string.Empty;
        public int Age { get; set; }
    }

    [TestMethod]
    public void MessagePack_FormatHexRoundTrip_ViaGlue()
    {
        var sut = new MessagePackSerializer();
        var original = new Person { Name = "Alice", Age = 30 };
        var bytes = sut.Serialize(original);
        var formatted = FormatHex(bytes);
        var parsed = ParseHex(formatted);
        var decoded = sut.Deserialize<Person>(parsed);
        Assert.IsNotNull(decoded);
        Assert.AreEqual("Alice", decoded.Name);
        Assert.AreEqual(30, decoded.Age);
    }

    // ---- SerialTab ParseHex / FormatBytes ----

    [TestMethod]
    public void SerialTab_ParseHex_SpaceSeparated_Works()
    {
        var bytes = ParseHexSerial("DE AD BE EF");
        CollectionAssert.AreEqual(new byte[] { 0xDE, 0xAD, 0xBE, 0xEF }, bytes);
    }

    [TestMethod]
    public void SerialTab_FormatBytes_PrintableChars_ArePreserved()
    {
        var bytes = Encoding.ASCII.GetBytes("Hi");
        var result = FormatBytes(bytes);
        Assert.IsTrue(result.Contains("Hi"), $"Printable chars should appear verbatim; got: {result}");
    }

    [TestMethod]
    public void SerialTab_FormatBytes_NonPrintable_ReplacedWithDot()
    {
        var bytes = new byte[] { 0x00, 0x01, 0x7F, 0x80 };
        var result = FormatBytes(bytes);
        // ASCII section should be all dots for non-printable bytes
        var asciiPart = result.Split("  |  ")[1];
        Assert.AreEqual("....", asciiPart);
    }
}
