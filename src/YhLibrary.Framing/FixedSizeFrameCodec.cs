namespace YhLibrary.Framing;

public sealed class FixedSizeFrameCodec : IFrameCodec
{
    private readonly int _size;

    public FixedSizeFrameCodec(int size)
    {
        if (size <= 0) throw new ArgumentOutOfRangeException(nameof(size));
        _size = size;
    }

    public byte[] Encode(ReadOnlySpan<byte> payload)
    {
        if (payload.Length != _size)
        {
            throw new ArgumentException($"payload length {payload.Length} does not match fixed frame size {_size}", nameof(payload));
        }
        return payload.ToArray();
    }

    public FrameReadResult TryDecode(ReadOnlySpan<byte> buffer)
    {
        if (buffer.Length < _size) return FrameReadResult.Incomplete;
        return FrameReadResult.Complete(buffer[.._size].ToArray(), _size);
    }
}
