using YhLibrary.Framing;
using YhLibrary.Payments.Channels;
using YhLibrary.Payments.Testing;
using YhLibrary.Payments.Testing.FakeVan;

namespace YhLibrary.Payments.Tests;

/// <summary>Hand-written test doubles shared by the Payments tests (no mocking library).</summary>
internal sealed class StubChannel(string name = "stub") : IPaymentChannel
{
    public Func<CancellationToken, Task>? OnOpen { get; set; }

    public int OpenCalls { get; private set; }

    public int DisposeCalls { get; private set; }

    public string Name { get; } = name;

    public bool IsOpen { get; set; }

    public async Task OpenAsync(CancellationToken cancellationToken = default)
    {
        OpenCalls++;
        if (OnOpen is not null) await OnOpen(cancellationToken);
        IsOpen = true;
    }

    public Task CloseAsync(CancellationToken cancellationToken = default)
    {
        IsOpen = false;
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        DisposeCalls++;
        IsOpen = false;
        return ValueTask.CompletedTask;
    }
}

internal sealed class ScriptedHandler : IPaymentHandler
{
    public Func<PaymentRequest, CancellationToken, Task<PaymentResult>> Pay { get; set; } =
        (_, _) => Task.FromResult(new PaymentResult { Status = PaymentStatus.Approved, TransactionId = "TX" });

    public Func<CancelRequest, CancellationToken, Task<PaymentResult>> Cancel { get; set; } =
        (r, _) => Task.FromResult(new PaymentResult { Status = PaymentStatus.Cancelled, TransactionId = r.TransactionId });

    public Func<string, CancellationToken, Task<PaymentResult>> Query { get; set; } =
        (_, _) => Task.FromResult(PaymentResult.Fail(PaymentErrorCodes.NotSupported, "query not supported"));

    public int PayCalls { get; private set; }

    public int CancelCalls { get; private set; }

    public int QueryCalls { get; private set; }

    public CancellationToken LastQueryToken { get; private set; }

    public Task<PaymentResult> PayAsync(PaymentRequest request, CancellationToken cancellationToken = default)
    {
        PayCalls++;
        return Pay(request, cancellationToken);
    }

    public Task<PaymentResult> CancelAsync(CancelRequest request, CancellationToken cancellationToken = default)
    {
        CancelCalls++;
        return Cancel(request, cancellationToken);
    }

    public Task<PaymentResult> QueryAsync(string orderId, CancellationToken cancellationToken = default)
    {
        QueryCalls++;
        LastQueryToken = cancellationToken;
        return Query(orderId, cancellationToken);
    }
}

/// <summary>Provider whose single handler is supplied by the test.</summary>
internal sealed class ScriptedProvider : PaymentProviderBase
{
    private readonly IPaymentHandler _handler;

    public ScriptedProvider(
        IPaymentHandler? handler = null,
        string id = "scripted",
        PaymentMode mode = PaymentMode.Online,
        IFrameCodec? codec = null,
        IEnumerable<RegionCode>? regions = null,
        bool registerCardTwice = false)
        : base(id, mode, regions ?? [RegionCode.KR], codec)
    {
        _handler = handler ?? new ScriptedHandler();
        Register(PaymentMethodId.Card, _ => _handler);
        if (registerCardTwice) Register(PaymentMethodId.Card, _ => _handler);
    }

    public void RegisterLate(PaymentMethodId method) => Register(method, _ => _handler);
}

internal sealed record StubPaymentMethod(PaymentMethodId Id, PaymentMode Mode, IPaymentChannel Channel) : IPaymentMethod;

/// <summary>
/// A <see cref="DelegateFramedChannel"/> whose every (re)connection is served by <paramref name="serve"/> on the device side.
/// The argument is the zero-based connection index.
/// </summary>
internal sealed class ScriptedLine
{
    private int _opens;

    public ScriptedLine(Func<int, FramedStreamClient, Task> serve, IFrameCodec? codec = null)
    {
        var frameCodec = codec ?? FakeVanProtocol.CreateCodec();
        Channel = new DelegateFramedChannel("line", frameCodec, openToken =>
        {
            var index = Interlocked.Increment(ref _opens) - 1;
            var (client, device) = InMemoryDuplexStream.CreatePair();
            var peer = new FramedStreamClient(device, frameCodec);
            _ = Task.Run(async () =>
            {
                try
                {
                    await serve(index, peer);
                }
                catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException)
                {
                    // client side went away
                }
            });
            return Task.FromResult<Stream>(client);
        });
    }

    public DelegateFramedChannel Channel { get; }

    public int Opens => Volatile.Read(ref _opens);

    public static async Task EchoAsync(FramedStreamClient peer)
    {
        while (true)
        {
            var frame = await peer.ReceiveFrameAsync();
            await peer.SendFrameAsync(frame);
        }
    }
}
