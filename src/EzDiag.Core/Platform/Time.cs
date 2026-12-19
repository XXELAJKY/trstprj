using System.Net.Sockets;

namespace EzDiag.Core.Platform;

public interface ITimeSource
{
    DateTimeOffset UtcNow { get; }

    /// <summary>Čas zo servera NTP (UTC).</summary>
    Task<DateTimeOffset> GetNetworkTimeAsync(string ntpServer, CancellationToken cancellationToken);
}

public sealed class SystemTimeSource : ITimeSource
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;

    public async Task<DateTimeOffset> GetNetworkTimeAsync(string ntpServer, CancellationToken cancellationToken)
    {
        var request = new byte[48];
        request[0] = 0x1B; // LI = 0, VN = 3, Mode = 3 (client)
        using var udp = new UdpClient();
        udp.Connect(ntpServer, 123);
        await udp.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var response = await udp.ReceiveAsync(cancellationToken).ConfigureAwait(false);
        return Ntp.ParseTransmitTimestamp(response.Buffer);
    }
}

public static class Ntp
{
    private static readonly DateTimeOffset Epoch = new(1900, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Prečíta Transmit Timestamp (bajty 40–47) z odpovede NTP.</summary>
    public static DateTimeOffset ParseTransmitTimestamp(ReadOnlySpan<byte> packet)
    {
        if (packet.Length < 48)
            throw new FormatException("Odpoveď NTP je kratšia ako 48 bajtov.");
        ulong seconds = (ulong)packet[40] << 24 | (ulong)packet[41] << 16 | (ulong)packet[42] << 8 | packet[43];
        ulong fraction = (ulong)packet[44] << 24 | (ulong)packet[45] << 16 | (ulong)packet[46] << 8 | packet[47];
        var milliseconds = seconds * 1000 + fraction * 1000 / 0x1_0000_0000UL;
        return Epoch.AddMilliseconds(milliseconds);
    }
}
