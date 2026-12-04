using System.Runtime.InteropServices;
using System.Text;
using YhLibrary.Native;
using YhLibrary.Payments.Testing.Scenarios;

namespace YhLibrary.Payments.TestTool.Library;

/// <summary>kernel32 일부를 <see cref="NativeDllBinding"/> 방식으로 묶은 예시. 장비 SDK DLL을 감쌀 때도 같은 모양이 된다.</summary>
internal sealed class Kernel32 : NativeDllBinding
{
    public Kernel32() : base("kernel32.dll")
    {
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    public delegate uint GetCurrentProcessIdFn();

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    public delegate int LstrlenAFn(IntPtr text);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    public delegate void RtlMoveMemoryFn(IntPtr destination, IntPtr source, nint length);

    [UnmanagedFunctionPointer(CallingConvention.Winapi, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public delegate bool CloseHandleFn(IntPtr handle);

    public GetCurrentProcessIdFn GetCurrentProcessId => GetCached<GetCurrentProcessIdFn>();

    public LstrlenAFn lstrlenA => GetCached<LstrlenAFn>();

    public RtlMoveMemoryFn RtlMoveMemory => GetCached<RtlMoveMemoryFn>();

    public CloseHandleFn CloseHandle => GetCached<CloseHandleFn>();
}

public static partial class LibraryScenarios
{
    private const int ErrorInvalidHandle = 6;

    private static IEnumerable<Scenario> Native() =>
    [
        S("native-dll-load", "NativeDll: kernel32 로드 → GetTickCount64 호출", "native", _ => NativeLoad()),
        S("native-missing-export", "NativeDll: 없는 export → TryGetFunction false", "native", _ => NativeMissingExport()),
        S("native-binding", "NativeDllBinding: 프로퍼티 이름으로 export 해석 + 캐시", "native", _ => NativeBinding()),
        S("native-utf8-pin", "Utf8StringPin: 한글 문자열을 C 문자열로 넘김 (lstrlenA = UTF-8 바이트 수)", "native", _ => NativeUtf8Pin()),
        S("native-buffer-copy", "NativeBuffer: 비관리 메모리 간 복사 (RtlMoveMemory)", "native", _ => NativeBufferCopy()),
        S("native-win32-error", "Win32Helper.CheckBool: CloseHandle(잘못된 핸들) → NativeException(6)", "native", _ => NativeWin32Error()),
        S("native-hresult", "Hresult.ThrowIfFailed(E_INVALIDARG) → ArgumentException", "native", _ => NativeHresult()),
    ];

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate ulong GetTickCount64Fn();

    private static Task<(bool, string, string)> NativeLoad()
    {
        using var dll = new NativeDll("kernel32.dll");
        var ticks = dll.GetFunction<GetTickCount64Fn>("GetTickCount64")();
        return Task.FromResult((ticks > 0 && dll.Handle != IntPtr.Zero, "ticks > 0", $"ticks = {ticks}"));
    }

    private static Task<(bool, string, string)> NativeMissingExport()
    {
        using var dll = new NativeDll("kernel32.dll");
        var found = dll.TryGetFunction<GetTickCount64Fn>("YhNoSuchExport", out var fn);
        return Task.FromResult((!found && fn is null, "false", found.ToString()));
    }

    private static Task<(bool, string, string)> NativeBinding()
    {
        using var k32 = new Kernel32();
        var first = k32.GetCurrentProcessId;
        var second = k32.GetCurrentProcessId;
        var pid = first();
        return Task.FromResult((pid == Environment.ProcessId && ReferenceEquals(first, second),
            $"pid {Environment.ProcessId}, 같은 델리게이트", $"pid {pid}, 같은 델리게이트={ReferenceEquals(first, second)}"));
    }

    private static Task<(bool, string, string)> NativeUtf8Pin()
    {
        const string text = "결제 완료 ✓";
        using var k32 = new Kernel32();
        using var pin = new Utf8StringPin(text);
        var length = k32.lstrlenA(pin.Ptr);
        var expected = Encoding.UTF8.GetByteCount(text);
        return Task.FromResult((length == expected && pin.ByteLength == expected + 1, $"{expected}B (+NUL)", $"{length}B, ByteLength {pin.ByteLength}"));
    }

    private static Task<(bool, string, string)> NativeBufferCopy()
    {
        using var k32 = new Kernel32();
        using var source = new NativeBuffer(32);
        using var target = new NativeBuffer(32);
        var data = Enumerable.Range(0, 32).Select(i => (byte)(0xA0 + i)).ToArray();
        source.CopyFrom(data);
        target.AsSpan().Clear();
        k32.RtlMoveMemory(target.Ptr, source.Ptr, 32);
        var copied = target.ToArray();
        return Task.FromResult((copied.AsSpan().SequenceEqual(data), "32B 동일", $"{Convert.ToHexString(copied)[..16]}…"));
    }

    private static Task<(bool, string, string)> NativeWin32Error()
    {
        using var k32 = new Kernel32();
        try
        {
            Win32Helper.CheckBool(k32.CloseHandle(new IntPtr(0x0BADF00D)), "CloseHandle");
            return Task.FromResult((false, $"NativeException({ErrorInvalidHandle})", "예외 없음"));
        }
        catch (NativeException ex)
        {
            return Task.FromResult((ex.ErrorCode == ErrorInvalidHandle && ex.FunctionName == "CloseHandle",
                $"NativeException({ErrorInvalidHandle}) [CloseHandle]", $"NativeException({ex.ErrorCode}) [{ex.FunctionName}]"));
        }
    }

    private static Task<(bool, string, string)> NativeHresult() =>
        ExpectThrows<ArgumentException>(() =>
        {
            Hresult.ThrowIfFailed(unchecked((int)0x80070057));
            return Task.CompletedTask;
        }, nameof(ArgumentException));
}
