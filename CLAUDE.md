# Roos Works Command Wheel

Windows-achtergrondprogramma met een radiaal selectiewiel dat via een sneltoets veelgebruikte commands in PowerShell/cmd-vensters
plakt of typt, websites opent en programma's start. Functies en bestandsoverzicht staan in `README.txt`; lees die eerst.

Afgesplitst op 27-12-2026 van RSH Command Wheel 1.18.2, met toestemming van R.S.H. ICT Management B.V. Dit is een los project:
**wijzig nooit iets in de repo's van RSH** en zet hier geen RSH-gegevens in. Deze repo is openbaar.

## Afspraken

- Antwoord in de taal van de gebruiker. Programmateksten en commentaar zijn Nederlands.
- Alleen Windows.
- Bij "alleen een vraag" of "nog niet doen": niets aanpassen.
- Deze map is de Git-repo. `v1.18.2` is de oude versie van voor Git en staat in `.gitignore`: niet wijzigen.
- Werk bij elke versie `README.txt` en `CHANGELOG.md` bij.
- Sluit het draaiende programma van de gebruiker niet af en wijzig hun installatie niet; test in een testmap (zie hieronder).

## Nieuwe versie maken

1. Verhoog `<Version>` in `src\RoosWorksCommandWheel.csproj`: updates worden alleen aan het versienummer herkend.
2. Vul `CHANGELOG.md` (Nederlands) en elke `src\talen\changelog.<code>.md` aan vóór het bouwen: de exe bouwt ze in voor "What's new?".
   Alleen `**vet**` en lijstjes, in elke taal dezelfde versies en regels (`--selftest-language` controleert dat). Kort houden: de punten
   van de nieuwste versie staan ook in de updatemelding.
3. Bouwen, vanuit `src`: `dotnet publish -c Release -o ..\app -nologo -v q`. Daarna `src\bin` en `src\obj` verwijderen.
4. Testen (zie hieronder).
5. `src\tools\publish-update.ps1` zet alles klaar in de map `updates`. Zie "Updates via GitHub".

## Testen

Elke test geeft exitcode 0 als hij slaagt. Ze mogen tegelijk draaien en raken de echte installatie niet.

```powershell
$exe = 'C:\Claude Files\RW Chommand Wheel\app\Roos Works Command Wheel.exe'
$out = Join-Path $env:TEMP "rcw-test-$(Get-Random)"; New-Item -ItemType Directory "$out\setup" -Force | Out-Null
$run = [ordered]@{}
$run.render   = Start-Process $exe -ArgumentList '--render', "`"$out\png`"" -PassThru
$run.typen    = Start-Process $exe -ArgumentList '--selftest', "`"$out\typen.txt`"" -PassThru
$run.update   = Start-Process $exe -ArgumentList '--selftest-update', "`"$out\update.txt`"" -PassThru
$run.terminal = Start-Process $exe -ArgumentList '--selftest-terminal', "`"$out\terminal.txt`"" -PassThru
$run.wiel     = Start-Process $exe -ArgumentList '--selftest-wheel', "`"$out\wiel.txt`"" -PassThru
$run.venster  = Start-Process $exe -ArgumentList '--selftest-window', "`"$out\venster.txt`"" -PassThru
$env:COMMANDWIEL_TEST_ROOT = "$out\setup"
$run.rdp      = Start-Process $exe -ArgumentList '--selftest-rdp', "`"$out\rdp.txt`"" -PassThru
$run.setup    = Start-Process $exe -ArgumentList '--selftest-setup' -PassThru
$env:COMMANDWIEL_TEST_ROOT = "$out\taal"
$run.taal     = Start-Process $exe -ArgumentList '--selftest-language', "`"$out\taal.txt`"" -PassThru
$env:COMMANDWIEL_TEST_ROOT = $null
foreach ($k in $run.Keys) { if (-not $run[$k].WaitForExit(90000)) { $run[$k].Kill() }; "$k : $($run[$k].ExitCode)" }
```

- `--render` maakt PNG's van alle vensters en controleert ook de editor en instellingen; fouten staan in `png\error.txt`.
- `--render-guide <map src\guide>` maakt de schermafbeeldingen in de handleiding opnieuw; daarna nog een keer bouwen. Doen als de indeling in
  de editor of de bladzijde Plakken of Rechtsklik verandert.
