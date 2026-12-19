using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using EzDiag.Core.Card;
using EzDiag.Core.Checks;
using EzDiag.Core.Environments;
using EzDiag.Core.Platform;
using EzDiag.Core.Reporting;

namespace EzDiag.Core.Tests;

public class EnvironmentTests
{
    [Theory]
    [MemberData(nameof(AllCas))]
    public void Bundled_certificate_matches_thumbprint(CaCertificate ca)
    {
        using var cert = BundledCertificates.Load(ca);
        Assert.Equal(ca.Thumbprint, cert.Thumbprint, ignoreCase: true);
    }

    public static TheoryData<CaCertificate> AllCas()
    {
        var data = new TheoryData<CaCertificate>();
        foreach (var e in EnvironmentProfile.All)
            foreach (var ca in e.CaCertificates)
                data.Add(ca);
        return data;
    }

    [Fact]
    public void Prod_has_seven_cas_like_testprojekt() => Assert.Equal(7, EnvironmentProfile.Prod.CaCertificates.Count);
}

public class CaCertificateCheckTests
{
    [Fact]
    public async Task Missing_ca_is_error_with_fix_that_installs_it()
    {
        var store = new FakeCertStore();
        var ca = EnvironmentProfile.Prod.CaCertificates[1];
        var check = new CaCertificateCheck(ca, store);

        var r = await check.RunAsync(default);
        Assert.Equal(CheckStatus.Error, r.Status);
        Assert.NotNull(r.Fix);

        var outcome = await r.Fix!.ApplyAsync(default);
        Assert.True(outcome.Success);
        Assert.Equal(CheckStatus.Ok, (await check.RunAsync(default)).Status);
    }
}

public class SystemCheckTests
{
    [Fact]
    public async Task Stopped_scard_service_is_error_and_fix_starts_it()
    {
        var svc = new FakeServices(new ServiceInfo(ServiceState.Stopped, ServiceStartKind.Disabled));
        var r = await new SmartCardServiceCheck(svc).RunAsync(default);
        Assert.Equal(CheckStatus.Error, r.Status);
        Assert.True(r.Fix!.RequiresAdmin);
        Assert.True((await r.Fix.ApplyAsync(default)).Success);
    }

    [Fact]
    public async Task Stopped_manual_scard_service_is_only_warning()
    {
        var svc = new FakeServices(new ServiceInfo(ServiceState.Stopped, ServiceStartKind.Manual));
        Assert.Equal(CheckStatus.Warning, (await new SmartCardServiceCheck(svc).RunAsync(default)).Status);
    }

    [Fact]
    public async Task Pin_fix_needs_both_registry_views_on_64bit()
    {
        var reg = new FakeRegistry();
        reg.Values[(RegistryViewKind.Registry64, PinFixRegistryCheck.SubKey, PinFixRegistryCheck.ValueName)] = 28800;
        var check = new PinFixRegistryCheck(reg, is64BitOs: true);
        var r = await check.RunAsync(default);
        Assert.Equal(CheckStatus.Warning, r.Status);
        Assert.Contains("32-bit", r.Summary);

        await r.Fix!.ApplyAsync(default);
        Assert.Equal(CheckStatus.Ok, (await check.RunAsync(default)).Status);
    }

    [Fact]
    public async Task Installed_app_found_in_wow6432_view()
    {
        var reg = new FakeRegistry();
        reg.SubKeys[(RegistryViewKind.Registry32, InstalledApplicationCheck.UninstallKey)] = ["{X}"];
        reg.Values[(RegistryViewKind.Registry32, InstalledApplicationCheck.UninstallKey + "\\{X}", "DisplayName")] = "PPP Klient";
        reg.Values[(RegistryViewKind.Registry32, InstalledApplicationCheck.UninstallKey + "\\{X}", "DisplayVersion")] = "3.1.0";
        var r = await new InstalledApplicationCheck(reg, "PPP Klient", "x").RunAsync(default);
        Assert.Equal(CheckStatus.Ok, r.Status);
        Assert.Contains("3.1.0", r.Summary);
    }

    [Theory]
    [InlineData(30, CheckStatus.Ok)]
    [InlineData(-150, CheckStatus.Warning)]
    [InlineData(400, CheckStatus.Error)]
    public async Task Time_skew_thresholds(int skewSeconds, CheckStatus expected)
    {
        var now = new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);
        var time = new FakeTime(now, () => now.AddSeconds(-skewSeconds));
        Assert.Equal(expected, (await new SystemTimeCheck(time).RunAsync(default)).Status);
    }

    [Fact]
    public void Ntp_timestamp_parsed()
    {
        var packet = new byte[48];
        // 2026-01-01T00:00:00Z = 3976214400 s od 1900
        var secs = 3976214400u;
        packet[40] = (byte)(secs >> 24); packet[41] = (byte)(secs >> 16); packet[42] = (byte)(secs >> 8); packet[43] = (byte)secs;
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), Ntp.ParseTransmitTimestamp(packet));
    }
}

