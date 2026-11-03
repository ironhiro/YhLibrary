using System.IO.Ports;

namespace YhLibrary.Serial;

public sealed record SerialPortSettings
{
    public required string PortName { get; init; }

    public int BaudRate { get; init; } = 9600;

    public Parity Parity { get; init; } = Parity.None;

    public int DataBits { get; init; } = 8;

    public StopBits StopBits { get; init; } = StopBits.One;

    public Handshake Handshake { get; init; } = Handshake.None;

    public TimeSpan ReadTimeout { get; init; } = TimeSpan.FromSeconds(1);

    public TimeSpan WriteTimeout { get; init; } = TimeSpan.FromSeconds(1);
}
