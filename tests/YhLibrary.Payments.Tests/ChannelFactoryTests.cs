using System.Net;
using YhLibrary.Framing;
using YhLibrary.Payments.Channels;
using YhLibrary.Payments.Configuration;
using YhLibrary.Payments.Testing.FakePg;
using YhLibrary.Payments.Testing.FakeVan;

namespace YhLibrary.Payments.Tests;

[TestClass]
public sealed class ChannelFactoryTests
{
    private sealed record UsbChannelOptions : ChannelOptions;

    [TestMethod]
    public async Task Create_HttpOptions_ReturnsClosedHttpChannel()
    {
        await using var channel = new ChannelFactory().Create(
            new HttpChannelOptions { Name = "web", BaseAddress = new Uri("https://pg.test/"), Timeout = TimeSpan.FromSeconds(3) }, codec: null);

        var http = Assert.IsInstanceOfType<HttpPaymentChannel>(channel);
        Assert.AreEqual("web", http.Name);
        Assert.AreEqual(new Uri("https://pg.test/"), http.Http.BaseAddress);
        Assert.AreEqual(TimeSpan.FromSeconds(3), http.Http.Timeout);
        Assert.IsFalse(http.IsOpen);
    }

    [TestMethod]
    public async Task Create_TcpWithCodec_ReturnsClosedTcpChannel()
    {
        await using var channel = new ChannelFactory().Create(
            new TcpChannelOptions { Name = "lan", Host = "127.0.0.1", Port = 9100 }, FakeVanProtocol.CreateCodec());

        Assert.IsInstanceOfType<TcpFramedChannel>(channel);
        Assert.IsFalse(channel.IsOpen);
    }

    [TestMethod]
    public void Create_TcpWithoutCodec_ThrowsNamingChannel()
    {
        var ex = Assert.ThrowsExactly<InvalidOperationException>(() =>
            new ChannelFactory().Create(new TcpChannelOptions { Name = "lan", Host = "127.0.0.1", Port = 9100 }, codec: null));

        StringAssert.Contains(ex.Message, "lan");
    }

    [TestMethod]
    public void Create_UnregisteredOptionsType_ThrowsNotSupported()
    {
        Assert.ThrowsExactly<NotSupportedException>(() => new ChannelFactory().Create(new UsbChannelOptions { Name = "usb" }, null));
    }

    [TestMethod]
    public void Register_CustomOptions_UsesCreatorAndPassesCodec()
    {
        IFrameCodec? seen = null;
        var codec = FakeVanProtocol.CreateCodec();
        var stub = new StubChannel("usb");
        var factory = new ChannelFactory().Register<UsbChannelOptions>((o, c) =>
        {
            seen = c;
            return stub;
        });

        var channel = factory.Create(new UsbChannelOptions { Name = "usb" }, codec);

        Assert.AreSame(stub, channel);
        Assert.AreSame(codec, seen);
    }
}

[TestClass]
public sealed class HttpPaymentChannelTests
{
    [TestMethod]
    public async Task OpenClose_TogglesIsOpen()
    {
        await using var channel = new HttpPaymentChannel("web", new HttpClient());

        await channel.OpenAsync();
        Assert.IsTrue(channel.IsOpen);
        await channel.CloseAsync();
        Assert.IsFalse(channel.IsOpen);
    }

    [TestMethod]
    public async Task DisposeAsync_NotOwningClient_LeavesClientUsable()
    {
        using var pg = new FakePgServer();
        using var http = pg.CreateClient();
        var channel = new HttpPaymentChannel("web", http, ownsClient: false);

        await channel.DisposeAsync();

        using var response = await http.GetAsync("payments/none");
        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
        Assert.IsFalse(channel.IsOpen);
    }

    [TestMethod]
    public async Task DisposeAsync_OwningClient_DisposesClient()
    {
        using var pg = new FakePgServer();
        var http = pg.CreateClient();
        var channel = new HttpPaymentChannel("web", http, ownsClient: true);

        await channel.DisposeAsync();

        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => http.GetAsync("payments/none"));
    }

    [TestMethod]
    public void Ctor_BlankName_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new HttpPaymentChannel(" ", new HttpClient()));
    }
}

[TestClass]
public sealed class TcpFramedChannelTests
{
    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(65536)]
    public void Ctor_PortOutOfRange_Throws(int port)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TcpFramedChannel("lan", "127.0.0.1", port, FakeVanProtocol.CreateCodec()));
    }

    [TestMethod]
    public async Task PayAsync_OverLoopbackToFakeTerminal_Approves()
    {
        using var cts = new CancellationTokenSource();
        var terminal = new FakeTerminal(new FakeTerminalOptions { ResponseDelay = TimeSpan.Zero });
        var listening = new TaskCompletionSource<IPEndPoint>(TaskCreationOptions.RunContinuationsAsynchronously);
        var server = terminal.ListenTcpAsync(0, ep => listening.SetResult(ep), cts.Token);
        var endpoint = await listening.Task;

        await using (var channel = new TcpFramedChannel("lan", "127.0.0.1", endpoint.Port, FakeVanProtocol.CreateCodec(), TimeSpan.FromMilliseconds(500)))
        {
            var processor = new PaymentProcessor(
                new FakeVanProvider(TimeSpan.FromMilliseconds(500)),
                new StubPaymentMethod(PaymentMethodId.Card, PaymentMode.Offline, channel));

            var result = await processor.PayAsync(new PaymentRequest { OrderId = "TCP-1", Amount = Money.Krw(1000) });

            Assert.AreEqual(PaymentStatus.Approved, result.Status);
            Assert.IsTrue(channel.IsOpen);
        }

        await cts.CancelAsync();
        await server;
        Assert.HasCount(1, terminal.Ledger);
    }
}
