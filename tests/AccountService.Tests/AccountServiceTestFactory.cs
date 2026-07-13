using AccountService.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AccountService.Tests;

public class AccountServiceTestFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Captured once per factory instance — EF Core re-invokes the AddDbContext
        // configuration delegate on every new DI scope (i.e. every HTTP request), so
        // generating the Guid inside the lambda would give each request its own empty DB.
        var databaseName = Guid.NewGuid().ToString();

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AccountDbContext>>();
            services.AddDbContext<AccountDbContext>(options => options.UseInMemoryDatabase(databaseName));
        });
    }
}
