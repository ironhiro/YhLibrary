using System.Runtime.InteropServices;

namespace YhLibrary.Native;

public static class Win32Helper
{
    public static void ThrowIfFailed(int errorCode, string? functionName = null)
    {
        if (errorCode == 0) return;
        throw new NativeException("Win32 call failed", errorCode, functionName: functionName);
    }

    public static void CheckLastError(string? functionName = null)
    {
        var error = Marshal.GetLastWin32Error();
        if (error == 0) return;
        throw new NativeException("Win32 LastError reported failure", error, functionName: functionName);
    }

    public static void CheckBool(bool result, string? functionName = null)
    {
        if (result) return;
        var error = Marshal.GetLastWin32Error();
        throw new NativeException("Win32 call returned false", error, functionName: functionName);
    }
}
