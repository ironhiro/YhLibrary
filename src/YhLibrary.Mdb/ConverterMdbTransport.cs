using YhLibrary.Framing;

namespace YhLibrary.Mdb;

public sealed class ConverterMdbTransport : IMdbTransport
{
    private readonly FramedStreamClient _stream;

    public ConverterMdbTransport(FramedStreamClient stream)
    {
        _stream = stream;
    }

    public Task SendAsync(MdbFrame frame, CancellationToken cancellationToken = default) =>
        _stream.SendFrameAsync(frame.ToBytes(), cancellationToken);

    public async Task<MdbFrame> ReceiveAsync(CancellationToken cancellationToken = default)
    {
        var bytes = await _stream.ReceiveFrameAsync(cancellationToken);
        return MdbFrame.FromBytes(bytes);
    }
}
