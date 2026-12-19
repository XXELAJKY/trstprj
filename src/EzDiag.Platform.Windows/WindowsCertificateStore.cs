using System.Security.Cryptography.X509Certificates;
using EzDiag.Core.Platform;

namespace EzDiag.Platform.Windows;

public sealed class WindowsCertificateStore : ICertificateStore
{
    public CertificateLocation Find(string thumbprint, StoreName storeName)
    {
        if (Contains(StoreLocation.LocalMachine, storeName, thumbprint))
            return CertificateLocation.LocalMachine;
        if (Contains(StoreLocation.CurrentUser, storeName, thumbprint))
            return CertificateLocation.CurrentUser;
        return CertificateLocation.NotFound;
    }

    private static bool Contains(StoreLocation location, StoreName name, string thumbprint)
    {
        using var store = new X509Store(name, location);
        store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
        var found = store.Certificates.Find(X509FindType.FindByThumbprint, thumbprint, validOnly: false);
        try
        {
            return found.Count > 0;
        }
        finally
        {
            foreach (var c in found) c.Dispose();
        }
    }

    public void InstallForCurrentUser(X509Certificate2 certificate, StoreName storeName)
    {
        using var store = new X509Store(storeName, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadWrite);
        store.Add(certificate);
    }

    public IReadOnlyList<X509Certificate2> GetPersonalCertificates()
    {
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
        return store.Certificates.Cast<X509Certificate2>().ToList();
    }
}
