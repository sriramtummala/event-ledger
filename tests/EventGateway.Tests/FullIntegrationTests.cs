extern alias AccountServiceAssembly;

using System.Net;
using System.Net.Http.Json;
using AccountServiceAssembly::AccountService.Contracts;
using AccountServiceAssembly::AccountService.Data;
using EventGateway.Clients;
using EventGateway.Contracts;
using EventGateway.Data;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace EventGateway.Tests;

public class FullIntegrationTests
{
    private static WebApplicationFactory<AccountServiceAssembly::Program> NewAccountServiceFactory() =>
        new WebApplicationFactory<AccountServiceAssembly::Program>().WithWebHostBuilder(builder =>
        {
            var dbName = Guid.NewGuid().ToString();
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<AccountDbContext>>();
                services.AddDbContext<AccountDbContext>(o => o.UseInMemoryDatabase(dbName));
            });
        });

    private static WebApplicationFactory<Program> NewGatewayFactory(WebApplicationFactory<AccountServiceAssembly::Program> accountFactory) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            var dbName = Guid.NewGuid().ToString();
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<EventDbContext>>();
                services.AddDbContext<EventDbContext>(o => o.UseInMemoryDatabase(dbName));

                // Route the Gateway's outgoing calls straight into the real Account Service's own
                // in-process pipeline. This is a genuine cross-service call through both services'
                // real endpoint/validation/persistence logic — just without opening real sockets.
                services.AddHttpClient<AccountServiceClient>(client => client.BaseAddress = new Uri("http://account-service.internal"))
                    .ConfigurePrimaryHttpMessageHandler(() => accountFactory.Server.CreateHandler());
            });
        });

    [Fact]
    public async Task EventSubmittedThroughGateway_IsAppliedByTheRealAccountServiceAndUpdatesItsBalance()
    {
        using var accountFactory = NewAccountServiceFactory();
        using var gatewayFactory = NewGatewayFactory(accountFactory);
        var gatewayClient = gatewayFactory.CreateClient();
        var accountId = Guid.NewGuid().ToString();

        var response = await gatewayClient.PostAsJsonAsync("/events",
            new SubmitEventRequest("evt-integration-1", accountId, "CREDIT", 300m, "USD", DateTimeOffset.UtcNow, null));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var eventBody = await response.Content.ReadFromJsonAsync<EventResponse>();
        Assert.Equal("Applied", eventBody!.Status);

        // Confirm it genuinely reached the real Account Service and updated its ledger — not a mock.
        var accountClient = accountFactory.CreateClient();
        var balance = await accountClient.GetFromJsonAsync<BalanceResponse>($"/accounts/{accountId}/balance");
        Assert.Equal(300m, balance!.Balance);
    }

    [Fact]
    public async Task DuplicateEventThroughGateway_DoesNotDoubleApplyOnTheRealAccountService()
    {
        using var accountFactory = NewAccountServiceFactory();
        using var gatewayFactory = NewGatewayFactory(accountFactory);
        var gatewayClient = gatewayFactory.CreateClient();
        var accountId = Guid.NewGuid().ToString();
        var request = new SubmitEventRequest("evt-integration-dup", accountId, "CREDIT", 50m, "USD", DateTimeOffset.UtcNow, null);

        await gatewayClient.PostAsJsonAsync("/events", request);
        var second = await gatewayClient.PostAsJsonAsync("/events", request);

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        var accountClient = accountFactory.CreateClient();
        var balance = await accountClient.GetFromJsonAsync<BalanceResponse>($"/accounts/{accountId}/balance");
        Assert.Equal(50m, balance!.Balance);
    }

    [Fact]
    public async Task OutOfOrderEventsThroughGateway_ProduceCorrectBalanceOnTheRealAccountService()
    {
        using var accountFactory = NewAccountServiceFactory();
        using var gatewayFactory = NewGatewayFactory(accountFactory);
        var gatewayClient = gatewayFactory.CreateClient();
        var accountId = Guid.NewGuid().ToString();

        // A later-timestamped credit arrives first; an earlier-timestamped debit arrives second.
        await gatewayClient.PostAsJsonAsync("/events",
            new SubmitEventRequest("evt-late", accountId, "CREDIT", 100m, "USD", DateTimeOffset.Parse("2026-05-15T15:00:00Z"), null));
        await gatewayClient.PostAsJsonAsync("/events",
            new SubmitEventRequest("evt-early", accountId, "DEBIT", 30m, "USD", DateTimeOffset.Parse("2026-05-15T14:00:00Z"), null));

        var accountClient = accountFactory.CreateClient();
        var balance = await accountClient.GetFromJsonAsync<BalanceResponse>($"/accounts/{accountId}/balance");
        Assert.Equal(70m, balance!.Balance);

        var listing = await gatewayClient.GetFromJsonAsync<List<EventResponse>>($"/events?account={accountId}");
        Assert.Equal("evt-early", listing![0].EventId);
        Assert.Equal("evt-late", listing[1].EventId);
    }
}
