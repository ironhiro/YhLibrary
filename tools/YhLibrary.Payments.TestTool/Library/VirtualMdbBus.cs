using System.Collections.Concurrent;
using System.IO;
using YhLibrary.Framing;
using YhLibrary.Mdb;
using YhLibrary.Payments.Testing;

namespace YhLibrary.Payments.TestTool.Library;

/// <summary>가상 장치가 요청에 어떻게 반응할지.</summary>
public enum MdbDeviceMode
{
    /// <summary>정상 응답.</summary>
    Normal,

    /// <summary>응답 프레임의 체크섬을 깨서 보낸다 (호스트의 체크섬 검증 확인용).</summary>
    CorruptChecksum,

    /// <summary>항상 NAK.</summary>
    Nak,

    /// <summary>응답하지 않는다 (타임아웃 처리 확인용).</summary>
    Silent,
}

/// <summary>
/// 가상 버스에 붙은 주변장치 하나. 실제 장비별 명령 체계를 단순화한 가상 명령을 쓴다:
/// 주소 바이트의 하위 3비트가 명령 — 0 = RESET, 1 = SETUP, 2 = POLL, 그 외 = 데이터를 그대로 돌려줌(ECHO).
/// </summary>
public sealed class VirtualMdbDevice(MdbPeripheralAddress address)
{
    private readonly ConcurrentQueue<byte[]> _events = new();

    public MdbPeripheralAddress Address { get; } = address;

    public MdbDeviceMode Mode { get; set; } = MdbDeviceMode.Normal;

    public int PendingEvents => _events.Count;

    /// <summary>다음 POLL 응답으로 돌려줄 이벤트 데이터를 넣는다.</summary>
    public void EnqueueEvent(params byte[] data) => _events.Enqueue(data);

    internal void Reset() => _events.Clear();

    internal bool TryDequeueEvent(out byte[] data) => _events.TryDequeue(out data!);
}

public sealed record MdbBusLogEntry(DateTime At, string Direction, string Text, bool IsError)
{
    public string Time => At.ToString("HH:mm:ss.fff");
}

/// <summary>호스트 쪽 연결. 정상 송수신은 <see cref="Transport"/>, 깨진 바이트를 직접 보낼 땐 <see cref="Frames"/>.</summary>
public sealed class VirtualMdbConnection : IDisposable
{
    private readonly Stream _stream;

    internal VirtualMdbConnection(Stream stream, IFrameCodec codec)
    {
        _stream = stream;
        Frames = new FramedStreamClient(stream, codec);
        Transport = new ConverterMdbTransport(Frames);
    }

    public IMdbTransport Transport { get; }

    public FramedStreamClient Frames { get; }

    public void Dispose() => _stream.Dispose();
}

/// <summary>
/// 시리얼 컨버터(길이 접두 1바이트 프레이밍) 뒤에 MDB 주변장치 여러 개가 붙어 있는 상황을 메모리 안에서 흉내 낸다.
/// 실제 COM 포트 없이 <see cref="ConverterMdbTransport"/> 를 검증할 때 쓴다.
/// </summary>
public sealed class VirtualMdbBus
{
    public const byte Ack = 0x00;
    public const byte Nak = 0xFF;

    public const int CommandReset = 0;
    public const int CommandSetup = 1;
    public const int CommandPoll = 2;

    private readonly Dictionary<byte, VirtualMdbDevice> _devices;

    public VirtualMdbBus(params MdbPeripheralAddress[] devices)
    {
        _devices = devices.ToDictionary(a => (byte)a, a => new VirtualMdbDevice(a));
    }

    public event Action<MdbBusLogEntry>? Logged;

    public IReadOnlyCollection<VirtualMdbDevice> Devices => _devices.Values;

    public VirtualMdbDevice this[MdbPeripheralAddress address] => _devices[(byte)address];

    /// <summary>컨버터가 쓰는 프레이밍. 호스트와 버스가 같은 codec을 쓴다.</summary>
    public static IFrameCodec CreateCodec() => new LengthPrefixedFrameCodec(prefixLength: 1);

    public static byte AddressByte(MdbPeripheralAddress peripheral, int command) => (byte)((byte)peripheral | (command & 0x07));

    /// <summary>호스트용 연결을 하나 만든다. 연결을 Dispose하면 버스 쪽 처리 루프도 끝난다.</summary>
    public VirtualMdbConnection Connect()
    {
        var (host, device) = InMemoryDuplexStream.CreatePair();
        _ = Task.Run(() => ServeAsync(device));
        return new VirtualMdbConnection(host, CreateCodec());
    }

    private async Task ServeAsync(Stream stream)
    {
        var frames = new FramedStreamClient(stream, CreateCodec());
        try
        {
            while (true)
            {
                var bytes = await frames.ReceiveFrameAsync().ConfigureAwait(false);
                var reply = Handle(bytes);
                if (reply is not null)
                {
                    await frames.SendFrameAsync(reply).ConfigureAwait(false);
                }
            }
        }
        catch (Exception ex) when (ex is EndOfStreamException or ObjectDisposedException or IOException)
        {
            // 호스트가 연결을 닫음.
        }
        finally
        {
            await stream.DisposeAsync().ConfigureAwait(false);
        }
    }

    private byte[]? Handle(byte[] bytes)
    {
        MdbFrame request;
        try
        {
            request = MdbFrame.FromBytes(bytes);
        }
        catch (Exception ex) when (ex is MdbChecksumException or ArgumentException)
        {
            Log("DEV", $"수신 프레임 오류 ({ex.Message}) → NAK", isError: true);
            return bytes.Length > 0 ? new MdbFrame(bytes[0], new[] { Nak }).ToBytes() : null;
        }

        var peripheral = (byte)(request.Address & 0xF8);
        var command = request.Address & 0x07;
        if (!_devices.TryGetValue(peripheral, out var device))
        {
            Log("DEV", $"0x{peripheral:X2}: 연결된 장치 없음 → 무응답", isError: false);
            return null;
        }

        switch (device.Mode)
        {
            case MdbDeviceMode.Silent:
                Log("DEV", $"{device.Address}: Silent 모드 → 무응답", isError: false);
                return null;
            case MdbDeviceMode.Nak:
                return Reply(device, request.Address, [Nak], corrupt: false);
        }

        byte[] data;
        switch (command)
        {
            case CommandReset:
                device.Reset();
                data = [Ack];
                break;
            case CommandSetup:
                data = [0x01, (byte)device.Address]; // [가상 레벨, 장치 주소]
                break;
            case CommandPoll:
                data = device.TryDequeueEvent(out var ev) ? ev : [Ack];
                break;
            default:
                data = request.Data.ToArray();
                break;
        }

        return Reply(device, request.Address, data, device.Mode == MdbDeviceMode.CorruptChecksum);
    }

    private byte[] Reply(VirtualMdbDevice device, byte address, byte[] data, bool corrupt)
    {
        var bytes = new MdbFrame(address, data).ToBytes();
        if (corrupt) bytes[^1] ^= 0xFF;
        Log("DEV", $"{device.Address} 응답 {Convert.ToHexString(bytes)}{(corrupt ? " (체크섬 깨짐)" : "")}", isError: false);
        return bytes;
    }

    private void Log(string direction, string text, bool isError) =>
        Logged?.Invoke(new MdbBusLogEntry(DateTime.Now, direction, text, isError));
}
