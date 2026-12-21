using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace EzDiag.Core.Updates;

/// <summary>
/// Súbor <c>latest.json</c>, ktorý CI zverejní v GitHub Release spolu s EXE:
/// <c>{"version":"0.3.0","file":"eZdravieDiagnostika.exe","sha256":"…","size":123}</c>.
/// </summary>
public sealed record UpdateManifest(
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("file")] string File,
    [property: JsonPropertyName("sha256")] string Sha256,
    [property: JsonPropertyName("size")] long? Size = null)
{
    /// <summary>Načíta a skontroluje manifest. Pri neplatnom obsahu vráti <c>null</c>.</summary>
    public static UpdateManifest? Parse(string json)
    {
        UpdateManifest? m;
        try
        {
            m = JsonSerializer.Deserialize<UpdateManifest>(json);
        }
        catch (JsonException)
        {
            return null;
        }

        if (m is null || AppVersion.TryParse(m.Version) is null)
            return null;
        // názov súboru len ako meno v Release, nikdy nie cesta
        if (string.IsNullOrWhiteSpace(m.File) || m.File.IndexOfAny(['/', '\\', ':']) >= 0 || m.File.Contains("..", StringComparison.Ordinal))
            return null;
        if (m.Sha256 is null || m.Sha256.Length != 64 || !m.Sha256.All(Uri.IsHexDigit))
            return null;
        return m;
    }

    /// <summary>Overí, že stiahnutý súbor má zverejnený odtlačok SHA-256 (a veľkosť, ak je uvedená).</summary>
    public bool Matches(Stream content)
    {
        if (Size is { } size && content.CanSeek && content.Length != size)
            return false;
        var hash = SHA256.HashData(content);
        return string.Equals(Convert.ToHexString(hash), Sha256, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>Verzia programu porovnávaná po číslach (major.minor.patch), bez predbežných označení.</summary>
public static class AppVersion
{
    public static Version? TryParse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        var core = text.Trim().TrimStart('v', 'V').Split('+', '-')[0];
        var parts = core.Split('.');
        if (parts.Length is < 1 or > 4)
            return null;
        var n = new int[3];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var v))
                return null;
            if (i < 3)
                n[i] = v;
        }
        return new Version(n[0], n[1], n[2]);
    }

    /// <summary>Je <paramref name="candidate"/> novšia ako <paramref name="current"/>?</summary>
    public static bool IsNewer(string candidate, string current)
    {
        var a = TryParse(candidate);
        var b = TryParse(current);
        return a is not null && b is not null && a > b;
    }
}