- De handleiding (`GuideWindow.cs`) beschrijft de functies: werk hem bij als er een functie verandert. Lezers zijn IT'ers.
- `--selftest-rdp` controleert parameters, .rdp-bestand, CSV en export; er wordt nooit echt verbinding gemaakt.
- `--selftest` verstuurt één keer de functieloze toets F24; de rest van het typen wordt opgevangen.
- `--selftest-wheel` opent en versleept het wiel onzichtbaar op alle aangesloten schermen, zonder de muis te verplaatsen. Test ook
  zoeken en back-ups (in een tijdelijke map).
- `--selftest-window` controleert met doorzichtige vensters of ze binnen het scherm openen en te verplaatsen zijn. De muis springt daarbij
  twee keer heel even weg.
- `--selftest-setup` werkt alleen met `COMMANDWIEL_TEST_ROOT`. Test ook met een andere bestandsnaam (zie valkuilen).
- `--selftest-wt <bestand>` opent kort twee zichtbare Terminal-vensters; alleen draaien na wijzigingen in `TerminalLauncher.cs`.
- `src\tools\test-license.ps1` klikt in de echte licentievensters (testmap, ongeveer een halve minuut). Draaien na wijzigingen in
  `LicenseWindow.cs`, `Setup*.cs` of het begin van `App.OnStartup`. Niet tegelijk met `--selftest-window`: ze pakken elkaars focus af.
- Niet automatisch te testen: UAC, echte muisklikken, typen in een echt venster en het zichzelf vervangen bij een update.
  Vraag de eigenaar dat te proberen en meld eerlijk wat niet getest is.

## Techniek en valkuilen

- C# / .NET 8, WPF volledig in code (geen XAML-bestanden; stijlen staan als tekst in `Ui.cs`). WinForms alleen voor het
  systeemvak-icoon. De namespace heet nog `CommandWiel`.
- Eén exe die de .NET 8 Desktop Runtime nodig heeft. Er is **geen NuGet-bron** op de pc: geen pakketten toevoegen, en de bijzondere
  eigenschappen in de csproj (`_RequiresILLinkPack` enz.) laten staan, anders lukt bouwen niet.
- De exe kan elke naam hebben (`Roos-Works-Command-Wheel-1.10.1.exe`, `... (1).exe`). In 1.9.1 ging installeren daarop mis en verdween de
  oude versie. Gebruik `Environment.ProcessPath`, nooit een vaste bestandsnaam.
- Een gewoon programma mag niet typen in een administratorvenster (UIPI). Rechtsklik geeft het command daarom mee bij het starten en
  zet het klaar via `PowerShell.OnIdle` + `PSConsoleReadLine.Insert`.
- Administratorvensters gaan via `wt.exe` met `-EncodedCommand`, omdat Terminal `;` en aanhalingstekens niet betrouwbaar doorgeeft.
  Beveiligingssoftware kan daarop reageren. Gewone vensters gaan zonder codering.
- In de command-editor loopt elke wijziging via `MarkDirty`: die legt ook de stap voor Ongedaan maken vast. Nieuwe tekstvakken in de details
  aanmaken met `Field(...)`, anders gebruikt Ctrl+Z daar het eigen geheugen van het tekstvak.
- `Action` bepaalt de soort knop: `website` (`Command` = adres) en `program` (`Command` = pad of `shell:AppsFolder\…`, `Arguments` apart).
  Invulvelden lopen via `FillText`. Alleen http/https openen: andere protocollen kunnen programma's starten.
- `rdp`: `Command` = server (of `{vraag:…}`), opties in `CommandItem.Rdp` (`null` = alles standaard). De basisopties gaan als parameter naar `mstsc`:
  zonder waarschuwing. Alles op het tabblad Extra heeft een .rdp-bestand nodig, en bij elk niet-ondertekend .rdp-bestand toont Windows elke keer een
  waarschuwing waarin delen standaard uit staat. Zet die waarschuwing nooit uit via het register en verplaats geen basisoptie naar het .rdp-bestand.
  Bewaar nooit wachtwoorden. Servernamen altijd via `Rdp.Normalize`, anders kan een geïmporteerde set parameters meegeven.
