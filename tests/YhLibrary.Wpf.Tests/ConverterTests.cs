using System.Globalization;
using System.Windows;
using YhLibrary.Wpf.Converters;

namespace YhLibrary.Wpf.Tests;

[TestClass]
public sealed class ConverterTests
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    [TestMethod]
    [DataRow(0, "01")]
    [DataRow(8, "09")]
    [DataRow(99, "100")]
    public void IndexToNumber_IsOneBasedTwoDigits(int index, string expected) =>
        Assert.AreEqual(expected, new IndexToNumberConverter().Convert(index, typeof(string), null!, Culture));

    [TestMethod]
    public void IndexToNumber_NonIntIsEmpty() =>
        Assert.AreEqual("", new IndexToNumberConverter().Convert("x", typeof(string), null!, Culture));

    [TestMethod]
    public void InverseBool_FlipsBothWays()
    {
        var c = new InverseBoolConverter();
        Assert.AreEqual(false, c.Convert(true, typeof(bool), null!, Culture));
        Assert.AreEqual(true, c.Convert(false, typeof(bool), null!, Culture));
        Assert.AreEqual(true, c.ConvertBack(false, typeof(bool), null!, Culture));
    }

    [TestMethod]
    public void BoolToIndex_RoundTrips()
    {
        var c = new BoolToIndexConverter();
        Assert.AreEqual(1, c.Convert(true, typeof(int), null!, Culture));
        Assert.AreEqual(0, c.Convert(false, typeof(int), null!, Culture));
        Assert.AreEqual(true, c.ConvertBack(1, typeof(bool), null!, Culture));
        Assert.AreEqual(false, c.ConvertBack(0, typeof(bool), null!, Culture));
    }

    [TestMethod]
    public void InverseBoolToVisibility_HidesWhenTrue()
    {
        var c = new InverseBoolToVisibilityConverter();
        Assert.AreEqual(Visibility.Collapsed, c.Convert(true, typeof(Visibility), null!, Culture));
        Assert.AreEqual(Visibility.Visible, c.Convert(false, typeof(Visibility), null!, Culture));
        Assert.AreEqual(true, c.ConvertBack(Visibility.Collapsed, typeof(bool), null!, Culture));
    }
}
