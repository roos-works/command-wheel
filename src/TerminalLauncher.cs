using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace CommandWiel;

/// <summary>
/// Opent een nieuw PowerShell-venster met een command erin (rechtsklik in het wiel). Het command gaat bij het starten
/// mee in plaats van dat het getypt wordt: Windows staat typen in een administratorvenster niet toe.
/// </summary>
internal static class TerminalLauncher
{
    const string Cursor = "{cursor}";
    const string ReadLine = "[Microsoft.PowerShell.PSConsoleReadLine]";

    /// <summary>Opent het venster. False = de gebruiker heeft de UAC-vraag geweigerd.</summary>
    public static bool Open(string command, bool admin, bool execute)
    {
        try
        {
            Process.Start(StartInfo(command, admin, execute))?.Dispose();
            return true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) // ERROR_CANCELLED
        {
            return false;
        }
    }

    static string PowerShellExe => Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
    static string WindowsTerminalExe =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\wt.exe");

    internal static ProcessStartInfo StartInfo(string command, bool admin, bool execute) =>
        StartInfo(command, admin, execute, terminal: (admin || App.IsElevated) && UseWindowsTerminal());

    /// <summary>
    /// Een gewoon venster zet Windows zelf in Terminal, maar een administratorvenster niet: daarvoor starten we Terminal zelf.
    /// Niet als de gebruiker in Windows de oude console als standaard koos, of als UAC een ander account gebruikt
    /// (Terminal is per account geïnstalleerd en zou dan niet starten).
    /// </summary>
    static bool UseWindowsTerminal() => File.Exists(WindowsTerminalExe) && !OldConsolePreferred() && Native.ElevatesWithOwnAccount();

    static bool OldConsolePreferred()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Console\%%Startup");
            return string.Equals(key?.GetValue("DelegationTerminal") as string, "{B23D10C0-E52E-411E-9D5B-C09FDF709C7D}", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    internal static ProcessStartInfo StartInfo(string command, bool admin, bool execute, bool terminal)
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string script = BuildScript(command, execute);
        var psi = new ProcessStartInfo(terminal ? WindowsTerminalExe : PowerShellExe) { UseShellExecute = true, WorkingDirectory = home };
        if (admin) psi.Verb = "runas";
        // Terminal leest ; als scheiding tussen tabbladen en geeft aanhalingstekens niet betrouwbaar door. Daarom gaat het
        // script daar gecodeerd mee (de gewone -EncodedCommand van PowerShell). "-w -1" = altijd een eigen venster.
        string[] args = terminal
            ? new[] { "-w", "-1", "new-tab", "-d", home, PowerShellExe, "-NoLogo", "-NoExit", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(script)) }
            : new[] { "-NoLogo", "-NoExit", "-Command", script };
        foreach (var a in args) psi.ArgumentList.Add(a);
        return psi;
    }

    /// <summary>Script dat het command klaarzet achter de prompt, of het toont en direct uitvoert.</summary>
    internal static string BuildScript(string command, bool execute)
    {
        string text = command.Replace("\r\n", "\n").TrimEnd('\n');
        int cursor = text.IndexOf(Cursor, StringComparison.OrdinalIgnoreCase);
        if (cursor >= 0)
        {
            text = text.Remove(cursor, Cursor.Length);
            execute = false; // er moet nog iets ingevuld worden
        }
        string q = Quote(text);

        if (execute)
            return $"$c = {q}; Write-Host ((prompt) + $c); try {{ {ReadLine}::AddToHistory($c) }} catch {{ }}; Invoke-Expression $c";

        // De regel-editor van PowerShell kan pas iets invoegen als hij op invoer wacht: dat meldt OnIdle.
        string insert = $"{ReadLine}::Insert({q})" + (cursor >= 0 ? $"; {ReadLine}::SetCursorPosition({cursor})" : "");
        return "Import-Module PSReadLine -ErrorAction SilentlyContinue; " +
               $"if ('Microsoft.PowerShell.PSConsoleReadLine' -as [type]) {{ Register-EngineEvent -SourceIdentifier PowerShell.OnIdle -MaxTriggerCount 1 -SupportEvent -Action {{ {insert} }} }} " +
               $"else {{ Write-Host {q} }}"; // zonder regel-editor: tonen, zodat je het kunt kopiëren
    }

    /// <summary>PowerShell-tekst tussen enkele aanhalingstekens. Ook de typografische varianten tellen voor PowerShell als aanhalingsteken.</summary>
    internal static string Quote(string s)
    {
        var sb = new StringBuilder("'");
        foreach (char c in s)
        {
            sb.Append(c);
            if (c is '\'' or '\u2018' or '\u2019' or '\u201A' or '\u201B') sb.Append(c);
        }
        return sb.Append('\'').ToString();
    }
}
