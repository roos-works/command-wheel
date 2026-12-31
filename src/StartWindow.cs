using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CommandWiel;

/// <summary>
/// Vraagt waarmee het wiel gevuld moet worden: leeg, of met een set voor een soort werk. Komt bij de eerste start en bij
/// Opnieuw beginnen in de command-editor. Bewaart zelf niets; de keuze staat in Chosen.
/// </summary>
internal sealed class StartWindow : Window
{
    /// <summary>De gekozen set (leeg = leeg wiel), of null als het venster zonder keuze is gesloten.</summary>
    public List<CommandItem>? Chosen { get; private set; }

    /// <summary>Alleen voor tests: bedient het venster in plaats van de gebruiker.</summary>
    internal static Action<StartWindow>? TestHook;

    readonly AppSettings _settings;
    readonly bool _reset;
    readonly List<Profile> _profiles = Profiles.All;
    readonly List<Button> _tiles = new();
    readonly WheelControl _wheel = new() { IsHitTestVisible = false };
    int _selected;

    /// <param name="reset">Vanuit de command-editor: er is al een set, en die blijft tot Opslaan in gebruik.</param>
    public StartWindow(AppSettings settings, bool reset = false)
    {
        _reset = reset;
        _settings = settings.Clone();
        _settings.WheelSize = 480; _settings.FontSize = 13; _settings.SlotCount = 10; _settings.Opacity = 1;
        _wheel.Configure(_settings, Themes.Get(_settings));
        Ui.StyleWindow(this);
        Title = "Roos Works Command Wheel";
        Width = 940; Height = 720; MinWidth = 700; MinHeight = 420;
        WindowStartupLocation = reset ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
        ShowInTaskbar = !reset;
        if (!reset) Loaded += (_, _) => { Topmost = true; Activate(); Topmost = false; };
        if (TestHook != null) ContentRendered += (_, _) => TestHook?.Invoke(this);
        ShowStart();
    }

    string Later => _reset ? L.T("Je huidige set blijft in gebruik tot je op Opslaan klikt.") : L.T("Je kunt alles later aanpassen in de command-editor.");

    void ShowStart()
    {
        _tiles.Clear();
        var choices = new StackPanel { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 560, Margin = new Thickness(0, 0, 0, 40) };
        void Add(string text, string icon, string about, bool primary, Action click)
        {
            var b = CommandEditorWindow.Tile(text, icon, about, primary);
            b.Margin = new Thickness(0, 0, 0, 14);
            b.Click += (_, _) => click();
            _tiles.Add(b);
            choices.Children.Add(b);
        }
        Add(L.T("Gevuld wiel"), "🎯", L.T("Kies hierna wat voor werk je doet; je krijgt knoppen die daarbij passen."), true, ShowProfiles);
        Add(L.T("Leeg wiel"), "⬚", L.T("Je zet er zelf knoppen in, met de command-editor."), false, () => Finish(new()));

        var buttons = _reset ? new[] { Footer(L.T("Annuleren"), "", Close) } : Array.Empty<Button>();
        if (_reset) buttons[0].IsCancel = true;
        Build(_reset ? L.T("Opnieuw beginnen") : L.T("Hoe wil je beginnen?"), Later, choices, buttons);
    }

