using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace OrderTracker.Services.Transport;

public static class DevelopmentTransportCertificate
{
    public static X509Certificate2 Create()
    {
        // WebTransport's certificate pinning requires a short-lived non-RSA
        // certificate. Keep the local key in memory and use only the public hash.
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256);
        var alternativeNames = new SubjectAlternativeNameBuilder();
        alternativeNames.AddDnsName("localhost");
        request.CertificateExtensions.Add(alternativeNames.Build());

        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(10));
    }
}
