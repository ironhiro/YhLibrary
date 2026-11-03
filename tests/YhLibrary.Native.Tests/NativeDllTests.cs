using System.Runtime.InteropServices;

namespace YhLibrary.Native.Tests;

[TestClass]
public sealed class NativeDllTests
{
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint GetCurrentProcessIdDelegate();

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint GetCurrentThreadIdDelegate();

    [TestMethod]
    public void Constructor_LoadsExistingLibrary()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Windows-only test");
            return;
        }

        using var lib = new NativeDll("kernel32.dll");
        Assert.AreEqual("kernel32.dll", lib.Name);
        Assert.AreNotEqual(IntPtr.Zero, lib.Handle);
    }

    [TestMethod]
    public void Constructor_ThrowsOnMissingLibrary()
    {
        Assert.ThrowsExactly<DllNotFoundException>(() => _ = new NativeDll("does_not_exist_12345.dll"));
    }

    [TestMethod]
    public void GetFunction_ResolvesAndInvokesExport()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Windows-only test");
            return;
        }

        using var lib = new NativeDll("kernel32.dll");
        var getPid = lib.GetFunction<GetCurrentProcessIdDelegate>("GetCurrentProcessId");
        var pid = getPid();

        Assert.AreEqual((uint)Environment.ProcessId, pid);
    }

    [TestMethod]
    public void GetFunction_ThrowsOnUnknownExport()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Windows-only test");
            return;
        }

        using var lib = new NativeDll("kernel32.dll");
        Assert.ThrowsExactly<EntryPointNotFoundException>(
            () => _ = lib.GetFunction<GetCurrentProcessIdDelegate>("ThisExportDoesNotExist"));
    }

    [TestMethod]
    public void TryGetFunction_ReturnsTrueAndDelegateForValidExport()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Windows-only test");
            return;
        }

        using var lib = new NativeDll("kernel32.dll");
        Assert.IsTrue(lib.TryGetFunction<GetCurrentThreadIdDelegate>("GetCurrentThreadId", out var func));
        Assert.IsNotNull(func);
        Assert.IsGreaterThan(0u, func());
    }

    [TestMethod]
    public void TryGetFunction_ReturnsFalseForUnknownExport()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Windows-only test");
            return;
        }

        using var lib = new NativeDll("kernel32.dll");
        Assert.IsFalse(lib.TryGetFunction<GetCurrentProcessIdDelegate>("Bogus", out var func));
        Assert.IsNull(func);
    }

    [TestMethod]
    public void Dispose_ReleasesHandleAndAccessThrows()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Windows-only test");
            return;
        }

        var lib = new NativeDll("kernel32.dll");
        lib.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = lib.Handle);
    }
}

[TestClass]
public sealed class NativeDllBindingTests
{
    private sealed class Kernel32Binding : NativeDllBinding
    {
        public Kernel32Binding() : base("kernel32.dll") { }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate uint GetCurrentProcessIdDelegate();

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate uint GetCurrentThreadIdDelegate();

        public GetCurrentProcessIdDelegate GetCurrentProcessId => GetCached<GetCurrentProcessIdDelegate>();
        public GetCurrentThreadIdDelegate GetCurrentThreadId => GetCached<GetCurrentThreadIdDelegate>();
    }

    [TestMethod]
    public void Properties_AutoResolveByCallerMemberName()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Windows-only test");
            return;
        }

        using var k32 = new Kernel32Binding();
        var pid = k32.GetCurrentProcessId();
        var tid = k32.GetCurrentThreadId();

        Assert.AreEqual((uint)Environment.ProcessId, pid);
        Assert.IsGreaterThan(0u, tid);
    }

    [TestMethod]
    public void RepeatedAccess_ReturnsSameCachedDelegate()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Windows-only test");
            return;
        }

        using var k32 = new Kernel32Binding();
        var first = k32.GetCurrentProcessId;
        var second = k32.GetCurrentProcessId;

        Assert.AreSame(first, second);
    }

    [TestMethod]
    public void LibraryName_ExposesLoadedLibrary()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Windows-only test");
            return;
        }

        using var k32 = new Kernel32Binding();
        Assert.AreEqual("kernel32.dll", k32.LibraryName);
    }
}
