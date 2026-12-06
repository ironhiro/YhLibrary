using System.Windows;
using System.Windows.Input;

namespace YhLibrary.Wpf.Behaviors;

/// <summary>포커스 표시(포커스를 받은 컨트롤 둘레의 점선·검은 선).</summary>
public static class FocusVisual
{
    private static bool _disabled;

    /// <summary>
    /// 앱 전체에서 포커스 표시를 그리지 않는다(서드파티 컨트롤 스타일 포함). 앱 시작 때 한 번 부른다.
    /// 스타일마다 FocusVisualStyle을 지우는 대신, 포커스를 받는 순간 지역 값으로 비워 어떤 스타일보다 앞서게 한다.
    /// </summary>
    public static void DisableGlobally()
    {
        if (_disabled) return;
        _disabled = true;
        EventManager.RegisterClassHandler(typeof(FrameworkElement), UIElement.PreviewGotKeyboardFocusEvent,
            new KeyboardFocusChangedEventHandler((sender, _) =>
            {
                if (sender is FrameworkElement { FocusVisualStyle: not null } fe) fe.FocusVisualStyle = null;
            }));
    }
}
