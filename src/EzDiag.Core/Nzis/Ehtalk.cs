using System.Globalization;
using System.Xml;

namespace EzDiag.Core.Nzis;

/// <summary>Kontext používateľa v hlavičke eHtalk (odbornosť a OUPZS, za ktoré sa pracovník hlási).</summary>
public sealed record UserContext(string SpecializationCode, string OupzsCode, string OupzsOid = UserContext.OupzsRootOid)
{
    public const string SpecializationSchemeOid = "1.3.158.00165387.100.10.34";
    public const string OupzsRootOid = "1.3.158.00165387.100.40.70";

    /// <summary>Predvolené hodnoty TestProjektu (NzisApiProxy), keď pracovník ešte nemá vybraný kontext.</summary>
    public static UserContext Default { get; } = new("00000461517", "00020008694");
}

public sealed record EhtalkResult(string Code, string? Message, XmlElement? Data)
{
    public bool IsOk => Code == "0";
}

/// <summary>Správy eHtalk 2.0 pre synchrónnu službu (IeHealthSyncService.GetData).</summary>
public static class Ehtalk
{
    public const string ZprRootOid = "1.3.158.00165387.100.40.90";

    /// <summary>Telo SOAP správy s požiadavkou DajZPr_v1 (register zdravotníckych pracovníkov JRÚZ).</summary>
    public static string BuildDajZPr(string zprId, UserContext context, DateTime now, Guid messageId, Guid correlationId)
    {
        var data = $"""<DajZPr_Request xmlns="{Ns.Jruz}"><IdZPr><extension>{WsTrust.Esc(zprId)}</extension><root><oid>{ZprRootOid}</oid></root></IdZPr><Aktualnost_Metadata><Datum>{now.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture)}</Datum></Aktualnost_Metadata></DajZPr_Request>""";
        return BuildGetData("DajZPr_v1", data, context, messageId, correlationId);
    }

    /// <summary>
    /// Obal GetData tak, ako ho serializuje WCF (XmlSerializerFormat, wrapped): GetData/value v mennom priestore kontraktu,
    /// obsah správy v mennom priestore eHtalkMessage, kontext používateľa v Common/v1.
    /// </summary>
    public static string BuildGetData(string messageClass, string dataXml, UserContext context, Guid messageId, Guid correlationId) =>
        $"""<GetData xmlns="{Ns.EhtalkService}"><value xmlns:m="{Ns.EhtalkMessage}" xmlns:c="{Ns.Common}"><m:EnvelopeVersion>2.0</m:EnvelopeVersion><m:Header><m:MessageInfo><m:Class>{WsTrust.Esc(messageClass)}</m:Class><m:MessageID>{messageId:D}</m:MessageID><m:CorrelationID>{correlationId:D}</m:CorrelationID><m:BusinessID/><m:ChannelInfoReply/></m:MessageInfo><m:SenderInfo><m:SecurityToken/><m:UserContext><c:Specialization><c:codingSchemeOID>{UserContext.SpecializationSchemeOid}</c:codingSchemeOID><c:codingSchemeVersion>1</c:codingSchemeVersion><c:codeValue>{WsTrust.Esc(context.SpecializationCode)}</c:codeValue></c:Specialization><c:IdentifikatorOUPZS><c:extension>{WsTrust.Esc(context.OupzsCode)}</c:extension><c:rootOID>{WsTrust.Esc(context.OupzsOid)}</c:rootOID></c:IdentifikatorOUPZS></m:UserContext></m:SenderInfo></m:Header><m:Body><m:Data>{dataXml}</m:Data><m:Result><m:Code>0</m:Code><m:Message/></m:Result></m:Body></value></GetData>""";

    public static EhtalkResult ParseResponse(string soap)
    {
        var doc = SoapXml.Load(soap);
        SoapXml.ThrowIfFault(doc, "Služba eZdravia (ESB)");
        var ns = SoapXml.Namespaces(doc);
        var body = doc.SelectSingleNode("//m:Body[m:Result]", ns) as XmlElement
            ?? throw new NzisServiceException("Odpoveď služby eZdravia neobsahuje správu eHtalk.");
        var code = body.SelectSingleNode("m:Result/m:Code", ns)?.InnerText.Trim() ?? "";
        var message = body.SelectSingleNode("m:Result/m:Message", ns)?.InnerText.Trim();
        var details = body.SelectNodes("m:Result/m:Details//*[not(*)]", ns);
        if (string.IsNullOrEmpty(message) && details is { Count: > 0 })
            message = string.Join("; ", details.Cast<XmlNode>().Select(n => n.InnerText.Trim()).Where(t => t.Length > 0));
        var data = body.SelectSingleNode("m:Data/*", ns) as XmlElement;
        return new EhtalkResult(code, string.IsNullOrEmpty(message) ? null : message, data);
    }
}
