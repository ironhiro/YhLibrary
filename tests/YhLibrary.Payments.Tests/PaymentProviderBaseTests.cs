using YhLibrary.Payments.Channels;
using YhLibrary.Payments.Testing.FakeVan;

namespace YhLibrary.Payments.Tests;

[TestClass]
public sealed class PaymentProviderBaseTests
{
    [TestMethod]
    public void Descriptor_ReflectsRegisteredMethodsAndNormalizedId()
    {
        var provider = new ScriptedProvider(id: "  MyPG ", regions: [RegionCode.KR, RegionCode.US]);

        var descriptor = provider.Descriptor;

        Assert.AreEqual("mypg", descriptor.Id);
        Assert.AreEqual(PaymentMode.Online, descriptor.Mode);
        Assert.IsTrue(descriptor.Supports(PaymentMethodId.Card));
        Assert.IsFalse(descriptor.Supports(PaymentMethodId.Cash));
        Assert.IsTrue(descriptor.Supports(RegionCode.US));
        Assert.IsFalse(descriptor.Supports(RegionCode.JP));
    }

    [TestMethod]
    public void Ctor_OfflineWithoutCodec_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new ScriptedProvider(mode: PaymentMode.Offline));
    }

    [TestMethod]
    public void Ctor_NoRegions_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new ScriptedProvider(regions: []));
    }

    [TestMethod]
    public void Ctor_BlankId_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new ScriptedProvider(id: " "));
    }

    [TestMethod]
    public void Register_SameMethodTwice_Throws()
    {
        var ex = Assert.ThrowsExactly<InvalidOperationException>(() => new ScriptedProvider(registerCardTwice: true));

        StringAssert.Contains(ex.Message, "already registered");
    }

    [TestMethod]
    public void Register_AfterDescriptorRead_Throws()
    {
        var provider = new ScriptedProvider();
        _ = provider.Descriptor;

        Assert.ThrowsExactly<InvalidOperationException>(() => provider.RegisterLate(PaymentMethodId.QrCode));
    }

    [TestMethod]
    public void Register_BeforeDescriptorRead_IsReflected()
    {
        var provider = new ScriptedProvider();
        provider.RegisterLate(PaymentMethodId.QrCode);

        Assert.IsTrue(provider.Descriptor.Supports(PaymentMethodId.QrCode));
    }

    [TestMethod]
    public void CreateHandler_UnsupportedMethod_ThrowsNotSupported()
    {
        var provider = new FakeVanProvider();

        Assert.ThrowsExactly<NotSupportedException>(() =>
            provider.CreateHandler(new StubPaymentMethod(PaymentMethodId.Cash, PaymentMode.Offline, new StubChannel())));
    }

    [TestMethod]
    public void CreateHandler_WrongChannelKind_ThrowsWithChannelName()
    {
        var provider = new FakeVanProvider();
        var method = new StubPaymentMethod(PaymentMethodId.Card, PaymentMode.Offline, new StubChannel("web"));

        var ex = Assert.ThrowsExactly<InvalidOperationException>(() => provider.CreateHandler(method));

        StringAssert.Contains(ex.Message, nameof(IFramedChannel));
        StringAssert.Contains(ex.Message, "web");
    }
}
