using System.IO;
using System.Windows;
using YhLibrary.Payments.Testing.Scenarios;
using YhLibrary.Payments.TestTool.Library;

namespace YhLibrary.Payments.TestTool;

public partial class App : Application
{
    /// <summary>
    /// 헤드리스 모드: <c>YhPayTestTool.exe --run-scenarios out.json [--suite all|payments|library|&lt;모듈&gt;]</c>
    /// 창을 띄우지 않고 시나리오를 돌려 JSON으로 저장한다. 하나라도 실패하면 종료 코드 1 (건너뜀은 실패 아님). (QA 하네스·CI용)
    /// </summary>
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var args = e.Args;
        var index = Array.IndexOf(args, "--run-scenarios");
        if (index < 0)
        {
            new MainWindow().Show();
            return;
        }

        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var output = index + 1 < args.Length && !args[index + 1].StartsWith("--", StringComparison.Ordinal) ? args[index + 1] : "scenario-results.json";
        var suiteIndex = Array.IndexOf(args, "--suite");
        var suite = suiteIndex >= 0 && suiteIndex + 1 < args.Length ? args[suiteIndex + 1] : ToolScenarios.SuiteAll;
        try
        {
            var scenarios = ToolScenarios.Select(suite);
            if (scenarios.Count == 0) throw new ArgumentException($"unknown suite '{suite}'");
            var results = await ScenarioCatalog.RunAsync(scenarios);
            await File.WriteAllTextAsync(output, ScenarioCatalog.ToJson(results));
            Shutdown(results.All(r => r.Passed) ? 0 : 1);
        }
        catch (Exception ex)
        {
            await File.WriteAllTextAsync(output + ".error.txt", ex.ToString());
            Shutdown(2);
        }
    }
}
