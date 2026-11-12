using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using YhLibrary.Framing;

namespace YhLibrary.Payments.Testing.FakeVan;

public enum TerminalBehavior
{
    Approve,
    Decline,

    /// <summary>승인은 처리하지만 응답을 보내지 않는다 → 클라이언트는 Unknown, 조회하면 Approved.</summary>
    ApproveSilently,

    /// <summary>요청을 무시한다 (승인도 안 됨) → Unknown, 조회하면 NF.</summary>
    NoResponse,

    /// <summary>응답 대신 깨진 프레임을 보낸다 → 프로토콜 오류.</summary>
    Garbage,
}

/// <summary>
/// 금액 끝자리로 단말기 동작을 정하는 기본 규칙. 시뮬레이터에서 키보드 없이 시나리오를 재현하기 위함.
/// <code>
/// ...1 원 → 거절(잔액부족)    ...2 원 → 승인했지만 응답 없음
/// ...3 원 → 무응답            ...4 원 → 깨진 프레임
/// 그 외 → 승인
/// </code>
/// </summary>
public static class TerminalRules
{
    public static TerminalBehavior ByLastDigit(long amount) => (amount % 10) switch
    {
        1 => TerminalBehavior.Decline,
        2 => TerminalBehavior.ApproveSilently,
        3 => TerminalBehavior.NoResponse,
        4 => TerminalBehavior.Garbage,
        _ => TerminalBehavior.Approve,
    };
}

public sealed record FakeTerminalOptions
{
    /// <summary>최종 응답 전에 보낼 WAIT 프레임 수 ("카드를 넣어주세요" 등).</summary>
    public int ProgressFrames { get; init; } = 1;

    public TimeSpan ResponseDelay { get; init; } = TimeSpan.FromMilliseconds(50);

    public Func<long, TerminalBehavior> Behavior { get; init; } = TerminalRules.ByLastDigit;
}

public sealed record TerminalLogEntry(DateTimeOffset At, string Direction, string Frame);

/// <summary>
/// 가상 결제 단말기. <see cref="FakeVanProtocol"/>을 말하며 거래 원장을 들고 있어 조회·취소에 응답한다.
/// 스트림 하나(<see cref="ServeAsync"/>)나 TCP 리스너(<see cref="ListenTcpAsync"/>)로 띄울 수 있다.
/// </summary>
public sealed class FakeTerminal(FakeTerminalOptions? options = null)
{
    private readonly ConcurrentDictionary<string, Transaction> _byOrder = new();
    private readonly ConcurrentDictionary<string, Transaction> _byTx = new();
    private int _sequence;

    public FakeTerminalOptions Options { get; set; } = options ?? new FakeTerminalOptions();

    public event Action<TerminalLogEntry>? Logged;

    public IReadOnlyCollection<Transaction> Ledger => [.. _byTx.Values.OrderBy(t => t.At)];

    public sealed record Transaction(string OrderId, string TransactionId, string ApprovalNumber, long Amount, string Currency, string Method, DateTimeOffset At)
    {
        public bool Cancelled { get; set; }
    }

