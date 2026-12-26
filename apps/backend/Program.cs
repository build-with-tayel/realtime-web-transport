using System.Net.Quic;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using OrderTracker.Contracts.Health;
using OrderTracker.Endpoints.Diagnostics;
using OrderTracker.Endpoints.Orders;
using OrderTracker.Interfaces.Orders;
using OrderTracker.Services.Orders;
using OrderTracker.Services.Transport;

var builder = WebApplication.CreateBuilder(args);

bool quicSupported = QuicListener.IsSupported;
using var developmentCertificate = builder.Environment.IsDevelopment() && quicSupported
    ? DevelopmentTransportCertificate.Create()
    : null;

if (quicSupported)
{
    builder.WebHost.UseQuic();
}

if (developmentCertificate is not null)
{
    builder.WebHost.ConfigureKestrel(options =>
        options.ConfigureHttpsDefaults(https => https.ServerCertificate = developmentCertificate));
}

builder.Services.AddSingleton<IOrderStore, InMemoryOrderStore>();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

app.Logger.LogInformation("QUIC listener support: {QuicSupported}", quicSupported);
if (developmentCertificate is not null)
{
    app.Logger.LogInformation("Development certificate SHA-256 (Base64): {CertificateHash}",
        Convert.ToBase64String(developmentCertificate.GetCertHash(HashAlgorithmName.SHA256)));
}
app.MapGet("/health", () => TypedResults.Ok(new HealthResponse("Healthy")))
    .WithName("GetHealth")
    .WithTags("Health")
    .Produces<HealthResponse>(StatusCodes.Status200OK);
app.MapTransportEndpoint();
app.MapCreateOrderEndpoint();
app.MapGetOrderEndpoint();
app.MapAdvanceOrderEndpoint();

app.Run();

public partial class Program;
