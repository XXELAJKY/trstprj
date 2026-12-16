using EzDiag.Core.Platform;
using Microsoft.Win32;

namespace EzDiag.Platform.Windows;

public sealed class WindowsRegistry : IRegistry
{
    private static RegistryKey Base(RegistryHiveKind hive, RegistryViewKind view) => RegistryKey.OpenBaseKey(
        hive == RegistryHiveKind.LocalMachine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser,
        view == RegistryViewKind.Registry64 ? RegistryView.Registry64 : RegistryView.Registry32);

    public object? GetValue(RegistryHiveKind hive, RegistryViewKind view, string subKey, string valueName)
    {
        using var root = Base(hive, view);
        using var key = root.OpenSubKey(subKey);
        return key?.GetValue(valueName);
    }

    public IReadOnlyList<string> GetSubKeyNames(RegistryHiveKind hive, RegistryViewKind view, string subKey)
    {
        using var root = Base(hive, view);
        using var key = root.OpenSubKey(subKey);
        return key?.GetSubKeyNames() ?? [];
    }

    public bool KeyExists(RegistryHiveKind hive, RegistryViewKind view, string subKey)
    {
        using var root = Base(hive, view);
        using var key = root.OpenSubKey(subKey);
        return key is not null;
    }

    public void SetDword(RegistryHiveKind hive, RegistryViewKind view, string subKey, string valueName, int value)
    {
        using var root = Base(hive, view);
        using var key = root.CreateSubKey(subKey, writable: true);
        key.SetValue(valueName, value, RegistryValueKind.DWord);
    }
}
