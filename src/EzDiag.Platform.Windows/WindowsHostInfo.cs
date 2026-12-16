using System.Runtime.InteropServices;
using System.Security.Principal;
using EzDiag.Core.Platform;

namespace EzDiag.Platform.Windows;

public sealed class WindowsHostInfo : IHostInfo
{
    public string MachineName => Environment.MachineName;
    public string UserName => Environment.UserDomainName + "\\" + Environment.UserName;
    public string OsDescription => $"{RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})";

    public bool IsElevated
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }
}

public static class WindowsPlatform
{
    public static PlatformServices Create() => new(
        new WindowsCertificateStore(),
        new WindowsRegistry(),
        new WindowsServiceManager(),
        new WinSCardReaders(),
        new DefaultNetworkProbe(),
        new SystemTimeSource(),
        new X509ChainValidator(),
        new WindowsHostInfo());
}
