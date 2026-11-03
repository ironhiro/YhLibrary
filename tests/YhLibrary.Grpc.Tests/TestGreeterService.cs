using Grpc.Core;
using YhLibrary.Grpc.Tests.Protos;

namespace YhLibrary.Grpc.Tests;

internal sealed class TestGreeterService : Greeter.GreeterBase
{
    public override Task<HelloReply> SayHello(HelloRequest request, ServerCallContext context)
    {
        var auth = context.RequestHeaders.GetValue("authorization");
        var apiKey = context.RequestHeaders.GetValue("x-api-key");
        var prefix = !string.IsNullOrEmpty(auth)
            ? $"[auth={auth}] "
            : !string.IsNullOrEmpty(apiKey)
                ? $"[apikey={apiKey}] "
                : string.Empty;
        return Task.FromResult(new HelloReply { Message = $"{prefix}Hello, {request.Name}" });
    }

    public override async Task SayHellos(HelloRequest request, IServerStreamWriter<HelloReply> responseStream, ServerCallContext context)
    {
        for (var i = 1; i <= 3; i++)
        {
            await responseStream.WriteAsync(new HelloReply { Message = $"#{i} Hello, {request.Name}" });
        }
    }
}
