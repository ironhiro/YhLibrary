using Grpc.Core;
using Grpc.Net.Client;
using Grpc.Net.Compression;
using YhLibrary.Shared;
using NetGrpcChannelOptions = Grpc.Net.Client.GrpcChannelOptions;

namespace YhLibrary.Grpc;

public sealed class GrpcChannelFactory
{
    private readonly GrpcChannelOptions _options;
    private readonly Dictionary<string, string> _defaultHeaders = new(StringComparer.OrdinalIgnoreCase);

    public GrpcChannelFactory() : this(CreateDefaultOptions())
    {
    }

    public GrpcChannelFactory(GrpcChannelOptions options)
    {
        _options = options;
    }

    public static GrpcChannelOptions CreateDefaultOptions() => new()
    {
        DefaultDeadline = TimeSpan.FromSeconds(30),
        MaxReceiveMessageSize = 4 * 1024 * 1024,
        UseCompression = false,
    };

    public void SetBearerToken(string token)
    {
        _defaultHeaders[AuthScheme.AuthorizationHeader] = $"{AuthScheme.Bearer} {token}";
    }

    public void SetApiKey(string headerName, string value)
    {
        _defaultHeaders[headerName] = value;
    }

    public void ClearAuthorization()
    {
        _defaultHeaders.Remove(AuthScheme.AuthorizationHeader);
    }

    public GrpcChannel CreateChannel(string address)
    {
        var net = new NetGrpcChannelOptions
        {
            MaxReceiveMessageSize = _options.MaxReceiveMessageSize,
            MaxSendMessageSize = _options.MaxSendMessageSize,
        };

        if (_options.HttpHandler is not null)
        {
            net.HttpHandler = _options.HttpHandler;
            net.DisposeHttpClient = true;
        }

        if (_options.LoggerFactory is not null)
        {
            net.LoggerFactory = _options.LoggerFactory;
        }

        if (_options.ServiceConfig is not null)
        {
            net.ServiceConfig = _options.ServiceConfig;
        }

        if (_options.UseCompression)
        {
            net.CompressionProviders = new List<ICompressionProvider> { new GzipCompressionProvider(System.IO.Compression.CompressionLevel.Fastest) };
        }

        return GrpcChannel.ForAddress(address, net);
    }

    public CallOptions CreateCallOptions(CancellationToken cancellationToken = default, TimeSpan? deadline = null)
    {
        var deadlineToUse = deadline ?? _options.DefaultDeadline;
        Metadata? headers = null;
        if (_defaultHeaders.Count > 0)
        {
            headers = new Metadata();
            foreach (var (key, value) in _defaultHeaders)
            {
                headers.Add(key, value);
            }
        }

        return new CallOptions(
            headers: headers,
            deadline: deadlineToUse.HasValue ? DateTime.UtcNow.Add(deadlineToUse.Value) : null,
            cancellationToken: cancellationToken);
    }
}
