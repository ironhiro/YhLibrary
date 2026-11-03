using System.Net;

namespace YhLibrary.Http.Tests;

[TestClass]
public sealed class RetryHandlerTests
{
    private static readonly RetryOptions FastRetry = new()
    {
        MaxAttempts = 3,
        BaseDelay = TimeSpan.Zero,
    };

    private static (HttpClient client, CountingHandler counter) CreateClient(RetryOptions options)
    {
        var counter = new CountingHandler();
        var retry = new RetryHandler(options, counter);
        var client = new HttpClient(retry) { BaseAddress = new Uri("https://example.com") };
        return (client, counter);
    }

    [TestMethod]
    public async Task RetriesOn503ThenSucceeds()
    {
        var (client, counter) = CreateClient(FastRetry);
        counter.StatusSequence.Enqueue(HttpStatusCode.ServiceUnavailable);
        counter.StatusSequence.Enqueue(HttpStatusCode.ServiceUnavailable);
        counter.FinalStatus = HttpStatusCode.OK;

        var response = await client.GetAsync("/data");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual(3, counter.CallCount);
    }

    [TestMethod]
    public async Task RetriesOn500()
    {
        var (client, counter) = CreateClient(FastRetry);
        counter.StatusSequence.Enqueue(HttpStatusCode.InternalServerError);
        counter.FinalStatus = HttpStatusCode.OK;

        await client.GetAsync("/data");

        Assert.AreEqual(2, counter.CallCount);
    }

    [TestMethod]
    public async Task RetriesOn429()
    {
        var (client, counter) = CreateClient(FastRetry);
        counter.StatusSequence.Enqueue(HttpStatusCode.TooManyRequests);
        counter.FinalStatus = HttpStatusCode.OK;

        await client.GetAsync("/data");

        Assert.AreEqual(2, counter.CallCount);
    }

    [TestMethod]
    public async Task DoesNotRetryOn400()
    {
        var (client, counter) = CreateClient(FastRetry);
        counter.FinalStatus = HttpStatusCode.BadRequest;

        var response = await client.GetAsync("/data");

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.AreEqual(1, counter.CallCount);
    }

    [TestMethod]
    public async Task ReturnsLastResponseAfterMaxAttempts()
    {
        var (client, counter) = CreateClient(FastRetry);
        counter.FinalStatus = HttpStatusCode.ServiceUnavailable;

        var response = await client.GetAsync("/data");

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.AreEqual(3, counter.CallCount);
    }

    [TestMethod]
    public async Task DoesNotRetryPostByDefault()
    {
        var (client, counter) = CreateClient(FastRetry);
        counter.FinalStatus = HttpStatusCode.ServiceUnavailable;

        await client.PostAsync("/data", new StringContent(""));

        Assert.AreEqual(1, counter.CallCount);
    }

    [TestMethod]
    public async Task RetriesPostWhenRetryNonIdempotentEnabled()
    {
        var options = new RetryOptions
        {
            MaxAttempts = 3,
            BaseDelay = TimeSpan.Zero,
            RetryNonIdempotent = true,
        };
        var (client, counter) = CreateClient(options);
        counter.FinalStatus = HttpStatusCode.ServiceUnavailable;

        await client.PostAsync("/data", new StringContent(""));

        Assert.AreEqual(3, counter.CallCount);
    }

    [TestMethod]
    public async Task RetriesPutByDefault()
    {
        var (client, counter) = CreateClient(FastRetry);
        counter.StatusSequence.Enqueue(HttpStatusCode.ServiceUnavailable);
        counter.FinalStatus = HttpStatusCode.OK;

        await client.PutAsync("/data", new StringContent(""));

        Assert.AreEqual(2, counter.CallCount);
    }

    [TestMethod]
    public async Task RetriesOnHttpRequestException()
    {
        var (client, counter) = CreateClient(FastRetry);
        counter.ExceptionSequence.Enqueue(new HttpRequestException("network down"));
        counter.ExceptionSequence.Enqueue(null);
        counter.FinalStatus = HttpStatusCode.OK;

        var response = await client.GetAsync("/data");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual(2, counter.CallCount);
    }

    [TestMethod]
    public async Task ThrowsAfterMaxAttemptsOfExceptions()
    {
        var (client, counter) = CreateClient(FastRetry);
        counter.ExceptionSequence.Enqueue(new HttpRequestException("err1"));
        counter.ExceptionSequence.Enqueue(new HttpRequestException("err2"));
        counter.ExceptionSequence.Enqueue(new HttpRequestException("err3"));

        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync("/data"));
        Assert.AreEqual(3, counter.CallCount);
    }
}
