using System.Security.Cryptography.X509Certificates;

namespace EzDiag.Core.Environments;

/// <summary>Certifikát CA NCZI, ktorý musí byť v úložisku Windows. Súbor je pribalený ako zdroj (Resources/Certs).</summary>
public sealed record CaCertificate(string DisplayName, string Thumbprint, StoreName Store, string ResourceFile);

/// <summary>Adresa, ktorú musí pracovná stanica vedieť kontaktovať (podľa x070E 3.2.3, kap. 8.1.1.1).</summary>
public sealed record Endpoint(string Host, int Port, string Purpose, bool Https = false, string? Path = null)
{
    public Uri? HttpsUri => Https ? new Uri($"https://{Host}{(Port == 443 ? "" : ":" + Port)}{Path ?? "/"}") : null;
}

public sealed record EnvironmentProfile(
    string Name,
    IReadOnlyList<CaCertificate> CaCertificates,
    IReadOnlyList<Endpoint> Endpoints,
    Uri StsBaseUri,
    string TargetServiceIdentifier,
    Uri EsbSyncPhysical,
    Uri EsbSyncLogical)
{
    /// <summary>Lokálny eID klient (aplikácia PPP), cez ktorý CryptoController číta občiansky preukaz pacienta.</summary>
    public static Uri EidClientUri { get; } = new("http://localhost:15481");

    public override string ToString() => Name;

    /// <summary>Certifikát služby ESB dodaný NCZI (Resources/Esb), ktorým sa šifruje symetrický kľúč správy.</summary>
    public string EsbCertificateFile { get; init; } = "";

    public X509Certificate2 LoadEsbCertificate()
    {
        var name = "EzDiag.Esb." + EsbCertificateFile;
        using var stream = typeof(EnvironmentProfile).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Pribalený certifikát ESB '{name}' chýba.");
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return X509CertificateLoader.LoadCertificate(ms.ToArray());
    }

    /// <summary>Produkčné prostredie NZIS. Odtlačky certifikátov sú zhodné s TestProjektom 6.0.10 (ProdSystemInfo).</summary>
    public static EnvironmentProfile Prod { get; } = new(
        "PROD",
        [
            new("NCZI Root CA 1", "3fa5dcfba02e01bb7b5a9b789c489ea46fa36ce7", StoreName.Root, "NCZI_RootCA-1.cer"),
            new("NCZI HPRO Authentication CA R1-2", "4c3080135a496fd497760b186dc32f531ba50449", StoreName.CertificateAuthority, "NCZI_HPRO_Authentication_CA_R1-2.cer"),
            new("NCZI HPRO Authentication CA R1-3", "dba6658f18110601acaaefa73e3ececf7f6c428b", StoreName.CertificateAuthority, "NCZI_HPRO_Authentication_CA_R1-3.cer"),
            new("NCZI Tech CA R1-2", "6a38585c56ea179504ba7b0a9a7bfa28b76af1b8", StoreName.CertificateAuthority, "NCZI_Tech_CA_R1-2.cer"),
            new("NCZI Tech CA R1-3", "c37badf64cd8c0fe5df32b9c0b2d4c9b2d2ea806", StoreName.CertificateAuthority, "NCZI_Tech_CA_R1-3.cer"),
            new("NCZI HPRO Protection CA R1-2", "2556b295b021b92999ef3fe3ab42a45ed86a7011", StoreName.CertificateAuthority, "NCZI_HPRO_Protection_CA_R1-2.cer"),
            new("NCZI HPRO Protection CA R1-3", "d66a501c9c152891eafca83bd0d1df9a0d7e3004", StoreName.CertificateAuthority, "NCZI_HPRO_Protection_CA_R1-3.cer"),
        ],
        [
            new("certauth.fs-zpr.infra.npz.sk", 443, "Vydávanie tokenu pracovníka (ADFS)", Https: true, Path: "/adfs/services/"),
            new("ssl-zpr.npz.sk", 443, "Služby NZIS (ESB) cez TLS s kartou", Https: true, Path: "/ESB.SyncServiceExt/Service.svc"),
            new("services.infra.npz.sk", 80, "Logická adresa služieb NZIS"),
            new("ocsp.infra.npz.sk", 80, "Overovanie platnosti certifikátov (OCSP)"),
            new("pki.infra.npz.sk", 80, "Zoznamy zrušených certifikátov (CRL)"),
            new("sts-przs.npz.sk", 443, "Služba STS pre potvrdenie prítomnosti pacienta"),
            new("cms-zpr-aktiv.infra.npz.sk", 443, "Aktivácia karty a reset PIN"),
        ],
        new Uri("https://certauth.fs-zpr.infra.npz.sk/adfs/services/"),
        "http://services.infra.npz.sk",
        new Uri("https://ssl-zpr.npz.sk/ESB.SyncServiceExt/Service.svc"),
        new Uri("http://services.infra.npz.sk/ESB.SyncServiceExt/Service.svc"))
    {
        EsbCertificateFile = "services.infra.npz.sk.der",
    };

    /// <summary>Testovacie prostredie NZIS (PREPROD), odtlačky z PreprodSystemInfo.</summary>
    public static EnvironmentProfile Preprod { get; } = new(
        "PREPROD",
        [
            new("NCZI PreProd Root CA 1", "5e99cf613001006b84a2d5be7ad7a2f3e30e4f3c", StoreName.Root, "NCZI_PreProd_RootCA-1.cer"),
            new("NCZI PreProd HPRO Authentication CA R1-2", "070e3311d7402c059324c6f28f32d215c8185330", StoreName.CertificateAuthority, "NCZI_PreProd_HPRO_Authentication_CA_R1-2.cer"),
            new("NCZI PreProd HPRO Authentication CA R1-3", "4a2b6288985b3351825a023c923065c953ecdc8e", StoreName.CertificateAuthority, "NCZI_PreProd_HPRO_Authentication_CA_R1-3.cer"),
            new("NCZI PreProd Tech CA R1-2", "1abc29e1e813a68816c0794c29778673793d9ad0", StoreName.CertificateAuthority, "NCZI_PreProd_Tech_CA_R1-2.cer"),
            new("NCZI PreProd Tech CA R1-3", "8b76f292d519af95d23e3b084e040075c500017a", StoreName.CertificateAuthority, "NCZI_PreProd_Tech_CA_R1-3.cer"),
            new("NCZI PreProd HPRO Protection CA R1-2", "e9991fa5d80a4966ad6f71a461546250e7673b61", StoreName.CertificateAuthority, "NCZI_PreProd_HPRO_Protection_CA_R1-2.cer"),
            new("NCZI PreProd HPRO Protection CA R1-3", "5f3c0b90f149571c9f21639ef39c7c822903b24b", StoreName.CertificateAuthority, "NCZI_PreProd_HPRO_Protection_CA_R1-3.cer"),
        ],
        [
            new("certauth.fs-zpr.preprod.npz.sk", 443, "Vydávanie tokenu pracovníka (ADFS)", Https: true, Path: "/adfs/services/"),
            new("sslpzs.preprod.npz.sk", 443, "Služby NZIS (ESB) cez TLS s kartou", Https: true, Path: "/ESB.SyncServiceExt/Service2017.svc"),
            new("services2022.preprod.npz.sk", 80, "Logická adresa služieb NZIS"),
            new("ocsp.preprod.npz.sk", 80, "Overovanie platnosti certifikátov (OCSP)"),
            new("pki.preprod.npz.sk", 80, "Zoznamy zrušených certifikátov (CRL)"),
            new("sts-przs.preprod.npz.sk", 443, "Služba STS pre potvrdenie prítomnosti pacienta"),
            new("cms-zpr-aktiv.preprod.npz.sk", 443, "Aktivácia karty a reset PIN"),
        ],
        new Uri("https://certauth.fs-zpr.preprod.npz.sk/adfs/services/"),
        "http://services2022.preprod.npz.sk",
        new Uri("https://sslpzs.preprod.npz.sk/ESB.SyncServiceExt/Service2017.svc"),
        new Uri("http://services2022.preprod.npz.sk/ESB.SyncServiceExt/Service2017.svc"))
    {
        EsbCertificateFile = "services2022.preprod.npz.sk.der",
    };

    public static IReadOnlyList<EnvironmentProfile> All { get; } = [Prod, Preprod];
}

public static class BundledCertificates
{
    public static X509Certificate2 Load(CaCertificate ca)
    {
        var name = "EzDiag.Certs." + ca.ResourceFile;
        using var stream = typeof(BundledCertificates).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Pribalený certifikát '{name}' chýba.");
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return X509CertificateLoader.LoadCertificate(ms.ToArray());
    }
}
