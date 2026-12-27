using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace CommandWiel;

/// <summary>Ontwikkelhulp: "--selftest-rdp &lt;bestand&gt;" controleert de parameters, het .rdp-bestand en het lezen van CSV. Er wordt geen verbinding gemaakt.</summary>
internal static class RdpSelfTest
{
    public static int Run(string outFile)
    {
        var log = new StringBuilder();
        bool ok = true;
        void Check(string what, bool cond, string detail = "") { log.AppendLine($"{(cond ? "OK  " : "MIS ")}  {what}{(cond ? "" : "  " + detail)}"); ok &= cond; }
        try { Hosts(Check); Connect(Check); Csv(Check); Folders(Check); }
        catch (Exception ex) { log.AppendLine("FOUT  " + ex); ok = false; }
        File.WriteAllText(outFile, log.ToString());
        return ok ? 0 : 1;
    }

    static CommandItem Item(string host, RdpOptions? o = null) => new() { Label = "Test", Action = CommandItem.RdpAction, Command = host, Rdp = o };

    static void Hosts(Action<string, bool, string> check)
    {
        foreach (var (host, expected) in new (string, string?)[]
        {
            ("srv01", "srv01"), (" srv-dc01.contoso.com ", "srv-dc01.contoso.com"), ("srv01:3390", "srv01:3390"), ("10.0.0.5", "10.0.0.5"), ("10.0.0.5:3390", "10.0.0.5:3390"),
            ("srv_01", "srv_01"), ("::1", "[::1]"), ("[fe80::1]:3390", "[fe80::1]:3390"), ("[fe80::1]", "[fe80::1]"), ("srv01.", "srv01."),
            ("", null), ("srv 01", null), ("srv01 /shadow:1", null), ("srv01:0", null), ("srv01:99999", null), ("srv01:rdp", null), ("srv01\"", null), ("srv01\r\nx", null), ("/admin", null), ("[srv01]", null), ("https://srv01", null),
        })
            check($"Server '{host.Replace("\r\n", "\\n")}'", Rdp.Normalize(host) == expected, Rdp.Normalize(host) ?? "ongeldig");
        check("Server met invulveld", Rdp.IsValid("{vraag:Server}") && Rdp.IsValid("{vraag:Server}.contoso.com:{vraag:Poort=3389}") && !Rdp.IsValid("srv {vraag:Server}"), "");
    }

