using System.Net.Http;
using System.Security.Cryptography;
using Grpc.Core;
using ProtoBuf;
using YhLibrary.Grpc;
using YhLibrary.Http;
using YhLibrary.Payments.Testing.Scenarios;
using YhLibrary.Payments.TestTool.Protos;
using YhLibrary.Serialization;
using YhJson = YhLibrary.Serialization.JsonSerializer;

namespace YhLibrary.Payments.TestTool.Library;

public enum SimOrderStatus
{
    Pending,
    Paid,
    Cancelled,
}

/// <summary>직렬화 · HTTP 시나리오용 DTO. 다섯 가지 직렬화기가 모두 다룰 수 있는 형태 (public, 기본 생성자, ProtoContract).</summary>
[ProtoContract]
public sealed class SimOrder
{
    [ProtoMember(1)] public string OrderId { get; set; } = "";

    [ProtoMember(2)] public long Amount { get; set; }

    [ProtoMember(3)] public SimOrderStatus Status { get; set; }

    [ProtoMember(4)] public List<SimOrderLine> Lines { get; set; } = [];

    [ProtoMember(5)] public string? Memo { get; set; }

    public static SimOrder Sample() => new()
    {
        OrderId = "SIM-20261128-0001",
        Amount = 15500,
        Status = SimOrderStatus.Paid,
        Lines = [new() { Sku = "AMERICANO", Qty = 2 }, new() { Sku = "라떼", Qty = 1 }],
        Memo = "포장 · 얼음 적게 ✓",
    };

    public string Canonical() => $"{OrderId}|{Amount}|{Status}|{Memo}|{string.Join(",", Lines.Select(l => $"{l.Sku}x{l.Qty}"))}";
}

[ProtoContract]
public sealed class SimOrderLine
{
    [ProtoMember(1)] public string Sku { get; set; } = "";

    [ProtoMember(2)] public int Qty { get; set; }
}

public sealed class AttemptReply
{
    public int Attempt { get; set; }
}

public sealed class WhoAmIReply
{
    public string Authorization { get; set; } = "";

    public string ApiKey { get; set; } = "";

    public string Accept { get; set; } = "";
}

public sealed class UploadReply
{
    public Dictionary<string, string> Fields { get; set; } = [];

    public List<UploadedFile> Files { get; set; } = [];
}

public sealed class UploadedFile
{
    public string Name { get; set; } = "";

    public string FileName { get; set; } = "";

    public long Length { get; set; }

    public string ContentType { get; set; } = "";
}

public static partial class LibraryScenarios
{
    // ───────────────────────────── Serialization ─────────────────────────────

    private static IEnumerable<Scenario> Serialization() =>
    [
        S("ser-json-roundtrip", "JSON 왕복 (한글·중첩 리스트·enum)", "serialization", _ => TextRoundtrip(new YhJson())),
        S("ser-xml-roundtrip", "XML 왕복", "serialization", _ => TextRoundtrip(new XmlSerializer())),
        S("ser-yaml-roundtrip", "YAML 왕복", "serialization", _ => TextRoundtrip(new YamlSerializer())),
        S("ser-protobuf-roundtrip", "Protobuf 왕복", "serialization", _ => BinaryRoundtrip(new ProtobufSerializer())),
        S("ser-msgpack-roundtrip", "MessagePack 왕복 (contractless)", "serialization", _ => BinaryRoundtrip(new MessagePackSerializer())),
        S("ser-json-conventions", "JSON 기본값: camelCase · enum 문자열 · null 생략", "serialization", _ => JsonConventions()),
    ];

    private static Task<(bool, string, string)> TextRoundtrip(ISerializer serializer)
    {
        var expected = SimOrder.Sample();
        var text = serializer.Serialize(expected);
        var actual = serializer.Deserialize<SimOrder>(text);
        return Task.FromResult((actual?.Canonical() == expected.Canonical(), "원본과 동일", actual?.Canonical() ?? "null"));
    }

