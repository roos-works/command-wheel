using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace CommandWiel;

public enum RdpScreen { FullScreen, AllScreens, Window }
public enum RdpProtection { RestrictedAdmin, RemoteGuard }
/// <summary>Options = tijdelijk .rdp-bestand met extra opties, File = een bestaand .rdp-bestand openen.</summary>
public enum RdpExtra { Options, File }
public enum RdpSound { Local, Remote, Off }

/// <summary>Opties van een RDP-knop. Alles is null zolang het niet is aangepast, zodat commands.json klein blijft.</summary>
public sealed record RdpOptions
{
    /// <summary>null = zoals ingesteld in Extern bureaublad zelf.</summary>
    public RdpScreen? Screen { get; set; }
    public int? Width { get; set; }
    public int? Height { get; set; }
    public bool? AdminSession { get; set; }
    /// <summary>Altijd om aanmeldgegevens vragen.</summary>
    public bool? Prompt { get; set; }
    public RdpProtection? Protection { get; set; }
    public string? Gateway { get; set; }

    /// <summary>null = zonder .rdp-bestand; dan toont Windows geen beveiligingswaarschuwing.</summary>
    public RdpExtra? Extra { get; set; }
    public string? User { get; set; }
    /// <summary>null = aan.</summary>
    public bool? Clipboard { get; set; }
    public bool? Drives { get; set; }
    public bool? Printers { get; set; }
    /// <summary>null = op deze pc.</summary>
    public RdpSound? Sound { get; set; }
    public string? File { get; set; }

    [JsonIgnore] public bool IsEmpty => this == new RdpOptions();
}

/// <summary>
/// De knop "RDP": verbinden via mstsc.exe, de client van Windows. De basisopties gaan als parameter mee. Alleen de extra opties hebben een
/// .rdp-bestand nodig; daarbij toont Windows sinds april 2026 elke keer een waarschuwing, en staat delen uit tot je het daarin aanvinkt.
/// </summary>
internal static class Rdp
{
    public const int DefaultWidth = 1600, DefaultHeight = 900, MinSize = 200, MaxSize = 8192; // grenzen van het .rdp-bestand
    const string TempFolder = "RoosWorksCommandWheel-rdp";
    static readonly Regex Name = new(@"^[\p{L}\p{N}]([\p{L}\p{N}._-]*[\p{L}\p{N}_])?\.?$", RegexOptions.CultureInvariant);

    /// <summary>De server zoals mstsc hem wil hebben (naam, IPv4 of [IPv6], eventueel met :poort), of null als het geen server is.</summary>
    public static string? Normalize(string? host)
    {
        host = host?.Trim();
        if (string.IsNullOrEmpty(host)) return null;
        string port = "";
        if (IPAddress.TryParse(host, out var ip) && ip.AddressFamily == AddressFamily.InterNetworkV6 && host[0] != '[') return $"[{host}]";
        int at = host.LastIndexOf(':');
        if (at >= 0 && !host.EndsWith(']'))
        {
            port = host[(at + 1)..];
            host = host[..at];
            if (!port.All(char.IsAsciiDigit) || !int.TryParse(port, out int n) || n is < 1 or > 65535) return null;
            port = ":" + n;
        }
        if (host.Length > 2 && host[0] == '[' && host[^1] == ']')
            return IPAddress.TryParse(host[1..^1], out var six) && six.AddressFamily == AddressFamily.InterNetworkV6 ? host + port : null;
        return host.Length <= 255 && Name.IsMatch(host) ? host + port : null;
    }

    /// <summary>Ook goed als er nog invulvelden in staan.</summary>
    public static bool IsValid(string? host) => host != null && Normalize(FillIn.Apply(host, _ => "1")) != null;

    static bool SizeOk(int? size) => size is null or (>= MinSize and <= MaxSize);

    /// <summary>Wat er aan deze knop nog ontbreekt, of null als hij compleet is.</summary>
    public static string? Problem(CommandItem it)
    {
        var o = it.Rdp;
        if (it.IsRdpFile) return string.IsNullOrWhiteSpace(o!.File) ? L.T("nog geen .rdp-bestand gekozen") : IsRdpPath(o.File) ? null : L.T("geen .rdp-bestand");
        if (string.IsNullOrWhiteSpace(it.Command)) return L.T("nog geen server ingevuld");
        if (!IsValid(it.Command)) return L.T("geen geldige servernaam");
        if (!string.IsNullOrWhiteSpace(o?.Gateway) && Normalize(o.Gateway) == null) return L.T("geen geldige gateway");
        if (o?.Screen == RdpScreen.Window && !(SizeOk(o.Width) && SizeOk(o.Height))) return L.T("geen geldige venstergrootte");
        return null;
    }

    static bool IsRdpPath(string path) => Programs.Expand(path).EndsWith(".rdp", StringComparison.OrdinalIgnoreCase);

    // ---- Verbinden ---------------------------------------------------------------------------

