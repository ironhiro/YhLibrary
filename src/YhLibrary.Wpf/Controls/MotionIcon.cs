using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace YhLibrary.Wpf.Controls;

public enum MotionIconKind
{
    /// <summary>달리는 고양이.</summary>
    Cat,

    /// <summary>값만큼 차서 출렁이는 물.</summary>
    Water,

    /// <summary>도는 팬.</summary>
    Fan,
}

/// <summary>
/// 값(0~100)이 클수록 빨리 움직이는 그림. 한 바퀴를 <see cref="FrameCount"/>장으로 나눠 필요한 때만 다시 그린다
/// (화면 주사율로 그리면 투명 창에서 CPU를 많이 쓴다). 보이지 않으면 멈춘다.
/// </summary>
public sealed class MotionIcon : FrameworkElement
{
    public const int FrameCount = 8;

    public static readonly DependencyProperty KindProperty = Register(nameof(Kind), MotionIconKind.Cat);
    public static readonly DependencyProperty FrameProperty = Register(nameof(Frame), 0);
    public static readonly DependencyProperty FillProperty = Register<Brush?>(nameof(Fill), null);
    public static readonly DependencyProperty TrackProperty = Register<Brush?>(nameof(Track), null);
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(MotionIcon),
        new FrameworkPropertyMetadata(0.0, (d, e) => ((MotionIcon)d).OnValueChanged((double)e.NewValue)));

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background);

    public MotionIcon()
    {
        _timer.Interval = FrameInterval(0);
        _timer.Tick += (_, _) => SetCurrentValue(FrameProperty, (Frame + 1) % FrameCount);
        IsVisibleChanged += (_, e) => _timer.IsEnabled = e.NewValue is true;
    }

    public MotionIconKind Kind { get => (MotionIconKind)GetValue(KindProperty); set => SetValue(KindProperty, value); }

    /// <summary>0~100. 빠르기이자 물의 높이.</summary>
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    /// <summary>지금 그리는 장(0부터).</summary>
    public int Frame { get => (int)GetValue(FrameProperty); set => SetValue(FrameProperty, value); }

    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }

    /// <summary>물그릇의 빈 곳.</summary>
    public Brush? Track { get => (Brush?)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }

    /// <summary>다음 장까지의 시간. 0이면 한 바퀴 2초, 100이면 0.36초. 같은 폭으로 늘면 같은 비율로 빨라진다.</summary>
    public static TimeSpan FrameInterval(double value)
    {
        const double slowest = 250, fastest = 45;
        var t = double.IsFinite(value) ? Math.Clamp(value, 0, 100) / 100 : 0;
        return TimeSpan.FromMilliseconds(slowest * Math.Pow(fastest / slowest, t));
    }

    private static DependencyProperty Register<T>(string name, T initial) => DependencyProperty.Register(name, typeof(T), typeof(MotionIcon),
        new FrameworkPropertyMetadata(initial, FrameworkPropertyMetadataOptions.AffectsRender));

    private void OnValueChanged(double value)
    {
        // Interval을 바꾸면 세던 시간이 처음부터라, 값이 계속 바뀌어도 멈추지 않게 조금 달라진 것은 넘긴다
        var next = FrameInterval(value);
        if (Math.Abs((next - _timer.Interval).TotalMilliseconds) > 3) _timer.Interval = next;
        if (Kind == MotionIconKind.Water) InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (Fill is not { } fill || ActualWidth <= 0 || ActualHeight <= 0) return;
        var box = Kind == MotionIconKind.Cat ? new Size(34, 24) : new Size(24, 24);
        var scale = Math.Min(ActualWidth / box.Width, ActualHeight / box.Height);
        dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, (ActualWidth - box.Width * scale) / 2, (ActualHeight - box.Height * scale) / 2));
        var phase = 2 * Math.PI * Frame / FrameCount;
        switch (Kind)
        {
            case MotionIconKind.Cat: DrawCat(dc, fill, phase); break;
            case MotionIconKind.Water: DrawWater(dc, fill, phase); break;
            case MotionIconKind.Fan: DrawFan(dc, fill); break;
        }
        dc.Pop();
    }

    private static void DrawCat(DrawingContext dc, Brush fill, double phase)
    {
        var stretch = Math.Sin(phase); // 1 = 앞뒤로 쭉 뻗음, -1 = 다리를 모으고 등을 굽힘
        var lift = 1.1 * Math.Cos(phase);
        var hip = new Point(10.5 - 1.2 * stretch, 12.5 + lift);
        var shoulder = new Point(21 + 1.2 * stretch, 12 - lift * 0.6);

        Stroke(dc, fill, 1.9, hip, new Point(hip.X - 5, hip.Y - 1 - 1.5 * stretch), new Point(hip.X - 5.5, hip.Y - 6 + 2 * stretch), new Point(hip.X - 8.5, hip.Y - 6.5 + 3 * stretch));
        Leg(dc, fill, hip, -stretch, true);
        Leg(dc, fill, hip, -Math.Sin(phase - 0.7), true);
        Leg(dc, fill, shoulder, stretch, false);
        Leg(dc, fill, shoulder, Math.Sin(phase - 0.7), false);

        var arch = 2.2 - 2 * stretch;
        Stroke(dc, fill, 6.4, hip, new Point(hip.X + 3, hip.Y - arch), new Point(shoulder.X - 3, shoulder.Y - arch * 0.6), shoulder);

        var head = new Point(shoulder.X + 5, shoulder.Y - 4);
        Stroke(dc, fill, 4.5, shoulder, shoulder, head, head);
        dc.DrawEllipse(fill, null, head, 3.9, 3.5);
        Polygon(dc, fill, new(head.X - 3.6, head.Y - 1), new(head.X - 3.2, head.Y - 6.2), new(head.X - 0.2, head.Y - 3));
        Polygon(dc, fill, new(head.X + 0.2, head.Y - 3), new(head.X + 3, head.Y - 6.2), new(head.X + 3.6, head.Y - 1));
    }

    /// <param name="swing">1 = 앞으로, -1 = 뒤로.</param>
    private static void Leg(DrawingContext dc, Brush fill, Point joint, double swing, bool hind)
    {
        var top = new Point(joint.X, joint.Y + 1);
        var angle = swing * 0.95 + (hind ? -0.1 : 0.1);
        var foot = new Point(top.X + 9 * Math.Sin(angle), top.Y + 8.6 * Math.Cos(angle));
        var bend = hind ? 1.8 : -1.2; // 뒷다리 무릎은 앞으로, 앞다리 팔꿈치는 뒤로
        var knee = new Point((top.X + foot.X) / 2 + bend, (top.Y + foot.Y) / 2);
        Stroke(dc, fill, 2.3, top, knee, knee, foot);
    }

    private void DrawWater(DrawingContext dc, Brush fill, double phase)
    {
        var glass = new RectangleGeometry(new Rect(2, 2, 20, 20), 5, 5);
        dc.DrawGeometry(Track, null, glass);
        dc.PushClip(glass);
        var level = 22 - 20 * Math.Clamp(Value, 0, 100) / 100;
        var water = new StreamGeometry();
        using (var g = water.Open())
        {
            g.BeginFigure(new Point(2, 23), true, true);
            for (var x = 2; x <= 22; x++) g.LineTo(new Point(x, level + 1.4 * Math.Sin((x - 2) * 2 * Math.PI / 20 - phase)), false, true);
            g.LineTo(new Point(22, 23), false, false);
        }
        dc.DrawGeometry(fill, null, water);
        dc.Pop();
    }

    private void DrawFan(DrawingContext dc, Brush fill)
    {
        const int blades = 4;
        dc.DrawEllipse(Track, null, new Point(12, 12), 11, 11);
        var blade = Geometry.Parse("M12,12 C8.5,9.5 8,4.5 11.5,2.8 C15.5,2.2 17,6 12,12 Z");
        for (var i = 0; i < blades; i++)
        {
            // 한 바퀴(모든 장)에 날개 한 칸만 돈다: 날개가 같아 이어져 보이고, 빨라도 거꾸로 도는 것처럼 보이지 않는다
            dc.PushTransform(new RotateTransform(360.0 / blades * (i + (double)Frame / FrameCount), 12, 12));
            dc.DrawGeometry(fill, null, blade);
            dc.Pop();
        }
        dc.DrawEllipse(fill, null, new Point(12, 12), 2, 2);
    }

    private static void Stroke(DrawingContext dc, Brush brush, double width, Point from, Point c1, Point c2, Point to)
    {
        var pen = new Pen(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        dc.DrawGeometry(null, pen, new PathGeometry([new PathFigure(from, [new BezierSegment(c1, c2, to, true)], false)]));
    }

    private static void Polygon(DrawingContext dc, Brush brush, params Point[] points) =>
        dc.DrawGeometry(brush, new Pen(brush, 0.8) { LineJoin = PenLineJoin.Round }, new PathGeometry([new PathFigure(points[0], [new PolyLineSegment(points.Skip(1), true)], true)]));
}
