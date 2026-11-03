using System.Net;
using System.Net.Sockets;
using YhLibrary.Framing;

namespace YhLibrary.Sockets;

public sealed class TcpFramedServer : IDisposable
{
    private readonly TcpListener _listener;
    private readonly IFrameCodec _codec;

    public TcpFramedServer(IPEndPoint endpoint, IFrameCodec codec)
    {
        _listener = new TcpListener(endpoint);
        _codec = codec;
    }

    public IPEndPoint LocalEndPoint => (IPEndPoint)_listener.LocalEndpoint;

    public void Start() => _listener.Start();

    public void Stop() => _listener.Stop();

    public async Task<TcpFramedClient> AcceptAsync(CancellationToken cancellationToken = default)
    {
        var tcp = await _listener.AcceptTcpClientAsync(cancellationToken);
        return new TcpFramedClient(tcp, _codec);
    }

    public void Dispose() => _listener.Dispose();
}
