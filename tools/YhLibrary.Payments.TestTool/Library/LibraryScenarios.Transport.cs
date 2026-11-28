using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using YhLibrary.Framing;
using YhLibrary.Mdb;
using YhLibrary.Payments.Testing;
using YhLibrary.Payments.Testing.Scenarios;
using YhLibrary.Serial;
using YhLibrary.Sockets;

namespace YhLibrary.Payments.TestTool.Library;

public static partial class LibraryScenarios
{
    // ───────────────────────────── Framing ─────────────────────────────

    private static IEnumerable<Scenario> Framing() =>
    [
        S("framing-delimiter-fragmented", "Delimiter(CRLF): 1바이트씩 쪼개 보내도 프레임 복원", "framing",
            ct => FragmentedAsync(new DelimiterFrameCodec("\r\n"u8.ToArray()), TextPayloads(), ct)),
        S("framing-length2-fragmented", "LengthPrefixed(2B, BE): 1바이트씩 쪼개 보내도 복원 (0~3000B)", "framing",
            ct => FragmentedAsync(new LengthPrefixedFrameCodec(2), BinaryPayloads(0, 1, 7, 255, 1000, 3000), ct)),
        S("framing-length4le-fragmented", "LengthPrefixed(4B, LE): 1바이트씩 쪼개 보내도 복원", "framing",
            ct => FragmentedAsync(new LengthPrefixedFrameCodec(4, bigEndian: false), BinaryPayloads(0, 3, 64, 2048), ct)),
        S("framing-fixed-fragmented", "FixedSize(8B): 1바이트씩 쪼개 보내도 복원", "framing",
            ct => FragmentedAsync(new FixedSizeFrameCodec(8), BinaryPayloads(8, 8, 8, 8), ct)),
        S("framing-coalesced", "프레임 50개를 한 번에 써도 경계 유지", "framing", CoalescedAsync),
        S("framing-eof-midframe", "프레임 중간에 연결 끊김 → EndOfStreamException", "framing", EofMidFrameAsync),
        S("framing-buffer-overflow", "수신 버퍼(16B)보다 큰 프레임 → InvalidOperationException", "framing", BufferOverflowAsync),
    ];

    private static List<byte[]> TextPayloads() =>
        [.. new[] { "STX", "결제 요청 5000원", "", "A|B|C|D", new string('x', 500) }.Select(Encoding.UTF8.GetBytes)];

    private static List<byte[]> BinaryPayloads(params int[] sizes) =>
        [.. sizes.Select((size, n) => Enumerable.Range(0, size).Select(i => (byte)(i + n * 17)).ToArray())];

    private static async Task<(bool, string, string)> FragmentedAsync(IFrameCodec codec, List<byte[]> payloads, CancellationToken ct)
    {
        var (writer, reader) = InMemoryDuplexStream.CreatePair();
        using (writer)
        using (reader)
        {
            var send = Task.Run(async () =>
            {
                foreach (var b in payloads.SelectMany(p => codec.Encode(p)))
                {
                    await writer.WriteAsync(new[] { b }, ct);
                }
            }, ct);

            var client = new FramedStreamClient(reader, codec);
            var matched = 0;
            foreach (var expected in payloads)
            {
                var actual = await client.ReceiveFrameAsync(ct);
                if (actual.AsSpan().SequenceEqual(expected)) matched++;
            }

            await send;
            return (matched == payloads.Count, $"{payloads.Count}/{payloads.Count} 일치", $"{matched}/{payloads.Count} 일치");
        }
    }

    private static async Task<(bool, string, string)> CoalescedAsync(CancellationToken ct)
    {
        var codec = new LengthPrefixedFrameCodec(2);
        var payloads = BinaryPayloads([.. Enumerable.Range(0, 50).Select(i => i * 3)]);
        var (writer, reader) = InMemoryDuplexStream.CreatePair();
        using (writer)
        using (reader)
        {
            await writer.WriteAsync(payloads.SelectMany(p => codec.Encode(p)).ToArray(), ct);
            var client = new FramedStreamClient(reader, codec);
            var matched = 0;
            foreach (var expected in payloads)
            {
                if ((await client.ReceiveFrameAsync(ct)).AsSpan().SequenceEqual(expected)) matched++;
            }

            return (matched == 50, "50/50 일치", $"{matched}/50 일치");
        }
    }

