using System.Windows;
using System.Windows.Media;

namespace YhLibrary.Wpf.Controls;

/// <summary>가로 양 표시. <see cref="Segments"/>가 2 이상이면 칸으로 나누고(마지막 칸은 일부만 찰 수 있다), 아니면 이어진 막대.</summary>
public sealed class SegmentMeter : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = Register(nameof(Value), 0.0);
    public static readonly DependencyProperty MaximumProperty = Register(nameof(Maximum), 100.0);
    public static readonly DependencyProperty SegmentsProperty = Register(nameof(Segments), 0);
    public static readonly DependencyProperty GapProperty = Register(nameof(Gap), 2.0);
    public static readonly DependencyProperty FillProperty = Register<Brush?>(nameof(Fill), null);
    public static readonly DependencyProperty TrackProperty = Register<Brush?>(nameof(Track), null);

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public int Segments { get => (int)GetValue(SegmentsProperty); set => SetValue(SegmentsProperty, value); }
    public double Gap { get => (double)GetValue(GapProperty); set => SetValue(GapProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush? Track { get => (Brush?)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        var count = Math.Max(1, Segments);
        var gap = count == 1 ? 0 : Math.Min(Gap, w / count / 2);
        var cell = (w - gap * (count - 1)) / count;
        var filledCells = GraphMath.Ratio(Value, Maximum) * count;
        for (var i = 0; i < count; i++)
        {
            var x = i * (cell + gap);
            dc.DrawRectangle(Track ?? Brushes.Transparent, null, new Rect(x, 0, cell, h));
            var part = Math.Clamp(filledCells - i, 0, 1);
            if (part > 0) dc.DrawRectangle(Fill, null, new Rect(x, 0, cell * part, h));
        }
    }

    private static DependencyProperty Register<T>(string name, T defaultValue) =>
        DependencyProperty.Register(name, typeof(T), typeof(SegmentMeter),
            new FrameworkPropertyMetadata(defaultValue, FrameworkPropertyMetadataOptions.AffectsRender));
}