- `text` (standaardtekst): `Rich` bevat de opmaak als eenvoudige alinea's, `Command` dezelfde tekst zonder opmaak. `Sanitize` leidt `Command` altijd af
  van `Rich`; sla nooit HTML of RTF op. Volgt bewust niet de instellingen voor plakmethode en Enter: gebruik `UseMethod` en `PressesEnter`, nooit
  rechtstreeks `Method ?? …` of `Enter ?? …`. Lukt het klembord niet, dan nooit terugvallen op typen: Enter verstuurt een chatbericht.
- Het aantal plekken geldt voor alle ringen (`AppSettings.SlotCount`). De editor heeft een eigen `Slots`, die pas bij Opslaan in de instellingen komt.
- Startmenu en programma-iconen via `ShellThread` (eigen STA-thread), nooit op de thread van de vensters.
  Vraag daar nooit `Verbs()` op: dat laadt uitbreidingen van andere programma's en bleef hangen, waarna ook alle iconen uitbleven.
- Kant-en-klare sets staan in `Profiles.cs` (Systeembeheer in `DefaultCommands.cs`). `StartWindow` vraagt ernaar als `commands.json` nog niet bestaat en bij
  Opnieuw beginnen in de editor. Een leeg wiel is geldig: vul een lege set nooit vanzelf aan. `--selftest-language` test de keuze en alle sets in elke taal.
- De index in een ring is de plek in het wiel; lege plekken zijn `CommandItem.Empty`. Gebruik de functies in `Ring` (`Config.cs`),
  niet `Insert`/`RemoveAt`, anders schuiven knoppen op.
- Brushes in `Application.Resources` bevriezen; code gebruikt de wijzigbare `BrushMap` in `Ui.cs`. Zo werkt wisselen tussen licht en donker.
  Zet een `BrushMap`-brush daarom nooit in `Resources` van een control: dan loopt het wisselen van thema vast.
- Huisstijl gelijk aan Shutdown Timer en Share Manager (`Look.cs`, sinds 1.24): `CutBorder` in plaats van `Border` met ronde hoeken, koppen in `Look.Heading`,
  halfvette tekst in `Look.Strong` (met alleen `Look.Body` maakt Windows de letters vlekkerig dik), zijpaneel en `Look.OwnTitleBar` bij de grote vensters.
  Geen emoji op knoppen. Wielstijl "Roos Works" gebruikt `Faceted` in `Themes.cs`; `Themes.All[0]` (Modern) blijft de standaard.
- Lege PNG's bij een verbroken Extern bureaublad: `Program.cs` zet daarvoor bij `--render…` een schakelaar aan. Laten staan.
- `Ui.StyleWindow` houdt elk venster binnen het scherm. Roep het dus altijd aan, ook bij nieuwe vensters.
- Gebruik `Dialog` voor meldingen, geen `MessageBox`. Uitzondering: `DispatcherUnhandledException` in `App.cs`.
- Klik in tests nooit op Opslaan: dat schrijft de echte instellingen en commands van de gebruiker. Uitzondering: met `COMMANDWIEL_TEST_ROOT`.
- Emoji-iconen zien er in WPF vaak anders uit; het tandwiel leek op een bloem. Gebruik voor kleine iconen Segoe Fluent Icons.
- Een beeldscherm wordt bewaard met zijn apparaat-id (`Screens.cs`), niet met `\\.\DISPLAY5`: die naam kan na herstarten wijzigen.
- De toetsenbord-hook (`TypingGuard.cs`) is alleen actief tijdens het typen. Houd dat zo.
- De updater haalt `version.json` en de exe uit `Updater.BaseUrl` en controleert SHA-256 en versienummer. Leeg = updates uit, met verborgen knoppen.
  Zet hier nooit het adres van de RSH-versie: dan biedt de app de RSH-versie als update aan.

## Talen

- Nederlands staat in de code en is de sleutel; de vertalingen staan in `src\talen\<code>.json` (en, de, fr, es). Ontbreekt er een, dan zie je Nederlands.
- Taal toevoegen: regel in `L.Languages` (naam in de eigen taal), vlag in `Flags.cs` (getekend, want Windows toont geen vlag-emoji),
  `src\talen\<code>.json`, `src\talen\changelog.<code>.md`, de verwachte titel in `LanguageSelfTest.cs` en de afbeeldingen met `--render-guide`. De rest volgt de lijst.
