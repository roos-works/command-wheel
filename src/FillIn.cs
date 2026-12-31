using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

namespace CommandWiel;

/// <summary>
/// Invulvelden in een command: {vraag:Computernaam}, of {vraag:Poort=443} met een standaardwaarde.
/// Dezelfde naam wordt één keer gevraagd en overal ingevuld.
/// </summary>
internal static class FillIn
{
    static readonly Regex Pattern = new(@"\{vraag(?::([^{}=]*))?(?:=([^{}]*))?\}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    static string NameOf(Match m) => m.Groups[1].Value.Trim() is { Length: > 0 } name ? name : L.T("Waarde");

    public static bool Has(string? command) => command != null && Pattern.IsMatch(command);

    /// <summary>Waar de velden in de tekst staan.</summary>
    public static IEnumerable<(int Start, int Length, string Name)> Places(string text) => Pattern.Matches(text).Select(m => (m.Index, m.Length, NameOf(m)));

    /// <summary>De velden in volgorde van voorkomen, elke naam één keer.</summary>
    public static List<(string Name, string Default)> Fields(string command) => Pattern.Matches(command)
        .GroupBy(NameOf, StringComparer.OrdinalIgnoreCase)
        .Select(g => (NameOf(g.First()), g.Select(x => x.Groups[2].Value.Trim()).FirstOrDefault(v => v.Length > 0) ?? ""))
        .ToList();

    /// <summary>Vult de waarden in. Wat nog leeg is, blijft als ‹naam› staan (voor het voorbeeld).</summary>
    /// <param name="encode">Zet een waarde om, gegeven de tekst die ervoor staat (voor webadressen).</param>
    public static string Apply(string command, Func<string, string?> value, Func<string, string, string>? encode = null) =>
        Pattern.Replace(command, m => value(NameOf(m)) is { Length: > 0 } v ? encode?.Invoke(command[..m.Index], v) ?? v : $"‹{NameOf(m)}›");

    /// <summary>Leesbare vorm voor in het wiel: ping ‹Computernaam›.</summary>
    public static string Show(string command) => Pattern.Replace(command, m => $"‹{NameOf(m)}›");
}

/// <summary>Vraagt de waarden voor de invulvelden van een command.</summary>
internal sealed class FillInWindow : Window
{
    readonly string _command, _prefix;
    readonly Func<string, string, string>? _encode;
    readonly TextBlock _result = new() { FontFamily = Ui.Mono, FontSize = 12.5, TextWrapping = TextWrapping.Wrap };
    internal readonly List<(string Name, TextBox Box)> Boxes = new();
    internal readonly Button Ok = Ui.Btn(L.T("Doorgaan"), "Primary");

    public string? Result { get; private set; }

    public FillInWindow(CommandItem item)
    {
        _command = item.FillText!;
        _prefix = item.IsRdp ? "RDP: " : item.IsProgram ? Programs.ShortName(item.Command) + " " : "";
        _encode = item.IsWebsite ? Browsers.Encode : null;
        Ui.StyleWindow(this);
        Title = "Roos Works Command Wheel";
        Width = 500;
        SizeToContent = SizeToContent.Height;
        MaxHeight = 700;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;

        var body = new StackPanel { Margin = new Thickness(24, 20, 24, 18) };
        body.Children.Add(new TextBlock { Text = item.DisplayLabel, FontFamily = Look.Heading, FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        foreach (var (name, value) in FillIn.Fields(_command))
        {
            var box = new TextBox { Text = value };
            System.Windows.Automation.AutomationProperties.SetName(box, name);
            box.TextChanged += (_, _) => Refresh();
            box.GotKeyboardFocus += (_, _) => box.SelectAll();
            Boxes.Add((name, box));
            body.Children.Add(Ui.Row(name, box, labelWidth: 140));
        }
        body.Children.Add(new CutBorder
        {
            Background = Ui.BadgeBg, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 9, 12, 10), Margin = new Thickness(0, 10, 0, 0), Child = _result,
        });

        var cancel = Ui.Btn(L.T("Annuleren"));
        cancel.IsCancel = true;
        cancel.MinWidth = Ok.MinWidth = 96;
        cancel.Click += (_, _) => Close();
        Ok.IsDefault = true;
        Ok.Margin = new Thickness(8, 0, 0, 0);
        Ok.Click += (_, _) => { Result = FillIn.Apply(_command, Value, _encode); Close(); };
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(24, 12, 24, 14) };
        row.Children.Add(cancel);
        row.Children.Add(Ok);
        var footer = new Border { Background = Ui.CardBg, BorderBrush = Ui.CardBorder, BorderThickness = new Thickness(0, 1, 0, 0), Child = row };

        var root = new DockPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Foreground = Ui.Text });
        Content = root;
        Refresh();
    }

    string? Value(string name) => Boxes.First(b => string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase)).Box.Text.Trim();

    void Refresh()
    {
        _result.Text = _prefix + FillIn.Apply(_command, Value, _encode).Replace("{cursor}", "…");
        // Leeg doorgaan mag niet: "Remove-Item C:\Temp\{vraag:Map}" zou dan iets heel anders doen.
        Ok.IsEnabled = Boxes.All(b => b.Box.Text.Trim().Length > 0);
    }

    /// <summary>Een kopie van de knop met de ingevulde waarden, ook in de opmaak van een standaardtekst.</summary>
    internal static CommandItem Fill(CommandItem item, string filled, Func<string, string?> value)
    {
        var copy = item.DeepClone();
        copy.FillText = filled;
        if (copy.Rich != null) copy.Rich = RichText.Fill(copy.Rich, value);
        return copy;
    }

    /// <summary>Geeft een ingevulde kopie van de knop terug, of null bij annuleren.</summary>
    public static CommandItem? Ask(CommandItem item)
    {
        var w = new FillInWindow(item);
        w.Loaded += (_, _) =>
        {
            Native.SetForegroundWindow(new System.Windows.Interop.WindowInteropHelper(w).Handle);
            w.Boxes[0].Box.Focus();
        };
        w.ShowDialog();
        return w.Result == null ? null : Fill(item, w.Result, w.Value);
    }
}