    private static Task<(bool, string, string)> EofMidFrameAsync(CancellationToken ct) =>
        ExpectThrows<EndOfStreamException>(async () =>
        {
            var (writer, reader) = InMemoryDuplexStream.CreatePair();
            using (reader)
            {
                await writer.WriteAsync(new byte[] { 0x00, 0x0A, 1, 2, 3, 4 }, ct); // 10바이트라고 해놓고 4바이트만
                writer.Dispose();
                await new FramedStreamClient(reader, new LengthPrefixedFrameCodec(2)).ReceiveFrameAsync(ct);
            }
        }, nameof(EndOfStreamException));

    private static Task<(bool, string, string)> BufferOverflowAsync(CancellationToken ct) =>
        ExpectThrows<InvalidOperationException>(async () =>
        {
            var codec = new LengthPrefixedFrameCodec(2);
            var (writer, reader) = InMemoryDuplexStream.CreatePair();
            using (writer)
            using (reader)
            {
                await writer.WriteAsync(codec.Encode(new byte[64]), ct);
                await new FramedStreamClient(reader, codec, bufferSize: 16).ReceiveFrameAsync(ct);
            }
        }, nameof(InvalidOperationException));

    // ───────────────────────────── Sockets ─────────────────────────────

    private static IEnumerable<Scenario> Sockets() =>
    [
        S("tcp-echo", "TCP: 루프백 서버와 프레임 100개 에코", "sockets", ct => TcpEchoAsync(clients: 1, frames: 100, ct)),
        S("tcp-concurrent-clients", "TCP: 클라이언트 5개 동시 × 20프레임 → 섞임 없음", "sockets", ct => TcpEchoAsync(clients: 5, frames: 20, ct)),
        S("tcp-peer-closed", "TCP: 상대가 연결을 끊으면 수신이 예외로 끝남", "sockets", TcpPeerClosedAsync),
        S("udp-roundtrip", "UDP: 루프백 데이터그램 10개 왕복", "sockets", UdpRoundtripAsync),
    ];

    private static async Task<(bool, string, string)> TcpEchoAsync(int clients, int frames, CancellationToken ct)
    {
        var codec = new LengthPrefixedFrameCodec(2);
        using var server = new TcpFramedServer(new IPEndPoint(IPAddress.Loopback, 0), codec);
        server.Start();
        var port = server.LocalEndPoint.Port;

        var serve = Task.Run(async () =>
        {
            var peers = new List<Task>();
            for (var c = 0; c < clients; c++)
            {
                var peer = await server.AcceptAsync(ct);
                peers.Add(Task.Run(async () =>
                {
                    using (peer)
                    {
                        for (var i = 0; i < frames; i++)
                        {
                            await peer.SendFrameAsync(await peer.ReceiveFrameAsync(ct), ct);
                        }
                    }
                }, ct));
            }

            await Task.WhenAll(peers);
        }, ct);

        var results = await Task.WhenAll(Enumerable.Range(0, clients).Select(async c =>
        {
            using var client = new TcpFramedClient(codec);
            await client.ConnectAsync("127.0.0.1", port, ct);
            var ok = 0;
            for (var i = 0; i < frames; i++)
            {
                var payload = Encoding.UTF8.GetBytes($"client{c}-frame{i}-{new string('#', i % 40)}");
                await client.SendFrameAsync(payload, ct);
                if ((await client.ReceiveFrameAsync(ct)).AsSpan().SequenceEqual(payload)) ok++;
            }

            return ok;
        }));

        await serve;
        var total = clients * frames;
        return (results.Sum() == total, $"{total}/{total} 에코 일치", $"{results.Sum()}/{total} 에코 일치");
    }

    private static async Task<(bool, string, string)> TcpPeerClosedAsync(CancellationToken ct)
    {
        var codec = new LengthPrefixedFrameCodec(2);
        using var server = new TcpFramedServer(new IPEndPoint(IPAddress.Loopback, 0), codec);
        server.Start();
        using var client = new TcpFramedClient(codec);
        var accept = server.AcceptAsync(ct);
        await client.ConnectAsync("127.0.0.1", server.LocalEndPoint.Port, ct);
        (await accept).Dispose();
        try
        {
            await client.ReceiveFrameAsync(ct);
            return (false, "EndOfStream 또는 IOException", "예외 없음");
        }
        catch (Exception ex) when (ex is EndOfStreamException or IOException)
        {
            return (true, "EndOfStream 또는 IOException", ex.GetType().Name);
        }
    }

