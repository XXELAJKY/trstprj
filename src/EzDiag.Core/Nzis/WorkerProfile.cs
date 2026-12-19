using System.Globalization;
using System.Xml;

namespace EzDiag.Core.Nzis;

public sealed record CodedValue(string? Code, string? Name)
{
    public override string ToString() => string.IsNullOrEmpty(Name) ? Code ?? "" : string.IsNullOrEmpty(Code) ? Name : $"{Name} ({Code})";
}

public sealed record Validity(DateTime? From, DateTime? To)
{
    public bool IsActive(DateTime today) => (From is null || From.Value.Date <= today) && (To is null || To.Value.Date >= today);

    public override string ToString()
    {
        static string F(DateTime? d) => d?.ToString("d. M. yyyy", CultureInfo.GetCultureInfo("sk-SK")) ?? "";
        return To is null ? $"{F(From)} – " : $"{F(From)} – {F(To)}";
    }
}

public sealed record Qualification(CodedValue Specialization, CodedValue? Profession, Validity? Validity);

public sealed record WorkPlace(
    CodedValue? Profession,
    CodedValue? Specialization,
    string? OupzsCode,
    string? OupzsOid,
    string? Place,
    CodedValue? Function,
    Validity? Validity);

public sealed record EmploymentRelation(
    string? SubjectId,
    CodedValue? Type,
    decimal? Workload,
    Validity? Validity,
    IReadOnlyList<WorkPlace> WorkPlaces);

/// <summary>Údaje o zdravotníckom pracovníkovi z odpovede DajZPr_v1 (ZdravotnickyPracovnik).</summary>
public sealed record WorkerProfile(
    string? ZprId,
    string? FullName,
    IReadOnlyList<string> WorkerCodes,
    IReadOnlyList<Qualification> Qualifications,
    IReadOnlyList<EmploymentRelation> Relations)
{
    public bool HasActiveRelation(DateTime today) => Relations.Any(r => r.Validity is null || r.Validity.IsActive(today));

    public static WorkerProfile Parse(XmlElement data)
    {
        // Odpoveď je DajZPr_Response/ZdravotnickyPracovnik; berieme aj priamo ZdravotnickyPracovnik.
        var zpr = data.LocalName == "ZdravotnickyPracovnik" ? data : Child(data, "ZdravotnickyPracovnik")
            ?? throw new NzisServiceException("Odpoveď DajZPr neobsahuje údaje o pracovníkovi (ZdravotnickyPracovnik).");

        var codes = Children(zpr, "KodZPr")
            .Select(k => Child(k, "KodZPr") is { } inner ? Text(inner, "codeValue") ?? inner.InnerText.Trim() : k.InnerText.Trim())
            .Where(c => !string.IsNullOrEmpty(c))
            .Select(c => c!)
            .Distinct()
            .ToList();

        var qualifications = Children(zpr, "OdbornaSposobilost")
            .Select(o => new Qualification(Coded(Child(o, "ZdravotnickaOdbornost")) ?? new CodedValue(null, null), Coded(Child(o, "Povolanie")), ParseValidity(Child(o, "Platnost"))))
            .ToList();

        var relations = Children(zpr, "PravnyVztahZPr_Subjekt")
            .Select(p => new EmploymentRelation(
                Text(Child(p, "ID"), "IdentifierValue"),
                Coded(Child(p, "TypPravnehoVztahu")),
                decimal.TryParse(Text(p, "PracovnyUvazok"), NumberStyles.Number, CultureInfo.InvariantCulture, out var w) ? w : null,
                ParseValidity(Child(p, "Platnost")),
                Children(p, "VykonavanaPraca").Select(v =>
                {
                    var oupzs = Child(v, "IdOUPZS") ?? Child(v, "IdPracoviska");
                    return new WorkPlace(
                        Coded(Child(v, "Povolanie")),
                        Coded(Child(v, "ZdravotnickaOdbornost")),
                        Text(oupzs, "extension"),
                        Text(Child(oupzs, "root"), "oid"),
                        Text(Child(v, "MiestoVykonu"), "displayName"),
                        Coded(Child(v, "Funkcia")),
                        ParseValidity(Child(v, "Platnost")));
                }).ToList()))
            .ToList();

        return new WorkerProfile(Text(Child(zpr, "IdZPr"), "extension"), ParseName(zpr), codes, qualifications, relations);
    }

    private static string? ParseName(XmlElement zpr)
    {
        var name = Child(Child(Child(zpr, "PersonData"), "PhysicalPerson"), "PersonName");
        if (name is null)
            return null;
        var formatted = Text(name, "FormattedName");
        string? core = formatted;
        if (string.IsNullOrEmpty(core))
        {
            var given = string.Join(" ", Children(name, "GivenName").Select(g => g.InnerText.Trim()));
            var family = string.Join(" ", Children(name, "FamilyName").Select(g => g.InnerText.Trim()));
            core = $"{given} {family}".Trim();
        }
        var titles = Child(zpr, "TitulyZPr");
        var before = string.Join(" ", Children(titles, "TitulPredMenomZPr").Select(t => Text(t, "displayName")).Where(t => !string.IsNullOrEmpty(t)));
        var after = string.Join(", ", Children(titles, "TitulZaMenomZPr").Select(t => Text(t, "displayName")).Where(t => !string.IsNullOrEmpty(t)));
        if (string.IsNullOrEmpty(formatted))
            core = $"{before} {core}".Trim() + (after.Length > 0 ? ", " + after : "");
        return string.IsNullOrWhiteSpace(core) ? null : core;
    }

    private static Validity? ParseValidity(XmlElement? e)
    {
        if (e is null)
            return null;
        return new Validity(Date(Text(e, "DatumOd")), Date(Text(e, "DatumDo")));
    }

    private static DateTime? Date(string? s) =>
        DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var d) ? d.Date : null;

    private static CodedValue? Coded(XmlElement? e) =>
        e is null ? null : new CodedValue(Text(e, "codeValue"), Text(e, "displayName"));

    private static XmlElement? Child(XmlElement? parent, string localName) =>
        parent?.ChildNodes.OfType<XmlElement>().FirstOrDefault(c => c.LocalName == localName);

    private static IEnumerable<XmlElement> Children(XmlElement? parent, string localName) =>
        parent?.ChildNodes.OfType<XmlElement>().Where(c => c.LocalName == localName) ?? [];

    private static string? Text(XmlElement? parent, string localName)
    {
        var t = Child(parent, localName)?.InnerText.Trim();
        return string.IsNullOrEmpty(t) ? null : t;
    }
}
