using System.Security.Cryptography.X509Certificates;
using EzDiag.Core.Platform;

namespace EzDiag.Core.Tests;

internal sealed class FakeCertStore : ICertificateStore
{
    public Dictionary<(string, StoreName), CertificateLocation> Installed { get; } = [];
    public List<X509Certificate2> Personal { get; } = [];
    public CertificateLocation Find(string thumbprint, StoreName storeName) =>
        Installed.TryGetValue((thumbprint.ToLowerInvariant(), storeName), out var l) ? l : CertificateLocation.NotFound;
    public void InstallForCurrentUser(X509Certificate2 certificate, StoreName storeName) =>
        Installed[(certificate.Thumbprint.ToLowerInvariant(), storeName)] = CertificateLocation.CurrentUser;
    public IReadOnlyList<X509Certificate2> GetPersonalCertificates() => Personal;
}

internal sealed class FakeRegistry : IRegistry
{
    public Dictionary<(RegistryViewKind, string, string), object> Values { get; } = [];
    public HashSet<string> Keys { get; } = [];
    public Dictionary<(RegistryViewKind, string), List<string>> SubKeys { get; } = [];
    public object? GetValue(RegistryHiveKind hive, RegistryViewKind view, string subKey, string valueName) =>
        Values.TryGetValue((view, subKey, valueName), out var v) ? v : null;
    public IReadOnlyList<string> GetSubKeyNames(RegistryHiveKind hive, RegistryViewKind view, string subKey) =>
        SubKeys.TryGetValue((view, subKey), out var l) ? l : [];
    public bool KeyExists(RegistryHiveKind hive, RegistryViewKind view, string subKey) => Keys.Contains(subKey);
    public void SetDword(RegistryHiveKind hive, RegistryViewKind view, string subKey, string valueName, int value) =>
        Values[(view, subKey, valueName)] = value;
}

internal sealed class FakeServices(ServiceInfo info) : IServiceManager
{
    public ServiceInfo Info { get; set; } = info;
    public ServiceInfo Get(string serviceName) => Info;
    public void EnableAndStart(string serviceName) => Info = new ServiceInfo(ServiceState.Running, ServiceStartKind.Automatic);
}

internal sealed class FakeReaders(Func<IReadOnlyList<SmartCardReaderState>> get) : ISmartCardReaders
{
    public IReadOnlyList<SmartCardReaderState> GetReaders() => get();
}

internal sealed class FakeTime(DateTimeOffset now, Func<DateTimeOffset> network) : ITimeSource
{
    public DateTimeOffset UtcNow => now;
    public Task<DateTimeOffset> GetNetworkTimeAsync(string ntpServer, CancellationToken cancellationToken) => Task.FromResult(network());
}

internal sealed class FakeChain(bool ok, params string[] problems) : IChainValidator
{
    public ChainValidationResult Validate(X509Certificate2 certificate, bool checkRevocation) => new(ok, problems, [certificate.Subject]);
}
