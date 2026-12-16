namespace EzDiag.Core.Nzis;

/// <summary>Menné priestory a URI používané pri komunikácii s NZIS (WS-Trust, WS-Security, eHtalk).</summary>
internal static class Ns
{
    public const string Soap12 = "http://www.w3.org/2003/05/soap-envelope";
    public const string Addressing = "http://www.w3.org/2005/08/addressing";
    public const string AnonymousAddress = "http://www.w3.org/2005/08/addressing/anonymous";
    public const string Policy2004 = "http://schemas.xmlsoap.org/ws/2004/09/policy";

    public const string Trust2005 = "http://schemas.xmlsoap.org/ws/2005/02/trust";
    public const string Trust2005IssueAction = "http://schemas.xmlsoap.org/ws/2005/02/trust/RST/Issue";
    public const string Trust2005Issue = "http://schemas.xmlsoap.org/ws/2005/02/trust/Issue";
    public const string Trust2005SymmetricKey = "http://schemas.xmlsoap.org/ws/2005/02/trust/SymmetricKey";

    public const string Wsse = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-secext-1.0.xsd";
    public const string Wsse11 = "http://docs.oasis-open.org/wss/oasis-wss-wssecurity-secext-1.1.xsd";
    public const string Wsu = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-utility-1.0.xsd";
    public const string Base64Binary = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-soap-message-security-1.0#Base64Binary";
    public const string ThumbprintSha1 = "http://docs.oasis-open.org/wss/oasis-wss-soap-message-security-1.1#ThumbprintSHA1";
    public const string EncryptedKeyTokenType = "http://docs.oasis-open.org/wss/oasis-wss-soap-message-security-1.1#EncryptedKey";
    public const string Saml11AssertionId = "http://docs.oasis-open.org/wss/oasis-wss-saml-token-profile-1.0#SAMLAssertionID";
    public const string Saml20Id = "http://docs.oasis-open.org/wss/oasis-wss-saml-token-profile-1.1#SAMLID";
    public const string Saml11TokenType = "http://docs.oasis-open.org/wss/oasis-wss-saml-token-profile-1.1#SAMLV1.1";
    public const string Saml20TokenType = "http://docs.oasis-open.org/wss/oasis-wss-saml-token-profile-1.1#SAMLV2.0";

    public const string SecureConversation13 = "http://docs.oasis-open.org/ws-sx/ws-secureconversation/200512";
    public const string DerivedKeyValueType = "http://docs.oasis-open.org/ws-sx/ws-secureconversation/200512/dk";
    /// <summary>Predvolený label odvodeného kľúča (WS-SecureConversation), keď ho DerivedKeyToken neuvádza.</summary>
    public const string DefaultDerivedKeyLabel = "WS-SecureConversationWS-SecureConversation";

    public const string XmlEnc = "http://www.w3.org/2001/04/xmlenc#";
    public const string RsaOaepMgf1p = "http://www.w3.org/2001/04/xmlenc#rsa-oaep-mgf1p";
    public const string DSig = "http://www.w3.org/2000/09/xmldsig#";
    public const string DSigSha1 = "http://www.w3.org/2000/09/xmldsig#sha1";

    public const string EhtalkService = "http://eHealth.gov.sk/eHtalk";
    public const string EhtalkMessage = "http://eHealth.gov.sk/eHtalkMessage";
    public const string Common = "http://eHealth.gov.sk/Common/v1";
    public const string Jruz = "http://eHealth.gov.sk/JRUZ/v1";

    public const string SyncReceiveAction = "http://eHealth.gov.sk/eHtalk/IeHealthSyncService/Receive";
}
