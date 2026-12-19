using System.Globalization;
using System.Text;
using System.Text.Json;
using EzDiag.Core.Nzis;

namespace EzDiag.Core.Reporting;

/// <summary>Report z kontroly karty ePZP pre helpdesk. Neobsahuje PIN, token ani kľúče.</summary>
public sealed record CardReport(
    DateTimeOffset CreatedAt,
    string Environment,
    string MachineName,
    string UserName,
    string AppVersion,
    string? CertificateSubject,
    string? CertificateThumbprint,
    DateTime? CertificateNotAfter,
    string? ZprId,
    WorkerProfile? Profile,
    string? Error,
    IReadOnlyList<string> Log);

public static class CardReportWriter
{
    private static readonly CultureInfo Sk = CultureInfo.GetCultureInfo("sk-SK");

    public static string PzsName(WorkPlace? w, EmploymentRelation r, PzsDirectory pzs) =>
        pzs.Find(w?.OupzsCode)?.Name ?? pzs.Find(r.SubjectId)?.Name ?? w?.OupzsCode ?? r.SubjectId ?? "—";

    public static string PzsCode(WorkPlace? w, EmploymentRelation r, PzsDirectory pzs) =>
        pzs.Find(w?.OupzsCode)?.Code ?? pzs.Find(r.SubjectId)?.Code ?? "—";

    public static string Workload(decimal? w) => w?.ToString("0.##", Sk) ?? "—";

    public static string ToText(CardReport report, PzsDirectory pzs)
    {
        var today = report.CreatedAt.LocalDateTime.Date;
        var sb = new StringBuilder();
        sb.AppendLine("eZdravie – kontrola karty ePZP");
        sb.AppendLine($"Čas: {report.CreatedAt.LocalDateTime.ToString("d. M. yyyy HH:mm:ss", Sk)}");
        sb.AppendLine($"Počítač: {report.MachineName} | Používateľ: {report.UserName} | Verzia: {report.AppVersion}");
        sb.AppendLine($"Prostredie: {report.Environment}");
        sb.AppendLine();
        sb.AppendLine($"Certifikát karty: {report.CertificateSubject ?? "—"}");
        if (report.CertificateThumbprint is not null)
            sb.AppendLine($"  odtlačok {report.CertificateThumbprint}, platný do {report.CertificateNotAfter?.ToString("d. M. yyyy", Sk)}");
        sb.AppendLine($"Identifikátor pracovníka (JRÚZ): {report.ZprId ?? "—"}");
        sb.AppendLine();

        if (report.Error is not null)
        {
            sb.AppendLine("VÝSLEDOK: CHYBA");
            sb.AppendLine("  " + report.Error);
            sb.AppendLine();
        }

        if (report.Profile is { } p)
        {
            sb.AppendLine(p.HasActiveRelation(today) ? "VÝSLEDOK: OK – pracovník má aktívny pracovnoprávny vzťah" : "VÝSLEDOK: UPOZORNENIE – pracovník nemá aktívny pracovnoprávny vzťah");
            sb.AppendLine($"Pracovník: {p.FullName ?? "—"}{(p.WorkerCodes.Count > 0 ? ", kód " + string.Join(", ", p.WorkerCodes) : "")}");
            sb.AppendLine();
            sb.AppendLine("Odbornosti:");
            if (p.Qualifications.Count == 0)
                sb.AppendLine("  (žiadne)");
            foreach (var q in p.Qualifications)
                sb.AppendLine($"  {q.Specialization}{(q.Profession is null ? "" : ", " + q.Profession.Name)}, {q.Validity}{(q.Validity is null || q.Validity.IsActive(today) ? "" : " (neplatná)")}");
            sb.AppendLine();
            sb.AppendLine("Pracovnoprávne vzťahy:");
            if (p.Relations.Count == 0)
                sb.AppendLine("  (žiadne)");
            foreach (var r in p.Relations)
            {
                var w = r.WorkPlaces.FirstOrDefault();
                var active = r.Validity is null || r.Validity.IsActive(today);
                sb.AppendLine($"  {PzsName(w, r, pzs)} ({PzsCode(w, r, pzs)}) – {r.Type?.Name ?? "?"}, úväzok {Workload(r.Workload)}, {r.Validity} – {(active ? "aktívny" : "ukončený")}");
                foreach (var wp in r.WorkPlaces)
                    sb.AppendLine($"      pracovisko OUPZS {wp.OupzsCode}: {wp.Specialization?.Name ?? "—"}{(wp.Place is null ? "" : ", " + wp.Place)}, {wp.Validity}");
            }
            sb.AppendLine();
        }

        sb.AppendLine("Priebeh:");
        foreach (var line in report.Log)
            sb.AppendLine("  " + line);
        return sb.ToString();
    }

    public static string ToJson(CardReport report) =>
        JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
}
