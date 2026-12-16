using System.Runtime.InteropServices;
using EzDiag.Core.Platform;

namespace EzDiag.Platform.Windows;

/// <summary>Zoznam čítačiek a stav kariet cez PC/SC (winscard.dll). Karta sa neotvára, PIN sa nepýta.</summary>
public sealed partial class WinSCardReaders : ISmartCardReaders
{
    private const uint ScardScopeUser = 0;
    private const int ScardSSuccess = 0;
    private const int ScardENoService = unchecked((int)0x8010001D);
    private const int ScardEServiceStopped = unchecked((int)0x8010001E);
    private const int ScardENoReadersAvailable = unchecked((int)0x8010002E);
    private const uint ScardStateUnaware = 0x0000;
    private const uint ScardStatePresent = 0x0020;
    private const uint ScardStateInUse = 0x0100;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ScardReaderState
    {
        [MarshalAs(UnmanagedType.LPWStr)] public string szReader;
        public IntPtr pvUserData;
        public uint dwCurrentState;
        public uint dwEventState;
        public uint cbAtr;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 36)] public byte[] rgbAtr;
    }

    public IReadOnlyList<SmartCardReaderState> GetReaders()
    {
        var rc = SCardEstablishContext(ScardScopeUser, IntPtr.Zero, IntPtr.Zero, out var ctx);
        ThrowIfServiceDown(rc);
        if (rc != ScardSSuccess)
            throw new InvalidOperationException($"SCardEstablishContext zlyhal: 0x{rc:X8}");
        try
        {
            var names = ListReaders(ctx);
            if (names.Count == 0)
                return [];

            var states = names.Select(n => new ScardReaderState { szReader = n, dwCurrentState = ScardStateUnaware, rgbAtr = new byte[36] }).ToArray();
            rc = SCardGetStatusChangeW(ctx, 0, states, states.Length);
            if (rc != ScardSSuccess)
                return names.Select(n => new SmartCardReaderState(n, false, false, null)).ToList();

            return states.Select(s => new SmartCardReaderState(
                s.szReader,
                (s.dwEventState & ScardStatePresent) != 0,
                (s.dwEventState & ScardStateInUse) != 0,
                s.cbAtr > 0 ? Convert.ToHexString(s.rgbAtr, 0, (int)Math.Min(s.cbAtr, 36u)) : null)).ToList();
        }
        finally
        {
            SCardReleaseContext(ctx);
        }
    }

    private static List<string> ListReaders(IntPtr ctx)
    {
        uint len = 0;
        var rc = SCardListReadersW(ctx, null, null, ref len);
        if (rc == ScardENoReadersAvailable) return [];
        ThrowIfServiceDown(rc);
        if (rc != ScardSSuccess) throw new InvalidOperationException($"SCardListReaders zlyhal: 0x{rc:X8}");
        var buffer = new char[len];
        rc = SCardListReadersW(ctx, null, buffer, ref len);
        if (rc == ScardENoReadersAvailable) return [];
        if (rc != ScardSSuccess) throw new InvalidOperationException($"SCardListReaders zlyhal: 0x{rc:X8}");
        return new string(buffer, 0, (int)len).Split('\0', StringSplitOptions.RemoveEmptyEntries).ToList();
    }

    private static void ThrowIfServiceDown(int rc)
    {
        if (rc is ScardENoService or ScardEServiceStopped)
            throw new SmartCardServiceUnavailableException($"Služba Inteligentná karta nebeží (0x{rc:X8}).");
    }

    [LibraryImport("winscard.dll")]
    private static partial int SCardEstablishContext(uint scope, IntPtr reserved1, IntPtr reserved2, out IntPtr context);

    [LibraryImport("winscard.dll")]
    private static partial int SCardReleaseContext(IntPtr context);

    [DllImport("winscard.dll", CharSet = CharSet.Unicode)]
    private static extern int SCardListReadersW(IntPtr context, string? groups, char[]? readers, ref uint length);

    [DllImport("winscard.dll", CharSet = CharSet.Unicode)]
    private static extern int SCardGetStatusChangeW(IntPtr context, uint timeout, [In, Out] ScardReaderState[] states, int count);
}
