using Grpc.Core;
using Grpc.Net.Client.Configuration;

namespace YhLibrary.Grpc.Tests;

[TestClass]
public sealed class GrpcChannelOptionsDefaultTests
{
    [TestMethod]
    public void Defaults_MatchExpected()
    {
        var options = new GrpcChannelOptions();

        Assert.IsNull(options.DefaultDeadline);
        Assert.AreEqual(4 * 1024 * 1024, options.MaxReceiveMessageSize);
        Assert.IsNull(options.MaxSendMessageSize);
        Assert.IsFalse(options.UseCompression);
        Assert.IsNull(options.HttpHandler);
        Assert.IsNull(options.LoggerFactory);
        Assert.IsNull(options.ServiceConfig);
    }

    [TestMethod]
    public void InitProperties_RoundTrip()
    {
        var options = new GrpcChannelOptions
        {
            DefaultDeadline = TimeSpan.FromSeconds(10),
            MaxReceiveMessageSize = 1024,
            MaxSendMessageSize = 2048,
            UseCompression = true,
        };

        Assert.AreEqual(TimeSpan.FromSeconds(10), options.DefaultDeadline);
        Assert.AreEqual(1024, options.MaxReceiveMessageSize);
        Assert.AreEqual(2048, options.MaxSendMessageSize);
        Assert.IsTrue(options.UseCompression);
    }
}

[TestClass]
public sealed class GrpcChannelFactoryAuthGapTests
{
    [TestMethod]
    public void CreateCallOptions_PropagatesCancellationToken()
    {
        var factory = new GrpcChannelFactory();
        using var cts = new CancellationTokenSource();

        var options = factory.CreateCallOptions(cancellationToken: cts.Token);

        Assert.AreEqual(cts.Token, options.CancellationToken);
    }

    [TestMethod]
    public void CreateCallOptions_DefaultDeadline_AppliedFromOptions()
    {
        var factory = new GrpcChannelFactory(new GrpcChannelOptions { DefaultDeadline = TimeSpan.FromSeconds(3) });

        var options = factory.CreateCallOptions();

        Assert.IsNotNull(options.Deadline);
        var remaining = options.Deadline!.Value - DateTime.UtcNow;
        Assert.IsTrue(remaining <= TimeSpan.FromSeconds(3));
        Assert.IsTrue(remaining > TimeSpan.FromSeconds(2));
    }

    [TestMethod]
    public void SetBearerToken_OverwritesPreviousToken()
    {
        var factory = new GrpcChannelFactory();
        factory.SetBearerToken("old");
        factory.SetBearerToken("new");

        var options = factory.CreateCallOptions();

        Assert.IsNotNull(options.Headers);
        var auth = options.Headers!.GetValue("authorization");
        Assert.AreEqual("Bearer new", auth);
    }

    [TestMethod]
    public void SetApiKey_IsCaseInsensitive_CollapsesToOne()
    {
        var factory = new GrpcChannelFactory();
        factory.SetApiKey("X-Api-Key", "v1");
        factory.SetApiKey("x-api-key", "v2");

        var options = factory.CreateCallOptions();

        Assert.IsNotNull(options.Headers);
        var matches = options.Headers!.Where(e =>
            string.Equals(e.Key, "x-api-key", StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.HasCount(1, matches);
        Assert.AreEqual("v2", matches[0].Value);
    }

    [TestMethod]
    public void SetApiKey_MultipleDistinctHeaders_AllPresent()
    {
        var factory = new GrpcChannelFactory();
        factory.SetApiKey("X-Api-Key", "k1");
        factory.SetApiKey("X-Tenant", "t1");

        var options = factory.CreateCallOptions();

        Assert.IsNotNull(options.Headers);
        Assert.AreEqual("k1", options.Headers!.GetValue("x-api-key"));
        Assert.AreEqual("t1", options.Headers.GetValue("x-tenant"));
    }

    [TestMethod]
    public void ClearAuthorization_RemovesAuthorizationOnly_KeepsCustomKeys()
    {
        var factory = new GrpcChannelFactory();
        factory.SetBearerToken("token");
        factory.SetApiKey("X-Trace", "t1");
        factory.ClearAuthorization();

        var options = factory.CreateCallOptions();

        Assert.IsNotNull(options.Headers);
        Assert.IsNull(options.Headers!.GetValue("authorization"));
        Assert.AreEqual("t1", options.Headers.GetValue("x-trace"));
    }

    [TestMethod]
    public void ClearAuthorization_OnEmptyFactory_DoesNotThrow()
    {
        var factory = new GrpcChannelFactory();
        factory.ClearAuthorization();
    }
}

[TestClass]
public sealed class GrpcRetryPolicyGapTests
{
    [TestMethod]
    public void Defaults_PolicyMatchesRetryDefaults()
    {
        var policy = GrpcRetryPolicy.CreateDefaultServiceConfig().MethodConfigs[0].RetryPolicy!;

        Assert.AreEqual(TimeSpan.FromMilliseconds(200), policy.InitialBackoff);
        Assert.AreEqual(TimeSpan.FromSeconds(5), policy.MaxBackoff);
        Assert.AreEqual(2.0, policy.BackoffMultiplier);
    }

    [TestMethod]
    public void Defaults_RetryableStatusCodes_IncludeResourceExhausted()
    {
        var policy = GrpcRetryPolicy.CreateDefaultServiceConfig().MethodConfigs[0].RetryPolicy!;
        CollectionAssert.Contains(policy.RetryableStatusCodes.ToList(), StatusCode.ResourceExhausted);
    }

    [TestMethod]
    public void Defaults_RetryableStatusCodes_ExactSet()
    {
        var policy = GrpcRetryPolicy.CreateDefaultServiceConfig().MethodConfigs[0].RetryPolicy!;
        var codes = policy.RetryableStatusCodes.ToHashSet();

        Assert.HasCount(3, codes);
        Assert.Contains(StatusCode.Unavailable, codes);
        Assert.Contains(StatusCode.DeadlineExceeded, codes);
        Assert.Contains(StatusCode.ResourceExhausted, codes);
    }

    [TestMethod]
    public void Defaults_TargetsMethodNameDefault()
    {
        var methodConfig = GrpcRetryPolicy.CreateDefaultServiceConfig().MethodConfigs[0];

        Assert.HasCount(1, methodConfig.Names);
        Assert.AreSame(MethodName.Default, methodConfig.Names[0]);
    }

    [TestMethod]
    public void Override_PartialOnly_KeepsOtherDefaults()
    {
        var policy = GrpcRetryPolicy
            .CreateDefaultServiceConfig(maxAttempts: 5)
            .MethodConfigs[0].RetryPolicy!;

        Assert.AreEqual(5, policy.MaxAttempts);
        Assert.AreEqual(TimeSpan.FromMilliseconds(200), policy.InitialBackoff);
        Assert.AreEqual(2.0, policy.BackoffMultiplier);
    }

    [TestMethod]
    public void ServiceConfig_AttachableToGrpcChannelOptions()
    {
        var serviceConfig = GrpcRetryPolicy.CreateDefaultServiceConfig();
        var options = new GrpcChannelOptions { ServiceConfig = serviceConfig };

        Assert.AreSame(serviceConfig, options.ServiceConfig);
    }
}
