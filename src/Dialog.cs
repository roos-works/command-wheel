using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CommandWiel;

internal enum DialogKind { Question, Info, Warning, Error }

/// <summary>Meldingen en vragen in de stijl van de app (licht/donker), in plaats van de standaardvensters van Windows.</summary>
internal sealed class Dialog : Window
{
    /// <summary>Alleen voor de --render ontwikkelmodus: wordt aangeroepen zodra een melding zichtbaar is, om hem te bedienen.</summary>
    internal static Action<Dialog>? TestHook;

    internal readonly Dictionary<MessageBoxResult, Button> Buttons = new();
    MessageBoxResult _result;

    Dialog(Window? owner, DialogKind kind, string title, string text, string? command, MessageBoxResult onClose,
        params (string Label, string Style, MessageBoxResult Result)[] buttons)
    {
        Ui.StyleWindow(this);
        Title = "Roos Works Command Wheel";
        Width = 460;
        SizeToContent = SizeToContent.Height;
        MaxHeight = 620;
        ResizeMode = ResizeMode.NoResize;
        _result = onClose; // ook bij Esc of het kruisje
        if (owner is { IsLoaded: true })
        {
            Owner = owner;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Topmost = true;
            if (TestHook == null) Loaded += (_, _) => Native.SetForegroundWindow(new System.Windows.Interop.WindowInteropHelper(this).Handle);
        }

        var (glyph, color, background) = kind switch
        {
            DialogKind.Question => ("?", Ui.Accent, Ui.BadgeBg),
            DialogKind.Info => ("i", Ui.Accent, Ui.BadgeBg),
            DialogKind.Warning => ("!", Ui.Warning, Ui.WarningBg),
            _ => ("!", (Brush)Ui.B("DangerText"), (Brush)Ui.B("DangerHover")),
        };
        var body = new Grid { Margin = new Thickness(24, 22, 24, 18) };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        body.ColumnDefinitions.Add(new ColumnDefinition());
        body.Children.Add(new CutBorder
        {
            Width = 40, Height = 40, CornerRadius = new CornerRadius(20), Background = background,
            Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Top,
            Child = new TextBlock
            {
                Text = glyph, FontSize = 20, FontWeight = FontWeights.Bold, Foreground = color,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 2),
            },
        });
        var message = new StackPanel();
        message.Children.Add(new TextBlock { Text = title, FontFamily = Look.Heading, FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        message.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, LineHeight = 19, Margin = new Thickness(0, 6, 0, 0) });
        if (command != null)
            message.Children.Add(new CutBorder
            {
                Background = Ui.CardBg, BorderBrush = Ui.B("DangerText"), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 9, 12, 10), Margin = new Thickness(0, 12, 0, 2),
                Child = new TextBlock { Text = command, FontFamily = Ui.Mono, FontSize = 13, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap },
            });
        var scroll = new ScrollViewer { Content = message, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetColumn(scroll, 1);
        body.Children.Add(scroll);

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(24, 12, 24, 14) };
        foreach (var (label, style, result) in buttons)
        {
            var b = Ui.Btn(label, style);
            b.MinWidth = 96;
            b.Margin = new Thickness(8, 0, 0, 0);
            b.IsDefault = style == "Primary";
            b.IsCancel = result == onClose;
            b.Click += (_, _) => { _result = result; Close(); };
            Buttons[result] = b;
            row.Children.Add(b);
        }
        var footer = new Border { Background = Ui.CardBg, BorderBrush = Ui.CardBorder, BorderThickness = new Thickness(0, 1, 0, 0), Child = row };

        var root = new DockPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        root.Children.Add(body);
        Content = root;

        // Toetsenbord: Enter = hoofdknop, Esc = annuleren.
        // Bij een riskante actie is er geen hoofdknop en staat de focus op Annuleren.
        Loaded += (_, _) =>
        {
            Buttons[onClose].Focus();
            foreach (var b in Buttons.Values) if (b.IsDefault) b.Focus();
        };
        if (TestHook is { } hook)
        {
            ShowActivated = false;
            ContentRendered += (_, _) => hook(this);
        }
    }

    MessageBoxResult Run()
    {
        ShowDialog();
        return _result;
    }

    public static void Message(Window? owner, DialogKind kind, string title, string text) =>
        new Dialog(owner, kind, title, text, null, MessageBoxResult.OK, ("OK", "Primary", MessageBoxResult.OK)).Run();

    /// <summary>Ja/nee-vraag; "action" is de tekst op de knop die het uitvoert, "command" komt in een rood kader onder de tekst.</summary>
    public static bool Confirm(Window? owner, string title, string text, string action, bool danger = false, string? command = null) =>
        new Dialog(owner, danger ? DialogKind.Warning : DialogKind.Question, title, text, command, MessageBoxResult.Cancel,
            (L.T("Annuleren"), "", MessageBoxResult.Cancel), (action, danger ? "Danger" : "Primary", MessageBoxResult.Yes)).Run() == MessageBoxResult.Yes;

    /// <summary>Vraag bij sluiten met wijzigingen: Yes = opslaan, No = niet opslaan, Cancel = venster open laten.</summary>
    public static MessageBoxResult AskSave(Window owner, string what) =>
        new Dialog(owner, DialogKind.Question, L.T("Wijzigingen opslaan?"), L.F($"Je hebt {what} gewijzigd, maar nog niet opgeslagen."), null, MessageBoxResult.Cancel,
            (L.T("Annuleren"), "Ghost", MessageBoxResult.Cancel), (L.T("Niet opslaan"), "", MessageBoxResult.No), (L.T("Opslaan"), "Primary", MessageBoxResult.Yes)).Run();
}
