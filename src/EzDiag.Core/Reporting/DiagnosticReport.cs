using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using EzDiag.Core.Checks;

namespace EzDiag.Core.Reporting;

public sealed record DiagnosticReport(
    DateTimeOffset CreatedAt,
    string Environment,
    string MachineName,
    string UserName,
    string Os,
    bool Elevated,
    string AppVersion,
    IReadOnlyList<CheckResult> Results)
{
    public int Count(CheckStatus status) => Results.Count(r => r.Status == status);

    public CheckStatus Overall =>
        Results.Any(r => r.Status == CheckStatus.Error) ? CheckStatus.Error
        : Results.Any(r => r.Status == CheckStatus.Warning) ? CheckStatus.Warning
        : CheckStatus.Ok;
}

public static class StatusText
{
    public static string Of(CheckStatus status) => status switch
    {
        CheckStatus.Ok => "OK",
        CheckStatus.Info => "INFO",
        CheckStatus.Warning => "UPOZORNENIE",
        CheckStatus.Error => "CHYBA",
        CheckStatus.Skipped => "PRESKOČENÉ",
        _ => status.ToString(),
    };
}

/// <summary>Export pre helpdesk: čitateľný text (do e-mailu/tiketu) a JSON (strojové spracovanie).</summary>
public static class ReportWriter
{
    public static string ToText(DiagnosticReport report)
    {
        var sb = new StringBuilder();
        sb.AppendLine("eZdravie – diagnostika pracovnej stanice");
        sb.AppendLine(new string('=', 60));
        sb.AppendLine($"Dátum:       {report.CreatedAt.ToLocalTime().ToString("d.M.yyyy HH:mm:ss", CultureInfo.InvariantCulture)}");
        sb.AppendLine($"Prostredie:  {report.Environment}");
        sb.AppendLine($"Počítač:     {report.MachineName}");
        sb.AppendLine($"Používateľ:  {report.UserName}{(report.Elevated ? " (správca)" : "")}");
        sb.AppendLine($"Systém:      {report.Os}");
        sb.AppendLine($"Verzia:      {report.AppVersion}");
        sb.AppendLine($"Výsledok:    {StatusText.Of(report.Overall)} – chyby {report.Count(CheckStatus.Error)}, upozornenia {report.Count(CheckStatus.Warning)}, OK {report.Count(CheckStatus.Ok)}");

        foreach (var group in report.Results.GroupBy(r => r.Category))
        {
            sb.AppendLine();
            sb.AppendLine(group.Key);
            sb.AppendLine(new string('-', group.Key.Length));
            foreach (var r in group)
            {
                sb.AppendLine($"[{StatusText.Of(r.Status)}] {r.Name}: {r.Summary}");
                if (!string.IsNullOrWhiteSpace(r.Hint))
                    sb.AppendLine("    Odporúčanie: " + r.Hint);
                if (!string.IsNullOrWhiteSpace(r.Detail) && r.Status is CheckStatus.Error or CheckStatus.Warning)
                    foreach (var line in r.Detail.Split('\n'))
                        sb.AppendLine("    " + line.TrimEnd('\r'));
            }
        }
        return sb.ToString();
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string ToJson(DiagnosticReport report)
    {
        var dto = new
        {
            report.CreatedAt,
            report.Environment,
            report.MachineName,
            report.UserName,
            report.Os,
            report.Elevated,
            report.AppVersion,
            Overall = report.Overall,
            Results = report.Results.Select(r => new
            {
                r.Id,
                r.Category,
                r.Name,
                r.Status,
                r.Summary,
                r.Hint,
                r.Detail,
                DurationMs = (int)r.Duration.TotalMilliseconds,
                Fixable = r.Fix is not null,
            }),
        };
        return JsonSerializer.Serialize(dto, JsonOptions);
    }
}
