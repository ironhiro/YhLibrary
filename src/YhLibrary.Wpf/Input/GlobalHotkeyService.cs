using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace YhLibrary.Wpf.Input;

/// <summary>
/// RegisterHotKey 기반 전역 단축키. 등록해 둔 동안은 어느 창이 활성이든 동작한다.
/// 이 프로그램 창이 맨 앞일 때만 받으려면 <see cref="Interop.ForegroundWatcher"/>로 등록·해제를 맞춘다.
/// 메시지 전용 창(HWND_MESSAGE)으로 WM_HOTKEY를 받는다. UI 스레드에서 사용해야 한다.
/// </summary>
public sealed partial class GlobalHotkeyService : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_NOREPEAT = 0x4000;

    private readonly Dictionary<int, string> _actions = [];
    private HwndSource? _source;
    private int _nextId = 0x5100;

    public event EventHandler<string>? Pressed;

    /// <summary>등록에 실패한 동작 이름 목록을 반환(다른 프로그램이 선점한 경우 등).</summary>
    public IReadOnlyList<string> RegisterAll(IEnumerable<(string Action, string Gesture)> bindings)
    {
        EnsureSource();
        UnregisterAll();
        var failed = new List<string>();
        foreach (var (action, gesture) in bindings)
        {
            if (!Hotkey.TryParse(gesture, out var hk) || !Register(action, hk))
                failed.Add(action);
        }
        return failed;
    }

    public void UnregisterAll()
    {
        if (_source is null) return;
        foreach (var id in _actions.Keys) UnregisterHotKey(_source.Handle, id);
        _actions.Clear();
    }

    public void Dispose()
    {
        UnregisterAll();
        _source?.Dispose();
        _source = null;
    }

    private bool Register(string action, Hotkey hk)
    {
        var id = _nextId++;
        var mods = (uint)hk.Modifiers | MOD_NOREPEAT; // ModifierKeys 비트값은 MOD_* 와 동일
        var vk = (uint)KeyInterop.VirtualKeyFromKey(hk.Key);
        if (!RegisterHotKey(_source!.Handle, id, mods, vk)) return false;
        _actions[id] = action;
        return true;
    }

    private void EnsureSource()
    {
        if (_source is not null) return;
        var p = new HwndSourceParameters("YhLibraryHotkeys")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0,
            ParentWindow = new IntPtr(-3), // HWND_MESSAGE
        };
        _source = new HwndSource(p);
        _source.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && _actions.TryGetValue(wParam.ToInt32(), out var action))
        {
            handled = true;
            Pressed?.Invoke(this, action);
        }
        return IntPtr.Zero;
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(IntPtr hWnd, int id);
}
