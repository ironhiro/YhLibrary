using System.Net;

namespace YhLibrary.Http.Tests;

internal sealed class CountingHandler : HttpMessageHandler
{
    public int CallCount { get; private set; }
    public Queue<HttpStatusCode> StatusSequence { get; } = new();
    public Queue<Exception?> ExceptionSequence { get; } = new();
    public HttpStatusCode FinalStatus { get; set; } = HttpStatusCode.OK;

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CallCount++;

        if (ExceptionSequence.Count > 0)
        {
            var ex = ExceptionSequence.Dequeue();
            if (ex is not null) throw ex;
        }

        var status = StatusSequence.Count > 0 ? StatusSequence.Dequeue() : FinalStatus;
        return Task.FromResult(new HttpResponseMessage(status));
    }
}
