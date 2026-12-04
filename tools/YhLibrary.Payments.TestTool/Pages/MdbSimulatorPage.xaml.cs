using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using YhLibrary.Mdb;
using YhLibrary.Payments.TestTool.Library;

namespace YhLibrary.Payments.TestTool.Pages;

public partial class MdbSimulatorPage : Page, IAsyncDisposable
{
    private const int MaxLog = 2000;

    private readonly ObservableCollection<MdbBusLogEntry> _log = [];
    private readonly VirtualMdbBus _bus = new(MdbPeripheralAddress.CoinChanger, MdbPeripheralAddress.BillValidator, MdbPeripheralAddress.Cashless1);
    private readonly List<DeviceRow> _devices;
    private readonly VirtualMdbConnection _connection;

    public MdbSimulatorPage()
    {
        InitializeComponent();
        LogList.ItemsSource = _log;
        _devices = [.. _bus.Devices.Select(d => new DeviceRow(d))];
        DeviceList.ItemsSource = _devices;
        EventDeviceBox.ItemsSource = _devices;
        EventDeviceBox.SelectedIndex = 0;
        TargetBox.ItemsSource = Enum.GetValues<MdbPeripheralAddress>();
        TargetBox.SelectedItem = MdbPeripheralAddress.CoinChanger;

        _bus.Logged += entry => Dispatcher.BeginInvoke(() =>
        {
            Append(entry);
            foreach (var row in _devices) row.Refresh();
        });
        _connection = _bus.Connect();
    }

    public ValueTask DisposeAsync()
    {
        _connection.Dispose();
        return ValueTask.CompletedTask;
    }

    public sealed class DeviceRow(VirtualMdbDevice device) : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        public VirtualMdbDevice Device { get; } = device;

        public string Name => Device.Address.ToString();

        public string Address => $"0x{(byte)Device.Address:X2}";

        public string Summary => $"대기 이벤트 {Device.PendingEvents}건";

        public IReadOnlyList<MdbDeviceMode> Modes { get; } = Enum.GetValues<MdbDeviceMode>();

        public MdbDeviceMode Mode
        {
            get => Device.Mode;
            set => Device.Mode = value;
        }

        public void Refresh() => Notify(nameof(Summary));

        private void Notify([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    private void OnEnqueue(object sender, RoutedEventArgs e)
    {
        if (EventDeviceBox.SelectedItem is not DeviceRow row) return;
        if (!TryParseHex(EventDataBox.Text, out var data) || data.Length == 0)
        {
            Append(new MdbBusLogEntry(DateTime.Now, "HOST", "이벤트 데이터를 hex로 입력 (예: 41 02)", IsError: true));
            return;
        }

        row.Device.EnqueueEvent(data);
        row.Refresh();
        Append(new MdbBusLogEntry(DateTime.Now, "DEV", $"{row.Name} 대기열 += [{Convert.ToHexString(data)}]", IsError: false));
    }

    private async void OnSend(object sender, RoutedEventArgs e)
    {
        if (TargetBox.SelectedItem is not MdbPeripheralAddress target) return;
        if (!TryParseHex(DataBox.Text, out var data))
        {
            Append(new MdbBusLogEntry(DateTime.Now, "HOST", "데이터를 hex로 입력 (예: 01 0A)", IsError: true));
            return;
        }

        var command = int.Parse((string)((ComboBoxItem)CommandBox.SelectedItem).Tag);
        var bytes = new MdbFrame(VirtualMdbBus.AddressByte(target, command), data).ToBytes();
        var corrupt = CorruptBox.IsChecked == true;
        if (corrupt) bytes[^1] ^= 0xFF;

        SendButton.IsEnabled = false;
        try
        {
            Append(new MdbBusLogEntry(DateTime.Now, "HOST", $"→ {Convert.ToHexString(bytes)}{(corrupt ? " (체크섬 깨짐)" : "")}", IsError: false));
            await _connection.Frames.SendFrameAsync(bytes);

            using var wait = new CancellationTokenSource(TimeSpan.FromMilliseconds(TimeoutBox.Value ?? 300));
            var reply = await _connection.Transport.ReceiveAsync(wait.Token);
            Append(new MdbBusLogEntry(DateTime.Now, "HOST",
                $"← addr=0x{reply.Address:X2} data=[{Convert.ToHexString(reply.Data.Span)}] cks=0x{reply.Checksum:X2} OK", IsError: false));
        }
        catch (OperationCanceledException)
        {
            Append(new MdbBusLogEntry(DateTime.Now, "HOST", $"← 응답 없음 ({TimeoutBox.Value:0}ms)", IsError: true));
        }
        catch (MdbChecksumException ex)
        {
            Append(new MdbBusLogEntry(DateTime.Now, "HOST", $"← 체크섬 오류: 받은 0x{ex.Received:X2}, 계산 0x{ex.Expected:X2}", IsError: true));
        }
        catch (Exception ex)
        {
            Append(new MdbBusLogEntry(DateTime.Now, "HOST", $"오류: {ex.Message}", IsError: true));
        }
        finally
        {
            SendButton.IsEnabled = true;
        }
    }

    private void OnClearLog(object sender, RoutedEventArgs e) => _log.Clear();

    private void Append(MdbBusLogEntry entry)
    {
        _log.Add(entry);
        if (_log.Count > MaxLog) _log.RemoveAt(0);
        LogList.ScrollIntoView(entry);
    }

    private static bool TryParseHex(string text, out byte[] data)
    {
        try
        {
            data = [.. text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(s => Convert.ToByte(s, 16))];
            return true;
        }
        catch (FormatException)
        {
            data = [];
            return false;
        }
        catch (OverflowException)
        {
            data = [];
            return false;
        }
    }
}
