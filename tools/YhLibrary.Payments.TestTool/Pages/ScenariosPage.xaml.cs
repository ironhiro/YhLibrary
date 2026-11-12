using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using YhLibrary.Payments.Testing.Scenarios;

namespace YhLibrary.Payments.TestTool.Pages;

public partial class ScenariosPage : Page
{
    private readonly ObservableCollection<ScenarioRow> _rows;

    public ScenariosPage()
    {
        InitializeComponent();
        _rows = [.. ScenarioCatalog.All.Select(s => new ScenarioRow(s))];
        ScenarioGrid.ItemsSource = _rows;
    }

    public sealed class ScenarioRow(Scenario scenario) : INotifyPropertyChanged
    {
        private ScenarioResult? _result;
        private bool _running;

        public event PropertyChangedEventHandler? PropertyChanged;

        public Scenario Scenario { get; } = scenario;

        public string Id => Scenario.Id;

        public string Title => Scenario.Title;

        public string Category => Scenario.Category;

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

        public string Verdict => _running ? "실행 중…" : _result is null ? "—" : _result.Passed ? "✔ 통과" : "✘ 실패";

        public string Expected => _result?.Expected ?? "";

        public string Actual => _result?.Actual ?? "";

        public string Elapsed => _result is null ? "" : $"{_result.ElapsedMs:0}";

        private void Notify([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    private async void OnRun(object sender, RoutedEventArgs e) => await RunAsync(_rows.ToList());

    private async void OnRunSelected(object sender, RoutedEventArgs e)
    {
        var selected = ScenarioGrid.SelectedItems.Cast<ScenarioRow>().ToList();
        if (selected.Count > 0) await RunAsync(selected);
    }

    private async Task RunAsync(IReadOnlyList<ScenarioRow> rows)
    {
        RunButton.IsEnabled = RunSelectedButton.IsEnabled = ExportButton.IsEnabled = false;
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

        var done = _rows.Where(r => r.Result is not null).ToList();
        SummaryText.Text = $"{done.Count(r => r.Result!.Passed)} / {done.Count} 통과";
        RunButton.IsEnabled = RunSelectedButton.IsEnabled = true;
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
