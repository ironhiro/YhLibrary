using System.Runtime.InteropServices;
using System.Text;

namespace YhLibrary.Native;

public sealed class Utf8StringPin : IDisposable
{
    private byte[]? _bytes;
    private GCHandle _handle;

    public Utf8StringPin(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var byteCount = Encoding.UTF8.GetByteCount(value);
        var bytes = new byte[byteCount + 1]; // +1 for null terminator
        Encoding.UTF8.GetBytes(value, 0, value.Length, bytes, 0);
        _bytes = bytes;
        _handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
    }

    public IntPtr Ptr
    {
        get
        {
            ObjectDisposedException.ThrowIf(!_handle.IsAllocated, this);
            return _handle.AddrOfPinnedObject();
        }
    }

    public int ByteLength => _bytes?.Length ?? 0;

    ~Utf8StringPin() => ReleaseHandle();

    public void Dispose()
    {
        ReleaseHandle();
        GC.SuppressFinalize(this);
    }

    private void ReleaseHandle()
    {
        if (_handle.IsAllocated) _handle.Free();
        _bytes = null;
    }
}