    /// <summary>De parameters voor mstsc. Bij een .rdp-bestand staan scherm en gateway daarin.</summary>
    internal static List<string> Arguments(CommandItem it, string? file)
    {
        var o = it.Rdp ?? new RdpOptions();
        if (it.IsRdpFile) return new() { file! };
        var args = new List<string>();
        if (file != null) args.Add(file);
        else
        {
            args.Add("/v:" + Normalize(it.Command));
            if (!string.IsNullOrWhiteSpace(o.Gateway)) args.Add("/g:" + Normalize(o.Gateway));
            switch (o.Screen)
            {
                case RdpScreen.FullScreen: args.Add("/f"); break;
                case RdpScreen.AllScreens: args.Add("/multimon"); break;
                case RdpScreen.Window: args.Add($"/w:{o.Width ?? DefaultWidth}"); args.Add($"/h:{o.Height ?? DefaultHeight}"); break;
            }
        }
        if (o.AdminSession == true) args.Add("/admin");
        if (o.Protection == RdpProtection.RestrictedAdmin) args.Add("/restrictedAdmin");
        if (o.Protection == RdpProtection.RemoteGuard) args.Add("/remoteGuard");
        if (o.Prompt == true) args.Add("/prompt");
        return args;
    }

    /// <summary>Inhoud van het tijdelijke .rdp-bestand.</summary>
    internal static string FileText(CommandItem it)
    {
        var o = it.Rdp ?? new RdpOptions();
        var lines = new List<string> { "full address:s:" + Normalize(it.Command) };
        switch (o.Screen)
        {
            case RdpScreen.FullScreen: lines.Add("screen mode id:i:2"); lines.Add("use multimon:i:0"); break;
            case RdpScreen.AllScreens: lines.Add("screen mode id:i:2"); lines.Add("use multimon:i:1"); break;
            case RdpScreen.Window:
                lines.Add("screen mode id:i:1");
                lines.Add($"desktopwidth:i:{o.Width ?? DefaultWidth}");
                lines.Add($"desktopheight:i:{o.Height ?? DefaultHeight}");
                break;
        }
        // Eén regel per instelling: een regeleinde in een (geïmporteerde) waarde mag er geen instelling bij zetten.
        string user = new((o.User ?? "").Where(c => !char.IsControl(c)).ToArray());
        if (user.Trim().Length > 0) lines.Add("username:s:" + user.Trim());
        lines.Add("redirectclipboard:i:" + (o.Clipboard == false ? 0 : 1));
        lines.Add("drivestoredirect:s:" + (o.Drives == true ? "*" : ""));
        lines.Add("redirectprinters:i:" + (o.Printers == true ? 1 : 0));
        lines.Add("audiomode:i:" + (int)(o.Sound ?? RdpSound.Local));
        if (!string.IsNullOrWhiteSpace(o.Gateway))
        {
            lines.Add("gatewayhostname:s:" + Normalize(o.Gateway));
            lines.Add("gatewayusagemethod:i:1");        // altijd gebruiken
            lines.Add("gatewayprofileusagemethod:i:1"); // deze instellingen, niet de standaard
        }
        return string.Join("\r\n", lines) + "\r\n";
    }

    public static void Open(CommandItem it)
    {
        if (Problem(it) is { } problem) throw new InvalidOperationException(problem + ".");
        string? file = null, temp = null;
        if (it.IsRdpFile)
        {
            file = Programs.Expand(it.Rdp!.File!);
            if (Programs.IsMissing(file)) throw new InvalidOperationException(L.F($"{file} staat niet op deze pc."));
        }
        else if (it.Rdp?.Extra == RdpExtra.Options) file = temp = WriteTemp(it, TempRoot);

        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "mstsc.exe")) { UseShellExecute = false };
        foreach (var a in Arguments(it, file)) psi.ArgumentList.Add(a);
        var process = Process.Start(psi);
        if (temp != null && process != null) _ = DeleteAfterAsync(process, temp);
        else process?.Dispose();
    }

    // ---- Tijdelijk bestand ---------------------------------------------------------------------

    static string TempRoot => Path.Combine(Path.GetTempPath(), TempFolder);

    /// <summary>De bestandsnaam komt in de titelbalk van de verbinding: daarom de naam van de knop, in een eigen map.</summary>
    internal static string WriteTemp(CommandItem it, string root)
    {
        CleanUp(root);
        string dir = Path.Combine(root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string name = string.Concat(it.DisplayLabel.Where(c => !Path.GetInvalidFileNameChars().Contains(c))).Trim(' ', '.');
        if (name.Length > 60) name = name[..60].Trim(' ', '.');
        string path = Path.Combine(dir, (name.Length == 0 ? "RDP" : "RDP " + name) + ".rdp");
        System.IO.File.WriteAllText(path, FileText(it), Encoding.Unicode);
        return path;
    }

    static async Task DeleteAfterAsync(Process process, string file)
    {
        using (process) await process.WaitForExitAsync();
        TryDelete(Path.GetDirectoryName(file)!);
    }

    static void TryDelete(string dir)
    {
        try { Directory.Delete(dir, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Er staan servernamen in: ruimt op wat bleef liggen doordat de app eerder stopte dan de verbinding.</summary>
    static void CleanUp(string root)
    {
        if (!Directory.Exists(root)) return;
        foreach (var d in Directory.GetDirectories(root))
            if (Directory.GetCreationTimeUtc(d) < DateTime.UtcNow.AddDays(-1)) TryDelete(d);
    }
}
