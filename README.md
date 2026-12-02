# Sabbe's DeployTool

Windows-app (WPF/.NET) van [sabbetech.be](https://sabbetech.be) om nieuwe of te herinstalleren pc's in één keer voor te installeren: software installeren, snelkoppelingen plaatsen en Windows-instellingen toepassen. Draait rechtstreeks vanaf een fileserver-share, zonder lokale installatie.

## Hoe het werkt

1. De app verbindt bij opstarten met de fileserver-share en scant `Installers\` en `Shortcuts\`.
2. Het **startscherm** toont de computernaam, de Windows-versie, de controles (fileserver, gevonden installers, wat nog te configureren is) en rechts hoeveel pc's er **vandaag, deze week, deze maand en dit jaar** voorbereid zijn plus de laatst voorbereide pc's (zie *Statistieken*). De Windows-versie staat er bv. als *Windows 11 Pro, versie 26H2 (build 26300.9711)*. Windows 11 meldt zichzelf in het register nog als "Windows 10" — de app corrigeert dat op basis van het buildnummer (22000+).
3. Klik **Start installatie** om meteen te starten met de standaardselectie (onder de knop staat wat er in zit). Wil je iets anders, klik dan eerst **Selectie aanpassen**: dat opent het selectiescherm met vier secties — **Software**, **Instellingen**, **Snelkoppelingen**, **Bloatware** — elk aanvinkbaar.
4. Het installatiescherm toont de voortgang per fase, de voortgang van een lopende Windows-update (MB's en percentage) en een gedetailleerd logpaneel; daarna volgt een samenvatting met wat nog te doen is, de log en (indien nodig) een herstartknop.
5. Volgorde: snelkoppelingen → instellingen en bloatware → software → de instellingen die de geïnstalleerde software nodig hebben (standaard-apps) → **Windows Update als allerlaatste**.
6. Mislukte items krijgen automatisch één nieuwe poging; daarna kan je ze individueel opnieuw proberen via **Opnieuw proberen** in de samenvatting. Uitzondering: een installer die vastliep op de timeout krijgt geen automatische nieuwe poging (die zou opnieuw vastlopen).
7. Na afloop toont het **samenvattingsscherm** tegels met het aantal geslaagd, mislukt, al geïnstalleerd en herstart nodig, en een lijst **Nog te doen** met wat mislukte (met **Opnieuw proberen**) en, als er een herstart nodig is, een rij **Pc herstarten** met de reden. "Niets meer te doen" staat er enkel als er niets mislukte en geen herstart nodig is. Heeft iets een herstart nodig (exitcode 3010/1641, Windows Update, of Windows meldt zelf een herstart in behandeling), dan verschijnt de knop **Nu herstarten**. Met **Log bekijken** open je het sessielog, met **Terug naar start** ga je terug naar het startscherm.
8. Alles wordt weggeschreven naar een logbestand op de share (`Logs\{computernaam}_{tijdstip}.log`), incrementeel — ook bij een crash blijft er een spoor.

## Mapstructuur op de fileserver

```
<share-root>\
 ├─ App\                    → de gepubliceerde app zelf (vanaf hier gestart)
 ├─ Installers\             → installer-bestanden (.exe / .msi), gewoon erin zetten
 ├─ Shortcuts\               → .url / .lnk / .exe bestanden, worden automatisch gedetecteerd
 ├─ Config\
 │   ├─ installers.json      → metadata per installer (naam, silent-switch, categorie, standaard)
 │   ├─ item-defaults.json   → "standaard aangevinkt" voor snelkoppelingen/instellingen
 │   └─ McCleanup\           → (optioneel) McAfee's opruimtool, nodig voor "McAfee verwijderen", zie verderop
 └─ Logs\
     └─ {computernaam}_{datum_tijd}.log
```

Standaard share-root: `\\jdstore\Installatie\# VOORINSTALLATIE\deploy map` (zie `DeployTool/App.xaml.cs`, `DefaultShareRoot`). Override lokaal via de omgevingsvariabele `DEPLOYTOOL_SHARE_ROOT` of een eerste command-line argument.

## Software toevoegen

Zet een `.exe` of `.msi` in `Installers\` op de share. De app detecteert het bestand automatisch en toont het als **"nog te configureren"** — het blokkeert de rest niet, maar wordt niet aangevinkt tot je het instelt.

Klik op **Configureren...** (of **Bewerken...** om een bestaande installer aan te passen) om in te stellen:
- Weergavenaam
- Silent-install switch (bv. `/S`, `/silent`, `/qn`) — voor `.msi` volstaat meestal `/qn`
- Categorie (optioneel)
- Timeout in minuten (optioneel, standaard 30) — reageert de installer na die tijd nog niet (meestal omdat hij onzichtbaar op een klik wacht door een verkeerde silent-switch), dan stopt de app hem samen met al zijn onderliggende processen en gaat de sessie verder
- Extra geldige exitcodes (optioneel, bv. `1, 2`) — voor installers die bij succes iets anders dan 0 teruggeven. 0, 3010 en 1641 tellen altijd als geslaagd; 3010 en 1641 betekenen ook "herstart nodig"
- Standaard geselecteerd

Dit wordt centraal opgeslagen in `Config\installers.json` en geldt voor elke pc die de app draait.

`.msi`-installers worden via `msiexec.exe /qn` gestart (niet rechtstreeks uitgevoerd — dat werkt niet voor MSI's). Als een installer al op de pc geïnstalleerd staat (via de Windows Installer ProductCode, of via een naammatch in "Programma's en onderdelen" voor `.exe`-installers), wordt de installatie overgeslagen met status **"Al geïnstalleerd"** in plaats van een foutmelding.

## Snelkoppelingen toevoegen

Zet een `.url`-, `.lnk`- of `.exe`-bestand rechtstreeks in `Shortcuts\` op de share — zelfde principe als installers, geen configuratie nodig. Bij uitvoeren wordt het bestand gewoon gekopieerd naar het bureaublad van de huidige gebruiker (geen installatie, geen silent-switches — handig voor bv. een TeamViewer QuickSupport-exe voor hulp op afstand).

## Instellingen toevoegen

Instellingen zijn hardcoded C#-acties in [`DeployTool.Core/Services/SettingsCatalogService.cs`](DeployTool.Core/Services/SettingsCatalogService.cs) — geen JSON-bestand. Voeg een nieuwe `SettingAction` toe aan de lijst (naam + een `Execute`-actie) om een instelling toe te voegen; vereist een codewijziging en herpublicatie. Bloatware-verwijdering (zie verderop) staat in een apart bestand en eigen sectie in de app, niet hier.

**"Printers standaard installeren met Windows Ready Print" uitschakelen** zet dezelfde waarde als de schakelaar in Instellingen > Bluetooth en apparaten > Printers en scanners (`HKLM\SOFTWARE\Policies\Microsoft\Windows NT\Printers\DriverRanking`, `UseWindowsReadyPrintDriverRanking = 0`). Daardoor kiest Windows bij een nieuwe printer weer het stuurprogramma van de fabrikant in plaats van de Microsoft IPP Class Driver. Bewust niet de groepsbeleid-waarde, zodat de schakelaar niet grijs wordt en later nog terug aan kan. Bestaat pas vanaf Windows 11 24H2 met KB5095093; op oudere builds heeft de waarde geen effect. Staat Windows protected print mode aan, dan meldt de instelling een fout (Windows staat het uitschakelen dan niet toe). Die registersleutel is enkel schrijfbaar door SYSTEM (ook Administrators mogen ze alleen lezen); de app schrijft ze daarom via een eenmalige geplande taak die als SYSTEM draait en meteen weer verwijderd wordt. Mogelijk is een herstart nodig voor het effect.

**Standaard-apps: Adobe voor pdf, Google Chrome als browser** draait ná de software (Adobe en Chrome moeten dan geïnstalleerd zijn). Sinds Windows 10 is de eigen keuze van de gebruiker beveiligd met een hash, en Windows 11 blokkeert het schrijven ervan voor .pdf/http/https zelfs met een driver (UCPD). De ondersteunde manier is het beleid *standaard-app-koppelingen*: de app schrijft `C:\ProgramData\DeployTool\DefaultAssociations.xml` en zet `HKLM\SOFTWARE\Policies\Microsoft\Windows\System\DefaultAssociationsConfiguration` naar dat bestand. Gevolgen: het werkt pas **vanaf de volgende aanmelding of herstart**, voor elke gebruiker van de pc, en Windows past het **bij elke aanmelding opnieuw toe** — kiest de klant later zelf een andere pdf-lezer of browser, dan staat Adobe/Chrome na de volgende aanmelding weer als standaard. De app zoekt de Adobe-ProgID zelf op (`Acrobat.Document.DC` voor de 64-bit Acrobat, `AcroExch.Document.DC` voor de oude 32-bit Reader). Ontbreekt Adobe of Chrome, dan wordt de rest toch ingesteld en meldt de rij welk programma niet gevonden werd.

**Windows Update uitvoeren** draait als allerlaatste stap, via de Windows Update Agent (zelfde motor als Instellingen > Windows Update).

- **Inbegrepen**: de gewone updates, **"Updates voor andere Microsoft-producten ontvangen"** (de app schakelt dat in, zoals onder Geavanceerde opties) en de **optionele updates**: preview-updates en **stuurprogramma's en firmware** (inclusief BIOS-updates, die Windows pas bij de volgende herstart uitvoert). Eerst de updates voor Windows/Office/.NET, daarna de stuurprogramma's.
- **Niet inbegrepen**: upgrades naar een nieuwe Windows-versie (feature updates) en *software*-updates die om invoer kunnen vragen. Windows zet die markering ook op bijna elke driver, terwijl drivers stil installeren — voor drivers negeert de app ze daarom, net als Instellingen.
- **Niet nodig ≠ mislukt**: Windows biedt vaak meerdere versies van dezelfde driver aan. Staat er na de eerste al een even goede of betere driver, dan melden de andere `0x80070103`; die tellen als "niet nodig", niet als fout.
- **Rondes en herstart**: de app zoekt tot 3 keer opnieuw (updates komen in golven) en stopt zodra een herstart nodig is. Sommige updates worden pas na die herstart aangeboden — zoek na de herstart eventueel nog eens in Instellingen.
- **Voortgang**: op het installatiescherm verschijnt onder de voortgangsbalk een kaartje met de lopende update ("Update 5/5 downloaden · 1,2 van 2,8 GB", percentage en een eigen balk). De log krijgt een regel per 10%, bij het controleren van de download, en minstens elke 2 minuten (installaties blijven vaak lang op hetzelfde percentage staan). Elke update komt in de log, met de foutcode als hij mislukt.
- **In Instellingen**: wat de app installeert, zie je *tijdens* het installeren niet op de pagina Windows Update (die toont enkel wat Instellingen zelf startte), maar achteraf wel onder **Updategeschiedenis**, en de melding "Opnieuw opstarten vereist" verschijnt er ook. Klik niet op **Naar updates zoeken** in Instellingen terwijl de app nog met Windows Update bezig is: Windows installeert maar één update tegelijk.
- **Annuleren** breekt een lopende download meteen af; een update die al aan het installeren is, werkt eerst af.

## Statistieken

De tellers rechts op het startscherm tellen het aantal **verschillende** pc's (computernamen) met een sessielog in `Logs\` op de share — vandaag, deze week (vanaf maandag), deze maand en dit jaar. Er is geen apart bestand nodig: de historiek is er dus meteen, ook voor oude sessies. Een pc telt één keer per periode, hoe vaak de tool er ook draaide. Let op: een log ontstaat zodra je op **Start installatie** (of **Opnieuw proberen**) klikt, dus ook een geannuleerde sessie of een test op je eigen pc telt mee. Verwijder zo'n log om hem uit de telling te halen. De tellers worden ververst bij het opstarten en na elke sessie.

## Bloatware verwijderen (McAfee, NordVPN)

Losse **"Bloatware"**-sectie in de app, gescheiden van de gewone Instellingen. De acties zelf staan in [`DeployTool.Core/Services/BloatwareCatalogService.cs`](DeployTool.Core/Services/BloatwareCatalogService.cs) — zelfde `SettingAction`-vorm en manier van toevoegen als bij Instellingen, enkel in een eigen lijst/sectie zodat bloatware-verwijdering visueel en functioneel apart staat van normale systeeminstellingen.

Twee acties — **"McAfee verwijderen"** en **"NordVPN verwijderen"** — zoeken bij het opstarten van een sessie in het register naar elke geïnstalleerde toepassing waarvan de naam "mcafee" resp. "nordvpn" bevat en verwijderen ze stil. McAfee registreert op OEM-pc's vaak meerdere losse programma's tegelijk (LiveSafe, WebAdvisor, Safe Connect, ...) — die worden allemaal meegenomen, niet enkel de eerste.

NordVPN gebruikt zijn eigen geregistreerde uninstaller. Die is Inno Setup-gebaseerd (`unins###.exe`) en heeft `/VERYSILENT` nodig — zonder die vlag toont hij een bevestigingsvenster dat zonder zichtbaar venster gewoon niets doet (lijkt op succes: snelle exitcode 0, maar het programma blijft staan). De app herkent dat patroon automatisch en voegt de juiste vlaggen toe.

**McAfee's eigen per-product-uninstallers negeren silent-vlaggen zo goed als altijd** en openen een interactief venster. McAfee's eigen opruimmotor (`mccleanup.exe`, normaal verstopt in hun MCPR-verwijdertool) zou dat moeten omzeilen, maar recente MCPR-builds weigeren bewust om `mccleanup.exe` los aan te roepen (exitcode 2 — geprobeerd met zowel de actuele als een oudere `OldCert`-ondertekende versie uit hetzelfde pakket, beide falen op dezelfde manier). Hun grafische wrapper (`McClnUI.exe`) doet wél echt werk (exitcode 0, effectieve verwijdering), maar toont ondanks `-s` alsnog een venster ("McAfee Software Removal") waar je zelf moet klikken — dus niet geschikt voor onbemande installaties.

**Huidige aanpak (best effort + interactieve fallback):** de "McAfee verwijderen"-instelling probeert eerst `mccleanup.exe` (indien aanwezig op de share) — dat ruimt stil op wat het kan (bv. WebAdvisor), zonder venster. Voor wat daarna nog overblijft, valt de app terug op de eigen geregistreerde uninstaller van dat programma (dezelfde aanpak als "NordVPN verwijderen") — bij McAfee opent dat bewust een venster, in de veronderstelling dat er iemand aan het toekijken is die het kan wegklikken, zodat je niet zelf naar McAfee moet gaan zoeken in Configuratiescherm. Om te voorkomen dat een vastgelopen uninstaller de hele sessie voor onbepaalde tijd blokkeert (op een echte pc bleef de app ooit hangen op "Bezig", zelfs nadat het venster met de hand gesloten was), wacht de app maximaal 5 minuten op elke uninstaller — daarna geeft ze het op en gaat de sessie verder, met een duidelijke melding in de log.

**(Optioneel) de opruimtool verkrijgen en op de share zetten:**
1. Download `MCPR.exe` (McAfee Consumer Product Removal tool) van `https://download.mcafee.com/molbin/iss-loc/SupportTools/MCPR/MCPR.exe`.
2. Pak het uit met 7-Zip (`7z x MCPR.exe`) — dit hoeft niet uitgevoerd te worden, gewoon uitpakken volstaat en vermijdt de UAC-prompt/wizard volledig.
3. Kopieer de **volledige map** `$1\` naar `Config\McCleanup\` op de fileserver-share.

Als `Config\McCleanup\mccleanup.exe` ontbreekt, slaat de instelling die stap gewoon over en probeert meteen de generieke fallback per programma.

## Standaardselectie

- **Software**: via de "Standaard geselecteerd"-checkbox in de Configureren/Bewerken-dialoog.
- **Snelkoppelingen en instellingen**: via de **★ Standaard**-knop op de rij zelf. Wordt opgeslagen in `Config\item-defaults.json`.

Wijzigingen in standaardselectie gelden pas bij een volgende (verse) keer opstarten van de app — de huidige sessie's aan-/uitvinkstatus verandert niet met terugwerkende kracht.

## Uiterlijk en branding

- **Kleuren van sabbetech.be**: echt zwart (#000), randen in #292D30, tekst #F0F0F0 en cyaan (#3FD0D4) als accent. De kleuren staan in [`DeployTool/Styles/Colors.Dark.xaml`](DeployTool/Styles/Colors.Dark.xaml) en [`Colors.Light.xaml`](DeployTool/Styles/Colors.Light.xaml), met in beide bestanden dezelfde namen; de stijlen in [`Theme.xaml`](DeployTool/Styles/Theme.xaml) verwijzen ernaar met `DynamicResource`. Pas je een kleur aan, dan verandert ze overal in de app. Tekst op cyaan is zwart (`OnAccentBrush`).
- **Lichte modus**: klik op het S-logo linksboven om te wisselen tussen donker en licht. De keuze wordt per gebruiker onthouden in `HKCU\Software\Sabbetech\DeployTool` (waarde `Theme`). In de lichte modus zijn cyaan als tekst en de statuskleuren donkerder, zodat ze leesbaar blijven op wit; knoppen blijven cyaan.
- **Hoekafrondingen**: drie waarden, bovenaan in `Theme.xaml`: 4 px (checkbox, statuslabels, voortgangsbalk), 6 px (knoppen, invoervelden, rij-hover) en 10 px (kaarten, panelen, tegels, log).
- **Groot S-logo op de achtergrond**: rechtsonder, deels buiten het venster, op 12% zichtbaarheid (10% in licht). Kaarten, header en footer hebben geen grijze vulling maar een rand en een licht wazige achtergrond: het logo schemert er wazig doorheen. WPF kent geen echte achtergrond-blur, dus er staat onzichtbaar een wazige kopie van de achtergrond in het venster (`BackdropHost` in `MainWindow.xaml`), en elke kaart toont het stuk daarvan dat achter haar ligt ([`Behaviors/Backdrop.cs`](DeployTool/Behaviors/Backdrop.cs)). Het logo zelf is vectorwerk in de kleurbestanden (`SabbeWatermark` voor de achtergrond, `SabbeLogo` voor het logo in de header, zonder vierkantje).
- **Eigen titelbalk**: de standaard Windows-titelbalk is weggehaald (`WindowChrome`). De header (48 px hoog) werkt als titelbalk: slepen, dubbelklikken om te maximaliseren en rechtsklikken voor het Windows-menu werken. De knoppen voor minimaliseren, maximaliseren en sluiten staan rechtsboven in de header. Het menu met snap-indelingen dat Windows 11 toont als je over de maximaliseerknop gaat, krijg je daardoor niet; Win+Z werkt wel. Het dialoogvenster *Installer configureren* houdt de gewone titelbalk, in het donker of het licht naargelang de modus.
- **Icoon**: [`DeployTool/Assets/sabbe.ico`](DeployTool/Assets) (16 tot 256 px), gemaakt uit hetzelfde S-logo als de favicon van sabbetech.be. Het origineel staat erbij als `sabbe-logo.svg`.
- Onderaan staat altijd klein **sabbetech.be**.

## Projectstructuur

- **`DeployTool`** — de WPF-UI (MVVM via CommunityToolkit.Mvvm). `MainWindow` bevat de vier schermen (start, selectie, installeren, samenvatting); welk scherm zichtbaar is, bepaalt `MainViewModel.CurrentScreen`. `Views/InstallerMetadataDialog` is het admin-schermpje.
- **`DeployTool.Core`** — alle logica los van UI: bestandsdetectie, JSON-opslag, de install-engine, logging. Herbruikt door zowel de app als de testharnas.
- **`DeployTool.TestHarness`** — console-app om de Core-laag te testen tegen een echte (test-)share, zonder de UI of adminrechten nodig te hebben.

## Bouwen en lokaal testen

```powershell
dotnet build DeployTool.slnx

# Core-logica testen zonder UI, tegen een lokale testmap (standaard alleen discovery):
dotnet run --project DeployTool.TestHarness\DeployTool.TestHarness.csproj -- "C:\pad\naar\testshare"

# De sessie ook echt uitvoeren — let op: dit past alle instellingen toe en
# verwijdert bloatware op de pc waarop je de harness draait:
dotnet run --project DeployTool.TestHarness\DeployTool.TestHarness.csproj -- "C:\pad\naar\testshare" --run

# App draaien met een andere share dan de standaard:
$env:DEPLOYTOOL_SHARE_ROOT = "C:\pad\naar\testshare"
dotnet run --project DeployTool\DeployTool.csproj
```

De app vereist adminrechten (zie `app.manifest`, `requireAdministrator`) — bij lokaal draaien via `dotnet run` vraagt Windows dus telkens om een UAC-bevestiging.

## Publiceren (deploy naar de fileserver)

```powershell
dotnet publish DeployTool\DeployTool.csproj -c Release -p:PublishProfile=FolderProfile -o "\\jdstore\Installatie\# VOORINSTALLATIE\deploy map\App"
```

De `-c Release` is verplicht: de `<Configuration>` in het publish-profiel wordt door MSBuild niet betrouwbaar doorgegeven aan projectreferenties, waardoor je zonder die vlag een verse `DeployTool.exe` naast een verouderde Debug-`DeployTool.Core.dll` op de share kan krijgen.

Sluit de app eerst op alle pc's waar ze vanaf de share draait: een geopende `DeployTool.exe` is vergrendeld en kan niet overschreven worden.

**Back-up vóór het publiceren**: de bestanden in `App\` zijn verborgen, waardoor `Copy-Item App\*` ze stilzwijgend overslaat. Gebruik robocopy, die verborgen bestanden wel meeneemt:

```powershell
robocopy "\\jdstore\Installatie\# VOORINSTALLATIE\deploy map\App" "C:\DeployTool-backup" /E
```

**Terug naar een vorige versie**: zet die back-up terug, of publiceer opnieuw vanaf de commit die op de share stond (bv. via `git worktree add ..\oud <commit>` en daar hetzelfde `dotnet publish`-commando).

De app target .NET Framework 4.8, dat standaard met Windows 10/11 meegeleverd wordt — er hoeft dus geen runtime gebundeld te worden. De gepubliceerde output is enkel een handvol kleine assemblies (een paar MB aan losse bestanden), wat het opstarten rechtstreeks vanaf het netwerk snel houdt. Zie `DeployTool/Properties/PublishProfiles/FolderProfile.pubxml`.

## Logging

- **Live in de app**: het logpaneel rechts op het installatiescherm; elke regel verschijnt zodra ze geschreven wordt. Het is gewone tekst: selecteer regels en druk Ctrl+C, of klik **Alles kopiëren**. Zolang je onderaan staat en niets geselecteerd hebt, scrolt de log mee.
- **Bestand**: `Logs\{computernaam}_{tijdstip}.log` op de share — timestamps op de milliseconde, kopieertijd/-grootte, volledige commandline van elke installer, exitcodes, retry-redenering, en de download-/installatievoortgang van Windows Update met de verstreken tijd.
- **MSI-fouten**: bij een mislukte `.msi`-installatie wordt het volledige `msiexec`-verbose-log bewaard naast het sessielog, voor verdere troubleshooting.

## Bekende beperkingen

- **Gelijktijdige configuratie-wijzigingen**: `installers.json` en `item-defaults.json` worden zonder locking gelezen-en-teruggeschreven. Slaan twee pc's tegelijk een wijziging op, dan wint de laatste schrijver en gaat de andere wijziging verloren. In de praktijk geen probleem zolang je de configuratie vanaf één werkpost beheert; de sessies zelf (installeren/uitvoeren) hebben hier geen last van.
- **Elevatie en gebruikersprofiel**: de app draait verhoogd (UAC). HKCU-instellingen (printer, bureaubladpictogrammen, NumLock) en bureaublad-snelkoppelingen landen in het profiel van het account waarmee de elevatie gebeurde. Op een verse pc waar de ingelogde gebruiker zelf administrator is, is dat hetzelfde account — maar wie eleveert met een *ander* admin-account, zet die instellingen in het verkeerde profiel.
- **Annuleren kilt geen lopende (un)installer**: de Annuleren-knop stopt het wachten en de rest van de sessie, maar laat een al gestart installatie-/verwijderproces bewust uitlopen — een halverwege afgebroken MSI-installatie is riskanter dan ze laten afwerken. Enkel bij een **timeout** wordt een installer wel gestopt: dan hangt hij al een half uur en zit hij de volgende installatie in de weg.
