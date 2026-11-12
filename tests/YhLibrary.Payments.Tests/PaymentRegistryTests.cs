using YhLibrary.Payments.Testing.FakeVan;

namespace YhLibrary.Payments.Tests;

[TestClass]
public sealed class PaymentRegistryTests
{
    [TestMethod]
    public async Task Resolve_UnboundMethod_ThrowsKeyNotFound()
    {
        await using var registry = new PaymentRegistryBuilder()
            .AddProvider(new ScriptedProvider())
            .AddChannel("web", _ => new StubChannel("web"))
            .Bind(PaymentMethodId.Card, "scripted", "web")
            .Build();

        Assert.ThrowsExactly<KeyNotFoundException>(() => registry.Resolve(PaymentMethodId.QrCode));
        Assert.ThrowsExactly<KeyNotFoundException>(() => registry.Resolve(PaymentMethodId.Card, "other"));
    }

    [TestMethod]
    public async Task TryResolve_AmbiguousOrMissing_ReturnsFalse()
    {
        await using var registry = new PaymentRegistryBuilder()
            .AddProvider(new ScriptedProvider(id: "a"))
            .AddProvider(new ScriptedProvider(id: "b"))
            .AddChannel("web", _ => new StubChannel("web"))
            .Bind(PaymentMethodId.Card, "a", "web")
            .Bind(PaymentMethodId.Card, "b", "web")
            .Build();

        Assert.IsFalse(registry.TryResolve(PaymentMethodId.Card, null, out var ambiguous));
        Assert.IsNull(ambiguous);
        Assert.IsFalse(registry.TryResolve(PaymentMethodId.QrCode, null, out _));
        Assert.IsTrue(registry.TryResolve(PaymentMethodId.Card, "B", out var b));
        Assert.AreEqual("b", b!.Provider.Id);
    }

    [TestMethod]
    public async Task Build_TwoMethodsOnOneChannel_ShareSingleChannelInstance()
    {
        var created = 0;
        await using var registry = new PaymentRegistryBuilder()
            .AddProvider(new FakeVanProvider())
            .AddChannel("terminal", _ =>
            {
                created++;
                return new ScriptedLine((_, peer) => ScriptedLine.EchoAsync(peer)).Channel;
            })
            .Bind(PaymentMethodId.Card, FakeVanProvider.ProviderId, "terminal")
            .Bind(PaymentMethodId.QrCode, FakeVanProvider.ProviderId, "terminal")
            .Build();

        Assert.AreEqual(1, created);
        Assert.HasCount(1, registry.Channels);
    }

    [TestMethod]
    public async Task DisposeAsync_DisposesEachChannelOnce()
    {
        var channel = new StubChannel("web");
        var registry = new PaymentRegistryBuilder()
            .AddProvider(new ScriptedProvider())
            .AddChannel("web", _ => channel)
            .Bind(PaymentMethodId.Card, "scripted", "web")
            .Build();

        await registry.DisposeAsync();
        await registry.DisposeAsync();

        Assert.AreEqual(1, channel.DisposeCalls);
    }

    [TestMethod]
    public async Task Providers_ListsRegisteredProvidersEvenWhenUnbound()
    {
        await using var registry = new PaymentRegistryBuilder()
            .AddProvider(new FakeVanProvider())
            .AddProvider(new ScriptedProvider())
            .Build();

        Assert.HasCount(2, registry.Providers);
        Assert.HasCount(0, registry.Processors);
        Assert.HasCount(0, registry.Channels);
    }
}
