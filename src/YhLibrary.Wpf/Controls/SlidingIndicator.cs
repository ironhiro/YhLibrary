using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using YhLibrary.Wpf.Animation;

namespace YhLibrary.Wpf.Controls;

/// <summary>
/// 고른 항목 뒤에 깔린 표시(알약·둥근 바탕)를 새 항목 위치로 미끄러뜨린다.
/// 세그먼트(가로)·목차 목록(세로) 같은 <see cref="Selector"/>에 붙인다: 템플릿을 적용할 때 기준 패널과 표시를
/// <see cref="Attach"/>로 넘긴다(표시는 기준 패널 위에 겹쳐 놓인 요소).
/// </summary>
public sealed class SlidingIndicator
{
    private readonly Selector _owner;
    private FrameworkElement? _host;
    private FrameworkElement? _indicator;
    private readonly TranslateTransform _tt = new();
    private Rect? _target;
    private object? _placedItem;

    public SlidingIndicator(Selector owner)
    {
        _owner = owner;
        // 고른 항목이 바뀌면 미끄러뜨리고, 같은 항목이 배치 때문에 움직였으면(창 크기 등) 바로 옮긴다.
        // 예전에는 LayoutUpdated(선택 직후 먼저 온다)가 애니메이션 없이 옮겨 버려 메뉴 표시가 순간 이동했다.
        // 선택 쪽은 Loaded 우선순위(배치·그리기 뒤)에서 시작한다: 메뉴를 바꾸면 새 페이지를 만드느라 첫 그리기가 오래 걸려
        // 그 전에 시작한 애니메이션은 화면에 나오기도 전에 끝나 버린다.
        owner.SelectionChanged += (_, _) =>
            owner.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => Update(fromSelection: true));
        owner.LayoutUpdated += (_, _) => Update(fromSelection: false);
    }

    public void Attach(FrameworkElement? host, FrameworkElement? indicator)
    {
        _host = host;
        _indicator = indicator;
        _target = null;
        if (indicator is not null)
        {
            indicator.RenderTransform = _tt;
            indicator.HorizontalAlignment = HorizontalAlignment.Left;
            indicator.VerticalAlignment = VerticalAlignment.Top;
        }
    }

    private void Update(bool fromSelection)
    {
        if (_host is null || _indicator is null) return;
        // 고른 항목이 바뀌었는데 아직 선택 쪽 처리 전이면 기다린다(배치 변경으로 먼저 옮기면 순간 이동한다)
        if (!fromSelection && _placedItem is not null && !ReferenceEquals(_placedItem, _owner.SelectedItem)) return;
        var container = _owner.SelectedItem is null
            ? null
            : _owner.ItemContainerGenerator.ContainerFromItem(_owner.SelectedItem) as FrameworkElement
              ?? _owner.SelectedItem as FrameworkElement;
        if (container is null || !container.IsVisible || container.ActualWidth <= 0 || !_host.IsAncestorOf(container))
        {
            _indicator.Visibility = Visibility.Hidden;
            _target = null;
            _placedItem = null;
            return;
        }

        var p = container.TranslatePoint(new Point(0, 0), _host);
        var rect = new Rect(p, new Size(container.ActualWidth, container.ActualHeight));
        if (_target is { } t && AreClose(t, rect)) return;

        var first = _target is null || _indicator.Visibility != Visibility.Visible;
        var anim = !first && !ReferenceEquals(_placedItem, _owner.SelectedItem);
        _target = rect;
        _placedItem = _owner.SelectedItem;
        _indicator.Visibility = Visibility.Visible;
        Motion.To(_tt, TranslateTransform.XProperty, rect.X, anim);
        Motion.To(_tt, TranslateTransform.YProperty, rect.Y, anim);
        Motion.To(_indicator, FrameworkElement.WidthProperty, rect.Width, anim);
        Motion.To(_indicator, FrameworkElement.HeightProperty, rect.Height, anim);
    }

    private static bool AreClose(Rect a, Rect b) =>
        Math.Abs(a.X - b.X) < 0.5 && Math.Abs(a.Y - b.Y) < 0.5 && Math.Abs(a.Width - b.Width) < 0.5 && Math.Abs(a.Height - b.Height) < 0.5;
}
