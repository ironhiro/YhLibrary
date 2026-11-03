using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace YhLibrary.Grpc.Tests;

internal sealed class InProcessGrpcServer : IAsyncDisposable
{
    private readonly WebApplication _app;

    public string Address { get; }

    private InProcessGrpcServer(WebApplication app, string address)
    {
        _app = app;
        Address = address;
    }

    public static async Task<InProcessGrpcServer> StartAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Listen(IPAddress.Loopback, 0, lo => lo.Protocols = HttpProtocols.Http2);
        });
        builder.Services.AddGrpc();

        var app = builder.Build();
        app.MapGrpcService<TestGreeterService>();

        await app.StartAsync();

        var address = app.Urls.FirstOrDefault()
            ?? throw new InvalidOperationException("kestrel did not bind to any address");
        return new InProcessGrpcServer(app, address);
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
