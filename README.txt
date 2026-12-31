ROOS WORKS COMMAND WHEEL
========================
Versie : 1.24.0
Datum  : 31-12-2026

Radiaal selectiewiel (zoals een wapenwiel in games) dat op de achtergrond draait.
Druk op de sneltoets, kies een command met de muis en het wordt getypt in het
laatst actieve venster, of op een plek die je aanklikt. Een knop kan ook een vaste tekst plakken,
een website openen, een programma starten of via RDP met een server verbinden.


WIJZIGINGEN IN DEZE VERSIE (1.24.0, Windows)
--------------------------------------------
- Alle vensters hebben dezelfde vormgeving als Shutdown Timer en Share Manager, met een zijpaneel in
  Instellingen en de command-editor.
- Nieuwe wielstijl Roos Works (Instellingen > Weergave). De standaardstijl blijft Modern.

VERSIEGESCHIEDENIS
------------------
1.24.0 31-12-2026 Vormgeving van de andere Roos Works-apps en wielstijl Roos Works.
1.23.0 31-12-2026 Keuze voor een leeg of gevuld wiel bij de eerste start, met zes sets.
1.22.1 28-12-2026 Gebruiksberichten en fout melden.
1.21.0 28-12-2026 Standaardteksten met opmaak, plek toevoegen in de command-editor.
1.20.0 27-12-2026 RDP-knoppen, servers uit CSV, Brits en Amerikaans Engels.
1.19.1 27-12-2026 "What's new?" en updatemelding in de taal van de app.
1.19.0 27-12-2026 Duits, Frans en Spaans; vlaggen in de taalkeuze; licentie GPL 3.0.
1.18.4 27-12-2026 Taal Urkers vervallen.
1.18.3 27-12-2026 Updates via GitHub.
1.18.2 27-12-2026 Eerste versie onder Roos Works.

GEBRUIK
-------
1. Start "app\Roos Works Command Wheel.exe" en kies Installeren (of Bijwerken).
   Bij de eerste start kies je een leeg wiel of een set voor jouw soort werk.
2. Druk op je sneltoets, richt met de muis en klik, of druk op het nummer.
   Tandwiel in het midden = instellingen, moersleutel = commands bewerken.
   Typen annuleren: Esc (aan te passen bij Instellingen > Sneltoets).
   Zoeken: typ in het geopende wiel; Enter kiest, Esc stopt met zoeken.
   Verplaatsen: sleep het wiel aan de middelste cirkel.
3. Linksklik op het systeemvak-icoon = instellingen, rechtsklik = menu.

Bestaande commands krijgen niet vanzelf een "Klembord typen"-knop: voeg die toe in de
editor (klik op een lege plek, kies Klembord, daarna Soort = Klembord typen).


STANDAARDTEKSTEN
----------------
Klik in de command-editor op een lege plek en kies Standaardtekst. Vet, cursief, onderstrepen en
lijsten gaan mee bij het plakken; lettertype en kleur volgen het programma waarin je plakt. Een
programma zonder opmaak krijgt gewone tekst. {vraag:Naam} werkt ook hier, {cursor} niet.
Standaard via het klembord en zonder Enter, los van de instellingen voor commands. Bij de
methodes Typen en Toetsenbord-emulatie vervalt de opmaak en is elke nieuwe regel een Enter.


IMPORTEREN EN EXPORTEREN
------------------------
Exporteren schrijft je hele set commands (met mappen, plekken en sneltoetsen) naar een
.json-bestand. Importeren vervangt de set in de editor; pas na Opslaan wordt hij gebruikt.
Instellingen zoals stijl en wielsneltoets zitten er niet in.
RDP-knoppen gaan volledig mee: servernaam, opties, gateway en ingevulde gebruikersnaam. Van een
bestaand .rdp-bestand gaat alleen de verwijzing mee. Wachtwoorden bewaart de app nooit.
Versies tot en met 1.19.1 kennen RDP-knoppen niet en typen dan alleen de servernaam. Versies tot en
met 1.20.0 kennen standaardteksten niet en behandelen de tekst als een command.


RDP-SERVERS UIT EEN CSV-BESTAND
-------------------------------
Klik in de command-editor op een lege plek (of kies een map) en dan "RDP uit CSV…". Er komt een
nieuwe map bij; bestaande knoppen blijven staan.
Kolommen: Name;Host;Port;Folder;Gateway;Username;Admin;Description. Alleen Host (of Name) is verplicht.
Scheidingsteken: puntkomma, komma of tab. Een export van Get-ADComputer werkt ook:
  Get-ADComputer -Filter "OperatingSystem -like '*Server*'" | Export-Csv servers.csv -NoTypeInformation