    private static Task<(bool, string, string)> BinaryRoundtrip(IBinarySerializer serializer)
    {
        var expected = SimOrder.Sample();
        var bytes = serializer.Serialize(expected);
        var actual = serializer.Deserialize<SimOrder>(bytes);
        return Task.FromResult((actual?.Canonical() == expected.Canonical(), "원본과 동일", $"{bytes.Length}B → {actual?.Canonical() ?? "null"}"));
    }

    private static Task<(bool, string, string)> JsonConventions()
    {
        var order = SimOrder.Sample();
        order.Memo = null;
        var json = new YhJson().Serialize(order);
        var passed = json.Contains("\"orderId\"") && json.Contains("\"paid\"") && !json.Contains("memo", StringComparison.OrdinalIgnoreCase);
        return Task.FromResult((passed, "orderId · \"paid\" · memo 없음", json));
    }

    // ───────────────────────────── HTTP ─────────────────────────────

    private static IEnumerable<Scenario> Http() =>
    [
        S("http-json-echo", "HTTP: JSON POST 왕복", "http", ct => HttpEchoAsync(http => new ApiClient(http, new YhJson()), ct)),
        S("http-msgpack-echo", "HTTP: MessagePack 바이너리 POST 왕복", "http", ct => HttpEchoAsync(http => ApiClient.ForBinary(http, new MessagePackSerializer()), ct)),
        S("http-protobuf-echo", "HTTP: Protobuf 바이너리 POST 왕복", "http", ct => HttpEchoAsync(http => ApiClient.ForBinary(http, new ProtobufSerializer()), ct)),
        S("http-auth-headers", "HTTP: Bearer 토큰 · API 키 · Accept 헤더 전달", "http", HttpAuthAsync),
        S("http-retry-recovers", "HTTP: 503 두 번 → 재시도로 3번째에 성공", "http", ct => HttpRetryAsync(HttpMethod.Get, failures: 2, ct)),
        S("http-retry-exhausted", "HTTP: 계속 503 → 3번 시도 후 실패", "http", ct => HttpRetryAsync(HttpMethod.Get, failures: 99, ct)),
        S("http-post-not-retried", "HTTP: POST는 기본 재시도 안 함 (중복 결제 방지)", "http", ct => HttpRetryAsync(HttpMethod.Post, failures: 1, ct)),
        S("http-multipart", "HTTP: 멀티파트 업로드 (필드 1 + 파일 2)", "http", HttpMultipartAsync),
        S("http-bytes-1mb", "HTTP: 1MB 바이너리 다운로드 무결성(SHA-256)", "http", HttpBytesAsync),
    ];

    private static HttpClient NewHttp(LoopbackHost host, HttpMessageHandler? handler = null) =>
        new(handler ?? new SocketsHttpHandler()) { BaseAddress = new Uri(host.HttpAddress) };

    private static async Task<(bool, string, string)> HttpEchoAsync(Func<HttpClient, ApiClient> create, CancellationToken ct)
    {
        await using var host = await LoopbackHost.StartAsync();
        using var http = NewHttp(host);
        var expected = SimOrder.Sample();
        var actual = await create(http).PostAsync<SimOrder, SimOrder>("/echo", expected, ct);
        return (actual?.Canonical() == expected.Canonical(), "원본과 동일", actual?.Canonical() ?? "null");
    }

    private static async Task<(bool, string, string)> HttpAuthAsync(CancellationToken ct)
    {
        await using var host = await LoopbackHost.StartAsync();
        using var http = NewHttp(host);
        var api = new ApiClient(http, new YhJson());
        api.SetBearerToken("sim-token");
        api.SetApiKey("X-Api-Key", "key-123");
        var me = await api.GetAsync<WhoAmIReply>("/whoami", ct);
        var actual = $"{me?.Authorization} / {me?.ApiKey} / {me?.Accept}";
        const string expected = "Bearer sim-token / key-123 / application/json";
        return (actual == expected, expected, actual);
    }

