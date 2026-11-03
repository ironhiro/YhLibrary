namespace YhLibrary.Framing;

public sealed class FramedStreamClient
{
    private readonly Stream _stream;
    private readonly IFrameCodec _codec;
    private readonly byte[] _buffer;
    private int _bufferLength;

    public FramedStreamClient(Stream stream, IFrameCodec codec, int bufferSize = 4096)
    {
        if (bufferSize <= 0) throw new ArgumentOutOfRangeException(nameof(bufferSize));
        _stream = stream;
        _codec = codec;
        _buffer = new byte[bufferSize];
    }

    public async Task SendFrameAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken = default)
    {
        var frame = _codec.Encode(payload.Span);
        await _stream.WriteAsync(frame, cancellationToken);
        await _stream.FlushAsync(cancellationToken);
    }

    public async Task<byte[]> ReceiveFrameAsync(CancellationToken cancellationToken = default)
    {
        while (true)
        {
            var result = _codec.TryDecode(_buffer.AsSpan(0, _bufferLength));
            if (result.IsComplete)
            {
                Buffer.BlockCopy(_buffer, result.Consumed, _buffer, 0, _bufferLength - result.Consumed);
                _bufferLength -= result.Consumed;
                return result.Payload!;
            }

            if (_bufferLength == _buffer.Length)
            {
                throw new InvalidOperationException(
                    $"buffer of size {_buffer.Length} exhausted before a complete frame was decoded");
            }

            var read = await _stream.ReadAsync(_buffer.AsMemory(_bufferLength), cancellationToken);
            if (read == 0) throw new EndOfStreamException("stream closed before a complete frame was received");
            _bufferLength += read;
        }
    }
}
