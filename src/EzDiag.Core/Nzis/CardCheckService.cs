using System.Diagnostics;
using System.Net.Http;
using System.Security.Authentication;
using EzDiag.Core.Card;
using EzDiag.Core.Environments;

namespace EzDiag.Core.Nzis;

public enum CardCheckStage
{
    Token,
    Registry,
}

public sealed record CardCheckOutcome(
    WorkerProfile Profile,
    string ZprId,
    IssuedToken Token,
    IReadOnlyList<string> Log);

public sealed class CardCheckException(CardCheckStage stage, string message, IReadOnlyList<string> log, Exception? inner = null)
    : Exception(message, inner)
{
    public CardCheckStage Stage { get; } = stage;
    public IReadOnlyList<string> Log { get; } = log;
}

/// <summary>
/// Overenie karty pracovníka v NZIS: token z ADFS (TLS s certifikátom karty) a volanie DajZPr_v1 cez ESB.
/// PIN musí byť do karty odovzdaný pred volaním (ICardPinVerifier), inak si ho vypýta Windows.
/// </summary>
public sealed class CardCheckService(EnvironmentProfile environment, Func<ProfessionalCertificate, INzisTransport> transportFactory, TimeProvider? time = null)
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public async Task<CardCheckOutcome> RunAsync(ProfessionalCertificate card, UserContext context, IProgress<CardCheckStage>? progress, CancellationToken cancellationToken)
    {
        var log = new List<string>();
        void Log(string line) => log.Add($"{_time.GetLocalNow():HH:mm:ss} {line}");

        var zprId = card.JruzId;
        Log($"Prostredie {environment.Name}, certifikát {card.Certificate.Subject} (odtlačok {card.Certificate.Thumbprint}), platný do {card.Certificate.NotAfter:d. M. yyyy}");
        if (string.IsNullOrEmpty(zprId))
            throw new CardCheckException(CardCheckStage.Token, "Z certifikátu karty sa nepodarilo zistiť identifikátor pracovníka.", log);
        Log($"Identifikátor pracovníka (JRÚZ): {zprId}");

        using var transport = transportFactory(card);

        progress?.Report(CardCheckStage.Token);
        IssuedToken token;
        var sw = Stopwatch.StartNew();
        var issuer = WsTrust.IssuerUri(environment.StsBaseUri);
        try
        {
            var rst = WsTrust.BuildIssueRequest(issuer, environment.TargetServiceIdentifier, Guid.NewGuid(), Guid.NewGuid());
            Log($"Žiadam o token: {issuer}");
            var rstr = await transport.PostSoapAsync(issuer, Ns.Trust2005IssueAction, rst, cancellationToken).ConfigureAwait(false);
            token = WsTrust.ParseIssueResponse(rstr);
            Log($"Token získaný za {sw.ElapsedMilliseconds} ms, {(token.IsSaml2 ? "SAML 2.0" : "SAML 1.1")}, platný do {token.Expires?.ToLocalTime():d. M. yyyy HH:mm}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            Log("Chyba pri získaní tokenu: " + Describe(ex));
            throw new CardCheckException(CardCheckStage.Token, "Prihlásenie kartou do eZdravia zlyhalo. " + Explain(ex, issuer.Host), log, ex);
        }

        progress?.Report(CardCheckStage.Registry);
        sw.Restart();
        try
        {
            using var esbCert = environment.LoadEsbCertificate();
            var body = Ehtalk.BuildDajZPr(zprId, context, _time.GetLocalNow().DateTime, Guid.NewGuid(), Guid.NewGuid());
            var envelope = new EsbEnvelopeBuilder().Build(token, esbCert, environment.EsbSyncLogical, Ns.SyncReceiveAction, body, _time.GetUtcNow(), Guid.NewGuid());
            Log($"Volám DajZPr_v1: {environment.EsbSyncPhysical} (kontext: odbornosť {context.SpecializationCode}, OUPZS {context.OupzsCode})");
            var response = await transport.PostSoapAsync(environment.EsbSyncPhysical, Ns.SyncReceiveAction, envelope, cancellationToken).ConfigureAwait(false);
            var result = Ehtalk.ParseResponse(response);
            Log($"Odpoveď za {sw.ElapsedMilliseconds} ms, kód výsledku {result.Code}{(result.Message is null ? "" : ": " + result.Message)}");
            if (!result.IsOk)
                throw new NzisServiceException($"Register pracovníkov vrátil chybu {result.Code}: {result.Message ?? "(bez popisu)"}", result.Code);
            if (result.Data is null)
                throw new NzisServiceException("Register pracovníkov nevrátil žiadne údaje.");
            var profile = WorkerProfile.Parse(result.Data);
            Log($"Pracovník: {profile.FullName ?? "?"}, odbornosti {profile.Qualifications.Count}, pracovnoprávne vzťahy {profile.Relations.Count}");
            return new CardCheckOutcome(profile, zprId, token, log);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            if (ex is not NzisServiceException)
                Log("Chyba pri čítaní registra: " + Describe(ex));
            throw new CardCheckException(CardCheckStage.Registry, ex is NzisServiceException ? ex.Message : "Načítanie údajov z registra zlyhalo. " + Explain(ex, environment.EsbSyncPhysical.Host), log, ex);
        }
    }

    private static string Describe(Exception ex)
    {
        var parts = new List<string>();
        for (var e = ex; e is not null; e = e.InnerException)
            parts.Add($"{e.GetType().Name}: {e.Message}" + (e.HResult != 0 ? $" (0x{e.HResult:X8})" : ""));
        return string.Join(" → ", parts);
    }

    internal static string Explain(Exception ex, string host)
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            switch (e)
            {
                case NzisServiceException n:
                    return n.Message;
                case AuthenticationException:
                    return $"Nepodarilo sa nadviazať zabezpečené spojenie so serverom {host}. Skontrolujte, či sú nainštalované certifikáty NCZI (Kontrola inštalácie) a či je karta vložená.";
                case System.Security.Cryptography.CryptographicException c when SmartCardErrors.Classify(c.HResult) != PinStatus.Error:
                    return new PinResult(SmartCardErrors.Classify(c.HResult)).Message;
                case TaskCanceledException or TimeoutException:
                    return $"Server {host} neodpovedal včas.";
                case HttpRequestException h when h.InnerException is System.Net.Sockets.SocketException:
                    return $"Server {host} je nedostupný. Skontrolujte pripojenie na internet a firewall.";
            }
        }
        return ex.Message;
    }
}
