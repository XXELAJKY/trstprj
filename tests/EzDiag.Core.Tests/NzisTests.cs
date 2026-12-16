using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Xml;
using EzDiag.Core.Card;
using EzDiag.Core.Environments;
using EzDiag.Core.Nzis;

namespace EzDiag.Core.Tests;

public class NzisTests
{
    private const string Saml11AssertionId = "_a1b2c3d4-0000-1111-2222-333344445555";

    private static readonly byte[] ProofKey = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();

    internal static string Rstr(string assertionId = Saml11AssertionId) => $"""
        <s:Envelope xmlns:s="http://www.w3.org/2003/05/soap-envelope" xmlns:a="http://www.w3.org/2005/08/addressing" xmlns:u="http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-utility-1.0.xsd">
          <s:Header><a:Action s:mustUnderstand="1">http://schemas.xmlsoap.org/ws/2005/02/trust/RSTR/Issue</a:Action></s:Header>
          <s:Body>
            <t:RequestSecurityTokenResponse xmlns:t="http://schemas.xmlsoap.org/ws/2005/02/trust">
              <t:Lifetime><u:Created>2026-12-16T10:00:00.000Z</u:Created><u:Expires>2026-12-16T14:00:00.000Z</u:Expires></t:Lifetime>
              <wsp:AppliesTo xmlns:wsp="http://schemas.xmlsoap.org/ws/2004/09/policy"><a:EndpointReference><a:Address>http://services.infra.npz.sk/</a:Address></a:EndpointReference></wsp:AppliesTo>
              <t:RequestedSecurityToken><saml:Assertion MajorVersion="1" MinorVersion="1" AssertionID="{assertionId}" Issuer="http://fs-zpr" IssueInstant="2026-12-16T10:00:00.000Z" xmlns:saml="urn:oasis:names:tc:SAML:1.0:assertion"><saml:AttributeStatement><saml:Subject><saml:NameIdentifier>12345678901</saml:NameIdentifier></saml:Subject></saml:AttributeStatement></saml:Assertion></t:RequestedSecurityToken>
              <t:RequestedAttachedReference><o:SecurityTokenReference xmlns:o="http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-secext-1.0.xsd"><o:KeyIdentifier ValueType="http://docs.oasis-open.org/wss/oasis-wss-saml-token-profile-1.0#SAMLAssertionID">{assertionId}</o:KeyIdentifier></o:SecurityTokenReference></t:RequestedAttachedReference>
              <t:RequestedProofToken><t:BinarySecret>{Convert.ToBase64String(ProofKey)}</t:BinarySecret></t:RequestedProofToken>
              <t:TokenType>urn:oasis:names:tc:SAML:1.0:assertion</t:TokenType>
              <t:RequestType>http://schemas.xmlsoap.org/ws/2005/02/trust/Issue</t:RequestType>
              <t:KeyType>http://schemas.xmlsoap.org/ws/2005/02/trust/SymmetricKey</t:KeyType>
            </t:RequestSecurityTokenResponse>
          </s:Body>
        </s:Envelope>
        """;

