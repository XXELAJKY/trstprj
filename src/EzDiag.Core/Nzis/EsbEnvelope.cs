using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Xml;

namespace EzDiag.Core.Nzis;

/// <summary>
/// Zostaví SOAP 1.2 správu pre službu ESB so zabezpečením podľa špecifikácie NZIS x070E 3.2.3, kap. 6.4.7
/// (rovnaký tvar ako WCF väzba IssuedTokenForCertificate s odvodenými kľúčmi a rozložením Strict):
/// Timestamp, EncryptedKey, DerivedKeyToken z neho, SAML token, DerivedKeyToken z proof key,
/// primárny podpis HMAC-SHA1 a potvrdzujúci podpis. Telo sa podpisuje, nešifruje.
/// </summary>
public sealed class EsbEnvelopeBuilder
{
    private const int DerivedKeyLength = 24;
    private const int SymmetricKeyLength = 32; // Basic256

    private readonly Func<int, byte[]> _random;

    public EsbEnvelopeBuilder(Func<int, byte[]>? random = null)
    {
        _random = random ?? RandomNumberGenerator.GetBytes;
    }

    /// <summary>Symetrický kľúč poslednej zostavenej správy (ESB ním podpisuje odpoveď).</summary>
    public byte[]? LastSymmetricKey { get; private set; }

    public string Build(IssuedToken token, X509Certificate2 esbCertificate, Uri logicalAddress, string action, string bodyXml, DateTimeOffset now, Guid messageId)
    {
        var symmetricKey = _random(SymmetricKeyLength);
        LastSymmetricKey = symmetricKey;
        var nonce1 = _random(16);
        var nonce2 = _random(16);

        using var rsa = esbCertificate.GetRSAPublicKey() ?? throw new InvalidOperationException("Certifikát ESB nemá RSA kľúč.");
        var cipher = rsa.Encrypt(symmetricKey, RSAEncryptionPadding.OaepSHA1);
        var thumbprint = Convert.ToBase64String(esbCertificate.GetCertHash());

        var created = now.UtcDateTime;
        var ekId = "uuid-" + Guid.NewGuid().ToString("D") + "-1";
        var tokenRefValueType = token.IsSaml2 ? Ns.Saml20Id : Ns.Saml11AssertionId;
        var tokenType = token.IsSaml2 ? Ns.Saml20TokenType : Ns.Saml11TokenType;

        var xml = $"""
            <s:Envelope xmlns:s="{Ns.Soap12}" xmlns:a="{Ns.Addressing}" xmlns:u="{Ns.Wsu}"><s:Header><a:Action s:mustUnderstand="1" u:Id="_2">{action}</a:Action><a:MessageID u:Id="_3">urn:uuid:{messageId:D}</a:MessageID><a:ReplyTo u:Id="_4"><a:Address>{Ns.AnonymousAddress}</a:Address></a:ReplyTo><a:To s:mustUnderstand="1" u:Id="_5">{WsTrust.Esc(logicalAddress.ToString())}</a:To><o:Security s:mustUnderstand="1" xmlns:o="{Ns.Wsse}"><u:Timestamp u:Id="uuid-{Guid.NewGuid():D}-2"><u:Created>{Time(created)}</u:Created><u:Expires>{Time(created.AddMinutes(5))}</u:Expires></u:Timestamp><e:EncryptedKey Id="{ekId}" xmlns:e="{Ns.XmlEnc}"><e:EncryptionMethod Algorithm="{Ns.RsaOaepMgf1p}"><DigestMethod Algorithm="{Ns.DSigSha1}" xmlns="{Ns.DSig}"/></e:EncryptionMethod><KeyInfo xmlns="{Ns.DSig}"><o:SecurityTokenReference><o:KeyIdentifier ValueType="{Ns.ThumbprintSha1}" EncodingType="{Ns.Base64Binary}">{thumbprint}</o:KeyIdentifier></o:SecurityTokenReference></KeyInfo><e:CipherData><e:CipherValue>{Convert.ToBase64String(cipher)}</e:CipherValue></e:CipherData></e:EncryptedKey><c:DerivedKeyToken u:Id="_0" xmlns:c="{Ns.SecureConversation13}"><o:SecurityTokenReference k:TokenType="{Ns.EncryptedKeyTokenType}" xmlns:k="{Ns.Wsse11}"><o:Reference ValueType="{Ns.EncryptedKeyTokenType}" URI="#{ekId}"/></o:SecurityTokenReference><c:Offset>0</c:Offset><c:Length>{DerivedKeyLength}</c:Length><c:Nonce>{Convert.ToBase64String(nonce1)}</c:Nonce></c:DerivedKeyToken><c:DerivedKeyToken u:Id="_1" xmlns:c="{Ns.SecureConversation13}"><o:SecurityTokenReference k:TokenType="{tokenType}" xmlns:k="{Ns.Wsse11}"><o:KeyIdentifier ValueType="{tokenRefValueType}">{WsTrust.Esc(token.AssertionId)}</o:KeyIdentifier></o:SecurityTokenReference><c:Offset>0</c:Offset><c:Length>{DerivedKeyLength}</c:Length><c:Nonce>{Convert.ToBase64String(nonce2)}</c:Nonce></c:DerivedKeyToken></o:Security></s:Header><s:Body u:Id="_6">{bodyXml}</s:Body></s:Envelope>
            """.Trim();

        var doc = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        doc.LoadXml(xml);
        var ns = SoapXml.Namespaces(doc);
        var security = (XmlElement)doc.SelectSingleNode("/s:Envelope/s:Header/o:Security", ns)!;
        var timestamp = (XmlElement)security.SelectSingleNode("u:Timestamp", ns)!;
        var dkFromProof = (XmlElement)security.SelectSingleNode("*[@u:Id='_1']", ns)!;

        // SAML token presne tak, ako ho vydala STS, medzi oba DerivedKeyToken.
        security.InsertBefore(doc.ImportNode(token.TokenXml, deep: true), dkFromProof);

        var primaryKey = PSha1.DeriveKey(symmetricKey, nonce1, DerivedKeyLength);
        var endorsingKey = PSha1.DeriveKey(token.ProofKey, nonce2, DerivedKeyLength);

        var timestampId = timestamp.GetAttribute("Id", Ns.Wsu);
        var primary = Sign(doc, primaryKey, "_0", ["_6", "_2", "_3", "_4", "_5", timestampId], signatureId: "_7");
        security.AppendChild(primary);
        var endorsing = Sign(doc, endorsingKey, "_1", ["_7"], signatureId: null);
        security.AppendChild(endorsing);

        return doc.OuterXml;
    }

