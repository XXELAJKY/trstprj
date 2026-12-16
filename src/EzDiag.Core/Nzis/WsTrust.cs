using System.Globalization;
using System.Xml;

namespace EzDiag.Core.Nzis;

/// <summary>Token pracovníka vydaný službou STS (ADFS) a kľúč, ktorým sa ním podpisujú správy.</summary>
public sealed record IssuedToken(
    XmlElement TokenXml,
    byte[] ProofKey,
    string AssertionId,
    bool IsSaml2,
    DateTimeOffset? Created,
    DateTimeOffset? Expires)
{
    /// <summary>Ako CryptoController: token sa nepoužije menej ako 5 minút pred koncom platnosti.</summary>
    public bool IsUsable(DateTimeOffset now) => Expires is null || Expires.Value - now > TimeSpan.FromMinutes(5);
}

public sealed class NzisServiceException(string message, string? code = null, Exception? inner = null) : Exception(message, inner)
{
    public string? Code { get; } = code;
}

/// <summary>
/// Žiadosť o token (WS-Trust February 2005) na koncový bod ADFS „Trust/2005/CertificateTransport/“.
/// Zodpovedá tomu, čo posiela Iam.Client.CryptoController (SecurityTokenServiceClient):
/// symetrický kľúč 256 bitov, entropia zo strany servera, klient sa preukazuje certifikátom karty v TLS.
/// </summary>
public static class WsTrust
{
    public const string CertificateTransportPath = "Trust/2005/CertificateTransport/";

    public static Uri IssuerUri(Uri stsBase) => new(stsBase, CertificateTransportPath);

    public static string BuildIssueRequest(Uri issuer, string appliesTo, Guid messageId, Guid context)
    {
        // AppliesTo nesie adresu cieľovej služby ako EndpointAddress (Uri.ToString pridá lomku na konci).
        var target = new Uri(appliesTo).ToString();
        return $"""
            <s:Envelope xmlns:s="{Ns.Soap12}" xmlns:a="{Ns.Addressing}"><s:Header><a:Action s:mustUnderstand="1">{Ns.Trust2005IssueAction}</a:Action><a:MessageID>urn:uuid:{messageId:D}</a:MessageID><a:ReplyTo><a:Address>{Ns.AnonymousAddress}</a:Address></a:ReplyTo><a:To s:mustUnderstand="1">{Esc(issuer.ToString())}</a:To></s:Header><s:Body><t:RequestSecurityToken Context="uuid-{context:D}" xmlns:t="{Ns.Trust2005}"><wsp:AppliesTo xmlns:wsp="{Ns.Policy2004}"><a:EndpointReference><a:Address>{Esc(target)}</a:Address></a:EndpointReference></wsp:AppliesTo><t:KeySize>256</t:KeySize><t:KeyType>{Ns.Trust2005SymmetricKey}</t:KeyType><t:RequestType>{Ns.Trust2005Issue}</t:RequestType></t:RequestSecurityToken></s:Body></s:Envelope>
            """.Trim();
    }

