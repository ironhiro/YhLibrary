using Grpc.Core;
using YhLibrary.Grpc.Tests.Protos;

namespace YhLibrary.Grpc.Tests;

[TestClass]
public sealed class GrpcChannelFactoryTests
{
    [TestMethod]
    public void CreateDefaultOptions_ReturnsNonNullDefaults()
    {
        var options = GrpcChannelFactory.CreateDefaultOptions();

        Assert.AreEqual(TimeSpan.FromSeconds(30), options.DefaultDeadline);
        Assert.AreEqual(4 * 1024 * 1024, options.MaxReceiveMessageSize);
        Assert.IsFalse(options.UseCompression);
    }

    [TestMethod]
    public async Task CreateChannel_WithDefaults_ConnectsAndCallsServer()
    {
        await using var server = await InProcessGrpcServer.StartAsync();
        var factory = new GrpcChannelFactory();
        using var channel = factory.CreateChannel(server.Address);

        var client = new Greeter.GreeterClient(channel);
        var reply = await client.SayHelloAsync(new HelloRequest { Name = "World" }, factory.CreateCallOptions());

        Assert.AreEqual("Hello, World", reply.Message);
    }

    [TestMethod]
    public async Task SetBearerToken_PropagatesAuthorizationMetadata()
    {
        await using var server = await InProcessGrpcServer.StartAsync();
        var factory = new GrpcChannelFactory();
        factory.SetBearerToken("token-xyz");

        using var channel = factory.CreateChannel(server.Address);
        var client = new Greeter.GreeterClient(channel);
        var reply = await client.SayHelloAsync(new HelloRequest { Name = "Alice" }, factory.CreateCallOptions());

        Assert.AreEqual("[auth=Bearer token-xyz] Hello, Alice", reply.Message);
    }

    [TestMethod]
    public async Task SetApiKey_PropagatesCustomHeader()
    {
        await using var server = await InProcessGrpcServer.StartAsync();
        var factory = new GrpcChannelFactory();
        factory.SetApiKey("X-Api-Key", "secret-1");

        using var channel = factory.CreateChannel(server.Address);
        var client = new Greeter.GreeterClient(channel);
        var reply = await client.SayHelloAsync(new HelloRequest { Name = "Bob" }, factory.CreateCallOptions());

        Assert.AreEqual("[apikey=secret-1] Hello, Bob", reply.Message);
    }

    [TestMethod]
    public async Task ClearAuthorization_RemovesBearerHeader()
    {
        await using var server = await InProcessGrpcServer.StartAsync();
        var factory = new GrpcChannelFactory();
        factory.SetBearerToken("token-xyz");
        factory.ClearAuthorization();

        using var channel = factory.CreateChannel(server.Address);
        var client = new Greeter.GreeterClient(channel);
        var reply = await client.SayHelloAsync(new HelloRequest { Name = "Carol" }, factory.CreateCallOptions());

        Assert.AreEqual("Hello, Carol", reply.Message);
    }

    [TestMethod]
    public async Task CreateCallOptions_DeadlineParameter_OverridesDefault()
    {
        await using var server = await InProcessGrpcServer.StartAsync();
        var factory = new GrpcChannelFactory();
        using var channel = factory.CreateChannel(server.Address);

        var options = factory.CreateCallOptions(deadline: TimeSpan.FromSeconds(5));

        Assert.IsNotNull(options.Deadline);
        var remaining = options.Deadline.Value - DateTime.UtcNow;
        Assert.IsTrue(remaining <= TimeSpan.FromSeconds(5));
        Assert.IsTrue(remaining > TimeSpan.FromSeconds(4));
    }

    [TestMethod]
    public void CreateCallOptions_NoDefaultDeadline_ProducesNoDeadline()
    {
        var factory = new GrpcChannelFactory(new GrpcChannelOptions { DefaultDeadline = null });

        var options = factory.CreateCallOptions();

        Assert.IsNull(options.Deadline);
    }

    [TestMethod]
    public void CreateCallOptions_NoHeaders_ProducesNullMetadata()
    {
        var factory = new GrpcChannelFactory();
        var options = factory.CreateCallOptions();

        Assert.IsNull(options.Headers);
    }
}
