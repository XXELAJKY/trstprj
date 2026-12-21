using System.Net.Http.Headers;

namespace EzDiag.Core.Updates;

public enum UpdateOutcome
{
    /// <summary>Program je aktuálny.</summary>
    UpToDate,
    /// <summary>Nová verzia je stiahnutá a overená, dá sa nainštalovať.</summary>
    Ready,
    /// <summary>Kontrola alebo stiahnutie zlyhalo (bez pripojenia, neplatný manifest, nesedí SHA-256…).</summary>
    Failed,
}

public sealed record UpdateCheckResult(UpdateOutcome Outcome, string? Version = null, string? FilePath = null, string? Error = null);

/// <summary>
/// Zistí z verejného GitHub Release, či je nová verzia, a stiahne ju.
/// Feed je pevná adresa <c>https://github.com/&lt;repozitár&gt;/releases/download/latest-build</c>
/// (priame stiahnutie, bez GitHub API a jeho limitu 60 požiadaviek/h). O používateľovi sa nič neposiela.
/// </summary>
public sealed class UpdateChecker
{
    private readonly HttpClient _http;
    private readonly Uri _feed;
    private readonly string _currentVersion;
    private readonly string _downloadDirectory;

    public UpdateChecker(HttpClient http, Uri feed, string currentVersion, string downloadDirectory)
    {
        if (feed.Scheme != Uri.UriSchemeHttps)
            throw new ArgumentException("Aktualizácie len cez HTTPS.", nameof(feed));
        _http = http;
        _feed = new Uri(feed.AbsoluteUri.TrimEnd('/') + "/");
        _currentVersion = currentVersion;
        _downloadDirectory = downloadDirectory;
    }

    public async Task<UpdateCheckResult> CheckAndDownloadAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var manifest = await GetManifestAsync(cancellationToken).ConfigureAwait(false);
            if (manifest is null)
                return new(UpdateOutcome.Failed, Error: "Súbor latest.json je neplatný.");
            if (!AppVersion.IsNewer(manifest.Version, _currentVersion))
                return new(UpdateOutcome.UpToDate, manifest.Version);

            Directory.CreateDirectory(_downloadDirectory);
            var target = Path.Combine(_downloadDirectory, $"{Path.GetFileNameWithoutExtension(manifest.File)}-{manifest.Version}{Path.GetExtension(manifest.File)}");

            // už stiahnuté pri predchádzajúcej kontrole
            if (File.Exists(target) && FileMatches(target, manifest))
                return new(UpdateOutcome.Ready, manifest.Version, target);

            var partial = target + ".part";
            using (var response = await _http.GetAsync(new Uri(_feed, Uri.EscapeDataString(manifest.File)), HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                await using var file = File.Create(partial);
                await source.CopyToAsync(file, cancellationToken).ConfigureAwait(false);
            }

            if (!FileMatches(partial, manifest))
            {
                File.Delete(partial);
                return new(UpdateOutcome.Failed, manifest.Version, Error: "Stiahnutý súbor nemá zverejnený odtlačok SHA-256.");
            }

            File.Move(partial, target, overwrite: true);
            return new(UpdateOutcome.Ready, manifest.Version, target);
        }
        catch (Exception e) when (e is HttpRequestException or IOException or UnauthorizedAccessException or TaskCanceledException)
        {
            return new(UpdateOutcome.Failed, Error: e.Message);
        }
    }

    private async Task<UpdateManifest?> GetManifestAsync(CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(_feed, "latest.json"));
        request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return UpdateManifest.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
    }

    private static bool FileMatches(string path, UpdateManifest manifest)
    {
        using var stream = File.OpenRead(path);
        return manifest.Matches(stream);
    }

    /// <summary>Po štarte zmaže predtým stiahnuté súbory (nainštalovaná verzia ich už nepotrebuje, novšiu stiahne znova).</summary>
    public static void CleanDownloads(string directory)
    {
        try
        {
            if (!Directory.Exists(directory))
                return;
            foreach (var f in Directory.EnumerateFiles(directory))
                TryDelete(f);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
