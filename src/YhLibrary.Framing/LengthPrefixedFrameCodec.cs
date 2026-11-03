using System.Buffers.Binary;

namespace YhLibrary.Framing;

public sealed class LengthPrefixedFrameCodec : IFrameCodec
{
    private readonly int _prefixLength;
    private readonly bool _bigEndian;

    public LengthPrefixedFrameCodec(int prefixLength = 2, bool bigEndian = true)
    {
        if (prefixLength is not (1 or 2 or 4))
        {
            throw new ArgumentException("prefixLength must be 1, 2, or 4", nameof(prefixLength));
        }
        _prefixLength = prefixLength;
        _bigEndian = bigEndian;
    }

    public byte[] Encode(ReadOnlySpan<byte> payload)
    {
        var frame = new byte[_prefixLength + payload.Length];
        WriteLength(frame.AsSpan(0, _prefixLength), payload.Length);
        payload.CopyTo(frame.AsSpan(_prefixLength));
        return frame;
    }

    public FrameReadResult TryDecode(ReadOnlySpan<byte> buffer)
    {
        if (buffer.Length < _prefixLength) return FrameReadResult.Incomplete;
        var length = ReadLength(buffer[.._prefixLength]);
        var totalLength = _prefixLength + length;
        if (buffer.Length < totalLength) return FrameReadResult.Incomplete;
        var payload = buffer.Slice(_prefixLength, length).ToArray();
        return FrameReadResult.Complete(payload, totalLength);
    }

    private void WriteLength(Span<byte> dest, int length)
    {
        switch (_prefixLength)
        {
            case 1:
                if (length > byte.MaxValue) throw new ArgumentOutOfRangeException(nameof(length));
                dest[0] = (byte)length;
                break;
            case 2:
                if (_bigEndian) BinaryPrimitives.WriteUInt16BigEndian(dest, (ushort)length);
                else BinaryPrimitives.WriteUInt16LittleEndian(dest, (ushort)length);
                break;
            case 4:
                if (_bigEndian) BinaryPrimitives.WriteInt32BigEndian(dest, length);
                else BinaryPrimitives.WriteInt32LittleEndian(dest, length);
                break;
        }
    }

    private int ReadLength(ReadOnlySpan<byte> source) => _prefixLength switch
    {
        1 => source[0],
        2 => _bigEndian ? BinaryPrimitives.ReadUInt16BigEndian(source) : BinaryPrimitives.ReadUInt16LittleEndian(source),
        4 => _bigEndian ? BinaryPrimitives.ReadInt32BigEndian(source) : BinaryPrimitives.ReadInt32LittleEndian(source),
        _ => throw new InvalidOperationException(),
    };
}
