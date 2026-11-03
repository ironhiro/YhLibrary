namespace YhLibrary.Native.Tests;

[TestClass]
public sealed class NativeBufferTests
{
    [TestMethod]
    public void Constructor_AllocatesAndExposesPtrAndSize()
    {
        using var buf = new NativeBuffer(64);
        Assert.AreEqual(64, buf.Size);
        Assert.AreNotEqual(IntPtr.Zero, buf.Ptr);
    }

    [TestMethod]
    public void Constructor_ThrowsOnZeroOrNegativeSize()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new NativeBuffer(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new NativeBuffer(-1));
    }

    [TestMethod]
    public void CopyFrom_ThenToArray_RoundTrips()
    {
        using var buf = new NativeBuffer(4);
        buf.CopyFrom([0xDE, 0xAD, 0xBE, 0xEF]);

        CollectionAssert.AreEqual(new byte[] { 0xDE, 0xAD, 0xBE, 0xEF }, buf.ToArray());
    }

    [TestMethod]
    public void CopyFrom_ThrowsWhenSourceLargerThanBuffer()
    {
        using var buf = new NativeBuffer(2);
        Assert.ThrowsExactly<ArgumentException>(() => buf.CopyFrom([0x01, 0x02, 0x03]));
    }

    [TestMethod]
    public void AsSpan_AllowsReadAndWrite()
    {
        using var buf = new NativeBuffer(4);
        var span = buf.AsSpan();
        span[0] = 0xAA;
        span[1] = 0xBB;
        span[2] = 0xCC;
        span[3] = 0xDD;

        CollectionAssert.AreEqual(new byte[] { 0xAA, 0xBB, 0xCC, 0xDD }, buf.ToArray());
    }

    [TestMethod]
    public void Dispose_ReleasesAndPtrAccessThrows()
    {
        var buf = new NativeBuffer(4);
        buf.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = buf.Ptr);
    }

    [TestMethod]
    public void Dispose_IsIdempotent()
    {
        var buf = new NativeBuffer(4);
        buf.Dispose();
        buf.Dispose();
    }
}
