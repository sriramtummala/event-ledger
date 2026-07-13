using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EventGateway.Clients;

namespace EventGateway.Tests;

public class FakeAccountServiceHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        respond(request);

    public static async Task<HttpResponseMessage> AlwaysSucceeds(HttpRequestMessage request)
    {
        if (request.Method == HttpMethod.Post)
        {
            var body = await request.Content!.ReadFromJsonAsync<ApplyAccountTransactionRequest>();
            var accountId = request.RequestUri!.Segments[^2].TrimEnd('/');
            var result = new AccountTransactionResult(
                body!.EventId, accountId, body.Type, body.Amount, body.Currency, body.EventTimestamp,
                DateTimeOffset.UtcNow, body.Amount, IsDuplicate: false);
            return new HttpResponseMessage(HttpStatusCode.Created) { Content = JsonContent.Create(result) };
        }

        var balance = new AccountBalanceResult("unknown", 0m, "USD", DateTimeOffset.UtcNow);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(balance) };
    }

    public static Task<HttpResponseMessage> AlwaysUnavailable(HttpRequestMessage request) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
}
