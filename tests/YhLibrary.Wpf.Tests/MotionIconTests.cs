using YhLibrary.Wpf.Controls;

namespace YhLibrary.Wpf.Tests;

[TestClass]
public sealed class MotionIconTests
{
    [TestMethod]
    [DataRow(-5.0, 250)]
    [DataRow(0.0, 250)]
    [DataRow(50.0, 106)]
    [DataRow(100.0, 45)]
    [DataRow(500.0, 45)]
    [DataRow(double.NaN, 250)]
    public void FrameInterval_ShortensWithValue(double value, int milliseconds) =>
        Assert.AreEqual(milliseconds, MotionIcon.FrameInterval(value).TotalMilliseconds, 1);
}