    private static async Task<(bool, string, string)> HttpRetryAsync(HttpMethod method, int failures, CancellationToken ct)
    {
        await using var host = await LoopbackHost.StartAsync();
        var retry = new RetryHandler(new RetryOptions { MaxAttempts = 3, BaseDelay = TimeSpan.FromMilliseconds(10) }, new SocketsHttpHandler());
        using var http = NewHttp(host, retry);
        var api = new ApiClient(http, new YhJson());
        var key = Guid.NewGuid().ToString("N");
        var url = $"/flaky/{key}/{failures}";

        string outcome;
        try
        {
            var reply = method == HttpMethod.Get
                ? await api.GetAsync<AttemptReply>(url, ct)
                : await api.PostAsync<object, AttemptReply>(url, new { }, ct);
            outcome = $"성공(attempt {reply?.Attempt})";
        }
        catch (HttpRequestException ex)
        {
            outcome = $"실패({(int?)ex.StatusCode})";
        }

        var actual = $"{outcome}, 서버 호출 {host.Hits.Get(key)}회";
        var expected = (method == HttpMethod.Get, failures) switch
        {
            (true, 2) => "성공(attempt 3), 서버 호출 3회",
            (true, _) => "실패(503), 서버 호출 3회",
            _ => "실패(503), 서버 호출 1회",
        };
        return (actual == expected, expected, actual);
    }

    private static async Task<(bool, string, string)> HttpMultipartAsync(CancellationToken ct)
    {
        await using var host = await LoopbackHost.StartAsync();
        using var http = NewHttp(host);
        var form = new MultipartFormBuilder()
            .AddText("orderId", "SIM-1")
            .AddFile("receipt", "receipt.png", LoopbackHost.Blob(2048), "image/png")
            .AddFile("log", "device.log", "line1\nline2\n"u8.ToArray(), "text/plain");
        var reply = await new ApiClient(http, new YhJson()).PostMultipartAsync<UploadReply>("/upload", form, ct);
        var actual = reply is null
            ? "null"
            : $"orderId={reply.Fields.GetValueOrDefault("orderId")}; " + string.Join("; ", reply.Files.Select(f => $"{f.FileName} {f.Length}B {f.ContentType}"));
        const string expected = "orderId=SIM-1; receipt.png 2048B image/png; device.log 12B text/plain";
        return (actual == expected, expected, actual);
    }

    private static async Task<(bool, string, string)> HttpBytesAsync(CancellationToken ct)
    {
        const int size = 1024 * 1024;
        await using var host = await LoopbackHost.StartAsync();
        using var http = NewHttp(host);
        var bytes = await new ApiClient(http, new YhJson()).GetBytesAsync($"/blob/{size}", ct);
        var expected = Convert.ToHexString(SHA256.HashData(LoopbackHost.Blob(size)))[..16];
        var actual = Convert.ToHexString(SHA256.HashData(bytes))[..16];
        return (bytes.Length == size && actual == expected, $"{size}B sha256 {expected}…", $"{bytes.Length}B sha256 {actual}…");
    }

    // ───────────────────────────── gRPC ─────────────────────────────

    private static IEnumerable<Scenario> Grpc() =>
    [
        S("grpc-unary", "gRPC: 단항 호출 (h2c 루프백)", "grpc", GrpcUnaryAsync),
        S("grpc-bearer-metadata", "gRPC: Bearer 토큰이 metadata로 전달", "grpc", GrpcBearerAsync),
        S("grpc-server-streaming", "gRPC: 서버 스트리밍 5건", "grpc", GrpcStreamingAsync),
        S("grpc-deadline", "gRPC: 1초 걸리는 호출에 deadline 100ms → DeadlineExceeded", "grpc", GrpcDeadlineAsync),
        S("grpc-retry-recovers", "gRPC: Unavailable 두 번 → 재시도 정책으로 3번째 성공", "grpc", ct => GrpcRetryAsync(withPolicy: true, failures: 2, ct)),
        S("grpc-no-policy-no-retry", "gRPC: 재시도 정책 없으면 Unavailable 즉시 실패", "grpc", ct => GrpcRetryAsync(withPolicy: false, failures: 1, ct)),
    ];

