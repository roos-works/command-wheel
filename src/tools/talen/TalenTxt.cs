using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>De nakijklijst als tekstbestand: Nederlands met de vertaling eronder. De vertaling wordt in het bestand zelf aangepast.</summary>
static partial class Talen
{
    static bool IsTxt(string file) => file.EndsWith(".txt", StringComparison.OrdinalIgnoreCase);

    static readonly Dictionary<string, string> Screens = new()
    {
        ["SettingsWindow"] = "Instellingen", ["CommandEditorWindow"] = "Commands bewerken", ["GuideWindow"] = "Handleiding", ["WheelWindow"] = "Het wiel",
        ["WheelControl"] = "Het wiel (midden)", ["App"] = "Meldingen", ["Backups"] = "Back-ups", ["AboutWindow"] = "About", ["ChangelogWindow"] = "What's new?",
        ["DefaultCommands"] = "Standaardknoppen", ["Themes"] = "Stijlen en kleuren", ["SetupWindow"] = "Installeren en verwijderen", ["Setup"] = "Installeren (fouten)",
        ["TrayIcon"] = "Menu in het systeemvak", ["UpdateWindow"] = "Venster voor updates", ["Updater"] = "Updates (fouten)", ["LicenseWindow"] = "Licentie", ["Dialog"] = "Vragen",
        ["Screens"] = "Beeldschermen", ["Browsers"] = "Browsers", ["Programs"] = "Programma's", ["ProgramPicker"] = "Programma kiezen", ["FillIn"] = "Invulvelden",
        ["KeyboardEmulator"] = "Typsnelheid", ["ClickTargetPicker"] = "Plek aanklikken", ["Config"] = "Bestanden (fouten)",
    };

    /// <summary>Eén regel per tekst: nieuwe regels als ⏎.</summary>
    static string Line(string text) => text.Replace("\n", "⏎").Trim(' ');

    /// <summary>De betekenis van een woord (programma|Verwijderen) komt er tussen haakjes achter.</summary>
    static string DutchLine(string key) =>
        Regex.Match(key, @"^([a-z]+)\|(.*)$", RegexOptions.Singleline) is { Success: true } m ? $"{Line(m.Groups[2].Value)} [{m.Groups[1].Value}]" : Line(key);

    /// <summary>Mail en Word maken er graag andere aanhalingstekens, puntjes en spaties van; daar niet op afkeuren.</summary>
    static string Loose(string s) => Regex.Replace(s.Replace('\u2019', '\'').Replace('\u2018', '\'').Replace('\u201C', '"').Replace('\u201D', '"')
        .Replace("...", "…").Replace('\u00A0', ' '), @"\s+", " ").Trim();

    static void ExportTxt(string src, string code, string file)
    {
        var map = Load(src, code);
        var sb = new StringBuilder();
        string name = code switch { "en" => "Engels", "en-US" => "Amerikaans Engels", "de" => "Duits", "fr" => "Frans", "es" => "Spaans", _ => code }, tag = code.ToUpperInvariant();
        sb.AppendLine($"ROOS WORKS COMMAND WHEEL - TEKSTEN IN HET {name.ToUpperInvariant()}").AppendLine(new string('=', 60)).AppendLine()
          .AppendLine($"Boven staat steeds het Nederlands (NL), daaronder het {name} ({tag}).").AppendLine()
          .AppendLine($"- Verbeter alleen de tekst achter {tag}. Is de regel goed, laat hem dan zo staan.")
          .AppendLine("- Verander niets aan de regels met NL. Daarmee wordt de tekst teruggevonden.")
          .AppendLine("- Laat {0}, {1}, {cursor} en {vraag:...} staan. Daar vult het programma iets in, zoals een naam of getal.")
          .AppendLine("  Verplaatsen binnen de zin mag. Bij {vraag:Computernaam} mag je het deel na de dubbele punt vertalen.")
          .AppendLine("- Laat ook ⏎ staan (nieuwe regel) en tekens als ✓, ⚠ en ●.")
          .AppendLine("- Tussen [haakjes] achter het Nederlands staat waar het over gaat. Dat hoort niet bij de tekst.")
          .AppendLine("- Houd het kort: veel teksten staan op een knop.")
          .AppendLine("- Bewaar het bestand als gewone tekst (.txt).");
        var seen = new Dictionary<string, string>();
        string part = null;
        int n = 0;
        foreach (var (key, f) in Keys(src))
        {
            string dutch = DutchLine(key), screen = Path.GetFileNameWithoutExtension(f), text = Line(map.GetValueOrDefault(key, ""));
            if (!seen.TryAdd(Loose(dutch), text))
            {
                if (seen[Loose(dutch)] != text) throw new InvalidOperationException($"twee teksten zien er hetzelfde uit maar zijn anders vertaald: {dutch}");
                continue;
            }
            if (part != screen) sb.AppendLine().AppendLine().AppendLine($"----- {Screens.GetValueOrDefault(part = screen, screen)} -----");
            sb.AppendLine().AppendLine("NL:  " + dutch).AppendLine($"{tag}: {text}");
            n++;
        }
        File.WriteAllText(file, sb.ToString().Replace("\r\n", "\n").Replace("\n", "\r\n"), new UTF8Encoding(true));
        Console.WriteLine($"{n} teksten naar {file}");
    }