    internal const string DajZPrResponse = """
        <s:Envelope xmlns:s="http://www.w3.org/2003/05/soap-envelope"><s:Header/><s:Body>
        <GetDataResponse xmlns="http://eHealth.gov.sk/eHtalk"><GetDataResult>
        <EnvelopeVersion xmlns="http://eHealth.gov.sk/eHtalkMessage">2.0</EnvelopeVersion>
        <Body xmlns="http://eHealth.gov.sk/eHtalkMessage"><Data>
          <DajZPr_Response xmlns="http://eHealth.gov.sk/JRUZ/v1"><ZdravotnickyPracovnik>
            <IdZPr><extension>12345678901</extension><root><oid>1.3.158.00165387.100.40.90</oid></root></IdZPr>
            <OdbornaSposobilost><ZdravotnickaOdbornost><codeValue>00000000020</codeValue><displayName>všeobecné lekárstvo</displayName></ZdravotnickaOdbornost><Povolanie><codeValue>1</codeValue><displayName>lekár</displayName></Povolanie><Platnost><DatumOd>2015-09-01</DatumOd></Platnost></OdbornaSposobilost>
            <KodZPr><KodZPr><codeValue>A12345020</codeValue></KodZPr></KodZPr>
            <PravnyVztahZPr_Subjekt><Platnost><DatumOd>2015-09-01</DatumOd></Platnost><PracovnyUvazok>1.0</PracovnyUvazok><TypPravnehoVztahu><codeValue>1</codeValue><displayName>pracovný pomer</displayName></TypPravnehoVztahu>
              <VykonavanaPraca><Povolanie><displayName>lekár</displayName></Povolanie><ZdravotnickaOdbornost><codeValue>00000000020</codeValue><displayName>všeobecné lekárstvo</displayName></ZdravotnickaOdbornost><IdOUPZS><extension>00020772158</extension><root><oid>1.3.158.00165387.100.40.70</oid></root></IdOUPZS><MiestoVykonu><displayName>Ratnovce</displayName></MiestoVykonu><Platnost><DatumOd>2015-09-01</DatumOd></Platnost></VykonavanaPraca>
              <ID><IdentifierValue>00020772158</IdentifierValue></ID></PravnyVztahZPr_Subjekt>
            <PravnyVztahZPr_Subjekt><Platnost><DatumOd>2012-01-01</DatumOd><DatumDo>2015-08-31</DatumDo></Platnost><PracovnyUvazok>0.5</PracovnyUvazok><TypPravnehoVztahu><displayName>dohoda</displayName></TypPravnehoVztahu></PravnyVztahZPr_Subjekt>
            <PersonData><PhysicalPerson><PersonName><GivenName>Jana</GivenName><FamilyName primary="true">Ukážková</FamilyName></PersonName></PhysicalPerson></PersonData>
            <TitulyZPr><TitulPredMenomZPr><displayName>MUDr.</displayName></TitulPredMenomZPr></TitulyZPr>
          </ZdravotnickyPracovnik></DajZPr_Response>
        </Data><Result><Code>0</Code><Message/></Result></Body>
        </GetDataResult></GetDataResponse></s:Body></s:Envelope>
        """;

    [Fact]
    public void PSha1_matches_reference_implementation()
    {
        var key = PSha1.DeriveKey(Enumerable.Range(0, 32).Select(i => (byte)i).ToArray(), Enumerable.Range(100, 16).Select(i => (byte)i).ToArray(), 24);
        Assert.Equal("adc62b25770d1745a081ac416f9ee703d22a19efd7505da7", Convert.ToHexStringLower(key));
    }

    [Fact]
    public void Issue_request_targets_certificate_transport_endpoint()
    {
        var issuer = WsTrust.IssuerUri(EnvironmentProfile.Prod.StsBaseUri);
        Assert.Equal("https://certauth.fs-zpr.infra.npz.sk/adfs/services/Trust/2005/CertificateTransport/", issuer.ToString());
        var xml = WsTrust.BuildIssueRequest(issuer, EnvironmentProfile.Prod.TargetServiceIdentifier, Guid.Empty, Guid.Empty);
        var doc = new XmlDocument();
        doc.LoadXml(xml);
        var ns = new XmlNamespaceManager(doc.NameTable);
        ns.AddNamespace("t", "http://schemas.xmlsoap.org/ws/2005/02/trust");
        ns.AddNamespace("a", "http://www.w3.org/2005/08/addressing");
        Assert.Equal("http://services.infra.npz.sk/", doc.SelectSingleNode("//t:RequestSecurityToken/*[local-name()='AppliesTo']/a:EndpointReference/a:Address", ns)!.InnerText);
        Assert.Equal("http://schemas.xmlsoap.org/ws/2005/02/trust/SymmetricKey", doc.SelectSingleNode("//t:KeyType", ns)!.InnerText);
        Assert.Null(doc.SelectSingleNode("//t:Entropy", ns));
    }

