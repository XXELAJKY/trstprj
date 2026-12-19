using System.Security.Cryptography.X509Certificates;

namespace EzDiag.Core.Platform;

public sealed record ChainValidationResult(bool IsValid, IReadOnlyList<string> Problems, IReadOnlyList<string> ChainSubjects);

public interface IChainValidator
{
    ChainValidationResult Validate(X509Certificate2 certificate, bool checkRevocation);
}

public sealed class X509ChainValidator : IChainValidator
{
    public ChainValidationResult Validate(X509Certificate2 certificate, bool checkRevocation)
    {
        using var chain = new X509Chain();
        chain.ChainPolicy.RevocationMode = checkRevocation ? X509RevocationMode.Online : X509RevocationMode.NoCheck;
        chain.ChainPolicy.RevocationFlag = X509RevocationFlag.EntireChain;
        chain.ChainPolicy.UrlRetrievalTimeout = TimeSpan.FromSeconds(10);
        var ok = chain.Build(certificate);
        var problems = chain.ChainStatus
            .Where(s => s.Status != X509ChainStatusFlags.NoError)
            .Select(s => $"{s.Status}: {s.StatusInformation.Trim()}")
            .Distinct()
            .ToList();
        var subjects = chain.ChainElements.Select(e => e.Certificate.Subject).ToList();
        return new ChainValidationResult(ok, problems, subjects);
    }
}
