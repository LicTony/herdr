using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace HerdrBtServer;

/// <summary>
/// The TCP server's self-signed TLS certificate. It is created on first run and saved, so its
/// fingerprint stays the same across restarts. Clients pin that SHA-256 fingerprint instead of
/// trusting a certificate authority. Delete the file to create a new certificate (clients must
/// then pin the new fingerprint).
/// </summary>
internal static class TlsCertificate
{
    // Local (not roaming) app data: the file holds the private key and must not sync to a profile server.
    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "herdr-bt-server",
        "tls-cert.pfx");

    /// <exception cref="CryptographicException">The file is unreadable or has no private key.</exception>
    public static X509Certificate2 LoadOrCreate(string path)
    {
        if (File.Exists(path))
        {
            X509Certificate2 loaded = X509CertificateLoader.LoadPkcs12FromFile(path, password: null);
            if (loaded.HasPrivateKey)
                return loaded;
            loaded.Dispose();
            throw new CryptographicException("The certificate file has no private key.");
        }

        byte[] pfx = CreateSelfSigned();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // The file holds the private key: only the current user may read it.
        // On Windows the per-user AppData folder already restricts access.
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        using (var stream = new FileStream(path, options))
            stream.Write(pfx);

        return X509CertificateLoader.LoadPkcs12(pfx, password: null);
    }

    /// <summary>SHA-256 of the certificate (DER), as colon-separated uppercase hex.</summary>
    public static string Fingerprint(X509Certificate2 certificate) =>
        BitConverter.ToString(certificate.GetCertHash(HashAlgorithmName.SHA256)).Replace('-', ':');

    private static byte[] CreateSelfSigned()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=herdr-bt-server", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            [new Oid("1.3.6.1.5.5.7.3.1")], // TLS server authentication
            false));

        // Clients pin the fingerprint, so a long validity avoids forced rotation.
        DateTimeOffset now = DateTimeOffset.UtcNow;
        using X509Certificate2 certificate = request.CreateSelfSigned(now.AddDays(-1), now.AddYears(10));
        return certificate.Export(X509ContentType.Pfx);
    }
}
