<p align="center">
  <img src="DeployTool/Assets/sabbe-logo-256.png" width="88" alt="">
</p>

<h1 align="center">Sabbe's DeployTool</h1>

<p align="center">
  Een nieuwe Windows-pc klaar met één klik: software, instellingen, bloatware en Windows Update.<br>
  Geen installatie nodig: werkt vanaf een USB-stick, een gewone map of een netwerkshare.
</p>

<p align="center">
  <img alt=".NET Framework 4.8" src="https://img.shields.io/badge/.NET%20Framework-4.8-512BD4">
  <img alt="WPF" src="https://img.shields.io/badge/UI-WPF-3fd0d4">
  <img alt="Windows 10 en 11" src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4">
</p>

<p align="center">
  <img src="docs/startscherm.jpg" width="760" alt="Startscherm van Sabbe's DeployTool met de pc, de gebruikte map en tellers van voorbereide pc's">
</p>

## Wat het doet

| | |
|---|---|
| **Software** | `.exe` en `.msi` stil installeren. Wat er al op staat, wordt overgeslagen. |
| **Snelkoppelingen** | `.url`, `.lnk` of `.exe` op het bureaublad zetten |
| **Instellingen** | printerbeheer, pictogrammen op het bureaublad, NumLock, aan/uit-knop, Windows Ready Print |
| **Standaard-apps** | Adobe voor pdf, Google Chrome als browser |
| **Bloatware** | McAfee en NordVPN verwijderen |
| **Windows Update** | ook optionele updates, stuurprogramma's en firmware |
| **Logs en tellers** | een logbestand per pc, en hoeveel pc's er vandaag, deze week, maand en jaar klaargezet zijn |

## Snel aan de slag

1. Publiceer de app naar een map, bijvoorbeeld op een USB-stick:
   ```powershell
   dotnet publish DeployTool\DeployTool.csproj -c Release -p:PublishProfile=FolderProfile -o "D:\DeployTool\App"
   ```
2. Start `D:\DeployTool\App\DeployTool.exe`. De app maakt zelf `Installers`, `Shortcuts`, `Config` en `Logs` aan.
3. Zet je installers in `Installers\` en stel elk één keer in met **Configureren...**
4. Klik op **Start installatie**.

> [!NOTE]
> De app vraagt adminrechten (UAC). .NET Framework 4.8 zit al in Windows 10 en 11, dus er hoeft niets bij
> geïnstalleerd te worden. De gepubliceerde app is kleiner dan 1 MB.

## Inhoud

- [De deploy-map](#de-deploy-map)
- [Hoe een sessie verloopt](#hoe-een-sessie-verloopt)
- [Software toevoegen](#software-toevoegen)
- [Snelkoppelingen toevoegen](#snelkoppelingen-toevoegen)
- [Instellingen](#instellingen)
- [Bloatware verwijderen](#bloatware-verwijderen)
- [Standaardselectie en statistieken](#standaardselectie-en-statistieken)
- [Bouwen en testen](#bouwen-en-testen)
- [Projectstructuur](#projectstructuur)
- [Bekende beperkingen](#bekende-beperkingen)

## De deploy-map

Alles staat in één map: de app, de installers, de configuratie en de logs.

```
D:\DeployTool\
├─ App\                    de app zelf (of zet DeployTool.exe rechtstreeks hier)
├─ Installers\             .exe en .msi, gewoon erin zetten
├─ Shortcuts\              .url, .lnk en .exe voor het bureaublad
├─ Config\
│  ├─ installers.json      naam, silent-switch, categorie en standaard per installer
│  ├─ item-defaults.json   standaardselectie voor snelkoppelingen en instellingen
│  └─ McCleanup\           (optioneel) opruimtool van McAfee
└─ Logs\                   één logbestand per sessie: {computernaam}_{datum_tijd}.log
```

De app zoekt de deploy-map in deze volgorde:

| # | Bron | Voorbeeld |
|---|---|---|
| 1 | omgevingsvariabele `DEPLOYTOOL_ROOT` | `$env:DEPLOYTOOL_ROOT = "\\server\share\deploy"` |
| 2 | eerste command-line argument | `DeployTool.exe "\\server\share\deploy"` |
| 3 | de map van de app, of de map erboven als de app in `App\` staat | `D:\DeployTool` |

Ontbreken er submappen, dan maakt de app ze aan.

> [!TIP]
> Gebruik voor een netwerkshare het UNC-pad (`\\server\...`), geen netwerkschijf met een letter: de app draait als
> administrator en ziet de netwerkschijven van de gewone gebruiker niet. Vraagt de share een aanmelding, maak dan
> eerst verbinding via Verkenner of `net use`. De app bewaart zelf geen accounts of wachtwoorden.

## Hoe een sessie verloopt

```mermaid
flowchart LR
  A[Snelkoppelingen] --> B[Instellingen<br>en bloatware] --> C[Software] --> D[Standaard-apps] --> E[Windows Update]
