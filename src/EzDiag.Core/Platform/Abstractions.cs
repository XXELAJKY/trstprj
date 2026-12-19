using System.Security.Cryptography.X509Certificates;

namespace EzDiag.Core.Platform;

/// <summary>Kde v úložisku Windows sa certifikát našiel.</summary>
public enum CertificateLocation
{
    NotFound,
    CurrentUser,
    LocalMachine,
}

/// <summary>Úložisko certifikátov Windows (CurrentUser aj LocalMachine).</summary>
public interface ICertificateStore
{
    /// <summary>Hľadá certifikát podľa SHA-1 odtlačku najprv v LocalMachine, potom v CurrentUser (rovnako ako TestProjekt).</summary>
    CertificateLocation Find(string thumbprint, StoreName storeName);

    /// <summary>Pridá certifikát do úložiska aktuálneho používateľa. Pri Root zobrazí Windows potvrdzovacie okno.</summary>
    void InstallForCurrentUser(X509Certificate2 certificate, StoreName storeName);

    /// <summary>Osobné certifikáty aktuálneho používateľa (CurrentUser\My), kam Windows propaguje certifikáty z karty.</summary>
    IReadOnlyList<X509Certificate2> GetPersonalCertificates();
}

public enum RegistryHiveKind
{
    LocalMachine,
    CurrentUser,
}

public enum RegistryViewKind
{
    Registry64,
    Registry32,
}

public interface IRegistry
{
    object? GetValue(RegistryHiveKind hive, RegistryViewKind view, string subKey, string valueName);

    IReadOnlyList<string> GetSubKeyNames(RegistryHiveKind hive, RegistryViewKind view, string subKey);

    bool KeyExists(RegistryHiveKind hive, RegistryViewKind view, string subKey);

    void SetDword(RegistryHiveKind hive, RegistryViewKind view, string subKey, string valueName, int value);
}

public enum ServiceState
{
    NotInstalled,
    Stopped,
    StartPending,
    Running,
    Other,
}

public enum ServiceStartKind
{
    Unknown,
    Automatic,
    Manual,
    Disabled,
}

public sealed record ServiceInfo(ServiceState State, ServiceStartKind StartKind);

public interface IServiceManager
{
    ServiceInfo Get(string serviceName);

    /// <summary>Nastaví automatické spúšťanie (ak bolo vypnuté) a spustí službu. Vyžaduje práva správcu.</summary>
    void EnableAndStart(string serviceName);
}

/// <summary>Stav jednej čítačky podľa PC/SC (winscard).</summary>
public sealed record SmartCardReaderState(string Name, bool CardPresent, bool CardInUse, string? Atr);

public sealed class SmartCardServiceUnavailableException(string message) : Exception(message);

public interface ISmartCardReaders
{
    /// <summary>Zoznam čítačiek. Prázdny zoznam = žiadna čítačka. Ak nebeží služba, hodí <see cref="SmartCardServiceUnavailableException"/>.</summary>
    IReadOnlyList<SmartCardReaderState> GetReaders();
}

/// <summary>Informácie o OS a procese pre hlavičku správy.</summary>
public interface IHostInfo
{
    string MachineName { get; }
    string UserName { get; }
    string OsDescription { get; }
    bool IsElevated { get; }
}

/// <summary>Všetko, čo kontroly potrebujú od operačného systému. Na Windows ho dodá EzDiag.Platform.Windows, v testoch falošné implementácie.</summary>
public sealed record PlatformServices(
    ICertificateStore Certificates,
    IRegistry Registry,
    IServiceManager Services,
    ISmartCardReaders Readers,
    INetworkProbe Network,
    ITimeSource Time,
    IChainValidator ChainValidator,
    IHostInfo Host);
