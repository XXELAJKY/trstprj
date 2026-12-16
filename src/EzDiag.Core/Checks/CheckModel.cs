namespace EzDiag.Core.Checks;

/// <summary>Výsledok jednej kontroly.</summary>
public enum CheckStatus
{
    /// <summary>V poriadku.</summary>
    Ok,
    /// <summary>Informácia bez hodnotenia (napr. verzia aplikácie).</summary>
    Info,
    /// <summary>Nie je chyba, ale môže spôsobiť problém.</summary>
    Warning,
    /// <summary>Chyba, ktorá bráni práci s eZdravím.</summary>
    Error,
    /// <summary>Kontrola sa nevykonala (napr. nesplnená podmienka).</summary>
    Skipped,
}

/// <summary>Skupiny kontrol, ako sa zobrazujú v okne a v správe.</summary>
public static class CheckCategory
{
    public const string Certificates = "Certifikáty NCZI";
    public const string CardAndReader = "Čítačka a karta";
    public const string System = "Systém";
    public const string Network = "Dostupnosť služieb";
}

/// <summary>Výsledok opravy.</summary>
public sealed record FixOutcome(bool Success, string Message);

/// <summary>Oprava, ktorú vie aplikácia spraviť sama (napr. doinštalovať certifikát).</summary>
public interface IFixAction
{
    /// <summary>Text tlačidla/menu, napr. „Nainštalovať certifikát“.</summary>
    string Label { get; }

    /// <summary>Oprava zapisuje do HKLM alebo mení službu, potrebuje práva správcu.</summary>
    bool RequiresAdmin { get; }

    Task<FixOutcome> ApplyAsync(CancellationToken cancellationToken);
}

public sealed record CheckResult(
    string Id,
    string Category,
    string Name,
    CheckStatus Status,
    string Summary,
    string? Detail = null,
    string? Hint = null,
    IFixAction? Fix = null)
{
    public TimeSpan Duration { get; init; }
}

/// <summary>Jedna kontrola pracovnej stanice.</summary>
public interface ICheck
{
    string Id { get; }
    string Category { get; }
    string Name { get; }
    Task<CheckResult> RunAsync(CancellationToken cancellationToken);
}

/// <summary>Pomocník, aby kontroly nemuseli opakovať Id/Category/Name.</summary>
public abstract class CheckBase : ICheck
{
    public abstract string Id { get; }
    public abstract string Category { get; }
    public abstract string Name { get; }

    public abstract Task<CheckResult> RunAsync(CancellationToken cancellationToken);

    protected CheckResult Result(CheckStatus status, string summary, string? detail = null, string? hint = null, IFixAction? fix = null)
        => new(Id, Category, Name, status, summary, detail, hint, fix);

    protected CheckResult Ok(string summary, string? detail = null) => Result(CheckStatus.Ok, summary, detail);
    protected CheckResult Info(string summary, string? detail = null) => Result(CheckStatus.Info, summary, detail);
    protected CheckResult Warning(string summary, string? hint = null, string? detail = null, IFixAction? fix = null) => Result(CheckStatus.Warning, summary, detail, hint, fix);
    protected CheckResult Error(string summary, string? hint = null, string? detail = null, IFixAction? fix = null) => Result(CheckStatus.Error, summary, detail, hint, fix);
    protected CheckResult Skipped(string summary, string? detail = null) => Result(CheckStatus.Skipped, summary, detail);
}
