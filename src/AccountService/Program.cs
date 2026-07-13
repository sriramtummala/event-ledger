using AccountService.Data;
using AccountService.Endpoints;
using AccountService.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AccountDbContext>(options => options.UseInMemoryDatabase("AccountServiceDb"));
builder.Services.AddScoped<AccountLedgerService>();
builder.Services.AddOpenApi();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapAccountEndpoints();

app.Run();

public partial class Program;
