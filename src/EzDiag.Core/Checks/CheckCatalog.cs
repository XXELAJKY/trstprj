using EzDiag.Core.Environments;
using EzDiag.Core.Platform;

namespace EzDiag.Core.Checks;

/// <summary>Zoznam kontrol pre zvolené prostredie v poradí, v akom sa zobrazia.</summary>
public static class CheckCatalog
{
    public static IReadOnlyList<ICheck> Build(EnvironmentProfile profile, PlatformServices platform, bool is64BitOs = true)
    {
        var checks = new List<ICheck>();

        checks.AddRange(profile.CaCertificates.Select(ca => new CaCertificateCheck(ca, platform.Certificates)));

        checks.Add(new SmartCardServiceCheck(platform.Services));
        checks.Add(new SmartCardReaderCheck(platform.Readers));
        checks.Add(new ProfessionalCertificateCheck(platform.Certificates, platform.ChainValidator, platform.Time));
        checks.Add(new PinFixRegistryCheck(platform.Registry, is64BitOs));

        checks.Add(new SystemTimeCheck(platform.Time));
        checks.Add(new InstalledApplicationCheck(platform.Registry, "PPP Klient",
            "Aplikácia PPP (potvrdenie prítomnosti pacienta) chýba. Potrebná je len pri práci s eID pacienta."));
        checks.Add(new EidClientCheck(platform.Network));
        checks.Add(new CryptoControllerEventLogCheck(platform.Registry));

        foreach (var endpoint in profile.Endpoints)
            checks.Add(endpoint.Https ? new HttpsEndpointCheck(endpoint, platform.Network) : new TcpEndpointCheck(endpoint, platform.Network));

        return checks;
    }
}
