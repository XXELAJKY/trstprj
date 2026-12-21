using EzDiag.Core.Checks;
using EzDiag.Core.Environments;
using EzDiag.Core.Reporting;
using EzDiag.Platform.Windows;

namespace EzDiag.App;

internal static class Program
{
    /// <summary>
    /// Bez parametrov otvorí okno. Parametre:
    ///   --env PROD|PREPROD   prostredie (predvolené PROD)
    ///   --report súbor.txt   bez okna: spustí kontroly, uloží správu (.txt alebo .json) a skončí s kódom 0/1/2 (OK/upozornenie/chyba)
    ///   --apply-update …     interné: nová verzia prepíše starú a spustí ju (pozri AppUpdater)
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains(AppUpdater.ApplyArg, StringComparer.OrdinalIgnoreCase))
            return AppUpdater.Apply(args);

        var env = ParseEnvironment(GetArg(args, "--env"));
        var reportPath = GetArg(args, "--report");
        if (reportPath is not null)
            return RunHeadless(env, reportPath);

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm(env));
        return 0;
    }

    private static int RunHeadless(EnvironmentProfile env, string path)
    {
        var platform = WindowsPlatform.Create();
        var checks = CheckCatalog.Build(env, platform, Environment.Is64BitOperatingSystem);
        var results = new CheckRunner().RunAsync(checks).GetAwaiter().GetResult();
        var report = MainForm.CreateReport(env, platform, results);
        File.WriteAllText(path, path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? ReportWriter.ToJson(report) : ReportWriter.ToText(report));
        return report.Overall switch { CheckStatus.Error => 2, CheckStatus.Warning => 1, _ => 0 };
    }

    internal static EnvironmentProfile ParseEnvironment(string? name) =>
        EnvironmentProfile.All.FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)) ?? EnvironmentProfile.Prod;

    private static string? GetArg(string[] args, string name)
    {
        var i = Array.FindIndex(args, a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
