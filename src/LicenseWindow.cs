using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace CommandWiel;

/// <summary>Toont LICENSE.txt, die in de exe is ingebouwd (één bron voor de repo's en het programma).</summary>
internal sealed class LicenseWindow : Window
{
    public static string LicenseText
    {
        get
        {
            using var s = typeof(LicenseWindow).Assembly.GetManifestResourceStream("LICENSE.txt")
                          ?? throw new InvalidOperationException("LICENSE.txt ontbreekt in de exe.");
            using var r = new StreamReader(s);
            return r.ReadToEnd().Replace("\r\n", "\n").Trim();
        }
    }

    /// <param name="ask">Om akkoord vragen (DialogResult true/false) in plaats van alleen tonen.</param>
    /// <param name="again">Eerder akkoord met dezelfde tekst, maar iedereen moet het opnieuw geven (zie LicenseAcceptance.Round).</param>
    /// <param name="reporting">Al akkoord met de licentie, maar nog niet met de uitleg over gebruiksberichten.</param>
    public LicenseWindow(bool ask = false, bool changed = false, bool again = false, bool reporting = false)
    {
        Ui.StyleWindow(this);
        Title = L.T("Roos Works Command Wheel – Licentie");
        Width = 620; Height = 680; MinWidth = 420; MinHeight = 360;
        WindowStartupLocation = ask ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        ShowInTaskbar = ask;

        var text = new StackPanel();
        TextBlock Heading(string title, double top) => new() { Text = title, FontFamily = Look.Heading, FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, top, 0, 8) };
        // De eerste alinea is de titel van de licentie zelf; die staat al in het kopje.
        text.Children.Add(Heading("GNU General Public License 3.0", 0));
        foreach (var p in LicenseText.Split("\n\n").Select(p => p.Trim()).Where(p => p.Length > 0).Skip(1)) text.Children.Add(Paragraph(p));
        // Een eigen stuk onder de licentie: de licentietekst zelf mag niet veranderen. De kop van het venster verwijst ernaar.
        text.Children.Add(Heading(L.T("Gebruiksberichten"), 14));
        foreach (var p in UsageReporting.Paragraphs) text.Children.Add(new TextBlock { Text = p, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10), LineHeight = 19 });

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(24, 12, 24, 18) };
        Button Add(string label, string style, Action click)
        {
            var b = Ui.Btn(label, style);
            b.MinWidth = 110;
            b.Margin = new Thickness(8, 0, 0, 0);
            b.Click += (_, _) => click();
            buttons.Children.Add(b);
            return b;
        }
        if (ask)
        {
            // Akkoord is bewust geen standaardknop: Enter mag niet per ongeluk instemmen.
            Add(L.T("Niet akkoord"), "", () => DialogResult = false).IsCancel = true;
            Add(L.T("Ik ga akkoord"), "Primary", () => DialogResult = true);
            Loaded += (_, _) => { Topmost = true; Activate(); Topmost = false; };
        }
        else
        {
            var close = Add(L.T("Sluiten"), "Primary", Close);
            close.IsDefault = close.IsCancel = true;
        }

        var root = new DockPanel();
        var header = Ui.PageHeader(L.T("Licentie en gebruiksberichten"),
            !ask ? L.T("Vrije software: gebruiken, aanpassen en delen mag onder deze licentie, zonder garantie. De tekst is Engels.\n© 2026 Roos Works · broncode: github.com/roos-works/command-wheel")
            : reporting ? L.T("Nieuw: de app stuurt gebruiksberichten naar Roos Works. Lees onderaan wat erin staat en ga akkoord om de app te blijven gebruiken.")
            : (changed ? L.T("De licentie is nu de GPL 3.0. Ga akkoord om Roos Works Command Wheel te blijven gebruiken. De tekst is Engels.")
            : again ? L.T("Door een fout in een eerdere versie vragen we iedereen één keer opnieuw om akkoord. De voorwaarden zijn niet gewijzigd.")
            : L.T("Lees de voorwaarden en ga akkoord om Roos Works Command Wheel te gebruiken.")) + " " + L.T("Onderaan staat wat de app naar Roos Works stuurt."));
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(header);
        root.Children.Add(buttons);
        root.Children.Add(Ui.Card(_scroll = new ScrollViewer { Content = text, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 12, 0) },
            new Thickness(24, 0, 24, 0)));
        Content = root;
    }

    /// <summary>De regels in het bestand zijn afgebroken op 82 tekens; hier lopen ze door. Kopjes ("1. …") en a) b) krijgen een eigen regel.</summary>
    static TextBlock Paragraph(string p)
    {
        var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12), LineHeight = 19 };
        var lines = p.Split('\n').Select(l => l.Trim()).ToList();
        int start = 0;
        if (char.IsDigit(lines[0][0]))
        {
            tb.Inlines.Add(new Run(lines[0]) { FontFamily = Look.Strong, FontWeight = FontWeights.SemiBold });
            tb.Inlines.Add(new LineBreak());
            start = 1;
        }
        for (int i = start; i < lines.Count; i++)
        {
            bool ownLine = lines[i].Length > 1 && lines[i][1] == ')' || i > start && lines[i - 1].EndsWith('.') && lines.Any(l => l.StartsWith("b)"));
            if (i > start) tb.Inlines.Add(ownLine ? new LineBreak() : new Run(" "));
            tb.Inlines.Add(new Run(lines[i]));
        }
        return tb;
    }

    readonly ScrollViewer _scroll;
    internal void ScrollToEnd() => _scroll.ScrollToEnd();

    public static void Show(Window owner) => new LicenseWindow { Owner = owner }.ShowDialog();
}

