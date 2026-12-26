using System.Net;
using System.Net.Quic;
using System.Security.Cryptography;

Console.WriteLine($"QUIC listener supported: {QuicListener.IsSupported}");
Console.WriteLine($"QUIC client supported: {QuicConnection.IsSupported}");

if (args.Length == 0)
{
    return;
}

using var handler = new HttpClientHandler();
if (args.Length > 1)
{
    // The browser spike uses a short-lived, self-signed certificate.
    // Validate its exact SHA-256 fingerprint when explicitly supplied.
    byte[] expectedHash = Convert.FromBase64String(args[1]);
    handler.ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
        certificate is not null &&
        CryptographicOperations.FixedTimeEquals(certificate.GetCertHash(HashAlgorithmName.SHA256), expectedHash);
}

using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
using var request = new HttpRequestMessage(HttpMethod.Get, args[0])
{
    Version = HttpVersion.Version30,
    VersionPolicy = HttpVersionPolicy.RequestVersionExact
};

using var response = await client.SendAsync(request);
response.EnsureSuccessStatusCode();
Console.WriteLine($"Response HTTP/{response.Version}: {await response.Content.ReadAsStringAsync()}");
