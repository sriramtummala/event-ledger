using EventGateway.Data;
using EventGateway.Endpoints;
using EventGateway.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<EventDbContext>(options => options.UseInMemoryDatabase("EventGatewayDb"));
builder.Services.AddScoped<EventService>();
builder.Services.AddOpenApi();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapEventEndpoints();

app.Run();

public partial class Program;