    private static XmlElement Sign(XmlDocument doc, byte[] key, string derivedKeyId, IEnumerable<string> ids, string? signatureId)
    {
        var signed = new WsuSignedXml(doc);
        signed.SignedInfo!.CanonicalizationMethod = SignedXml.XmlDsigExcC14NTransformUrl;
        foreach (var id in ids)
        {
            var reference = new Reference("#" + id) { DigestMethod = SignedXml.XmlDsigSHA1Url };
            reference.AddTransform(new XmlDsigExcC14NTransform());
            signed.AddReference(reference);
        }

        var str = doc.CreateElement("o", "SecurityTokenReference", Ns.Wsse);
        var r = doc.CreateElement("o", "Reference", Ns.Wsse);
        r.SetAttribute("ValueType", Ns.DerivedKeyValueType);
        r.SetAttribute("URI", "#" + derivedKeyId);
        str.AppendChild(r);
        var keyInfo = new KeyInfo();
        keyInfo.AddClause(new KeyInfoNode(str));
        signed.KeyInfo = keyInfo;
        if (signatureId is not null)
            signed.Signature.Id = signatureId;

        using var hmac = new HMACSHA1(key);
        signed.ComputeSignature(hmac);
        return (XmlElement)doc.ImportNode(signed.GetXml(), deep: true);
    }

    private static string Time(DateTime utc) => utc.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>SignedXml, ktorý nájde elementy aj podľa atribútu wsu:Id (WS-Security).</summary>
internal sealed class WsuSignedXml(XmlDocument doc) : SignedXml(doc)
{
    public override XmlElement? GetIdElement(XmlDocument? document, string idValue)
    {
        if (document is null)
            return null;
        foreach (XmlNode node in document.SelectNodes("//*")!)
        {
            if (node is XmlElement e && (e.GetAttribute("Id", Ns.Wsu) == idValue || e.GetAttribute("Id") == idValue))
                return e;
        }
        return null;
    }
}