    void ShowProfiles()
    {
        _tiles.Clear();
        var list = new StackPanel();
        for (int i = 0; i < _profiles.Count; i++)
        {
            int index = i;
            var p = _profiles[i];
            var b = CommandEditorWindow.Tile(p.Name, p.Icon, p.About, primary: false);
            b.Height = 74;
            b.Margin = new Thickness(0, 0, 12, 8);
            b.Click += (_, _) => Select(index);
            b.MouseDoubleClick += (_, _) => Use();
            _tiles.Add(b);
            list.Children.Add(b);
        }

        var stage = new Grid();
        stage.Children.Add(new Border { CornerRadius = new CornerRadius(12), Background = new LinearGradientBrush(Color.FromRgb(0x1E, 0x3A, 0x5F), Color.FromRgb(0x4A, 0x3B, 0x6B), 35) });
        if (_wheel.Parent is Viewbox old) old.Child = null;
        stage.Children.Add(new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(12), Child = _wheel });

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6, GridUnitType.Star) });
        body.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Grid.SetColumn(stage, 1);
        body.Children.Add(stage);

        var use = Footer(L.T("Dit wiel gebruiken"), "Primary", Use);
        use.IsDefault = true;
        Build(L.T("Wat voor werk doe je?"), L.T("Klik op een regel om rechts te zien wat je krijgt.") + " " + Later, body, Footer(L.T("Terug"), "", ShowStart), use);
        Select(_selected);
    }

    void Select(int index)
    {
        _selected = index;
        for (int i = 0; i < _tiles.Count; i++)
        {
            bool on = i == index;
            // Verwijzing naar de kleur in plaats van de brush zelf, zodat aanwijzen met de muis blijft werken.
            _tiles[i].SetResourceReference(BorderBrushProperty, on ? "Accent" : "InputBorder");
            _tiles[i].SetResourceReference(BackgroundProperty, on ? "Selected" : "Input");
            System.Windows.Automation.AutomationProperties.SetItemStatus(_tiles[i], on ? L.T("Gekozen") : "");
        }
        _wheel.SetItems(_profiles[index].Create(), _profiles[index].Name);
    }

    void Use() => Finish(_profiles[_selected].Create());

    void Finish(List<CommandItem> set)
    {
        Chosen = set;
        Close();
    }

    static Button Footer(string label, string style, Action click)
    {
        var b = Ui.Btn(label, style);
        b.MinWidth = 110;
        b.Margin = new Thickness(8, 0, 0, 0);
        b.Click += (_, _) => click();
        return b;
    }

    void Build(string title, string subtitle, FrameworkElement body, params Button[] buttons)
    {
        var root = new DockPanel();
        var header = Ui.PageHeader(title, subtitle);
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(24, 12, 24, 18) };
        foreach (var b in buttons) footer.Children.Add(b);
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        root.Children.Add(new Border { Child = body, Padding = new Thickness(24, 4, 24, 0) });
        Content = root;
    }

    // ---- Alleen voor tests --------------------------------------------------------------------

    static void Click(Button b) => ((System.Windows.Automation.Provider.IInvokeProvider)new System.Windows.Automation.Peers.ButtonAutomationPeer(b)).Invoke();

    /// <param name="profile">Nummer van de set, of -1 voor een leeg wiel.</param>
    internal void TestChoose(int profile)
    {
        Click(_tiles[profile < 0 ? 1 : 0]);
        PreviewRenderer.Pump(50);
        if (profile < 0) return;
        Click(_tiles[profile]);
        PreviewRenderer.Pump(50);
        Use();
    }

    /// <summary>Voor --render en --render-language: beide stappen en alle sets, en of de lijst zonder scrollen past.</summary>
    internal void TestPages(string outDir, string suffix = "")
    {
        void Save(string name) => PreviewRenderer.SaveWindow(this, Path.Combine(outDir, $"start-{name}{suffix}.png"));
        Save("keuze");
        ShowProfiles();
        for (int i = 0; i < _profiles.Count; i++)
        {
            Click(_tiles[i]);
            PreviewRenderer.Pump(50);
            Save($"set-{i + 1}");
        }
        var scroll = ((Grid)((Border)((DockPanel)Content).Children[2]).Child).Children.OfType<ScrollViewer>().Single();
        if (scroll.ScrollableHeight >= 1) throw new InvalidOperationException($"Startvenster past niet zonder scrollen: {scroll.ScrollableHeight:0} te hoog");
        if (Chosen != null) throw new InvalidOperationException("Startvenster: bekijken is nog geen keuze");
    }
}
