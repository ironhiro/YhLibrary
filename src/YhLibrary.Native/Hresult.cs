using System.Runtime.InteropServices;

namespace YhLibrary.Native;

public static class Hresult
{
    public static bool Succeeded(int hresult) => hresult >= 0;

    public static bool Failed(int hresult) => hresult < 0;

    public static void ThrowIfFailed(int hresult)
    {
        if (Succeeded(hresult)) return;
        Marshal.ThrowExceptionForHR(hresult);
    }
}