    public static IssuedToken ParseIssueResponse(string soap)
    {
        var doc = SoapXml.Load(soap);
        SoapXml.ThrowIfFault(doc, "Služba prihlasovania (STS)");
        var ns = SoapXml.Namespaces(doc);

        var rstr = doc.SelectSingleNode("//t:RequestSecurityTokenResponse", ns) as XmlElement
            ?? throw new NzisServiceException("Odpoveď služby prihlasovania neobsahuje RequestSecurityTokenResponse.");

        var token = rstr.SelectSingleNode("t:RequestedSecurityToken/*", ns) as XmlElement
            ?? throw new NzisServiceException("Odpoveď služby prihlasovania neobsahuje token.");

        var keyIdentifier = rstr.SelectSingleNode("t:RequestedAttachedReference/o:SecurityTokenReference/o:KeyIdentifier", ns) as XmlElement;
        string? assertionId = keyIdentifier?.InnerText.Trim();
        var isSaml2 = keyIdentifier?.GetAttribute("ValueType") == Ns.Saml20Id;
        if (string.IsNullOrEmpty(assertionId))
        {
            // Nezašifrovaný token: identifikátor priamo z elementu Assertion.
            assertionId = token.GetAttribute("AssertionID");
            if (string.IsNullOrEmpty(assertionId))
            {
                assertionId = token.GetAttribute("ID");
                isSaml2 = !string.IsNullOrEmpty(assertionId);
            }
        }
        if (string.IsNullOrEmpty(assertionId))
            throw new NzisServiceException("V odpovedi služby prihlasovania chýba identifikátor tokenu (SAMLAssertionID).");

        var secret = rstr.SelectSingleNode("t:RequestedProofToken/t:BinarySecret", ns)?.InnerText;
        if (string.IsNullOrWhiteSpace(secret))
        {
            var proof = rstr.SelectSingleNode("t:RequestedProofToken/*", ns);
            throw new NzisServiceException(proof is null
                ? "Odpoveď služby prihlasovania neobsahuje kľúč tokenu (RequestedProofToken)."
                : $"Nepodporovaný tvar kľúča tokenu: {proof.LocalName}.");
        }

        return new IssuedToken(
            token,
            Convert.FromBase64String(secret.Trim()),
            assertionId,
            isSaml2,
            ParseTime(rstr.SelectSingleNode("t:Lifetime/u:Created", ns)?.InnerText),
            ParseTime(rstr.SelectSingleNode("t:Lifetime/u:Expires", ns)?.InnerText));
    }

    private static DateTimeOffset? ParseTime(string? value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t) ? t : null;

    internal static string Esc(string s) => System.Security.SecurityElement.Escape(s);
}

internal static class SoapXml
{
    public static XmlDocument Load(string xml)
    {
        var doc = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        try
        {
            using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            doc.Load(reader);
        }
        catch (XmlException ex)
        {
            throw new NzisServiceException("Odpoveď nie je platné XML: " + ex.Message, inner: ex);
        }
        return doc;
    }

    public static XmlNamespaceManager Namespaces(XmlDocument doc)
    {
        var ns = new XmlNamespaceManager(doc.NameTable);
        ns.AddNamespace("s", Ns.Soap12);
        ns.AddNamespace("s11", "http://schemas.xmlsoap.org/soap/envelope/");
        ns.AddNamespace("a", Ns.Addressing);
        ns.AddNamespace("t", Ns.Trust2005);
        ns.AddNamespace("o", Ns.Wsse);
        ns.AddNamespace("u", Ns.Wsu);
        ns.AddNamespace("m", Ns.EhtalkMessage);
        ns.AddNamespace("j", Ns.Jruz);
        return ns;
    }

    public static void ThrowIfFault(XmlDocument doc, string who)
    {
        var ns = Namespaces(doc);
        var fault = doc.SelectSingleNode("/s:Envelope/s:Body/s:Fault", ns);
        if (fault is not null)
        {
            var reason = fault.SelectSingleNode("s:Reason/s:Text", ns)?.InnerText?.Trim();
            var code = fault.SelectSingleNode("s:Code/s:Subcode/s:Value", ns)?.InnerText?.Trim()
                ?? fault.SelectSingleNode("s:Code/s:Value", ns)?.InnerText?.Trim();
            throw new NzisServiceException($"{who} vrátila chybu: {reason ?? "(bez popisu)"}", code);
        }
        var fault11 = doc.SelectSingleNode("/s11:Envelope/s11:Body/s11:Fault", ns);
        if (fault11 is not null)
        {
            var reason = fault11.SelectSingleNode("faultstring")?.InnerText?.Trim();
            throw new NzisServiceException($"{who} vrátila chybu: {reason ?? "(bez popisu)"}", fault11.SelectSingleNode("faultcode")?.InnerText?.Trim());
        }
    }
}
