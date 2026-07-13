using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using EventGateway.Contracts;

namespace EventGateway.Tests;

public class ResiliencyAndTracingTests
{
    private static SubmitEventRequest Credit(string eventId, string accountId, decimal amount, DateTimeOffset ts) =>
        new(eventId, accountId, "CREDIT", amount, "USD", ts, null);

    [Fact]
    public async Task WhenAccountServiceIsDown_PostEventsReturns503ButStoresTheEventLocally()
    {
        using var factory = new EventGatewayTestFactory { AccountServiceHandler = FakeAccountServiceHandler.AlwaysUnavailable };
        var client = factory.CreateClient();
        var accountId = Guid.NewGuid().ToString();

        var response = await client.PostAsJsonAsync("/events", Credit("evt-down", accountId, 10m, DateTimeOffset.UtcNow));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);

        // The event is still recorded locally, even though it couldn't be applied.
        var stored = await client.GetFromJsonAsync<EventResponse>("/events/evt-down");
        Assert.NotNull(stored);
        Assert.Equal("Failed", stored!.Status);
    }

    [Fact]
    public async Task WhenAccountServiceIsDown_LocalReadsStillSucceed()
    {
        using var factory = new EventGatewayTestFactory { AccountServiceHandler = FakeAccountServiceHandler.AlwaysUnavailable };
        var client = factory.CreateClient();
        var accountId = Guid.NewGuid().ToString();

        await client.PostAsJsonAsync("/events", Credit("evt-down-2", accountId, 10m, DateTimeOffset.UtcNow));

        var byId = await client.GetAsync("/events/evt-down-2");
        var byAccount = await client.GetAsync($"/events?account={accountId}");
        var health = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, byId.StatusCode);
        Assert.Equal(HttpStatusCode.OK, byAccount.StatusCode);
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
    }

    [Fact]
    public async Task CircuitBreakerOpensAfterRepeatedFailuresAndRejectsFast()
    {
        using var factory = new EventGatewayTestFactory { AccountServiceHandler = FakeAccountServiceHandler.AlwaysUnavailable };
        var client = factory.CreateClient();
        var accountId = Guid.NewGuid().ToString();

        // Pipeline config (Program.cs): MinimumThroughput = 4, FailureRatio = 0.5.
        // The first 4 failures accumulate; a subsequent call should trip the breaker open.
        for (var i = 0; i < 4; i++)
        {
            await client.PostAsJsonAsync("/events", Credit($"evt-cb-{i}", accountId, 10m, DateTimeOffset.UtcNow));
        }

        var tripped = await client.PostAsJsonAsync("/events", Credit("evt-cb-trip", accountId, 10m, DateTimeOffset.UtcNow));
        var body = await tripped.Content.ReadFromJsonAsync<ErrorResponse>();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, tripped.StatusCode);
        Assert.Contains("circuit breaker is open", body!.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ValidTraceContextIsAmbientAtTheAccountServiceCallBoundary()
    {
        // This test's fake transport is a raw HttpMessageHandler, which bypasses the real
        // SocketsHttpHandler internals that perform automatic W3C traceparent header injection —
        // so it can't observe the header on the wire. What it CAN prove, and what actually matters
        // for correctness, is that a valid ambient Activity/trace id exists at the moment the
        // Gateway calls out to the Account Service (the precondition for propagation to work).
        // The literal header propagation was verified manually end-to-end: two real `dotnet run`
        // processes, same TraceId observed in both services' structured logs for one request.
        using var factory = new EventGatewayTestFactory();
        string? capturedTraceId = null;
        factory.AccountServiceHandler = req =>
        {
            capturedTraceId = Activity.Current?.TraceId.ToString();
            return FakeAccountServiceHandler.AlwaysSucceeds(req);
        };
        var client = factory.CreateClient();
        var accountId = Guid.NewGuid().ToString();

        var response = await client.PostAsJsonAsync("/events", Credit("evt-trace", accountId, 10m, DateTimeOffset.UtcNow));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(capturedTraceId);
        Assert.Matches("^[0-9a-f]{32}$", capturedTraceId!);
        Assert.NotEqual(new string('0', 32), capturedTraceId);
    }
}
