using System.Windows;
using System.Windows.Controls.Primitives;

namespace YhLibrary.Wpf.Behaviors;

/// <summary>
/// 단추를 왼쪽 클릭(또는 Space·Enter)해도 자기 ContextMenu가 바로 아래에 열리게 한다.
/// 스타일로 여러 단추가 메뉴 하나를 함께 쓰면 메뉴의 DataContext를 PlacementTarget.DataContext에 묶는다.
/// </summary>
public static class ClickMenu
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(ClickMenu), new PropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(ButtonBase b) => (bool)b.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(ButtonBase b, bool value) => b.SetValue(IsEnabledProperty, value);

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ButtonBase b) return;
        b.Click -= OnClick;
        if (e.NewValue is true) b.Click += OnClick;
    }

    private static void OnClick(object sender, RoutedEventArgs e)
    {
        var button = (ButtonBase)sender;
        if (button.ContextMenu is not { } menu) return;
        menu.PlacementTarget = button;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }
}
