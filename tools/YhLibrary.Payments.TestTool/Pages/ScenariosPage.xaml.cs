using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.Win32;
using YhLibrary.Payments.Testing.Scenarios;
using YhLibrary.Payments.TestTool.Library;

namespace YhLibrary.Payments.TestTool.Pages;

public partial class ScenariosPage : Page
{
    private readonly ObservableCollection<ScenarioRow> _rows;
    private readonly ICollectionView _view;
    private HashSet<string> _visibleIds = [];

    public ScenariosPage()
    {
        InitializeComponent();
        _rows = [.. ToolScenarios.All.Select(s => new ScenarioRow(s))];
        _view = CollectionViewSource.GetDefaultView(_rows);
        _view.Filter = o => o is ScenarioRow row && _visibleIds.Contains(row.Id);
        ScenarioGrid.ItemsSource = _view;

        SuiteBox.ItemsSource = SuiteOption.All();
        SuiteBox.DisplayMemberPath = nameof(SuiteOption.Label);
        SuiteBox.SelectedIndex = 0;
    }

    /// <summary>필터 콤보박스 항목. Key는 헤드리스 --suite 값과 같다.</summary>
    public sealed record SuiteOption(string Key, string Label)
    {
        public static IReadOnlyList<SuiteOption> All() =>
        [
            new(ToolScenarios.SuiteAll, $"전체 ({ToolScenarios.All.Count})"),
            new(ToolScenarios.SuitePayments, $"결제 ({ScenarioCatalog.All.Count})"),
            new(ToolScenarios.SuiteLibrary, $"라이브러리 전체 ({LibraryScenarios.All.Count})"),
            .. LibraryScenarios.Modules.Select(m => new SuiteOption(m, $"  · {m} ({LibraryScenarios.All.Count(s => s.Category == m)})")),
        ];
    }

    public sealed class ScenarioRow(Scenario scenario) : INotifyPropertyChanged
    {
        private ScenarioResult? _result;
        private bool _running;

        public event PropertyChangedEventHandler? PropertyChanged;

        public Scenario Scenario { get; } = scenario;

        public string Id => Scenario.Id;

        public string Title => Scenario.Title;

        public string Category => ToolScenarios.IsLibrary(Scenario) ? Scenario.Category : $"결제/{Scenario.Category}";

        public ScenarioResult? Result
        {
            get => _result;
            set
            {
                _result = value;
                Notify(nameof(Verdict));
                Notify(nameof(Expected));
                Notify(nameof(Actual));
                Notify(nameof(Elapsed));
            }
        }

        public bool Running
        {
            get => _running;
            set
            {
                _running = value;
                Notify(nameof(Verdict));
            }
        }

        public string Verdict => _running ? "실행 중…"
            : _result is null ? "—"
            : _result.Skipped ? "⏭ 건너뜀"
            : _result.Passed ? "✔ 통과" : "✘ 실패";

        public string Expected => _result?.Expected ?? "";

        public string Actual => _result?.Actual ?? "";

        public string Elapsed => _result is null ? "" : $"{_result.ElapsedMs:0}";

        private void Notify([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    private void OnSuiteChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SuiteBox.SelectedItem is not SuiteOption option) return;
        _visibleIds = [.. ToolScenarios.Select(option.Key).Select(s => s.Id)];
        _view.Refresh();
    }

    private async void OnRun(object sender, RoutedEventArgs e) => await RunAsync(_view.Cast<ScenarioRow>().ToList());

    private async void OnRunSelected(object sender, RoutedEventArgs e)
    {
        var selected = ScenarioGrid.SelectedItems.Cast<ScenarioRow>().ToList();
        if (selected.Count > 0) await RunAsync(selected);
    }

    private async Task RunAsync(IReadOnlyList<ScenarioRow> rows)
    {
        RunButton.IsEnabled = RunSelectedButton.IsEnabled = ExportButton.IsEnabled = SuiteBox.IsEnabled = false;
        RunProgress.Maximum = rows.Count;
        RunProgress.Value = 0;
        foreach (var row in rows)
        {
            row.Result = null;
        }

        foreach (var row in rows)
        {
            row.Running = true;
            var results = await Task.Run(() => ScenarioCatalog.RunAsync([row.Scenario]));
            row.Running = false;
            row.Result = results[0];
            RunProgress.Value++;
        }

        var done = _rows.Where(r => r.Result is not null).Select(r => r.Result!).ToList();
        var skipped = done.Count(r => r.Skipped);
        var failed = done.Count(r => !r.Passed);
        SummaryText.Text = $"{done.Count - skipped - failed} 통과 · {failed} 실패 · {skipped} 건너뜀  (실행 {done.Count})";
        RunButton.IsEnabled = RunSelectedButton.IsEnabled = SuiteBox.IsEnabled = true;
        ExportButton.IsEnabled = done.Count > 0;
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var error = (ScenarioGrid.SelectedItem as ScenarioRow)?.Result?.Error;
        ErrorBox.Text = error ?? "";
        ErrorBox.Visibility = error is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void OnExport(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Filter = "JSON (*.json)|*.json", FileName = $"scenario-results-{DateTime.Now:yyyyMMdd-HHmmss}.json" };
        if (dialog.ShowDialog() != true) return;
        var results = _rows.Where(r => r.Result is not null).Select(r => r.Result!);
        try
        {
            await File.WriteAllTextAsync(dialog.FileName, ScenarioCatalog.ToJson(results));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // async void에서 예외가 빠져나가면 앱이 죽는다. 다른 프로그램이 파일을 열고 있는 경우 등.
            System.Windows.MessageBox.Show(ex.Message, "내보내기 실패", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
