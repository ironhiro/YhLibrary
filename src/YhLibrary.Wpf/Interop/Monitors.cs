using System.Runtime.InteropServices;

namespace YhLibrary.Wpf.Interop;

/// <summary>모니터 하나. <see cref="WorkArea"/>는 작업 표시줄을 뺀 영역(물리 픽셀).</summary>
public sealed record MonitorArea(PixelRect Bounds, PixelRect WorkArea, bool IsPrimary)
{
    public bool IsPortrait => Bounds.Height > Bounds.Width;
}

/// <summary>연결된 모니터 조회(물리 픽셀, 앱이 Per-Monitor DPI여야 값이 정확하다).</summary>
public static class Monitors
{
    private const uint MONITOR_DEFAULTTONULL = 0;
    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const uint MONITORINFOF_PRIMARY = 1;

    public static IReadOnlyList<MonitorArea> GetAll()
    {
        var list = new List<MonitorArea>();
        MonitorEnumProc add = (IntPtr handle, IntPtr _, ref RECT _, IntPtr _) =>
        {
            if (Describe(handle) is { } m) list.Add(m);
            return true;
        };
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, add, IntPtr.Zero);
        return list;
    }

    /// <summary>가장 많이 겹치는 모니터. 겹치는 곳이 없으면 null.</summary>
    public static MonitorArea? Containing(PixelRect rect) => Find(rect, MONITOR_DEFAULTTONULL);

    /// <summary>가장 많이 겹치거나, 없으면 가장 가까운 모니터.</summary>
    public static MonitorArea? Nearest(PixelRect rect) => Find(rect, MONITOR_DEFAULTTONEAREST);

    private static MonitorArea? Find(PixelRect rect, uint flags)
    {
        var r = RECT.From(rect);
        var handle = MonitorFromRect(ref r, flags);
        return handle == IntPtr.Zero ? null : Describe(handle);
    }

    private static MonitorArea? Describe(IntPtr handle)
    {
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        return GetMonitorInfo(handle, ref info)
            ? new MonitorArea(info.Monitor.ToPixelRect(), info.Work.ToPixelRect(), (info.Flags & MONITORINFOF_PRIMARY) != 0)
            : null;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RECT
    {
        public int Left, Top, Right, Bottom;

        public readonly PixelRect ToPixelRect() => new(Left, Top, Right - Left, Bottom - Top);
        public static RECT From(PixelRect r) => new() { Left = r.X, Top = r.Y, Right = r.Right, Bottom = r.Bottom };
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int Size;
        public RECT Monitor;
        public RECT Work;
        public uint Flags;
    }

    [return: MarshalAs(UnmanagedType.Bool)]
    private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, ref RECT rect, IntPtr data);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr data);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromRect(ref RECT rect, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
}
