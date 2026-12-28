using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;

namespace CommandWiel;

/// <summary>Inhoud van version.json op de updateserver.</summary>
internal sealed class UpdateManifest
{
    public string? Version { get; set; }
    public string? File { get; set; }
    public string? Sha256 { get; set; }
    /// <summary>Nederlands; versies tot en met 1.19.0 kennen alleen dit veld.</summary>
    public List<string>? Notes { get; set; }
    /// <summary>Dezelfde punten per taalcode (sinds 1.19.1).</summary>
    public Dictionary<string, List<string>>? NotesByLanguage { get; set; }
}

internal sealed record UpdateInfo(Version Version, string File, string Sha256, IReadOnlyList<string> Notes);

/// <summary>
/// Kijkt op de updateserver of er een nieuwere versie is en downloadt die. Daarbij worden geen gegevens verstuurd;
/// het zijn gewone downloads via https. Installeren doet de nieuwe versie zelf ("--apply-update").
/// </summary>
internal static class Updater
{
    /// <summary>
    /// Map in de openbare GitHub-repo met version.json en de exe (https, met / op het eind). Zit vast in elke uitgegeven exe: niet hernoemen.
    /// Leeg = updates staan uit: de app zoekt niets en de knoppen zijn verborgen.
    /// </summary>
    internal static string BaseUrl = "https://raw.githubusercontent.com/roos-works/command-wheel/main/updates/";
    public static bool Enabled => BaseUrl.Length > 0;

    public const string ApplyArgument = "--apply-update";
    const string TempPrefix = "RoosWorksCommandWheel-update-";
    const string ExeName = "Roos Works Command Wheel.exe";

    static readonly HttpClient Http = Create();

    static HttpClient Create()
    {
        var http = new HttpClient(new HttpClientHandler { DefaultProxyCredentials = CredentialCache.DefaultCredentials })
        {
            Timeout = TimeSpan.FromSeconds(60), MaxResponseContentBufferSize = 200 * 1024 * 1024,
        };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Roos-Works-Command-Wheel");
        return http;
    }

    /// <summary>De gepubliceerde versie. Gooit een exception met een leesbare melding als dat niet lukt.</summary>
    public static async Task<UpdateInfo> GetLatestAsync()
    {
        string json;
        try { json = await Http.GetStringAsync(BaseUrl + "version.json"); }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            throw new InvalidOperationException(L.T("er zijn nog geen updates gepubliceerd."));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new InvalidOperationException(L.T("De updateserver is niet bereikbaar. Controleer je internetverbinding."));
        }
        return Parse(json);
    }

    internal static UpdateInfo Parse(string json)
    {
        UpdateManifest? m;
        try { m = JsonSerializer.Deserialize<UpdateManifest>(json.TrimStart('\uFEFF'), ConfigStore.Json); }
        catch (JsonException) { m = null; }
        if (m == null || !System.Version.TryParse(m.Version, out var v) ||
            // Alleen een gewone bestandsnaam: het manifest mag niet naar een andere plek verwijzen.
            m.File is not { Length: > 4 } file || !file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
            !file.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_') ||
            m.Sha256 is not { Length: 64 } sha || !sha.All(char.IsAsciiHexDigit))
            throw new InvalidOperationException(L.T("de versiegegevens van de update zijn ongeldig."));
        return new UpdateInfo(Normalize(v), file, sha,
            (m.NotesByLanguage?.GetValueOrDefault(L.Code) ?? m.Notes ?? new()).Where(n => !string.IsNullOrWhiteSpace(n)).Take(8).ToList());
    }

    static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    public static bool IsNewer(UpdateInfo info) => info.Version > Setup.CurrentVersion;

    /// <summary>Downloadt de nieuwe exe naar een eigen tijdelijke map en controleert inhoud en versie.</summary>
    public static async Task<string> DownloadAsync(UpdateInfo info)
    {
        byte[] data;
        try { data = await Http.GetByteArrayAsync(BaseUrl + info.File); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new InvalidOperationException(L.T("De update kon niet worden gedownload. Probeer het later opnieuw."));
        }
        if (!string.Equals(Convert.ToHexString(SHA256.HashData(data)), info.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(L.T("De gedownloade update is beschadigd en wordt niet gebruikt. Probeer het later opnieuw."));

        string dir = Path.Combine(Path.GetTempPath(), TempPrefix + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string exe = Path.Combine(dir, ExeName);
        await File.WriteAllBytesAsync(exe, data);

        // Zou de verkeerde exe gepubliceerd zijn, dan bleef het programma elke keer opnieuw om bijwerken vragen.
        if (!System.Version.TryParse(FileVersionInfo.GetVersionInfo(exe).FileVersion, out var v) || Normalize(v) != info.Version)
        {
            Directory.Delete(dir, true);
            throw new InvalidOperationException(L.T("De gepubliceerde update klopt niet (ander versienummer) en wordt niet gebruikt."));
        }
        return exe;
    }

    /// <summary>Start de nieuwe versie, die ons afsluit, zichzelf installeert en daarna opstart.</summary>
    public static void Launch(string exe) => Process.Start(new ProcessStartInfo(exe, ApplyArgument)
    {
        UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe)!,
    });

    /// <summary>Ruimt downloads van eerdere updates op.</summary>
    public static void CleanUp()
    {
        try
        {
            foreach (var d in Directory.GetDirectories(Path.GetTempPath(), TempPrefix + "*"))
                try { Directory.Delete(d, true); } catch { /* nog in gebruik: volgende keer */ }
        }
        catch { }
    }

    // ---- Overgeslagen versie (eigen bestand, los van de instellingen) ---------------------------

    sealed class State { public string? SkippedVersion { get; set; } }

    static string StatePath => Path.Combine(ConfigStore.Dir, "updates.json");

    public static bool IsSkipped(UpdateInfo info) => IsSkipped(info, StatePath);
    public static void Skip(UpdateInfo info, bool skip) => Skip(info, skip, StatePath);

    internal static bool IsSkipped(UpdateInfo info, string path)
    {
        try { return JsonSerializer.Deserialize<State>(File.ReadAllText(path), ConfigStore.Json)?.SkippedVersion == info.Version.ToString(3); }
        catch { return false; }
    }

    internal static void Skip(UpdateInfo info, bool skip, string path)
    {
        try
        {
            if (!skip && !File.Exists(path)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(new State { SkippedVersion = skip ? info.Version.ToString(3) : null }, ConfigStore.Json));
        }
        catch { /* niet fataal: dan wordt het later nog eens gevraagd */ }
    }
}
