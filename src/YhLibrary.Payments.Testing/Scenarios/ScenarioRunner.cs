using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using YhLibrary.Payments.Channels;
using YhLibrary.Payments.Configuration;
using YhLibrary.Payments.Testing.FakePg;
using YhLibrary.Payments.Testing.FakeVan;

namespace YhLibrary.Payments.Testing.Scenarios;

public sealed record ScenarioResult(
    string Id,
    string Title,
    string Category,
    bool Passed,
    string Expected,
    string Actual,
    double ElapsedMs,
    string? Error = null,
    bool Skipped = false);

/// <summary>
/// 환경이 갖춰지지 않아 시나리오를 돌릴 수 없을 때 던진다 (예: 가상 COM 포트 쌍이 없음).
/// 실패가 아니라 건너뜀으로 기록되고, 헤드리스 종료 코드에 영향을 주지 않는다.
/// </summary>
public sealed class ScenarioSkippedException(string reason) : Exception(reason);

/// <summary>시뮬레이터 환경 하나: 가상 단말기 + 가상 PG + 그걸 쓰는 레지스트리.</summary>
public sealed class SimulatorEnvironment : IAsyncDisposable
{
    public const string TerminalChannel = "terminal";
    public const string PgChannel = "pg";

    private SimulatorEnvironment(PaymentRegistry registry, FakeTerminal terminal, FakePgServer pg)
    {
        Registry = registry;
        Terminal = terminal;
        Pg = pg;
    }

    public PaymentRegistry Registry { get; }

    public FakeTerminal Terminal { get; }

    public FakePgServer Pg { get; }

    public IPaymentProcessor Van(PaymentMethodId method) => Registry.Resolve(method, FakeVanProvider.ProviderId);

    public IPaymentProcessor Online(PaymentMethodId method) => Registry.Resolve(method, FakePgProvider.ProviderId);

    /// <summary>인메모리 스트림으로 단말기를 붙인 환경. 채널이 리셋되면 새 연결이 만들어진다.</summary>
    public static SimulatorEnvironment Create(
        TimeSpan? responseTimeout = null,
        bool queryOnUnknown = true,
        FakeTerminalOptions? terminalOptions = null)
    {
        var terminal = new FakeTerminal(terminalOptions ?? new FakeTerminalOptions { ResponseDelay = TimeSpan.FromMilliseconds(5) });
        var pg = new FakePgServer();
        var registry = new PaymentRegistryBuilder()
            .AddProvider(new FakeVanProvider(responseTimeout ?? TimeSpan.FromMilliseconds(400)))
            .AddProvider(new FakePgProvider())
            .AddChannel(TerminalChannel, codec => new DelegateFramedChannel(TerminalChannel, codec!, cancellationToken =>
            {
                var (client, device) = InMemoryDuplexStream.CreatePair();
                _ = terminal.ServeAsync(device, CancellationToken.None);
                return Task.FromResult<Stream>(client);
            }))
            .AddChannel(PgChannel, _ => new HttpPaymentChannel(PgChannel, pg.CreateClient(), ownsClient: true))
            .Bind(PaymentMethodId.Card, FakeVanProvider.ProviderId, TerminalChannel)
            .Bind(PaymentMethodId.QrCode, FakeVanProvider.ProviderId, TerminalChannel)
            .Bind(PaymentMethodId.Card, FakePgProvider.ProviderId, PgChannel)
            .ForRegion(RegionCode.KR)
            .WithProcessorOptions(new PaymentProcessorOptions { QueryOnUnknown = queryOnUnknown })
            .Build();
        return new SimulatorEnvironment(registry, terminal, pg);
    }

    public async ValueTask DisposeAsync()
    {
        await Registry.DisposeAsync();
        Pg.Dispose();
    }
}

public sealed record Scenario(string Id, string Title, string Category, Func<CancellationToken, Task<(bool Passed, string Expected, string Actual)>> Run);

/// <summary>
/// 결제 흐름 회귀 시나리오 모음. WPF 테스트 툴의 "시나리오" 화면과 단위 테스트, QA 하네스가 같은 목록을 쓴다.
/// </summary>
public static class ScenarioCatalog
{
    private static int _order;

