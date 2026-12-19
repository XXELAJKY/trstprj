using System.Globalization;
using EzDiag.Core.Card;
using EzDiag.Core.Platform;

namespace EzDiag.Core.Checks;

/// <summary>Čítačka kariet pripojená a karta vložená (PC/SC). PIN sa v tejto kontrole nepýta.</summary>
public sealed class SmartCardReaderCheck(ISmartCardReaders readers) : CheckBase
{
    public override string Id => "card:reader";
    public override string Category => CheckCategory.CardAndReader;
    public override string Name => "Čítačka a vložená karta";

    public override Task<CheckResult> RunAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<SmartCardReaderState> list;
        try
        {
            list = readers.GetReaders();
        }
        catch (SmartCardServiceUnavailableException ex)
        {
            return Task.FromResult(Error("Nenašla sa žiadna čítačka kariet.",
                "Služba Inteligentná karta nebeží; Windows ju spúšťa až po pripojení čítačky. Pripojte čítačku a skontrolujte ovládač v Správcovi zariadení (Čítačky kariet Smart Card).",
                ex.Message));
        }

        if (list.Count == 0)
            return Task.FromResult(Error("Nenašla sa žiadna čítačka kariet.",
                "Pripojte čítačku, skontrolujte ovládač v Správcovi zariadení (Čítačky kariet Smart Card)."));

        var detail = string.Join(Environment.NewLine, list.Select(r =>
            $"{r.Name}: {(r.CardPresent ? "karta vložená" : "bez karty")}{(r.CardInUse ? ", používaná inou aplikáciou" : "")}{(r.Atr is null ? "" : ", ATR " + r.Atr)}"));
        var withCard = list.Where(r => r.CardPresent).ToList();
        if (withCard.Count == 0)
            return Task.FromResult(Warning($"Čítačka pripojená ({list.Count}), karta nie je vložená.",
                "Vložte kartu ePZP/ePNeZP a spustite kontrolu znova.", detail));
        if (withCard.Count > 1)
            return Task.FromResult(Warning($"Karta je vložená vo viacerých čítačkách ({withCard.Count}).",
                "Komponent NCZI vtedy hlási TooManyCertificatesFound. Nechajte vloženú len jednu kartu pracovníka.", detail));
        return Task.FromResult(Ok("Karta vložená v čítačke " + withCard[0].Name + ".", detail));
    }
}

/// <summary>
/// Autentifikačný certifikát pracovníka z karty v CurrentUser\My (Windows ho tam propaguje z karty cez minidriver).
/// Overí platnosť, reťaz k CA NCZI a OCSP. Súkromný kľúč sa nepoužije, takže sa PIN nepýta.
/// </summary>
public sealed class ProfessionalCertificateCheck(ICertificateStore store, IChainValidator chainValidator, ITimeSource time) : CheckBase
{
    public override string Id => "card:cert";
    public override string Category => CheckCategory.CardAndReader;
    public override string Name => "Autentifikačný certifikát pracovníka (ePZP/ePNeZP)";