```

| Selectie | Installeren | Samenvatting |
|:---:|:---:|:---:|
| <img src="docs/selectie.jpg" alt="Selectiescherm met software, instellingen, snelkoppelingen en bloatware"> | <img src="docs/installeren.jpg" alt="Installatiescherm met voortgang en live log"> | <img src="docs/samenvatting.jpg" alt="Samenvatting met geslaagd, mislukt, al geïnstalleerd en herstart nodig"> |
| Aanvinken wat erop moet, of meteen starten met de standaardselectie | Voortgang per fase, de lopende Windows-update en een live log | Wat gelukt is, wat nog te doen is, en een knop om te herstarten |

- **Al geïnstalleerd?** Dan wordt de installer overgeslagen, nog vóór hij gekopieerd wordt.
- **Sneller:** terwijl één installer draait, wordt de volgende al naar een tijdelijke map gekopieerd.
- **Mislukt?** Eén automatische nieuwe poging, daarna **Opnieuw proberen** per item. Een installer die op de timeout
  vastliep, krijgt geen automatische nieuwe poging.
- **Herstart nodig?** Bij exitcode 3010 of 1641, na Windows Update, of als Windows zelf een herstart meldt, verschijnt
  **Nu herstarten**.
- **Log:** elke regel komt meteen in `Logs\`, dus ook na een crash blijft er een spoor.

## Software toevoegen

Zet een `.exe` of `.msi` in `Installers\`. De app toont het bestand als **nog te configureren**: het blokkeert de rest
niet, maar wordt pas aangevinkt als je het instelt met **Configureren...**

| Veld | Uitleg |
|---|---|
| Weergavenaam | de naam in de lijst, en waarmee de app controleert of het programma al op de pc staat |
| Silent-switch | bv. `/S`, `/silent` of `/qn`; voor `.msi` volstaat meestal `/qn` |
| Categorie | optioneel |
| Timeout | optioneel, standaard 30 minuten. Daarna stopt de app de installer en al zijn onderliggende processen. |
| Extra geldige exitcodes | optioneel, bv. `1, 2`. 0, 3010 en 1641 tellen altijd als geslaagd. |
| Standaard geselecteerd | aangevinkt bij het opstarten |

De instellingen komen in `Config\installers.json` en gelden voor elke pc die vanuit deze map werkt. Een `.msi` wordt
via `msiexec.exe /qn` gestart. Of een programma al op de pc staat, ziet de app aan de ProductCode van Windows Installer
(`.msi`) of aan de naam in "Programma's en onderdelen".

## Snelkoppelingen toevoegen

Zet een `.url`-, `.lnk`- of `.exe`-bestand in `Shortcuts\`. Er is niets in te stellen: bij het uitvoeren wordt het
bestand naar het bureaublad gekopieerd. Handig voor bv. TeamViewer QuickSupport voor hulp op afstand.

## Instellingen

De instellingen staan als C#-acties in
[`SettingsCatalogService.cs`](DeployTool.Core/Services/SettingsCatalogService.cs). Een nieuwe instelling is een extra
`SettingAction` met een naam en een `Execute`-actie, en vraagt een nieuwe build.

| Instelling | Wanneer |
|---|---|
| "Laat Windows mijn standaardprinter beheren" uitschakelen | vóór de software |
| "Deze pc" en gebruikersmap tonen op het bureaublad | vóór de software |
| Datum en tijd synchroniseren | vóór de software |
| Aan/uit-knop op "Afsluiten" zetten | vóór de software |
| NumLock automatisch aanzetten | vóór de software |
| "Printers standaard installeren met Windows Ready Print" uitschakelen | vóór de software |
| Standaard-apps: Adobe voor pdf, Google Chrome als browser | na de software |
| Windows Update | als allerlaatste |

<details>
<summary><b>Windows Ready Print uitschakelen</b></summary>
<br>

Zet dezelfde waarde als de schakelaar in Instellingen > Bluetooth en apparaten > Printers en scanners
(`HKLM\SOFTWARE\Policies\Microsoft\Windows NT\Printers\DriverRanking`, `UseWindowsReadyPrintDriverRanking = 0`).
Windows kiest dan bij een nieuwe printer weer het stuurprogramma van de fabrikant in plaats van de Microsoft IPP Class
Driver.

- Bewust niet de groepsbeleid-waarde, zodat de schakelaar niet grijs wordt.
- Bestaat pas vanaf Windows 11 24H2 met KB5095093.
- Staat Windows protected print mode aan, dan meldt de instelling een fout.
- De registersleutel is alleen schrijfbaar door SYSTEM. De app schrijft ze daarom via een eenmalige geplande taak die
  als SYSTEM draait en meteen weer verwijderd wordt.

</details>

<details>
<summary><b>Standaard-apps: Adobe en Chrome</b></summary>
<br>

Sinds Windows 10 is de keuze van de gebruiker beveiligd met een hash, en Windows 11 blokkeert het schrijven ervan voor
.pdf, http en https. De ondersteunde manier is het beleid *standaard-app-koppelingen*: de app schrijft
`C:\ProgramData\DeployTool\DefaultAssociations.xml` en laat
`HKLM\SOFTWARE\Policies\Microsoft\Windows\System\DefaultAssociationsConfiguration` ernaar wijzen.

- Het werkt vanaf de volgende aanmelding of herstart, voor elke gebruiker.
- Windows past het bij elke aanmelding opnieuw toe: kiest de gebruiker later zelf een andere pdf-lezer of browser, dan
  staat Adobe of Chrome na de volgende aanmelding weer als standaard.
- Ontbreekt Adobe of Chrome, dan wordt de rest toch ingesteld en meldt de rij wat niet gevonden werd.

</details>

<details>
<summary><b>Windows Update</b></summary>
<br>

Draait als allerlaatste stap, via de Windows Update Agent: dezelfde motor als Instellingen > Windows Update.

| | |
|---|---|
| **Inbegrepen** | gewone updates, updates voor andere Microsoft-producten (de app zet dat aan), preview-updates, stuurprogramma's en firmware (ook BIOS, uitgevoerd bij de volgende herstart) |
| **Niet inbegrepen** | een nieuwe Windows-versie, en softwareupdates die om invoer kunnen vragen (behalve drivers, die stil installeren) |
| **Rondes** | tot 3 keer opnieuw zoeken, want updates komen in golven; stopt zodra een herstart nodig is |
| **Voortgang** | een kaartje met de lopende update ("Update 5/5 downloaden · 1,2 van 2,8 GB"); in de log een regel per 10% en minstens elke 2 minuten |
| **Annuleren** | breekt een download meteen af; een update die al installeert, werkt eerst af |

`0x80070103` telt als **niet nodig**, niet als fout: Windows biedt vaak meerdere versies van dezelfde driver aan, en
als er al een even goede op staat, melden de andere die code.

> [!WARNING]
> Klik niet op **Naar updates zoeken** in Instellingen terwijl de app met Windows Update bezig is: Windows installeert
> maar één update tegelijk.

</details>

## Bloatware verwijderen

**McAfee verwijderen** en **NordVPN verwijderen** zoeken in het register naar elk programma met "mcafee" of "nordvpn" in
de naam en verwijderen het. McAfee zet op nieuwe pc's vaak meerdere programma's tegelijk (LiveSafe, WebAdvisor, Safe
Connect, ...); die worden allemaal meegenomen. De acties staan in
[`BloatwareCatalogService.cs`](DeployTool.Core/Services/BloatwareCatalogService.cs).

<details>
<summary><b>Waarom McAfee en NordVPN lastig zijn</b></summary>
<br>

**NordVPN** gebruikt een uninstaller van Inno Setup (`unins###.exe`) die `/VERYSILENT` nodig heeft. Zonder die vlag
toont hij een bevestigingsvenster dat je niet ziet, en stopt hij snel met exitcode 0 terwijl het programma blijft
staan. De app herkent dat en voegt de juiste vlaggen toe.

