using YhLibrary.Payments.Configuration;
using YhLibrary.Payments.Testing.FakePg;
using YhLibrary.Payments.Testing.FakeVan;

namespace YhLibrary.Payments.Tests;

[TestClass]
public sealed class PaymentRegistryBuilderTests
{
    private static TcpChannelOptions Lan(string name = "lan") => new() { Name = name, Host = "127.0.0.1", Port = 9100 };

    [TestMethod]
    public async Task Build_UnknownProvider_Throws()
    {
        var builder = new PaymentRegistryBuilder()
            .AddChannel(Lan())
            .Bind(PaymentMethodId.Card, "nope", "lan");

        var ex = Assert.ThrowsExactly<InvalidOperationException>(() => builder.Build());

        StringAssert.Contains(ex.Message, "nope");
        await Task.CompletedTask;
    }

    [TestMethod]
    public void Build_UnsupportedMethod_Throws()
    {
        var builder = new PaymentRegistryBuilder()
            .AddProvider(new FakeVanProvider())
            .AddChannel(Lan())
            .Bind(PaymentMethodId.Cash, FakeVanProvider.ProviderId, "lan");

        var ex = Assert.ThrowsExactly<InvalidOperationException>(() => builder.Build());

        StringAssert.Contains(ex.Message, "does not support");
    }

    [TestMethod]
    public void Build_RegionNotServed_Throws()
    {
        var builder = new PaymentRegistryBuilder()
            .AddProvider(new FakeVanProvider())
            .AddChannel(Lan())
            .Bind(PaymentMethodId.Card, FakeVanProvider.ProviderId, "lan")
            .ForRegion(RegionCode.US);

        var ex = Assert.ThrowsExactly<InvalidOperationException>(() => builder.Build());

        StringAssert.Contains(ex.Message, "US");
    }

    [TestMethod]
    public void Build_OfflineProviderOnHttpChannel_Throws()
    {
        var builder = new PaymentRegistryBuilder()
            .AddProvider(new FakeVanProvider())
            .AddChannel(new HttpChannelOptions { Name = "web", BaseAddress = new Uri("https://example.invalid/") })
            .Bind(PaymentMethodId.Card, FakeVanProvider.ProviderId, "web");

        Assert.ThrowsExactly<InvalidOperationException>(() => builder.Build());
    }

    [TestMethod]
    public async Task Resolve_MethodBoundToTwoProviders_RequiresProviderId()
    {
        await using var registry = new PaymentRegistryBuilder()
            .AddProvider(new FakeVanProvider())
            .AddProvider(new FakePgProvider())
            .AddChannel(Lan())
            .AddChannel(new HttpChannelOptions { Name = "web", BaseAddress = new Uri("https://example.invalid/") })
            .Bind(PaymentMethodId.Card, FakeVanProvider.ProviderId, "lan")
            .Bind(PaymentMethodId.Card, FakePgProvider.ProviderId, "web")
            .Build();

        Assert.ThrowsExactly<InvalidOperationException>(() => registry.Resolve(PaymentMethodId.Card));
        Assert.AreEqual(FakePgProvider.ProviderId, registry.Resolve(PaymentMethodId.Card, "FAKEPG").Provider.Id);
    }

    [TestMethod]
    public async Task FindProviders_FiltersByRegionMethodAndMode()
    {
        await using var registry = new PaymentRegistryBuilder()
            .AddProvider(new FakeVanProvider())
            .AddProvider(new FakePgProvider())
            .Build();

        var jpCard = registry.FindProviders(RegionCode.JP, PaymentMethodId.Card).Select(p => p.Id).ToList();
        var krOnline = registry.FindProviders(RegionCode.KR, mode: PaymentMode.Online).Select(p => p.Id).ToList();

        CollectionAssert.AreEqual(new[] { FakeVanProvider.ProviderId }, jpCard);
        CollectionAssert.AreEqual(new[] { FakePgProvider.ProviderId }, krOnline);
    }

    [TestMethod]
    public async Task Configure_FromJson_BindsChannelsAndMethods()
    {
        const string json = """
            {
              // 주석 허용
              "region": "KR",
              "channels": [
                { "type": "serial", "name": "terminal", "port": { "portName": "COM9", "baudRate": 115200, "parity": "None" } },
                { "type": "tcp", "name": "lan", "host": "127.0.0.1", "port": 9100 }
              ],
              "methods": [
                { "method": "CARD", "provider": "fakevan", "channel": "terminal" },
                { "method": "qr", "provider": "fakevan", "channel": "terminal" }
              ],
              "processor": { "queryOnUnknown": false }
            }
            """;

        var options = PaymentsOptions.FromJson(json);
        await using var registry = new PaymentRegistryBuilder()
            .AddProvider(new FakeVanProvider())
            .Configure(options)
            .Build();

        Assert.HasCount(2, registry.Processors);
        Assert.AreSame(registry.Resolve(PaymentMethodId.Card).Method.Channel, registry.Resolve(PaymentMethodId.QrCode).Method.Channel);
        Assert.HasCount(1, registry.Channels);
    }

    [TestMethod]
    public void AddProvider_SameIdTwice_Throws()
    {
        var builder = new PaymentRegistryBuilder().AddProvider(new FakeVanProvider());

        Assert.ThrowsExactly<InvalidOperationException>(() => builder.AddProvider(new FakeVanProvider()));
    }

    [TestMethod]
    public void AddChannel_SameNameIgnoringCase_Throws()
    {
        var builder = new PaymentRegistryBuilder().AddChannel(Lan("lan"));

        var ex = Assert.ThrowsExactly<InvalidOperationException>(() => builder.AddChannel(Lan("LAN")));

        StringAssert.Contains(ex.Message, "already defined");
    }

