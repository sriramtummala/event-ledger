using System.Net;
using System.Net.Http.Json;
using EventGateway.Contracts;

namespace EventGateway.Tests;

public class EventEndpointsTests
{
    private static SubmitEventRequest Credit(string eventId, string accountId, decimal amount, DateTimeOffset ts) =>
        new(eventId, accountId, "CREDIT", amount, "USD", ts, null);

    [Fact]
    public async Task SubmittingValidEventReturnsCreated()
    {
        using var factory = new EventGatewayTestFactory();
        var client = factory.CreateClient();
        var accountId = Guid.NewGuid().ToString();

        var response = await client.PostAsJsonAsync("/events", Credit("evt-1", accountId, 100m, DateTimeOffset.UtcNow));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<EventResponse>();
        Assert.Equal("Applied", body!.Status);
        Assert.False(body.IsDuplicate);
    }

    [Fact]
    public async Task DuplicateEventIdReturnsOriginalInsteadOfCreatingNew()
    {
        using var factory = new EventGatewayTestFactory();
        var client = factory.CreateClient();
        var accountId = Guid.NewGuid().ToString();
        var request = Credit("evt-dup", accountId, 50m, DateTimeOffset.UtcNow);

        var first = await client.PostAsJsonAsync("/events", request);
        var second = await client.PostAsJsonAsync("/events", request);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        var secondBody = await second.Content.ReadFromJsonAsync<EventResponse>();
        Assert.True(secondBody!.IsDuplicate);

        var listing = await client.GetFromJsonAsync<List<EventResponse>>($"/events?account={accountId}");
        Assert.Single(listing!);
    }

    [Fact]
    public async Task EventsAreListedChronologicallyRegardlessOfArrivalOrder()
    {
        using var factory = new EventGatewayTestFactory();
        var client = factory.CreateClient();
        var accountId = Guid.NewGuid().ToString();

        // Later-timestamped event arrives first; earlier-timestamped event arrives second.
        await client.PostAsJsonAsync("/events", Credit("evt-later", accountId, 10m, DateTimeOffset.Parse("2026-05-15T15:00:00Z")));
        await client.PostAsJsonAsync("/events", Credit("evt-earlier", accountId, 20m, DateTimeOffset.Parse("2026-05-15T14:00:00Z")));

        var listing = await client.GetFromJsonAsync<List<EventResponse>>($"/events?account={accountId}");

        Assert.Equal(2, listing!.Count);
        Assert.Equal("evt-earlier", listing[0].EventId);
        Assert.Equal("evt-later", listing[1].EventId);
    }

    [Theory]
    [InlineData("FOO", 10)]
    [InlineData("CREDIT", 0)]
    [InlineData("CREDIT", -5)]
    public async Task InvalidEventsAreRejectedWith400(string type, decimal amount)
    {
        using var factory = new EventGatewayTestFactory();
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/events",
            new SubmitEventRequest("evt-invalid", Guid.NewGuid().ToString(), type, amount, "USD", DateTimeOffset.UtcNow, null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task MissingRequiredFieldIsRejectedWith400()
    {
        using var factory = new EventGatewayTestFactory();
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/events",
            new SubmitEventRequest("", Guid.NewGuid().ToString(), "CREDIT", 10m, "USD", DateTimeOffset.UtcNow, null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetByIdReturns404ForUnknownEvent()
    {
        using var factory = new EventGatewayTestFactory();
        var client = factory.CreateClient();

        var response = await client.GetAsync("/events/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ListingWithoutAccountQueryParamReturns400()
    {
        using var factory = new EventGatewayTestFactory();
        var client = factory.CreateClient();

        var response = await client.GetAsync("/events");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task HealthCheckReportsHealthy()
    {
        using var factory = new EventGatewayTestFactory();
        var client = factory.CreateClient();

        var response = await client.GetAsync("/health");

        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("healthy", body);
    }
}
