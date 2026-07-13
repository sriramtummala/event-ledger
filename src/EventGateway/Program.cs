using EventGateway.Clients;
using EventGateway.Data;
using EventGateway.Endpoints;
using EventGateway.Metrics;
using EventGateway.Services;
using Microsoft.EntityFrameworkCore;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Polly;
using Polly.Timeout;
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
builder.Services.AddSingleton<EventGatewayMetrics>();
builder.Services.AddOpenApi();

builder.Services.AddHttpClient<AccountServiceClient>(client =>
{
    var baseUrl = builder.Configuration["AccountService:BaseUrl"] ?? "http://localhost:5551";
    client.BaseAddress = new Uri(baseUrl);
})
.AddResilienceHandler("account-service-circuit-breaker", pipeline =>
{
    // Circuit breaker must be the OUTER strategy so it observes the TimeoutRejectedException
    // that the inner timeout strategy raises. If timeout were outer, the breaker would only
    // ever see the raw cancellation and its failure counter would never move.
    //
    // Circuit breaker is the chosen resiliency pattern (see README): once the Account
    // Service is clearly struggling, stop hammering it and fail fast instead of queuing
    // more requests behind a dependency that isn't going to answer.
    pipeline.AddCircuitBreaker(new Polly.CircuitBreaker.CircuitBreakerStrategyOptions<HttpResponseMessage>
    {
        FailureRatio = 0.5,
        MinimumThroughput = 4,
        SamplingDuration = TimeSpan.FromSeconds(10),
        BreakDuration = TimeSpan.FromSeconds(15),
        ShouldHandle = new Polly.PredicateBuilder<HttpResponseMessage>()
            .Handle<HttpRequestException>()
            .Handle<TimeoutRejectedException>()
            .HandleResult(response => (int)response.StatusCode >= 500)
    });

    // Timeout is the trigger: a hung Account Service must fail fast, not hang the Gateway.
    pipeline.AddTimeout(TimeSpan.FromSeconds(2));
});

builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService(ServiceName))
    .WithTracing(tracing => tracing
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddConsoleExporter())
    .WithMetrics(metrics => metrics
        .AddMeter(EventGatewayMetrics.MeterName)
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddPrometheusExporter());

var app = builder.Build();

app.UseSerilogRequestLogging();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapPrometheusScrapingEndpoint("/metrics");

app.MapEventEndpoints();

app.Run();

public partial class Program;
