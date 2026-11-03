using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Grpc.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using YhLibrary.Grpc;
using YhLibrary.WpfDemo.Protos;

namespace YhLibrary.WpfDemo.Tabs;

public partial class GrpcTab : UserControl
{
    private static readonly Serilog.ILogger Logger = Log.ForContext<GrpcTab>();
    private WebApplication? _server;
    private string? _serverAddress;

    public GrpcTab()
    {
        InitializeComponent();
    }

    private async void OnStartServer(object sender, RoutedEventArgs e)
    {
        if (_server is not null)
        {
            AppendLog("server already running");
            return;
        }

        try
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
            app.MapGrpcService<DemoGreeterService>();
            await app.StartAsync();

            _server = app;
            _serverAddress = app.Urls.First();
            ServerStatus.Text = $"server: {_serverAddress}";
            StopBtn.IsEnabled = true;
            AppendLog($"started gRPC server at {_serverAddress}");
            Logger.Information("gRPC demo server started at {Address}", _serverAddress);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "failed to start gRPC demo server");
            AppendLog($"start failed: {ex.Message}");
        }
    }

    private async void OnStopServer(object sender, RoutedEventArgs e)
    {
        if (_server is null) return;
        try
        {
            await _server.StopAsync();
            await _server.DisposeAsync();
        }
        finally
        {
            _server = null;
            _serverAddress = null;
            ServerStatus.Text = "server: stopped";
            StopBtn.IsEnabled = false;
            AppendLog("server stopped");
        }
    }

    private async void OnUnaryClick(object sender, RoutedEventArgs e)
    {
        if (_serverAddress is null)
        {
            AppendLog("start the server first");
            return;
        }

        try
        {
            var factory = BuildFactory();
            using var channel = factory.CreateChannel(_serverAddress);
            var client = new Greeter.GreeterClient(channel);

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var reply = await client.SayHelloAsync(
                new HelloRequest { Name = NameBox.Text },
                factory.CreateCallOptions(cts.Token));

            AppendLog($"unary <- {reply.Message}");
            StatusLabel.Text = "unary OK";
        }
        catch (RpcException rex)
        {
            Logger.Warning(rex, "gRPC unary call failed");
            AppendLog($"unary FAIL ({rex.StatusCode}): {rex.Status.Detail}");
            StatusLabel.Text = $"Error: {rex.StatusCode}";
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "gRPC unary call errored");
            AppendLog($"unary EX: {ex.Message}");
            StatusLabel.Text = $"Error: {ex.GetType().Name}";
        }
    }

    private async void OnStreamingClick(object sender, RoutedEventArgs e)
    {
        if (_serverAddress is null)
        {
            AppendLog("start the server first");
            return;
        }

        try
        {
            var factory = BuildFactory();
            using var channel = factory.CreateChannel(_serverAddress);
            var client = new Greeter.GreeterClient(channel);

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            using var call = client.SayHellos(
                new HelloRequest { Name = NameBox.Text },
                factory.CreateCallOptions(cts.Token));

            await foreach (var reply in call.ResponseStream.ReadAllAsync(cts.Token))
            {
                AppendLog($"stream <- {reply.Message}");
            }
            StatusLabel.Text = "streaming OK";
        }
        catch (RpcException rex)
        {
            Logger.Warning(rex, "gRPC streaming failed");
            AppendLog($"stream FAIL ({rex.StatusCode}): {rex.Status.Detail}");
            StatusLabel.Text = $"Error: {rex.StatusCode}";
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "gRPC streaming errored");
            AppendLog($"stream EX: {ex.Message}");
            StatusLabel.Text = $"Error: {ex.GetType().Name}";
        }
    }

    private void OnClearClick(object sender, RoutedEventArgs e)
    {
        OutputBox.Text = string.Empty;
    }

    private GrpcChannelFactory BuildFactory()
    {
        var factory = new GrpcChannelFactory();
        if (!string.IsNullOrWhiteSpace(TokenBox.Text))
        {
            factory.SetBearerToken(TokenBox.Text.Trim());
        }
        return factory;
    }

    private void AppendLog(string line)
    {
        OutputBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {line}{Environment.NewLine}");
        OutputBox.ScrollToEnd();
    }

    private sealed class DemoGreeterService : Greeter.GreeterBase
    {
        public override Task<HelloReply> SayHello(HelloRequest request, ServerCallContext context)
        {
            var auth = context.RequestHeaders.GetValue("authorization");
            var prefix = string.IsNullOrEmpty(auth) ? string.Empty : $"[auth={auth}] ";
            return Task.FromResult(new HelloReply { Message = $"{prefix}Hello, {request.Name}" });
        }

        public override async Task SayHellos(HelloRequest request, IServerStreamWriter<HelloReply> responseStream, ServerCallContext context)
        {
            for (var i = 1; i <= 5; i++)
            {
                await responseStream.WriteAsync(new HelloReply { Message = $"#{i} Hello, {request.Name}" });
                await Task.Delay(150, context.CancellationToken);
            }
        }
    }
}
