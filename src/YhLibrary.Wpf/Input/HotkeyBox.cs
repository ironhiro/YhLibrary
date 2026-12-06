using System.Windows.Controls;
using System.Windows.Input;

namespace YhLibrary.Wpf.Input;

/// <summary>누른 키 조합을 "Ctrl+Alt+R" 형식으로 입력받는 텍스트 상자.</summary>
public sealed class HotkeyBox : TextBox
{
    public HotkeyBox()
    {
        IsReadOnly = true;
        IsReadOnlyCaretVisible = false;
        Cursor = Cursors.Hand;
        ToolTip = "클릭 후 원하는 키 조합을 누르세요 (Backspace: 지우기)";
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin or Key.ImeProcessed or Key.DeadCharProcessed)
            return;

        if (key == Key.Back && Keyboard.Modifiers == ModifierKeys.None)
        {
            Text = "";
            return;
        }
        if (key == Key.Tab) { e.Handled = false; return; }

        Text = new Hotkey(Keyboard.Modifiers, key).ToString();
    }
}
