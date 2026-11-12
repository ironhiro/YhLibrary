namespace YhLibrary.Payments.Tests;

[TestClass]
public sealed class PaymentMethodIdTests
{
    [TestMethod]
    public void Ctor_MixedCaseWithSpaces_NormalizesToLowerTrimmed()
    {
        var id = new PaymentMethodId("  CARD ");

        Assert.AreEqual("card", id.Value);
        Assert.AreEqual(PaymentMethodId.Card, id);
        Assert.AreEqual(PaymentMethodId.Card.GetHashCode(), id.GetHashCode());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    public void Ctor_Blank_Throws(string value)
    {
        Assert.ThrowsExactly<ArgumentException>(() => new PaymentMethodId(value));
    }

    [TestMethod]
    public void Ctor_Null_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new PaymentMethodId(null!));
    }

    [TestMethod]
    public void ToString_ReturnsValue()
    {
        Assert.AreEqual("qr", PaymentMethodId.QrCode.ToString());
    }
}

[TestClass]
public sealed class RegionCodeTests
{
    [TestMethod]
    public void Ctor_LowerCaseWithSpaces_NormalizesToUpper()
    {
        var region = new RegionCode(" kr ");

        Assert.AreEqual("KR", region.Value);
        Assert.AreEqual(RegionCode.KR, region);
    }

    [TestMethod]
    [DataRow("KOR")]
    [DataRow("K")]
    [DataRow("K1")]
    [DataRow("한국")]
    public void Ctor_NotAlpha2_Throws(string value)
    {
        Assert.ThrowsExactly<ArgumentException>(() => new RegionCode(value));
    }

    [TestMethod]
    public void Ctor_Blank_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new RegionCode(" "));
    }
}

[TestClass]
public sealed class MoneyTests
{
    [TestMethod]
    public void Ctor_LowerCaseCurrency_NormalizesAndEqualsFactory()
    {
        var money = new Money(1500, " krw");

        Assert.AreEqual("KRW", money.Currency);
        Assert.AreEqual(Money.Krw(1500), money);
        Assert.AreEqual("1500 KRW", money.ToString());
    }

    [TestMethod]
    public void Ctor_Zero_IsAllowed()
    {
        Assert.AreEqual(0, new Money(0, "USD").MinorUnits);
    }

    [TestMethod]
    public void Ctor_Negative_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Money(-1, "KRW"));
    }

    [TestMethod]
    [DataRow("KR")]
    [DataRow("KRWX")]
    public void Ctor_CurrencyNotThreeLetters_Throws(string currency)
    {
        Assert.ThrowsExactly<ArgumentException>(() => new Money(1, currency));
    }

    [TestMethod]
    public void Equality_DifferentCurrency_NotEqual()
    {
        Assert.AreNotEqual(new Money(100, "KRW"), new Money(100, "JPY"));
    }
}

[TestClass]
public sealed class PaymentResultTests
{
    [TestMethod]
    [DataRow(PaymentStatus.Approved, true)]
    [DataRow(PaymentStatus.Cancelled, true)]
    [DataRow(PaymentStatus.Declined, false)]
    [DataRow(PaymentStatus.RequiresAction, false)]
    [DataRow(PaymentStatus.Failed, false)]
    [DataRow(PaymentStatus.Unknown, false)]
    public void IsSuccess_ByStatus(PaymentStatus status, bool expected)
    {
        Assert.AreEqual(expected, new PaymentResult { Status = status }.IsSuccess);
    }

    [TestMethod]
    public void Indeterminate_IsUnknownWithNoResponseCode()
    {
        var result = PaymentResult.Indeterminate("lost");

        Assert.AreEqual(PaymentStatus.Unknown, result.Status);
        Assert.AreEqual(PaymentErrorCodes.NoResponse, result.ErrorCode);
        Assert.AreEqual("lost", result.Message);
    }
}
