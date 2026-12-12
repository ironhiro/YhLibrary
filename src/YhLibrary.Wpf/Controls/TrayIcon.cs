using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace YhLibrary.Wpf.Controls;

/// <summary>
/// 알림 영역(트레이) 아이콘. 창 안 아무 곳에나 두면 창이 떠 있는 동안 아이콘이 보인다(자리는 차지하지 않는다).
/// 오른쪽 클릭은 <see cref="FrameworkElement.ContextMenu"/>를 열고, 왼쪽 클릭은 <see cref="Click"/>을 알린다.
/// 메뉴의 DataContext는 이 요소의 것을 쓴다. 탐색기가 다시 시작되면 아이콘을 다시 올린다.
/// </summary>
public sealed class TrayIcon : FrameworkElement
{
    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(
        nameof(Source), typeof(ImageSource), typeof(TrayIcon), new PropertyMetadata(null, (d, _) => ((TrayIcon)d).Update()));

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(TrayIcon), new PropertyMetadata("", (d, _) => ((TrayIcon)d).Update()));

    private const int WM_CONTEXTMENU = 0x007B;
    private const int WM_USER = 0x0400;
    private const int NIN_SELECT = WM_USER;
    private const int NIN_KEYSELECT = WM_USER + 1;
    private const int CallbackMessage = 0x8000 + 1; // WM_APP + 1
    private const uint NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2, NIM_SETVERSION = 4;
    private const uint NIF_MESSAGE = 1, NIF_ICON = 2, NIF_TIP = 4, NIF_SHOWTIP = 0x80;
    private const uint NOTIFYICON_VERSION_4 = 4;
    private const int SM_CXSMICON = 49;
    private const int MaxText = 127;

    private static readonly int TaskbarCreated = (int)RegisterWindowMessage("TaskbarCreated");

    private HwndSource? _host;
    private Window? _window;
    private IntPtr _icon;

    public TrayIcon()
    {
        Visibility = Visibility.Collapsed;
        Loaded += (_, _) => Show();
        Unloaded += (_, _) => Remove();
    }

    /// <summary>아이콘 그림. 여러 크기가 든 .ico면 트레이 크기에 맞는 것을 고른다.</summary>
    public ImageSource? Source { get => (ImageSource?)GetValue(SourceProperty); set => SetValue(SourceProperty, value); }

    /// <summary>마우스를 올리면 나오는 글(127자까지).</summary>
    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }

    /// <summary>왼쪽 클릭, 또는 키보드로 골라 Enter·Space.</summary>
    public event EventHandler? Click;

    private void Show()
    {
        if (_host is not null || DesignerProperties.GetIsInDesignMode(this)) return;
        // 메시지 전용 창은 TaskbarCreated 방송을 받지 못하므로 보이지 않는 보통 창을 쓴다
        _host = new HwndSource(new HwndSourceParameters("YhLibrary.TrayIcon") { Width = 0, Height = 0, WindowStyle = unchecked((int)0x80000000) });
        _host.AddHook(WndProc);
        _window = Window.GetWindow(this);
        if (_window is not null) _window.Closed += OnWindowClosed; // 앱이 끝날 때는 Unloaded가 오지 않을 수 있다
        Add();
    }

    private void OnWindowClosed(object? sender, EventArgs e) => Remove();

    private void Remove()
    {
        if (_host is null) return;
        var data = Describe(0);
        Shell_NotifyIcon(NIM_DELETE, ref data);
        if (_window is not null) _window.Closed -= OnWindowClosed;
        _window = null;
        _host.Dispose();
        _host = null;
        FreeIcon();
    }

    private void Add()
    {
        FreeIcon();
        _icon = CreateTrayIcon(Source);
        var data = Describe(NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP);
        Shell_NotifyIcon(NIM_ADD, ref data);
        data.Version = NOTIFYICON_VERSION_4;
        Shell_NotifyIcon(NIM_SETVERSION, ref data);
    }

    private void Update()
    {
        if (_host is null) return;
        var old = _icon;
        _icon = CreateTrayIcon(Source);
        var data = Describe(NIF_ICON | NIF_TIP | NIF_SHOWTIP);
        Shell_NotifyIcon(NIM_MODIFY, ref data);
        if (old != IntPtr.Zero) DestroyIcon(old);
    }

    private NOTIFYICONDATA Describe(uint flags) => new()
    {
        Size = Marshal.SizeOf<NOTIFYICONDATA>(),
        Hwnd = _host!.Handle,
        Id = 1,
        Flags = flags,
        Callback = CallbackMessage,
        Icon = _icon,
        Tip = Text.Length > MaxText ? Text[..MaxText] : Text,
        Info = "",
        InfoTitle = "",
    };

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == TaskbarCreated)
        {
            Add();
        }
        else if (msg == CallbackMessage)
        {
            handled = true;
            switch ((int)(lParam.ToInt64() & 0xFFFF))
            {
                case WM_CONTEXTMENU:
                    OpenMenu();
                    break;
                case NIN_SELECT or NIN_KEYSELECT:
                    Click?.Invoke(this, EventArgs.Empty);
                    break;
            }
        }
        return IntPtr.Zero;
    }

    private void OpenMenu()
    {
        if (ContextMenu is not { } menu) return;
        menu.DataContext = DataContext;
        menu.Placement = PlacementMode.MousePoint;
        menu.IsOpen = true;
        // 메뉴가 맨 앞 창이 아니면 바깥을 눌러도 닫히지 않는다
        if (PresentationSource.FromVisual(menu) is HwndSource popup) SetForegroundWindow(popup.Handle);
    }

    private void FreeIcon()
    {
        if (_icon == IntPtr.Zero) return;
        DestroyIcon(_icon);
        _icon = IntPtr.Zero;
    }

    private static IntPtr CreateTrayIcon(ImageSource? source)
    {
        if (source is null) return IntPtr.Zero;
        var size = GetSystemMetrics(SM_CXSMICON);
        if (source is BitmapFrame { Decoder: { } decoder } && decoder.Frames.Count > 1)
            source = decoder.Frames.Where(f => f.PixelWidth >= size).MinBy(f => f.PixelWidth) ?? decoder.Frames.MaxBy(f => f.PixelWidth)!;

        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var dc = visual.RenderOpen()) dc.DrawImage(source, new Rect(0, 0, size, size));
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);

        var pixels = new byte[size * size * 4];
        new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, size * 4, 0);
        var mask = new byte[(size + 15) / 16 * 2 * size]; // 투명도는 32비트 색의 알파가 맡는다
        return CreateIcon(IntPtr.Zero, size, size, 1, 32, mask, pixels);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATA
    {
        public int Size;
        public IntPtr Hwnd;
        public uint Id;
        public uint Flags;
        public int Callback;
        public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public uint InfoFlags;
        public Guid Guid;
        public IntPtr BalloonIcon;
    }

    [DllImport("shell32.dll", EntryPoint = "Shell_NotifyIconW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Shell_NotifyIcon(uint message, ref NOTIFYICONDATA data);

    [DllImport("user32.dll", EntryPoint = "RegisterWindowMessageW", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string name);

    [DllImport("user32.dll")]
    private static extern IntPtr CreateIcon(IntPtr instance, int width, int height, byte planes, byte bitsPerPixel, byte[] andBits, byte[] xorBits);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr icon);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);
}
