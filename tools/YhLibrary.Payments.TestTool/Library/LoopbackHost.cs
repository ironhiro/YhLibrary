using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using Grpc.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using YhLibrary.Payments.TestTool.Protos;

namespace YhLibrary.Payments.TestTool.Library;

/// <summary>호출 횟수 카운터. 재시도 시나리오에서 서버가 실제로 몇 번 불렸는지 확인한다.</summary>
public sealed class HitCounter
{
    private readonly ConcurrentDictionary<string, int> _hits = new();

    public int Hit(string key) => _hits.AddOrUpdate(key, 1, (_, n) => n + 1);

    public int Get(string key) => _hits.GetValueOrDefault(key);
}

/// <summary>
/// HTTP/1.1 + gRPC(h2c) 를 루프백에 띄우는 가상 서버. 실제 소켓을 쓰므로 ApiClient / GrpcChannelFactory 를 그대로 검증할 수 있다.
/// </summary>
public sealed class LoopbackHost : IAsyncDisposable
{
    private readonly WebApplication _app;

    private LoopbackHost(WebApplication app, string httpAddress, string grpcAddress, HitCounter hits)
    {
        _app = app;
        HttpAddress = httpAddress;
        GrpcAddress = grpcAddress;
        Hits = hits;
    }

    public string HttpAddress { get; }

    public string GrpcAddress { get; }

    public HitCounter Hits { get; }

    /// <summary>size 바이트짜리 결정적 데이터 (/blob 응답과 같은 내용).</summary>
    public static byte[] Blob(int size)
    {
        var data = new byte[size];
        for (var i = 0; i < size; i++) data[i] = (byte)((i * 31) ^ (i >> 8));
        return data;
    }

    public static async Task<LoopbackHost> StartAsync()
    {
        var hits = new HitCounter();
        var httpPort = FreePort();
        var grpcPort = FreePort();

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ApplicationName = typeof(LoopbackHost).Assembly.GetName().Name });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Listen(IPAddress.Loopback, httpPort, lo => lo.Protocols = HttpProtocols.Http1);
            options.Listen(IPAddress.Loopback, grpcPort, lo => lo.Protocols = HttpProtocols.Http2);
        });
        builder.Services.AddGrpc();
        builder.Services.AddSingleton(hits);

        var app = builder.Build();

        // 받은 바이트를 Content-Type 그대로 돌려준다 (직렬화 왕복 검증).
        app.MapPost("/echo", async (HttpRequest req) =>
        {
            using var ms = new MemoryStream();
            await req.Body.CopyToAsync(ms);
            return Results.Bytes(ms.ToArray(), req.ContentType ?? "application/octet-stream");
        });

        // key 별로 failures 번째 호출까지 503, 그 다음부터 200 {attempt}.
        app.MapMethods("/flaky/{key}/{failures:int}", ["GET", "POST"], (string key, int failures) =>
        {
            var n = hits.Hit(key);
            return n <= failures ? Results.StatusCode(StatusCodes.Status503ServiceUnavailable) : Results.Json(new { attempt = n });
        });

        app.MapGet("/whoami", (HttpRequest req) => Results.Json(new
        {
            authorization = req.Headers.Authorization.ToString(),
            apiKey = req.Headers["X-Api-Key"].ToString(),
            accept = req.Headers.Accept.ToString(),
        }));

        app.MapPost("/upload", async (HttpRequest req) =>
        {
            var form = await req.ReadFormAsync();
            return Results.Json(new
            {
                fields = form.Keys.ToDictionary(k => k, k => form[k].ToString()),
                files = form.Files.Select(f => new { name = f.Name, fileName = f.FileName, length = f.Length, contentType = f.ContentType }).ToList(),
            });
        });

        app.MapGet("/blob/{size:int}", (int size) => Results.Bytes(Blob(size), "application/octet-stream"));

        app.MapGrpcService<SimGreeterService>();

        await app.StartAsync();
        return new LoopbackHost(app, $"http://127.0.0.1:{httpPort}", $"http://127.0.0.1:{grpcPort}", hits);
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    private static int FreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }
}

/// <summary>sim_greeter.proto 구현. name 값으로 동작을 고른다 (proto 주석 참고).</summary>
public sealed class SimGreeterService(HitCounter hits) : SimGreeter.SimGreeterBase
{
    public override async Task<HelloReply> SayHello(HelloRequest request, ServerCallContext context)
    {
        var name = request.Name;
        if (name == "whoami")
        {
            return new HelloReply { Message = context.RequestHeaders.GetValue("authorization") ?? "" };
        }

        if (name.StartsWith("slow:", StringComparison.Ordinal))
        {
            await Task.Delay(int.Parse(name[5..]), context.CancellationToken);
            return new HelloReply { Message = "late" };
        }

        if (name.StartsWith("flaky:", StringComparison.Ordinal))
        {
            var parts = name.Split(':');
            var n = hits.Hit(parts[1]);
            if (n <= int.Parse(parts[2]))
            {
                throw new RpcException(new Status(StatusCode.Unavailable, $"attempt {n}"));
            }

            return new HelloReply { Message = "ok", Attempt = n };
        }

        return new HelloReply { Message = $"Hello {name}" };
    }

    public override async Task SayHellos(HelloRequest request, IServerStreamWriter<HelloReply> responseStream, ServerCallContext context)
    {
        for (var i = 1; i <= request.Count; i++)
        {
            await responseStream.WriteAsync(new HelloReply { Message = $"#{i} {request.Name}", Attempt = i }, context.CancellationToken);
        }
    }
}
