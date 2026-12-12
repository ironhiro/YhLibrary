using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using YhLibrary.Wpf.Interop;
using static YhLibrary.Wpf.Interop.Monitors;

namespace YhLibrary.Wpf.Behaviors;

/// <summary>
/// 테두리 없는 작은 창을 떠 있는 위젯처럼 쓰게 한다(Window에 붙인다).
/// <list type="bullet">
/// <item>빈 곳을 끌어 옮기고, 모니터 작업 영역 가장자리에 붙는다.</item>
/// <item>위치(<c>X</c>, <c>Y</c>, 물리 픽셀)를 양방향으로 묶는다. 값이 없거나 그 자리에 모니터가 없으면
/// 세로 모니터(없으면 주 모니터)의 오른쪽 위에 놓는다.</item>
/// <item>Ctrl + 휠로 <c>Zoom</c>을 바꾼다(실제 확대는 내용의 LayoutTransform에 묶어서 한다).</item>
/// <item>크기가 바뀌어도 붙어 있던 오른쪽·아래 변을 지킨다.</item>
/// </list>
/// </summary>
public static class FloatingWindow
{
    public const double MinZoom = 0.8;
    public const double MaxZoom = 2.5;
    private const double ZoomStep = 0.1;
    private const double EdgeMargin = 8;
    private const double SnapDistance = 18;

    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(FloatingWindow), new PropertyMetadata(false, OnIsEnabledChanged));

    public static readonly DependencyProperty XProperty = DependencyProperty.RegisterAttached(
        "X", typeof(int?), typeof(FloatingWindow), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty YProperty = DependencyProperty.RegisterAttached(
        "Y", typeof(int?), typeof(FloatingWindow), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty ZoomProperty = DependencyProperty.RegisterAttached(
        "Zoom", typeof(double), typeof(FloatingWindow), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    private static readonly DependencyProperty ControllerProperty = DependencyProperty.RegisterAttached(
        "Controller", typeof(Controller), typeof(FloatingWindow));

    public static bool GetIsEnabled(Window w) => (bool)w.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(Window w, bool value) => w.SetValue(IsEnabledProperty, value);
    public static int? GetX(Window w) => (int?)w.GetValue(XProperty);
    public static void SetX(Window w, int? value) => w.SetValue(XProperty, value);
    public static int? GetY(Window w) => (int?)w.GetValue(YProperty);
    public static void SetY(Window w, int? value) => w.SetValue(YProperty, value);
    public static double GetZoom(Window w) => (double)w.GetValue(ZoomProperty);
    public static void SetZoom(Window w, double value) => w.SetValue(ZoomProperty, value);

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Window w) return;
        (w.GetValue(ControllerProperty) as Controller)?.Detach();
        w.SetValue(ControllerProperty, e.NewValue is true ? new Controller(w) : null);
    }

    private sealed class Controller
    {
        private const int WM_WINDOWPOSCHANGING = 0x0046;
        private const int WM_DISPLAYCHANGE = 0x007E;
        private const int WM_MOVING = 0x0216;
        private const int WM_ENTERSIZEMOVE = 0x0231;
        private const int WM_EXITSIZEMOVE = 0x0232;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;

        private readonly Window _window;
        private HwndSource? _source;
        private bool _placed;
        private bool _moving;
        private bool _dragging;
        private POINT _grab; // 끌기 시작할 때 창 왼쪽 위에서 커서까지

        public Controller(Window window)
        {
            _window = window;
            window.MouseLeftButtonDown += OnMouseDown;
            window.PreviewMouseWheel += OnWheel;
            if (window.IsLoaded) Start();
            else window.Loaded += OnLoaded;
        }

        public void Detach()
        {
            _window.Loaded -= OnLoaded;
            _window.MouseLeftButtonDown -= OnMouseDown;
            _window.PreviewMouseWheel -= OnWheel;
            _source?.RemoveHook(WndProc);
            _source = null;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            _window.Loaded -= OnLoaded;
            Start();
        }

        private void Start()
        {
            _source = HwndSource.FromHwnd(new WindowInteropHelper(_window).Handle);
            _source?.AddHook(WndProc);
            // Loaded 때는 X·Y 바인딩 값이 아직 들어오지 않았다(실측). 바인딩 뒤, 첫 그리기 전에 놓는다.
            _window.Dispatcher.BeginInvoke(DispatcherPriority.DataBind, Place);
        }

        private void Place()
        {
            if (_source is null || _source.IsDisposed) return;
            var rect = Current();
            MonitorArea? monitor = null;
            if (GetX(_window) is { } x && GetY(_window) is { } y)
            {
                rect = rect with { X = x, Y = y };
                monitor = Containing(rect);
            }
            if (monitor is null)
            {
                var all = GetAll();
                monitor = all.FirstOrDefault(m => m.IsPortrait) ?? all.FirstOrDefault(m => m.IsPrimary);
                if (monitor is null) return;
                var margin = ToPixels(EdgeMargin);
                rect = rect with { X = monitor.WorkArea.Right - margin - rect.Width, Y = monitor.WorkArea.Y + margin };
            }
            rect = rect.ClampTo(monitor.WorkArea);
            _placed = true;
            MoveTo(rect);
        }

        private void MoveTo(PixelRect rect) =>
            SetWindowPos(_source!.Handle, IntPtr.Zero, rect.X, rect.Y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);

        private void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState != MouseButtonState.Pressed || _source is null) return;
            // WM_ENTERSIZEMOVE는 마우스가 처음 움직인 뒤에 와서, 그때 재면 그만큼 창이 커서에서 밀린다(실측)
            GetCursorPos(out var cursor);
            var at = Current();
            _grab = new POINT { X = cursor.X - at.X, Y = cursor.Y - at.Y };
            _dragging = true;
            try { _window.DragMove(); }
            finally { _dragging = false; }
        }

        private void OnWheel(object sender, MouseWheelEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.Control || e.Delta == 0) return;
            var zoom = Math.Round(GetZoom(_window) + Math.Sign(e.Delta) * ZoomStep, 2);
            _window.SetCurrentValue(ZoomProperty, Math.Clamp(zoom, MinZoom, MaxZoom));
            e.Handled = true;
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            switch (msg)
            {
                case WM_ENTERSIZEMOVE:
                    _moving = true;
                    break;

                case WM_MOVING when _dragging: // 키보드(Alt+Space → 이동)로 옮길 때는 Windows에 맡긴다
                    // 넘어온 자리는 앞서 붙인 결과에 이어진 값이라, 커서에서 다시 구해야 붙은 곳에서 떨어질 수 있다.
                    GetCursorPos(out var cursor);
                    var moving = Marshal.PtrToStructure<RECT>(lParam).ToPixelRect() with { X = cursor.X - _grab.X, Y = cursor.Y - _grab.Y };
                    if (Nearest(new PixelRect(cursor.X, cursor.Y, 1, 1)) is { } over)
                        moving = moving.SnapTo(over.WorkArea, ToPixels(EdgeMargin), ToPixels(SnapDistance));
                    Marshal.StructureToPtr(RECT.From(moving), lParam, false);
                    handled = true;
                    return 1;

                case WM_EXITSIZEMOVE:
                    _moving = false;
                    // 화면 밖에 걸쳐 놓으면 안으로 들인다(커서가 있는 모니터 기준)
                    GetCursorPos(out var drop);
                    if (Nearest(new PixelRect(drop.X, drop.Y, 1, 1)) is { } target) MoveTo(Current().ClampTo(target.WorkArea));
                    SavePosition();
                    break;

                case WM_WINDOWPOSCHANGING when _placed && !_moving:
                    KeepEdges(lParam);
                    break;

                case WM_DISPLAYCHANGE:
                    // 모니터가 빠지거나 해상도가 바뀌면 보이는 곳으로
                    _window.Dispatcher.BeginInvoke(Place);
                    break;
            }
            return IntPtr.Zero;
        }

        /// <summary>크기 변경이 화면에 나가기 전에 위치까지 함께 고친다(나중에 옮기면 한 번 깜빡인다).</summary>
        private void KeepEdges(IntPtr lParam)
        {
            var pos = Marshal.PtrToStructure<WINDOWPOS>(lParam);
            if ((pos.Flags & SWP_NOSIZE) != 0 || _window.WindowState != WindowState.Normal) return;
            var before = Current();
            if (before.Width == pos.Width && before.Height == pos.Height) return;
            if (Containing(before) is not { } monitor) return;

            var after = before.ResizeWithin(pos.Width, pos.Height, monitor.WorkArea, ToPixels(EdgeMargin));
            pos.X = after.X;
            pos.Y = after.Y;
            pos.Flags &= ~SWP_NOMOVE;
            Marshal.StructureToPtr(pos, lParam, false);
            if (GetX(_window) is not null) _window.Dispatcher.BeginInvoke(SavePosition); // 옮긴 적이 없으면 기본 자리를 계속 따른다
        }

        private void SavePosition()
        {
            if (_source is null || _source.IsDisposed || _window.WindowState != WindowState.Normal) return;
            var r = Current();
            _window.SetCurrentValue(XProperty, (int?)r.X);
            _window.SetCurrentValue(YProperty, (int?)r.Y);
        }

        private PixelRect Current()
        {
            GetWindowRect(_source!.Handle, out var r);
            return r.ToPixelRect();
        }

        private int ToPixels(double dip) => (int)Math.Round(dip * VisualTreeHelper.GetDpi(_window).DpiScaleX);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPOS
    {
        public IntPtr Hwnd, InsertAfter;
        public int X, Y, Width, Height;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out POINT point);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
}