    /// <summary>한 연결(스트림)을 끊길 때까지 처리한다.</summary>
    public async Task ServeAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        var frames = new FramedStreamClient(stream, FakeVanProtocol.CreateCodec());
        while (!cancellationToken.IsCancellationRequested)
        {
            byte[] request;
            try
            {
                request = await frames.ReceiveFrameAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is EndOfStreamException or IOException or ObjectDisposedException or OperationCanceledException)
            {
                return;
            }

            Log("RX", request);
            try
            {
                foreach (var response in await HandleAsync(request, cancellationToken).ConfigureAwait(false))
                {
                    await frames.SendFrameAsync(response, cancellationToken).ConfigureAwait(false);
                    Log("TX", response);
                }
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException)
            {
                // 응답 중에 클라이언트가 끊었거나 중지 요청이 왔다: 연결 종료로 본다.
                return;
            }
        }
    }

    /// <summary>TCP로 단말기를 띄운다. <paramref name="port"/>가 0이면 빈 포트를 고르고, 실제 포트는 <paramref name="onListening"/>으로 알려준다.</summary>
    public async Task ListenTcpAsync(int port, Action<IPEndPoint>? onListening = null, CancellationToken cancellationToken = default)
    {
        var listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();
        onListening?.Invoke((IPEndPoint)listener.LocalEndpoint);
        var sessions = new List<Task>();
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var client = await listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
                sessions.Add(Task.Run(async () =>
                {
                    using (client)
                    {
                        await ServeAsync(client.GetStream(), cancellationToken).ConfigureAwait(false);
                    }
                }, CancellationToken.None));

                foreach (var done in sessions.Where(t => t.IsFaulted))
                {
                    LogError(done.Exception!.GetBaseException());
                }

                sessions.RemoveAll(t => t.IsCompleted);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        finally
        {
            listener.Stop();
            try
            {
                await Task.WhenAll(sessions).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // 중지 요청에 따른 세션 취소는 정상 종료다.
            }
        }
    }

    public void ClearLedger()
    {
        _byOrder.Clear();
        _byTx.Clear();
    }

    private async Task<IReadOnlyList<byte[]>> HandleAsync(byte[] request, CancellationToken ct)
    {
        string[] f;
        try
        {
            f = FakeVanProtocol.Decode(request);
        }
        catch (FormatException ex)
        {
            return [FakeVanProtocol.Encode("NG", "E99", Sanitize(ex.Message))];
        }

        var responses = new List<byte[]>();
        switch (f)
        {
            case ["PAY", var orderId, var amountText, var currency, var method, _]
                when long.TryParse(amountText, NumberStyles.None, CultureInfo.InvariantCulture, out var amount):
            {
                for (var i = 0; i < Options.ProgressFrames; i++)
                {
                    responses.Add(FakeVanProtocol.Encode("WAIT", method == "qr" ? "SCAN QR" : "INSERT CARD"));
                }

                await Task.Delay(Options.ResponseDelay, ct).ConfigureAwait(false);
                switch (Options.Behavior(amount))
                {
                    case TerminalBehavior.Approve:
                        responses.Add(Approve(orderId, amount, currency, method));
                        break;
                    case TerminalBehavior.ApproveSilently:
                        Approve(orderId, amount, currency, method);
                        responses.Clear();
                        break;
                    case TerminalBehavior.Decline:
                        responses.Add(FakeVanProtocol.Encode("NG", "51", "INSUFFICIENT FUNDS"));
                        break;
                    case TerminalBehavior.NoResponse:
                        responses.Clear();
                        break;
                    case TerminalBehavior.Garbage:
                        responses.Add([0x00, 0xFF, 0x13]);
                        break;
                }

                break;
            }

            case ["CAN", var tx, var amountText, _, _]:
                if (!_byTx.TryGetValue(tx, out var original))
                {
                    responses.Add(FakeVanProtocol.Encode("NG", "C01", "ORIGINAL NOT FOUND"));
                }
                else if (original.Cancelled)
                {
                    responses.Add(FakeVanProtocol.Encode("NG", "C02", "ALREADY CANCELLED"));
                }
                else if (amountText != original.Amount.ToString(CultureInfo.InvariantCulture))
                {
                    responses.Add(FakeVanProtocol.Encode("NG", "C03", "AMOUNT MISMATCH"));
                }
                else
                {
                    original.Cancelled = true;
                    responses.Add(FakeVanProtocol.Encode("CX", tx));
                }

                break;

            case ["QRY", var orderId]:
                responses.Add(_byOrder.TryGetValue(orderId, out var found)
                    ? found.Cancelled
                        ? FakeVanProtocol.Encode("CX", found.TransactionId)
                        : FakeVanProtocol.Encode("OK", found.TransactionId, found.ApprovalNumber, FakeVanProtocol.FormatTimestamp(found.At))
                    : FakeVanProtocol.Encode("NF", orderId));
                break;

            default:
                responses.Add(FakeVanProtocol.Encode("NG", "E98", "UNKNOWN COMMAND"));
                break;
        }

        return responses;
    }

    private byte[] Approve(string orderId, long amount, string currency, string method)
    {
        var seq = Interlocked.Increment(ref _sequence);
        var tx = new Transaction(orderId, $"T{seq:D8}", $"{Random.Shared.Next(0, 99_999_999):D8}", amount, currency, method, DateTimeOffset.Now);
        _byOrder[orderId] = tx;
        _byTx[tx.TransactionId] = tx;
        return FakeVanProtocol.Encode("OK", tx.TransactionId, tx.ApprovalNumber, FakeVanProtocol.FormatTimestamp(tx.At));
    }

    private void Log(string direction, byte[] frame)
    {
        var text = frame.All(b => b is >= 0x20 and <= 0x7E)
            ? System.Text.Encoding.ASCII.GetString(frame)
            : Convert.ToHexString(frame);
        Logged?.Invoke(new TerminalLogEntry(DateTimeOffset.Now, direction, text));
    }

    private void LogError(Exception ex) =>
        Logged?.Invoke(new TerminalLogEntry(DateTimeOffset.Now, "ERR", $"{ex.GetType().Name}: {ex.Message}"));

    private static string Sanitize(string message) => message.Replace(FakeVanProtocol.Separator, '/');
}
