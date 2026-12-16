using System.IO.Compression;

namespace EzDiag.Core.Nzis;

public sealed record PzsEntry(string JruzId, string Code, string Name);

/// <summary>
/// Zoznam poskytovateľov (PZS) z TestProjektu (Data/Static/PZS_ZP_prod.xml), pribalený ako Resources/Data/pzs.tsv.gz.
/// Slúži len na zobrazenie názvu a kódu PZS k identifikátoru OUPZS z registra (rovnako ako PPVTransformer v TestProjekte).
/// </summary>
public sealed class PzsDirectory
{
    private readonly Dictionary<string, PzsEntry> _byJruzId;

    private PzsDirectory(Dictionary<string, PzsEntry> map) => _byJruzId = map;

    public int Count => _byJruzId.Count;

    public PzsEntry? Find(string? jruzId) =>
        jruzId is not null && _byJruzId.TryGetValue(jruzId.Trim(), out var e) ? e : null;

    private static readonly Lazy<PzsDirectory> Bundled = new(LoadBundled);

    public static PzsDirectory Default => Bundled.Value;

    public static PzsDirectory Parse(TextReader reader)
    {
        var map = new Dictionary<string, PzsEntry>(StringComparer.Ordinal);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            var parts = line.Split('\t');
            if (parts.Length < 4 || parts[0] != "Pzs")
                continue;
            map.TryAdd(parts[1], new PzsEntry(parts[1], parts[2], parts[3]));
        }
        return new PzsDirectory(map);
    }

    private static PzsDirectory LoadBundled()
    {
        using var stream = typeof(PzsDirectory).Assembly.GetManifestResourceStream("EzDiag.Data.pzs.tsv.gz");
        if (stream is null)
            return new PzsDirectory([]);
        using var gz = new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new StreamReader(gz, System.Text.Encoding.UTF8);
        return Parse(reader);
    }
}