public class CardTests
{
    internal static X509Certificate2 MakeCert(string subject, bool clientAuth = true, int days = 365, string? upn = null)
    {
        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest(subject, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, false));
        var eku = new OidCollection { new Oid(clientAuth ? ProfessionalCertificateFinder.ClientAuthenticationEku : "1.3.6.1.5.5.7.3.4") };
        req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(eku, false));
        if (upn is not null)
        {
            var san = new SubjectAlternativeNameBuilder();
            san.AddUserPrincipalName(upn);
            req.CertificateExtensions.Add(san.Build());
        }
        return req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(days));
    }

    private const string HealthSubject = "SERIALNUMBER=12345678901, CN=MUDr. Test Testovaci, OU=P12345, OU=Zdravotnicky pracovnik, O=NCZI, C=SK";

    [Fact]
    public void Finds_health_professional_and_reads_serialnumber()
    {
        var found = ProfessionalCertificateFinder.Find([MakeCert(HealthSubject), MakeCert("CN=Iny, O=Firma, C=SK")]);
        var pc = Assert.Single(found);
        Assert.Equal(ProfessionalKind.Health, pc.Kind);
        Assert.Equal("12345678901", pc.Identifier);
    }

    [Fact]
    public void Non_health_professional_matched()
    {
        Assert.Equal(ProfessionalKind.NonHealth,
            ProfessionalCertificateFinder.ClassifySubject("CN=A B, OU=X1, OU=Nezdravotnicky pracovnik, O=NCZI, C=SK"));
    }

    [Fact]
    public void Certificate_without_client_auth_eku_ignored() =>
        Assert.Empty(ProfessionalCertificateFinder.Find([MakeCert(HealthSubject, clientAuth: false)]));

    [Fact]
    public void Identifier_falls_back_to_upn()
    {
        var cert = MakeCert("CN=MUDr. Test, OU=P1, OU=Zdravotnicky pracovnik, O=NCZI, C=SK", upn: "99887766@npz.sk");
        Assert.Equal("99887766", ProfessionalCertificateFinder.ExtractIdentifier(cert));
    }

    [Fact]
    public async Task Professional_certificate_check_ok_and_expiring_warning()
    {
        var now = DateTimeOffset.UtcNow;
        var store = new FakeCertStore();
        store.Personal.Add(MakeCert(HealthSubject));
        var ok = await new ProfessionalCertificateCheck(store, new FakeChain(true), new FakeTime(now, () => now)).RunAsync(default);
        Assert.Equal(CheckStatus.Ok, ok.Status);
        Assert.Contains("12345678901", ok.Summary);

        store.Personal.Clear();
        store.Personal.Add(MakeCert(HealthSubject, days: 10));
        var soon = await new ProfessionalCertificateCheck(store, new FakeChain(true), new FakeTime(now, () => now)).RunAsync(default);
        Assert.Equal(CheckStatus.Warning, soon.Status);
    }

    [Fact]
    public async Task No_certificate_is_error()
    {
        var now = DateTimeOffset.UtcNow;
        var r = await new ProfessionalCertificateCheck(new FakeCertStore(), new FakeChain(true), new FakeTime(now, () => now)).RunAsync(default);
        Assert.Equal(CheckStatus.Error, r.Status);
    }

    [Fact]
    public async Task Reader_states()
    {
        Assert.Equal(CheckStatus.Error, (await new SmartCardReaderCheck(new FakeReaders(() => [])).RunAsync(default)).Status);
        Assert.Equal(CheckStatus.Warning, (await new SmartCardReaderCheck(new FakeReaders(() => [new("R1", false, false, null)])).RunAsync(default)).Status);
        Assert.Equal(CheckStatus.Ok, (await new SmartCardReaderCheck(new FakeReaders(() => [new("R1", true, false, "3B")])).RunAsync(default)).Status);
        Assert.Equal(CheckStatus.Error, (await new SmartCardReaderCheck(new FakeReaders(() => throw new SmartCardServiceUnavailableException("x"))).RunAsync(default)).Status);
    }
}

public class RunnerAndReportTests
{
    private sealed class Throwing : CheckBase
    {
        public override string Id => "t";
        public override string Category => CheckCategory.System;
        public override string Name => "Padá";
        public override Task<CheckResult> RunAsync(CancellationToken ct) => throw new InvalidOperationException("bum");
    }

    [Fact]
    public async Task Exception_in_check_becomes_error_result()
    {
        var results = await new CheckRunner().RunAsync([new Throwing()]);
        Assert.Equal(CheckStatus.Error, Assert.Single(results).Status);
        Assert.Contains("bum", results[0].Summary);
    }

    [Fact]
    public void Report_text_and_json_contain_results()
    {
        var report = new DiagnosticReport(DateTimeOffset.Now, "PROD", "PC1", "DOM\\user", "Windows", false, "0.1.0",
        [
            new("a", CheckCategory.Certificates, "Certifikát X", CheckStatus.Error, "Chýba.", Hint: "Nainštalujte."),
            new("b", CheckCategory.System, "Čas", CheckStatus.Ok, "OK"),
        ]);
        var text = ReportWriter.ToText(report);
        Assert.Contains("[CHYBA] Certifikát X: Chýba.", text);
        Assert.Contains("Odporúčanie: Nainštalujte.", text);
        var json = ReportWriter.ToJson(report);
        Assert.Contains("\"status\": \"Error\"", json);
        Assert.Contains("Certifikát X", json);
        Assert.Equal(CheckStatus.Error, report.Overall);
    }

    [Fact]
    public void Catalog_builds_for_both_environments()
    {
        var store = new FakeCertStore();
        var platform = new PlatformServices(store, new FakeRegistry(), new FakeServices(new(ServiceState.Running, ServiceStartKind.Automatic)),
            new FakeReaders(() => []), new DefaultNetworkProbe(), new FakeTime(DateTimeOffset.UtcNow, () => DateTimeOffset.UtcNow),
            new FakeChain(true), new FakeHost());
        foreach (var env in EnvironmentProfile.All)
        {
            var checks = CheckCatalog.Build(env, platform);
            Assert.Equal(checks.Count, checks.Select(c => c.Id).Distinct().Count());
        }
    }

    private sealed class FakeHost : IHostInfo
    {
        public string MachineName => "PC";
        public string UserName => "u";
        public string OsDescription => "os";
        public bool IsElevated => false;
    }
}
