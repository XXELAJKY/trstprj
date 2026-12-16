using System.ComponentModel;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using EzDiag.Core.Platform;

namespace EzDiag.Platform.Windows;

public sealed partial class WindowsServiceManager : IServiceManager
{
    public ServiceInfo Get(string serviceName)
    {
        using var sc = new ServiceController(serviceName);
        try
        {
            var state = sc.Status switch
            {
                ServiceControllerStatus.Running => ServiceState.Running,
                ServiceControllerStatus.Stopped => ServiceState.Stopped,
                ServiceControllerStatus.StartPending => ServiceState.StartPending,
                _ => ServiceState.Other,
            };
            var start = sc.StartType switch
            {
                ServiceStartMode.Automatic => ServiceStartKind.Automatic,
                ServiceStartMode.Manual => ServiceStartKind.Manual,
                ServiceStartMode.Disabled => ServiceStartKind.Disabled,
                _ => ServiceStartKind.Unknown,
            };
            return new ServiceInfo(state, start);
        }
        catch (InvalidOperationException)
        {
            return new ServiceInfo(ServiceState.NotInstalled, ServiceStartKind.Unknown);
        }
    }

    public void EnableAndStart(string serviceName)
    {
        using var sc = new ServiceController(serviceName);
        if (sc.StartType == ServiceStartMode.Disabled)
            SetAutomaticStart(serviceName);
        if (sc.Status != ServiceControllerStatus.Running)
        {
            sc.Start();
            sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(15));
        }
    }

    private const uint ScManagerConnect = 0x0001;
    private const uint ServiceChangeConfig = 0x0002;
    private const uint ServiceNoChange = 0xFFFFFFFF;
    private const uint ServiceAutoStart = 0x00000002;

    private static void SetAutomaticStart(string serviceName)
    {
        var scm = OpenSCManagerW(null, null, ScManagerConnect);
        if (scm == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastPInvokeError());
        try
        {
            var svc = OpenServiceW(scm, serviceName, ServiceChangeConfig);
            if (svc == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastPInvokeError());
            try
            {
                if (!ChangeServiceConfigW(svc, ServiceNoChange, ServiceAutoStart, ServiceNoChange, null, null, IntPtr.Zero, null, null, null, null))
                    throw new Win32Exception(Marshal.GetLastPInvokeError());
            }
            finally
            {
                CloseServiceHandle(svc);
            }
        }
        finally
        {
            CloseServiceHandle(scm);
        }
    }

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr OpenSCManagerW(string? machineName, string? databaseName, uint access);

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr OpenServiceW(IntPtr scManager, string serviceName, uint access);

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ChangeServiceConfigW(IntPtr service, uint serviceType, uint startType, uint errorControl,
        string? binaryPathName, string? loadOrderGroup, IntPtr tagId, string? dependencies, string? serviceStartName, string? password, string? displayName);

    [LibraryImport("advapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseServiceHandle(IntPtr handle);
}