    private static (GrpcChannelFactory Factory, SimGreeter.SimGreeterClient Client, IDisposable Channel) NewGrpc(LoopbackHost host, bool retryPolicy = false)
    {
        var factory = new GrpcChannelFactory(new GrpcChannelOptions
        {
            DefaultDeadline = TimeSpan.FromSeconds(5),
            ServiceConfig = retryPolicy
                ? GrpcRetryPolicy.CreateDefaultServiceConfig(maxAttempts: 3, initialBackoff: TimeSpan.FromMilliseconds(10), maxBackoff: TimeSpan.FromMilliseconds(50))
                : null,
        });
        var channel = factory.CreateChannel(host.GrpcAddress);
        return (factory, new SimGreeter.SimGreeterClient(channel), channel);
    }

    private static async Task<(bool, string, string)> GrpcUnaryAsync(CancellationToken ct)
    {
        await using var host = await LoopbackHost.StartAsync();
        var (factory, client, channel) = NewGrpc(host);
        using (channel)
        {
            var reply = await client.SayHelloAsync(new HelloRequest { Name = "키오스크" }, factory.CreateCallOptions(ct));
            return (reply.Message == "Hello 키오스크", "Hello 키오스크", reply.Message);
        }
    }

    private static async Task<(bool, string, string)> GrpcBearerAsync(CancellationToken ct)
    {
        await using var host = await LoopbackHost.StartAsync();
        var (factory, client, channel) = NewGrpc(host);
        using (channel)
        {
            factory.SetBearerToken("grpc-token");
            var reply = await client.SayHelloAsync(new HelloRequest { Name = "whoami" }, factory.CreateCallOptions(ct));
            return (reply.Message == "Bearer grpc-token", "Bearer grpc-token", reply.Message);
        }
    }

    private static async Task<(bool, string, string)> GrpcStreamingAsync(CancellationToken ct)
    {
        await using var host = await LoopbackHost.StartAsync();
        var (factory, client, channel) = NewGrpc(host);
        using (channel)
        {
            using var call = client.SayHellos(new HelloRequest { Name = "stream", Count = 5 }, factory.CreateCallOptions(ct));
            var received = new List<int>();
            while (await call.ResponseStream.MoveNext(ct))
            {
                received.Add(call.ResponseStream.Current.Attempt);
            }

            var actual = string.Join(",", received);
            return (actual == "1,2,3,4,5", "1,2,3,4,5", actual);
        }
    }

    private static async Task<(bool, string, string)> GrpcDeadlineAsync(CancellationToken ct)
    {
        await using var host = await LoopbackHost.StartAsync();
        var (factory, client, channel) = NewGrpc(host);
        using (channel)
        {
            try
            {
                await client.SayHelloAsync(new HelloRequest { Name = "slow:1000" }, factory.CreateCallOptions(ct, deadline: TimeSpan.FromMilliseconds(100)));
                return (false, nameof(StatusCode.DeadlineExceeded), "응답 받음");
            }
            catch (RpcException ex)
            {
                return (ex.StatusCode == StatusCode.DeadlineExceeded, nameof(StatusCode.DeadlineExceeded), ex.StatusCode.ToString());
            }
        }
    }

    private static async Task<(bool, string, string)> GrpcRetryAsync(bool withPolicy, int failures, CancellationToken ct)
    {
        await using var host = await LoopbackHost.StartAsync();
        var (factory, client, channel) = NewGrpc(host, withPolicy);
        using (channel)
        {
            var key = Guid.NewGuid().ToString("N");
            string outcome;
            try
            {
                var reply = await client.SayHelloAsync(new HelloRequest { Name = $"flaky:{key}:{failures}" }, factory.CreateCallOptions(ct));
                outcome = $"성공(attempt {reply.Attempt})";
            }
            catch (RpcException ex)
            {
                outcome = $"실패({ex.StatusCode})";
            }

            var actual = $"{outcome}, 서버 호출 {host.Hits.Get(key)}회";
            var expected = withPolicy ? "성공(attempt 3), 서버 호출 3회" : "실패(Unavailable), 서버 호출 1회";
            return (actual == expected, expected, actual);
        }
    }
}
