using System.Net;
using System.Net.Http.Json;
using AccountService.Contracts;

namespace AccountService.Tests;

public class TransactionEndpointsTests
{
    private static ApplyTransactionRequest Credit(string eventId, decimal amount, DateTimeOffset ts) =>
        new(eventId, "CREDIT", amount, "USD", ts);

    private static ApplyTransactionRequest Debit(string eventId, decimal amount, DateTimeOffset ts) =>
        new(eventId, "DEBIT", amount, "USD", ts);

    [Fact]
    public async Task ApplyingCreditIncreasesBalance()
    {
        using var factory = new AccountServiceTestFactory();
        var client = factory.CreateClient();
        var accountId = Guid.NewGuid().ToString();

        var response = await client.PostAsJsonAsync(
            $"/accounts/{accountId}/transactions",
            Credit("evt-1", 150.00m, DateTimeOffset.Parse("2026-05-15T14:00:00Z")));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<TransactionResponse>();
        Assert.NotNull(body);
        Assert.Equal(150.00m, body!.Balance);
        Assert.False(body.IsDuplicate);
    }

    [Fact]
    public async Task BalanceIsNetOfCreditsAndDebits()
    {
        using var factory = new AccountServiceTestFactory();
        var client = factory.CreateClient();
        var accountId = Guid.NewGuid().ToString();

        await client.PostAsJsonAsync($"/accounts/{accountId}/transactions", Credit("evt-1", 200m, DateTimeOffset.UtcNow));
        await client.PostAsJsonAsync($"/accounts/{accountId}/transactions", Debit("evt-2", 50m, DateTimeOffset.UtcNow));

        var balance = await client.GetFromJsonAsync<BalanceResponse>($"/accounts/{accountId}/balance");
        Assert.NotNull(balance);
        Assert.Equal(150m, balance!.Balance);
    }

    [Fact]
    public async Task BalanceIsCorrectRegardlessOfArrivalOrder()
    {
        using var factory = new AccountServiceTestFactory();
        var client = factory.CreateClient();
        var accountId = Guid.NewGuid().ToString();

        // A later-timestamped transaction arrives first; an earlier one arrives second.
        await client.PostAsJsonAsync($"/accounts/{accountId}/transactions",
            Credit("evt-later", 100m, DateTimeOffset.Parse("2026-05-15T15:00:00Z")));
        await client.PostAsJsonAsync($"/accounts/{accountId}/transactions",
            Debit("evt-earlier", 30m, DateTimeOffset.Parse("2026-05-15T14:00:00Z")));

        var balance = await client.GetFromJsonAsync<BalanceResponse>($"/accounts/{accountId}/balance");
        Assert.Equal(70m, balance!.Balance);
    }

    [Fact]
    public async Task DuplicateEventIdDoesNotDoubleApplyOrCreateNewRecord()
    {
        using var factory = new AccountServiceTestFactory();
        var client = factory.CreateClient();
        var accountId = Guid.NewGuid().ToString();
        var request = Credit("evt-dup", 75m, DateTimeOffset.UtcNow);

        var first = await client.PostAsJsonAsync($"/accounts/{accountId}/transactions", request);
        var second = await client.PostAsJsonAsync($"/accounts/{accountId}/transactions", request);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        var secondBody = await second.Content.ReadFromJsonAsync<TransactionResponse>();
        Assert.True(secondBody!.IsDuplicate);

        var balance = await client.GetFromJsonAsync<BalanceResponse>($"/accounts/{accountId}/balance");
        Assert.Equal(75m, balance!.Balance);
    }

    [Theory]
    [InlineData("FOO", 10)]
    [InlineData("CREDIT", 0)]
    [InlineData("CREDIT", -5)]
    public async Task InvalidTransactionsAreRejectedWith400(string type, decimal amount)
    {
        using var factory = new AccountServiceTestFactory();
        var client = factory.CreateClient();
        var accountId = Guid.NewGuid().ToString();

        var response = await client.PostAsJsonAsync(
            $"/accounts/{accountId}/transactions",
            new ApplyTransactionRequest("evt-invalid", type, amount, "USD", DateTimeOffset.UtcNow));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task BalanceForUnknownAccountReturns404()
    {
        using var factory = new AccountServiceTestFactory();
        var client = factory.CreateClient();

        var response = await client.GetAsync($"/accounts/{Guid.NewGuid()}/balance");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task AccountDetailsIncludesRecentTransactions()
    {
        using var factory = new AccountServiceTestFactory();
        var client = factory.CreateClient();
        var accountId = Guid.NewGuid().ToString();

        await client.PostAsJsonAsync($"/accounts/{accountId}/transactions", Credit("evt-1", 100m, DateTimeOffset.UtcNow));
        await client.PostAsJsonAsync($"/accounts/{accountId}/transactions", Debit("evt-2", 20m, DateTimeOffset.UtcNow));

        var details = await client.GetFromJsonAsync<AccountDetailsResponse>($"/accounts/{accountId}");

        Assert.NotNull(details);
        Assert.Equal(80m, details!.Balance);
        Assert.Equal(2, details.TransactionCount);
        Assert.Equal(2, details.RecentTransactions.Count);
    }

    [Fact]
    public async Task HealthCheckReportsHealthy()
    {
        using var factory = new AccountServiceTestFactory();
        var client = factory.CreateClient();

        var response = await client.GetAsync("/health");

        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("healthy", body);
    }
}
