using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace CommandWiel;

/// <param name="Name">Naam zoals Windows hem kent; die staat ook in commands.json, zodat een set op een andere pc werkt.</param>
/// <param name="PrivateFlag">Parameter voor een privévenster, of null als we die van deze browser niet kennen.</param>
internal sealed record Browser(string Name, string Exe, string? PrivateFlag);

/// <summary>Geïnstalleerde browsers en het openen van een website (knop "Website").</summary>
internal static class Browsers
{
    /// <summary>De browsers die zich bij Windows hebben aangemeld, op naam. Internet Explorer opent toch Edge en doet niet mee.</summary>
    public static List<Browser> All()
    {
        var found = new Dictionary<string, Browser>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
            foreach (var path in new[] { @"Software\Clients\StartMenuInternet", @"Software\WOW6432Node\Clients\StartMenuInternet" })
            {
                try
                {
                    using var key = root.OpenSubKey(path);
                    foreach (var id in key?.GetSubKeyNames() ?? Array.Empty<string>())
                    {
                        using var b = key!.OpenSubKey(id);
                        using var open = b?.OpenSubKey(@"shell\open\command");
                        if (ExeFrom(open?.GetValue("") as string) is not { } exe || !File.Exists(exe)) continue;
                        if (Path.GetFileName(exe).Equals("iexplore.exe", StringComparison.OrdinalIgnoreCase)) continue;
                        string name = b!.GetValue("") is string { Length: > 0 } n ? n : id;
                        found.TryAdd(name, new Browser(name, exe, PrivateFlag(exe)));
                    }
                }
                catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
            }
        return found.Values.OrderBy(b => b.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>De standaardbrowser, of null als die niet te bepalen is.</summary>
    public static Browser? Default(List<Browser> all)
    {
        uint size = 1024;
        var sb = new StringBuilder((int)size);
        if (AssocQueryString(0, 2 /* ASSOCSTR_EXECUTABLE */, "https", "open", sb, ref size) != 0) return null;
        string exe = sb.ToString();
        if (all.Find(b => b.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase)) is { } known) return known;
        return PrivateFlag(exe) is { } flag && File.Exists(exe) ? new Browser(Path.GetFileNameWithoutExtension(exe), exe, flag) : null;
    }

    internal static string? ExeFrom(string? command)
    {
        command = command?.Trim();
        if (string.IsNullOrEmpty(command)) return null;
        if (command[0] == '"') return command.IndexOf('"', 1) is > 1 and var end ? command[1..end] : null;
        int at = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return at < 0 ? null : command[..(at + 4)];
    }

    static string? PrivateFlag(string exe) => Path.GetFileName(exe).ToLowerInvariant() switch
    {
        "msedge.exe" => "--inprivate",
        "firefox.exe" or "librewolf.exe" or "waterfox.exe" => "-private-window",
        "chrome.exe" or "brave.exe" or "vivaldi.exe" or "chromium.exe" => "--incognito",
        "opera.exe" or "launcher.exe" => "--private",
        _ => null,
    };

    /// <summary>Maakt er een volledig adres van (https als er niets voor staat), of null als het geen webadres is.</summary>
    public static string? Normalize(string? address)
    {
        address = address?.Trim();
        if (string.IsNullOrEmpty(address)) return null;
        if (!address.Contains("://")) address = "https://" + address;
        // Alleen websites: file: en eigen protocollen zouden ook programma's kunnen starten.
        return Uri.TryCreate(address, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) && uri.Host.Length > 0
            ? uri.AbsoluteUri : null;
    }

    /// <summary>Is dit een bruikbaar adres, ook als er invulvelden in staan?</summary>
    public static bool IsValid(string? address) => address != null && Normalize(FillIn.Apply(address, _ => "1")) != null;

    /// <summary>
    /// Zet een ingevulde waarde om voor in een webadres. In de naam van de server blijft hij zoals getypt (bv. server:8443);
    /// daarna worden spaties, &amp; en dergelijke gecodeerd, anders zouden ze het adres veranderen.
    /// </summary>
    public static string Encode(string before, string value)
    {
        int scheme = before.IndexOf("://", StringComparison.Ordinal);
        string rest = scheme < 0 ? before : before[(scheme + 3)..];
        if (rest.IndexOfAny(new[] { '/', '?', '#' }) < 0) return value;
        return rest.IndexOfAny(new[] { '?', '#' }) >= 0
            ? Uri.EscapeDataString(value)
            : string.Join("/", value.Split('/').Select(Uri.EscapeDataString));
    }

    public static void Open(CommandItem item)
    {
        var all = All();
        Process.Start(StartInfo(item, all, Default(all)))?.Dispose();
    }

    internal static ProcessStartInfo StartInfo(CommandItem item, List<Browser> all, Browser? standard)
    {
        string url = Normalize(item.Command) ?? throw new InvalidOperationException(L.F($"'{item.Command}' is geen geldig webadres."));
        // Een browser die er niet (meer) is, bijvoorbeeld in een set van een collega: dan de standaardbrowser.
        var chosen = string.IsNullOrEmpty(item.Browser) ? null : all.Find(b => b.Name.Equals(item.Browser, StringComparison.OrdinalIgnoreCase));
        bool priv = item.Private == true;
        if (chosen == null && !priv) return new ProcessStartInfo(url) { UseShellExecute = true };

        var browser = chosen ?? standard;
        // Niet stilletjes in een gewoon venster openen als er om privé is gevraagd.
        if (priv && browser?.PrivateFlag == null)
            throw new InvalidOperationException(L.F($"{browser?.Name ?? L.T("De standaardbrowser")} kan niet met een privévenster worden geopend. Kies bij deze knop een andere browser."));
        var psi = new ProcessStartInfo(browser!.Exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(browser.Exe)! };
        if (priv) psi.ArgumentList.Add(browser.PrivateFlag!);
        psi.ArgumentList.Add(url);
        return psi;
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    static extern int AssocQueryString(uint flags, int str, string assoc, string? extra, StringBuilder output, ref uint size);
}
