using System.Windows;
using System.Windows.Media;

namespace YhLibrary.Wpf.Controls;

/// <summary>
/// 최근 값의 흐름(선 + 옅은 면). 최신 값이 오른쪽 끝이고, 값이 <see cref="Capacity"/>보다 적으면 왼쪽이 빈다.
/// <see cref="MirrorValues"/>를 주면 가운데 선을 기준으로 위(Values)·아래(MirrorValues)에 같은 눈금으로 그린다(송수신 등).
/// 값 목록은 바꿔 끼울 때만 다시 그린다(안에서 고친 것은 모른다).
/// </summary>
public sealed class HistoryGraph : FrameworkElement
{
    private const double LineWidth = 1.5;

    public static readonly DependencyProperty ValuesProperty = Register<IReadOnlyList<double>?>(nameof(Values), null);
    public static readonly DependencyProperty MirrorValuesProperty = Register<IReadOnlyList<double>?>(nameof(MirrorValues), null);
    public static readonly DependencyProperty MaximumProperty = Register(nameof(Maximum), 100.0);
    public static readonly DependencyProperty CapacityProperty = Register(nameof(Capacity), 60);
    public static readonly DependencyProperty StrokeProperty = Register<Brush?>(nameof(Stroke), null);
    public static readonly DependencyProperty FillProperty = Register<Brush?>(nameof(Fill), null);
    public static readonly DependencyProperty BaselineBrushProperty = Register<Brush?>(nameof(BaselineBrush), null);

    public IReadOnlyList<double>? Values { get => (IReadOnlyList<double>?)GetValue(ValuesProperty); set => SetValue(ValuesProperty, value); }
    public IReadOnlyList<double>? MirrorValues { get => (IReadOnlyList<double>?)GetValue(MirrorValuesProperty); set => SetValue(MirrorValuesProperty, value); }
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }

    /// <summary>가로 전체에 들어가는 값의 수.</summary>
    public int Capacity { get => (int)GetValue(CapacityProperty); set => SetValue(CapacityProperty, value); }
    public Brush? Stroke { get => (Brush?)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush? BaselineBrush { get => (Brush?)GetValue(BaselineBrushProperty); set => SetValue(BaselineBrushProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h)); // 빈 곳에서도 툴팁이 뜨게

        var mirrored = MirrorValues is not null;
        var baseline = mirrored ? h / 2 : h;
        var room = baseline - LineWidth;

        if (BaselineBrush is { } line)
            dc.DrawRectangle(line, null, new Rect(0, Math.Round(mirrored ? baseline : h - 1), w, 1));

        DrawSeries(dc, Values, w, baseline, -room);
        if (mirrored) DrawSeries(dc, MirrorValues, w, baseline, room);
    }

    private void DrawSeries(DrawingContext dc, IReadOnlyList<double>? values, double width, double baseline, double reach)
    {
        var points = GraphMath.ToPoints(values, Capacity, Maximum, width, baseline, reach);
        if (points.Length < 2) return;

        if (Fill is { } fill)
        {
            var area = new StreamGeometry();
            using (var g = area.Open())
            {
                g.BeginFigure(new Point(points[0].X, baseline), isFilled: true, isClosed: true);
                g.PolyLineTo(points, isStroked: false, isSmoothJoin: false);
                g.LineTo(new Point(points[^1].X, baseline), isStroked: false, isSmoothJoin: false);
            }
            area.Freeze();
            dc.DrawGeometry(fill, null, area);
        }

        if (Stroke is { } stroke)
        {
            var path = new StreamGeometry();
            using (var g = path.Open())
            {
                g.BeginFigure(points[0], isFilled: false, isClosed: false);
                g.PolyLineTo(points[1..], isStroked: true, isSmoothJoin: true);
            }
            path.Freeze();
            dc.DrawGeometry(null, new Pen(stroke, LineWidth) { LineJoin = PenLineJoin.Round }, path);
        }
    }

    private static DependencyProperty Register<T>(string name, T defaultValue) =>
        DependencyProperty.Register(name, typeof(T), typeof(HistoryGraph),
            new FrameworkPropertyMetadata(defaultValue, FrameworkPropertyMetadataOptions.AffectsRender));
}

/// <summary>그래프 좌표 계산(화면 없이 시험할 수 있게 따로 둔다).</summary>
public static class GraphMath
{
    /// <summary>값 ÷ 최댓값을 0~1로 자른 것. 최댓값이 0 이하이거나 값이 숫자가 아니면 0.</summary>
    public static double Ratio(double value, double maximum) =>
        maximum > 0 && double.IsFinite(value) ? Math.Clamp(value / maximum, 0, 1) : 0;

    /// <summary>마지막 <paramref name="capacity"/>개를 오른쪽 끝에 맞춰 점으로. <paramref name="reach"/>는 최댓값의 세로 이동(위 = 음수).</summary>
    public static Point[] ToPoints(IReadOnlyList<double>? values, int capacity, double maximum, double width, double baseline, double reach)
    {
        if (values is null || capacity < 2) return [];
        var count = Math.Min(values.Count, capacity);
        var skip = values.Count - count;
        var step = width / (capacity - 1);
        var points = new Point[count];
        for (var i = 0; i < count; i++)
            points[i] = new Point(width - (count - 1 - i) * step, baseline + Ratio(values[skip + i], maximum) * reach);
        return points;
    }
}
