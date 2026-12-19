using EzDiag.Core.Platform;

namespace EzDiag.Core.Checks;

/// <summary>Služba Windows „Inteligentná karta“ (SCardSvr) musí bežať, inak Windows kartu nevidí.</summary>
public sealed class SmartCardServiceCheck(IServiceManager services) : CheckBase
{
    public const string ServiceName = "SCardSvr";
    public override string Id => "svc:scardsvr";
    public override string Category => CheckCategory.CardAndReader;
    public override string Name => "Služba Inteligentná karta (SCardSvr)";

    public override Task<CheckResult> RunAsync(CancellationToken cancellationToken)
    {
        var info = services.Get(ServiceName);
        var start = info.StartKind switch
        {
            ServiceStartKind.Automatic => "automaticky",
            ServiceStartKind.Manual => "manuálne",
            ServiceStartKind.Disabled => "zakázaná",
            _ => "neznámy",
        };
        var fix = new StartServiceFix(services, ServiceName);
        return Task.FromResult(info.State switch
        {
            ServiceState.Running when info.StartKind == ServiceStartKind.Disabled
                => Warning("Beží, ale je zakázaná a po reštarte sa nespustí.", "Nastavte typ spustenia na Automaticky.", fix: fix),
            ServiceState.Running => Ok($"Beží (spúšťanie: {start})."),
            ServiceState.StartPending => Ok("Spúšťa sa."),
            ServiceState.NotInstalled => Error("Služba nie je v systéme.", "Windows bez služby SCardSvr nevie pracovať s čipovými kartami. Skontrolujte edíciu a integritu Windows."),
            // Od Windows 8 má SCardSvr spúšťanie „manuálne (spúšťač)“: Windows ju spustí až po pripojení čítačky.
            ServiceState.Stopped when info.StartKind == ServiceStartKind.Manual => Warning(
                "Nebeží. Windows ju spúšťa automaticky po pripojení čítačky.",
                "Ak je čítačka pripojená a služba stále nebeží, spustite ju (Opraviť, vyžaduje práva správcu).",
                fix: fix),
            _ => Error($"Nebeží (spúšťanie: {start}).", "Bez služby Windows nevidí čítačku ani kartu. Opraviť ju spustí (vyžaduje práva správcu).", fix: fix),
        });
    }
}

public sealed class StartServiceFix(IServiceManager services, string serviceName) : IFixAction
{
    public string Label => $"Spustiť službu {serviceName}";
    public bool RequiresAdmin => true;

    public Task<FixOutcome> ApplyAsync(CancellationToken cancellationToken)
    {
        services.EnableAndStart(serviceName);
        var state = services.Get(serviceName).State;
        return Task.FromResult(state is ServiceState.Running or ServiceState.StartPending
            ? new FixOutcome(true, $"Služba {serviceName} beží.")
            : new FixOutcome(false, $"Služba {serviceName} sa nespustila (stav {state})."));
    }
}

/// <summary>
/// Úprava registra proti opakovanému zadávaniu PIN (CardDisconnectPowerDownDelay = 28800),
/// ktorú robí inštalátor TestProjektu (PinFix64/PinFix32). Na 64-bit OS v oboch pohľadoch registra.
/// </summary>
public sealed class PinFixRegistryCheck(IRegistry registry, bool is64BitOs) : CheckBase
{
    public const string SubKey = @"Software\Microsoft\Cryptography\Calais";
    public const string ValueName = "CardDisconnectPowerDownDelay";
    public const int RecommendedValue = 28800;

    public override string Id => "reg:pinfix";
    public override string Category => CheckCategory.CardAndReader;
    public override string Name => "Úprava registra proti opakovanému zadávaniu PIN";

    internal IReadOnlyList<RegistryViewKind> Views => is64BitOs ? [RegistryViewKind.Registry64, RegistryViewKind.Registry32] : [RegistryViewKind.Registry32];

    public override Task<CheckResult> RunAsync(CancellationToken cancellationToken)
    {
        var missing = new List<string>();
        var values = new List<string>();
        foreach (var view in Views)
        {
            var value = registry.GetValue(RegistryHiveKind.LocalMachine, view, SubKey, ValueName);
            var label = view == RegistryViewKind.Registry64 ? "64-bit" : "32-bit";
            if (value is null)
                missing.Add(label);
            else
                values.Add($"{label}: {value}");
        }

        var detail = $@"HKLM\{SubKey}\{ValueName}" + (values.Count > 0 ? " (" + string.Join(", ", values) + ")" : "");
        if (missing.Count == 0)
            return Task.FromResult(Ok("Nastavená.", detail));

        return Task.FromResult(Warning(
            "Chýba (" + string.Join(", ", missing) + " register).",
            "Karta sa po chvíli nečinnosti vypne a aplikácie pýtajú PIN znova. Opraviť zapíše hodnotu 28800 (vyžaduje práva správcu).",
            detail,
            new PinFixRegistryFix(registry, Views)));
    }
}

public sealed class PinFixRegistryFix(IRegistry registry, IReadOnlyList<RegistryViewKind> views) : IFixAction
{
    public string Label => "Zapísať CardDisconnectPowerDownDelay = 28800";
    public bool RequiresAdmin => true;

