using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Vertalingen bijhouden (zie CLAUDE.md):
///   talen check  [src]                    controleert of elke tekst in de code vertaald is; exitcode 1 als er iets mist
///   talen export [src] taal lijst.xlsx    lijst om na te laten kijken: Nederlands, vertaling, lege kolom voor de verbetering
///   talen import [src] taal lijst.xlsx    neemt de ingevulde verbeteringen over
/// Met lijst.txt in plaats van .xlsx: Nederlands met de vertaling eronder (TalenTxt.cs).
/// </summary>
static partial class Talen
{
    /// <summary>Elk bestand in src\talen is een taal.</summary>
    static IEnumerable<string> Codes(string src) => Directory.GetFiles(Path.Combine(src, "talen"), "*.json").Select(Path.GetFileNameWithoutExtension).OrderBy(x => x, StringComparer.Ordinal);
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    static int Main(string[] a)
    {
        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            switch (a.FirstOrDefault())
            {
                case "check" when a.Length == 2: return Check(a[1]);
                case "export" when a.Length == 4 && IsTxt(a[3]): ExportTxt(a[1], a[2], a[3]); return 0;
                case "import" when a.Length == 4 && IsTxt(a[3]): return ImportTxt(a[1], a[2], a[3]);
                case "export" when a.Length == 4: Export(a[1], a[2], a[3]); return 0;
                case "import" when a.Length == 4: return Import(a[1], a[2], a[3]);
            }
            Console.WriteLine("Gebruik: talen check <src> | talen export <src> <taal> <lijst.xlsx> | talen import <src> <taal> <lijst.xlsx>");
            return 2;
        }
        catch (Exception ex) { Console.WriteLine("Fout: " + ex.Message); return 2; }
    }

    // ---- Teksten in de code --------------------------------------------------------------------

    /// <summary>Alle teksten in L.T, L.F en L.Mark, in de volgorde van de code, met het bestand waar ze het eerst staan.</summary>
    static List<(string Key, string File)> Keys(string src)
    {
        var list = new List<(string, string)>();
        var seen = new HashSet<string>();
        foreach (var f in Directory.GetFiles(src, "*.cs").OrderBy(x => x, StringComparer.Ordinal))
        {
            string name = Path.GetFileName(f);
            if (name == "L.cs") continue;
            foreach (var call in CSharpSyntaxTree.ParseText(File.ReadAllText(f)).GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (call.Expression is not MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.Text: "L" } } m) continue;
                if (m.Name.Identifier.Text is not ("T" or "F" or "Mark")) continue;
                var args = call.ArgumentList.Arguments;
                if (Text(args[0].Expression) is not { } key) continue; // een variabele: die tekst staat ergens in L.Mark
                if (seen.Add(key)) list.Add((key, name));
                if (args.Count > 1 && Text(args[1].Expression) is { } context && seen.Add(context + "|" + key)) list.Add((context + "|" + key, name));
            }
        }
        return list;
    }

    static string Text(ExpressionSyntax e)
    {
        switch (e)
        {
            case LiteralExpressionSyntax l when l.IsKind(SyntaxKind.StringLiteralExpression): return l.Token.ValueText;
            case BinaryExpressionSyntax b when b.IsKind(SyntaxKind.AddExpression): return Text(b.Left) is { } x && Text(b.Right) is { } y ? x + y : null;
            case InterpolatedStringExpressionSyntax i:
                int n = 0;
                return string.Concat(i.Contents.Select(c => c is InterpolatedStringTextSyntax t ? t.TextToken.ValueText.Replace("{", "{{").Replace("}", "}}")
                    : $"{{{n++}{((InterpolationSyntax)c).FormatClause}}}"));
            default: return null;
        }
    }

    // ---- Controle ------------------------------------------------------------------------------

    static string PathOf(string src, string code) => Path.Combine(src, "talen", code + ".json");

    static Dictionary<string, string> Load(string src, string code) => !File.Exists(PathOf(src, code)) ? new()
        : JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(PathOf(src, code)));

    static void Save(string src, string code, Dictionary<string, string> map) =>
        File.WriteAllText(PathOf(src, code), JsonSerializer.Serialize(map, Json) + "\n");

    /// <summary>Invulplekken ({0}, {1:0}, {cursor}, {vraag:) en tekens die de code nodig heeft: die moeten in de vertaling hetzelfde zijn.</summary>
    static string Marks(string s) => string.Join(" ", Regex.Matches(s, @"\{[^{}]*\}|\{\{[^{}]*\}\}|[✓⚠●]|%[A-Z]+%").Select(m => m.Value.StartsWith("{vraag") ? "{vraag" : m.Value).OrderBy(x => x, StringComparer.Ordinal));

    static int Check(string src)
    {
        var keys = Keys(src);
        int problems = 0;
        Console.WriteLine($"{keys.Count} teksten in de code");
        foreach (var code in Codes(src))
        {
            var map = Load(src, code);
            var all = keys.Select(k => k.Key).ToHashSet();
            // Een variant zoals en-US bevat alleen wat afwijkt; wat er niet in staat komt uit de taal zelf.
            bool variant = code.Contains('-');
            var missing = variant ? new() : keys.Where(k => !map.TryGetValue(k.Key, out var v) || v.Length == 0).ToList();
            var old = map.Keys.Where(k => !all.Contains(k)).ToList();
            var wrong = map.Where(p => all.Contains(p.Key) && p.Value.Length > 0 && (Marks(p.Key) != Marks(p.Value) || p.Key.Count(c => c == '\n') != p.Value.Count(c => c == '\n')
                || p.Key[0] == ' ' != (p.Value[0] == ' ') || p.Key[^1] == ' ' != (p.Value[^1] == ' '))).ToList();
            Console.WriteLine($"{code}: {missing.Count} ontbreken, {old.Count} niet meer in gebruik, {wrong.Count} met andere invulplekken of spaties");
            foreach (var (k, f) in missing) Console.WriteLine($"  ontbreekt ({f}): {k.Replace("\n", "\\n")}");
            foreach (var k in old) Console.WriteLine($"  vervallen: {k.Replace("\n", "\\n")}");
            foreach (var (k, v) in wrong) Console.WriteLine($"  controleer: {k.Replace("\n", "\\n")}  =>  {v.Replace("\n", "\\n")}");
            problems += missing.Count + old.Count + wrong.Count;
            if (code == "en-US")
            {
                // Nieuwe Engelse tekst met Britse spelling: hoort ook in en-US.json.
                var british = Load(src, "en").Select(p => (p.Key, Text: map.GetValueOrDefault(p.Key, p.Value))).Where(p => British().IsMatch(p.Text)).ToList();
                foreach (var (k, text) in british) Console.WriteLine($"  Britse spelling: {k.Replace("\n", "\\n")}  =>  {text.Replace("\n", "\\n")}");
                problems += british.Count;
            }
        }
        return problems == 0 ? 0 : 1;
    }

    [GeneratedRegex(@"licence|colour|\bgrey|centre|behaviour|favour|honour|catalogue|cancell(ed|ing)|labell|travell|defence|(organ|recogn|custom|minim|maxim|synchron|initial|author|optim|summar)is|analys(e|ed|ing)\b", RegexOptions.IgnoreCase)]
    private static partial Regex British();

    // ---- Lijst om na te kijken -------------------------------------------------------------------

    static readonly XNamespace X = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    static void Export(string src, string code, string file)
    {
        var map = Load(src, code);
        var rows = new List<string[]> { new[] { "Nr", "Waar", "Nederlands", "Vertaling nu", "Verbetering (alleen invullen als het anders moet)" } };
        int n = 0;
        foreach (var (key, f) in Keys(src)) rows.Add(new[] { (++n).ToString(), Path.GetFileNameWithoutExtension(f), key, map.GetValueOrDefault(key, ""), "" });

        XElement Row(string[] cells, int r) => new(X + "row", new XAttribute("r", r), cells.Select((c, i) => new XElement(X + "c",
            new XAttribute("r", $"{(char)('A' + i)}{r}"), new XAttribute("s", r == 1 ? 1 : i == 4 ? 3 : 2), new XAttribute("t", "inlineStr"),
            new XElement(X + "is", new XElement(X + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), c)))));
        var sheet = new XElement(X + "worksheet",
            new XElement(X + "sheetViews", new XElement(X + "sheetView", new XAttribute("workbookViewId", 0),
                new XElement(X + "pane", new XAttribute("ySplit", 1), new XAttribute("topLeftCell", "A2"), new XAttribute("activePane", "bottomLeft"), new XAttribute("state", "frozen")))),
            new XElement(X + "cols", new[] { 6, 22, 60, 60, 60 }.Select((w, i) => new XElement(X + "col", new XAttribute("min", i + 1), new XAttribute("max", i + 1), new XAttribute("width", w), new XAttribute("customWidth", 1)))),
            new XElement(X + "sheetData", rows.Select((r, i) => Row(r, i + 1))),
            new XElement(X + "autoFilter", new XAttribute("ref", $"A1:E{rows.Count}")));
        const string rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships", pack = "http://schemas.openxmlformats.org/package/2006/";
        File.Delete(file);
        using var zip = ZipFile.Open(file, ZipArchiveMode.Create);
        void Part(string name, string xml) { using var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false)); w.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" + xml); }
        Part("[Content_Types].xml", $"<Types xmlns=\"{pack}content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/></Types>");
        Part("_rels/.rels", $"<Relationships xmlns=\"{pack}relationships\"><Relationship Id=\"rId1\" Type=\"{rel}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
        Part("xl/workbook.xml", $"<workbook xmlns=\"{X}\" xmlns:r=\"{rel}\"><sheets><sheet name=\"Teksten\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
        Part("xl/_rels/workbook.xml.rels", $"<Relationships xmlns=\"{pack}relationships\"><Relationship Id=\"rId1\" Type=\"{rel}/worksheet\" Target=\"worksheets/sheet1.xml\"/><Relationship Id=\"rId2\" Type=\"{rel}/styles\" Target=\"styles.xml\"/></Relationships>");
        const string wrap = "<alignment vertical=\"top\" wrapText=\"1\"/>";
        Part("xl/styles.xml", $"<styleSheet xmlns=\"{X}\"><fonts count=\"2\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"11\"/><color rgb=\"FFFFFFFF\"/><name val=\"Calibri\"/></font></fonts>" +
            "<fills count=\"4\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill><fill><patternFill patternType=\"solid\"><fgColor rgb=\"FF2563EB\"/></patternFill></fill><fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFFFFBE6\"/></patternFill></fill></fills>" +
            "<borders count=\"2\"><border><left/><right/><top/><bottom/><diagonal/></border><border><left/><right/><top/><bottom style=\"thin\"><color rgb=\"FFD5D9E0\"/></bottom><diagonal/></border></borders><cellStyleXfs count=\"1\"><xf/></cellStyleXfs>" +
            $"<cellXfs count=\"4\"><xf/><xf fontId=\"1\" fillId=\"2\" applyFont=\"1\" applyFill=\"1\" applyAlignment=\"1\">{wrap}</xf><xf borderId=\"1\" applyBorder=\"1\" applyAlignment=\"1\">{wrap}</xf><xf fillId=\"3\" borderId=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\">{wrap}</xf></cellXfs></styleSheet>");
        Part("xl/worksheets/sheet1.xml", sheet.ToString(SaveOptions.DisableFormatting));
        Console.WriteLine($"{rows.Count - 1} teksten naar {file}");
    }

    static int Import(string src, string code, string file)
    {
        using var zip = ZipFile.OpenRead(file);
        XElement Part(string name) { if (zip.GetEntry(name) is not { } e) return null; using var s = e.Open(); return XElement.Load(s); }
        static string Join(XElement e) => string.Concat(e.Descendants(X + "t").Select(t => t.Value));
        var shared = Part("xl/sharedStrings.xml")?.Elements(X + "si").Select(Join).ToList();
        string Cell(XElement row, char column)
        {
            var c = row.Elements(X + "c").FirstOrDefault(c => ((string)c.Attribute("r"))?.TrimEnd("0123456789".ToCharArray()) == column.ToString());
            if (c == null) return "";
            string text = (string)c.Attribute("t") switch { "s" => shared[(int)c.Element(X + "v")], "inlineStr" => Join(c), _ => (string)c.Element(X + "v") ?? "" };
            return text.Replace("\r\n", "\n");
        }
        var keys = Keys(src).Select(k => k.Key).ToHashSet();
        var map = Load(src, code);
        int changed = 0, bad = 0;
        foreach (var row in Part("xl/worksheets/sheet1.xml").Descendants(X + "row").Skip(1))
        {
            string key = Cell(row, 'C'), better = Cell(row, 'E');
            if (string.IsNullOrWhiteSpace(better)) continue;
            // Spaties aan de rand horen bij de zin en vallen in Excel niet op.
            better = (key.StartsWith(' ') ? " " : "") + better.Trim() + (key.EndsWith(' ') ? " " : "");
            if (!keys.Contains(key)) { Console.WriteLine($"  overgeslagen, tekst bestaat niet meer: {key}"); bad++; continue; }
            if (Marks(key) != Marks(better)) { Console.WriteLine($"  overgeslagen, invulplekken als {{0}} kloppen niet: {key}  =>  {better}"); bad++; continue; }
            if (map.GetValueOrDefault(key) == better) continue;
            map[key] = better;
            changed++;
        }
        Save(src, code, map);
        Console.WriteLine($"{changed} verbeteringen overgenomen, {bad} overgeslagen");
        return bad == 0 ? 0 : 1;
    }
}
