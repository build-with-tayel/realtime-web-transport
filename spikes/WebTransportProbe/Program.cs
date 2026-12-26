using System.Net.Quic;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;

if (!QuicListener.IsSupported)
{
    throw new PlatformNotSupportedException("The WebTransport probe requires a working MsQuic installation.");
}

AppContext.SetSwitch("Microsoft.AspNetCore.Server.Kestrel.Experimental.WebTransportAndH3Datagrams", true);
using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256);
var san = new SubjectAlternativeNameBuilder();
san.AddDnsName("localhost");
request.CertificateExtensions.Add(san.Build());
using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(10));
string hash = Convert.ToBase64String(cert.GetCertHash(HashAlgorithmName.SHA256));

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseQuic();
builder.WebHost.ConfigureKestrel(options =>
{
    options.ListenLocalhost(5079, listen => listen.Protocols = HttpProtocols.Http1);
    options.ListenLocalhost(7079, listen =>
    {
        listen.Protocols = HttpProtocols.Http1AndHttp2AndHttp3;
        listen.UseHttps(cert);
    });
});
var app = builder.Build();
app.MapGet("/health", (HttpContext context) => new { protocol = context.Request.Protocol, quic = QuicListener.IsSupported });
app.MapGet("/", () => Results.Content("""
<!doctype html><title>WebTransport probe</title><link rel="icon" href="data:,"><pre id="result">Starting</pre>
<script type="module">
const result = document.getElementById('result');
let transport;
try {
  transport = new WebTransport('https://localhost:7079/probe', {
    serverCertificateHashes: [{algorithm:'sha-256', value: Uint8Array.from(atob('HASH'), c => c.charCodeAt(0))}]
  });
  await Promise.race([transport.ready, new Promise((_,reject) => setTimeout(() => reject(Error('Handshake timed out')), 10000))]);
  const stream = await transport.incomingUnidirectionalStreams.getReader().read();
  const data = await stream.value.getReader().read();
  result.textContent = 'Connected: ' + new TextDecoder().decode(data.value);
} catch (error) {
  result.textContent = 'Failed: ' + error;
} finally {
  transport?.close();
}
</script>
""".Replace("HASH", hash), "text/html"));
#pragma warning disable CA2252
app.Map("/probe", async context =>
{
    var feature = context.Features.Get<IHttpWebTransportFeature>();
    Console.WriteLine($"Probe: {context.Request.Protocol}, WebTransport={feature?.IsWebTransportRequest}");
    if (feature?.IsWebTransportRequest != true)
    {
        context.Response.StatusCode = 400;
        return;
    }
    var session = await feature.AcceptAsync(context.RequestAborted);
    await using var stream = await session.OpenUnidirectionalStreamAsync(context.RequestAborted);
    if (stream is null) return;
    await stream.Transport.Output.WriteAsync("webtransport-ok"u8.ToArray(), context.RequestAborted);
    await stream.Transport.Output.CompleteAsync();
    try
    {
        await Task.Delay(TimeSpan.FromSeconds(2), context.RequestAborted);
    }
    catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
    {
        // The browser closed the session after reading the probe message.
    }
});
#pragma warning restore CA2252
app.Run();
