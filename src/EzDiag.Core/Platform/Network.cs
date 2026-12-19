using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

namespace EzDiag.Core.Platform;

public sealed record TcpProbeResult(bool Connected, string? Error);

public enum HttpsProbeOutcome
{
    /// <summary>Server odpovedal HTTP odpoveďou (akýkoľvek kód).</summary>
    HttpResponse,
    /// <summary>Certifikát servera bol overený, ale spojenie potom zlyhalo (typicky server vyžaduje klientsky certifikát).</summary>
    TlsOkThenFailed,
    /// <summary>Certifikát servera nie je dôveryhodný (napr. chýba CA NCZI).</summary>
    UntrustedServerCertificate,
    /// <summary>Server sa nedá kontaktovať (DNS, firewall, timeout).</summary>
    Unreachable,
}

public sealed record HttpsProbeResult(
    HttpsProbeOutcome Outcome,
    int? StatusCode = null,
    string? ServerCertificateSubject = null,
    string? ServerCertificateIssuer = null,
    SslPolicyErrors PolicyErrors = SslPolicyErrors.None,
    string? ChainStatus = null,
    string? Error = null);

public interface INetworkProbe
{
    Task<TcpProbeResult> TcpConnectAsync(string host, int port, TimeSpan timeout, CancellationToken cancellationToken);

    /// <summary>HEAD na URL bez klientskeho certifikátu. Kontrola certifikátu servera ostáva zapnutá, iba si zapamätáme jej výsledok.</summary>
    Task<HttpsProbeResult> HttpsProbeAsync(Uri uri, TimeSpan timeout, CancellationToken cancellationToken);
}

public sealed class DefaultNetworkProbe : INetworkProbe
{
    public async Task<TcpProbeResult> TcpConnectAsync(string host, int port, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);
        using var client = new TcpClient();
        try
        {
            await client.ConnectAsync(host, port, cts.Token).ConfigureAwait(false);
            return new TcpProbeResult(true, null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new TcpProbeResult(false, $"časový limit {timeout.TotalSeconds:0} s");
        }
        catch (SocketException ex)
        {
            return new TcpProbeResult(false, ex.SocketErrorCode == SocketError.HostNotFound
                ? "názov servera sa nepodarilo preložiť (DNS)"
                : ex.Message);
        }
    }

    public async Task<HttpsProbeResult> HttpsProbeAsync(Uri uri, TimeSpan timeout, CancellationToken cancellationToken)
    {
        string? subject = null, issuer = null, chainStatus = null;
        SslPolicyErrors errors = SslPolicyErrors.None;
        bool validated = false;

        using var handler = new SocketsHttpHandler
        {
            ConnectTimeout = timeout,
            SslOptions = new SslClientAuthenticationOptions
            {
                // Overenie certifikátu servera NEVYPÍNAME, len si odložíme výsledok pre diagnostiku.
                RemoteCertificateValidationCallback = (_, cert, chain, policyErrors) =>
                {
                    validated = true;
                    subject = cert?.Subject;
                    issuer = cert?.Issuer;
                    errors = policyErrors;
                    if (chain is not null && chain.ChainStatus.Length > 0)
                        chainStatus = string.Join("; ", chain.ChainStatus.Select(s => s.StatusInformation.Trim()));
                    return policyErrors == SslPolicyErrors.None;
                },
            },
        };
        using var http = new HttpClient(handler) { Timeout = timeout };
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, uri);
            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            return new HttpsProbeResult(HttpsProbeOutcome.HttpResponse, (int)response.StatusCode, subject, issuer, errors, chainStatus);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or AuthenticationException or IOException)
        {
            if (validated && errors != SslPolicyErrors.None)
                return new HttpsProbeResult(HttpsProbeOutcome.UntrustedServerCertificate, null, subject, issuer, errors, chainStatus, ex.Message);
            if (validated)
                return new HttpsProbeResult(HttpsProbeOutcome.TlsOkThenFailed, null, subject, issuer, errors, chainStatus, Flatten(ex));
            return new HttpsProbeResult(HttpsProbeOutcome.Unreachable, Error: Flatten(ex));
        }
    }

    private static string Flatten(Exception ex)
    {
        var parts = new List<string>();
        for (var e = ex; e is not null; e = e.InnerException)
            parts.Add(e.Message);
        return string.Join(" → ", parts.Distinct());
    }
}
