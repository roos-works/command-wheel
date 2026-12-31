using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace CommandWiel;

/// <summary>Toont de changelog in de taal van de app: CHANGELOG.md (Nederlands) of src\talen\changelog.&lt;taal&gt;.md, ingebouwd in de exe.</summary>
internal sealed class ChangelogWindow : Window
{
    /// <param name="Title">Zoals in het bestand, bv. "1.13.2 (22-12-2026)".</param>
    internal sealed record Release(string Title, List<string> Lines)
    {
        public string Version => Title.Split(' ')[0];
    }

    /// <summary>Ontbreekt een vertaling, dan het Nederlands.</summary>
    static string Text(string code)
    {
        var assembly = typeof(ChangelogWindow).Assembly;
        using var s = (code == "nl" ? null : assembly.GetManifestResourceStream($"talen/changelog.{code}.md"))
                      ?? assembly.GetManifestResourceStream("CHANGELOG.md")
                      ?? throw new InvalidOperationException("CHANGELOG.md ontbreekt in de exe.");
        using var r = new StreamReader(s);
        return r.ReadToEnd().Replace("\r\n", "\n");
    }

    /// <summary>Alles boven het eerste versiekopje (titel en legenda) hoort niet bij een versie en wordt overgeslagen.</summary>
    internal static List<Release> Releases(string? code = null)
    {
        var list = new List<Release>();
        foreach (var line in Text(code ?? L.Code).Split('\n').Select(l => l.Trim()))
        {
            if (line.StartsWith("## ")) list.Add(new Release(line[3..], new()));
            else if (list.Count > 0 && line.Length > 0) list[^1].Lines.Add(line);
        }
        return list;
    }

    /// <summary>"1.13" in de changelog is versie 1.13.0 van het programma.</summary>
    internal static bool IsCurrent(Release r) =>
        Version.TryParse(r.Version, out var v) && new Version(v.Major, v.Minor, Math.Max(0, v.Build)).ToString(3) == Setup.CurrentVersionText;

    public ChangelogWindow()
    {
        Ui.StyleWindow(this);
        Title = L.T("Roos Works Command Wheel – What's new?");
        Width = 680; Height = 740; MinWidth = 420; MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var list = new StackPanel();
        foreach (var r in Releases()) list.Children.Add(Card(r));

        var close = Ui.Btn(L.T("Sluiten"), "Primary");
        close.MinWidth = 110;
        close.IsDefault = close.IsCancel = true;
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.Margin = new Thickness(24, 12, 24, 18);

        var root = new DockPanel();
        var header = Ui.PageHeader(L.T("What's new?"), L.T("Alle wijzigingen per versie, met de nieuwste bovenaan."));
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(close, Dock.Bottom);
        root.Children.Add(header);
        root.Children.Add(close);
        root.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(24, 0, 24, 0) });
        Content = root;
    }

    /// <summary>27-12-2026 in het bestand wordt 27/12/2026 of 12/27/2026, zoals gebruikelijk in de taal van de app.</summary>
    internal static string ShowDate(string date) =>
        DateTime.TryParseExact(date, "dd-MM-yyyy", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) ? d.ToString("d", L.Culture) : date;

    static UIElement Card(Release r)
    {
        var sp = new StackPanel();
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 2) };
        head.Children.Add(new TextBlock { Text = L.T("Versie ") + r.Version, FontSize = 15.5, FontFamily = Look.Strong, FontWeight = FontWeights.SemiBold });
        head.Children.Add(new TextBlock
        {
            Text = ShowDate(r.Title[r.Version.Length..].Trim(' ', '(', ')')), Foreground = Ui.Muted, FontSize = 12,
            Margin = new Thickness(10, 0, 0, 1), VerticalAlignment = VerticalAlignment.Bottom,
        });
        if (IsCurrent(r))
            head.Children.Add(new CutBorder
            {
                Background = Ui.BadgeBg, CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 2, 8, 3), Margin = new Thickness(10, 0, 0, 0),
                Child = new TextBlock { Text = L.T("Deze versie"), Foreground = Ui.Accent, FontSize = 11.5, FontFamily = Look.Strong, FontWeight = FontWeights.SemiBold },
            });
        sp.Children.Add(head);

        foreach (var line in r.Lines)
        {
            if (line.StartsWith("- "))
            {
                var dock = new DockPanel { Margin = new Thickness(4, 2, 0, 2) };
                var dot = new TextBlock { Text = "•", Foreground = Ui.Muted, Width = 14 };
                DockPanel.SetDock(dot, Dock.Left);
                dock.Children.Add(dot);
                dock.Children.Add(Formatted(line[2..]));
                sp.Children.Add(dock);
            }
            else
            {
                var tb = Formatted(line);
                tb.Margin = new Thickness(0, 8, 0, 2);
                if (line.StartsWith("**") && line.EndsWith("**")) tb.Foreground = Ui.Accent; // kopje: Nieuw, Gewijzigd, Opgelost
                sp.Children.Add(tb);
            }
        }
        return Ui.Card(sp, new Thickness(0, 0, 0, 10));
    }

    /// <summary>Alleen **vet** wordt opgemaakt; meer gebruikt de changelog niet.</summary>
    static TextBlock Formatted(string text)
    {
        var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 19 };
        var parts = text.Split("**");
        for (int i = 0; i < parts.Length; i++)
            if (parts[i].Length > 0) tb.Inlines.Add(new Run(parts[i]) { FontFamily = i % 2 == 1 ? Look.Strong : Look.Body, FontWeight = i % 2 == 1 ? FontWeights.SemiBold : FontWeights.Normal });
        return tb;
    }
}
