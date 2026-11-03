using Grpc.Core;
using YhLibrary.Grpc.Tests.Protos;

namespace YhLibrary.Grpc.Tests;

[TestClass]
public sealed class GrpcStreamingTests
{
    [TestMethod]
    public async Task ServerStreaming_ReceivesAllResponses()
    {
        await using var server = await InProcessGrpcServer.StartAsync();
        var factory = new GrpcChannelFactory();
        using var channel = factory.CreateChannel(server.Address);

        var client = new Greeter.GreeterClient(channel);
        using var call = client.SayHellos(new HelloRequest { Name = "Bob" }, factory.CreateCallOptions());

        var messages = new List<string>();
        await foreach (var reply in call.ResponseStream.ReadAllAsync())
        {
            messages.Add(reply.Message);
        }

        Assert.HasCount(3, messages);
        Assert.AreEqual("#1 Hello, Bob", messages[0]);
        Assert.AreEqual("#2 Hello, Bob", messages[1]);
        Assert.AreEqual("#3 Hello, Bob", messages[2]);
    }
}
