using System.Security.Cryptography;
using System.Text;

namespace EzDiag.Core.Nzis;

/// <summary>Funkcia P_SHA1 (RFC 2246, kap. 5), ktorou WS-SecureConversation odvodzuje kľúče.</summary>
public static class PSha1
{
    public static byte[] Derive(byte[] secret, byte[] seed, int length)
    {
        ArgumentNullException.ThrowIfNull(secret);
        ArgumentNullException.ThrowIfNull(seed);
        using var hmac = new HMACSHA1(secret);
        var result = new byte[length];
        var a = seed;
        var offset = 0;
        while (offset < length)
        {
            a = hmac.ComputeHash(a);
            var block = hmac.ComputeHash([.. a, .. seed]);
            var take = Math.Min(block.Length, length - offset);
            Buffer.BlockCopy(block, 0, result, offset, take);
            offset += take;
        }
        return result;
    }

    /// <summary>Odvodený kľúč pre wsc:DerivedKeyToken bez explicitného labelu.</summary>
    public static byte[] DeriveKey(byte[] secret, byte[] nonce, int length, string label = Ns.DefaultDerivedKeyLabel)
        => Derive(secret, [.. Encoding.UTF8.GetBytes(label), .. nonce], length);
}
