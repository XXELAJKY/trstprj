namespace EzDiag.Screenshots;

/// <summary>Fiktívna odpoveď DajZPr_v1 (rovnaká ako v testoch).</summary>
internal static class SampleData
{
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
}
