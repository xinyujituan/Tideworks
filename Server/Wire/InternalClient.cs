using System.Security.Cryptography.X509Certificates;

namespace Tide.Wire;

public static class InternalClient
{
    // Use the operating system's trust anchors normally. The restricted
    // loopback fixture has its own ephemeral test CA and no installed roots.
    public static HttpClient Create(TimeSpan timeout, string? loopbackTestRoot=null)
    {
        var handler=new SocketsHttpHandler {
            AllowAutoRedirect=false, PooledConnectionLifetime=TimeSpan.FromMinutes(5),
            ConnectTimeout=TimeSpan.FromSeconds(2),UseCookies=false,UseProxy=false
        };
        if (!string.IsNullOrWhiteSpace(loopbackTestRoot))
        {
            var ca=X509CertificateLoader.LoadCertificateFromFile(loopbackTestRoot);
            if (ca.HasPrivateKey || !ca.Extensions.OfType<X509BasicConstraintsExtension>().Any(x=>x.CertificateAuthority))
                throw new InvalidDataException("回环测试根证书无效");
            handler.SslOptions.CertificateChainPolicy = new X509ChainPolicy {
                TrustMode=X509ChainTrustMode.CustomRootTrust,CustomTrustStore={ca},
                DisableCertificateDownloads=true,RevocationMode=X509RevocationMode.NoCheck
            };
        }
        return new HttpClient(handler) {Timeout=timeout};
    }
}
