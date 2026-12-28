using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Documents;

namespace CommandWiel;

public enum RichList { Bullet, Number }

/// <summary>Een stuk tekst met dezelfde opmaak. Een "\n" erin is een nieuwe regel binnen dezelfde alinea.</summary>
public sealed record RichRun
{
    public string Text { get; init; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Bold { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Italic { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Underline { get; init; }

    public bool SameStyle(RichRun o) => Bold == o.Bold && Italic == o.Italic && Underline == o.Underline;
}

/// <summary>Eén alinea, eventueel als onderdeel van een opsomming.</summary>
public sealed class RichParagraph
{
    public RichList? List { get; set; }
    public List<RichRun>? Runs { get; set; }
}

/// <summary>
/// Opmaak van een standaardtekst. In commands.json staat alleen deze eenvoudige vorm, dus geen HTML of RTF: een set van een ander kan
/// zo niets verstoppen. Een lijst alinea's wordt na het maken nooit gewijzigd; bij een wijziging komt er een nieuwe.
/// </summary>
internal static class RichText
{
    /// <summary>Haalt lege onderdelen weg. Geeft null als er geen opmaak in zit; dan is de gewone tekst genoeg.</summary>
    public static List<RichParagraph>? Clean(List<RichParagraph>? text)
    {
        if (text == null) return null;
        var list = text.Where(p => p != null).Select(p => new RichParagraph { List = p.List, Runs = Merge((p.Runs ?? new()).Where(r => !string.IsNullOrEmpty(r?.Text))) }).ToList();
        return list.Any(p => p.List != null || p.Runs!.Any(r => r.Bold || r.Italic || r.Underline)) ? list : null;
    }

    static List<RichRun> Merge(IEnumerable<RichRun> runs)
    {
        var list = new List<RichRun>();
        foreach (var r in runs)
            if (list.Count > 0 && list[^1].SameStyle(r)) list[^1] = list[^1] with { Text = list[^1].Text + r.Text };
            else list.Add(r);
        return list;
    }

    static string TextOf(RichParagraph p) => string.Concat((p.Runs ?? new()).Select(r => r.Text));

    /// <summary>De tekst zonder opmaak; een opsomming krijgt streepjes of nummers.</summary>
    public static string Plain(IEnumerable<RichParagraph> text)
    {
        var lines = new List<string>();
        int number = 0;
        foreach (var p in text)
        {
            number = p.List == RichList.Number ? number + 1 : 0;
            lines.Add((p.List switch { RichList.Bullet => "- ", RichList.Number => $"{number}. ", _ => "" }) + TextOf(p));
        }
        return string.Join("\n", lines);
    }

    public static List<RichParagraph> FromPlain(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')
        .Select(l => new RichParagraph { Runs = l.Length == 0 ? new() : new() { new RichRun { Text = l } } }).ToList();

    /// <summary>Vult de invulvelden in. Een veld mag deels opgemaakt zijn; de waarde krijgt de opmaak van het begin.</summary>
    public static List<RichParagraph> Fill(IEnumerable<RichParagraph> text, Func<string, string?> value) => text.Select(p =>
    {
        var runs = new List<RichRun>();
        int at = 0;
        string all = TextOf(p);
        foreach (var (start, length, name) in FillIn.Places(all))
        {
            Copy(at, start);
            runs.Add(StyleAt(start) with { Text = value(name) ?? "" });
            at = start + length;
        }
        Copy(at, all.Length);
        return new RichParagraph { List = p.List, Runs = Merge(runs.Where(r => r.Text.Length > 0)) };

        RichRun StyleAt(int index)
        {
            foreach (var r in p.Runs!) { if (index < r.Text.Length) return r; index -= r.Text.Length; }
            return new RichRun();
        }
        void Copy(int from, int to)
        {
            int pos = 0;
            foreach (var r in p.Runs ?? new())
            {
                int a = Math.Max(from, pos), b = Math.Min(to, pos + r.Text.Length);
                if (a < b) runs.Add(r with { Text = r.Text[(a - pos)..(b - pos)] });
                pos += r.Text.Length;
            }
        }
    }).ToList();

    // ---- Klembord --------------------------------------------------------------------------------

    /// <summary>Zonder lettertype of kleur: dat bepaalt het programma waarin je plakt.</summary>
    public static string Html(IEnumerable<RichParagraph> text)
    {
        var sb = new StringBuilder();
        RichList? open = null;
        static string Tag(RichList? l) => l == RichList.Number ? "ol" : "ul";
        foreach (var p in text)
        {
            if (p.List != open)
            {
                if (open != null) sb.Append($"</{Tag(open)}>");
                if (p.List != null) sb.Append($"<{Tag(p.List)}>");
                open = p.List;
            }
            var inner = new StringBuilder();
            foreach (var r in p.Runs ?? new())
            {
                string t = Encode(r.Text);
                if (r.Underline) t = $"<u>{t}</u>";
                if (r.Italic) t = $"<i>{t}</i>";
                if (r.Bold) t = $"<b>{t}</b>";
                inner.Append(t);
            }
            if (inner.Length == 0) inner.Append("&nbsp;");
            sb.Append(p.List != null ? $"<li>{inner}</li>" : $"<p style=\"margin:0\">{inner}</p>");
        }
        if (open != null) sb.Append($"</{Tag(open)}>");
        return sb.ToString();
    }

    static string Encode(string text) => WebUtility.HtmlEncode(text).Replace("\t", "&nbsp;&nbsp;&nbsp; ").Replace("  ", "&nbsp; ").Replace("\n", "<br>");

    /// <summary>De vorm waarin Windows HTML op het klembord verwacht: met de plaats van de tekst erbij, geteld in bytes (UTF-8).</summary>
    public static string ClipboardHtml(string html)
    {
        const string head = "Version:0.9\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";
        const string before = "<html><body>\r\n<!--StartFragment-->", after = "<!--EndFragment-->\r\n</body></html>";
        int start = string.Format(CultureInfo.InvariantCulture, head, 0, 0, 0, 0).Length;
        int fragment = start + before.Length, end = fragment + Encoding.UTF8.GetByteCount(html);
        return string.Format(CultureInfo.InvariantCulture, head, start, end + after.Length, fragment, end) + before + html + after;
    }

    /// <summary>Gewone tekst en HTML samen: het programma waarin je plakt kiest zelf wat het aankan.</summary>
    public static DataObject ClipboardData(CommandItem item)
    {
        var data = new DataObject();
        data.SetText((item.Command ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n"));
        if (item.Rich != null) data.SetData(DataFormats.Html, ClipboardHtml(Html(item.Rich)));
        return data;
    }

    // ---- Tekstvak ----------------------------------------------------------------------------------

    public static FlowDocument ToDocument(IEnumerable<RichParagraph> text)
    {
        var doc = new FlowDocument { PagePadding = new Thickness(0) };
        static Style NoMargin(Type type, Thickness margin)
        {
            var s = new Style(type);
            s.Setters.Add(new Setter(Block.MarginProperty, margin));
            return s;
        }
        doc.Resources[typeof(Paragraph)] = NoMargin(typeof(Paragraph), new Thickness(0));
        doc.Resources[typeof(List)] = NoMargin(typeof(List), new Thickness(0, 3, 0, 3));
        List? open = null;
        RichList? kind = null;
        foreach (var p in text)
        {
            var paragraph = new Paragraph();
            foreach (var r in p.Runs ?? new())
            {
                var lines = r.Text.Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    if (i > 0) paragraph.Inlines.Add(new LineBreak());
                    if (lines[i].Length == 0) continue;
                    var run = new Run(lines[i]);
                    if (r.Bold) run.FontWeight = FontWeights.Bold;
                    if (r.Italic) run.FontStyle = FontStyles.Italic;
                    if (r.Underline) run.TextDecorations = TextDecorations.Underline;
                    paragraph.Inlines.Add(run);
                }
            }
            if (p.List == null) { open = null; doc.Blocks.Add(paragraph); }
            else
            {
                if (open == null || kind != p.List) doc.Blocks.Add(open = new List { MarkerStyle = p.List == RichList.Number ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc });
                open.ListItems.Add(new ListItem(paragraph));
            }
            kind = p.List;
        }
        if (doc.Blocks.Count == 0) doc.Blocks.Add(new Paragraph());
        return doc;
    }

    /// <summary>Opmaak uit bijvoorbeeld Word of Outlook. Null = er is geen bruikbare opmaak, neem dan de gewone tekst.</summary>
    public static List<RichParagraph>? FromRtf(string? rtf)
    {
        if (string.IsNullOrEmpty(rtf)) return null;
        try
        {
            var doc = new FlowDocument();
            using var stream = new System.IO.MemoryStream(Encoding.Latin1.GetBytes(rtf));
            new TextRange(doc.ContentStart, doc.ContentEnd).Load(stream, DataFormats.Rtf);
            return Clean(FromDocument(doc));
        }
        catch (Exception) { return null; }
    }

    /// <summary>Zet opgemaakte tekst op de plek van de selectie.</summary>
    public static void Insert(System.Windows.Controls.RichTextBox box, List<RichParagraph> text)
    {
        var doc = ToDocument(text);
        doc.FontFamily = box.FontFamily;
        doc.FontSize = box.FontSize;
        doc.Foreground = box.Foreground;
        using var stream = new System.IO.MemoryStream();
        new TextRange(doc.ContentStart, doc.ContentEnd).Save(stream, DataFormats.Xaml);
        stream.Position = 0;
        box.Selection.Load(stream, DataFormats.Xaml);
        box.CaretPosition = box.Selection.End;
    }

    /// <summary>Zet een invulveld op de plek van de selectie en selecteert de naam, zodat je die meteen kunt typen.</summary>
    public static void InsertField(System.Windows.Controls.RichTextBox box)
    {
        const string before = "{vraag:", name = "Naam";
        box.Selection.Text = before + name + "}";
        TextPointer? at = box.Selection.Start;
        while (at != null && at.GetPointerContext(LogicalDirection.Forward) != TextPointerContext.Text) at = at.GetNextContextPosition(LogicalDirection.Forward);
        if (at?.GetPositionAtOffset(before.Length) is { } from && from.GetPositionAtOffset(name.Length) is { } to) box.Selection.Select(from, to);
    }

    /// <summary>Leest een tekstvak of geplakte tekst. Alles wat we niet kennen (lettertypen, kleuren, tabellen, afbeeldingen) vervalt.</summary>
    public static List<RichParagraph> FromDocument(FlowDocument doc)
    {
        var result = new List<RichParagraph>();
        Read(doc.Blocks, null);
        return result;

        void Read(IEnumerable<Block> blocks, RichList? list)
        {
            foreach (var b in blocks)
                switch (b)
                {
                    case Paragraph p:
                        var runs = new List<RichRun>();
                        ReadInlines(p.Inlines, false, runs);
                        result.Add(new RichParagraph { List = list, Runs = Merge(runs) });
                        break;
                    case List l:
                        bool number = l.MarkerStyle is TextMarkerStyle.Decimal or TextMarkerStyle.LowerLatin or TextMarkerStyle.UpperLatin or TextMarkerStyle.LowerRoman or TextMarkerStyle.UpperRoman;
                        foreach (var item in l.ListItems) Read(item.Blocks, number ? RichList.Number : RichList.Bullet);
                        break;
                    case Section s: Read(s.Blocks, list); break;
                    case Table t:
                        foreach (var cell in t.RowGroups.SelectMany(g => g.Rows).SelectMany(r => r.Cells)) Read(cell.Blocks, list);
                        break;
                }
        }

        static void ReadInlines(IEnumerable<Inline> inlines, bool underline, List<RichRun> runs)
        {
            foreach (var i in inlines)
            {
                bool line = underline || i.TextDecorations?.Any(d => d.Location == TextDecorationLocation.Underline) == true;
                RichRun Style(string text) => new() { Text = text, Bold = i.FontWeight >= FontWeights.SemiBold, Italic = i.FontStyle != FontStyles.Normal, Underline = line };
                if (i is Run { Text.Length: > 0 } run) runs.Add(Style(run.Text.Replace("\r\n", "\n").Replace('\r', '\n')));
                else if (i is LineBreak) runs.Add(runs.Count > 0 ? runs[^1] with { Text = "\n" } : Style("\n"));
                else if (i is Span span) ReadInlines(span.Inlines, line, runs);
            }
        }
    }
}