Servers die al een knop hebben worden overgeslagen. Lange lijsten worden over submappen verdeeld.


BESTANDEN
---------
CLAUDE.md                         Uitleg en afspraken voor Claude Code.
CHANGELOG.md                      Uitgebreide wijzigingen per versie; wordt ook in de exe ingebouwd.
LICENSE.txt                       Licentie (GPL 3.0, officiële tekst); wordt ook in de exe ingebouwd.
app\Roos Works Command Wheel.exe  Het gebouwde programma (niet in Git).
README.md                         Voorpagina op GitHub, met de downloadlink.
updates\                          Wat de app ophaalt: version.json en de nieuwste exe.

src\RoosWorksCommandWheel.csproj        Projectbestand (.NET 8, WPF), versie 1.24.0, single-file.
src\app.manifest                  DPI-instellingen en uitvoerniveau.
src\wheel.ico                     Programma-icoon.
src\Program.cs                    Startpunt.
src\App.cs                        Hoofdlogica: installatiecontrole, één exemplaar, sneltoetsen
                                  (wiel + per command), wiel, plakken, instellingen, commands.
src\Setup.cs                      Installeren, bijwerken, verwijderen, registratie, snelkoppelingen.
src\SetupWindow.cs                Venster voor installeren / update / verwijderen.
src\SetupSelfTest.cs              Ontwikkelhulp: installatietest in een testmap.
src\WheelWindow.cs                Pop-upvenster met het wiel en de bediening (incl. iconen).
src\WheelControl.cs               Tekent het wiel (incl. tandwiel, moersleutel en sneltoetsen).
src\L.cs                          Lijst van talen, taalkeuze en vertalen van teksten.
src\Flags.cs                      Tekent de vlaggen in de taalkeuze.
src\talen\*.json                  Vertalingen per taal: Nederlandse tekst en de vertaling.
src\talen\changelog.<taal>.md     De changelog per taal; wordt ook in de exe ingebouwd.
src\Profiles.cs                    Kant-en-klare sets knoppen per soort werk.
src\StartWindow.cs                 Vraag bij de eerste start en bij Opnieuw beginnen.
src\StartSelfTest.cs               Ontwikkelhulp: test daarvan, onderdeel van "--selftest-language".
src\LanguageSelfTest.cs           Ontwikkelhulp: "--selftest-language <bestand>" (testmap).
src\CommandSearch.cs              Zoeken in alle commands en mappen.
src\FillIn.cs                     Invulvelden {vraag:Naam} en het venster dat de waarden vraagt.
src\Browsers.cs                   Geïnstalleerde browsers en het openen van een website.
src\Programs.cs                   Geïnstalleerde programma's, hun iconen en het starten ervan.
src\ProgramPicker.cs              Keuzelijst met zoekveld voor programma's in de command-editor.
src\Rdp.cs                        RDP-opties, parameters voor mstsc en het tijdelijke .rdp-bestand.
src\RichText.cs                   Opmaak van standaardteksten: tekstvak, klembord (HTML) en invullen.
src\RdpCsv.cs                     Servers uit een CSV-bestand lezen en het venster daarvoor.
src\RdpSelfTest.cs                Ontwikkelhulp: "--selftest-rdp <bestand>".
src\LastUsed.cs                   Laatst gebruikte command en de plek daarvan in het wiel.
src\FontList.cs                   Lettertypes die gewone letters tonen, voor de keuzelijst.
src\Backups.cs                    Back-ups van de commands en het venster om er een terug te zetten.
src\Dialog.cs                     Meldingen en vragen in de stijl van de app.
src\ChangelogWindow.cs            Venster "What's new?" met de changelog.
src\GuideWindow.cs                Venster "Handleiding" met de pagina's en teksten.
src\guide\*.png                   Schermafbeeldingen voor de handleiding (licht en donker).
src\AboutWindow.cs                Venster "About": versie, licentie en updates.
src\LicenseWindow.cs              Venster met de licentie en de vraag om akkoord.
src\Screens.cs                    Aangesloten beeldschermen en de keuze waar het wiel opent.
src\WindowSelfTest.cs             Ontwikkelhulp: "--selftest-window <bestand>".
src\WheelSelfTest.cs              Ontwikkelhulp: "--selftest-wheel <bestand>".
src\CommandEditorWindow.cs        Grafische command-editor (methode, snelheid, sneltoets).
src\SettingsWindow.cs             Instellingenvenster (blijft open na opslaan).
src\Ui.cs                         Gedeelde vormgeving (licht/donker) en voettekst.
src\Look.cs                       Huisstijl: afgeschuinde kaders, zijpaneel, eigen titelbalk, lettertypes.
src\Fonts\                        Lettertypes Chakra Petch en Inter, met hun licentie.
src\KeyboardEmulator.cs           Toetsenbord-emulatie met scancodes en snelheden.
src\InputSender.cs                Venster op de voorgrond, klikken, typen/plakken.
src\TerminalLauncher.cs           Opent PowerShell met een command erin (rechtsklik).
src\TerminalSelfTest.cs           Ontwikkelhulp: "--selftest-terminal <bestand>" en "--selftest-wt <bestand>".
src\Updater.cs                    Zoekt, downloadt en controleert updates.
src\UpdateWindow.cs               Vraag om bij te werken, met "Niet meer vragen".
src\UpdateSelfTest.cs             Ontwikkelhulp: "--selftest-update <bestand>".
src\RoosWorksReporting.cs         Verstuurt gebruiksberichten en foutmeldingen.
src\UsageReporting.cs             Uitleg, installatienummer en naam van Windows voor die berichten.
src\BugReportWindow.cs            Venster "Fout melden".
src\ReportingSelfTest.cs          Ontwikkelhulp: "--selftest-reporting <bestand>" (testmap).
src\TypingGuard.cs                annuleer-sneltoets tijdens het typen.
src\SelfTest.cs                   ontwikkelhulp, "--selftest <bestand>" test typen/annuleren.
src\ClickTargetPicker.cs          "Klik om te plakken" (kruisdraden-overlay).
src\Themes.cs                     De stijlen van het wiel en de neonkleuren.
src\Config.cs                     Instellingen en commands (incl. methode/snelheid/sneltoets).
src\DefaultCommands.cs            Standaardset commands (incl. Klembord typen).
src\Hotkey.cs                     Sneltoetsen: parsen/weergeven en registratie (meerdere).
src\TrayIcon.cs                   Icoon en menu in het systeemvak.
src\Native.cs                     Windows API-aanroepen.
src\PreviewRenderer.cs            Ontwikkelhulp: "--render <map>" maakt PNG's,
                                  "--render-guide src\guide" die voor de handleiding,
                                  "--render-language <map> <taalcode>" alle vensters in die taal.
