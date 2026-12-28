using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace CommandWiel;

/// <summary>
/// Korte handleiding met pagina's om doorheen te bladeren (pijlknoppen, bolletjes of pijltjestoetsen).
/// Het wiel wordt live getekend; de schermafbeeldingen in src\guide maakt "--render-guide".
/// </summary>
internal sealed class GuideWindow : Window
{
    enum Kind { Steps, Keys, List }

    /// <param name="Visual">Afbeelding rechts; null = de tekst krijgt de hele breedte, in twee kolommen.</param>
    sealed record Page(string Title, string Intro, Kind Kind, Func<UIElement>? Visual, params (string Head, string Text)[] Items);

    internal static readonly string[] Images = { "indeling", "plakken", "rechtsklik" };

    readonly AppSettings _s;
    readonly List<Page> _pages;
    readonly ContentControl _content = new() { Focusable = false };
    readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(24, 20, 24, 0), Focusable = false };
    readonly TextBlock _counter = new() { Foreground = Ui.Muted, VerticalAlignment = VerticalAlignment.Center };
    readonly List<Ellipse> _dots = new();
    readonly Button _previous = Arrow(L.T("Vorige pagina"), "", "M7,0 L0,7 L7,14", "ButtonText"), _next = Arrow(L.T("Volgende pagina"), "Primary", "M0,0 L7,7 L0,14", "OnAccent");
    int _index;

    public GuideWindow(AppSettings settings)
    {
        _s = settings;
        _pages = Pages();

        Ui.StyleWindow(this);
        Title = L.T("Roos Works Command Wheel – Handleiding");
        Width = 840; Height = 600; MinWidth = 640; MinHeight = 440; // 75% van het instellingenvenster
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var nav = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        nav.Children.Add(_previous);
        var dots = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 12, 0) };
        for (int i = 0; i < _pages.Count; i++)
        {
            int page = i;
            var dot = new Ellipse { Width = 9, Height = 9 };
            // Ruimer klikgebied dan het bolletje zelf.
            var hit = new Border { Background = Brushes.Transparent, Padding = new Thickness(4, 10, 4, 10), Cursor = Cursors.Hand, ToolTip = _pages[i].Title, Child = dot };
            hit.MouseLeftButtonUp += (_, _) => ShowPage(page);
            _dots.Add(dot);
            dots.Children.Add(hit);
        }
        nav.Children.Add(dots);
        nav.Children.Add(_next);
        _previous.Click += (_, _) => ShowPage(_index - 1);
        _next.Click += (_, _) => ShowPage(_index + 1);

        var close = Ui.Btn(L.T("Sluiten"));
        close.MinWidth = 100;
        close.IsCancel = true;
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.Click += (_, _) => Close();

        var footer = new Grid { Margin = new Thickness(24, 12, 24, 16) };
        footer.Children.Add(_counter);
        footer.Children.Add(nav);
        footer.Children.Add(close);
        var line = new Border { BorderBrush = Ui.CardBorder, BorderThickness = new Thickness(0, 1, 0, 0), Background = Ui.CardBg, Child = footer };

        var root = new DockPanel();
        DockPanel.SetDock(line, Dock.Bottom);
        root.Children.Add(line);
        _scroll.Content = _content;
        root.Children.Add(_scroll);
        Content = root;

        PreviewKeyDown += (_, e) =>
        {
            int? to = e.Key switch
            {
                Key.Left or Key.PageUp => _index - 1,
                Key.Right or Key.PageDown => _index + 1,
                Key.Home => 0,
                Key.End => _pages.Count - 1,
                _ => null,
            };
            if (to == null) return;
            ShowPage(to.Value);
            e.Handled = true;
        };
        ShowPage(0, animate: false);
    }

    static Button Arrow(string name, string style, string shape, string color)
    {
        var b = Ui.Btn("", style);
        b.Content = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(shape), Stroke = Ui.B(color), StrokeThickness = 2.4, Width = 9, Height = 16, Stretch = Stretch.None,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, Margin = new Thickness(1, 1, 0, 0),
        };
        b.Width = 44; b.Height = 36;
        b.Padding = new Thickness(0);
        b.ToolTip = name;
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        return b;
    }

    void ShowPage(int index, bool animate = true)
    {
        if (index < 0 || index >= _pages.Count) return;
        _index = index;
        var page = Build(_pages[index], index == 0);
        _content.Content = page;
        _scroll.ScrollToTop();
        _counter.Text = L.F($"{index + 1} van {_pages.Count}");
        for (int i = 0; i < _dots.Count; i++) _dots[i].Fill = i == index ? Ui.Accent : Ui.B("ScrollThumb");
        _previous.IsEnabled = index > 0;
        _next.IsEnabled = index < _pages.Count - 1;
        if (animate) page.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
    }

    // ---- Opmaak ------------------------------------------------------------------------------

    static FrameworkElement Build(Page p, bool first)
    {
        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = p.Title, FontSize = first ? 28 : 22, FontWeight = FontWeights.SemiBold });
        text.Children.Add(new TextBlock
        {
            Text = p.Intro, Foreground = Ui.Muted, FontSize = first ? 14 : 13, LineHeight = first ? 21 : 19, TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, first ? 16 : 10),
        });

        var items = p.Items.Select((it, i) => Item(p.Kind, i, it.Head, it.Text)).ToList();
        if (p.Visual == null)
        {
            var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(-6, 4, -6, 0) };
            foreach (var it in items)
            {
                var card = Ui.Card(it, new Thickness(6));
                card.Padding = new Thickness(16, 8, 16, 10);
                grid.Children.Add(card);
            }
            text.Children.Add(grid);
            return text;
        }
        foreach (var it in items) text.Children.Add(it);

        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(first ? 1 : 1.12, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.Children.Add(text);
        var visual = p.Visual();
        Grid.SetColumn(visual, 2);
        g.Children.Add(visual);
        return g;
    }

    static UIElement Item(Kind kind, int index, string head, string text)
    {
        var body = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 18, Text = text };
        if (kind == Kind.List)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 5, 0, 5) };
            sp.Children.Add(new TextBlock { Text = head, FontWeight = FontWeights.SemiBold, Foreground = Ui.Accent, TextWrapping = TextWrapping.Wrap });
            sp.Children.Add(body);
            return sp;
        }

        var g = new Grid { Margin = new Thickness(0, kind == Kind.Steps ? 9 : 6, 0, kind == Kind.Steps ? 9 : 6) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(kind == Kind.Steps ? 46 : 104) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        if (kind == Kind.Steps)
        {
            g.Children.Add(new Border
            {
                Width = 32, Height = 32, CornerRadius = new CornerRadius(16), Background = Ui.Accent, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock { Text = $"{index + 1}", Foreground = Ui.B("OnAccent"), FontWeight = FontWeights.SemiBold, FontSize = 14.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            });
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = head, FontWeight = FontWeights.SemiBold, FontSize = 14.5, TextWrapping = TextWrapping.Wrap });
            body.Foreground = Ui.Muted;
            sp.Children.Add(body);
            Grid.SetColumn(sp, 1);
            g.Children.Add(sp);
            return g;
        }
        g.Children.Add(new Border
        {
            Background = Ui.BadgeBg, CornerRadius = new CornerRadius(6), Padding = new Thickness(9, 2, 9, 3), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Child = new TextBlock { Text = head, Foreground = Ui.Accent, FontWeight = FontWeights.SemiBold, FontSize = 12 },
        });
        Grid.SetColumn(body, 1);
        g.Children.Add(body);
        return g;
    }

    // ---- Afbeeldingen --------------------------------------------------------------------------

    UIElement Wheel(string? query = null, bool neon = false)
    {
        var s = _s.Clone();
        s.WheelSize = 480; s.FontSize = 13; s.SlotCount = 10; s.Opacity = 1; s.ShowNumbers = s.ShowCommandPreview = true;
        if (neon) { s.Theme = Themes.NeonName; s.FontFamily = Themes.Get(s.Theme).PreferredFont ?? "Segoe UI"; }
        var items = DefaultCommands.Create();
        var wheel = new WheelControl { Hint = query == null ? L.T("Richt en klik · Esc sluit") : L.T("Enter = kiezen · Esc = stoppen met zoeken"), IsHitTestVisible = false };
        wheel.Configure(s, Themes.Get(s));
        if (query == null) wheel.SetItems(items, "Roos Works Command Wheel");
        else
        {
            var hits = CommandSearch.Find(items, query);
            wheel.Query = query;
            wheel.PathOf = item => hits.Find(h => ReferenceEquals(h.Item, item))?.Path;
            wheel.SetItems(hits.ConvertAll(h => h.Item), L.T("Niets gevonden"));
        }
        wheel.HoverIndex = 0;

        var stage = new Grid { MaxHeight = 440, MinHeight = 300 };
        stage.Children.Add(new Border { CornerRadius = new CornerRadius(12), Background = new LinearGradientBrush(Color.FromRgb(0x1E, 0x3A, 0x5F), Color.FromRgb(0x4A, 0x3B, 0x6B), 35) });
        stage.Children.Add(new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(12), Child = wheel });
        return stage;
    }

    static UIElement Screenshot(string name)
    {
        var image = new Image { Source = Load($"{name}-{(Ui.IsDark ? "donker" : "licht")}"), Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        return new Border
        {
            BorderBrush = Ui.CardBorder, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Background = Ui.Page, Padding = new Thickness(6),
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 4, 0, 0), Child = image,
        };
    }

    internal static BitmapSource? Load(string name)
    {
        var assembly = typeof(GuideWindow).Assembly;
        using var s = assembly.GetManifestResourceStream($"guide/{name}-{L.BaseOf(L.Code)}.png") ?? assembly.GetManifestResourceStream($"guide/{name}.png");
        if (s == null) return null; // alleen tijdens het maken van de afbeeldingen zelf
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.StreamSource = s;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    // ---- Inhoud --------------------------------------------------------------------------------

    List<Page> Pages() => new()
    {
        new("Roos Works Command Wheel", L.T("Je vaste commands onder één sneltoets. Het programma draait op de achtergrond en zet het gekozen command in het venster waarin je " +
            "werkt: PowerShell, cmd, een RDP-sessie of een VM-console."), Kind.Steps, () => Wheel(),
            (L.F($"Druk op {_s.Hotkey}"), L.T("Het wiel opent bij de muis, of op het scherm dat je hebt ingesteld.")),
            (L.T("Kies een command"), L.T("Richt en klik, druk op het cijfer, of typ om te zoeken.")),
            (L.T("Vul aan of druk op Enter"), L.T("Het command staat in je venster. Automatisch Enter kan ook, voor alles of per command."))),

        new(L.T("Het wiel bedienen"), L.T("Alles kan met de muis of met het toetsenbord."), Kind.Keys, () => Wheel("ip"),
            (L.T("Klik"), L.T("Command kiezen of map openen.")),
            ("1 – 9", L.T("De knop met dat nummer. Pijltjes en Enter werken ook.")),
            (L.T("Typen"), L.T("Zoeken in naam, command, omschrijving en map. Enter kiest het gemarkeerde resultaat.")),
            (L.T("Rechtsklik"), L.T("Command openen in een nieuw PowerShell-venster, of een programma starten als administrator.")),
            (L.T("Midden"), L.T("Klikken gaat terug of sluit. Slepen verplaatst het wiel, ook naar een ander scherm.")),
            (L.T("Backspace"), L.T("Eén map terug, of sluit het wiel.")),
            ("Esc", L.T("Stopt met zoeken of sluit het wiel.")),
            (L.T("Iconen"), L.T("Tandwiel: instellingen. Moersleutel: commands bewerken."))),

        new(L.T("Commands bewerken"), L.T("Te openen met de moersleutel in het wiel, vanuit Instellingen of via het systeemvak-icoon."), Kind.List, () => Screenshot("indeling"),
            (L.T("Indeling"), L.T("Klik op een lege plek en kies wat er komt, zoals een command, tekst, website of RDP. Is het wiel vol, dan geeft ＋ een plek erbij.")),
            (L.T("Per command"), L.T("Eigen sneltoets, plakmethode, plakplek, Enter en administratorrechten. Die gaan voor op de algemene instelling.")),
            (L.T("Riskant Command"), L.T("Vraagt eerst om bevestiging, ook bij rechtsklik en via een sneltoets.")),
            (L.T("Ongedaan maken"), L.T("Ctrl+Z, ook na verwijderen of importeren. Ctrl+Y: opnieuw.")),
            (L.T("Restore"), L.T("Zet een van de laatste 20 back-ups terug. Bij elke keer opslaan wordt er een gemaakt.")),
            (L.T("Importeren en exporteren"), L.T("De hele set als .json-bestand, bijvoorbeeld om te delen met een collega."))),

        new(L.T("Invulvelden en cursor"), L.T("Voor commands waarin elke keer iets anders moet staan, zoals een computernaam."), Kind.List, null,
            (L.T("{vraag:Computernaam}"), L.T("Vraagt eerst om die waarde en vult hem in, bijvoorbeeld ping {vraag:Computernaam}.")),
            (L.T("{vraag:Poort=443}"), L.T("Hetzelfde, maar er staat al een waarde klaar die je kunt aanpassen.")),
            (L.T("Meer velden"), L.T("Alle velden staan in één venster, met een voorbeeld van het command. Dezelfde naam wordt één keer gevraagd en overal ingevuld.")),
            ("Enter", L.T("Automatisch Enter blijft werken. Bij een Riskant Command zie je het ingevulde command nog een keer ter bevestiging.")),
            ("{cursor}", L.T("Zet de cursor op die plek, bijvoorbeeld mstsc /v:{cursor}. Zo'n command krijgt nooit automatisch Enter."))),

        new(L.T("Websites en programma's"), L.T("Een knop kan ook iets openen in plaats van een command te plakken. Klik in de command-editor op een lege plek en kies Website of Programma."), Kind.List, null,
            (L.T("Website"), L.T("Opent een adres in je standaardbrowser of in een browser die je kiest uit de geïnstalleerde browsers.")),
            (L.T("Privévenster"), L.T("Handig om met een ander account in te loggen. Kan bij Edge, Chrome, Firefox, Brave, Vivaldi en Opera.")),
            (L.T("Programma"), L.T("Kies uit de programma's in het startmenu, of blader zelf naar een bestand. Parameters zijn optioneel.")),
            (L.T("Als administrator"), L.T("Vast in te stellen met het vinkje, of voor één keer met rechtsklik. Windows vraagt elke keer om toestemming.")),
            (L.T("Invulvelden"), L.T("Werken in het adres en in de parameters, bijvoorbeeld /v:{vraag:Server} bij Extern bureaublad.")),
            (L.T("Delen met een collega"), L.T("Bij importeren zie je welke programma's een set kan starten. Wat op die pc ontbreekt, wordt gemeld."))),

        new(L.T("Standaardteksten"), L.T("Voor vaste antwoorden in e-mail, tickets en chat. Klik in de command-editor op een lege plek en kies Standaardtekst."), Kind.List, null,
            (L.T("Opmaak"), L.T("Vet, cursief, onderstrepen en lijsten. Tekst uit Word of Outlook neemt die opmaak mee.")),
            (L.T("Invulvelden"), L.T("Beste {vraag:Naam} vraagt eerst om de naam. Dat werkt ook midden in opgemaakte tekst.")),
            (L.T("Plakken"), L.T("Gaat via het klembord. Een programma dat geen opmaak kent, krijgt gewone tekst.")),
            (L.T("Lettertype"), L.T("Lettertype en kleur volgen het programma waarin je plakt.")),
            ("Enter", L.T("Komt er nooit vanzelf achteraan, ook niet als dat voor commands wel zo is ingesteld. Per tekst aan te zetten.")),
            (L.T("Typen"), L.T("Voor vensters die plakken weigeren. Zonder opmaak, en elke nieuwe regel is een Enter."))),

        new(L.T("RDP-verbindingen"), L.T("Een knop RDP verbindt met een server via Extern bureaublad van Windows. Klik in de command-editor op een lege plek en kies RDP."), Kind.List, null,
            (L.T("Server"), L.T("Naam of IP-adres, eventueel met poort. Met {vraag:Server} werkt één knop voor elke server.")),
            (L.T("Basisopties"), L.T("Beeld, beheersessie, aanmelden, RD Gateway en Restricted Admin of Remote Credential Guard.")),
            (L.T("Extra (.rdp)"), L.T("Gebruikersnaam, delen en geluid. Dat gaat via een .rdp-bestand, waarbij Windows elke keer een waarschuwing toont.")),
            (L.T("Wachtwoorden"), L.T("Die bewaart de app niet. Windows kan ze onthouden in het aanmeldvenster.")),
            (L.T("Servers uit CSV"), L.T("RDP uit CSV… maakt knoppen van een lijst, in mappen. Een export van Get-ADComputer werkt ook.")),
            (L.T("Delen met een collega"), L.T("RDP-knoppen gaan mee bij exporteren, met servernamen en ingevulde gebruikersnamen."))),

        new(L.T("Plakken en typen"), L.T("Standaard in te stellen bij Instellingen › Plakken, en per command te overschrijven."), Kind.List, () => Screenshot("plakken"),
            (L.T("Typen"), L.T("Stuurt de tekst in één keer als tekens. Laat je klembord met rust en werkt in elk consolevenster.")),
            (L.T("Via klembord"), L.T("Plakt met Ctrl+V en zet je klembord daarna terug.")),
            (L.T("Toetsenbord-emulatie"), L.T("Echte toetsaanslagen (scancodes) in vijf snelheden. Voor RDP, VM-consoles, iLO/iDRAC en vensters die plakken weigeren.")),
            (L.T("Klik om de plek te kiezen"), L.T("Na het kiezen klik je het venster of veld aan waar de tekst moet komen.")),
            (L.T("Klembord typen"), L.T("Typt de inhoud van je klembord met toetsenbord-emulatie.")),
            (L.F($"{_s.CancelHotkey}: annuleren"), L.T("Stopt een lopende typactie direct."))),

        new(L.T("Rechtsklik en administrator"), L.T("Een command in een nieuw PowerShell-venster, los van het venster waarin je werkt."), Kind.List, () => Screenshot("rechtsklik"),
            (L.T("Klaarzetten of uitvoeren"), L.T("Standaard staat het command klaar en druk je zelf op Enter. Direct uitvoeren kan ook.")),
            (L.T("Als administrator"), L.T("Voor alles of per command. Windows vraagt elke keer om toestemming.")),
            (L.T("Typen in een administratorvenster"), L.T("Windows blokkeert typen vanuit een gewoon programma. Kies in het menu van het systeemvak-icoon " +
                "'Opnieuw starten als administrator', of gebruik rechtsklik.")),
            (L.T("Uitzetten"), L.T("Rechtsklik gaat dan terug of sluit het wiel. Op mappen, websites, RDP-, tekst- en klembordknoppen is dat altijd zo."))),

        new(L.T("Uiterlijk en gedrag"), L.T("Het voorbeeld in Instellingen laat elke wijziging meteen zien."), Kind.List, () => Wheel(neon: true),
            (L.T("Stijl"), L.F($"{Themes.All.Count()} stijlen; Neon heeft {NeonColors.All.Count()} kleuren. Ook lettertype, grootte en dekking zijn in te stellen.")),
            (L.T("Klikken of vasthouden"), L.T("Bij Vasthouden houd je de sneltoets ingedrukt en kies je door los te laten.")),
            (L.T("Scherm"), L.T("Openen bij de muis, op het primaire scherm of op een vast scherm. Ontbreekt dat scherm, dan het primaire.")),
            (L.T("Laatst gebruikt"), L.T("Zet je laatst gebruikte command op plek 1. Staat standaard uit; aan te zetten bij Instellingen › Wiel.")),
            (L.T("Knoppen per ring"), L.F($"{AppSettings.MinSlots} tot {AppSettings.MaxSlots}, voor de hoofdring en elke map. Ook met ＋ in de command-editor. Het wiel groeit zo nodig mee.")),
            (L.T("Thema"), L.T("Vensters in licht, donker of volgens Windows."))),

        new(L.T("Beheer"), L.T("Installatie per gebruiker, zonder administratorrechten."), Kind.List, null,
            (L.T("Updates"), Updater.Enabled ? L.T("Controle bij het opstarten en elke 24 uur. Er wordt altijd eerst gevraagd of je wilt bijwerken.")
                : L.T("Download een nieuwe versie en start hem. Instellingen en commands blijven bewaard.")),
            (L.T("Verwijderen", "programma"), L.T("Via Instellingen › Algemeen of via Windows › Geïnstalleerde apps. Je kunt je instellingen bewaren.")),
            (L.T("Programma"), @"%LOCALAPPDATA%\Programs\Roos Works Command Wheel"),
            (L.T("Instellingen, commands en back-ups"), L.T(@"%APPDATA%\Roos Works Command Wheel, te openen met Settings Folder.")),
            (L.T("Netwerkverkeer"), Updater.Enabled ? L.T("Alleen de updatecontrole en downloads, via https. Er worden geen gegevens verstuurd.")
                : L.T("Geen: de app maakt zelf geen verbinding met internet.")),
            (L.T("Meer informatie"), L.T("What's new? toont de wijzigingen per versie. Versie en licentie staan bij About in het systeemvakmenu.")),
            (L.T("Taal"), L.F($"{L.Languages.Select(l => L.BaseOf(l.Code)).Distinct().Count()} talen, bij Instellingen › Algemeen. Kan ook de taal van Windows volgen."))),
    };

    /// <summary>Alleen voor de --render ontwikkelmodus: alle pagina's vastleggen en het bladeren controleren.</summary>
    internal void TestPages(string outDir, string suffix)
    {
        void Expect(bool ok, string what) { if (!ok) throw new InvalidOperationException(what); }
        void Click(Button b) => ((System.Windows.Automation.Provider.IInvokeProvider)new System.Windows.Automation.Peers.ButtonAutomationPeer(b)).Invoke();
        foreach (var name in Images)
            Expect(Load(name + "-licht") != null && Load(name + "-donker") != null, $"Afbeelding {name} ontbreekt; zie --render-guide");
        var tooHigh = new List<string>();
        ShowPage(0, animate: false);
        Expect(!_previous.IsEnabled && _next.IsEnabled, "Eerste pagina: alleen vooruit");
        for (int i = 0; i < _pages.Count; i++)
        {
            Expect(_index == i, "Pijl vooruit moet één pagina verder gaan");
            _content.UpdateLayout();
            PreviewRenderer.Pump(250);
            PreviewRenderer.SaveWindow(this, System.IO.Path.Combine(outDir, $"handleiding-{i + 1}{suffix}.png"));
            if (_scroll.ScrollableHeight >= 1) tooHigh.Add($"pagina {i + 1}: {_scroll.ScrollableHeight:0} te hoog");
            if (_next.IsEnabled) { Click(_next); PreviewRenderer.Pump(20); }
        }
        Expect(_index == _pages.Count - 1 && !_next.IsEnabled && _previous.IsEnabled, "Laatste pagina: alleen terug");
        ShowPage(_pages.Count);
        Expect(_index == _pages.Count - 1, "Voorbij de laatste pagina bladeren mag niet");
        Click(_previous);
        PreviewRenderer.Pump(20);
        Expect(tooHigh.Count == 0, "Handleiding past niet zonder scrollen: " + string.Join(", ", tooHigh));
        Expect(_index == _pages.Count - 2, "Pijl terug moet één pagina terug gaan");
    }
}