    static void Connect(Action<string, bool, string> check)
    {
        void Args(string what, RdpOptions? o, string expected)
        {
            string got = string.Join(" ", Rdp.Arguments(Item("srv01:3390", o), null));
            check("Parameters: " + what, got == expected, got);
        }
        Args("alleen de server", null, "/v:srv01:3390");
        Args("volledig scherm", new() { Screen = RdpScreen.FullScreen }, "/v:srv01:3390 /f");
        Args("alle schermen", new() { Screen = RdpScreen.AllScreens }, "/v:srv01:3390 /multimon");
        Args("venster", new() { Screen = RdpScreen.Window, Height = 1000 }, "/v:srv01:3390 /w:1600 /h:1000");
        Args("alles", new() { Gateway = "gw.contoso.com", AdminSession = true, Prompt = true, Protection = RdpProtection.RemoteGuard }, "/v:srv01:3390 /g:gw.contoso.com /admin /remoteGuard /prompt");
        Args("Restricted Admin", new() { Protection = RdpProtection.RestrictedAdmin }, "/v:srv01:3390 /restrictedAdmin");

        var full = new RdpOptions
        {
            Extra = RdpExtra.Options, Screen = RdpScreen.AllScreens, Gateway = "gw.contoso.com", AdminSession = true, User = "CONTOSO\\jan\r\nremoteapplicationmode:i:1", Clipboard = false, Drives = true, Sound = RdpSound.Off,
        };
        string text = Rdp.FileText(Item("srv01", full));
        var lines = text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        check(".rdp-bestand", lines.SequenceEqual(new[]
        {
            "full address:s:srv01", "screen mode id:i:2", "use multimon:i:1", "username:s:CONTOSO\\janremoteapplicationmode:i:1", "redirectclipboard:i:0", "drivestoredirect:s:*", "redirectprinters:i:0", "audiomode:i:2",
            "gatewayhostname:s:gw.contoso.com", "gatewayusagemethod:i:1", "gatewayprofileusagemethod:i:1",
        }), text);
        check(".rdp-bestand gaat voor de parameters", string.Join(" ", Rdp.Arguments(Item("srv01", full), "x.rdp")) == "x.rdp /admin", "");
        check(".rdp-bestand standaard: klembord aan, de rest uit", Rdp.FileText(Item("srv01")).Contains("redirectclipboard:i:1\r\ndrivestoredirect:s:\r\nredirectprinters:i:0\r\naudiomode:i:0"), "");

        string root = Path.Combine(Path.GetTempPath(), "rwcw-rdp-" + Guid.NewGuid().ToString("N"));
        try
        {
            var named = Item("srv01", full);
            named.Label = "Klant: A/B <x>";
            string first = Rdp.WriteTemp(named, root);
            check("Tijdelijk bestand heet naar de knop", Path.GetFileName(first) == "RDP Klant AB x.rdp" && File.ReadAllText(first) == Rdp.FileText(named), first);
            Directory.SetCreationTimeUtc(Path.GetDirectoryName(first)!, DateTime.UtcNow.AddDays(-2));
            string second = Rdp.WriteTemp(named, root);
            check("Oude tijdelijke bestanden worden opgeruimd", !File.Exists(first) && File.Exists(second), "");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }

        bool refused = false;
        try { Rdp.Open(Item("srv01 /shadow:1")); } catch (InvalidOperationException) { refused = true; }
        check("Ongeldige server wordt geweigerd", refused, "");
        var fileButton = new CommandItem { Action = CommandItem.RdpAction, Rdp = new() { Extra = RdpExtra.File, File = @"C:\Windows\System32\calc.exe" } };
        refused = false;
        try { Rdp.Open(fileButton); } catch (InvalidOperationException) { refused = true; }
        check("Alleen .rdp-bestanden", refused, "");

        var item = Item("srv01", full);
        var back = JsonSerializer.Deserialize<CommandItem>(JsonSerializer.Serialize(item, ConfigStore.Json), ConfigStore.Json)!;
        check("Bewaren en teruglezen", back.Rdp == full && back.SameAction(item), "");
        check("Kopie staat los", item.DeepClone().Rdp == full && !ReferenceEquals(item.DeepClone().Rdp, full), "");
        check("Zonder opties staat er niets extra's in het bestand", !JsonSerializer.Serialize(Item("srv01"), ConfigStore.Json).Contains("\"rdp\":"), "");
        check("Rechtsklik doet niets extra's", !item.CanRightClick && item.IsExecutable, "");
        check("Zoeken op servernaam", CommandSearch.Find(new[] { item }, "srv01").Count == 1, "");
    }

