using System.Diagnostics;

namespace EzDiag.Core.Checks;

public sealed class CheckRunner
{
    private readonly TimeSpan _perCheckTimeout;

    public CheckRunner(TimeSpan? perCheckTimeout = null)
    {
        _perCheckTimeout = perCheckTimeout ?? TimeSpan.FromSeconds(20);
    }

    /// <summary>
    /// Spustí kontroly postupne (poradie je dôležité pre čitateľnosť správy) a výsledok každej
    /// ohlási cez <paramref name="progress"/>. Výnimka v kontrole nikdy nezastaví ostatné.
    /// </summary>
    public async Task<IReadOnlyList<CheckResult>> RunAsync(
        IEnumerable<ICheck> checks,
        IProgress<CheckResult>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var results = new List<CheckResult>();
        foreach (var check in checks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = await RunOneAsync(check, cancellationToken).ConfigureAwait(false);
            results.Add(result);
            progress?.Report(result);
        }
        return results;
    }

    public async Task<CheckResult> RunOneAsync(ICheck check, CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(_perCheckTimeout);
        CheckResult result;
        try
        {
            result = await check.RunAsync(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            result = new CheckResult(check.Id, check.Category, check.Name, CheckStatus.Error,
                $"Kontrola nedobehla do {_perCheckTimeout.TotalSeconds:0} s.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            result = new CheckResult(check.Id, check.Category, check.Name, CheckStatus.Error,
                "Kontrolu sa nepodarilo vykonať: " + ex.Message, Detail: ex.ToString());
        }
        return result with { Duration = sw.Elapsed };
    }
}
