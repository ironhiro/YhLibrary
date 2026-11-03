namespace YhLibrary.Framing.Tests;

internal sealed class DuplexMemoryStream : Stream
{
    private readonly Queue<byte> _readQueue = new();
    public List<byte> Written { get; } = new();

    public void EnqueueRead(params byte[] data)
    {
        foreach (var b in data) _readQueue.Enqueue(b);
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        var read = 0;
        while (read < count && _readQueue.Count > 0)
        {
            buffer[offset + read] = _readQueue.Dequeue();
            read++;
        }
        return read;
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        for (var i = 0; i < count; i++) Written.Add(buffer[offset + i]);
    }

    public override bool CanRead => true;
    public override bool CanWrite => true;
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}