    static void Csv(Action<string, bool, string> check)
    {
        string Show(RdpCsv.Result r) => string.Join(" / ", r.Servers.Select(s => $"{s.Name}={s.Host}{(s.Folder == null ? "" : " in " + s.Folder)}"));
        void Reads(string what, string csv, string expected, int skipped = 0)
        {
            var r = RdpCsv.Parse(csv);
            check("CSV: " + what, Show(r) == expected && r.Skipped.Count == skipped, Show(r) + " | " + string.Join("; ", r.Skipped));
        }
        Reads("puntkomma's", "Name;Host;Folder\r\nDC;srv01;Contoso\r\n", "DC=srv01 in Contoso");
        Reads("komma's en poort", "host,port\nsrv01,3390\nsrv02,3389\nsrv03,", "srv01=srv01:3390 / srv02=srv02 / srv03=srv03");
        Reads("tabs", "naam\tserver\nDC\tsrv01", "DC=srv01");
        Reads("aanhalingstekens", "Name,Host\n\"A, \"\"B\"\"\nC\",srv01\n", "A, \"B\"\nC=srv01");
        Reads("sep= van Excel", "sep=;\r\nName;Host\r\nDC, 1;srv01", "DC, 1=srv01");
        Reads("Get-ADComputer", "#TYPE Microsoft.ActiveDirectory.Management.ADComputer\r\n\"DistinguishedName\",\"DNSHostName\",\"Enabled\",\"Name\",\"ObjectClass\"\r\n\"CN=SRV01,DC=contoso,DC=com\",\"srv01.contoso.com\",\"True\",\"SRV01\",\"computer\"\r\n\"CN=SRV02,DC=contoso,DC=com\",,\"True\",\"SRV02\",\"computer\"", "SRV01=srv01.contoso.com / SRV02=SRV02");
        Reads("lijst zonder kopje", "srv01\nsrv02\n\n", "srv01=srv01 / srv02=srv02");
        Reads("andere taal", "Bezeichnung;Rechner;Ordner\nx;srv01;Kunde", "srv01=srv01 in Kunde");
        Reads("spatie in kolomnaam en fouten", "Computer Name;Gateway\nsrv01;\nsrv 02;\n;\nsrv03;a b\nsrv04;gw", "srv01=srv01 / srv04=srv04", skipped: 2);
        var example = RdpCsv.Parse(RdpCsv.Example());
        check("CSV: eigen voorbeeldbestand", example.Servers.Count == 3 && example.Skipped.Count == 0 && example.Servers[0].Admin && example.Servers[1] is { Host: "10.0.0.20:3390", User: @"CONTOSO\admin" } && example.Servers[2].Gateway == "gateway.fabrikam.com", Show(example));
        foreach (var bad in new[] { "", "Kleur;Prijs\nrood;1", "Host\n", "Host;Name\na b;x" })
        {
            bool refused = false;
            try { RdpCsv.Parse(bad); } catch (InvalidDataException) { refused = true; }
            check($"CSV: '{bad.Replace("\n", "\\n")}' wordt geweigerd", refused, "");
        }
        string file = Path.GetTempFileName();
        try
        {
            foreach (var enc in new Encoding[] { new UTF8Encoding(true), new UTF8Encoding(false), Encoding.Latin1, Encoding.Unicode })
            {
                File.WriteAllBytes(file, enc.GetPreamble().Concat(enc.GetBytes("Name;Host\nCaf\u00E9;srv01")).ToArray());
                check("CSV: codering " + enc.WebName, RdpCsv.Read(file).Servers[0].Name == "Caf\u00E9", RdpCsv.Read(file).Servers[0].Name);
            }
        }
        finally { File.Delete(file); }
    }

    static void Folders(Action<string, bool, string> check)
    {
        RdpCsv.Server S(int i, string? folder = null, string? user = null) => new("srv" + i.ToString("000"), "srv" + i.ToString("000"), folder, user, null, null, false);
        int Deepest(List<CommandItem> l) => l.Count == 0 ? 0 : Math.Max(l.Count, l.Where(i => i.IsGroup).Select(i => Deepest(i.Items!)).DefaultIfEmpty(0).Max());
        foreach (int count in new[] { 1, 10, 11, 100, 101, 1234 })
        {
            var f = RdpCsv.Build(Enumerable.Range(1, count).Select(i => S(i)), false, Array.Empty<CommandItem>(), 10, out _)!;
            var all = App.AllItems(new[] { f }).Where(i => i.IsRdp).Select(i => i.Label).ToList();
            check($"{count} servers passen in ringen van 10", all.Count == count && all.SequenceEqual(all.OrderBy(x => x.Length).ThenBy(x => x, StringComparer.Ordinal)) && Deepest(f.Items!) <= 10, $"{all.Count}, {Deepest(f.Items!)}");
        }
        var big = RdpCsv.Build(Enumerable.Range(1, 101).Select(i => S(i)), false, Array.Empty<CommandItem>(), 10, out _)!;
        check("Submappen heten naar de eerste en laatste", big.Items![0].Label == "srv001 – srv100" && big.Items[0].Items![1].Label == "srv011 – srv020", big.Items[0].Label);
        var known = new[] { Item("SRV002") };
        var mixed = RdpCsv.Build(new[] { S(1, "Zeta", "jan"), S(2), S(3, "Alfa"), S(4, "zeta"), S(5), S(5) }, false, known, 10, out int duplicates)!;
        check("Mappen op naam, daarna losse servers; dubbele overgeslagen", string.Join(",", mixed.Items!.Select(i => i.Label)) == "Alfa,Zeta,srv005" && mixed.Items![1].Items!.Count == 2 && duplicates == 2, string.Join(",", mixed.Items!.Select(i => i.Label)));
        check("Gebruikersnamen alleen op verzoek", mixed.Items![1].Items![0].Rdp == null
            && RdpCsv.Build(new[] { S(1, null, "jan") }, true, known, 10, out _)!.Items![0].Rdp is { Extra: RdpExtra.Options, User: "jan" }, "");
        check("Niets nieuws: geen map", RdpCsv.Build(new[] { S(2) }, false, known, 10, out _) == null, "");
    }
}
