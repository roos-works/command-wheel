using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace CommandWiel;

/// <summary>
/// Ontwikkelhulp: "Roos Works Command Wheel.exe --selftest-update &lt;bestand&gt;" test het zoeken en downloaden van updates
/// tegen een webservertje op deze pc. Er wordt niets geïnstalleerd en de echte updateserver wordt niet benaderd.
/// </summary>
internal static class UpdateSelfTest
{
    public static async Task<int> RunAsync(string outFile)
    {
        var log = new StringBuilder();
        bool ok = true;
        void Check(string what, bool cond) { log.AppendLine($"{(cond ? "OK  " : "MIS ")}  {what}"); ok &= cond; }
        async Task<string?> Error(Func<Task> action) { try { await action(); return null; } catch (InvalidOperationException ex) { return ex.Message; } }

        byte[] exe = File.ReadAllBytes(Environment.ProcessPath!);
        string sha = Convert.ToHexString(SHA256.HashData(exe)).ToLowerInvariant();
        string mine = Setup.CurrentVersionText;
        string Manifest(string version, string file = "nieuw.exe", string? hash = null) =>
            $"{{\"version\":\"{version}\",\"file\":\"{file}\",\"sha256\":\"{hash ?? sha}\",\"notes\":[\"Eerste\",\"Tweede\"]}}";

        string? current = null;
        using var server = new HttpListener();
        string url = $"http://localhost:{Random.Shared.Next(20000, 60000)}/";
        server.Prefixes.Add(url);
        server.Start();
        _ = Task.Run(async () =>
        {
            while (server.IsListening)
            {
                HttpListenerContext c;
                try { c = await server.GetContextAsync(); } catch { return; }
                byte[]? body = c.Request.Url!.AbsolutePath switch
                {
                    "/version.json" when current != null => Encoding.UTF8.GetBytes("\uFEFF" + current),
                    "/nieuw.exe" => exe,
                    _ => null,
                };
                c.Response.StatusCode = body == null ? 404 : 200;
                if (body != null) c.Response.OutputStream.Write(body);
                c.Response.Close();
            }
        });
        string real = Updater.BaseUrl;
        Check("Updatebron is leeg of een eigen https-map", real == "" || real.StartsWith("https://") && real.EndsWith("/") && !real.Contains("RSHICT", StringComparison.OrdinalIgnoreCase));
        Updater.BaseUrl = url;

        Check("Lege repo geeft een nette melding", (await Error(() => Updater.GetLatestAsync()))?.Contains("nog geen updates") == true);
        current = Manifest("99.0.0");
        var newer = await Updater.GetLatestAsync();
        Check("Nieuwere versie wordt herkend", Updater.IsNewer(newer) && newer.Notes.Count == 2);
        string translated = Manifest("99.0.0").Replace("\"notes\"", "\"notesByLanguage\":{\"en\":[\"First\"]},\"notes\"");
        L.Set("en");
        Check("Punten in de taal van de app", Updater.Parse(translated).Notes is ["First"]);
        Check("Oud manifest zonder vertaling: Nederlandse punten", Updater.Parse(Manifest("99.0.0")).Notes.Count == 2);
        L.Set("de");
        Check("Ontbrekende taal: Nederlandse punten", Updater.Parse(translated).Notes.Count == 2);
        L.Set("nl");
        Check("Zelfde versie is geen update", !Updater.IsNewer(Updater.Parse(Manifest(mine))));
        Check("Oudere versie is geen update", !Updater.IsNewer(Updater.Parse(Manifest("1.0"))));
        Check("1.10 is nieuwer dan 1.9", Updater.Parse(Manifest("1.10")).Version > Updater.Parse(Manifest("1.9.0")).Version);

        foreach (var (what, json) in new[]
                 {
                     ("Pad in bestandsnaam", Manifest("99.0", "../x.exe")), ("Andere website", Manifest("99.0", "https://x.nl/x.exe")),
                     ("Ander bestandstype", Manifest("99.0", "x.bat")), ("Ongeldige controlecode", Manifest("99.0", hash: "abc")), ("Geen json", "<html>"),
                 })
            Check(what + " wordt geweigerd", await Error(() => Task.Run(() => Updater.Parse(json))) != null);

        var same = Updater.Parse(Manifest(mine));
        string file = await Updater.DownloadAsync(same);
        Check("Download is gelijk aan het origineel", Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))).Equals(sha, StringComparison.OrdinalIgnoreCase));
        Check("Beschadigde download wordt geweigerd", (await Error(() => Updater.DownloadAsync(same with { Sha256 = new string('0', 64) })))?.Contains("beschadigd") == true);
        Check("Exe met ander versienummer wordt geweigerd", (await Error(() => Updater.DownloadAsync(newer)))?.Contains("versienummer") == true);
        Updater.CleanUp();
        Check("Tijdelijke download wordt opgeruimd", !File.Exists(file));

        string state = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
        Check("Standaard is niets overgeslagen", !Updater.IsSkipped(newer, state));
        Updater.Skip(newer, true, state);
        Check("Vinkje slaat precies deze versie over", Updater.IsSkipped(newer, state));
        Check("Een volgende versie wordt wel weer gemeld", !Updater.IsSkipped(newer with { Version = new Version(99, 1, 0) }, state));
        Updater.Skip(newer, false, state);
        Check("Vinkje uitzetten werkt", !Updater.IsSkipped(newer, state));
        File.Delete(state);

        server.Stop();
        Check("Geen verbinding geeft een nette melding", (await Error(() => Updater.GetLatestAsync()))?.Contains("niet bereikbaar") == true);
        Updater.BaseUrl = real;
        File.WriteAllText(outFile, log.ToString());
        return ok ? 0 : 1;
    }
}