**McAfee** negeert silent-vlaggen bijna altijd. De eigen opruimmotor (`mccleanup.exe`, uit de MCPR-verwijdertool)
weigert in recente versies om los gestart te worden (exitcode 2), en de grafische versie toont altijd een venster. De
app doet daarom eerst wat stil kan met `mccleanup.exe`, en valt daarna terug op de eigen uninstaller van elk programma.
Bij McAfee opent dat een venster voor wie aan de pc zit. Een vastgelopen uninstaller krijgt hoogstens 5 minuten, zodat
de sessie nooit blijft hangen.

**De opruimtool klaarzetten (optioneel):**
1. Download `MCPR.exe` (McAfee Consumer Product Removal tool) van McAfee.
2. Pak het uit met 7-Zip (`7z x MCPR.exe`); uitvoeren is niet nodig.
3. Kopieer de volledige map `$1\` naar `Config\McCleanup\` in de deploy-map.

Ontbreekt `Config\McCleanup\mccleanup.exe`, dan slaat de app die stap over.

</details>

## Standaardselectie en statistieken

- **Software:** vink "Standaard geselecteerd" aan in **Configureren...** of **Bewerken...**
- **Snelkoppelingen, instellingen en bloatware:** de knop **★ Standaard** op de rij zelf, bewaard in
  `Config\item-defaults.json`.

Een wijziging geldt vanaf de volgende keer dat de app start.

De tellers op het startscherm tellen het aantal **verschillende** pc's met een sessielog in `Logs\`: vandaag, deze
week (vanaf maandag), deze maand en dit jaar. Een pc telt één keer per periode. Ook een geannuleerde sessie of een
test telt mee; verwijder die log om hem uit de telling te halen.

## Bouwen en testen

```powershell
# Alles bouwen
dotnet build DeployTool.slnx

