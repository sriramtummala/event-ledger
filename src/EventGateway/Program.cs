using EventGateway.Clients;
using EventGateway.Data;
using EventGateway.Endpoints;
using EventGateway.Services;
using Microsoft.EntityFrameworkCore;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Enrichers.Span;
using Serilog.Formatting.Json;

const string ServiceName = "event-gateway";

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft.AspNetCore", Serilog.Events.LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .Enrich.WithSpan()
    .Enrich.WithProperty("service", ServiceName)
    .WriteTo.Console(new JsonFormatter(renderMessage: true))
    .CreateBootstrapLogger();

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog();

builder.Services.AddDbContext<EventDbContext>(options => options.UseInMemoryDatabase("EventGatewayDb"));
builder.Services.AddScoped<EventService>();
builder.Services.AddScoped<EventProcessingService>();
builder.Services.AddOpenApi();

builder.Services.AddHttpClient<AccountServiceClient>(client =>
{
    var baseUrl = builder.Configuration["AccountService:BaseUrl"] ?? "http://localhost:5551";
    client.BaseAddress = new Uri(baseUrl);
});

builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService(ServiceName))
    .WithTracing(tracing => tracing
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddConsoleExporter());

var app = builder.Build();

app.UseSerilogRequestLogging();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapEventEndpoints();

app.Run();

public partial class Program;
