using EventGateway.Clients;
using EventGateway.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace EventGateway.Tests;

public class EventGatewayTestFactory : WebApplicationFactory<Program>
{
    /// <summary>Swap this before calling CreateClient() to change how the fake Account Service responds.</summary>
    public Func<HttpRequestMessage, Task<HttpResponseMessage>> AccountServiceHandler { get; set; } = FakeAccountServiceHandler.AlwaysSucceeds;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var databaseName = Guid.NewGuid().ToString();

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<EventDbContext>>();
            services.AddDbContext<EventDbContext>(options => options.UseInMemoryDatabase(databaseName));

            services.AddHttpClient<AccountServiceClient>(client => client.BaseAddress = new Uri("http://account-service.test"))
                .ConfigurePrimaryHttpMessageHandler(() => new FakeAccountServiceHandler(req => AccountServiceHandler(req)));
        });
    }
}
