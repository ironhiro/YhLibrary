using System.IO;
using System.Windows;
using YhLibrary.Payments.Testing.Scenarios;

namespace YhLibrary.Payments.TestTool;

public partial class App : Application
{
    /// <summary>
    /// 헤드리스 모드: <c>YhPayTestTool.exe --run-scenarios out.json</c>
    /// 창을 띄우지 않고 시나리오를 모두 돌려 JSON으로 저장한다. 하나라도 실패하면 종료 코드 1. (QA 하네스·CI용)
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
        var output = index + 1 < args.Length ? args[index + 1] : "scenario-results.json";
        try
        {
            var results = await ScenarioCatalog.RunAsync();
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
