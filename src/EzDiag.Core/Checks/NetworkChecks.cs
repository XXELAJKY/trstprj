using System.Net.Security;
using EzDiag.Core.Environments;
using EzDiag.Core.Platform;

namespace EzDiag.Core.Checks;

/// <summary>TCP spojenie na adresu zo zoznamu povolení firewallu (x070E 3.2.3, kap. 8.1.1.1).</summary>
public sealed class TcpEndpointCheck(Endpoint endpoint, INetworkProbe network) : CheckBase
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    public override string Id => $"net:{endpoint.Host}:{endpoint.Port}";
    public override string Category => CheckCategory.Network;
    public override string Name => $"{endpoint.Host}:{endpoint.Port}";

    public override async Task<CheckResult> RunAsync(CancellationToken cancellationToken)
    {
        var r = await network.TcpConnectAsync(endpoint.Host, endpoint.Port, Timeout, cancellationToken).ConfigureAwait(false);
        return r.Connected
            ? Ok("Dostupný. " + endpoint.Purpose + ".")
            : Error("Nedostupný: " + r.Error + ".",
                $"Povoľte na firewalle/proxy odchádzajúce spojenie na {endpoint.Host}, port {endpoint.Port} ({endpoint.Purpose}).");
    }
}

/// <summary>
/// HTTPS adresa: okrem dostupnosti overí, že Windows dôveruje certifikátu servera (inak chýba CA NCZI alebo je v sieti
/// zariadenie, ktoré TLS prerušuje). Ekvivalent kontroly „Dostupnosť vydávania tokenu pracovníka“ v TestProjekte.
/// </summary>
public sealed class HttpsEndpointCheck(Endpoint endpoint, INetworkProbe network) : CheckBase
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(8);
    public override string Id => $"https:{endpoint.Host}";
    public override string Category => CheckCategory.Network;
    public override string Name => endpoint.HttpsUri!.ToString();

    public override async Task<CheckResult> RunAsync(CancellationToken cancellationToken)
    {
        var r = await network.HttpsProbeAsync(endpoint.HttpsUri!, Timeout, cancellationToken).ConfigureAwait(false);
        var detail = string.Join(Environment.NewLine, new[]
        {
            r.ServerCertificateSubject is null ? null : "Certifikát servera: " + r.ServerCertificateSubject,
            r.ServerCertificateIssuer is null ? null : "Vydavateľ: " + r.ServerCertificateIssuer,
            r.ChainStatus is null ? null : "Stav reťaze: " + r.ChainStatus,
            r.Error is null ? null : "Chyba: " + r.Error,
        }.Where(s => s is not null));

        return r.Outcome switch
        {
            HttpsProbeOutcome.HttpResponse => Ok($"Dostupný, certifikát servera dôveryhodný (HTTP {r.StatusCode}). {endpoint.Purpose}.", detail),
            HttpsProbeOutcome.TlsOkThenFailed => Ok($"Dostupný, certifikát servera dôveryhodný. Server ďalej vyžaduje kartu pracovníka. {endpoint.Purpose}.", detail),
            HttpsProbeOutcome.UntrustedServerCertificate => Error(
                "Certifikát servera nie je dôveryhodný (" + DescribePolicy(r.PolicyErrors) + ").",
                "Doinštalujte certifikáty CA NCZI (časť Certifikáty). Ak sú v poriadku, sieť (proxy, antivírus) pravdepodobne prerušuje šifrované spojenie a treba pre túto adresu nastaviť výnimku.",
                detail),
            _ => Error("Nedostupný.",
                $"Povoľte na firewalle/proxy spojenie na {endpoint.Host}:{endpoint.Port}. {endpoint.Purpose}.",
                detail),
        };
    }

    private static string DescribePolicy(SslPolicyErrors errors)
    {
        var parts = new List<string>();
        if (errors.HasFlag(SslPolicyErrors.RemoteCertificateChainErrors)) parts.Add("neplatná reťaz certifikátov");
        if (errors.HasFlag(SslPolicyErrors.RemoteCertificateNameMismatch)) parts.Add("nesedí názov servera");
        if (errors.HasFlag(SslPolicyErrors.RemoteCertificateNotAvailable)) parts.Add("server neposlal certifikát");
        return parts.Count == 0 ? errors.ToString() : string.Join(", ", parts);
    }
}

/// <summary>Lokálny eID klient na localhost:15481, cez ktorý komponent NCZI číta eID pacienta (potvrdenie prítomnosti).</summary>
public sealed class EidClientCheck(INetworkProbe network) : CheckBase
{
    public override string Id => "net:eidclient";
    public override string Category => CheckCategory.System;
    public override string Name => "eID klient (localhost:15481)";

    public override async Task<CheckResult> RunAsync(CancellationToken cancellationToken)
    {
        var uri = EnvironmentProfile.EidClientUri;
        var r = await network.TcpConnectAsync(uri.Host, uri.Port, TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(false);
        return r.Connected
            ? Ok("Beží.")
            : Warning("Nebeží.",
                "Potrebný len na potvrdenie prítomnosti pacienta cez eID. Spustite aplikáciu PPP / eID klient, ak ju pracovisko používa.",
                r.Error);
    }
}