src\tools\talen\                  Controleert vertalingen en maakt of leest een nakijklijst (TXT of Excel).
src\tools\publish-update.ps1      Zet een nieuwe versie klaar in de map updates.
src\tools\test-license.ps1        Test de licentievraag met de echte vensters (testmap).
src\tools\test-reporting.ps1      Test wanneer er berichten gaan, met de echte vensters (testmap).
src\tools\make-icon.ps1           Maakt wheel.ico opnieuw aan.

Programma    : %LOCALAPPDATA%\Programs\Roos Works Command Wheel
Instellingen : %APPDATA%\Roos Works Command Wheel\settings.json
Commands     : %APPDATA%\Roos Works Command Wheel\commands.json
Back-ups     : %APPDATA%\Roos Works Command Wheel\backups
Laatst gebr. : %APPDATA%\Roos Works Command Wheel\last-used.json
Akkoord      : %APPDATA%\Roos Works Command Wheel\license.json

Opnieuw bouwen (in de map src; verhoog eerst <Version> in RoosWorksCommandWheel.csproj):
  dotnet publish -c Release -o ..\app

EEN UPDATE UITBRENGEN VIA GITHUB
--------------------------------
Broncode en updates staan samen in de openbare repo roos-works/command-wheel.
1. Verhoog <Version> in src\RoosWorksCommandWheel.csproj, vul CHANGELOG.md en
   src\talen\changelog.<taal>.md aan en bouw opnieuw.
2. src\tools\publish-update.ps1 (haalt de punten voor de updatemelding uit de changelogs)
3. Commit en push naar main. Daarna zien gebruikers de update, tot ongeveer 5 minuten later.
De repo moet openbaar blijven en mag niet hernoemd worden: het adres zit in elke exe. Ook de map
"updates" en de branch "main" moeten zo blijven heten. Wie in de repo kan schrijven, kan software
bij alle gebruikers installeren.