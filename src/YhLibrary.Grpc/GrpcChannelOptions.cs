using Grpc.Net.Client.Configuration;
using Microsoft.Extensions.Logging;

namespace YhLibrary.Grpc;

public sealed class GrpcChannelOptions
{
    public TimeSpan? DefaultDeadline { get; init; }

    public int? MaxReceiveMessageSize { get; init; } = 4 * 1024 * 1024;

    public int? MaxSendMessageSize { get; init; }

    public bool UseCompression { get; init; }

    public HttpMessageHandler? HttpHandler { get; init; }

    public ILoggerFactory? LoggerFactory { get; init; }

    public ServiceConfig? ServiceConfig { get; init; }
}
