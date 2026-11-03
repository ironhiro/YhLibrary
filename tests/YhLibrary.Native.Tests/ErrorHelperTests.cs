using System.Runtime.InteropServices;

namespace YhLibrary.Native.Tests;

[TestClass]
public sealed class NativeExceptionTests
{
    [TestMethod]
    public void Message_IncludesLibraryAndFunctionAndHexErrorCode()
    {
        var ex = new NativeException("boom", unchecked((int)0x80004005), "vendor.dll", "Vendor_Init");

        StringAssert.Contains(ex.Message, "boom");
        StringAssert.Contains(ex.Message, "vendor.dll!Vendor_Init");
        StringAssert.Contains(ex.Message, "0x80004005");
    }

    [TestMethod]
    public void Properties_AreExposed()
    {
        var ex = new NativeException("boom", 42, "lib", "func");

        Assert.AreEqual(42, ex.ErrorCode);
        Assert.AreEqual("lib", ex.LibraryName);
        Assert.AreEqual("func", ex.FunctionName);
    }

    [TestMethod]
    public void Message_OmitsLocationWhenNoLibraryOrFunction()
    {
        var ex = new NativeException("boom", 1);
        Assert.DoesNotContain("[", ex.Message);
    }
}

[TestClass]
public sealed class Win32HelperTests
{
    [TestMethod]
    public void ThrowIfFailed_DoesNotThrowOnZero()
    {
        Win32Helper.ThrowIfFailed(0);
    }

    [TestMethod]
    public void ThrowIfFailed_ThrowsOnNonZero()
    {
        var ex = Assert.ThrowsExactly<NativeException>(() => Win32Helper.ThrowIfFailed(5, "OpenFile"));
        Assert.AreEqual(5, ex.ErrorCode);
        Assert.AreEqual("OpenFile", ex.FunctionName);
    }

    [TestMethod]
    public void CheckBool_DoesNotThrowOnTrue()
    {
        Win32Helper.CheckBool(true);
    }

    [TestMethod]
    public void CheckBool_ThrowsOnFalseAndCapturesLastError()
    {
        Marshal.SetLastPInvokeError(123);
        var ex = Assert.ThrowsExactly<NativeException>(() => Win32Helper.CheckBool(false, "SomeApi"));
        Assert.AreEqual(123, ex.ErrorCode);
        Assert.AreEqual("SomeApi", ex.FunctionName);
    }
}

[TestClass]
public sealed class HresultTests
{
    private const int S_OK = 0;
    private const int E_FAIL = unchecked((int)0x80004005);

    [TestMethod]
    public void Succeeded_TrueForZeroAndPositive()
    {
        Assert.IsTrue(Hresult.Succeeded(S_OK));
        Assert.IsTrue(Hresult.Succeeded(1));
    }

    [TestMethod]
    public void Failed_TrueForNegative()
    {
        Assert.IsTrue(Hresult.Failed(E_FAIL));
        Assert.IsFalse(Hresult.Failed(S_OK));
    }

    [TestMethod]
    public void ThrowIfFailed_DoesNotThrowOnSuccess()
    {
        Hresult.ThrowIfFailed(S_OK);
    }

    [TestMethod]
    public void ThrowIfFailed_ThrowsOnFailure()
    {
        Assert.ThrowsExactly<COMException>(() => Hresult.ThrowIfFailed(E_FAIL));
    }
}
