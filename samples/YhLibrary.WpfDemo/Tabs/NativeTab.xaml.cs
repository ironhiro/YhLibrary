using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using Serilog;
using YhLibrary.Native;

namespace YhLibrary.WpfDemo.Tabs;

public partial class NativeTab : UserControl
{
    private static readonly ILogger Logger = Log.ForContext<NativeTab>();

    private sealed class Kernel32Binding : NativeDllBinding
    {
        public Kernel32Binding() : base("kernel32.dll") { }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate uint GetCurrentProcessIdDelegate();

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate uint GetCurrentThreadIdDelegate();

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate uint GetTickCountDelegate();

        public GetCurrentProcessIdDelegate GetCurrentProcessId => GetCached<GetCurrentProcessIdDelegate>();
        public GetCurrentThreadIdDelegate GetCurrentThreadId => GetCached<GetCurrentThreadIdDelegate>();
        public GetTickCountDelegate GetTickCount => GetCached<GetTickCountDelegate>();
    }

    private readonly Kernel32Binding _k32 = new();

    public NativeTab()
    {
        InitializeComponent();
    }

    private void OnGetPidClick(object sender, RoutedEventArgs e) =>
        Run(() => $"GetCurrentProcessId() = {_k32.GetCurrentProcessId()}");

    private void OnGetTidClick(object sender, RoutedEventArgs e) =>
        Run(() => $"GetCurrentThreadId() = {_k32.GetCurrentThreadId()}");

    private void OnGetTickCountClick(object sender, RoutedEventArgs e) =>
        Run(() => $"GetTickCount() = {_k32.GetTickCount()} ms since boot");

    private void OnLoadDllClick(object sender, RoutedEventArgs e) =>
        Run(() =>
        {
            using var lib = new NativeDll(DllNameBox.Text.Trim());
            return $"loaded {lib.Name}, handle = 0x{lib.Handle.ToInt64():X16}";
        });

    private void OnResolveExportClick(object sender, RoutedEventArgs e) =>
        Run(() =>
        {
            using var lib = new NativeDll(DllNameBox.Text.Trim());
            if (lib.TryGetFunction<Action>(FuncNameBox.Text.Trim(), out _))
            {
                return $"export '{FuncNameBox.Text}' resolved in {DllNameBox.Text}";
            }
            return $"export '{FuncNameBox.Text}' NOT FOUND in {DllNameBox.Text}";
        });

    private void OnPinClick(object sender, RoutedEventArgs e) =>
        Run(() =>
        {
            using var pin = new Utf8StringPin(PinStringBox.Text);
            var bytes = new byte[pin.ByteLength];
            Marshal.Copy(pin.Ptr, bytes, 0, bytes.Length);
            var hex = string.Join(' ', bytes.Select(b => b.ToString("X2")));
            return $"Utf8StringPin: ptr=0x{pin.Ptr.ToInt64():X16}, length={pin.ByteLength} bytes\n  hex: {hex}";
        });

    private void OnBufferDemoClick(object sender, RoutedEventArgs e) =>
        Run(() =>
        {
            var size = int.Parse(BufferSizeBox.Text);
            using var buf = new NativeBuffer(size);
            buf.AsSpan().Fill(0xAB);
            var hex = string.Join(' ', buf.ToArray().Select(b => b.ToString("X2")));
            return $"NativeBuffer: ptr=0x{buf.Ptr.ToInt64():X16}, size={buf.Size}\n  contents: {hex}";
        });

    private void Run(Func<string> action)
    {
        try
        {
            var result = action();
            Logger.Information("Native {Result}", result);
            OutputBox.AppendText($"{DateTime.Now:HH:mm:ss.fff}  {result}\n");
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Native operation failed");
            OutputBox.AppendText($"{DateTime.Now:HH:mm:ss.fff}  ERROR: {ex.Message}\n");
        }
    }
}
