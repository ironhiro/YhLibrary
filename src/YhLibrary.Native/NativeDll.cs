using System.Reflection;
using System.Runtime.InteropServices;

namespace YhLibrary.Native;

public sealed class NativeDll : IDisposable
{
    private IntPtr _handle;

    public NativeDll(string libraryName)
    {
        Name = libraryName;
        _handle = NativeLibrary.Load(libraryName);
    }

    public NativeDll(string libraryName, Assembly assembly, DllImportSearchPath? searchPath = null)
    {
        Name = libraryName;
        _handle = NativeLibrary.Load(libraryName, assembly, searchPath);
    }

    public string Name { get; }

    public IntPtr Handle
    {
        get
        {
            ObjectDisposedException.ThrowIf(_handle == IntPtr.Zero, this);
            return _handle;
        }
    }

    public TDelegate GetFunction<TDelegate>(string functionName) where TDelegate : Delegate
    {
        var ptr = NativeLibrary.GetExport(Handle, functionName);
        return Marshal.GetDelegateForFunctionPointer<TDelegate>(ptr);
    }

    public bool TryGetFunction<TDelegate>(string functionName, out TDelegate? function) where TDelegate : Delegate
    {
        if (NativeLibrary.TryGetExport(Handle, functionName, out var ptr))
        {
            function = Marshal.GetDelegateForFunctionPointer<TDelegate>(ptr);
            return true;
        }
        function = null;
        return false;
    }

    ~NativeDll() => ReleaseHandle();

    public void Dispose()
    {
        ReleaseHandle();
        GC.SuppressFinalize(this);
    }

    private void ReleaseHandle()
    {
        if (_handle != IntPtr.Zero)
        {
            NativeLibrary.Free(_handle);
            _handle = IntPtr.Zero;
        }
    }
}
