using System.Security.Cryptography.X509Certificates;

namespace EzDiag.Core.Card;

public enum PinStatus
{
    Ok,
    WrongPin,
    Blocked,
    CardRemoved,
    Cancelled,
    /// <summary>Kľúč karty nepodporuje zadanie PIN z aplikácie; PIN si vypýta okno Windows.</summary>
    NotSupported,
    Error,
}

public sealed record PinResult(PinStatus Status, string? Detail = null)
{
    public string Message => Status switch
    {
        PinStatus.Ok => "PIN je správny.",
        PinStatus.WrongPin => "Nesprávny PIN. Po troch nesprávnych pokusoch sa karta zablokuje.",
        PinStatus.Blocked => "PIN je zablokovaný. Odblokujte ho PUK kódom (aktivačný portál NCZI).",
        PinStatus.CardRemoved => "Karta bola vybratá z čítačky.",
        PinStatus.Cancelled => "Zadanie PIN bolo zrušené.",
        PinStatus.NotSupported => "PIN si vypýta okno Windows.",
        _ => "PIN sa nepodarilo overiť" + (Detail is null ? "." : ": " + Detail),
    };
}

/// <summary>Odovzdá PIN do karty k súkromnému kľúču certifikátu a overí ho skúšobným podpisom. PIN sa nikam neukladá.</summary>
public interface ICardPinVerifier
{
    PinResult Verify(X509Certificate2 certificate, string pin);
}

/// <summary>Kódy chýb PC/SC, ktoré vracia ovládač karty.</summary>
public static class SmartCardErrors
{
    public const int WrongPin = unchecked((int)0x8010006B);
    public const int PinBlocked = unchecked((int)0x8010006C);
    public const int CardRemoved = unchecked((int)0x80100069);
    public const int NoSmartCard = unchecked((int)0x8010000C);
    public const int Cancelled = unchecked((int)0x8010006E);
    public const int UserCancelled = unchecked((int)0x800704C7);

    public static PinStatus Classify(int hresult) => hresult switch
    {
        WrongPin => PinStatus.WrongPin,
        PinBlocked => PinStatus.Blocked,
        CardRemoved or NoSmartCard => PinStatus.CardRemoved,
        Cancelled or UserCancelled => PinStatus.Cancelled,
        _ => PinStatus.Error,
    };
}
