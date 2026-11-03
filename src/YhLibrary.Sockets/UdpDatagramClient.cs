using System.Net;
using System.Net.Sockets;

namespace YhLibrary.Sockets;

public sealed class UdpDatagramClient : IDisposable
{
    private readonly UdpClient _udp;

    public UdpDatagramClient()
    {
        _udp = new UdpClient(0);
    }

    public UdpDatagramClient(int localPort)
    {
        _udp = new UdpClient(localPort);
    }

    public UdpDatagramClient(IPEndPoint localEndPoint)
    {
        _udp = new UdpClient(localEndPoint);
    }

    public IPEndPoint? LocalEndPoint => _udp.Client.LocalEndPoint as IPEndPoint;

    public Task<int> SendAsync(ReadOnlyMemory<byte> data, IPEndPoint endpoint, CancellationToken cancellationToken = default)
    {
        return _udp.SendAsync(data, endpoint, cancellationToken).AsTask();
    }

    public async Task<UdpReceiveResult> ReceiveAsync(CancellationToken cancellationToken = default)
    {
        return await _udp.ReceiveAsync(cancellationToken);
    }

    public void Dispose() => _udp.Dispose();
}
