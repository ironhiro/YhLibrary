using YhLibrary.Payments.Testing.Scenarios;

namespace YhLibrary.Payments.TestTool.Library;

/// <summary>
/// 결제 외 모듈(Framing · Sockets · Serial · MDB · Serialization · HTTP · gRPC · Native)을 실제 장비 없이 검증하는 시나리오.
/// 결제 시나리오(<see cref="ScenarioCatalog"/>)와 같은 <see cref="Scenario"/> 형식이라 같은 실행기·화면·헤드리스 모드를 쓴다.
/// </summary>
public static partial class LibraryScenarios
{
    /// <summary>시나리오 하나에 허용하는 최대 시간. 넘으면 실패(무한 대기 방지).</summary>
    private static readonly TimeSpan ScenarioTimeout = TimeSpan.FromSeconds(10);

    public static IReadOnlyList<string> Modules { get; } = ["framing", "sockets", "serial", "mdb", "serialization", "http", "grpc", "native"];

    public static IReadOnlyList<Scenario> All { get; } =
    [
        .. Framing(),
        .. Sockets(),
        .. Serial(),
        .. Mdb(),
        .. Serialization(),
        .. Http(),
        .. Grpc(),
        .. Native(),
    ];

    private static Scenario S(string id, string title, string category, Func<CancellationToken, Task<(bool, string, string)>> run) =>
        new(id, title, category, async ct =>
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(ScenarioTimeout);
            try
            {
                return await run(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                return (false, "제한 시간 안에 완료", $"{ScenarioTimeout.TotalSeconds:0}초 초과");
            }
        });

    private static async Task<(bool, string, string)> ExpectThrows<TException>(Func<Task> action, string expected)
        where TException : Exception
    {
        try
        {
            await action().ConfigureAwait(false);
            return (false, expected, "예외 없음");
        }
        catch (TException ex)
        {
            return (true, expected, ex.GetType().Name);
        }
        catch (Exception ex)
        {
            return (false, expected, $"{ex.GetType().Name}: {ex.Message}");
        }
    }
}

/// <summary>테스트 툴이 아는 모든 시나리오와 묶음(suite) 선택.</summary>
public static class ToolScenarios
{
    public const string SuiteAll = "all";
    public const string SuitePayments = "payments";
    public const string SuiteLibrary = "library";

    public static IReadOnlyList<Scenario> All { get; } = [.. ScenarioCatalog.All, .. LibraryScenarios.All];

    public static bool IsLibrary(Scenario s) => LibraryScenarios.Modules.Contains(s.Category);

    /// <summary>suite: all · payments · library · 모듈 이름(framing, mdb …) · 결제 분류(offline, recovery, online).</summary>
    public static IReadOnlyList<Scenario> Select(string? suite) => (suite ?? SuiteAll).ToLowerInvariant() switch
    {
        SuiteAll => All,
        SuitePayments => [.. ScenarioCatalog.All],
        SuiteLibrary => [.. LibraryScenarios.All],
        var category => [.. All.Where(s => s.Category == category)],
    };
}
