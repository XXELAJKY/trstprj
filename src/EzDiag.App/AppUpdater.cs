using System.Diagnostics;
using System.Reflection;
using EzDiag.Core.Updates;

namespace EzDiag.App;

public enum UpdateState
{
    None,
    Checking,
    UpToDate,
    Ready,
    Failed,
}

/// <summary>
/// Automatické aktualizácie: 10 s po štarte a potom každé 4 h stiahne <c>latest.json</c> z GitHub Release,
/// novšiu verziu stiahne na pozadí do %LOCALAPPDATA%, overí SHA-256 a ponúkne „Nainštalovať“.
/// Inštalácia: nový EXE sa spustí s <c>--apply-update</c>, počká na ukončenie starého, prepíše ho a spustí program znova.
/// Kontroluje sa len v zostavenom jednom EXE (nie pri vývoji) a chyby idú len do logu.
/// </summary>
internal sealed class AppUpdater : IDisposable
{
    internal const string ApplyArg = "--apply-update";
    private static readonly TimeSpan FirstCheck = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Interval = TimeSpan.FromHours(4);

    private readonly SynchronizationContext _ui;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(5) };
    private readonly System.Threading.Timer? _timer;
    private int _busy;

    public AppUpdater()
    {
        _ui = SynchronizationContext.Current ?? new SynchronizationContext();
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"eZdravieDiagnostika/{MainForm.AppVersion}");
        if (Enabled)
        {
            UpdateChecker.CleanDownloads(DownloadDirectory);
            _timer = new System.Threading.Timer(_ => _ = CheckAsync(), null, FirstCheck, Interval);
        }
    }

    public event Action? StateChanged;

    public UpdateState State { get; private set; } = UpdateState.None;
    public string? ReadyVersion { get; private set; }
    public string? LastError { get; private set; }
    private string? ReadyFile { get; set; }

    /// <summary>Adresa feedu z vlastnosti <c>UpdateRepo</c> v Directory.Build.props.</summary>
    internal static Uri? Feed
    {
        get
        {
            var value = typeof(AppUpdater).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == "UpdateFeed")?.Value;
            return Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri : null;
        }
    }

    /// <summary>Len publikovaný jeden EXE (pri vývoji leží vedľa EXE aj eZdravieDiagnostika.dll).</summary>
    internal static bool Enabled =>
        Feed is not null && Environment.ProcessPath is not null
        && !File.Exists(Path.Combine(AppContext.BaseDirectory, typeof(AppUpdater).Assembly.GetName().Name + ".dll"));

    private static string DataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "eZdravieDiagnostika");

    private static string DownloadDirectory => Path.Combine(DataDirectory, "updates");

    /// <summary>Ručná kontrola (tlačidlo „Skontrolovať aktualizácie“).</summary>
    public async Task CheckAsync()
    {
        if (!Enabled || State == UpdateState.Ready || Interlocked.Exchange(ref _busy, 1) == 1)
            return;
        try
        {
            SetState(UpdateState.Checking);
            var checker = new UpdateChecker(_http, Feed!, MainForm.AppVersion, DownloadDirectory);
            var result = await checker.CheckAndDownloadAsync().ConfigureAwait(false);
            switch (result.Outcome)
            {
                case UpdateOutcome.Ready:
                    ReadyVersion = result.Version;
                    ReadyFile = result.FilePath;
                    Log($"pripravená verzia {result.Version}");
                    SetState(UpdateState.Ready);
                    break;
                case UpdateOutcome.UpToDate:
                    SetState(UpdateState.UpToDate);
                    break;
                default:
                    LastError = result.Error;
                    Log("chyba: " + result.Error);
                    SetState(UpdateState.Failed);
                    break;
            }
        }
        catch (Exception e)
        {
            // aktualizácia nikdy nesmie zhodiť program
            LastError = e.Message;
            Log("chyba: " + e);
            SetState(UpdateState.Failed);
        }
        finally
        {
            Interlocked.Exchange(ref _busy, 0);
        }
    }

    /// <summary>Spustí nový EXE v režime inštalácie a vráti true, ak sa má program ukončiť.</summary>
    public bool InstallNow(string environmentName)
    {
        if (ReadyFile is null || !File.Exists(ReadyFile) || Environment.ProcessPath is not { } target)
            return false;

        var start = new ProcessStartInfo(ReadyFile)
        {
            UseShellExecute = true,
            WorkingDirectory = Path.GetDirectoryName(target)!,
        };
        start.ArgumentList.Add(ApplyArg);
        start.ArgumentList.Add(target);
        start.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        start.ArgumentList.Add(environmentName);
        // do priečinka bez práva zápisu (napr. Program Files) sa zapisuje cez UAC
        if (!CanWrite(Path.GetDirectoryName(target)!))
            start.Verb = "runas";

        try
        {
            Process.Start(start);
            Log($"inštalácia verzie {ReadyVersion} do {target}");
            return true;
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            // používateľ zrušil UAC
            Log("inštalácia zrušená: " + e.Message);
            return false;
        }
    }

    /// <summary>
    /// Režim <c>--apply-update &lt;cieľ&gt; &lt;pid&gt; &lt;prostredie&gt;</c>, beží z nového EXE v %LOCALAPPDATA%:
    /// počká na ukončenie starej verzie, skopíruje sa na jej miesto a spustí ju.
    /// </summary>
    internal static int Apply(string[] args)
    {
        var i = Array.IndexOf(args, ApplyArg);
        if (i < 0 || i + 2 >= args.Length || Environment.ProcessPath is not { } self)
            return 1;
        var target = args[i + 1];
        var env = i + 3 < args.Length ? args[i + 3] : null;
        if (!target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            return 1;

        if (int.TryParse(args[i + 2], out var pid))
        {
            try
            {
                using var old = Process.GetProcessById(pid);
                old.WaitForExit(30_000);
            }
            catch (ArgumentException)
            {
                // už skončil
            }
        }

        Exception? last = null;
        for (var attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                File.Copy(self, target, overwrite: true);
                last = null;
                break;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                last = e;
                Thread.Sleep(500);
            }
        }

        if (last is not null)
        {
            Log("prepísanie zlyhalo: " + last.Message);
            ApplicationConfiguration.Initialize();
            MessageBox.Show($"Novú verziu sa nepodarilo nainštalovať:\n{last.Message}\n\nProgram sa spustí v pôvodnej verzii.",
                "Aktualizácia", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        else
        {
            Log($"nainštalovaná verzia {MainForm.AppVersion}");
        }

        StartTarget(target, env);
        return last is null ? 0 : 1;
    }

    private static void StartTarget(string target, string? env)
    {
        try
        {
            var args = env is null ? "" : $"--env {env}";
            if (Environment.IsPrivilegedProcess)
            {
                // po UAC nespúšťať program ako správca: explorer ho spustí s právami prihláseného používateľa
                Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { target }, UseShellExecute = false });
            }
            else
            {
                Process.Start(new ProcessStartInfo(target, args) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(target)! });
            }
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log("spustenie zlyhalo: " + e.Message);
        }
    }

    private static bool CanWrite(string directory)
    {
        try
        {
            var probe = Path.Combine(directory, $".ezdiag-{Guid.NewGuid():N}.tmp");
            using (File.Create(probe, 1, FileOptions.DeleteOnClose))
            {
            }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private void SetState(UpdateState state)
    {
        State = state;
        _ui.Post(_ => StateChanged?.Invoke(), null);
    }

    internal static void Log(string message)
    {
        try
        {
            Directory.CreateDirectory(DataDirectory);
            var path = Path.Combine(DataDirectory, "aktualizacie.log");
            if (File.Exists(path) && new FileInfo(path).Length > 256 * 1024)
                File.Delete(path);
            File.AppendAllText(path, $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _http.Dispose();
    }
}
