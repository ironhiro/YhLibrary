using System.Runtime.InteropServices;
using System.Text;

namespace YhLibrary.Native.Tests;

[TestClass]
public sealed class Utf8StringPinTests
{
    [TestMethod]
    public void Constructor_EncodesUtf8WithNullTerminator()
    {
        using var pin = new Utf8StringPin("hi");

        Assert.AreEqual(3, pin.ByteLength); // "hi" + \0

        var bytes = new byte[pin.ByteLength];
        Marshal.Copy(pin.Ptr, bytes, 0, bytes.Length);
        CollectionAssert.AreEqual(new byte[] { (byte)'h', (byte)'i', 0x00 }, bytes);
    }

    [TestMethod]
    public void Constructor_HandlesMultiByteCharacters()
    {
        using var pin = new Utf8StringPin("한");
        var expected = Encoding.UTF8.GetBytes("한");

        Assert.AreEqual(expected.Length + 1, pin.ByteLength);

        var bytes = new byte[pin.ByteLength];
        Marshal.Copy(pin.Ptr, bytes, 0, bytes.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], bytes[i]);
        }
        Assert.AreEqual((byte)0, bytes[^1]);
    }

    [TestMethod]
    public void Constructor_HandlesEmptyString()
    {
        using var pin = new Utf8StringPin(string.Empty);
        Assert.AreEqual(1, pin.ByteLength); // just the null terminator

        var bytes = new byte[pin.ByteLength];
        Marshal.Copy(pin.Ptr, bytes, 0, bytes.Length);
        Assert.AreEqual((byte)0, bytes[0]);
    }

    [TestMethod]
    public void Ptr_IsStableAcrossReads()
    {
        using var pin = new Utf8StringPin("stable");
        var first = pin.Ptr;
        var second = pin.Ptr;
        Assert.AreEqual(first, second);
    }

    [TestMethod]
    public void Dispose_ReleasesAndPtrAccessThrows()
    {
        var pin = new Utf8StringPin("x");
        pin.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = pin.Ptr);
    }

    [TestMethod]
    public void Constructor_ThrowsOnNull()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new Utf8StringPin(null!));
    }
}
