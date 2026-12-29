using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.Server.Certificates;

/// <summary>
/// ScheduleApp Server's own certificate (docs/adr/0003): self-signed, made once and kept in the server's folder, for the PC's name
/// and localhost. Each PC pins its SHA-256 fingerprint (<see cref="FingerprintOf"/>) rather than trusting a chain.
/// </summary>
public static class ServerCertificate
{
    public const string FileName = "server-certificate.pfx";

    /// <summary>The certificate in <paramref name="folder"/>, made there first if there's none.</summary>
    public static X509Certificate2 LoadOrCreate(string folder)
    {
        var path = Path.Combine(folder, FileName);
        if (File.Exists(path))
        {
            return X509CertificateLoader.LoadPkcs12FromFile(path, password: null);
        }

        Directory.CreateDirectory(folder);
        using var key = RSA.Create(3072);
        var request = new CertificateRequest($"CN=ScheduleApp Server ({Environment.MachineName})", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(Environment.MachineName);
        names.AddDnsName("localhost");
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, critical: true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], critical: false));
        using var made = request.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddYears(20));
        File.WriteAllBytes(path, made.Export(X509ContentType.Pfx));
        return X509CertificateLoader.LoadPkcs12FromFile(path, password: null);
    }

    /// <summary>The certificate's SHA-256, as upper-case hex pairs joined by colons: what each PC pins and compares.</summary>
    public static string FingerprintOf(X509Certificate certificate) => FingerprintRules.Of(certificate.GetRawCertData());
}
