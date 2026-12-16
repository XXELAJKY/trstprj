using System.Security.Cryptography.X509Certificates;
using EzDiag.Core.Environments;
using EzDiag.Core.Platform;

namespace EzDiag.Core.Checks;

/// <summary>Je certifikát CA NCZI v úložisku Windows? (TestProjekt: Overenie systému → Certifikát …)</summary>
public sealed class CaCertificateCheck(CaCertificate ca, ICertificateStore store) : CheckBase
{
    public override string Id => "ca:" + ca.Thumbprint;
    public override string Category => CheckCategory.Certificates;
    public override string Name => "Certifikát " + ca.DisplayName;

    public override Task<CheckResult> RunAsync(CancellationToken cancellationToken)
    {
        var storeName = ca.Store == StoreName.Root ? "Dôveryhodné koreňové CA" : "Sprostredkujúce CA";
        var location = store.Find(ca.Thumbprint, ca.Store);
        if (location != CertificateLocation.NotFound)
        {
            var where = location == CertificateLocation.LocalMachine ? "počítač" : "používateľ";
            return Task.FromResult(Ok($"Nainštalovaný ({storeName}, {where}).", "Odtlačok SHA-1: " + ca.Thumbprint));
        }

        return Task.FromResult(Error(
            $"Chýba v úložisku „{storeName}“.",
            "Bez tohto certifikátu Windows neoverí kartu ani servery NZIS. Kliknite na Opraviť, certifikát je pribalený v aplikácii."
                + (ca.Store == StoreName.Root ? " Windows sa opýta na potvrdenie pridania koreňového certifikátu." : ""),
            "Odtlačok SHA-1: " + ca.Thumbprint,
            new InstallCaCertificateFix(ca, store)));
    }
}

public sealed class InstallCaCertificateFix(CaCertificate ca, ICertificateStore store) : IFixAction
{
    public string Label => "Nainštalovať certifikát " + ca.DisplayName;
    public bool RequiresAdmin => false;

    public Task<FixOutcome> ApplyAsync(CancellationToken cancellationToken)
    {
        using var cert = BundledCertificates.Load(ca);
        if (!string.Equals(cert.Thumbprint, ca.Thumbprint, StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(new FixOutcome(false, "Pribalený súbor nemá očakávaný odtlačok, inštalácia zrušená."));
        store.InstallForCurrentUser(cert, ca.Store);
        var ok = store.Find(ca.Thumbprint, ca.Store) != CertificateLocation.NotFound;
        return Task.FromResult(ok
            ? new FixOutcome(true, ca.DisplayName + " nainštalovaný.")
            : new FixOutcome(false, ca.DisplayName + " sa nepridal (potvrdili ste okno Windows?)."));
    }
}