    public static IReadOnlyList<Scenario> All { get; } =
    [
        new("card-approve", "카드 승인", "offline", ct => ExpectPay(PaymentMethodId.Card, 5000, PaymentStatus.Approved, ct: ct)),
        new("qr-approve", "QR 승인 (카드와 같은 단말 공유)", "offline", ct => ExpectPay(PaymentMethodId.QrCode, 12000, PaymentStatus.Approved, ct: ct)),
        new("card-decline", "카드 거절 (잔액부족 51)", "offline", ct => ExpectPay(PaymentMethodId.Card, 5001, PaymentStatus.Declined, "51", ct: ct)),
        new("lost-response-reconciled", "응답 유실 → 조회로 승인 확정", "recovery", ct => ExpectPay(PaymentMethodId.Card, 5002, PaymentStatus.Approved, ct: ct)),
        new("no-response-reconciled", "무응답 → 조회 결과 없음(NF) → 미승인으로 확정하지 않고 Unknown 유지", "recovery", ct => ExpectPay(PaymentMethodId.Card, 5003, PaymentStatus.Unknown, PaymentErrorCodes.NoResponse, ct: ct)),
        new("no-response-unknown", "무응답 + 자동조회 끔 → Unknown", "recovery", ct => ExpectPay(PaymentMethodId.Card, 5003, PaymentStatus.Unknown, PaymentErrorCodes.NoResponse, queryOnUnknown: false, ct: ct)),
        new("garbage-frame", "깨진 응답 프레임 → Unknown(프로토콜 오류)", "recovery", ct => ExpectPay(PaymentMethodId.Card, 5004, PaymentStatus.Unknown, PaymentErrorCodes.ProtocolError, queryOnUnknown: false, ct: ct)),
        new("channel-recovers", "타임아웃 후 채널 재연결 → 다음 결제 정상", "recovery", ChannelRecoversAsync),
        new("cancel-flow", "승인 → 취소 → 중복취소 거절", "offline", CancelFlowAsync),
        new("shared-channel-concurrency", "카드·QR 동시 20건 → 프레임 섞임 없음", "offline", ConcurrencyAsync),
        new("channel-unavailable", "단말 연결 실패 → Failed(요청 미전송)", "offline", ChannelUnavailableAsync),
        new("online-checkout", "온라인: 결제창 → 인증 → 조회 승인 → 취소", "online", OnlineCheckoutAsync),
        new("online-server-error", "온라인: PG 500 → Unknown", "online", ct => ExpectOnlinePay(5005, PaymentStatus.Unknown, ct)),
        new("online-decline", "온라인: 한도초과 거절", "online", ct => ExpectOnlinePay(5001, PaymentStatus.Declined, ct)),
    ];

    public static async Task<IReadOnlyList<ScenarioResult>> RunAsync(
        IEnumerable<Scenario>? scenarios = null,
        IProgress<ScenarioResult>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var results = new List<ScenarioResult>();
        foreach (var scenario in scenarios ?? All)
        {
            var sw = Stopwatch.StartNew();
            ScenarioResult result;
            try
            {
                var (passed, expected, actual) = await scenario.Run(cancellationToken);
                result = new ScenarioResult(scenario.Id, scenario.Title, scenario.Category, passed, expected, actual, sw.Elapsed.TotalMilliseconds);
            }
            catch (ScenarioSkippedException skip)
            {
                result = new ScenarioResult(scenario.Id, scenario.Title, scenario.Category, true, "-", $"건너뜀: {skip.Message}", sw.Elapsed.TotalMilliseconds, Skipped: true);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                result = new ScenarioResult(scenario.Id, scenario.Title, scenario.Category, false, "-", "exception", sw.Elapsed.TotalMilliseconds, ex.ToString());
            }

            results.Add(result);
            progress?.Report(result);
        }

        return results;
    }

    public static string ToJson(IEnumerable<ScenarioResult> results) =>
        JsonSerializer.Serialize(results, PaymentsOptions.JsonOptions);

    private static string NextOrderId() => $"SIM-{DateTime.Now:HHmmss}-{Interlocked.Increment(ref _order):D4}";

    private static string Describe(PaymentResult r) => r.ErrorCode is null ? r.Status.ToString() : $"{r.Status} ({r.ErrorCode})";

    private static async Task<(bool, string, string)> ExpectPay(
        PaymentMethodId method, long amount, PaymentStatus status, string? code = null, bool queryOnUnknown = true, CancellationToken ct = default)
    {
        await using var env = SimulatorEnvironment.Create(queryOnUnknown: queryOnUnknown);
        var result = await env.Van(method).PayAsync(new PaymentRequest { OrderId = NextOrderId(), Amount = Money.Krw(amount) }, ct);
        var expected = code is null ? status.ToString() : $"{status} ({code})";
        return (result.Status == status && (code is null || result.ErrorCode == code), expected, Describe(result));
    }

    private static async Task<(bool, string, string)> ChannelRecoversAsync(CancellationToken ct)
    {
        await using var env = SimulatorEnvironment.Create(queryOnUnknown: false);
        var card = env.Van(PaymentMethodId.Card);
        var first = await card.PayAsync(new PaymentRequest { OrderId = NextOrderId(), Amount = Money.Krw(3003) }, ct);
        var second = await card.PayAsync(new PaymentRequest { OrderId = NextOrderId(), Amount = Money.Krw(3000) }, ct);
        return (first.Status == PaymentStatus.Unknown && second.Status == PaymentStatus.Approved,
            "Unknown → Approved", $"{Describe(first)} → {Describe(second)}");
    }