    private static async Task<(bool, string, string)> UdpRoundtripAsync(CancellationToken ct)
    {
        using var a = new UdpDatagramClient(new IPEndPoint(IPAddress.Loopback, 0));
        using var b = new UdpDatagramClient(new IPEndPoint(IPAddress.Loopback, 0));
        var ok = 0;
        for (var i = 0; i < 10; i++)
        {
            var data = Encoding.UTF8.GetBytes($"datagram-{i}");
            await a.SendAsync(data, b.LocalEndPoint!, ct);
            var received = await b.ReceiveAsync(ct);
            await b.SendAsync(received.Buffer, received.RemoteEndPoint, ct);
            var echo = await a.ReceiveAsync(ct);
            if (echo.Buffer.AsSpan().SequenceEqual(data) && received.RemoteEndPoint.Port == a.LocalEndPoint!.Port) ok++;
        }

        return (ok == 10, "10/10 왕복", $"{ok}/10 왕복");
    }

    // ───────────────────────────── Serial ─────────────────────────────

    /// <summary>가상 COM 포트 쌍(com0com 등)을 지정하는 환경 변수. 예: YH_SERIAL_LOOPBACK=COM5,COM6</summary>
    public const string SerialLoopbackVariable = "YH_SERIAL_LOOPBACK";

    private static IEnumerable<Scenario> Serial() =>
    [
        S("serial-missing-port", "없는 COM 포트 열기 → IOException", "serial", SerialMissingPortAsync),
        S("serial-loopback", $"가상 COM 쌍으로 프레임 20개 양방향 ({SerialLoopbackVariable} 필요)", "serial", SerialLoopbackAsync),
    ];

    private static Task<(bool, string, string)> SerialMissingPortAsync(CancellationToken ct) =>
        ExpectThrows<IOException>(() => Task.Run(() =>
        {
            using var port = new SerialPortClient(new SerialPortSettings { PortName = "COM249" });
            port.Open();
        }, ct), "IOException (FileNotFound 포함)");

    private static async Task<(bool, string, string)> SerialLoopbackAsync(CancellationToken ct)
    {
        var pair = Environment.GetEnvironmentVariable(SerialLoopbackVariable)?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (pair is not { Length: 2 })
        {
            throw new ScenarioSkippedException($"{SerialLoopbackVariable}=COMx,COMy 로 가상 COM 쌍을 지정하면 실행");
        }

        var settings = new SerialPortSettings { PortName = pair[0], BaudRate = 115200 };
        using var left = new SerialPortClient(settings);
        using var right = new SerialPortClient(settings with { PortName = pair[1] });
        left.Open();
        right.Open();
        left.DiscardBuffers();
        right.DiscardBuffers();

        var codec = new DelimiterFrameCodec((byte)'\n');
        var l = new FramedStreamClient(left.Stream, codec);
        var r = new FramedStreamClient(right.Stream, codec);
        var ok = 0;
        for (var i = 0; i < 10; i++)
        {
            var ping = Encoding.ASCII.GetBytes($"PING {i}");
            await l.SendFrameAsync(ping, ct);
            if ((await r.ReceiveFrameAsync(ct)).AsSpan().SequenceEqual(ping)) ok++;
            var pong = Encoding.ASCII.GetBytes($"PONG {i}");
            await r.SendFrameAsync(pong, ct);
            if ((await l.ReceiveFrameAsync(ct)).AsSpan().SequenceEqual(pong)) ok++;
        }

        return (ok == 20, $"20/20 ({pair[0]}↔{pair[1]})", $"{ok}/20");
    }

    // ───────────────────────────── MDB ─────────────────────────────

    private static IEnumerable<Scenario> Mdb() =>
    [
        S("mdb-reset-ack", "MDB: Cashless1 RESET → ACK", "mdb", MdbResetAsync),
        S("mdb-setup", "MDB: SETUP 응답에 장치 주소가 실려 옴", "mdb", MdbSetupAsync),
        S("mdb-poll-events", "MDB: 대기 이벤트 2건 POLL → 순서대로 수신 → 이후 ACK", "mdb", MdbPollAsync),
        S("mdb-multi-device", "MDB: 코인·지폐·캐시리스 3대 RESET → 각자 주소로 응답", "mdb", MdbMultiDeviceAsync),
        S("mdb-corrupt-reply", "MDB: 장치 응답 체크섬 깨짐 → MdbChecksumException", "mdb", MdbCorruptReplyAsync),
        S("mdb-host-bad-checksum", "MDB: 호스트가 깨진 체크섬 전송 → 장치 NAK", "mdb", MdbHostBadChecksumAsync),
        S("mdb-absent-device", "MDB: 연결 안 된 주소(Display) → 무응답 타임아웃", "mdb", MdbAbsentAsync),
    ];

    private static async Task<MdbFrame> RequestAsync(VirtualMdbConnection conn, MdbPeripheralAddress device, int command, CancellationToken ct, params byte[] data)
    {
        await conn.Transport.SendAsync(new MdbFrame(VirtualMdbBus.AddressByte(device, command), data), ct);
        return await conn.Transport.ReceiveAsync(ct);
    }

