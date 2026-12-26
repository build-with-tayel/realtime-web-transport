using System.Net.Quic;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using Azure.Monitor.OpenTelemetry.AspNetCore;
using OpenTelemetry.Metrics;
using OrderTracker.Contracts.Health;
using OrderTracker.Endpoints.Diagnostics;
using OrderTracker.Endpoints.Orders;
using OrderTracker.Endpoints.Transport;
using OrderTracker.Interfaces.Orders;
using OrderTracker.OpenApi;
using OrderTracker.Services.Observability;
using OrderTracker.Services.Orders;
using OrderTracker.Services.Transport;

var builder = WebApplication.CreateBuilder(args);

bool quicSupported = QuicListener.IsSupported;
bool webTransportEnabled = builder.Environment.IsDevelopment() && quicSupported &&
    builder.Configuration.GetValue("Transport:EnableExperimentalWebTransport", true);
using var developmentCertificate = webTransportEnabled
    ? DevelopmentTransportCertificate.Create()
    : null;

if (quicSupported)
{
    builder.WebHost.UseQuic();
}

if (developmentCertificate is not null)
{
    AppContext.SetSwitch("Microsoft.AspNetCore.Server.Kestrel.Experimental.WebTransportAndH3Datagrams", true);
    builder.WebHost.ConfigureKestrel(options =>
        options.ConfigureHttpsDefaults(https => https.ServerCertificate = developmentCertificate));
}

string? applicationInsightsConnectionString = builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"];
if (!string.IsNullOrWhiteSpace(applicationInsightsConnectionString))
{
    builder.Services.AddOpenTelemetry().UseAzureMonitor(options =>
        options.ConnectionString = applicationInsightsConnectionString);
    builder.Services.ConfigureOpenTelemetryMeterProvider((_, meter) => meter.AddMeter(TransportMetrics.MeterName));
}

builder.Services.AddSingleton<OrderSubscriptionRegistry>();
builder.Services.AddSingleton<IOrderStore, InMemoryOrderStore>();
builder.Services.AddSingleton<OrderStreamService>();
builder.Services.AddSingleton<WebSocketFallbackHandler>();
builder.Services.AddSingleton<WebTransportConnectionHandler>();
builder.Services.AddOpenApi(options =>
{
    options.AddOperationTransformer<ResponseExampleTransformer>();
    options.AddDocumentTransformer<TransportDocumentationTransformer>();
});
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

app.Logger.LogInformation("QUIC listener support: {QuicSupported}. Experimental WebTransport enabled: {WebTransportEnabled}",
    quicSupported, webTransportEnabled);
if (developmentCertificate is not null)
{
    app.Logger.LogInformation("Development certificate SHA-256 (Base64): {CertificateHash}",
        Convert.ToBase64String(developmentCertificate.GetCertHash(HashAlgorithmName.SHA256)));
}
if (app.Environment.IsDevelopment() || app.Environment.IsStaging())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "Order Tracker v1"));
}

app.UseWebSockets(new WebSocketOptions
{
    KeepAliveInterval = TimeSpan.FromSeconds(30),
    KeepAliveTimeout = TimeSpan.FromSeconds(15)
});
app.MapWebSocketFallbackEndpoint();

if (developmentCertificate is not null)
{
    app.MapWebTransportEndpoint();
    app.MapGet("/webtransport-demo", () => Results.File(
        Path.Combine(app.Environment.WebRootPath, "webtransport-demo.html"), "text/html"))
        .ExcludeFromDescription();
    app.MapGet("/webtransport-config", () => new
    {
        url = $"{builder.Configuration["Kestrel:Endpoints:Https:Url"]}/webtransport",
        certificateHash = Convert.ToBase64String(developmentCertificate.GetCertHash(HashAlgorithmName.SHA256))
    }).ExcludeFromDescription();
}

app.MapGet("/health", () => TypedResults.Ok(new HealthResponse("Healthy")))
    .WithName("GetHealth")
    .WithSummary("Check API health")
    .WithDescription("Returns a small readiness response for the order API.")
    .WithTags("Health")
    .Produces<HealthResponse>(StatusCodes.Status200OK);
app.MapTransportEndpoint(webTransportEnabled);
app.MapCreateOrderEndpoint();
app.MapGetOrderEndpoint();
app.MapAdvanceOrderEndpoint();

app.Run();

public partial class Program;
