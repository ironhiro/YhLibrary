using System.Reflection;
using System.Runtime.InteropServices;

namespace YhLibrary.Native.Tests;

[TestClass]
public sealed class NativeBufferGapTests
{
    [TestMethod]
    public void AsSpan_AfterDispose_Throws()
    {
        var buf = new NativeBuffer(8);
        buf.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => buf.AsSpan());
    }

    [TestMethod]
    public void ToArray_AfterDispose_Throws()
    {
        var buf = new NativeBuffer(8);
        buf.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => buf.ToArray());
    }
}

[TestClass]
public sealed class NativeExceptionGapTests
{
    [TestMethod]
    public void Message_LibraryOnly_FormatsLocation()
    {
        var ex = new NativeException("oops", unchecked((int)0x80004005), libraryName: "kernel32.dll");

        StringAssert.Contains(ex.Message, "[kernel32.dll]");
        StringAssert.Contains(ex.Message, "0x80004005");
    }

    [TestMethod]
    public void Message_FunctionOnly_FormatsLocation()
    {
        var ex = new NativeException("oops", unchecked((int)0x80004005), functionName: "DoSomething");

        StringAssert.Contains(ex.Message, "[DoSomething]");
        Assert.DoesNotContain("!", ex.Message);
    }
}

[TestClass]
public sealed class Win32HelperGapTests
{
    [TestMethod]
    public void CheckLastError_NoErrorSet_DoesNotThrow()
    {
        Marshal.SetLastPInvokeError(0);
        Win32Helper.CheckLastError("noop");
    }

    [TestMethod]
    public void CheckLastError_NonZero_Throws()
    {
        Marshal.SetLastPInvokeError(5);
        var ex = Assert.ThrowsExactly<NativeException>(() => Win32Helper.CheckLastError("MyApi"));

        Assert.AreEqual(5, ex.ErrorCode);
        Assert.AreEqual("MyApi", ex.FunctionName);
    }
}

[TestClass]
public sealed class NativeDllAssemblyOverloadTests
{
    [TestMethod]
    public void AssemblyOverload_LoadsKernel32()
    {
        using var dll = new NativeDll("kernel32.dll", typeof(NativeDllAssemblyOverloadTests).Assembly);
        Assert.AreEqual("kernel32.dll", dll.Name);
        Assert.AreNotEqual(IntPtr.Zero, dll.Handle);
    }
}

internal sealed class TestBinding : NativeDllBinding
{
    public TestBinding() : base("kernel32.dll") { }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    public delegate uint GetCurrentProcessIdDelegate();

    public GetCurrentProcessIdDelegate GetCurrentProcessId() => GetCached<GetCurrentProcessIdDelegate>();
}

[TestClass]
public sealed class NativeDllBindingDisposeTests
{
    [TestMethod]
    public void Dispose_ThenInvokeCachedDelegate_DllAccessThrows()
    {
        var binding = new TestBinding();
        binding.GetCurrentProcessId();
        binding.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => binding.GetCurrentProcessId());
    }
}
