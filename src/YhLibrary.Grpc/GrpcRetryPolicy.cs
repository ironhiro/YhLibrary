using Grpc.Core;
using Grpc.Net.Client.Configuration;
using YhLibrary.Shared;

namespace YhLibrary.Grpc;

public static class GrpcRetryPolicy
{
    public static ServiceConfig CreateDefaultServiceConfig(
        int maxAttempts = RetryDefaults.MaxAttempts,
        TimeSpan? initialBackoff = null,
        TimeSpan? maxBackoff = null,
        double backoffMultiplier = RetryDefaults.BackoffMultiplier)
    {
        var policy = new RetryPolicy
        {
            MaxAttempts = maxAttempts,
            InitialBackoff = initialBackoff ?? RetryDefaults.InitialBackoff,
            MaxBackoff = maxBackoff ?? RetryDefaults.MaxBackoff,
            BackoffMultiplier = backoffMultiplier,
            RetryableStatusCodes =
            {
                StatusCode.Unavailable,
                StatusCode.DeadlineExceeded,
                StatusCode.ResourceExhausted,
            },
        };

        var methodConfig = new MethodConfig
        {
            Names = { MethodName.Default },
            RetryPolicy = policy,
        };

        return new ServiceConfig
        {
            MethodConfigs = { methodConfig },
        };
    }
}