# De logica testen tegen een testmap, zonder interface en zonder adminrechten (alleen zoeken)
dotnet run --project DeployTool.TestHarness\DeployTool.TestHarness.csproj -- "C:\pad\naar\testmap"

# De app starten met een testmap
$env:DEPLOYTOOL_ROOT = "C:\pad\naar\testmap"
dotnet run --project DeployTool\DeployTool.csproj
```

> [!CAUTION]
> Met `--run` voert de testharnas de sessie echt uit: hij past alle instellingen toe en verwijdert bloatware op de pc
> waarop je hem draait.

Bij publiceren is `-c Release` nodig: zonder die vlag kan er een Debug-versie van `DeployTool.Core.dll` naast de nieuwe
`DeployTool.exe` belanden.

## Projectstructuur

| Project | Inhoud |
|---|---|
| `DeployTool` | de WPF-interface (MVVM met CommunityToolkit.Mvvm): start, selectie, installeren en samenvatting |
| `DeployTool.Core` | alle logica: bestanden zoeken, configuratie, de install-engine, Windows Update, logging |
| `DeployTool.TestHarness` | console-app om `DeployTool.Core` te testen zonder interface of adminrechten |

Het donkere thema volgt de huisstijl van [sabbetech.be](https://sabbetech.be): zwart met cyaan als accent. Alle kleuren
staan in [`Theme.xaml`](DeployTool/Styles/Theme.xaml).

## Bekende beperkingen

- **Configuratie vanaf één pc beheren.** `installers.json` en `item-defaults.json` worden zonder vergrendeling
  geschreven. Slaan twee pc's tegelijk een wijziging op, dan wint de laatste.
- **Profiel van het admin-account.** Instellingen voor de gebruiker en snelkoppelingen komen in het profiel van het
  account waarmee de UAC-bevestiging gebeurde. Op een nieuwe pc waar de gebruiker zelf administrator is, is dat
  hetzelfde account.
- **Annuleren stopt geen lopende installer.** Een halverwege afgebroken installatie is riskanter dan ze te laten
  uitlopen. Alleen bij een timeout wordt een installer wel gestopt.

---

<p align="center">
  Gemaakt door <a href="https://sabbetech.be">Ewoud Sabbe</a> · <a href="https://sabbetech.be/projecten/deploytool-pc-voorinstallatie/">Meer over dit project</a>
</p>
