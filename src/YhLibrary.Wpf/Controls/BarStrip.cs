using System.Windows;
using System.Windows.Media;

namespace YhLibrary.Wpf.Controls;

/// <summary>값마다 세로 막대 하나(코어별 사용률, 채널별 크기 등). 뒤에 최댓값 높이의 바탕을 깐다.</summary>
public sealed class BarStrip : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = Register<IReadOnlyList<double>?>(nameof(Values), null);
    public static readonly DependencyProperty MaximumProperty = Register(nameof(Maximum), 100.0);
    public static readonly DependencyProperty GapProperty = Register(nameof(Gap), 2.0);
    public static readonly DependencyProperty FillProperty = Register<Brush?>(nameof(Fill), null);
    public static readonly DependencyProperty TrackProperty = Register<Brush?>(nameof(Track), null);

    public IReadOnlyList<double>? Values { get => (IReadOnlyList<double>?)GetValue(ValuesProperty); set => SetValue(ValuesProperty, value); }
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public double Gap { get => (double)GetValue(GapProperty); set => SetValue(GapProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush? Track { get => (Brush?)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        if (Values is not { Count: > 0 } values) return;

        // 막대가 아주 많으면 틈을 줄여 막대가 사라지지 않게
        var gap = Math.Min(Gap, w / values.Count / 2);
        var bar = (w - gap * (values.Count - 1)) / values.Count;
        for (var i = 0; i < values.Count; i++)
        {
            var x = i * (bar + gap);
            dc.DrawRectangle(Track, null, new Rect(x, 0, bar, h));
            var filled = GraphMath.Ratio(values[i], Maximum) * h;
            if (filled > 0) dc.DrawRectangle(Fill, null, new Rect(x, h - filled, bar, filled));
        }
    }

    private static DependencyProperty Register<T>(string name, T defaultValue) =>
        DependencyProperty.Register(name, typeof(T), typeof(BarStrip),
            new FrameworkPropertyMetadata(defaultValue, FrameworkPropertyMetadataOptions.AffectsRender));
}