    public Task<FixOutcome> ApplyAsync(CancellationToken cancellationToken)
    {
        foreach (var view in views)
            registry.SetDword(RegistryHiveKind.LocalMachine, view, PinFixRegistryCheck.SubKey, PinFixRegistryCheck.ValueName, PinFixRegistryCheck.RecommendedValue);
        return Task.FromResult(new FixOutcome(true, "Hodnota zapísaná."));
    }
}

/// <summary>Zdroj udalostí „EhealthCryptoController“ v denníku Application, ktorý vytvára inštalácia komponentu NCZI.</summary>
public sealed class CryptoControllerEventLogCheck(IRegistry registry) : CheckBase
{
    public const string SubKey = @"SYSTEM\CurrentControlSet\Services\EventLog\Application\EhealthCryptoController";
    public override string Id => "reg:eventlog";
    public override string Category => CheckCategory.System;
    public override string Name => "Denník udalostí komponentu CryptoController";

    public override Task<CheckResult> RunAsync(CancellationToken cancellationToken)
        => Task.FromResult(registry.KeyExists(RegistryHiveKind.LocalMachine, RegistryViewKind.Registry64, SubKey)
            ? Ok("Zdroj udalostí EhealthCryptoController existuje.")
            : Warning("Zdroj udalostí EhealthCryptoController neexistuje.",
                "Komponent NCZI (CryptoController) pravdepodobne nebol nainštalovaný s právami správcu. Softvér PZS potom nemusí zapisovať chyby do denníka.",
                @"HKLM\" + SubKey));
}

/// <summary>Nainštalovaná aplikácia podľa zoznamu „Programy a súčasti“ (HKLM\…\Uninstall, 64 aj 32-bit).</summary>
public sealed class InstalledApplicationCheck(IRegistry registry, string displayName, string purpose, CheckStatus statusWhenMissing = CheckStatus.Warning) : CheckBase
{
    public const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
    public override string Id => "app:" + displayName.ToLowerInvariant();
    public override string Category => CheckCategory.System;
    public override string Name => "Aplikácia " + displayName;

    public override Task<CheckResult> RunAsync(CancellationToken cancellationToken)
    {
        foreach (var view in new[] { RegistryViewKind.Registry64, RegistryViewKind.Registry32 })
        {
            foreach (var sub in registry.GetSubKeyNames(RegistryHiveKind.LocalMachine, view, UninstallKey))
            {
                var path = UninstallKey + "\\" + sub;
                if (registry.GetValue(RegistryHiveKind.LocalMachine, view, path, "DisplayName") is string name
                    && string.Equals(name.Trim(), displayName, StringComparison.OrdinalIgnoreCase))
                {
                    var version = registry.GetValue(RegistryHiveKind.LocalMachine, view, path, "DisplayVersion") as string;
                    return Task.FromResult(Ok("Nainštalovaná, verzia " + (string.IsNullOrWhiteSpace(version) ? "neznáma" : version) + "."));
                }
            }
        }
        return Task.FromResult(Result(statusWhenMissing, "Nenašla sa v zozname nainštalovaných programov.", hint: purpose));
    }
}

/// <summary>Rozdiel systémového času a NTP. Token a hlavička WS-Security majú platnosť 5 minút, väčší posun spôsobí odmietnutie.</summary>
public sealed class SystemTimeCheck(ITimeSource time, string ntpServer = "pool.ntp.org") : CheckBase
{
    public static readonly TimeSpan MaxSkew = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan WarnSkew = TimeSpan.FromMinutes(2);

    public override string Id => "sys:time";
    public override string Category => CheckCategory.System;
    public override string Name => "Aktuálnosť systémového času";

    public override async Task<CheckResult> RunAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset network;
        try
        {
            network = await time.GetNetworkTimeAsync(ntpServer, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return Warning("Nepodarilo sa zistiť čas zo servera " + ntpServer + ".",
                "Sieť pravdepodobne blokuje NTP (UDP 123). Overte čas ručne, rozdiel nesmie byť viac ako 5 minút.",
                ex.Message);
        }

        var local = time.UtcNow;
        var skew = local - network;
        var abs = skew.Duration();
        var text = $"Rozdiel oproti {ntpServer}: {FormatSkew(skew)}.";
        if (abs > MaxSkew)
            return Error(text, "Pri rozdiele nad 5 minút NZIS odmietne token aj podpis správy. Zapnite automatickú synchronizáciu času vo Windows.");
        if (abs > WarnSkew)
            return Warning(text, "Rozdiel sa blíži k limitu 5 minút. Zapnite automatickú synchronizáciu času vo Windows.");
        return Ok(text);
    }

    internal static string FormatSkew(TimeSpan skew)
    {
        var sign = skew < TimeSpan.Zero ? "-" : "+";
        var abs = skew.Duration();
        return abs.TotalMinutes >= 1
            ? $"{sign}{(int)abs.TotalMinutes} min {abs.Seconds} s"
            : $"{sign}{abs.TotalSeconds:0.0} s";
    }
}
