using Grpc.Core;

namespace YhLibrary.Grpc.Tests;

[TestClass]
public sealed class GrpcRetryPolicyTests
{
    [TestMethod]
    public void CreateDefaultServiceConfig_HasRetryPolicy()
    {
        var config = GrpcRetryPolicy.CreateDefaultServiceConfig();

        Assert.HasCount(1, config.MethodConfigs);
        var policy = config.MethodConfigs[0].RetryPolicy;
        Assert.IsNotNull(policy);
        Assert.AreEqual(3, policy!.MaxAttempts);
        CollectionAssert.Contains(policy.RetryableStatusCodes.ToList(), StatusCode.Unavailable);
        CollectionAssert.Contains(policy.RetryableStatusCodes.ToList(), StatusCode.DeadlineExceeded);
    }

    [TestMethod]
    public void CreateDefaultServiceConfig_OverridesAreRespected()
    {
        var config = GrpcRetryPolicy.CreateDefaultServiceConfig(
            maxAttempts: 7,
            initialBackoff: TimeSpan.FromMilliseconds(50),
            maxBackoff: TimeSpan.FromSeconds(2),
            backoffMultiplier: 1.5);

        var policy = config.MethodConfigs[0].RetryPolicy;
        Assert.IsNotNull(policy);
        Assert.AreEqual(7, policy!.MaxAttempts);
        Assert.AreEqual(TimeSpan.FromMilliseconds(50), policy.InitialBackoff);
        Assert.AreEqual(TimeSpan.FromSeconds(2), policy.MaxBackoff);
        Assert.AreEqual(1.5, policy.BackoffMultiplier);
    }
}
