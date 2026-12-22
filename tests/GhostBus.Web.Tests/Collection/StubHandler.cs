namespace GhostBus.Web.Tests.Collection;

/// <summary>Stands in for the bus data service, so tests never use the network.</summary>
internal sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    public Uri? RequestedUri { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        RequestedUri = request.RequestUri;
        return Task.FromResult(respond(request));
    }
}
