namespace YhLibrary.Framing;

public interface IFrameCodec
{
    byte[] Encode(ReadOnlySpan<byte> payload);

    FrameReadResult TryDecode(ReadOnlySpan<byte> buffer);
}
