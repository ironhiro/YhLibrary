using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO.Ports;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Wpf.Ui.Controls;
using YhLibrary.Payments.Channels;
using YhLibrary.Payments.Configuration;
using YhLibrary.Payments.Testing.FakePg;
using YhLibrary.Payments.Testing.Scenarios;
using YhLibrary.Payments.TestTool.Services;
using YhLibrary.Serial;

namespace YhLibrary.Payments.TestTool.Pages;

public partial class PaymentPage : Page, IAsyncDisposable
{
    private const int MaxFrames = 2000;

    private readonly ObservableCollection<ResultRow> _results = [];
    private readonly ObservableCollection<FrameRow> _frames = [];
    private PaymentRegistry? _registry;
    private SimulatorEnvironment? _simulator;
    private int _orderSequence;
    private bool _busy;

    public PaymentPage()
    {
        InitializeComponent();
        ResultsGrid.ItemsSource = _results;
        FrameList.ItemsSource = _frames;
        RefreshPorts();
        NewOrderId();
        SetConnected(false);
    }

    private sealed record ProcessorItem(IPaymentProcessor Processor)
    {
        public string Label => $"{Processor.Provider.DisplayName} · {Processor.Method.Id} ({Processor.Provider.Mode}, {Processor.Method.Channel.Name})";
    }

    public async ValueTask DisposeAsync() => await DisconnectAsync();

    // ── 연결 ────────────────────────────────────────────────

