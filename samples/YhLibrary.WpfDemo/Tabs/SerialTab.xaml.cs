using System;
using System.IO.Ports;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Serilog;
using YhLibrary.Framing;
using YhLibrary.Serial;

namespace YhLibrary.WpfDemo.Tabs;

public partial class SerialTab : UserControl
{
    private static readonly ILogger Logger = Log.ForContext<SerialTab>();

    private SerialPortClient? _port;
    private FramedStreamClient? _frames;
    private CancellationTokenSource? _readCts;

    public SerialTab()
    {
        InitializeComponent();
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
                _frames = new FramedStreamClient(_port.Stream, BuildCodec());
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
                _frames = null;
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
            _frames = null;
            _readCts = null;
            ConnectButton.Content = "Open";
            StatusLabel.Text = "Closed";
            AppendLog("closed");
        }

        await Task.CompletedTask;
    }

    private IFrameCodec BuildCodec() => ((ComboBoxItem)CodecCombo.SelectedItem).Content?.ToString() switch
    {
        "Delimiter (\\n)" => new DelimiterFrameCodec((byte)'\n'),
        "Length-prefixed (1 byte)" => new LengthPrefixedFrameCodec(prefixLength: 1),
        "Length-prefixed (2 byte BE)" => new LengthPrefixedFrameCodec(prefixLength: 2, bigEndian: true),
        "Fixed size (8)" => new FixedSizeFrameCodec(size: 8),
        _ => throw new InvalidOperationException("unknown codec"),
    };

    private async Task ReadLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested && _frames is not null)
            {
                var frame = await _frames.ReceiveFrameAsync(ct);
                AppendLog($"← {FormatBytes(frame)}");
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            AppendLog($"read error: {ex.Message}");
        }
    }

    private async void OnSendClick(object sender, RoutedEventArgs e)
    {
        if (_frames is null)
        {
            AppendLog("not connected");
            return;
        }
        try
        {
            var bytes = HexModeCheck.IsChecked == true ? ParseHex(SendBox.Text) : Encoding.UTF8.GetBytes(SendBox.Text);
            await _frames.SendFrameAsync(bytes);
            AppendLog($"→ {FormatBytes(bytes)}");
        }
        catch (Exception ex)
        {
            AppendLog($"send error: {ex.Message}");
        }
    }

    private static byte[] ParseHex(string input) =>
        input.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
             .Select(s => Convert.ToByte(s, 16))
             .ToArray();

    private static string FormatBytes(byte[] bytes)
    {
        var hex = string.Join(' ', bytes.Select(b => b.ToString("X2")));
        var ascii = new string(bytes.Select(b => b is >= 0x20 and < 0x7F ? (char)b : '.').ToArray());
        return $"[{bytes.Length}] {hex}  |  {ascii}";
    }

    private void AppendLog(string message)
    {
        Logger.Information("Serial {Message}", message);
        Dispatcher.Invoke(() => LogBox.AppendText($"{DateTime.Now:HH:mm:ss.fff}  {message}\n"));
    }
}
