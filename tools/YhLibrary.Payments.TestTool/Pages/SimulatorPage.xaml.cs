using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using Wpf.Ui.Controls;
using YhLibrary.Payments.Testing.FakeVan;

namespace YhLibrary.Payments.TestTool.Pages;

public partial class SimulatorPage : Page, IAsyncDisposable
{
    private const int MaxLog = 2000;

    private readonly ObservableCollection<TerminalLogEntry> _log = [];
    private readonly FakeTerminal _terminal = new();
    private CancellationTokenSource? _cts;
    private Task? _serverTask;

    public SimulatorPage()
    {
        InitializeComponent();
        LogList.ItemsSource = _log;
        _terminal.Logged += entry => Dispatcher.BeginInvoke(() =>
        {
            _log.Add(entry);
            if (_log.Count > MaxLog) _log.RemoveAt(0);
            LogList.ScrollIntoView(entry);
            LedgerGrid.ItemsSource = _terminal.Ledger;
        });
        ApplyOptions();
    }

    public async ValueTask DisposeAsync() => await StopAsync();

    private void OnOptionsChanged(object sender, SelectionChangedEventArgs e) => ApplyOptions();

    private void OnNumberChanged(object sender, RoutedEventArgs e) => ApplyOptions();

    private void ApplyOptions()
    {
        if (BehaviorBox is null || ProgressBox is null || DelayBox is null) return; // InitializeComponent 도중

        Func<long, TerminalBehavior> behavior = BehaviorBox.SelectedIndex switch
        {
            1 => _ => TerminalBehavior.Approve,
            2 => _ => TerminalBehavior.Decline,
            3 => _ => TerminalBehavior.ApproveSilently,
            4 => _ => TerminalBehavior.NoResponse,
            5 => _ => TerminalBehavior.Garbage,
            _ => TerminalRules.ByLastDigit,
        };

        _terminal.Options = new FakeTerminalOptions
        {
            Behavior = behavior,
            ProgressFrames = (int)(ProgressBox.Value ?? 1),
            ResponseDelay = TimeSpan.FromMilliseconds(DelayBox.Value ?? 300),
        };
    }

    private void OnStart(object sender, RoutedEventArgs e)
    {
        _cts = new CancellationTokenSource();
        var port = (int)(PortBox.Value ?? 9100);
        var ready = new TaskCompletionSource();
        _serverTask = Task.Run(() => _terminal.ListenTcpAsync(port, ep =>
        {
            ready.TrySetResult();
            Dispatcher.BeginInvoke(() => SetStatus(InfoBarSeverity.Success, "대기 중", $"{ep} 에서 연결을 기다린다."));
        }, _cts.Token));

        _serverTask.ContinueWith(t =>
        {
            if (t.IsFaulted)
            {
                Dispatcher.BeginInvoke(() =>
                {
                    SetStatus(InfoBarSeverity.Error, "시작 실패", t.Exception!.GetBaseException().Message);
                    SetRunning(false);
                });
            }
        }, TaskScheduler.Default);

        SetRunning(true);
    }

    private async void OnStop(object sender, RoutedEventArgs e)
    {
        await StopAsync();
        SetStatus(InfoBarSeverity.Informational, "중지됨", "");
    }

    private async Task StopAsync()
    {
        if (_cts is null) return;
        await _cts.CancelAsync();
        try
        {
            if (_serverTask is not null) await _serverTask;
        }
        catch
        {
            // 시작 실패는 이미 상태 표시줄에 표시됨.
        }

        _cts.Dispose();
        _cts = null;
        _serverTask = null;
        SetRunning(false);
    }

    private void SetRunning(bool running)
    {
        StartButton.IsEnabled = !running;
        StopButton.IsEnabled = running;
        PortBox.IsEnabled = !running;
    }

    private void SetStatus(InfoBarSeverity severity, string title, string message)
    {
        StatusInfo.Severity = severity;
        StatusInfo.Title = title;
        StatusInfo.Message = message;
    }

    private void OnClearLedger(object sender, RoutedEventArgs e)
    {
        _terminal.ClearLedger();
        LedgerGrid.ItemsSource = _terminal.Ledger;
    }

    private void OnClearLog(object sender, RoutedEventArgs e) => _log.Clear();
}