- `en` is Brits; `en-US.json` bevat alleen de teksten die in Amerikaans Engels anders zijn, de rest komt uit `en.json`. `check` meldt Britse
  spelling die in `en-US.json` nog ontbreekt. De handleiding gebruikt voor een variant de afbeeldingen van de taal zelf.
- Duits gebruikt "Sie", Frans "vous", Spaans "je" (informeel). Vertalingen zijn door Claude gemaakt en niet door een moedertaalspreker nagekeken.
- Instellingen en handleiding moeten in elke taal zonder scrollen passen; `--render` en `--render-language` controleren dat. Kort vertalen dus.
- Nieuwe tekst: `L.T("…")`, met waarden `L.F($"… {x} …")`. Gebruik `L.Mark("…")` als de Nederlandse naam wordt bewaard en pas bij het tonen
  wordt vertaald (stijlen, neonkleuren). Sla nooit een vertaalde naam op als instelling, en zet `L.T` niet in een `static` veld.
- Nieuwe installaties volgen de taal van Windows. Instellingen zonder taal (van vóór 1.18) blijven Nederlands: veel collega's hebben een Engelse
  Windows en zouden anders na een update ineens een Engelse app hebben. Zelftests draaien in het Nederlands.
- Na elke tekstwijziging: `dotnet run --project src\tools\talen -- check src`. Dat meldt ontbrekende en vervallen teksten en foute invulplekken.
- `--render-language <map> <taalcode>` maakt PNG's van de vensters in die taal. Op de PNG van het klembord kan staan wat de gebruiker
  toevallig gekopieerd heeft: gooi ze na het bekijken weg.
- Vertaling laten nakijken: `... -- export src <taalcode> <lijst.txt>` maakt een lijst (NL met de vertaling eronder), `... -- import src <taalcode> <lijst.txt>` leest hem terug (.xlsx kan ook).
- Urkers is vervallen in 1.18.4. `Config.cs` zet een oude instelling `urk` om naar Nederlands: laten staan.
- Niet vertalen: `LICENSE.txt` (officiële Engelse tekst) en het sleutelwoord `{vraag:…}`.

## Updates via GitHub

Staat aan sinds 1.18.3; bijwerken van 1.18.3 naar 1.18.4 is door de eigenaar getest en werkt. Broncode en updates staan samen in de openbare repo `roos-works/command-wheel`. Gebruik nooit de repo's van RSH.

- `updates\`: alleen `version.json`, de nieuwste en de vorige exe. Dit is wat de app en de website ophalen.
- `README.md`: voorpagina op GitHub met de downloadlink.
- `app\` en `v1.18.2\` staan in `.gitignore`.

`Updater.BaseUrl` = `https://raw.githubusercontent.com/roos-works/command-wheel/main/updates/`. De app heeft geen aanmelding, dus de repo
moet openbaar zijn. Alles wat je pusht is voor iedereen zichtbaar, ook andere branches en oude commits: zet er geen persoonlijke
gegevens of wachtwoorden in.
```json
{ "version": "1.18.3", "file": "Roos-Works-Command-Wheel-1.18.3.exe", "sha256": "<hash van de exe>", "notes": ["Wat er nieuw is"], "notesByLanguage": { "en": ["What is new"] } }
```

Wat de app doet:

1. 20 seconden na het starten en daarna elke 24 uur `version.json` ophalen (zonder verbinding: na een kwartier opnieuw). Handmatig kan
   via Instellingen en About. Hierbij wordt niets verstuurd (gebruiksberichten staan hier los van) en er is geen token nodig.
2. Is `version` hoger dan de eigen versie, dan vraagt `UpdateWindow` of de gebruiker wil bijwerken en toont het de punten in de taal van de app
   (`notesByLanguage`; versies tot en met 1.19.0 tonen altijd het Nederlandse `notes`). "Niet meer vragen"
   slaat alleen die versie over (`updates.json` in de instellingenmap).
3. De exe downloaden en controleren: SHA-256 en het versienummer in de exe moeten kloppen met `version.json`.
4. De nieuwe exe starten met `--apply-update`. Die sluit de oude app, vervangt hem en start daarna op. Instellingen blijven bewaard.

