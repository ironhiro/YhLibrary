using System.IO.Ports;

namespace YhLibrary.Serial;

public sealed class SerialPortClient : IDisposable
{
    private readonly SerialPort _port;

    public SerialPortClient(SerialPortSettings settings)
    {
        _port = new SerialPort(
            settings.PortName,
            settings.BaudRate,
            settings.Parity,
            settings.DataBits,
            settings.StopBits)
        {
            Handshake = settings.Handshake,
            ReadTimeout = (int)settings.ReadTimeout.TotalMilliseconds,
            WriteTimeout = (int)settings.WriteTimeout.TotalMilliseconds,
        };
    }

    public bool IsOpen => _port.IsOpen;

    public Stream Stream => _port.BaseStream;

    public void Open() => _port.Open();

    public void Close() => _port.Close();

    public void DiscardBuffers()
    {
        _port.DiscardInBuffer();
        _port.DiscardOutBuffer();
    }

    public void Dispose() => _port.Dispose();
}
