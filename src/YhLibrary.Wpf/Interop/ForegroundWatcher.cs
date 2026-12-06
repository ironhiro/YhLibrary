using System.Runtime.InteropServices;

namespace YhLibrary.Wpf.Interop;

/// <summary>
/// 맨 앞 창이 이 프로그램의 창인지 알려 준다(SetWinEventHook EVENT_SYSTEM_FOREGROUND).
/// <para>
/// WPF의 Application.Activated/Deactivated는 실제 맨 앞 창과 어긋날 수 있다: 다른 프로그램이 이 창을 복원하면
/// (포커스 빼앗기 방지로 맨 앞에 오지 못해도) 앱은 활성으로 바뀌고, 그 뒤 최소화해도 비활성 알림이 오지 않았다(실측).
/// </para>
/// UI 스레드(메시지 루프가 도는 스레드)에서 만들어야 한다.
/// </summary>
public sealed partial class ForegroundWatcher : IDisposable
{
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;

    private readonly WinEventProc _proc; // 네이티브 쪽이 들고 있는 동안 수거되지 않게
    private IntPtr _hook;
    private readonly uint _pid = (uint)Environment.ProcessId;

    public ForegroundWatcher()
    {
        _proc = OnForeground;
        _hook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _proc, 0, 0, WINEVENT_OUTOFCONTEXT);
        IsOurs = Owns(GetForegroundWindow());
    }

    /// <summary>지금 맨 앞 창이 이 프로그램의 창인지.</summary>
    public bool IsOurs { get; private set; }

    /// <summary><see cref="IsOurs"/>가 바뀌면.</summary>
    public event EventHandler<bool>? Changed;

    // 알림의 창 대신 지금 맨 앞 창을 다시 본다: 다른 프로그램이 이 창을 복원하면 맨 앞이 됐다는 알림이 오지만
    // 포커스 빼앗기 방지로 실제로는 맨 앞에 오지 못했다(실측).
    private void OnForeground(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time) => Refresh();

    /// <summary>지금 맨 앞 창을 다시 확인한다(바뀌었으면 <see cref="Changed"/>). 확인한 값을 돌려준다.</summary>
    public bool Refresh()
    {
        var ours = Owns(GetForegroundWindow());
        if (ours != IsOurs)
        {
            IsOurs = ours;
            Changed?.Invoke(this, ours);
        }
        return ours;
    }

    private bool Owns(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        GetWindowThreadProcessId(hwnd, out var pid);
        return pid == _pid;
    }

    public void Dispose()
    {
        if (_hook == IntPtr.Zero) return;
        UnhookWinEvent(_hook);
        _hook = IntPtr.Zero;
    }

    private delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint thread, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnhookWinEvent(IntPtr hook);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
}
