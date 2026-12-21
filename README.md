<img src="docs/img/ikona-256.png" width="96" align="right" alt="">

# eZdravie – diagnostika pracovnej stanice (TEST)

Okenná aplikácia pre Windows (.NET 10, WinForms), ktorá nahrádza servisné časti nástroja NCZI TestProjekt:
skontroluje, či je počítač pripravený na prácu s eZdravím, ukáže chyby s odporúčaním a vie väčšinu z nich opraviť.

Autor: **VIAIMAGIA.COM**

## Čo kontroluje

| Skupina | Kontrola | Oprava |
|---|---|---|
| Certifikáty NCZI | 7 certifikátov CA (Root, HPRO Authentication R1-2/R1-3, Tech R1-2/R1-3, HPRO Protection R1-2/R1-3), odtlačky ako v TestProjekte 6.0.10 | inštalácia z pribalených súborov (používateľ) |
| Čítačka a karta | služba SCardSvr, čítačka a vložená karta (PC/SC), certifikát ePZP/ePNeZP z karty (platnosť, reťaz, OCSP, súkromný kľúč), úprava registra proti opakovanému PIN (`CardDisconnectPowerDownDelay`) | spustenie služby, zápis do registra (správca) |
| Systém | rozdiel času oproti NTP (limit 5 min), PPP Klient, eID klient na localhost:15481, denník udalostí CryptoControllera | – |
| Dostupnosť služieb | ADFS (token), ESB cez TLS, OCSP, CRL, STS, CMS podľa x070E 3.2.3 kap. 8.1.1.1; pri HTTPS aj dôveryhodnosť certifikátu servera | – |

PIN sa pri kontrole nepýta. Výber certifikátu pracovníka a jeho identifikátor (SERIALNUMBER, inak UPN) sa správajú rovnako ako `Iam.Client.CryptoController`.

Výsledok sa dá uložiť ako text (pre helpdesk) alebo JSON, prípadne skopírovať do schránky.

## Kontrola karty ePZP

1. Vložte kartu: aplikácia nájde čítačku s kartou a certifikát pracovníka (CurrentUser\My).
2. Zadajte PIN: PIN sa odovzdá ovládaču karty (CNG vlastnosť `SmartCardPin`, pri starom CSP `KeyPassword`) a overí skúšobným podpisom. Neukladá sa.
3. Výsledok: token z ADFS (`Trust/2005/CertificateTransport/`, TLS s certifikátom karty) a volanie `DajZPr_v1` cez ESB so zabezpečením podľa x070E 3.2.3, kap. 6.4.7 (EncryptedKey pre certifikát ESB, odvodené kľúče P_SHA1, HMAC-SHA1 podpisy). Zobrazí pracovníka, poskytovateľa (názov podľa pribaleného zoznamu PZS z TestProjektu), odbornosti a pracovnoprávne vzťahy.

Report z kontroly karty obsahuje priebeh komunikácie, nie PIN ani token. Kontext prihlásenia (odbornosť, OUPZS) má predvolené hodnoty z TestProjektu a dá sa zmeniť.

Implementácia je bez proprietárnych knižníc NCZI (CryptoController, NzisApi). Podpisy sú v testoch overené aj nezávislou kanonikalizáciou; proti živému NZIS ich treba ešte overiť ostrou kartou.

### Bez okna

```
eZdravieDiagnostika.exe --env PROD --report C:\temp\diag.txt
```

Návratový kód: 0 = OK, 1 = upozornenia, 2 = chyby.

## Automatické aktualizácie

Program sa 10 s po spustení a potom každé 4 hodiny pozrie na
`https://github.com/XXELAJKY/trstprj-vydania/releases/download/latest-build/latest.json`.
Ak je tam novšia verzia, stiahne `eZdravieDiagnostika.exe` na pozadí do `%LOCALAPPDATA%\eZdravieDiagnostika\updates`,
overí jeho SHA-256 podľa `latest.json` a hore v okne ukáže pruh **Nainštalovať**. Po kliknutí sa program zavrie,
nová verzia prepíše starý EXE (v priečinku bez práva zápisu cez UAC) a program sa znova spustí.
Ručne: VIAIMAGIA.COM v stavovom riadku → **Skontrolovať aktualizácie**. Záznam: `%LOCALAPPDATA%\eZdravieDiagnostika\aktualizacie.log`.
Kontroluje sa len v zostavenom jednom EXE; o používateľovi sa nikam nič neposiela.

Zverejnenie: po zlúčení do `main` workflow `build` zostaví EXE a job `release` ho spolu s `latest.json`
zverejní v Releases verejného repozitára `trstprj-vydania` (značka `latest-build`, pri každom vydaní sa nahradí).
Kód môže byť súkromný. Treba secret `RELEASE_TOKEN` (fine-grained token s právom *Contents: Read and write* len na `trstprj-vydania`).
Pri každom vydaní zvýšte `<Version>` v `Directory.Build.props`; program porovnáva čísla verzií.
Repozitár vydaní je v `<UpdateRepo>` v tom istom súbore.

## Štruktúra

- `src/EzDiag.Core` – kontroly, profily prostredí (PROD/PREPROD), správa; bez závislosti na Windows, testovateľné
- `src/EzDiag.Core/Nzis` – WS-Trust token, WS-Security obálka ESB, eHtalk `DajZPr_v1`, spracovanie odpovede
- `src/EzDiag.Platform.Windows` – úložisko certifikátov, register, služby, winscard
- `src/EzDiag.App` – okno (WinForms), ikona a logo v `Assets/`
- `tests/EzDiag.Core.Tests` – xUnit

## Build

```
dotnet test tests/EzDiag.Core.Tests
dotnet publish src/EzDiag.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
```

GitHub Actions (`.github/workflows/build.yml`) zostaví na Windows jeden EXE ako artefakt.

## Ďalší krok

Overenie kontroly karty s ostrou kartou ePZP proti PROD a doladenie podľa skutočných odpovedí NZIS.
