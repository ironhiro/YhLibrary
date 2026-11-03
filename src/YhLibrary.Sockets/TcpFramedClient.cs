using System.Net.Sockets;
using YhLibrary.Framing;

namespace YhLibrary.Sockets;

public sealed class TcpFramedClient : IDisposable
{
    private readonly TcpClient _tcp;
    private readonly IFrameCodec _codec;
    private FramedStreamClient? _frames;

    public TcpFramedClient(IFrameCodec codec)
    {
        _tcp = new TcpClient();
        _codec = codec;
    }

    internal TcpFramedClient(TcpClient adopted, IFrameCodec codec)
    {
        _tcp = adopted;
        _codec = codec;
        _frames = new FramedStreamClient(_tcp.GetStream(), _codec);
    }

    public bool Connected => _tcp.Connected;

    public FramedStreamClient Frames =>
        _frames ?? throw new InvalidOperationException("call ConnectAsync before accessing Frames");

    public async Task ConnectAsync(string host, int port, CancellationToken cancellationToken = default)
    {
        await _tcp.ConnectAsync(host, port, cancellationToken);
        _frames = new FramedStreamClient(_tcp.GetStream(), _codec);
    }

    public Task SendFrameAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken = default) =>
        Frames.SendFrameAsync(payload, cancellationToken);

    public Task<byte[]> ReceiveFrameAsync(CancellationToken cancellationToken = default) =>
        Frames.ReceiveFrameAsync(cancellationToken);

    public void Dispose() => _tcp.Dispose();
}
