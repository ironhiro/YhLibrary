using System.Net;

namespace YhLibrary.Http;

public sealed class RetryHandler : DelegatingHandler
{
    private static readonly HashSet<HttpStatusCode> RetryableStatuses =
    [
        HttpStatusCode.RequestTimeout,        // 408
        HttpStatusCode.TooManyRequests,       // 429
        HttpStatusCode.InternalServerError,   // 500
        HttpStatusCode.BadGateway,            // 502
        HttpStatusCode.ServiceUnavailable,    // 503
        HttpStatusCode.GatewayTimeout,        // 504
    ];

    private readonly RetryOptions _options;

    public RetryHandler(RetryOptions options)
    {
        _options = options;
    }

    public RetryHandler(RetryOptions options, HttpMessageHandler innerHandler) : base(innerHandler)
    {
        _options = options;
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (!ShouldRetry(request))
        {
            return await base.SendAsync(request, cancellationToken);
        }

        Exception? lastException = null;
        for (var attempt = 1; attempt <= _options.MaxAttempts; attempt++)
        {
            HttpResponseMessage? response = null;
            try
            {
                response = await base.SendAsync(request, cancellationToken);
                if (!RetryableStatuses.Contains(response.StatusCode) || attempt == _options.MaxAttempts)
                {
                    return response;
                }
                response.Dispose();
                lastException = null;
            }
            catch (HttpRequestException ex) when (attempt < _options.MaxAttempts)
            {
                response?.Dispose();
                lastException = ex;
            }

            await Task.Delay(GetDelay(attempt), cancellationToken);
        }

        throw lastException ?? new InvalidOperationException("retry loop terminated unexpectedly");
    }

    private bool ShouldRetry(HttpRequestMessage request)
    {
        if (_options.RetryNonIdempotent) return true;
        var method = request.Method;
        return method == HttpMethod.Get
            || method == HttpMethod.Head
            || method == HttpMethod.Options
            || method == HttpMethod.Put
            || method == HttpMethod.Delete;
    }

    private TimeSpan GetDelay(int attempt) =>
        TimeSpan.FromMilliseconds(_options.BaseDelay.TotalMilliseconds * Math.Pow(2, attempt - 1));
}
