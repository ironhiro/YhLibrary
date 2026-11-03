using System.Runtime.InteropServices;

namespace YhLibrary.Native;

public sealed class NativeBuffer : IDisposable
{
    private IntPtr _ptr;

    public NativeBuffer(int size)
    {
        if (size <= 0) throw new ArgumentOutOfRangeException(nameof(size));
        Size = size;
        _ptr = Marshal.AllocHGlobal(size);
    }

    public IntPtr Ptr
    {
        get
        {
            ObjectDisposedException.ThrowIf(_ptr == IntPtr.Zero, this);
            return _ptr;
        }
    }

    public int Size { get; }

    public byte[] ToArray()
    {
        var array = new byte[Size];
        Marshal.Copy(Ptr, array, 0, Size);
        return array;
    }

    public void CopyFrom(ReadOnlySpan<byte> source)
    {
        if (source.Length > Size)
        {
            throw new ArgumentException($"source length {source.Length} exceeds buffer size {Size}", nameof(source));
        }
        unsafe
        {
            source.CopyTo(new Span<byte>((void*)Ptr, Size));
        }
    }

    public Span<byte> AsSpan()
    {
        unsafe
        {
            return new Span<byte>((void*)Ptr, Size);
        }
    }

    ~NativeBuffer() => ReleaseUnmanaged();

    public void Dispose()
    {
        ReleaseUnmanaged();
        GC.SuppressFinalize(this);
    }

    private void ReleaseUnmanaged()
    {
        if (_ptr != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_ptr);
            _ptr = IntPtr.Zero;
        }
    }
}
