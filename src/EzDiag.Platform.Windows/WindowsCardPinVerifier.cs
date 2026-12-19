using System.Runtime.Versioning;
using System.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using EzDiag.Core.Card;

namespace EzDiag.Platform.Windows;

/// <summary>
/// Odovzdá PIN ovládaču karty a overí ho skúšobným podpisom.
/// Pri kľúči CNG (Microsoft Smart Card Key Storage Provider) cez vlastnosť „SmartCardPin“,
/// pri staršom CSP cez CspParameters.KeyPassword. Ovládač karty si PIN podrží pre tento proces,
/// takže následné TLS spojenie s kartou ho už nepýta. PIN sa nikam neukladá.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsCardPinVerifier : ICardPinVerifier
{
    private const string SmartCardPinProperty = "SmartCardPin";

    public PinResult Verify(X509Certificate2 certificate, string pin)
    {
        try
        {
            using var key = certificate.GetRSAPrivateKey();
            switch (key)
            {
                case null:
                    return new PinResult(PinStatus.Error, "certifikát nemá prístupný súkromný kľúč");
                case RSACng cng:
                    cng.Key.SetProperty(new CngProperty(SmartCardPinProperty, Encoding.Unicode.GetBytes(pin + "\0"), CngPropertyOptions.None));
                    TestSign(cng);
                    return new PinResult(PinStatus.Ok);
                case RSACryptoServiceProvider csp:
                    return VerifyCsp(csp, pin);
                default:
                    return new PinResult(PinStatus.NotSupported, key.GetType().Name);
            }
        }
        catch (CryptographicException ex)
        {
            var status = SmartCardErrors.Classify(ex.HResult);
            return new PinResult(status, status == PinStatus.Error ? $"{ex.Message} (0x{ex.HResult:X8})" : null);
        }
    }

    private static PinResult VerifyCsp(RSACryptoServiceProvider csp, string pin)
    {
        var info = csp.CspKeyContainerInfo;
        using var password = new SecureString();
        foreach (var c in pin)
            password.AppendChar(c);
        var parameters = new CspParameters(info.ProviderType, info.ProviderName, info.KeyContainerName)
        {
            KeyNumber = (int)info.KeyNumber,
            Flags = CspProviderFlags.UseExistingKey | CspProviderFlags.NoPrompt,
            KeyPassword = password,
        };
        using var withPin = new RSACryptoServiceProvider(parameters);
        TestSign(withPin);
        return new PinResult(PinStatus.Ok);
    }

    private static void TestSign(RSA rsa)
    {
        var data = RandomNumberGenerator.GetBytes(32);
        rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    }
}
