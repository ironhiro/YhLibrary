using YhLibrary.Wpf.Interop;

namespace YhLibrary.Wpf.Tests;

[TestClass]
public sealed class FloatingWindowGeometryTests
{
    // 주 모니터 오른쪽의 세로 모니터(위쪽 좌표가 음수)
    private static readonly PixelRect Portrait = new(1920, -833, 1080, 1880);

    [TestMethod]
    [DataRow(1930, -820, 1928, -825)]  // 왼쪽 위 근처
    [DataRow(2805, 640, 2792, 639)]    // 오른쪽 아래 근처
    [DataRow(2300, 100, 2300, 100)]    // 가운데는 그대로
    public void SnapTo_SticksToNearbyEdges(int x, int y, int expectedX, int expectedY)
    {
        var r = new PixelRect(x, y, 200, 400).SnapTo(Portrait, margin: 8, distance: 18);
        Assert.AreEqual(new PixelRect(expectedX, expectedY, 200, 400), r);
    }

    [TestMethod]
    public void ClampTo_BringsBackInside() =>
        Assert.AreEqual(new PixelRect(2800, -833, 200, 400), new PixelRect(5000, -2000, 200, 400).ClampTo(Portrait));

    [TestMethod]
    public void ClampTo_TooTallKeepsTopVisible() =>
        Assert.AreEqual(-833, new PixelRect(2000, 0, 200, 3000).ClampTo(Portrait).Y);

    [TestMethod]
    public void ResizeWithin_KeepsSnappedRightEdge()
    {
        var snapped = new PixelRect(2792, -825, 200, 400);
        Assert.AreEqual(new PixelRect(2692, -825, 300, 600), snapped.ResizeWithin(300, 600, Portrait, 8));
        Assert.AreEqual(new PixelRect(2842, -825, 150, 300), snapped.ResizeWithin(150, 300, Portrait, 8));
    }

    [TestMethod]
    public void ResizeWithin_FreeWindowKeepsTopLeft() =>
        Assert.AreEqual(new PixelRect(2200, 0, 300, 600), new PixelRect(2200, 0, 200, 400).ResizeWithin(300, 600, Portrait, 8));
}
