using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Microsoft.Win32;

namespace CommandWiel;

/// <summary>
/// Installatie per gebruiker (geen administratorrechten nodig):
/// programma in %LOCALAPPDATA%\Programs\Roos Works Command Wheel, registratie in HKCU\...\Uninstall zodat het
/// in Windows bij "Apps" staat en verwijderd kan worden. Instellingen blijven in %APPDATA%\Roos Works Command Wheel.
/// </summary>
internal static class Setup
{
    const string AppName = "Roos Works Command Wheel";
    // Testmodus (alleen voor ontwikkeling): alles in een aparte map en registersleutel.
    internal static readonly string? TestRoot = Environment.GetEnvironmentVariable("COMMANDWIEL_TEST_ROOT");
    static string UninstallKey => @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + (TestRoot == null ? "RoosWorksCommandWheel" : "RoosWorksCommandWheel-Test");
    public static readonly string ExitEventName = @"Local\RoosWorksCommandWheel.Exit" + (TestRoot == null ? "" : "-Test");

    public static string InstallDir =>
        Path.Combine(TestRoot ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppName);
    public static string InstalledExe => Path.Combine(InstallDir, AppName + ".exe");
    public static string StartMenuShortcut =>
        Path.Combine(TestRoot ?? Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk");
    public static string DesktopShortcut =>
        Path.Combine(TestRoot != null ? Path.Combine(TestRoot, "Desktop") : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk");
    public static bool IsTestMode => TestRoot != null;
    public static string UninstallKeyPath => UninstallKey;

    public static Version CurrentVersion
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0);
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }
    }

    public static string CurrentVersionText => CurrentVersion.ToString(3);

    public static bool RunningFromInstallDir =>
        string.Equals(Path.GetFullPath(AppContext.BaseDirectory).TrimEnd('\\'),
                      Path.GetFullPath(InstallDir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    /// <summary>Geïnstalleerde versie, of null als Roos Works Command Wheel niet (meer) geïnstalleerd is.</summary>
    public static Version? InstalledVersion
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(UninstallKey);
                if (key?.GetValue("DisplayVersion") is not string s || !File.Exists(InstalledExe)) return null;
                return Version.TryParse(s, out var v) ? v : null;
            }
            catch { return null; }
        }
    }

    public static bool IsInstalled => InstalledVersion != null;

    // ---- Andere exemplaren afsluiten -----------------------------------------------------

    /// <summary>Andere draaiende exemplaren, ook als de exe onder de downloadnaam (met streepjes en versie) is gestart.</summary>
    public static System.Collections.Generic.List<Process> OtherInstances() => Process.GetProcesses()
        .Where(p => p.Id != Environment.ProcessId && IsOurProcessName(p.ProcessName) && (TestRoot == null || IsInTestRoot(p))).ToList();

    /// <summary>Een test mag het echte, draaiende programma van de gebruiker nooit afsluiten.</summary>
    static bool IsInTestRoot(Process p)
    {
        try { return p.MainModule?.FileName.StartsWith(TestRoot!, StringComparison.OrdinalIgnoreCase) == true; }
        catch { return false; }
    }

    internal static bool IsOurProcessName(string name) =>
        name.Replace('-', ' ').StartsWith(AppName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Sluit alle andere draaiende Roos Works Command Wheel-processen: eerst netjes via een signaal (v1.3+),
    /// daarna geforceerd. Geeft een foutmelding terug als dat niet lukt (bv. een exemplaar als administrator).
    /// </summary>
    public static string? CloseOtherInstances()
    {
        var others = OtherInstances();
        if (others.Count == 0) return null;

        try
        {
            if (EventWaitHandle.TryOpenExisting(ExitEventName, out var ev)) { ev.Set(); ev.Dispose(); }
        }
        catch { /* bv. geen rechten: hieronder geforceerd */ }

        foreach (var p in others)
        {
            try
            {
                if (!p.WaitForExit(3000))
                {
                    p.Kill();
                    p.WaitForExit(3000);
                }
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                if (!p.HasExited)
                    return L.T("Roos Works Command Wheel draait nog (waarschijnlijk als administrator) en kon niet automatisch worden " +
                           "afgesloten. Sluit het via het icoon in het systeemvak en probeer het opnieuw.");
            }
        }
        Thread.Sleep(200); // bestanden vrijgeven
        return null;
    }

    // ---- Installeren / bijwerken -----------------------------------------------------------

    public static void Install(bool startMenu, bool desktop)
    {
        Directory.CreateDirectory(InstallDir);

        if (!RunningFromInstallDir)
        {
            // De eigen exe kopiëren, hoe het gedownloade bestand ook heet (bv. "Roos-Works-Command-Wheel-1.9.2.exe" of "... (1).exe").
            // Eerst ernaast zetten en dan pas vervangen: gaat het mis, dan blijft de oude versie staan.
            string temp = InstalledExe + ".new";
            CopyWithRetry(Environment.ProcessPath!, temp);
            Retry(() => File.Move(temp, InstalledExe, overwrite: true));

            // Vanaf v1.5 is het één exe: losse bestanden van een oudere installatie opruimen.
            foreach (var old in Directory.GetFiles(InstallDir, AppName + ".*"))
                if (!string.Equals(old, InstalledExe, StringComparison.OrdinalIgnoreCase))
                    try { File.Delete(old); } catch { }
        }
        long sizeKb = Directory.GetFiles(InstallDir).Sum(f => new FileInfo(f).Length) / 1024;
        using (var key = Registry.CurrentUser.CreateSubKey(UninstallKey))
        {
            key.SetValue("DisplayName", AppName);
            key.SetValue("DisplayVersion", CurrentVersionText);
            key.SetValue("Publisher", AppName);
            key.SetValue("DisplayIcon", InstalledExe + ",0");
            key.SetValue("InstallLocation", InstallDir);
            key.SetValue("UninstallString", $"\"{InstalledExe}\" --uninstall");
            key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
            key.SetValue("EstimatedSize", (int)sizeKb, RegistryValueKind.DWord);
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }

        if (startMenu) CreateShortcut(StartMenuShortcut);
        if (desktop) CreateShortcut(DesktopShortcut);
        // Bestaande snelkoppelingen bijwerken (bij een update).
        if (!startMenu && File.Exists(StartMenuShortcut)) CreateShortcut(StartMenuShortcut);
        if (!desktop && File.Exists(DesktopShortcut)) CreateShortcut(DesktopShortcut);
    }

    static void CopyWithRetry(string from, string to) => Retry(() => File.Copy(from, to, overwrite: true));

    static void Retry(Action action)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { action(); return; }
            catch (IOException) when (attempt < 10) { Thread.Sleep(200); }
            catch (UnauthorizedAccessException) when (attempt < 10) { Thread.Sleep(200); }
        }
    }

    static void CreateShortcut(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var type = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("WScript.Shell ontbreekt");
        dynamic shell = Activator.CreateInstance(type)!;
        dynamic link = shell.CreateShortcut(path);
        link.TargetPath = InstalledExe;
        link.WorkingDirectory = InstallDir;
        link.IconLocation = InstalledExe + ",0";
        link.Description = L.T("Roos Works Command Wheel – commands kiezen met een selectiewiel");
        link.Save();
    }

    public static void LaunchInstalled(string args = "")
    {
        Process.Start(new ProcessStartInfo(InstalledExe, args) { UseShellExecute = true, WorkingDirectory = InstallDir });
    }

    // ---- Verwijderen -------------------------------------------------------------------------

    public static void Uninstall(bool keepSettings)
    {
        try { File.Delete(StartMenuShortcut); } catch { }
        try { File.Delete(DesktopShortcut); } catch { }
        if (!IsTestMode) StartupHelper.Remove();
        try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); } catch { }

        UsageReporting.DeleteInstallId(); // ook als de instellingen blijven
        if (!keepSettings && !IsTestMode)
        {
            try { Directory.Delete(ConfigStore.Dir, recursive: true); } catch { }
        }

        // De programmamap bevat ons eigen (draaiende) exe: laat een verborgen opdracht hem na afloop opruimen.
        if (Directory.Exists(InstallDir))
        {
            // Wacht tot dit proces afgesloten is en verwijder dan de map.
            string dir = InstallDir.Replace("'", "''");
            string ps = $"Wait-Process -Id {Environment.ProcessId} -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 500; " +
                        $"Remove-Item -LiteralPath '{dir}' -Recurse -Force -ErrorAction SilentlyContinue";
            Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -NonInteractive -WindowStyle Hidden -Command \"{ps}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                WorkingDirectory = Path.GetTempPath(),
            });
        }
    }
}