    private static async Task<(bool, string, string)> CancelFlowAsync(CancellationToken ct)
    {
        await using var env = SimulatorEnvironment.Create();
        var card = env.Van(PaymentMethodId.Card);
        var pay = await card.PayAsync(new PaymentRequest { OrderId = NextOrderId(), Amount = Money.Krw(7000) }, ct);
        var cancel = new CancelRequest { TransactionId = pay.TransactionId ?? "", Amount = Money.Krw(7000), ApprovalNumber = pay.ApprovalNumber };
        var first = await card.CancelAsync(cancel, ct);
        var again = await card.CancelAsync(cancel, ct);
        return (pay.Status == PaymentStatus.Approved && first.Status == PaymentStatus.Cancelled && again is { Status: PaymentStatus.Declined, ErrorCode: "C02" },
            "Approved → Cancelled → Declined (C02)", $"{Describe(pay)} → {Describe(first)} → {Describe(again)}");
    }

    private static async Task<(bool, string, string)> ConcurrencyAsync(CancellationToken ct)
    {
        await using var env = SimulatorEnvironment.Create(responseTimeout: TimeSpan.FromSeconds(5));
        var tasks = Enumerable.Range(0, 20).Select(async i =>
        {
            var method = i % 2 == 0 ? PaymentMethodId.Card : PaymentMethodId.QrCode;
            var orderId = NextOrderId();
            var result = await env.Van(method)
                .PayAsync(new PaymentRequest { OrderId = orderId, Amount = Money.Krw(1000 + (i * 10)) }, ct)
                .ConfigureAwait(false);
            return (orderId, Result: result);
        }).ToList();
        var results = await Task.WhenAll(tasks);
        var approved = results.Count(r => r.Result.Status == PaymentStatus.Approved);
        var distinct = results.Select(r => r.Result.TransactionId).Distinct().Count();
        var ledgerMatches = results.All(r => env.Terminal.Ledger.Any(t => t.OrderId == r.orderId && t.TransactionId == r.Result.TransactionId));
        return (approved == 20 && distinct == 20 && ledgerMatches,
            "20 Approved, 20 distinct tx, ledger matches", $"{approved} Approved, {distinct} distinct tx, ledger matches={ledgerMatches}");
    }

    private static async Task<(bool, string, string)> ChannelUnavailableAsync(CancellationToken ct)
    {
        // 열려 있지 않은 로컬 포트를 하나 잡아서 연결 실패를 만든다.
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        await using var registry = new PaymentRegistryBuilder()
            .AddProvider(new FakeVanProvider(TimeSpan.FromMilliseconds(300)))
            .AddChannel(new TcpChannelOptions { Name = "lan", Host = "127.0.0.1", Port = port, ConnectTimeout = TimeSpan.FromSeconds(1) })
            .Bind(PaymentMethodId.Card, FakeVanProvider.ProviderId, "lan")
            .Build();
        var result = await registry.Resolve(PaymentMethodId.Card).PayAsync(new PaymentRequest { OrderId = NextOrderId(), Amount = Money.Krw(1000) }, ct);
        return (result is { Status: PaymentStatus.Failed, ErrorCode: PaymentErrorCodes.ChannelUnavailable },
            $"Failed ({PaymentErrorCodes.ChannelUnavailable})", Describe(result));
    }

    private static async Task<(bool, string, string)> OnlineCheckoutAsync(CancellationToken ct)
    {
        await using var env = SimulatorEnvironment.Create();
        var online = env.Online(PaymentMethodId.Card);
        var orderId = NextOrderId();
        var pay = await online.PayAsync(new PaymentRequest { OrderId = orderId, Amount = Money.Krw(15000) }, ct);
        var completed = env.Pg.CompleteCheckout(orderId);
        var query = await online.QueryAsync(orderId, ct);
        var cancel = await online.CancelAsync(new CancelRequest { TransactionId = query.TransactionId ?? "", Amount = Money.Krw(15000) }, ct);
        var passed = pay.Status == PaymentStatus.RequiresAction && pay.NextAction?.Type == PaymentAction.Redirect
                     && completed && query.Status == PaymentStatus.Approved && cancel.Status == PaymentStatus.Cancelled;
        return (passed, "RequiresAction → Approved → Cancelled", $"{Describe(pay)} → {Describe(query)} → {Describe(cancel)}");
    }

    private static async Task<(bool, string, string)> ExpectOnlinePay(long amount, PaymentStatus status, CancellationToken ct)
    {
        await using var env = SimulatorEnvironment.Create(queryOnUnknown: false);
        var result = await env.Online(PaymentMethodId.Card).PayAsync(new PaymentRequest { OrderId = NextOrderId(), Amount = Money.Krw(amount) }, ct);
        return (result.Status == status, status.ToString(), Describe(result));
    }
}
