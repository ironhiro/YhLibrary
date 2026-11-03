namespace YhLibrary.Framing;

public sealed class DelimiterFrameCodec : IFrameCodec
{
    private readonly byte[] _delimiter;

    public DelimiterFrameCodec(byte delimiter) : this([delimiter])
    {
    }

    public DelimiterFrameCodec(byte[] delimiter)
    {
        if (delimiter.Length == 0)
        {
            throw new ArgumentException("delimiter must contain at least one byte", nameof(delimiter));
        }
        _delimiter = (byte[])delimiter.Clone();
    }

    public byte[] Encode(ReadOnlySpan<byte> payload)
    {
        var frame = new byte[payload.Length + _delimiter.Length];
        payload.CopyTo(frame);
        _delimiter.CopyTo(frame, payload.Length);
        return frame;
    }

    public FrameReadResult TryDecode(ReadOnlySpan<byte> buffer)
    {
        var index = buffer.IndexOf(_delimiter);
        if (index < 0) return FrameReadResult.Incomplete;
        var payload = buffer[..index].ToArray();
        return FrameReadResult.Complete(payload, index + _delimiter.Length);
    }
}
