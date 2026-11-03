using System;
using System.IO.Ports;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Serilog;
using YhLibrary.Framing;
using YhLibrary.Mdb;
using YhLibrary.Serial;

namespace YhLibrary.WpfDemo.Tabs;

public partial class MdbTab : UserControl
{
    private static readonly ILogger Logger = Log.ForContext<MdbTab>();

    private SerialPortClient? _port;
    private ConverterMdbTransport? _transport;
    private CancellationTokenSource? _readCts;

    public MdbTab()
    {
        InitializeComponent();
        AddressCombo.ItemsSource = Enum.GetValues<MdbPeripheralAddress>();
        OnRefreshPortsClick(this, new RoutedEventArgs());
    }

    private void OnRefreshPortsClick(object sender, RoutedEventArgs e)
    {
        var ports = SerialPort.GetPortNames().OrderBy(p => p).ToArray();
        PortCombo.ItemsSource = ports;
        if (ports.Length > 0) PortCombo.SelectedIndex = 0;
        StatusLabel.Text = $"{ports.Length} port(s) found";
    }

    private async void OnConnectClick(object sender, RoutedEventArgs e)
    {
        if (_port is null)
        {
            try
            {
                if (PortCombo.SelectedItem is not string portName) throw new InvalidOperationException("no port selected");
                var settings = new SerialPortSettings
                {
                    PortName = portName,
                    BaudRate = int.Parse(((ComboBoxItem)BaudCombo.SelectedItem).Content!.ToString()!),
                };
                _port = new SerialPortClient(settings);
                _port.Open();
                var framed = new FramedStreamClient(_port.Stream, BuildCodec());
                _transport = new ConverterMdbTransport(framed);
                _readCts = new CancellationTokenSource();
                ConnectButton.Content = "Close";
                StatusLabel.Text = $"Open: {portName}";
                AppendLog($"opened {portName}");
                _ = ReadLoopAsync(_readCts.Token);
            }
            catch (Exception ex)
            {
                StatusLabel.Text = $"Error: {ex.Message}";
                _port?.Dispose();
                _port = null;
                _transport = null;
            }
            return;
        }

        try
        {
            _readCts?.Cancel();
            _port.Close();
            _port.Dispose();
        }
        finally
        {
            _port = null;
            _transport = null;
            _readCts = null;
            ConnectButton.Content = "Open";
            StatusLabel.Text = "Closed";
            AppendLog("closed");
        }

        await Task.CompletedTask;
    }

    private IFrameCodec BuildCodec() => ((ComboBoxItem)CodecCombo.SelectedItem).Content?.ToString() switch
    {
        "Length-prefixed (1 byte)" => new LengthPrefixedFrameCodec(prefixLength: 1),
        "Delimiter (\\r)" => new DelimiterFrameCodec((byte)'\r'),
        _ => throw new InvalidOperationException("unknown codec"),
    };

    private void OnComputeChecksumClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var frame = BuildFrame();
            ChecksumLabel.Text = $"0x{frame.Checksum:X2}  (full frame: {string.Join(' ', frame.ToBytes().Select(b => b.ToString("X2")))})";
        }
        catch (Exception ex)
        {
            ChecksumLabel.Text = $"Error: {ex.Message}";
        }
    }

    private async void OnSendClick(object sender, RoutedEventArgs e)
    {
        if (_transport is null)
        {
            AppendLog("not connected");
            return;
        }
        try
        {
            var frame = BuildFrame();
            await _transport.SendAsync(frame);
            AppendLog($"→ {FormatFrame(frame)}");
        }
        catch (Exception ex)
        {
            AppendLog($"send error: {ex.Message}");
        }
    }

    private MdbFrame BuildFrame()
    {
        var address = (MdbPeripheralAddress)AddressCombo.SelectedItem!;
        var data = string.IsNullOrWhiteSpace(DataBox.Text)
            ? Array.Empty<byte>()
            : DataBox.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => Convert.ToByte(s, 16))
                .ToArray();
        return new MdbFrame(address, data);
    }

    private async Task ReadLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested && _transport is not null)
            {
                MdbFrame frame;
                try
                {
                    frame = await _transport.ReceiveAsync(ct);
                }
                catch (MdbChecksumException cex)
                {
                    AppendLog($"← checksum mismatch: received 0x{cex.Received:X2}, expected 0x{cex.Expected:X2}");
                    continue;
                }
                AppendLog($"← {FormatFrame(frame)}");
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            AppendLog($"read error: {ex.Message}");
        }
    }

    private static string FormatFrame(MdbFrame frame)
    {
        var data = string.Join(' ', frame.Data.ToArray().Select(b => b.ToString("X2")));
        return $"addr=0x{frame.Address:X2}  data=[{data}]  cks=0x{frame.Checksum:X2}";
    }

    private void AppendLog(string message)
    {
        Logger.Information("MDB {Message}", message);
        Dispatcher.Invoke(() => LogBox.AppendText($"{DateTime.Now:HH:mm:ss.fff}  {message}\n"));
    }
}