    private void OnModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TcpPanel is null) return; // InitializeComponent 도중
        TcpPanel.Visibility = ModeBox.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        SerialPanel.Visibility = ModeBox.SelectedIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
        FilePanel.Visibility = ModeBox.SelectedIndex == 3 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnRefreshPorts(object sender, RoutedEventArgs e) => RefreshPorts();

    private void RefreshPorts()
    {
        ComPortBox.ItemsSource = SerialPort.GetPortNames().Order().ToList();
        if (ComPortBox.Items.Count > 0) ComPortBox.SelectedIndex = 0;
    }

    private void OnBrowseConfig(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "JSON (*.json)|*.json|모든 파일|*.*" };
        if (dialog.ShowDialog() == true) ConfigPathBox.Text = dialog.FileName;
    }

    private async void OnConnect(object sender, RoutedEventArgs e)
    {
        // 재진입 방지: await 도중 두 번째 클릭이 레지스트리를 하나 더 만들어 포트를 새게 하지 않도록 즉시 막는다.
        if (_busy) return;
        _busy = true;
        ConnectButton.IsEnabled = DisconnectButton.IsEnabled = false;
        try
        {
            await ConnectAsync();
        }
        catch (Exception ex)
        {
            ShowInfo(InfoBarSeverity.Error, "연결 실패", ex.Message);
        }
        finally
        {
            _busy = false;
            ConnectButton.IsEnabled = _registry is null;
            DisconnectButton.IsEnabled = _registry is not null;
        }
    }

    private async Task ConnectAsync()
    {
        await DisconnectAsync();
        var timeout = TimeSpan.FromSeconds(TimeoutBox.Value ?? 3);
        var processorOptions = new PaymentProcessorOptions { QueryOnUnknown = QueryOnUnknownSwitch.IsChecked == true };

        // 지역 변수에 만들고 성공했을 때만 필드에 넣는다.
        SimulatorEnvironment? simulator = null;
        PaymentRegistry registry;
        try
        {
            switch (ModeBox.SelectedIndex)
            {
                case 0:
                    simulator = SimulatorEnvironment.Create(timeout, processorOptions.QueryOnUnknown);
                    registry = simulator.Registry;
                    break;
                case 1:
                    registry = BuildSingleTerminal(timeout, processorOptions, new TcpChannelOptions
                    {
                        Name = "tcp-terminal",
                        Host = HostBox.Text.Trim(),
                        Port = (int)(TcpPortBox.Value ?? 9100),
                    });
                    break;
                case 2:
                    if (ComPortBox.SelectedItem is not string comPort) throw new InvalidOperationException("COM 포트를 선택해 주세요.");
                    registry = BuildSingleTerminal(timeout, processorOptions, new SerialChannelOptions
                    {
                        Name = comPort,
                        Port = new SerialPortSettings { PortName = comPort, BaudRate = int.Parse(((ComboBoxItem)BaudBox.SelectedItem).Content.ToString()!) },
                    });
                    break;
                default:
                    var options = await PaymentsOptions.LoadAsync(ConfigPathBox.Text.Trim());
                    var builder = new PaymentRegistryBuilder();
                    foreach (var provider in ProviderCatalog.Create(timeout)) builder.AddProvider(provider);
                    registry = builder.Configure(options with { Processor = processorOptions }).Build();
                    break;
            }
        }
        catch (Exception ex)
        {
            if (simulator is not null) await simulator.DisposeAsync();
            ShowInfo(InfoBarSeverity.Error, "연결 구성 실패", ex.Message);
            SetConnected(false);
            return;
        }

        _simulator = simulator;
        _registry = registry;

        foreach (var channel in _registry.Channels.OfType<StreamFramedChannel>())
        {
            var name = channel.Name;
            channel.FrameTraced += (direction, payload) =>
            {
                var row = FrameRow.From(name, direction.ToString(), payload.Span);
                Dispatcher.BeginInvoke(() => AddFrame(row));
            };
        }

        ProcessorBox.ItemsSource = _registry.Processors.Select(p => new ProcessorItem(p)).ToList();
        ProcessorBox.SelectedIndex = 0;
        SetConnected(true);
        ShowInfo(InfoBarSeverity.Success, "구성 완료",
            $"{_registry.Processors.Count}개 처리기 · 채널 {string.Join(", ", _registry.Channels.Select(c => c.Name))}. 채널은 첫 요청 때 열린다.");
    }

    private static PaymentRegistry BuildSingleTerminal(TimeSpan timeout, PaymentProcessorOptions processorOptions, ChannelOptions channel) =>
        new PaymentRegistryBuilder()
            .AddProvider(new Testing.FakeVan.FakeVanProvider(timeout))
            .AddChannel(channel)
            .Bind(PaymentMethodId.Card, Testing.FakeVan.FakeVanProvider.ProviderId, channel.Name)
            .Bind(PaymentMethodId.QrCode, Testing.FakeVan.FakeVanProvider.ProviderId, channel.Name)
            .WithProcessorOptions(processorOptions)
            .Build();

    private async void OnDisconnect(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            await DisconnectAsync();
            ShowInfo(InfoBarSeverity.Informational, "연결 해제", "채널을 모두 닫았다.");
        }
        catch (Exception ex)
        {
            ShowInfo(InfoBarSeverity.Error, "연결 해제 중 오류", ex.Message);
        }
        finally
        {
            _busy = false;
            ConnectButton.IsEnabled = _registry is null;
        }
    }

    /// <summary>필드를 먼저 비우고 정리한다. 채널 Dispose가 던져도 페이지는 "연결 안 됨" 상태가 된다.</summary>
    private async Task DisconnectAsync()
    {
        var simulator = _simulator;
        var registry = _registry;
        _simulator = null;
        _registry = null;
        ProcessorBox.ItemsSource = null;
        SetConnected(false);

        if (simulator is not null) await simulator.DisposeAsync();
        else if (registry is not null) await registry.DisposeAsync();
    }

    private void SetConnected(bool connected)
    {
        ConnectButton.IsEnabled = !connected && !_busy;
        DisconnectButton.IsEnabled = connected;
        PayButton.IsEnabled = QueryButton.IsEnabled = CancelButton.IsEnabled = connected;
        CheckoutButton.Visibility = Visibility.Collapsed;
    }

    // ── 요청 ────────────────────────────────────────────────

    private void OnProcessorChanged(object sender, SelectionChangedEventArgs e)
    {
        var online = SelectedProcessor?.Provider.Mode == PaymentMode.Online;
        CheckoutButton.Visibility = online && _simulator is not null ? Visibility.Visible : Visibility.Collapsed;
    }

    private IPaymentProcessor? SelectedProcessor => (ProcessorBox.SelectedItem as ProcessorItem)?.Processor;

    private void OnNewOrderId(object sender, RoutedEventArgs e) => NewOrderId();

    private void NewOrderId() => OrderIdBox.Text = $"ORD-{DateTime.Now:yyMMddHHmmss}-{++_orderSequence:D3}";

    private async void OnPay(object sender, RoutedEventArgs e)
    {
        if (SelectedProcessor is not { } processor) return;
        var amount = Money.Krw((long)(AmountBox.Value ?? 0));
        var request = new PaymentRequest
        {
            OrderId = OrderIdBox.Text.Trim(),
            Amount = amount,
            Installment = (int)(InstallmentBox.Value ?? 0),
        };

        await RunAsync(processor, "결제", request.OrderId, amount, () => processor.PayAsync(request));
        NewOrderId();
    }

    private async void OnQuery(object sender, RoutedEventArgs e)
    {
        if (SelectedProcessor is not { } processor) return;
        var orderId = (ResultsGrid.SelectedItem as ResultRow)?.OrderId ?? OrderIdBox.Text.Trim();
        await RunAsync(processor, "조회", orderId, null, () => processor.QueryAsync(orderId));
    }

    private async void OnCancel(object sender, RoutedEventArgs e)
    {
        if (ResultsGrid.SelectedItem is not ResultRow { CanCancel: true, OriginalAmount: { } amount } row)
        {
            ShowInfo(InfoBarSeverity.Warning, "취소할 거래 없음", "거래 결과에서 원금액을 아는 승인(Approved) 행을 먼저 선택한다.");
            return;
        }

        // 취소는 원거래를 만든 처리기로 보낸다 (현재 선택된 처리기가 다른 결제사일 수 있다).
        var processor = row.Source;
        var request = new CancelRequest { TransactionId = row.TransactionId!, Amount = amount, ApprovalNumber = row.ApprovalNumber, Reason = "test tool" };
        await RunAsync(processor, "취소", row.OrderId, amount, () => processor.CancelAsync(request));
    }

    private async void OnCompleteCheckout(object sender, RoutedEventArgs e)
    {
        if (SelectedProcessor is not { } processor || _simulator is null) return;
        var orderId = (ResultsGrid.SelectedItem as ResultRow)?.OrderId ?? _results.LastOrDefault(r => r.Status == PaymentStatus.RequiresAction)?.OrderId;
        if (orderId is null || !_simulator.Pg.CompleteCheckout(orderId))
        {
            ShowInfo(InfoBarSeverity.Warning, "인증 대기 거래 없음", "RequiresAction 상태의 온라인 거래를 먼저 만든다.");
            return;
        }

        await RunAsync(processor, "인증 후 조회", orderId, null, () => processor.QueryAsync(orderId));
    }

    private async Task RunAsync(IPaymentProcessor processor, string operation, string orderId, Money? amount, Func<Task<PaymentResult>> call)
    {
        PayButton.IsEnabled = QueryButton.IsEnabled = CancelButton.IsEnabled = false;
        var sw = Stopwatch.StartNew();
        try
        {
            var result = await call();

            // 조회·인증 후 조회 행은 금액이 없으므로 같은 처리기·주문의 결제 행에서 원금액을 이어받는다.
            var originalAmount = amount ?? _results
                .FirstOrDefault(r => r.OrderId == orderId && ReferenceEquals(r.Source, processor) && r.OriginalAmount is not null)
                ?.OriginalAmount;
            var row = new ResultRow(
                DateTime.Now,
                $"{processor.Provider.Id}/{processor.Method.Id}",
                operation,
                orderId,
                amount?.ToString() ?? "",
                result.Status,
                result.TransactionId,
                result.ApprovalNumber,
                result.ErrorCode,
                result.NextAction is { } action ? $"{action.Type}: {action.Payload}" : result.Message,
                sw.ElapsedMilliseconds,
                processor,
                originalAmount);
            _results.Insert(0, row);
            ResultsGrid.SelectedItem = row;

            var severity = result.Status switch
            {
                PaymentStatus.Approved or PaymentStatus.Cancelled => InfoBarSeverity.Success,
                PaymentStatus.RequiresAction or PaymentStatus.Declined => InfoBarSeverity.Warning,
                _ => InfoBarSeverity.Error,
            };
            ShowInfo(severity, $"{operation}: {result.Status}", result.Message ?? result.TransactionId ?? "");
        }
        catch (Exception ex)
        {
            ShowInfo(InfoBarSeverity.Error, $"{operation} 예외", ex.Message);
        }
        finally
        {
            PayButton.IsEnabled = QueryButton.IsEnabled = CancelButton.IsEnabled = _registry is not null;
        }
    }

    // ── 로그 ────────────────────────────────────────────────

    private void AddFrame(FrameRow row)
    {
        _frames.Add(row);
        if (_frames.Count > MaxFrames) _frames.RemoveAt(0);
        FrameList.ScrollIntoView(row);
    }

    private void OnHexToggled(object sender, RoutedEventArgs e) =>
        FrameList.ItemTemplate = (DataTemplate)Resources[HexSwitch.IsChecked == true ? "HexFrameTemplate" : "AsciiFrameTemplate"];

    private void OnClearResults(object sender, RoutedEventArgs e) => _results.Clear();

    private void OnClearFrames(object sender, RoutedEventArgs e) => _frames.Clear();

    private void ShowInfo(InfoBarSeverity severity, string title, string message)
    {
        ConnectionInfo.Severity = severity;
        ConnectionInfo.Title = title;
        ConnectionInfo.Message = message;
        ConnectionInfo.IsOpen = true;
    }
}
