using YhLibrary.Shared;

namespace YhLibrary.Http;

public sealed class RetryOptions
{
    public int MaxAttempts { get; init; } = RetryDefaults.MaxAttempts;

    public TimeSpan BaseDelay { get; init; } = RetryDefaults.InitialBackoff;

    public bool RetryNonIdempotent { get; init; } = false;
}
