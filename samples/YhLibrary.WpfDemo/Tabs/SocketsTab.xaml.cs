using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Serilog;
using YhLibrary.Framing;
using YhLibrary.Sockets;

namespace YhLibrary.WpfDemo.Tabs;

public partial class SocketsTab : UserControl
{
    private static readonly ILogger Logger = Log.ForContext<SocketsTab>();

    private TcpFramedServer? _server;
    private CancellationTokenSource? _serverCts;
    private TcpFramedClient? _serverConnection;
    private TcpFramedClient? _client;

    private UdpDatagramClient? _udpListener;
    private CancellationTokenSource? _udpCts;

    private static IFrameCodec NewCodec() => new LengthPrefixedFrameCodec(prefixLength: 2, bigEndian: true);

    public SocketsTab()
    {
        InitializeComponent();
    }

    private async void OnServerToggleClick(object sender, RoutedEventArgs e)
    {
        if (_server is null)
        {
            try
            {
                var port = int.Parse(ServerPortBox.Text);
                _server = new TcpFramedServer(new IPEndPoint(IPAddress.Loopback, port), NewCodec());
                _server.Start();
                _serverCts = new CancellationTokenSource();
                ServerToggleButton.Content = "Stop server";
                ServerStatusLabel.Text = $"Listening on 127.0.0.1:{_server.LocalEndPoint.Port}";
                AppendTcpLog($"[server] listening on {_server.LocalEndPoint}");
                _ = AcceptLoopAsync(_serverCts.Token);
            }
            catch (Exception ex)
            {
                ServerStatusLabel.Text = ex.Message;
                _server?.Dispose();
                _server = null;
            }
            return;
        }

        try
        {
            _serverCts?.Cancel();
            _serverConnection?.Dispose();
            _serverConnection = null;
            _server.Dispose();
        }
        finally
        {
            _server = null;
            _serverCts = null;
            ServerToggleButton.Content = "Start server";
            ServerStatusLabel.Text = "Stopped";
            AppendTcpLog("[server] stopped");
        }

        await Task.CompletedTask;
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var conn = await _server!.AcceptAsync(ct);
                _serverConnection = conn;
                AppendTcpLog($"[server] accepted client");
                _ = ReadLoopAsync(conn, "server", ct);
            }
        }
        catch (OperationCanceledException)
        {
            // expected on stop
        }
        catch (Exception ex)
        {
            AppendTcpLog($"[server] accept loop ended: {ex.Message}");
        }
    }

    private async Task ReadLoopAsync(TcpFramedClient conn, string label, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var bytes = await conn.ReceiveFrameAsync(ct);
                AppendTcpLog($"[{label} ← peer] {Encoding.UTF8.GetString(bytes)}");
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or EndOfStreamException)
        {
            AppendTcpLog($"[{label}] connection closed");
        }
        catch (Exception ex)
        {
            AppendTcpLog($"[{label}] read loop error: {ex.Message}");
        }
    }

    private async void OnClientConnectClick(object sender, RoutedEventArgs e)
    {
        try
        {
            _client?.Dispose();
            _client = new TcpFramedClient(NewCodec());
            await _client.ConnectAsync(ClientHostBox.Text.Trim(), int.Parse(ClientPortBox.Text));
            AppendTcpLog($"[client] connected to {ClientHostBox.Text}:{ClientPortBox.Text}");
            _ = ReadLoopAsync(_client, "client", CancellationToken.None);
        }
        catch (Exception ex)
        {
            AppendTcpLog($"[client] connect failed: {ex.Message}");
        }
    }

    private async void OnTcpSendClick(object sender, RoutedEventArgs e)
    {
        if (_client is null)
        {
            AppendTcpLog("[client] not connected");
            return;
        }
        try
        {
            var bytes = Encoding.UTF8.GetBytes(TcpSendBox.Text);
            await _client.SendFrameAsync(bytes);
            AppendTcpLog($"[client → peer] {TcpSendBox.Text}");
        }
        catch (Exception ex)
        {
            AppendTcpLog($"[client] send failed: {ex.Message}");
        }
    }

    private void AppendTcpLog(string message)
    {
        Logger.Information("TCP {Message}", message);
        Dispatcher.Invoke(() => TcpLogBox.AppendText($"{DateTime.Now:HH:mm:ss.fff}  {message}\n"));
    }

    private void OnUdpListenClick(object sender, RoutedEventArgs e)
    {
        if (_udpListener is null)
        {
            try
            {
                var port = int.Parse(UdpLocalPortBox.Text);
                _udpListener = new UdpDatagramClient(port);
                _udpCts = new CancellationTokenSource();
                UdpListenButton.Content = "Stop listener";
                UdpListenStatusLabel.Text = $"Listening on UDP {_udpListener.LocalEndPoint}";
                AppendUdpLog($"[listener] up on {_udpListener.LocalEndPoint}");
                _ = UdpReceiveLoopAsync(_udpCts.Token);
            }
            catch (Exception ex)
            {
                UdpListenStatusLabel.Text = ex.Message;
            }
        }
        else
        {
            _udpCts?.Cancel();
            _udpListener.Dispose();
            _udpListener = null;
            _udpCts = null;
            UdpListenButton.Content = "Start listener";
            UdpListenStatusLabel.Text = "Stopped";
            AppendUdpLog("[listener] stopped");
        }
    }

    private async Task UdpReceiveLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var result = await _udpListener!.ReceiveAsync(ct);
                AppendUdpLog($"[listener ← {result.RemoteEndPoint}] {Encoding.UTF8.GetString(result.Buffer)}");
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            AppendUdpLog($"[listener] receive loop error: {ex.Message}");
        }
    }

    private async void OnUdpSendClick(object sender, RoutedEventArgs e)
    {
        try
        {
            using var sender2 = new UdpDatagramClient();
            var endpoint = new IPEndPoint(IPAddress.Parse(UdpDstHostBox.Text.Trim()), int.Parse(UdpDstPortBox.Text));
            var bytes = Encoding.UTF8.GetBytes(UdpSendBox.Text);
            await sender2.SendAsync(bytes, endpoint);
            AppendUdpLog($"[sender → {endpoint}] {UdpSendBox.Text}");
        }
        catch (Exception ex)
        {
            AppendUdpLog($"[sender] failed: {ex.Message}");
        }
    }

    private void AppendUdpLog(string message)
    {
        Logger.Information("UDP {Message}", message);
        Dispatcher.Invoke(() => UdpLogBox.AppendText($"{DateTime.Now:HH:mm:ss.fff}  {message}\n"));
    }
}
