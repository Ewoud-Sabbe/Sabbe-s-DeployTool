# Sabbe's DeployTool

Windows-app (WPF, .NET Framework 4.8) van [sabbetech.be](https://sabbetech.be) om nieuwe of opnieuw geïnstalleerde pc's in één keer klaar te zetten: software stil installeren, snelkoppelingen plaatsen, Windows-instellingen en standaard-apps goedzetten, bloatware verwijderen en als laatste Windows Update draaien, met stuurprogramma's en firmware.

De app heeft geen installatie en geen server nodig. Ze werkt vanuit één map, de **deploy-map**: zet de app en haar mappen samen op een USB-stick of in een gewone map, en start `DeployTool.exe`. Een fileserver-share kan ook (zie *Een andere map gebruiken*).

## De deploy-map

```
<deploy-map>\
 ├─ App\                    → de gepubliceerde app (of zet DeployTool.exe rechtstreeks in de deploy-map)
 ├─ Installers\             → installer-bestanden (.exe / .msi), gewoon erin zetten
 ├─ Shortcuts\              → .url / .lnk / .exe bestanden, worden automatisch gedetecteerd
 ├─ Config\
 │   ├─ installers.json     → metadata per installer (naam, silent-switch, categorie, standaard)
 │   ├─ item-defaults.json  → "standaard aangevinkt" voor snelkoppelingen en instellingen
 │   └─ McCleanup\          → (optioneel) McAfee's opruimtool, zie *Bloatware verwijderen*
 └─ Logs\
     └─ {computernaam}_{datum_tijd}.log
```

Bij het opstarten zoekt de app de deploy-map zo:

1. de omgevingsvariabele `DEPLOYTOOL_ROOT`, als die bestaat;
2. anders het eerste command-line argument;
3. anders de map waarin `DeployTool.exe` staat, of de map daarboven als de app in een submap `App\` staat.

Bestaat de map, maar ontbreken `Installers\`, `Shortcuts\`, `Config\` of `Logs\`, dan maakt de app ze aan. Een eerste keer opstarten in een lege map geeft dus meteen de juiste structuur.

### Een andere map gebruiken

```powershell
# Een fileserver-share (of een andere map) als deploy-map:
.\DeployTool.exe "\\server\share\deploy"

# Of vast via een omgevingsvariabele:
$env:DEPLOYTOOL_ROOT = "\\server\share\deploy"
```

Gebruik voor een share het UNC-pad (`\\server\...`), geen netwerkschijf met een letter: de app draait als administrator, en een verhoogd proces ziet de netwerkschijven van de gewone gebruiker niet. Heeft de share een aanmelding nodig, maak dan eerst verbinding (bv. via Verkenner of `net use`). De app bewaart zelf geen accounts of wachtwoorden.

## Hoe het werkt

1. De app opent de deploy-map en scant `Installers\` en `Shortcuts\`.
2. Het **startscherm** toont de computernaam, de Windows-versie, de gebruikte map, hoeveel installers en snelkoppelingen er gevonden zijn, wat nog te configureren is, en rechts hoeveel pc's er **vandaag, deze week, deze maand en dit jaar** klaargezet zijn plus de laatste pc's (zie *Statistieken*). Windows 11 meldt zichzelf in het register nog als "Windows 10"; de app corrigeert dat op basis van het buildnummer (22000+).
3. **Start installatie** start meteen met de standaardselectie (onder de knop staat wat erin zit). Wil je iets anders, klik dan eerst **Selectie aanpassen**: dat opent het selectiescherm met vier secties: **Software**, **Instellingen**, **Snelkoppelingen** en **Bloatware**.
4. Het installatiescherm toont de voortgang per fase, de voortgang van een lopende Windows-update (MB's en percentage) en een gedetailleerd logpaneel.
5. Volgorde: snelkoppelingen → instellingen en bloatware → software → de instellingen die de geïnstalleerde software nodig hebben (standaard-apps) → **Windows Update als allerlaatste**. Terwijl één installer lokaal draait, wordt de volgende al naar een tijdelijke map gekopieerd.
6. Mislukte items krijgen automatisch één nieuwe poging; daarna kan je ze apart opnieuw proberen via **Opnieuw proberen** in de samenvatting. Uitzondering: een installer die vastliep op de timeout krijgt geen automatische nieuwe poging (die zou opnieuw vastlopen).
7. Het **samenvattingsscherm** toont tegels met het aantal geslaagd, mislukt, al geïnstalleerd en herstart nodig, en een lijst **Nog te doen**. Heeft iets een herstart nodig (exitcode 3010/1641, Windows Update, of Windows meldt zelf een herstart in behandeling), dan verschijnt **Nu herstarten**.
8. Alles komt in een logbestand in `Logs\` (`{computernaam}_{tijdstip}.log`), regel per regel weggeschreven: ook bij een crash blijft er een spoor.

## Software toevoegen

Zet een `.exe` of `.msi` in `Installers\`. De app ziet het bestand vanzelf en toont het als **"nog te configureren"**: het blokkeert de rest niet, maar wordt niet aangevinkt tot je het instelt.

Klik op **Configureren...** (of **Bewerken...** voor een bestaande installer) om in te stellen:
- Weergavenaam
- Silent-install switch (bv. `/S`, `/silent`, `/qn`); voor `.msi` volstaat meestal `/qn`
- Categorie (optioneel)
- Timeout in minuten (optioneel, standaard 30). Reageert de installer na die tijd nog niet (meestal omdat hij onzichtbaar op een klik wacht door een verkeerde silent-switch), dan stopt de app hem samen met al zijn onderliggende processen en gaat de sessie verder
- Extra geldige exitcodes (optioneel, bv. `1, 2`), voor installers die bij succes iets anders dan 0 teruggeven. 0, 3010 en 1641 tellen altijd als geslaagd; 3010 en 1641 betekenen ook "herstart nodig"
- Standaard geselecteerd

Dit wordt bewaard in `Config\installers.json` en geldt voor elke pc die de app vanuit deze deploy-map draait.

`.msi`-installers worden via `msiexec.exe /qn` gestart. Staat een programma al op de pc (via de Windows Installer ProductCode, of via een naammatch in "Programma's en onderdelen" voor `.exe`-installers), dan wordt de installatie overgeslagen met status **"Al geïnstalleerd"** in plaats van een foutmelding. Die controle gebeurt vóór het kopiëren, zodat een grote installer niet voor niets gekopieerd wordt.

## Snelkoppelingen toevoegen

Zet een `.url`-, `.lnk`- of `.exe`-bestand in `Shortcuts\`; configuratie is niet nodig. Bij uitvoeren wordt het bestand naar het bureaublad van de huidige gebruiker gekopieerd (handig voor bv. een TeamViewer QuickSupport-exe voor hulp op afstand).

## Instellingen

Instellingen zijn C#-acties in [`DeployTool.Core/Services/SettingsCatalogService.cs`](DeployTool.Core/Services/SettingsCatalogService.cs). Voeg een `SettingAction` toe (naam + een `Execute`-actie) om er een bij te maken; dat vraagt een codewijziging en een nieuwe build.

**"Printers standaard installeren met Windows Ready Print" uitschakelen** zet dezelfde waarde als de schakelaar in Instellingen > Bluetooth en apparaten > Printers en scanners (`HKLM\SOFTWARE\Policies\Microsoft\Windows NT\Printers\DriverRanking`, `UseWindowsReadyPrintDriverRanking = 0`). Windows kiest dan bij een nieuwe printer weer het stuurprogramma van de fabrikant in plaats van de Microsoft IPP Class Driver. Bewust niet de groepsbeleid-waarde, zodat de schakelaar niet grijs wordt. Bestaat pas vanaf Windows 11 24H2 met KB5095093. Staat Windows protected print mode aan, dan meldt de instelling een fout. De registersleutel is alleen schrijfbaar door SYSTEM; de app schrijft ze daarom via een eenmalige geplande taak die als SYSTEM draait en meteen weer verwijderd wordt.

**Standaard-apps: Adobe voor pdf, Google Chrome als browser** draait ná de software. Sinds Windows 10 is de keuze van de gebruiker beveiligd met een hash, en Windows 11 blokkeert het schrijven ervan voor .pdf/http/https. De ondersteunde manier is het beleid *standaard-app-koppelingen*: de app schrijft `C:\ProgramData\DeployTool\DefaultAssociations.xml` en laat `HKLM\SOFTWARE\Policies\Microsoft\Windows\System\DefaultAssociationsConfiguration` ernaar wijzen. Het werkt **vanaf de volgende aanmelding of herstart**, voor elke gebruiker, en Windows past het **bij elke aanmelding opnieuw toe**: kiest de gebruiker later zelf een andere pdf-lezer of browser, dan staat Adobe/Chrome na de volgende aanmelding weer als standaard. Ontbreekt Adobe of Chrome, dan wordt de rest toch ingesteld en meldt de rij wat niet gevonden werd.

**Windows Update uitvoeren** draait als allerlaatste stap, via de Windows Update Agent (dezelfde motor als Instellingen > Windows Update).

- **Inbegrepen**: de gewone updates, **"Updates voor andere Microsoft-producten ontvangen"** (de app schakelt dat in) en de **optionele updates**: preview-updates en **stuurprogramma's en firmware** (inclusief BIOS-updates, die Windows bij de volgende herstart uitvoert).
- **Niet inbegrepen**: upgrades naar een nieuwe Windows-versie, en softwareupdates die om invoer kunnen vragen (behalve drivers, die stil installeren).
- **Niet nodig is geen fout**: Windows biedt vaak meerdere versies van dezelfde driver aan. Staat er al een even goede of betere op, dan melden de andere `0x80070103`; die tellen als "niet nodig".
- **Rondes en herstart**: de app zoekt tot 3 keer opnieuw (updates komen in golven) en stopt zodra een herstart nodig is.
- **Voortgang**: op het installatiescherm staat een kaartje met de lopende update ("Update 5/5 downloaden · 1,2 van 2,8 GB"). De log krijgt een regel per 10% en minstens elke 2 minuten.
- Klik niet op **Naar updates zoeken** in Instellingen terwijl de app met Windows Update bezig is: Windows installeert maar één update tegelijk.
- **Annuleren** breekt een lopende download meteen af; een update die al aan het installeren is, werkt eerst af.

## Bloatware verwijderen (McAfee, NordVPN)

Een aparte sectie **Bloatware**, met de acties in [`DeployTool.Core/Services/BloatwareCatalogService.cs`](DeployTool.Core/Services/BloatwareCatalogService.cs). **"McAfee verwijderen"** en **"NordVPN verwijderen"** zoeken in het register naar elk programma waarvan de naam "mcafee" of "nordvpn" bevat en verwijderen het. McAfee zet op nieuwe pc's vaak meerdere programma's tegelijk (LiveSafe, WebAdvisor, Safe Connect, ...); die worden allemaal meegenomen.

De uninstaller van NordVPN is gebaseerd op Inno Setup (`unins###.exe`) en heeft `/VERYSILENT` nodig. Zonder die vlag toont hij een bevestigingsvenster dat je niet ziet, en stopt hij snel met exitcode 0 terwijl het programma blijft staan. De app herkent dat en voegt de juiste vlaggen toe.

**McAfee negeert silent-vlaggen bijna altijd.** De eigen opruimmotor (`mccleanup.exe`, uit de MCPR-verwijdertool) weigert in recente versies om los gestart te worden (exitcode 2), en de grafische versie toont altijd een venster. De app doet daarom eerst wat stil kan met `mccleanup.exe` (als die in de deploy-map staat) en valt daarna terug op de eigen uninstaller van elk programma. Bij McAfee opent dat een venster voor wie aan de pc zit. Om te voorkomen dat een vastgelopen uninstaller de sessie blokkeert, wacht de app er hoogstens 5 minuten op.

**(Optioneel) de opruimtool klaarzetten:**
1. Download `MCPR.exe` (McAfee Consumer Product Removal tool) van McAfee.
2. Pak het uit met 7-Zip (`7z x MCPR.exe`); uitvoeren is niet nodig.
3. Kopieer de volledige map `$1\` naar `Config\McCleanup\` in de deploy-map.

Ontbreekt `Config\McCleanup\mccleanup.exe`, dan slaat de app die stap over.

## Standaardselectie

- **Software**: via "Standaard geselecteerd" in de dialoog Configureren/Bewerken.
- **Snelkoppelingen en instellingen**: via de knop **★ Standaard** op de rij zelf, bewaard in `Config\item-defaults.json`.

Wijzigingen in de standaardselectie gelden vanaf de volgende keer dat de app start.

## Statistieken

De tellers op het startscherm tellen het aantal **verschillende** pc's (computernamen) met een sessielog in `Logs\`: vandaag, deze week (vanaf maandag), deze maand en dit jaar. Een pc telt één keer per periode. Een log ontstaat zodra je op **Start installatie** (of **Opnieuw proberen**) klikt, dus ook een geannuleerde sessie of een test telt mee; verwijder die log om hem uit de telling te halen.

## Uiterlijk

- **Donker thema in de huisstijl van sabbetech.be**: zwart met cyaan als accent. Alle kleuren staan in [`DeployTool/Styles/Theme.xaml`](DeployTool/Styles/Theme.xaml).
- **Groot S-logo op de achtergrond**, deels buiten het venster, op 12% zichtbaarheid; kaarten, header en footer zijn half doorzichtig.
- **Eigen titelbalk** (`WindowChrome`): slepen, dubbelklikken om te maximaliseren en rechtsklikken voor het Windows-menu werken.
- **Icoon**: [`DeployTool/Assets/sabbe.ico`](DeployTool/Assets), gemaakt uit hetzelfde S-logo als de favicon van sabbetech.be.

## Projectstructuur

- **`DeployTool`**: de WPF-interface (MVVM via CommunityToolkit.Mvvm). `MainWindow` bevat de vier schermen (start, selectie, installeren, samenvatting); `Views/InstallerMetadataDialog` is de configuratiedialoog.
- **`DeployTool.Core`**: alle logica zonder interface: bestanden zoeken, JSON-opslag, de install-engine, Windows Update, logging.
- **`DeployTool.TestHarness`**: console-app om de Core-laag te testen tegen een testmap, zonder interface of adminrechten.

## Bouwen en lokaal testen

```powershell
dotnet build DeployTool.slnx

# Core-logica testen tegen een testmap (standaard alleen zoeken, niets uitvoeren):
dotnet run --project DeployTool.TestHarness\DeployTool.TestHarness.csproj -- "C:\pad\naar\testmap"

# De sessie ook echt uitvoeren. Let op: dit past alle instellingen toe en
# verwijdert bloatware op de pc waarop je de harness draait:
dotnet run --project DeployTool.TestHarness\DeployTool.TestHarness.csproj -- "C:\pad\naar\testmap" --run

# De app draaien met een testmap:
$env:DEPLOYTOOL_ROOT = "C:\pad\naar\testmap"
dotnet run --project DeployTool\DeployTool.csproj
```

De app vraagt adminrechten (`app.manifest`, `requireAdministrator`), dus Windows toont telkens een UAC-bevestiging.

## Publiceren

```powershell
dotnet publish DeployTool\DeployTool.csproj -c Release -p:PublishProfile=FolderProfile -o "D:\DeployTool\App"
```

Vervang `D:\DeployTool` door je eigen deploy-map (bv. een USB-stick). `-c Release` is nodig: zonder die vlag kan er een Debug-versie van `DeployTool.Core.dll` naast de nieuwe `DeployTool.exe` belanden.

De app gebruikt .NET Framework 4.8, dat standaard in Windows 10 en 11 zit. Er wordt dus geen runtime meegeleverd: de uitvoer is een handvol kleine bestanden (minder dan 1 MB), waardoor de app ook vanaf een USB-stick of het netwerk snel start.

## Logging

- **Live in de app**: het logpaneel op het installatiescherm.
- **Bestand**: `Logs\{computernaam}_{tijdstip}.log`, met tijden op de milliseconde, kopieertijd en -grootte, de volledige opdracht van elke installer, exitcodes, nieuwe pogingen en de voortgang van Windows Update.
- **MSI-fouten**: bij een mislukte `.msi`-installatie wordt het volledige `msiexec`-log naast het sessielog bewaard.

## Bekende beperkingen

- **Gelijktijdige configuratiewijzigingen**: `installers.json` en `item-defaults.json` worden zonder vergrendeling gelezen en teruggeschreven. Slaan twee pc's tegelijk een wijziging op in dezelfde deploy-map, dan wint de laatste. Beheer de configuratie dus vanaf één pc.
- **Verhoogd account**: de app draait als administrator. Instellingen voor de gebruiker (printer, bureaubladpictogrammen, NumLock) en snelkoppelingen komen in het profiel van het account waarmee de UAC-bevestiging gebeurde. Op een nieuwe pc waar de gebruiker zelf administrator is, is dat hetzelfde account.
- **Annuleren stopt geen lopende installer**: de knop stopt het wachten en de rest van de sessie, maar laat een gestarte installatie uitlopen, want een halverwege afgebroken MSI-installatie is riskanter. Alleen bij een **timeout** wordt een installer wel gestopt.