    [TestMethod]
    public void Build_UndefinedChannel_Throws()
    {
        var builder = new PaymentRegistryBuilder()
            .AddProvider(new FakeVanProvider())
            .Bind(PaymentMethodId.Card, FakeVanProvider.ProviderId, "ghost");

        var ex = Assert.ThrowsExactly<InvalidOperationException>(() => builder.Build());

        StringAssert.Contains(ex.Message, "ghost");
    }

    [TestMethod]
    public void Build_SameMethodAndProviderBoundTwice_Throws()
    {
        var builder = new PaymentRegistryBuilder()
            .AddProvider(new FakeVanProvider())
            .AddChannel(Lan("a"))
            .AddChannel(Lan("b"))
            .Bind(PaymentMethodId.Card, FakeVanProvider.ProviderId, "a")
            .Bind(new PaymentMethodId("CARD"), "FakeVan", "b");

        var ex = Assert.ThrowsExactly<InvalidOperationException>(() => builder.Build());

        StringAssert.Contains(ex.Message, "more than once");
    }

    [TestMethod]
    public void Build_OnlineProviderOnFramedChannel_ThrowsNoCodec()
    {
        var builder = new PaymentRegistryBuilder()
            .AddProvider(new FakePgProvider())
            .AddChannel(Lan())
            .Bind(PaymentMethodId.Card, FakePgProvider.ProviderId, "lan");

        var ex = Assert.ThrowsExactly<InvalidOperationException>(() => builder.Build());

        StringAssert.Contains(ex.Message, "no offline provider");
    }

    [TestMethod]
    public void Build_FramedChannelSharedByTwoOfflineProviders_Throws()
    {
        var builder = new PaymentRegistryBuilder()
            .AddProvider(new FakeVanProvider())
            .AddProvider(new ScriptedProvider(id: "othervan", mode: PaymentMode.Offline, codec: FakeVanProtocol.CreateCodec()))
            .AddChannel(Lan())
            .Bind(PaymentMethodId.Card, FakeVanProvider.ProviderId, "lan")
            .Bind(PaymentMethodId.Card, "othervan", "lan");

        var ex = Assert.ThrowsExactly<InvalidOperationException>(() => builder.Build());

        StringAssert.Contains(ex.Message, "several offline providers");
    }

    [TestMethod]
    public void Build_ProcessorCreationFails_DisposesChannelsAlreadyCreated()
    {
        var stub = new StubChannel("terminal");
        var builder = new PaymentRegistryBuilder()
            .AddProvider(new FakeVanProvider())
            .AddChannel("terminal", _ => stub) // not an IFramedChannel -> FakeVan handler creation fails
            .Bind(PaymentMethodId.Card, FakeVanProvider.ProviderId, "terminal");

        Assert.ThrowsExactly<InvalidOperationException>(() => builder.Build());

        Assert.AreEqual(1, stub.DisposeCalls);
    }

    [TestMethod]
    public void Build_ValidationFails_NoChannelIsCreated()
    {
        var created = 0;
        var builder = new PaymentRegistryBuilder()
            .AddProvider(new FakeVanProvider())
            .AddChannel("terminal", _ =>
            {
                created++;
                return new StubChannel();
            })
            .Bind(PaymentMethodId.Card, FakeVanProvider.ProviderId, "terminal")
            .Bind(PaymentMethodId.Cash, FakeVanProvider.ProviderId, "terminal");

        Assert.ThrowsExactly<InvalidOperationException>(() => builder.Build());

        Assert.AreEqual(0, created);
    }

    [TestMethod]
    public async Task Build_OfflineChannelFactory_ReceivesBoundProvidersCodec()
    {
        var provider = new FakeVanProvider();
        Framing.IFrameCodec? seen = null;
        await using var registry = new PaymentRegistryBuilder()
            .AddProvider(provider)
            .AddChannel("terminal", codec =>
            {
                seen = codec;
                return new ScriptedLine((_, peer) => ScriptedLine.EchoAsync(peer), codec).Channel;
            })
            .Bind(PaymentMethodId.Card, FakeVanProvider.ProviderId, "terminal")
            .Build();

        Assert.AreSame(provider.FrameCodec, seen);
    }

    [TestMethod]
    public void Configure_InvalidRegion_Throws()
    {
        var options = new PaymentsOptions { Region = "KOR" };

        Assert.ThrowsExactly<ArgumentException>(() => new PaymentRegistryBuilder().Configure(options));
    }

    [TestMethod]
    public async Task Configure_ProcessorOptions_AppliedToProcessors()
    {
        var handler = new ScriptedHandler { Pay = (_, _) => Task.FromException<PaymentResult>(new TimeoutException()) };
        await using var registry = new PaymentRegistryBuilder()
            .AddProvider(new ScriptedProvider(handler))
            .AddChannel("web", _ => new StubChannel("web") { IsOpen = true })
            .Configure(new PaymentsOptions
            {
                Methods = [new PaymentMethodBinding { Method = "card", Provider = "scripted", Channel = "web" }],
                Processor = new PaymentProcessorOptions { QueryOnUnknown = false },
            })
            .Build();

        var result = await registry.Resolve(PaymentMethodId.Card).PayAsync(new PaymentRequest { OrderId = "O", Amount = Money.Krw(10) });

        Assert.AreEqual(PaymentStatus.Unknown, result.Status);
        Assert.AreEqual(0, handler.QueryCalls);
    }
}