    private static string Hex(ReadOnlyMemory<byte> data) => data.IsEmpty ? "[]" : $"[{Convert.ToHexString(data.Span)}]";

    private static async Task<(bool, string, string)> MdbResetAsync(CancellationToken ct)
    {
        using var conn = new VirtualMdbBus(MdbPeripheralAddress.Cashless1).Connect();
        var reply = await RequestAsync(conn, MdbPeripheralAddress.Cashless1, VirtualMdbBus.CommandReset, ct);
        return (reply.Address == 0x10 && reply.Data.Span.SequenceEqual(new[] { VirtualMdbBus.Ack }),
            "addr=0x10 [00]", $"addr=0x{reply.Address:X2} {Hex(reply.Data)}");
    }

    private static async Task<(bool, string, string)> MdbSetupAsync(CancellationToken ct)
    {
        using var conn = new VirtualMdbBus(MdbPeripheralAddress.BillValidator).Connect();
        var reply = await RequestAsync(conn, MdbPeripheralAddress.BillValidator, VirtualMdbBus.CommandSetup, ct);
        return (reply.Data.Length == 2 && reply.Data.Span[1] == (byte)MdbPeripheralAddress.BillValidator, "[01 30]", Hex(reply.Data));
    }

    private static async Task<(bool, string, string)> MdbPollAsync(CancellationToken ct)
    {
        var bus = new VirtualMdbBus(MdbPeripheralAddress.CoinChanger);
        bus[MdbPeripheralAddress.CoinChanger].EnqueueEvent(0x41, 0x02);
        bus[MdbPeripheralAddress.CoinChanger].EnqueueEvent(0x42, 0x05);
        using var conn = bus.Connect();
        var replies = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            replies.Add(Hex((await RequestAsync(conn, MdbPeripheralAddress.CoinChanger, VirtualMdbBus.CommandPoll, ct)).Data));
        }

        var actual = string.Join(" → ", replies);
        const string expected = "[4102] → [4205] → [00]";
        return (actual == expected, expected, actual);
    }

    private static async Task<(bool, string, string)> MdbMultiDeviceAsync(CancellationToken ct)
    {
        MdbPeripheralAddress[] devices = [MdbPeripheralAddress.CoinChanger, MdbPeripheralAddress.BillValidator, MdbPeripheralAddress.Cashless1];
        using var conn = new VirtualMdbBus(devices).Connect();
        var addresses = new List<string>();
        foreach (var device in devices)
        {
            addresses.Add($"0x{(await RequestAsync(conn, device, VirtualMdbBus.CommandReset, ct)).Address:X2}");
        }

        var actual = string.Join(",", addresses);
        return (actual == "0x08,0x30,0x10", "0x08,0x30,0x10", actual);
    }

    private static Task<(bool, string, string)> MdbCorruptReplyAsync(CancellationToken ct) =>
        ExpectThrows<MdbChecksumException>(async () =>
        {
            var bus = new VirtualMdbBus(MdbPeripheralAddress.Cashless1);
            bus[MdbPeripheralAddress.Cashless1].Mode = MdbDeviceMode.CorruptChecksum;
            using var conn = bus.Connect();
            await RequestAsync(conn, MdbPeripheralAddress.Cashless1, VirtualMdbBus.CommandPoll, ct);
        }, nameof(MdbChecksumException));

    private static async Task<(bool, string, string)> MdbHostBadChecksumAsync(CancellationToken ct)
    {
        using var conn = new VirtualMdbBus(MdbPeripheralAddress.Cashless1).Connect();
        await conn.Frames.SendFrameAsync(new byte[] { 0x12, 0x55 }, ct); // POLL, 올바른 체크섬은 0x12
        var reply = await conn.Transport.ReceiveAsync(ct);
        return (reply.Data.Span.SequenceEqual(new[] { VirtualMdbBus.Nak }), "[FF] (NAK)", Hex(reply.Data));
    }

    private static async Task<(bool, string, string)> MdbAbsentAsync(CancellationToken ct)
    {
        using var conn = new VirtualMdbBus(MdbPeripheralAddress.Cashless1).Connect();
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
        wait.CancelAfter(TimeSpan.FromMilliseconds(300));
        try
        {
            var reply = await RequestAsync(conn, MdbPeripheralAddress.Display, VirtualMdbBus.CommandReset, wait.Token);
            return (false, "300ms 무응답", $"응답 받음 addr=0x{reply.Address:X2}");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (true, "300ms 무응답", "300ms 무응답");
        }
    }
}