/// <summary>
/// Onthoudt met welke voorwaarden de gebruiker akkoord ging. Vergelijkt de tekst zelf (los van regeleinden en spaties), dus na een
/// tekstwijziging wordt vanzelf opnieuw gevraagd en bij een gewone nieuwe versie niet.
/// </summary>
internal static class LicenseAcceptance
{
    public sealed class State
    {
        public string? Sha256 { get; set; }
        public DateTime? AcceptedAt { get; set; }
        public int Round { get; set; }
        /// <summary>Hash van de uitleg over gebruiksberichten; leeg bij een akkoord van voor 1.22.</summary>
        public string? ReportingSha256 { get; set; }
    }

    /// <summary>Verhogen = iedereen moet één keer opnieuw akkoord geven, ook als de tekst gelijk blijft. Sinds 1.14.2: 2.
    /// Houd dit gelijk aan ROUND in license.rs van de Mac-versie.</summary>
    internal const int Round = 2;

    static string DefaultPath => Path.Combine(ConfigStore.Dir, "license.json");

    internal static string Hash(string text) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
        System.Text.Encoding.UTF8.GetBytes(string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))))).ToLowerInvariant();

    internal static State Load(string? path = null)
    {
        try { return System.Text.Json.JsonSerializer.Deserialize<State>(File.ReadAllText(path ?? DefaultPath), ConfigStore.Json) ?? new(); }
        catch { return new(); } // nog niet akkoord of onleesbaar: opnieuw vragen
    }

    internal static bool IsLicenseAccepted(State s, string text) => s.Sha256 == Hash(text) && s.Round >= Round;

    internal static bool IsAccepted(State s, string text) => IsLicenseAccepted(s, text)
        && s.ReportingSha256 == Hash(UsageReporting.SourceText);

    internal static void Save(string text, string? path = null)
    {
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(new State
        {
            Sha256 = Hash(text), AcceptedAt = DateTime.Now, Round = Round,
            ReportingSha256 = Hash(UsageReporting.SourceText),
        }, ConfigStore.Json));
    }

    /// <summary>Vraagt zo nodig om akkoord. False = de gebruiker gaat niet akkoord.</summary>
    public static bool Ensure()
    {
        string text = LicenseWindow.LicenseText;
        var state = Load();
        if (IsAccepted(state, text)) return true;
        if (new LicenseWindow(ask: true, changed: state.Sha256 != null && state.Sha256 != Hash(text), again: state.Sha256 != null,
                reporting: IsLicenseAccepted(state, text)).ShowDialog() != true) return false;
        try { Save(text); } catch { /* niet te bewaren: dan volgende keer opnieuw vragen */ }
        return true;
    }
}