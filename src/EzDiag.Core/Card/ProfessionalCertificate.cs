using System.Formats.Asn1;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;

namespace EzDiag.Core.Card;

public enum ProfessionalKind
{
    /// <summary>Zdravotnícky pracovník (ePZP).</summary>
    Health,
    /// <summary>Nezdravotnícky pracovník (ePNeZP).</summary>
    NonHealth,
}

public sealed record ProfessionalCertificate(X509Certificate2 Certificate, ProfessionalKind Kind, string? Identifier)
{
    /// <summary>Identifikátor pracovníka v JRÚZ, ktorým sa volá DajZPr_v1 (rovnako ako CertificateSubjectParser v TestProjekte).</summary>
    public string? JruzId => ProfessionalCertificateFinder.ExtractJruzId(Certificate) ?? Identifier;

    public string HolderName => Certificate.GetNameInfo(X509NameType.SimpleName, false);

    public string KindDisplay => Kind == ProfessionalKind.Health ? "zdravotnícky pracovník (ePZP)" : "nezdravotnícky pracovník (ePNeZP)";
}

/// <summary>
/// Výber autentifikačného certifikátu pracovníka rovnako ako Iam.Client.CryptoController
/// (CertificatesHelper.FindSuitableCertificate) a špecifikácia x070E 3.2.3, kap. 8.1.1.1:
/// subjekt podľa regulárneho výrazu, EKU 1.3.6.1.5.5.7.3.2 a KeyUsage DigitalSignature alebo KeyEncipherment.
/// </summary>
public static partial class ProfessionalCertificateFinder
{
    public const string ClientAuthenticationEku = "1.3.6.1.5.5.7.3.2";
    private const string SerialNumberOid = "2.5.4.5";
    private const string UpnOid = "1.3.6.1.4.1.311.20.2.3";

    // Vzory sú prevzaté doslova zo špecifikácie / CryptoControllera, aby sa výber certifikátu správal rovnako.
    [GeneratedRegex("^.*OU=[a-z,A-Z,0-9,-,_, \\\"]+,\\sOU=Zdravotnicky\\spracovnik,\\sO=NCZI,\\sC=SK$", RegexOptions.IgnoreCase)]
    private static partial Regex HealthSubject();

    [GeneratedRegex("^.*OU=[a-z,A-Z,0-9,-,_, \\\"]+,\\sOU=Nez?dravotnicky\\spracovnik,\\sO=NCZI,\\sC=SK$", RegexOptions.IgnoreCase)]
    private static partial Regex NonHealthSubject();

    public static IReadOnlyList<ProfessionalCertificate> Find(IEnumerable<X509Certificate2> certificates)
    {
        var result = new List<ProfessionalCertificate>();
        foreach (var cert in certificates)
        {
            var kind = ClassifySubject(cert.Subject);
            if (kind is null || !HasAuthenticationUsage(cert))
                continue;
            result.Add(new ProfessionalCertificate(cert, kind.Value, ExtractIdentifier(cert)));
        }
        return result;
    }

    public static ProfessionalKind? ClassifySubject(string subject)
    {
        if (HealthSubject().IsMatch(subject))
            return ProfessionalKind.Health;
        if (NonHealthSubject().IsMatch(subject))
            return ProfessionalKind.NonHealth;
        return null;
    }

    public static bool HasAuthenticationUsage(X509Certificate2 cert)
    {
        var ku = cert.Extensions.OfType<X509KeyUsageExtension>().FirstOrDefault();
        var eku = cert.Extensions.OfType<X509EnhancedKeyUsageExtension>().FirstOrDefault();
        if (ku is null || eku is null)
            return false;
        if ((ku.KeyUsages & (X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment)) == 0)
            return false;
        return eku.EnhancedKeyUsages.Cast<System.Security.Cryptography.Oid>().Any(o => o.Value == ClientAuthenticationEku);
    }

    /// <summary>
    /// Identifikátor pracovníka ako ho vracia CryptoController.GetProfessionalIdentifier:
    /// atribút SERIALNUMBER (2.5.4.5) zo subjektu, inak časť UPN pred zavináčom.
    /// </summary>
    public static string? ExtractIdentifier(X509Certificate2 cert)
    {
        foreach (var rdn in cert.SubjectName.EnumerateRelativeDistinguishedNames())
        {
            if (rdn.GetSingleElementType().Value == SerialNumberOid)
            {
                var value = rdn.GetSingleElementValue();
                if (!string.IsNullOrWhiteSpace(value))
                    return value.Trim();
            }
        }

        var upn = ReadUpn(cert);
        if (!string.IsNullOrEmpty(upn))
        {
            var at = upn.IndexOf('@');
            return at > 0 ? upn[..at] : upn;
        }
        return null;
    }

    /// <summary>
    /// TestProjekt (CertificateSubjectParser) berie číslice z prvej časti subjektu, napr. „CN=Meno Priezvisko 12345678901“.
    /// </summary>
    public static string? ExtractJruzId(X509Certificate2 cert)
    {
        var first = cert.Subject.Split(',')[0];
        var digits = new string(first.Where(char.IsAsciiDigit).ToArray());
        return digits.Length > 0 ? digits : null;
    }

    private static string? ReadUpn(X509Certificate2 cert)
    {
        var san = cert.Extensions["2.5.29.17"];
        if (san is null)
            return null;
        try
        {
            var reader = new AsnReader(san.RawData, AsnEncodingRules.DER);
            var names = reader.ReadSequence();
            while (names.HasData)
            {
                var tag = names.PeekTag();
                if (tag.HasSameClassAndValue(new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true)))
                {
                    var other = names.ReadSequence(tag);
                    var oid = other.ReadObjectIdentifier();
                    var explicitValue = other.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true));
                    if (oid == UpnOid)
                        return explicitValue.ReadCharacterString(UniversalTagNumber.UTF8String);
                }
                else
                {
                    names.ReadEncodedValue();
                }
            }
        }
        catch (AsnContentException)
        {
        }
        return null;
    }
}
