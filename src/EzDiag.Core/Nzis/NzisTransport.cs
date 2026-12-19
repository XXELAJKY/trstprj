using System.Net;
using System.Net.Http.Headers;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace EzDiag.Core.Nzis;

/// <summary>Odoslanie SOAP 1.2 správy po HTTPS. Klientským certifikátom TLS je certifikát z karty pracovníka.</summary>
public interface INzisTransport : IDisposable
{
    Task<string> PostSoapAsync(Uri address, string action, string envelope, CancellationToken cancellationToken);
}

public sealed class HttpNzisTransport : INzisTransport
{
    private readonly HttpClient _client;

    public HttpNzisTransport(X509Certificate2 clientCertificate, TimeSpan? timeout = null)
    {
        var handler = new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            ConnectTimeout = TimeSpan.FromSeconds(15),
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
        };
        // Overenie certifikátu servera ostáva zapnuté: reťaz musí viesť k certifikátom NCZI nainštalovaným vo Windows.
        handler.SslOptions.EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13;
        handler.SslOptions.ClientCertificates = [clientCertificate];
        handler.SslOptions.LocalCertificateSelectionCallback = (_, _, _, _, _) => clientCertificate;
        _client = new HttpClient(handler) { Timeout = timeout ?? TimeSpan.FromSeconds(60) };
        _client.DefaultRequestHeaders.UserAgent.ParseAdd("eZdravieDiagnostika/" + (typeof(HttpNzisTransport).Assembly.GetName().Version?.ToString(3) ?? "0"));
    }

    public async Task<string> PostSoapAsync(Uri address, string action, string envelope, CancellationToken cancellationToken)
    {
        using var content = new StringContent(envelope, Encoding.UTF8);
        content.Headers.ContentType = MediaTypeHeaderValue.Parse($"application/soap+xml; charset=utf-8; action=\"{action}\"");
        using var response = await _client.PostAsync(address, content, cancellationToken).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (response.IsSuccessStatusCode || body.TrimStart().StartsWith('<'))
            return body;
        throw new NzisServiceException($"Server {address.Host} odpovedal HTTP {(int)response.StatusCode} {response.ReasonPhrase}.", ((int)response.StatusCode).ToString());
    }

    public void Dispose() => _client.Dispose();
}
