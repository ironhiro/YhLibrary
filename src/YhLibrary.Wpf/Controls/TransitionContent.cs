using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using YhLibrary.Wpf.Animation;

namespace YhLibrary.Wpf.Controls;

/// <summary>
/// 내용이 바뀌면(페이지 이동) 이전 페이지와 새 페이지를 겹쳐 바꾼다(cross-fade).
/// 이전 페이지는 그림으로 찍어 두고 위로 살짝 밀리며 사라지고, 새 페이지는 아래에서 올라오며 나타난다.
/// <para>이전 페이지를 살아 있는 화면으로 두지 않고 그림으로 찍는 까닭: 같은 ViewModel·영상 재생기를 두 화면이 함께 쓰지 않게.</para>
/// <para>
/// 페이지 화면은 ViewModel 형식마다 한 번만 만들어 다시 쓴다(ViewModel이 싱글턴이라 화면도 하나면 된다).
/// DataTemplate으로 매번 새로 만들면 무거운 화면은 처음 수백 ms, 그 뒤에도 수십 ms씩 화면을 멈춘다(실측: 282ms → 70ms).
/// <see cref="Prewarm"/>으로 앱이 한가할 때 미리 만들어 두면 첫 이동도 빨라진다.
/// </para>
/// </summary>
public class TransitionContent : ContentControl
{
    private ContentPresenter? _presenter;
    private Image? _ghost;
    private readonly TranslateTransform _ghostShift = new();
    private static TaskCompletionSource _settled = Completed();
    private readonly Dictionary<Type, FrameworkElement> _views = [];

    /// <summary>
    /// 지금 진행 중인 페이지 전환이 끝나면 완료(전환이 없으면 바로). 페이지 데이터 읽기(영상 열기 등)를 전환 뒤로 미뤄
    /// 애니메이션이 끊기지 않게 한다(내비게이션 서비스가 기다린다).
    /// </summary>
    public static Task WhenSettled => _settled.Task;

    private static TaskCompletionSource Completed()
    {
        var t = new TaskCompletionSource();
        t.SetResult();
        return t;
    }

    public TransitionContent()
    {
        var grid = new FrameworkElementFactory(typeof(Grid));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter), "PART_Content");
        var ghost = new FrameworkElementFactory(typeof(Image), "PART_Ghost");
        ghost.SetValue(IsHitTestVisibleProperty, false);
        ghost.SetValue(Image.StretchProperty, Stretch.Fill);
        ghost.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Left);
        ghost.SetValue(VerticalAlignmentProperty, VerticalAlignment.Top);
        grid.AppendChild(presenter);
        grid.AppendChild(ghost);
        Template = new ControlTemplate(typeof(TransitionContent)) { VisualTree = grid };
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _presenter = GetTemplateChild("PART_Content") as ContentPresenter;
        _ghost = GetTemplateChild("PART_Ghost") as Image;
        if (_ghost is not null) _ghost.RenderTransform = _ghostShift;
        if (_presenter is not null) _presenter.Content = ViewFor(Content);
    }

    /// <summary>ViewModel에 맞는 페이지 화면(App.xaml의 DataTemplate으로 한 번 만들어 둔 것). 템플릿이 없으면 내용 그대로.</summary>
    private object? ViewFor(object? content)
    {
        if (content is null or UIElement) return content;
        var type = content.GetType();
        if (_views.TryGetValue(type, out var view)) return view;
        if (TryFindResource(new DataTemplateKey(type)) is not DataTemplate template || template.LoadContent() is not FrameworkElement created)
            return content;
        created.DataContext = content;
        _views[type] = created;
        return created;
    }

    /// <summary>
    /// 앱이 한가할 때 페이지 화면을 하나씩 미리 만들고 한 번 측정해 템플릿까지 적용해 둔다(첫 이동 때 멈춤 줄이기).
    /// </summary>
    public void Prewarm(IEnumerable<object> pages)
    {
        foreach (var page in pages)
        {
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, () =>
            {
                if (_views.ContainsKey(page.GetType()) || ReferenceEquals(page, Content)) return;
                if (ViewFor(page) is not FrameworkElement view) return;
                var size = _presenter is { ActualWidth: > 0 } p ? new Size(p.ActualWidth, p.ActualHeight) : new Size(1100, 760);
                view.Measure(size);
                view.Arrange(new Rect(size));
            });
        }
    }

    protected override void OnContentChanged(object oldContent, object newContent)
    {
        // 바꾸기 전에 이전 화면을 찍는다
        var snapshot = oldContent is not null && Motion.Enabled ? Capture() : null;
        base.OnContentChanged(oldContent, newContent);
        if (_presenter is not null) _presenter.Content = ViewFor(newContent);
        if (oldContent is null || _presenter is null) return;

        if (snapshot is null || _ghost is null)
        {
            Motion.FadeIn(_presenter, 14, Motion.PageIn);
            return;
        }

        // 새 페이지는 처음 만들 때(측정·배치) 오래 걸릴 수 있다(무거운 화면은 100ms 이상). 그동안 애니메이션 시계가 흐르면
        // 첫 화면부터 이미 끝나 있으므로, 이전 페이지 그림을 덮어 둔 채 새 페이지가 한 번 그려진 뒤에 시작한다.
        var settled = new TaskCompletionSource();
        _settled.TrySetResult();
        _settled = settled;
        var presenter = _presenter;
        var ghost = _ghost;
        ghost.Source = snapshot;
        ghost.Width = presenter.ActualWidth;
        ghost.Height = presenter.ActualHeight;
        ghost.BeginAnimation(OpacityProperty, null);
        _ghostShift.BeginAnimation(TranslateTransform.YProperty, null);
        presenter.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 0, new Duration(TimeSpan.Zero)));
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            var outDuration = new Duration(Motion.PageOut);
            var fade = new DoubleAnimation(1, 0, outDuration) { EasingFunction = Motion.Ease };
            fade.Completed += (_, _) =>
            {
                // 그새 또 바뀌었으면 그 전환이 그림을 쓰고 있다
                if (ReferenceEquals(ghost.Source, snapshot)) ghost.Source = null;
            };
            ghost.BeginAnimation(OpacityProperty, fade);
            _ghostShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -10, outDuration) { EasingFunction = Motion.Ease });
            Motion.FadeIn(presenter, 14, Motion.PageIn, () => settled.TrySetResult());
        });
    }

    private BitmapSource? Capture()
    {
        if (_presenter is not { ActualWidth: > 1, ActualHeight: > 1 }) return null;
        var dpi = VisualTreeHelper.GetDpi(this);
        var w = (int)Math.Ceiling(_presenter.ActualWidth * dpi.DpiScaleX);
        var h = (int)Math.Ceiling(_presenter.ActualHeight * dpi.DpiScaleY);
        // 페이지를 바로 그리면 페이지 자신의 움직임(전환 중인 투명도 등)까지 찍힌다: 그대로 보이는 모습이 맞다
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
            dc.DrawRectangle(new VisualBrush(_presenter) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top },
                null, new Rect(0, 0, _presenter.ActualWidth, _presenter.ActualHeight));
        var bitmap = new RenderTargetBitmap(w, h, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }
}
