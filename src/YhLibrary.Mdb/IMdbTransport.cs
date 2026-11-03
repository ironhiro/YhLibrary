namespace YhLibrary.Mdb;

public interface IMdbTransport
{
    Task SendAsync(MdbFrame frame, CancellationToken cancellationToken = default);

    Task<MdbFrame> ReceiveAsync(CancellationToken cancellationToken = default);
}