    public override Task<CheckResult> RunAsync(CancellationToken cancellationToken)
    {
        var found = ProfessionalCertificateFinder.Find(store.GetPersonalCertificates());
        if (found.Count == 0)
            return Task.FromResult(Error("Certifikát pracovníka sa nenašiel.",
                "Vložte kartu. Ak je vložená, chýba minidriver karty alebo služba Šírenie certifikátov (CertPropSvc) nepreniesla certifikát do úložiska používateľa."));

        var now = time.UtcNow;
        var valid = found.Where(f => f.Certificate.NotBefore.ToUniversalTime() <= now.UtcDateTime && f.Certificate.NotAfter.ToUniversalTime() >= now.UtcDateTime).ToList();
        var detail = string.Join(Environment.NewLine + Environment.NewLine, found.Select(Describe));

        if (valid.Count == 0)
            return Task.FromResult(Error("Certifikát pracovníka je mimo doby platnosti.",
                "Karta má expirovaný certifikát. Pracovník musí požiadať o novú kartu alebo obnovu certifikátu.", detail));

        // Viac platných kariet zároveň: CryptoController zlyhá s TooManyCertificatesFound.
        var distinctCards = valid.Select(v => v.Certificate.Thumbprint).Distinct().Count();
        if (distinctCards > 1)
            return Task.FromResult(Warning($"Našlo sa {distinctCards} platných certifikátov pracovníkov.",
                "Komponent NCZI vtedy odmietne prihlásenie (TooManyCertificatesFound). Vyberte nepotrebné karty alebo zmažte staré certifikáty z úložiska používateľa.", detail));

        var pc = valid[0];
        var chain = chainValidator.Validate(pc.Certificate, checkRevocation: true);
        var chainText = "Reťaz: " + string.Join(" ← ", chain.ChainSubjects.Select(ShortCn))
            + (chain.Problems.Count > 0 ? Environment.NewLine + "Problémy: " + string.Join("; ", chain.Problems) : "");
        detail = detail + Environment.NewLine + chainText;

        var who = $"{ShortCn(pc.Certificate.Subject)}, {pc.KindDisplay}";
        if (!pc.Certificate.HasPrivateKey)
            return Task.FromResult(Warning($"Certifikát nájdený ({who}), ale bez súkromného kľúča.",
                "Windows nevidí kľúč na karte: skontrolujte minidriver karty (SafeNet / IDPrime) a vložte kartu znova.", detail));

        if (!chain.IsValid)
        {
            var revocationOnly = chain.Problems.All(p => p.StartsWith("RevocationStatusUnknown", StringComparison.Ordinal) || p.StartsWith("OfflineRevocation", StringComparison.Ordinal));
            return Task.FromResult(revocationOnly
                ? Warning($"Certifikát nájdený ({who}), stav zrušenia sa nedá overiť.", "Overte dostupnosť ocsp.infra.npz.sk a pki.infra.npz.sk (časť Dostupnosť služieb).", detail)
                : Error($"Certifikát nájdený ({who}), ale reťaz certifikátov nie je platná.", "Skontrolujte certifikáty CA NCZI vyššie. Ak sú v poriadku, certifikát môže byť zrušený.", detail));
        }

        var days = (pc.Certificate.NotAfter.ToUniversalTime() - now.UtcDateTime).TotalDays;
        var summary = $"{who}, ID {pc.Identifier ?? "?"}, platný do {pc.Certificate.NotAfter.ToString("d.M.yyyy", CultureInfo.InvariantCulture)}.";
        if (days < 30)
            return Task.FromResult(Warning(summary, $"Certifikát vyprší o {Math.Floor(days)} dní, pracovník by mal požiadať o obnovu.", detail));
        return Task.FromResult(Ok(summary, detail));
    }

    private static string Describe(ProfessionalCertificate pc) =>
        $"Subjekt: {pc.Certificate.Subject}{Environment.NewLine}" +
        $"Vydavateľ: {pc.Certificate.Issuer}{Environment.NewLine}" +
        $"Typ: {pc.KindDisplay}, identifikátor: {pc.Identifier ?? "nenájdený"}{Environment.NewLine}" +
        $"Platnosť: {pc.Certificate.NotBefore:d.M.yyyy} – {pc.Certificate.NotAfter:d.M.yyyy}, súkromný kľúč: {(pc.Certificate.HasPrivateKey ? "áno" : "nie")}{Environment.NewLine}" +
        $"Odtlačok: {pc.Certificate.Thumbprint}";

    internal static string ShortCn(string subject)
    {
        foreach (var part in subject.Split(',', StringSplitOptions.TrimEntries))
            if (part.StartsWith("CN=", StringComparison.OrdinalIgnoreCase))
                return part[3..].Trim('"');
        return subject;
    }
}
