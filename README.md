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

### Bez okna

```
eZdravieDiagnostika.exe --env PROD --report C:\temp\diag.txt
```

Návratový kód: 0 = OK, 1 = upozornenia, 2 = chyby.

## Štruktúra

- `src/EzDiag.Core` – kontroly, profily prostredí (PROD/PREPROD), správa; bez závislosti na Windows, testovateľné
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

Kontrola karty s PIN: prihlásenie kartou (ADFS token) a načítanie odbornosti, pracovnoprávnych vzťahov a PZS cez službu `DajZPr_v1`.
