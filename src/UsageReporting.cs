using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace CommandWiel;

/// <summary>Gebruiksberichten en foutmeldingen van deze app: de uitleg, het installatienummer en wat er wordt meegestuurd.</summary>
internal static class UsageReporting
{
    public const string AppName = "command-wheel";



    static readonly string[] Source =
    {
        L.Mark("Roos Works Command Wheel stuurt een klein gebruiksbericht naar de ontwikkelaar, Roos Works (roos-works.com), bij het starten en daarna elke 24 uur zolang het draait. Dit hoort bij de app en kan niet uit."),
        L.Mark("Een bericht bevat de naam en versie van de app, de naam en versie van je besturingssysteem en een willekeurig nummer dat bij deze installatie hoort. We bewaren die samen met de datum. We gebruiken ze alleen om te zien hoeveel installaties actief zijn en welke versies in gebruik zijn."),
        L.Mark("Een bericht bevat niet je naam, computernaam, bestanden, instellingen of wat je in de app doet. Berichten gaan via Cloudflare, dat daarbij je IP-adres ziet. Wij bewaren geen IP-adressen."),
        L.Mark("We bewaren de berichten en hebben geen vaste datum om ze te verwijderen, zodat we kunnen zien hoe het gebruik van de app door de jaren heen verandert."),
        L.Mark("Een foutmelding wordt alleen verstuurd als je op Versturen drukt. Daarin staan de tekst die je hebt getypt en de versies van de app en je besturingssysteem. Ook foutmeldingen bewaren we, dus zet er geen persoonsgegevens in die we niet mogen bewaren."),
    };

    public static IEnumerable<string> Paragraphs => Source.Select(s => L.T(s));

    /// <summary>Voor het akkoord: wijzigt de uitleg, dan wordt er opnieuw om akkoord gevraagd. Los van de gekozen taal.</summary>
    internal static string SourceText => string.Join("\n", Source);

    public static string Version => Setup.CurrentVersionText;
    static string? _os;
    public static string Os => _os ??= ReadOs();

    static RoosWorksReporting? _reporting;
    static RoosWorksReporting Reporting => _reporting ??= new RoosWorksReporting(AppName, Version, Os);

    /// <summary>Bij elke start, nadat de gebruiker akkoord is.</summary>
    public static void Start()
    {
        if (Setup.IsTestMode && !RoosWorksReporting.Address.IsLoopback) return; // een test mag nooit meetellen in de echte cijfers
        // Zonder bewaard nummer niets sturen: elke start zou dan als nieuwe installatie tellen.
        if (InstallId() is { } id) Reporting.StartCheckins(id);
    }

    public static void Stop() { _reporting?.Dispose(); _reporting = null; }

    public static System.Threading.Tasks.Task<SendResult> SendBugReportAsync(string text, System.Threading.CancellationToken cancel) =>
        Reporting.SendBugReportAsync(text, cancel);

    // ---- Installatienummer (eigen bestand, zodat het nooit meegaat met instellingen of een export) ----

    sealed class State { public Guid Install { get; set; } }

    static string DefaultPath => Path.Combine(ConfigStore.Dir, "installation.json");

    internal static Guid? InstallId(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            if (JsonSerializer.Deserialize<State>(File.ReadAllText(path), ConfigStore.Json) is { } s && s.Install != Guid.Empty) return s.Install;
        }
        catch (Exception ex) when (ex is JsonException or FileNotFoundException or DirectoryNotFoundException) { /* nog geen nummer of onleesbaar: nieuw */ }
        catch { return null; }
        try
        {
            var id = Guid.NewGuid();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(new State { Install = id }, ConfigStore.Json));
            return id;
        }
        catch { return null; }
    }

    /// <summary>Bij het verwijderen van de app, ook als de instellingen bewaard blijven.</summary>
    public static void DeleteInstallId() { try { File.Delete(DefaultPath); } catch { } }

    // ---- Besturingssysteem ---------------------------------------------------------------------

    static string ReadOs()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            return OsName(key?.GetValue("ProductName") as string, (key?.GetValue("DisplayVersion") ?? key?.GetValue("ReleaseId")) as string, Environment.OSVersion.Version.Build);
        }
        catch { return OsName(null, null, Environment.OSVersion.Version.Build); }
    }

    /// <summary>Alleen naam en versie, zoals "Windows 11 25H2"; geen editie. In het register heet Windows 11 nog "Windows 10".</summary>
    internal static string OsName(string? product, string? display, int build)
    {
        var server = Regex.Match(product ?? "", @"^Windows Server \d{4}( R2)?");
        string name = server.Success ? server.Value : (product ?? "").StartsWith("Windows Server") ? "Windows Server" : build >= 22000 ? "Windows 11" : "Windows 10";
        return Regex.IsMatch(display ?? "", @"^[A-Za-z0-9]{1,10}$") ? $"{name} {display}" : name;
    }
}
