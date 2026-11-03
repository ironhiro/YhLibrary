namespace YhLibrary.Shared;

public static class RetryDefaults
{
    public const int MaxAttempts = 3;

    public const double BackoffMultiplier = 2.0;

    public static readonly TimeSpan InitialBackoff = TimeSpan.FromMilliseconds(200);

    public static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(5);
}
