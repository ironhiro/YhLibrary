namespace YhLibrary.Wpf.Interop;

/// <summary>물리 픽셀 사각형. 모니터마다 배율이 달라도 값이 하나로 정해진다(WPF의 Left/Top은 그렇지 않다).</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;

    /// <summary><paramref name="area"/> 안으로 옮긴다. 더 크면 왼쪽 위를 맞춘다.</summary>
    public PixelRect ClampTo(PixelRect area) => this with
    {
        X = Math.Max(area.X, Math.Min(X, area.Right - Width)),
        Y = Math.Max(area.Y, Math.Min(Y, area.Bottom - Height)),
    };

    /// <summary>가장자리에서 <paramref name="distance"/> 안이면 <paramref name="margin"/>만큼 띄운 자리에 붙인다.</summary>
    public PixelRect SnapTo(PixelRect area, int margin, int distance) => this with
    {
        X = SnapAxis(X, Width, area.X + margin, area.Right - margin, distance),
        Y = SnapAxis(Y, Height, area.Y + margin, area.Bottom - margin, distance),
    };

    /// <summary>크기를 바꾼다. 오른쪽·아래에 붙어 있었으면 그 변을 지키고, 영역을 벗어나지 않게 한다.</summary>
    public PixelRect ResizeWithin(int width, int height, PixelRect area, int margin) => new PixelRect(
        Math.Abs(Right - (area.Right - margin)) <= 1 ? Right - width : X,
        Math.Abs(Bottom - (area.Bottom - margin)) <= 1 ? Bottom - height : Y,
        width, height).ClampTo(area);

    private static int SnapAxis(int start, int size, int near, int far, int distance) =>
        Math.Abs(start - near) <= distance ? near
        : Math.Abs(start + size - far) <= distance ? far - size
        : start;
}
