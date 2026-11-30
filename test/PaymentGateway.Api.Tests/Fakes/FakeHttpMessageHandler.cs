using System.Net;

namespace PaymentGateway.Api.Tests.Fakes;

public sealed class FakeHttpMessageHandler(Func<HttpRequestMessage, string?, CancellationToken, Task<HttpResponseMessage>> handler)
    : HttpMessageHandler
{
    public string? LastRequestBody { get; private set; }
    public Uri? LastRequestUri { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        LastRequestUri = request.RequestUri;
        LastRequestBody = request.Content is not null
            ? await request.Content.ReadAsStringAsync(cancellationToken)
            : null;

        return await handler(request, LastRequestBody, cancellationToken);
    }

    public static FakeHttpMessageHandler RespondWith(HttpStatusCode statusCode, string jsonBody = "")
        => new((_, _, _) => Task.FromResult(new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(jsonBody, System.Text.Encoding.UTF8, "application/json")
        }));
}