Uitbrengen: versie verhogen, changelog, bouwen, testen, `publish-update.ps1` (bewaart alleen de vorige exe en werkt de downloadlink onder
`<!-- download -->` in `README.md` bij), commit en push naar `main`. **Push een nieuwe `version.json` pas na akkoord van de eigenaar:** dat brengt de
update uit bij alle gebruikers. Controleer daarna `version.json` en de hash van de gedownloade exe via het echte adres.

Werk tot slot de website bij, bij elke release (opdracht van de eigenaar, 28-12-2026): in Git Bash
`bash "/c/Claude Files/Roos Works website/deploy/web/refresh-versions.sh" command-wheel <versie>`. Die laat roos-works.com de nieuwe versie meteen
tonen in plaats van binnen een uur, en controleert de downloadlink. Verder niets wijzigen aan de website; dat is een eigen project.

Let op:

- Versies zonder adres, zoals 1.18.2, vinden nooit een update.
- De repo, de branch `main` en de map `updates` mogen niet hernoemd of verplaatst worden: het adres zit vast in elke uitgegeven exe.
- `version.json` en de exe horen bij elkaar in een commit, anders wordt de download geweigerd. Door de cache van GitHub duurt het tot
  ongeveer 5 minuten voor een update zichtbaar is.
- Wie in de repo kan schrijven, kan software bij alle gebruikers installeren: tweestapsverificatie op het account aanzetten.
- Git en `gh` zijn aangemeld als `roos-works`. De repo gebruikt het noreply-adres van GitHub; laat dat zo.
## Gebruiksberichten en foutmeldingen

De ontvanger is van roos-works.com. De regels en velden staan in `C:\Claude Files\Roos Works website\docs\App reporting.md`; lees die voor je hier iets
wijzigt. Bericht bij elke start en elke 24 uur (`UsageReporting.cs`), foutmelding via Instellingen en About (`BugReportWindow.cs`).
`RoosWorksReporting.cs` bevat niets van deze app, zodat een volgende app het kan gebruiken: laat dat zo.

- Sinds 1.22. Een release gebruikt het echte adres (`https://api.roos-works.com`), een Debug-build het testadres. Nooit andersom, en stuur nooit
  testberichten naar het echte adres: die tellen mee in de cijfers. Met `COMMANDWIEL_TEST_ROOT` stuurt de app alleen naar een ontvanger op deze pc.
- De eigenaar test de release-exe voor publicatie: uitgegeven exemplaren blijven versturen tot de gebruiker bijwerkt.
- Verstuur alleen de afgesproken velden. Het installatienummer staat apart in `installation.json`: nooit in de instellingen of een export, en niet bij
  een foutmelding. Verwijderen van de app wist het altijd.
- De uitleg staat onder de licentie (keuze van de eigenaar); de kop van het venster verwijst ernaar. Er gaat niets weg voor het akkoord. Wijzigt de uitleg in `UsageReporting.Source`, dan vraagt de app iedereen opnieuw om akkoord. Noem de berichten niet "anoniem".
- Testen: `dotnet publish -c Debug -o <tijdelijke map>` (nooit naar `app`), dan `--selftest-reporting <bestand>` (met `COMMANDWIEL_TEST_ROOT`) en
  `src\tools\test-reporting.ps1 -Exe <exe>`. Draai beide ook met de release-exe. `--live` achter `--selftest-reporting` stuurt één bericht en één
  foutmelding naar het testadres (alleen Debug). `--render` duurt met een Debug-build ruim een minuut.
## Licentie

Sinds 1.19: GNU GPL versie 3 (GPL-3.0-only), rechthebbende Roos Works. `LICENSE.txt` is de letterlijke officiële tekst en de exe bouwt hem in:
nooit wijzigen, vertalen of aanvullen (ook GitHub herkent hem daaraan). De copyrightregel staat in `README.md` en in `LicenseWindow.cs`.
Elke tekstwijziging laat alle gebruikers opnieuw akkoord gaan. Code of onderdelen van anderen alleen toevoegen als hun licentie bij de GPL 3.0 past.

## Nog open

- **.NET 10:** .NET 8 krijgt sinds november 2026 geen beveiligingsupdates meer. Zorg bij het overstappen dat gebruikers eerst de
  .NET 10 Desktop Runtime hebben, anders start de app na de update niet.