    static int ImportTxt(string src, string code, string file)
    {
        string all;
        try { all = new UTF8Encoding(false, true).GetString(File.ReadAllBytes(file)); }
        catch (DecoderFallbackException) { throw new InvalidDataException("het bestand is niet als UTF-8 opgeslagen"); }
        var keys = Keys(src).Select(k => k.Key).ToLookup(k => Loose(DutchLine(k)));
        var map = Load(src, code);
        int found = 0, changed = 0, bad = 0;
        string dutch = null, better = null;

        void Take()
        {
            if (dutch == null) return;
            string d = dutch, b = better;
            dutch = better = null;
            void Skip(string why) { Console.WriteLine($"  overgeslagen, {why}: {d}  =>  {b}"); bad++; }
            if (!keys.Contains(Loose(d))) { Skip("het Nederlands bestaat niet (meer) of is aangepast"); return; }
            found++;
            if (string.IsNullOrWhiteSpace(b)) { Skip("er staat geen vertaling"); return; }
            foreach (var key in keys[Loose(d)])
            {
                string now = map.GetValueOrDefault(key, "");
                if (Loose(Line(now)) == Loose(b)) continue;
                // Spaties aan de rand horen bij de zin en staan niet in de lijst.
                string text = (key.StartsWith(' ') ? " " : "") + Regex.Replace(b.Trim(), " *⏎ *", "\n") + (key.EndsWith(' ') ? " " : "");
                if (Marks(key) != Marks(text) || key.Count(c => c == '\n') != text.Count(c => c == '\n')) { Skip("invulplekken als {0} of ⏎ kloppen niet"); return; }
                map[key] = text;
                changed++;
                Console.WriteLine($"  {Line(now)}  =>  {Line(text)}");
            }
        }

        foreach (var raw in all.Replace("\r\n", "\n").Split('\n'))
        {
            string line = raw.Trim().TrimStart('\uFEFF');
            var start = Regex.Match(line, $@"^(NL|{code})\s*:\s*(.*)$", RegexOptions.IgnoreCase);
            if (start.Success && start.Groups[1].Value.Equals("NL", StringComparison.OrdinalIgnoreCase)) { Take(); dutch = start.Groups[2].Value; }
            else if (start.Success) better = start.Groups[2].Value;
            else if (line.Length == 0 || line.StartsWith("-----")) { if (better != null) Take(); }
            else if (better != null) better += " " + line; // regel die door een mailprogramma is afgebroken
            else if (dutch != null) dutch += " " + line;
        }
        Take();
        Save(src, code, map);
        Console.WriteLine($"{found} teksten gelezen, {changed} aangepast, {bad} overgeslagen");
        return bad == 0 ? 0 : 1;
    }
}
