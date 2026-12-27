using System;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace CommandWiel;

/// <summary>
/// Ontwikkelhulp: test installeren/verwijderen in een aparte testmap en testregistersleutel.
/// Alleen actief met omgevingsvariabele COMMANDWIEL_TEST_ROOT en argument --selftest-setup.
/// Schrijft het resultaat naar %COMMANDWIEL_TEST_ROOT%\selftest.txt.
/// </summary>
internal static class SetupSelfTest
{
    public static int Run()
    {
        var log = new StringBuilder();
        bool ok = true;
        void Check(string what, bool cond) { log.AppendLine($"{(cond ? "OK  " : "FOUT")}  {what}"); ok &= cond; }

        try
        {
            log.AppendLine($"Versie: {Setup.CurrentVersionText}");
            Check("Nog niet geïnstalleerd", !Setup.IsInstalled);

            // Nep RSH Command Wheel ernaast: dat is een ander programma en moet blijven staan
            string testRoot = Environment.GetEnvironmentVariable("COMMANDWIEL_TEST_ROOT")!;
            string otherExe = Path.Combine(testRoot, "Programs", "RSH Command Wheel", "RSH Command Wheel.exe"), otherLink = Path.Combine(testRoot, "RSH Command Wheel.lnk");
            bool OtherIntact() => File.Exists(otherExe) && File.ReadAllText(otherExe) == "nep" && File.Exists(otherLink);
            Directory.CreateDirectory(Path.GetDirectoryName(otherExe)!);
            File.WriteAllText(otherExe, "nep");
            File.WriteAllText(otherLink, "nep");
            Check("RSH Command Wheel telt niet als installatie", !Setup.IsInstalled);

            // Oude exe en een los bestand van v1.4 of ouder: moeten vervangen en opgeruimd worden
            Directory.CreateDirectory(Setup.InstallDir);
            File.WriteAllText(Setup.InstalledExe, "oud");
            File.WriteAllText(Path.Combine(Setup.InstallDir, "Roos Works Command Wheel.dll"), "oud");

            log.AppendLine("      Gestart als: " + Path.GetFileName(Environment.ProcessPath));
            Setup.Install(startMenu: true, desktop: true);
            Check("Exe gekopieerd", File.ReadAllBytes(Setup.InstalledExe).AsSpan().SequenceEqual(File.ReadAllBytes(Environment.ProcessPath!)));
            Check("Geen andere bestanden in installatiemap", Directory.GetFiles(Setup.InstallDir).Length == 1);
            Check("Draaiend exemplaar herkend onder elke naam", new[] { "Roos Works Command Wheel", "Roos-Works-Command-Wheel-1.9.1", "Roos Works Command Wheel (1)" }
                .All(Setup.IsOurProcessName) && !Setup.IsOurProcessName("powershell") && !Setup.IsOurProcessName("RSH Command Wheel") && !Setup.IsOurProcessName("RSH-Command-Wheel-1.18.2"));
            Check("Geregistreerde versie = huidige", Setup.InstalledVersion?.ToString(3) == Setup.CurrentVersionText);
            using (var key = Registry.CurrentUser.OpenSubKey(Setup.UninstallKeyPath))
            {
                Check("UninstallString aanwezig", (key?.GetValue("UninstallString") as string)?.Contains("--uninstall") == true);
                Check("DisplayIcon aanwezig", key?.GetValue("DisplayIcon") is string);
                log.AppendLine("      EstimatedSize KB: " + key?.GetValue("EstimatedSize"));
            }
            Check("Startmenu-snelkoppeling", File.Exists(Setup.StartMenuShortcut));
            Check("Bureaublad-snelkoppeling", File.Exists(Setup.DesktopShortcut));

            // Update (opnieuw installeren) moet gewoon overschrijven
            Setup.Install(startMenu: false, desktop: false);
            Check("Update overschrijft zonder fout", File.Exists(Setup.InstalledExe));

            Setup.Uninstall(keepSettings: true);
            Check("Registratie verwijderd", Registry.CurrentUser.OpenSubKey(Setup.UninstallKeyPath) == null);
            Check("Snelkoppelingen verwijderd", !File.Exists(Setup.StartMenuShortcut) && !File.Exists(Setup.DesktopShortcut));
            Check("Niet meer geïnstalleerd", !Setup.IsInstalled);
            Check("RSH Command Wheel is ongemoeid", OtherIntact());
            log.AppendLine("      (programmamap wordt na afsluiten van dit proces verwijderd)");
        }
        catch (Exception ex)
        {
            ok = false;
            log.AppendLine("UITZONDERING: " + ex);
        }

        string root = Environment.GetEnvironmentVariable("COMMANDWIEL_TEST_ROOT")!;
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "selftest.txt"), log.ToString());
        return ok ? 0 : 1;
    }
}
