using YhLibrary.Framing;

namespace YhLibrary.Mdb.Tests;

[TestClass]
public sealed class ConverterMdbTransportTests
{
    [TestMethod]
    public async Task SendAsync_WritesFramedBytesToStream()
    {
        var stream = new DuplexStream();
        var serial = new FramedStreamClient(stream, new LengthPrefixedFrameCodec(prefixLength: 1));
        var transport = new ConverterMdbTransport(serial);

        var frame = new MdbFrame(MdbPeripheralAddress.BillValidator, new byte[] { 0x05, 0x01 });
        await transport.SendAsync(frame);

        // length(4) + address(0x30) + data(0x05, 0x01) + checksum(0x36)
        CollectionAssert.AreEqual(new byte[] { 0x04, 0x30, 0x05, 0x01, 0x36 }, stream.Written);
    }

    [TestMethod]
    public async Task ReceiveAsync_DecodesFrameFromStream()
    {
        var stream = new DuplexStream();
        // length(4) + address(0x30) + data(0x05, 0x01) + checksum(0x36)
        stream.EnqueueRead(0x04, 0x30, 0x05, 0x01, 0x36);
        var serial = new FramedStreamClient(stream, new LengthPrefixedFrameCodec(prefixLength: 1));
        var transport = new ConverterMdbTransport(serial);

        var frame = await transport.ReceiveAsync();

        Assert.AreEqual(0x30, frame.Address);
        CollectionAssert.AreEqual(new byte[] { 0x05, 0x01 }, frame.Data.ToArray());
    }

    [TestMethod]
    public async Task ReceiveAsync_ThrowsOnChecksumMismatch()
    {
        var stream = new DuplexStream();
        // length(4) + address(0x30) + data(0x05, 0x01) + bad checksum(0xFF)
        stream.EnqueueRead(0x04, 0x30, 0x05, 0x01, 0xFF);
        var serial = new FramedStreamClient(stream, new LengthPrefixedFrameCodec(prefixLength: 1));
        var transport = new ConverterMdbTransport(serial);

        await Assert.ThrowsExactlyAsync<MdbChecksumException>(() => transport.ReceiveAsync());
    }

    [TestMethod]
    public async Task RoundTrip_SendThenReceive()
    {
        var sendStream = new DuplexStream();
        var sendSerial = new FramedStreamClient(sendStream, new LengthPrefixedFrameCodec(prefixLength: 1));
        var sender = new ConverterMdbTransport(sendSerial);

        var original = new MdbFrame(MdbPeripheralAddress.CoinChanger, new byte[] { 0xAA, 0xBB, 0xCC });
        await sender.SendAsync(original);

        var receiveStream = new DuplexStream();
        receiveStream.EnqueueRead([.. sendStream.Written]);
        var receiveSerial = new FramedStreamClient(receiveStream, new LengthPrefixedFrameCodec(prefixLength: 1));
        var receiver = new ConverterMdbTransport(receiveSerial);

        var received = await receiver.ReceiveAsync();

        Assert.AreEqual(original, received);
    }
}

internal sealed class DuplexStream : Stream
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