    [Fact]
    public void Issue_response_is_parsed()
    {
        var token = WsTrust.ParseIssueResponse(Rstr());
        Assert.Equal(Saml11AssertionId, token.AssertionId);
        Assert.False(token.IsSaml2);
        Assert.Equal(ProofKey, token.ProofKey);
        Assert.Equal("Assertion", token.TokenXml.LocalName);
        Assert.Equal(new DateTimeOffset(2026, 12, 16, 14, 0, 0, TimeSpan.Zero), token.Expires);
        Assert.True(token.IsUsable(new DateTimeOffset(2026, 12, 16, 13, 50, 0, TimeSpan.Zero)));
        Assert.False(token.IsUsable(new DateTimeOffset(2026, 12, 16, 13, 57, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void Soap_fault_becomes_readable_error()
    {
        const string fault = """<s:Envelope xmlns:s="http://www.w3.org/2003/05/soap-envelope"><s:Body><s:Fault><s:Code><s:Value>s:Sender</s:Value><s:Subcode><s:Value xmlns:a="http://schemas.xmlsoap.org/ws/2005/02/trust">a:FailedAuthentication</s:Value></s:Subcode></s:Code><s:Reason><s:Text xml:lang="en-US">ID3242: The security token could not be authenticated or authorized.</s:Text></s:Reason></s:Fault></s:Body></s:Envelope>""";
        var ex = Assert.Throws<NzisServiceException>(() => WsTrust.ParseIssueResponse(fault));
        Assert.Contains("ID3242", ex.Message);
        Assert.Equal("a:FailedAuthentication", ex.Code);
    }

    [Fact]
    public void Esb_envelope_has_spec_header_layout_and_valid_signatures()
    {
        using var esbKey = RSA.Create(2048);
        var req = new CertificateRequest("CN=services.infra.npz.sk", esbKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var esbCert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        var token = WsTrust.ParseIssueResponse(Rstr());
        var builder = new EsbEnvelopeBuilder();
        var body = Ehtalk.BuildDajZPr("12345678901", UserContext.Default, new DateTime(2026, 12, 16, 10, 0, 0), Guid.NewGuid(), Guid.NewGuid());

        var xml = builder.Build(token, esbCert, EnvironmentProfile.Prod.EsbSyncLogical, "http://eHealth.gov.sk/eHtalk/IeHealthSyncService/Receive", body, DateTimeOffset.UtcNow, Guid.NewGuid());

        var doc = new XmlDocument { PreserveWhitespace = true };
        doc.LoadXml(xml);
        var ns = new XmlNamespaceManager(doc.NameTable);
        ns.AddNamespace("s", "http://www.w3.org/2003/05/soap-envelope");
        ns.AddNamespace("o", "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-secext-1.0.xsd");
        ns.AddNamespace("e", "http://www.w3.org/2001/04/xmlenc#");
        ns.AddNamespace("c", "http://docs.oasis-open.org/ws-sx/ws-secureconversation/200512");
        ns.AddNamespace("d", "http://www.w3.org/2000/09/xmldsig#");
        ns.AddNamespace("a", "http://www.w3.org/2005/08/addressing");

        var security = (XmlElement)doc.SelectSingleNode("/s:Envelope/s:Header/o:Security", ns)!;
        var order = security.ChildNodes.OfType<XmlElement>().Select(e => e.LocalName).ToArray();
        Assert.Equal(["Timestamp", "EncryptedKey", "DerivedKeyToken", "Assertion", "DerivedKeyToken", "Signature", "Signature"], order);
        Assert.Equal("http://services.infra.npz.sk/ESB.SyncServiceExt/Service.svc", doc.SelectSingleNode("//a:To", ns)!.InnerText);

        // EncryptedKey: ESB ho rozšifruje svojím kľúčom (RSA-OAEP SHA-1) a dostane symetrický kľúč správy.
        var cipher = Convert.FromBase64String(security.SelectSingleNode("e:EncryptedKey/e:CipherData/e:CipherValue", ns)!.InnerText);
        var symmetric = esbKey.Decrypt(cipher, RSAEncryptionPadding.OaepSHA1);
        Assert.Equal(builder.LastSymmetricKey, symmetric);
        Assert.Equal(Convert.ToBase64String(esbCert.GetCertHash()), security.SelectSingleNode("e:EncryptedKey/d:KeyInfo/o:SecurityTokenReference/o:KeyIdentifier", ns)!.InnerText);

        var dks = security.SelectNodes("c:DerivedKeyToken", ns)!.Cast<XmlElement>().ToArray();
        var key1 = PSha1.DeriveKey(symmetric, Convert.FromBase64String(dks[0]["Nonce", ns.LookupNamespace("c")!]!.InnerText), 24);
        var key2 = PSha1.DeriveKey(ProofKey, Convert.FromBase64String(dks[1]["Nonce", ns.LookupNamespace("c")!]!.InnerText), 24);

        var signatures = security.SelectNodes("d:Signature", ns)!.Cast<XmlElement>().ToArray();
        var primary = new WsuSignedXml(doc);
        primary.LoadXml(signatures[0]);
        Assert.Equal(6, primary.SignedInfo!.References.Count);
        using (var h = new HMACSHA1(key1))
            Assert.True(primary.CheckSignature(h));

        var endorsing = new WsuSignedXml(doc);
        endorsing.LoadXml(signatures[1]);
        Assert.Equal("#" + signatures[0].GetAttribute("Id"), ((Reference)endorsing.SignedInfo!.References[0]!).Uri);
        using (var h = new HMACSHA1(key2))
            Assert.True(endorsing.CheckSignature(h));

        // Zmena tela správy musí podpis zneplatniť.
        doc.SelectSingleNode("//*[local-name()='DajZPr_Request']//*[local-name()='extension']")!.InnerText = "99999999999";
        var tampered = new WsuSignedXml(doc);
        tampered.LoadXml(signatures[0]);
        using (var h = new HMACSHA1(key1))
            Assert.False(tampered.CheckSignature(h));
    }

    [Fact]
    public void DajZPr_request_has_ehtalk_structure()
    {
        var xml = Ehtalk.BuildDajZPr("12345678901", new UserContext("00000000020", "00020772158"), new DateTime(2026, 12, 16, 10, 5, 0), Guid.Empty, Guid.Empty);
        var doc = new XmlDocument();
        doc.LoadXml(xml);
        var ns = new XmlNamespaceManager(doc.NameTable);
        ns.AddNamespace("w", "http://eHealth.gov.sk/eHtalk");
        ns.AddNamespace("m", "http://eHealth.gov.sk/eHtalkMessage");
        ns.AddNamespace("c", "http://eHealth.gov.sk/Common/v1");
        ns.AddNamespace("j", "http://eHealth.gov.sk/JRUZ/v1");
        Assert.Equal("DajZPr_v1", doc.SelectSingleNode("/w:GetData/w:value/m:Header/m:MessageInfo/m:Class", ns)!.InnerText);
        Assert.Equal("00020772158", doc.SelectSingleNode("//m:UserContext/c:IdentifikatorOUPZS/c:extension", ns)!.InnerText);
        Assert.Equal("12345678901", doc.SelectSingleNode("//m:Data/j:DajZPr_Request/j:IdZPr/j:extension", ns)!.InnerText);
        Assert.Equal("2026-12-16T10:05:00", doc.SelectSingleNode("//j:Aktualnost_Metadata/j:Datum", ns)!.InnerText);
    }

    [Fact]
    public void DajZPr_response_is_parsed_into_worker_profile()
    {
        var result = Ehtalk.ParseResponse(DajZPrResponse);
        Assert.True(result.IsOk);
        var p = WorkerProfile.Parse(result.Data!);
        Assert.Equal("12345678901", p.ZprId);
        Assert.Equal("MUDr. Jana Ukážková", p.FullName);
        Assert.Equal(["A12345020"], p.WorkerCodes);
        var q = Assert.Single(p.Qualifications);
        Assert.Equal("všeobecné lekárstvo", q.Specialization.Name);
        Assert.Equal(new DateTime(2015, 9, 1), q.Validity!.From);
        Assert.Equal(2, p.Relations.Count);
        Assert.Equal(1.0m, p.Relations[0].Workload);
        Assert.Equal("00020772158", p.Relations[0].WorkPlaces[0].OupzsCode);
        Assert.True(p.Relations[0].Validity!.IsActive(new DateTime(2026, 12, 16)));
        Assert.False(p.Relations[1].Validity!.IsActive(new DateTime(2026, 12, 16)));
        Assert.True(p.HasActiveRelation(new DateTime(2026, 12, 16)));
    }

    [Fact]
    public void Ehtalk_error_code_is_reported()
    {
        const string xml = """<s:Envelope xmlns:s="http://www.w3.org/2003/05/soap-envelope"><s:Body><GetDataResponse xmlns="http://eHealth.gov.sk/eHtalk"><GetDataResult><Body xmlns="http://eHealth.gov.sk/eHtalkMessage"><Result><Code>4001</Code><Message>Pracovník neexistuje</Message></Result></Body></GetDataResult></GetDataResponse></s:Body></s:Envelope>""";
        var result = Ehtalk.ParseResponse(xml);
        Assert.False(result.IsOk);
        Assert.Equal("4001", result.Code);
        Assert.Equal("Pracovník neexistuje", result.Message);
    }

    [Fact]
    public void Bundled_pzs_directory_resolves_names()
    {
        var pzs = PzsDirectory.Default;
        Assert.True(pzs.Count > 40000);
        Assert.Equal("Obec Ratnovce", pzs.Find("00020772158")!.Name);
        Assert.Null(pzs.Find("nope"));
    }

    [Fact]
    public void Bundled_esb_certificates_load()
    {
        using var prod = EnvironmentProfile.Prod.LoadEsbCertificate();
        Assert.Equal("7F50B9BCC4BB79FA31F78AC81E698B9ABC2D3B78", prod.Thumbprint);
        using var preprod = EnvironmentProfile.Preprod.LoadEsbCertificate();
        Assert.Contains("services2022.preprod.npz.sk", preprod.Subject);
    }

    [Fact]
    public void Jruz_id_is_taken_from_first_subject_part()
    {
        using var key = RSA.Create(2048);
        var req = new CertificateRequest("CN=Jana Ukazkova 12345678901, OU=A12345020, OU=Zdravotnicky pracovnik, O=NCZI, C=SK", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        Assert.Equal("12345678901", ProfessionalCertificateFinder.ExtractJruzId(cert));
    }

    [Fact]
    public async Task Card_check_runs_token_then_registry()
    {
        using var key = RSA.Create(2048);
        var req = new CertificateRequest("CN=Jana Ukazkova 12345678901, OU=A12345020, OU=Zdravotnicky pracovnik, O=NCZI, C=SK", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        var transport = new FakeTransport([Rstr(), DajZPrResponse]);
        var service = new CardCheckService(EnvironmentProfile.Prod, _ => transport);
        var stages = new List<CardCheckStage>();

        var outcome = await service.RunAsync(new ProfessionalCertificate(cert, ProfessionalKind.Health, null), UserContext.Default, new SyncProgress<CardCheckStage>(stages.Add), CancellationToken.None);

        Assert.Equal([CardCheckStage.Token, CardCheckStage.Registry], stages);
        Assert.Equal("MUDr. Jana Ukážková", outcome.Profile.FullName);
        Assert.Equal(new Uri("https://certauth.fs-zpr.infra.npz.sk/adfs/services/Trust/2005/CertificateTransport/"), transport.Calls[0].Address);
        Assert.Equal(new Uri("https://ssl-zpr.npz.sk/ESB.SyncServiceExt/Service.svc"), transport.Calls[1].Address);
        Assert.Contains(Saml11AssertionId, transport.Calls[1].Body);
        Assert.DoesNotContain(outcome.Log, l => l.Contains(Convert.ToBase64String(ProofKey)));
    }

    [Fact]
    public async Task Card_check_reports_stage_of_failure()
    {
        using var key = RSA.Create(2048);
        var req = new CertificateRequest("CN=Jana 12345678901, OU=X, OU=Zdravotnicky pracovnik, O=NCZI, C=SK", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        var transport = new FakeTransport([new HttpRequestException("fail", new System.Security.Authentication.AuthenticationException("bad cert"))]);
        var service = new CardCheckService(EnvironmentProfile.Prod, _ => transport);

        var ex = await Assert.ThrowsAsync<CardCheckException>(() => service.RunAsync(new ProfessionalCertificate(cert, ProfessionalKind.Health, null), UserContext.Default, null, CancellationToken.None));
        Assert.Equal(CardCheckStage.Token, ex.Stage);
        Assert.Contains("certifikáty NCZI", ex.Message);
    }

    [Fact]
    public void Card_report_lists_worker_relations_and_pzs_names()
    {
        var profile = WorkerProfile.Parse(Ehtalk.ParseResponse(DajZPrResponse).Data!);
        var report = new EzDiag.Core.Reporting.CardReport(new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.FromHours(1)), "PROD", "PC1", "user", "0.2.0",
            "CN=Jana 12345678901", "ABC", new DateTime(2028, 6, 30), "12345678901", profile, null, ["krok 1"]);
        var text = EzDiag.Core.Reporting.CardReportWriter.ToText(report, PzsDirectory.Default);
        Assert.Contains("VÝSLEDOK: OK", text);
        Assert.Contains("MUDr. Jana Ukážková", text);
        Assert.Contains("Obec Ratnovce (P38560647201)", text);
        Assert.Contains("ukončený", text);
        Assert.Contains("\"FullName\": \"MUDr. Jana Ukážková\"", EzDiag.Core.Reporting.CardReportWriter.ToJson(report));
    }

    private sealed class SyncProgress<T>(Action<T> action) : IProgress<T>
    {
        public void Report(T value) => action(value);
    }

    private sealed class FakeTransport(IEnumerable<object> responses) : INzisTransport
    {
        private readonly Queue<object> _responses = new(responses);

        public List<(Uri Address, string Action, string Body)> Calls { get; } = [];

        public Task<string> PostSoapAsync(Uri address, string action, string envelope, CancellationToken cancellationToken)
        {
            Calls.Add((address, action, envelope));
            return _responses.Dequeue() switch
            {
                string s => Task.FromResult(s),
                Exception e => Task.FromException<string>(e),
                _ => throw new InvalidOperationException(),
            };
        }

        public void Dispose()
        {
        }
    }
}
