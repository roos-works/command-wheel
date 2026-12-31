using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace CommandWiel;

/// <summary>Instellingenvenster met live voorbeeld van het wiel.</summary>
internal sealed class SettingsWindow : Window
{
    readonly App _app;
    AppSettings _w;
    readonly WheelControl _preview = new();
    readonly CutBorder _dimOverlay = new() { CornerRadius = new CornerRadius(12) };
    bool _loading, _closing;

    TextBox _hotkeyBox = null!, _cancelBox = null!;
    TextBlock _hotkeyHint = null!, _cancelHint = null!, _themeDesc = null!, _effectiveSize = null!, _targetHelp = null!;
    ComboBox _mode = null!, _theme = null!, _font = null!, _paste = null!, _target = null!, _uiTheme = null!, _speed = null!, _screen = null!, _language = null!;
    TextBlock _pasteHelp = null!;
    readonly TextBlock _saveStatus = new() { FontSize = 12.5 };
    readonly Button _saveButton = Ui.Btn(L.T("Opslaan"), "Primary");
    System.Windows.Threading.DispatcherTimer? _dirtyTimer;

    /// <summary>Opslaan-knop alleen actief als er iets gewijzigd is.</summary>
    void UpdateSaveButton()
    {
        bool dirty = HasUnsavedChanges();
        _saveButton.IsEnabled = dirty;
        if (dirty && _saveStatus.Text.StartsWith("✓")) _saveStatus.Text = "";
    }

    bool HasUnsavedChanges() =>
        System.Text.Json.JsonSerializer.Serialize(_w, ConfigStore.Json) !=
        System.Text.Json.JsonSerializer.Serialize(_app.Settings, ConfigStore.Json);
    Slider _size = null!, _fontSize = null!, _opacity = null!, _slots = null!;
    CheckBox _dim = null!, _anim = null!, _cmdPreview = null!, _numbers = null!, _enter = null!, _startup = null!, _lastUsed = null!,
        _rcOn = null!, _rcAdmin = null!, _rcEnter = null!;

    public SettingsWindow(App app)
    {
        _app = app;
        _w = app.Settings.Clone();

        Ui.StyleWindow(this);
        Title = L.F($"Roos Works Command Wheel {Setup.CurrentVersionText} – Instellingen");
        Width = 1320; Height = 860; MinWidth = 1080; MinHeight = 640;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        // Links het zijpaneel met de bladzijden, rechts de gekozen bladzijde met het voorbeeld ernaast.
        BuildForm();
        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(232) });
        root.ColumnDefinitions.Add(new ColumnDefinition());
        root.Children.Add(BuildSide());

        var main = new Grid { Margin = new Thickness(32, 0, 32, 0) };
        main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        main.RowDefinitions.Add(new RowDefinition());
        main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _pageTitle.Margin = new Thickness(0, 34, 0, 12);
        main.Children.Add(_pageTitle);

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(520) });
        body.ColumnDefinitions.Add(new ColumnDefinition());
        body.Children.Add(_tabs);
        var preview = BuildPreview();
        Grid.SetColumn(preview, 1);
        body.Children.Add(preview);
        Grid.SetRow(body, 1);
        main.Children.Add(body);

        var footer = BuildFooter();
        Grid.SetRow(footer, 2);
        main.Children.Add(footer);
        Grid.SetColumn(main, 1);
        root.Children.Add(main);
        Look.OwnTitleBar(this, root);

        Content = root;
        LoadValues();
        RefreshPreview();
        Closing += (_, e) =>
        {
            if (!HasUnsavedChanges()) return;
            var r = Dialog.AskSave(this, L.T("de instellingen"));
            _closing = true; // opslaan met een andere taal mag het venster dan niet opnieuw openen
            if (r == MessageBoxResult.Cancel || (r == MessageBoxResult.Yes && !Save())) { e.Cancel = true; _closing = false; }
        };
        // Vensterthema terugzetten naar wat er opgeslagen is.
        Closed += (_, _) => { _dirtyTimer?.Stop(); Ui.SetTheme(_app.Settings.UiTheme); };

        // Wijzigingen bijhouden (alle velden), zodat Opslaan alleen actief is als er iets te bewaren is.
        _dirtyTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _dirtyTimer.Tick += (_, _) => UpdateSaveButton();
        _dirtyTimer.Start();
    }

    // ---- Opbouw ------------------------------------------------------------

    static Slider MakeSlider(double min, double max, double step, Func<double, string> format, out UIElement host)
    {
        var slider = new Slider
        {
            Minimum = min, Maximum = max, TickFrequency = step, IsSnapToTickEnabled = true,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var value = new TextBlock
        {
            Width = 64, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
            Foreground = Ui.Text, FontFamily = Look.Strong, FontWeight = FontWeights.SemiBold,
        };
        slider.ValueChanged += (_, _) => value.Text = format(slider.Value);
        var dock = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        DockPanel.SetDock(value, Dock.Right);
        dock.Children.Add(value);
        dock.Children.Add(slider);
        host = dock;
        return slider;
    }

    readonly TabControl _tabs = new TabControl { ItemContainerStyle = (Style)Application.Current.FindResource("PageItem") }.Style("Pages");
    readonly TextBlock _pageTitle = new() { FontFamily = Look.Heading, FontSize = 26, FontWeight = FontWeights.SemiBold };
    readonly List<RadioButton> _nav = new();

    /// <summary>Nieuwe bladzijde, met een knop in het zijpaneel; geeft het paneel terug waar de regels in komen.</summary>
    StackPanel AddTab(string title, string icon)
    {
        var panel = new StackPanel();
        int index = _tabs.Items.Count;
        _tabs.Items.Add(new TabItem
        {
            Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 24, 0) },
        });
        System.Windows.Automation.AutomationProperties.SetName((TabItem)_tabs.Items[^1], title);
        var nav = Look.Nav(title, icon);
        nav.GroupName = "Bladzijden";
        nav.Checked += (_, _) => _tabs.SelectedIndex = index;
        _nav.Add(nav);
        return panel;
    }

    /// <summary>Zijpaneel: naam van de app, de bladzijden, knoppen naar andere vensters en onderaan de versie.</summary>
    UIElement BuildSide()
    {
        var dock = new DockPanel();
        var traces = Look.Traces();
        DockPanel.SetDock(traces, Dock.Bottom);
        dock.Children.Add(traces);
        var about = new StackPanel { Margin = new Thickness(24, 8, 16, 4) };
        about.Children.Add(RunStatus());
        about.Children.Add(Ui.Help("Created by Roos Works"));
        DockPanel.SetDock(about, Dock.Bottom);
        dock.Children.Add(about);

        var top = new StackPanel();
        top.Children.Add(Look.AppName());
        foreach (var n in _nav) top.Children.Add(n);
        top.Children.Add(Look.Line(12, 12));
        top.Children.Add(Look.NavButton(L.T("What's new?"), "News", L.T("Alle wijzigingen per versie"), () => new ChangelogWindow { Owner = this }.ShowDialog()));
        top.Children.Add(Look.NavButton(L.T("Handleiding"), "Guide", L.T("Korte uitleg van het programma en de functies"), () => new GuideWindow(_app.Settings) { Owner = this }.ShowDialog()));
        top.Children.Add(Look.NavButton(L.T("Settings Folder"), "Folder", L.T("De map met je instellingen, commands en back-ups openen"), () => _app.OpenConfigFolder()));
        top.Children.Add(Look.NavButton(L.T("Fout melden…"), "Report", null, () => new BugReportWindow { Owner = this }.ShowDialog()));
        dock.Children.Add(new ScrollViewer { Content = top, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });

        void Follow()
        {
            if (_tabs.SelectedIndex < 0) return;
            _nav[_tabs.SelectedIndex].IsChecked = true;
            _pageTitle.Text = (string)_nav[_tabs.SelectedIndex].Content;
        }
        _tabs.SelectionChanged += (_, e) => { if (ReferenceEquals(e.OriginalSource, _tabs)) Follow(); };
        _tabs.SelectedIndex = 0;
        Follow();
        return new Border { Background = Ui.Side, Child = dock };
    }

    void BuildForm()
    {
        var general = AddTab(L.T("Algemeen"), "Settings");

        // ---- Sneltoets
        var hk = AddTab(L.T("Sneltoets"), "Keyboard");
        hk.Children.Add(Ui.Row(L.T("Wiel openen met"),
            BuildHotkeyField(out _hotkeyBox, out _hotkeyHint, () => _w.Hotkey, v => _w.Hotkey = v, isCancel: false)));

        _mode = new ComboBox();
        _mode.Items.Add(L.T("Klikken – richten en klikken"));
        _mode.Items.Add(L.T("Vasthouden – loslaten kiest (zoals in games)"));
        _mode.SelectionChanged += (_, _) => { if (!_loading) { _w.SelectionMode = (WheelSelectionMode)_mode.SelectedIndex; RefreshPreview(); } };
        hk.Children.Add(Ui.Row(L.T("Selecteren"), _mode,
            L.T("Bij 'Vasthouden' houd je de sneltoets ingedrukt, richt je met de muis en laat je los om te kiezen.")));

        hk.Children.Add(Ui.Row(L.T("Typen annuleren"),
            BuildHotkeyField(out _cancelBox, out _cancelHint, () => _w.CancelHotkey, v => _w.CancelHotkey = v, isCancel: true),
            L.T("Stopt een lopende typactie direct, bijvoorbeeld bij een heel lange klembordtekst. " +
            "De toets is alleen tijdens het typen in gebruik; daarbuiten werkt hij gewoon zoals altijd.")));

        // ---- Algemeen
        _language = new ComboBox { ItemTemplate = Flags.Template() };
        _language.Items.Add(new LanguageChoice(Flags.Windows, L.F($"Taal van Windows volgen (nu: {L.Languages.First(l => l.Code == L.Resolve(L.FollowWindows)).Name})")));
        foreach (var l in L.Languages) _language.Items.Add(new LanguageChoice(Flags.Get(l.Code), l.Name));
        _language.SelectionChanged += (_, _) =>
        {
            if (!_loading && _language.SelectedIndex >= 0)
                _w.Language = _language.SelectedIndex == 0 ? L.FollowWindows : L.Languages[_language.SelectedIndex - 1].Code;
        };
        general.Children.Add(Ui.Row(L.T("Taal"), _language, L.T("Actief na Opslaan. Namen van je eigen knoppen en de licentie worden niet vertaald.")));
        var edit = Ui.Btn(L.T("Commands bewerken…"), "Primary");
        edit.HorizontalAlignment = HorizontalAlignment.Left;
        edit.Click += (_, _) => _app.EditCommands();
        general.Children.Add(Ui.Row(L.T("Commands"), edit, L.T("Mappen, commands, websites, programma's, servers en klembordknoppen toevoegen, wijzigen en ordenen.")));
        var import = Ui.Btn(L.T("Importeren…"));
        import.Click += (_, _) => _app.ImportCommands();
        var export = Ui.Btn(L.T("Exporteren…"));
        export.Margin = new Thickness(8, 0, 0, 0);
        export.Click += (_, _) => { if (CommandEditorWindow.ExportWithDialog(this, _app.Commands) != null) Ui.ShowToast((Grid)Content, L.T("Commands geëxporteerd")); };
        var transfer = new StackPanel { Orientation = Orientation.Horizontal };
        transfer.Children.Add(import);
        transfer.Children.Add(export);
        general.Children.Add(Ui.Row(L.T("Set commands"), transfer, L.T("Bewaar je hele set in een bestand, of neem een set van een collega of andere pc over.")));
        _startup = new CheckBox { Content = L.T("Starten bij aanmelden in Windows") };
        _startup.Click += (_, _) => _w.StartWithWindows = _startup.IsChecked == true;
        general.Children.Add(Ui.Row(L.T("Opstarten"), _startup));

        var inst = new StackPanel();
        if (Setup.RunningFromInstallDir)
        {
            inst.Children.Add(new CutBorder
            {
                Background = Ui.B("SuccessBg"), CornerRadius = new CornerRadius(6), Padding = new Thickness(9, 3, 9, 4), Margin = new Thickness(0, 5, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = new TextBlock { Text = L.T("✓  Geïnstalleerd"), Foreground = Ui.Success, FontFamily = Look.Strong, FontWeight = FontWeights.SemiBold },
            });
            inst.Children.Add(Ui.Help(Setup.InstallDir));
            var un = Ui.Btn(L.T("Verwijderen…"), "Danger");
            un.HorizontalAlignment = HorizontalAlignment.Left;
            un.Margin = new Thickness(0, 8, 0, 0);
            un.Click += (_, _) => { Close(); _app.UninstallFromSettings(); };
            inst.Children.Add(un);
        }
        else
        {
            inst.Children.Add(new TextBlock
            {
                Text = Setup.IsInstalled ? L.F($"Losse kopie (versie {Setup.InstalledVersion?.ToString(3)} is geïnstalleerd)") : L.T("Niet geïnstalleerd (losse kopie)"),
                FontFamily = Look.Strong, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 7, 0, 0), TextWrapping = TextWrapping.Wrap,
            });
            var ins = Ui.Btn(Setup.IsInstalled ? L.T("Deze versie installeren…") : L.T("Installeren…"));
            ins.HorizontalAlignment = HorizontalAlignment.Left;
            ins.Margin = new Thickness(0, 8, 0, 0);
            ins.Click += (_, _) => { Close(); _app.InstallFromSettings(); };
            inst.Children.Add(ins);
        }
        general.Children.Add(Ui.Row(L.T("Installatie"), inst));
        var check = Ui.Btn(L.T("Controleren op updates"));
        check.HorizontalAlignment = HorizontalAlignment.Left;
        var checkResult = Ui.Help(L.F($"Je gebruikt versie {Setup.CurrentVersionText}. Er wordt ook automatisch gecontroleerd."));
        check.Click += async (_, _) =>
        {
            check.IsEnabled = false;
            checkResult.Text = L.T("Bezig met controleren…");
            checkResult.Text = await _app.CheckForUpdatesAsync(manual: true);
            check.IsEnabled = true;
        };
        var updates = new StackPanel();
        updates.Children.Add(check);
        updates.Children.Add(checkResult);
        if (Updater.Enabled) general.Children.Add(Ui.Row(L.T("Updates"), updates));
        var license = Ui.Btn(L.T("Licentie bekijken…"));
        license.HorizontalAlignment = HorizontalAlignment.Left;
        license.Click += (_, _) => LicenseWindow.Show(this);
        general.Children.Add(Ui.Row(L.T("Licentie"), license, L.T("Vrije software onder de GPL 3.0.\n© 2026 Roos Works")));

        // ---- Wiel
        var wheel = AddTab(L.T("Wiel"), "Wheel");
        _screen = new ComboBox();
        _screen.SelectionChanged += (_, _) => { if (!_loading && _screen.SelectedItem is ComboBoxItem { Tag: string v }) _w.WheelScreen = v; };
        wheel.Children.Add(Ui.Row(L.T("Openen op"), _screen,
            L.T("Bij een gekozen scherm opent het wiel in het midden daarvan en springt de muis mee. " +
            "Is dat scherm niet aangesloten, dan opent het wiel op je primaire scherm.")));
        wheel.Children.Add(Ui.Row(L.T("Verplaatsen"), new TextBlock
        {
            Text = L.T("Sleep het open wiel aan de middelste cirkel, ook naar een ander scherm."), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 7, 0, 0),
        }, L.T("Geldt voor die ene keer; de volgende keer opent het wiel weer op de plek hierboven.")));

        _slots = MakeSlider(AppSettings.MinSlots, AppSettings.MaxSlots, 1, v => $"{v:0}", out var slotsHost);
        _slots.ValueChanged += (_, _) => { if (!_loading) { _w.SlotCount = (int)_slots.Value; RefreshPreview(); } };
        wheel.Children.Add(Ui.Row(L.T("Knoppen per ring"), slotsHost,
            L.T("Geldt voor de hoofdring en voor elke map. Het wiel wordt vanzelf groter als dat nodig is.")));

        _lastUsed = new CheckBox { Content = L.T("Laatst gebruikte command op plek 1") };
        _lastUsed.Click += (_, _) => { _w.LastUsedFirst = _lastUsed.IsChecked == true; RefreshPreview(); };
        wheel.Children.Add(Ui.Row(L.T("Laatst gebruikt"), _lastUsed,
            L.T("De andere knoppen van de hoofdring schuiven dan een plek op, tot de eerste lege plek. Is de ring vol, dan komt er een plek bij. " +
            "Klembordknoppen tellen niet mee.")));

        _size = MakeSlider(300, 800, 10, v => $"{v:0} px", out var sizeHost);
        _size.ValueChanged += (_, _) => { if (!_loading) { _w.WheelSize = _size.Value; RefreshPreview(); } };
        var sizeStack = new StackPanel();
        sizeStack.Children.Add(sizeHost);
        _effectiveSize = Ui.Help("");
        sizeStack.Children.Add(_effectiveSize);
        wheel.Children.Add(Ui.Row(L.T("Grootte"), sizeStack));

        // ---- Weergave
        var look = AddTab(L.T("Weergave"), "Display");
        _uiTheme = new ComboBox();
        _uiTheme.Items.Add(L.T("☀  Licht"));
        _uiTheme.Items.Add(L.T("🌙  Donker"));
        _uiTheme.Items.Add(L.T("🖥  Windows-instelling volgen"));
        _uiTheme.SelectionChanged += (_, _) =>
        {
            if (_loading || _uiTheme.SelectedIndex < 0) return;
            _w.UiTheme = (UiTheme)_uiTheme.SelectedIndex;
            Ui.SetTheme(_w.UiTheme); // direct zichtbaar in alle vensters
        };
        look.Children.Add(Ui.Row(L.T("Thema vensters"), _uiTheme, L.T("Voor de instellingen en de command-editor. De stijl van het wiel kies je hieronder.")));
        _theme = new ComboBox();
        // Tijdens het bladeren door de lijst (muis of pijltjes) toont het voorbeeld de stijl al.
        foreach (var t in Themes.All)
        {
            var item = new PreviewComboItem(L.T(t.Name), () => PreviewStyle(t.Name));
            if (t.Name == Themes.NeonName) item.ContentTemplate = NeonTemplate();
            _theme.Items.Add(item);
        }
        _theme.DropDownClosed += (_, _) => PreviewStyle(null);
        _themeDesc = Ui.Help("");
        _theme.SelectionChanged += (_, _) =>
        {
            if (_theme.SelectedIndex < 0) return;
            var theme = Themes.All[_theme.SelectedIndex];
            string name = theme.Name;
            _themeDesc.Text = L.T(theme.Description);
            _neonRow.Visibility = name == Themes.NeonName ? Visibility.Visible : Visibility.Collapsed;
            if (_loading) return;
            _w.Theme = name;
            if (theme.PreferredFont != null) SelectFont(theme.PreferredFont);
            RefreshPreview();
        };
        var themeStack = new StackPanel();
        themeStack.Children.Add(_theme);
        themeStack.Children.Add(_themeDesc);
        look.Children.Add(Ui.Row(L.T("Stijl van het wiel"), themeStack));
        _neonRow = Ui.Row(L.T("Neonkleur"), BuildNeonPicker());
        look.Children.Add(_neonRow);

        var fontBox = new PreviewComboBox();
        fontBox.Highlighted += PreviewFont;
        fontBox.DropDownClosed += (_, _) => PreviewFont(null);
        _font = fontBox;
        _font.ItemsSource = FontList.Readable.Value;
        var itemFactory = new FrameworkElementFactory(typeof(TextBlock));
        itemFactory.SetBinding(TextBlock.TextProperty, new Binding("."));
        itemFactory.SetBinding(TextBlock.FontFamilyProperty, new Binding(".") { Converter = new FontConverter() });
        _font.ItemTemplate = new DataTemplate { VisualTree = itemFactory };
        _font.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
        _font.SelectionChanged += (_, _) => { if (!_loading && _font.SelectedItem is string f) { _w.FontFamily = f; RefreshPreview(); } };
        look.Children.Add(Ui.Row(L.T("Lettertype"), _font));

        _fontSize = MakeSlider(9, 24, 0.5, v => $"{v:0.#} pt", out var fsHost);
        _fontSize.ValueChanged += (_, _) => { if (!_loading) { _w.FontSize = _fontSize.Value; RefreshPreview(); } };
        look.Children.Add(Ui.Row(L.T("Lettergrootte"), fsHost));

        _opacity = MakeSlider(40, 100, 1, v => $"{v:0} %", out var opHost);
        _opacity.ValueChanged += (_, _) => { if (!_loading) { _w.Opacity = _opacity.Value / 100; RefreshPreview(); } };
        look.Children.Add(Ui.Row(L.T("Dekking"), opHost));

        _dim = new CheckBox { Content = L.T("Scherm achter het wiel dimmen") };
        _dim.Click += (_, _) => { _w.DimScreen = _dim.IsChecked == true; RefreshPreview(); };
        _anim = new CheckBox { Content = L.T("Animatie bij openen") };
        _anim.Click += (_, _) => _w.Animations = _anim.IsChecked == true;
        _cmdPreview = new CheckBox { Content = L.T("Command tonen in het midden") };
        _cmdPreview.Click += (_, _) => { _w.ShowCommandPreview = _cmdPreview.IsChecked == true; RefreshPreview(); };
        _numbers = new CheckBox { Content = L.T("Nummers tonen (toetsen 1–9)") };
        _numbers.Click += (_, _) => { _w.ShowNumbers = _numbers.IsChecked == true; RefreshPreview(); };
        var checks = new StackPanel { Margin = new Thickness(0, 3, 0, 0) };
        foreach (var cb in new[] { _dim, _anim, _cmdPreview, _numbers }) checks.Children.Add(cb);
        look.Children.Add(Ui.Row(L.T("Opties"), checks));

        // ---- Plakken
        var paste = AddTab(L.T("Plakken"), "Paste");
        _target = new ComboBox();
        _target.Items.Add(L.T("Laatst actieve venster"));
        _target.Items.Add(L.T("Klik om de plek te kiezen (zoals ClickPaste)"));
        _targetHelp = Ui.Help("");
        _target.SelectionChanged += (_, _) =>
        {
            UpdateTargetHelp();
            if (!_loading) _w.TargetMode = (TargetMode)_target.SelectedIndex;
        };
        var targetStack = new StackPanel();
        targetStack.Children.Add(_target);
        targetStack.Children.Add(_targetHelp);
        targetStack.Children.Add(Ui.Help(L.T("Per command te overschrijven in de command-editor.")));
        paste.Children.Add(Ui.Row(L.T("Plakken in"), targetStack));

        _enter = new CheckBox { Content = L.T("Automatisch Enter na het command") };
        _enter.Click += (_, _) => { _w.PressEnterByDefault = _enter.IsChecked == true; RefreshPreview(); };
        paste.Children.Add(Ui.Row(L.T("Uitvoeren"), _enter,
            L.T("Aan = het command wordt direct uitgevoerd. Per command te overschrijven in de command-editor.")));

        _paste = new ComboBox();
        _paste.Items.Add(L.T("Typen (aanbevolen)"));
        _paste.Items.Add(L.T("Via klembord + Ctrl+V"));
        _paste.Items.Add(L.T("Toetsenbord-emulatie (echte toetsaanslagen)"));
        _pasteHelp = Ui.Help("");
        _paste.SelectionChanged += (_, _) =>
        {
            if (!_loading) _w.PasteMethod = (PasteMethod)_paste.SelectedIndex;
            UpdatePasteHelp();
        };
        var pasteStack = new StackPanel();
        pasteStack.Children.Add(_paste);
        pasteStack.Children.Add(_pasteHelp);
        paste.Children.Add(Ui.Row(L.T("Methode"), pasteStack));

        _speed = new ComboBox();
        foreach (var name in KeyboardEmulator.SpeedNames) _speed.Items.Add(name);
        _speed.SelectionChanged += (_, _) => { if (!_loading) _w.TypingSpeed = (TypingSpeed)_speed.SelectedIndex; };
        paste.Children.Add(Ui.Row(L.T("Typsnelheid"), _speed,
            L.T("Alleen bij toetsenbord-emulatie. Kies 'Langzaam' of 'Normaal' voor trage systemen zoals VM-consoles.")));

        // ---- Rechtermuisknop
        var right = AddTab(L.T("Rechtsklik"), "Mouse");
        _rcOn = new CheckBox { Content = L.T("Openen in een nieuw PowerShell-venster") };
        _rcOn.Click += (_, _) => { _w.RightClickTerminal = _rcOn.IsChecked == true; UpdateRightClick(); RefreshPreview(); };
        right.Children.Add(Ui.Row(L.T("Rechtsklik"), _rcOn,
            L.T("Uit = rechtsklik gaat terug of sluit het wiel. Op mappen, lege vakken, websites, RDP-, tekst- en klembordknoppen blijft dat altijd zo. Een programma start met rechtsklik als administrator.")));
        _rcAdmin = new CheckBox { Content = L.T("Openen als administrator") };
        _rcAdmin.Click += (_, _) => _w.RightClickAdmin = _rcAdmin.IsChecked == true;
        right.Children.Add(Ui.Row(L.T("Rechten"), _rcAdmin,
            L.T("Windows vraagt dan elke keer om toestemming. Per command te overschrijven in de command-editor. " +
            "Draait Roos Works Command Wheel zelf als administrator, dan is elk venster dat ook.")));
        _rcEnter = new CheckBox { Content = L.T("Command direct uitvoeren (Enter)") };
        _rcEnter.Click += (_, _) => _w.RightClickEnter = _rcEnter.IsChecked == true;
        right.Children.Add(Ui.Row(L.T("Uitvoeren"), _rcEnter,
            L.T("Uit = het command staat klaar en je drukt zelf op Enter. Commands met {cursor} worden nooit direct uitgevoerd.")));
    }

    UIElement BuildPreview()
    {
        var dock = new DockPanel();
        var title = Ui.CardTitle(L.T("Voorbeeld"));
        DockPanel.SetDock(title, Dock.Top);
        dock.Children.Add(title);
        var help = Ui.Help(L.T("Klik op een knop om hem te bewerken in de command-editor."));
        DockPanel.SetDock(help, Dock.Bottom);
        dock.Children.Add(help);

        var stage = new Grid { ClipToBounds = true };
        stage.Children.Add(Look.Stage());
        stage.Children.Add(_dimOverlay);
        stage.Children.Add(new Viewbox
        {
            Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(20),
            Child = _preview,
        });
        _preview.MouseMove += (_, e) =>
        {
            _preview.HoverIndex = _preview.IndexFromPoint(e.GetPosition(_preview));
            _preview.Cursor = _preview.HoverIndex >= 0 ? Cursors.Hand : null;
        };
        _preview.MouseLeftButtonUp += (_, e) =>
        {
            int index = _preview.IndexFromPoint(e.GetPosition(_preview));
            if (index >= 0) EditFromPreview(index);
        };
        _preview.MouseLeave += (_, _) => _preview.HoverIndex = -1;
        dock.Children.Add(stage);
        dock.Margin = new Thickness(16, 0, 0, 0);
        return dock;
    }

    /// <summary>Versie en rechten, onderin het zijpaneel.</summary>
    static TextBlock RunStatus() => new()
    {
        Foreground = Ui.Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap,
        Text = L.F($"Versie {Setup.CurrentVersionText}  ·  {(App.IsElevated ? L.T("Draait als administrator") : L.T("Draait zonder administratorrechten"))}"),
        ToolTip = App.IsElevated ? null : L.T("Typen in vensters die als administrator draaien kan dan niet. Kies zo nodig 'Opnieuw starten als administrator' in het menu van het systeemvak-icoon."),
    };

    UIElement BuildFooter()
    {
        var bar = new DockPanel { Margin = new Thickness(0, 16, 0, 22), LastChildFill = false };
        var defaults = Ui.Btn(L.T("Standaardwaarden"));
        defaults.Click += (_, _) =>
        {
            _w = new AppSettings { Hotkey = _w.Hotkey, CancelHotkey = _w.CancelHotkey, StartWithWindows = _w.StartWithWindows, Language = _w.Language };
            LoadValues();
            RefreshPreview();
            Ui.SetTheme(_w.UiTheme);
        };
        DockPanel.SetDock(defaults, Dock.Left);
        bar.Children.Add(defaults);
        _saveStatus.Margin = new Thickness(14, 0, 0, 0);
        _saveStatus.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(_saveStatus, Dock.Left);
        bar.Children.Add(_saveStatus);

        var save = _saveButton;
        save.MinWidth = 110;
        save.IsDefault = true;
        save.IsEnabled = false;
        save.Click += (_, _) => Save();
        var cancel = Ui.Btn(L.T("Sluiten"));
        cancel.MinWidth = 100;
        cancel.Margin = new Thickness(0, 0, 8, 0);
        cancel.IsCancel = true;
        cancel.Click += (_, _) => Close();
        DockPanel.SetDock(save, Dock.Right);
        DockPanel.SetDock(cancel, Dock.Right);
        bar.Children.Add(save);
        bar.Children.Add(cancel);
        return bar;
    }

    // ---- Gedrag ------------------------------------------------------------

    void LoadValues()
    {
        _loading = true;
        _language.SelectedIndex = 1 + Array.FindIndex(L.Languages, l => l.Code == _w.Language); // niet gevonden = Windows volgen
        _hotkeyBox.Text = _w.Hotkey;
        _hotkeyHint.Text = HotkeyIdle;
        _cancelBox.Text = _w.CancelHotkey;
        _cancelHint.Text = HotkeyIdle;
        _mode.SelectedIndex = (int)_w.SelectionMode;
        _theme.SelectedIndex = Themes.All.ToList().IndexOf(Themes.Get(_w.Theme));
        _neonRow.Visibility = Themes.Get(_w.Theme).Name == Themes.NeonName ? Visibility.Visible : Visibility.Collapsed;
        UpdateNeonPicker(_w.NeonColor);
        _themeDesc.Text = L.T(Themes.Get(_w.Theme).Description);
        _screen.Items.Clear();
        foreach (var (value, text) in Screens.Choices(_w.WheelScreen))
            _screen.Items.Add(new ComboBoxItem { Content = text, Tag = value, IsSelected = value == _w.WheelScreen });
        _slots.Value = _w.SlotCount;
        _size.Value = _w.WheelSize;
        SelectFont(_w.FontFamily);
        _fontSize.Value = _w.FontSize;
        _opacity.Value = Math.Round(_w.Opacity * 100);
        _dim.IsChecked = _w.DimScreen;
        _anim.IsChecked = _w.Animations;
        _cmdPreview.IsChecked = _w.ShowCommandPreview;
        _numbers.IsChecked = _w.ShowNumbers;
        _lastUsed.IsChecked = _w.LastUsedFirst;
        _target.SelectedIndex = (int)_w.TargetMode;
        _paste.SelectedIndex = (int)_w.PasteMethod;
        _speed.SelectedIndex = (int)_w.TypingSpeed;
        _uiTheme.SelectedIndex = (int)_w.UiTheme;
        _enter.IsChecked = _w.PressEnterByDefault;
        _startup.IsChecked = _w.StartWithWindows;
        _rcOn.IsChecked = _w.RightClickTerminal;
        _rcAdmin.IsChecked = _w.RightClickAdmin;
        _rcEnter.IsChecked = _w.RightClickEnter;
        UpdateRightClick();
        _loading = false;
        UpdateTargetHelp();
        UpdatePasteHelp();
    }

    void UpdateRightClick() => _rcAdmin.IsEnabled = _rcEnter.IsEnabled = _w.RightClickTerminal;

    void UpdatePasteHelp()
    {
        if (_pasteHelp == null || _speed == null) return;
        _speed.IsEnabled = _paste.SelectedIndex == (int)PasteMethod.Keyboard;
        _pasteHelp.Text = _paste.SelectedIndex switch
        {
            1 => L.T("Zet het command op het klembord en drukt Ctrl+V. Je klembord wordt daarna teruggezet."),
            2 => L.T("Drukt elke toets afzonderlijk in via scancodes, met Shift/AltGr volgens je toetsenbordindeling, " +
                 "in het gekozen tempo. Werkt ook in RDP/VM-consoles, iLO/iDRAC en vensters die plakken weigeren."),
            _ => L.T("Typt de tekst in één keer als tekens. Werkt in elk consolevenster en laat je klembord met rust."),
        };
    }

    void UpdateTargetHelp()
    {
        if (_targetHelp == null) return;
        _targetHelp.Text = _target.SelectedIndex == 1
            ? L.T("Na het kiezen verschijnt een kruisdradencursor: klik op het venster of veld waar het command moet komen. " +
              "Rechtsklik of Esc annuleert.")
            : L.T("Het command gaat naar het venster dat actief was toen je de sneltoets indrukte.");
    }

    void SelectFont(string family)
    {
        var match = (_font.ItemsSource as List<string>)?
            .FirstOrDefault(f => string.Equals(f, family, StringComparison.OrdinalIgnoreCase));
        if (match != null)
        {
            bool was = _loading;
            _loading = true;
            _font.SelectedItem = match;
            _loading = was;
            _w.FontFamily = match;
        }
    }

    // ---- Neonkleuren ---------------------------------------------------------

    UIElement _neonRow = null!;
    readonly Dictionary<string, Border> _neonRings = new();
    readonly TextBlock _neonName = Ui.Help("");

    /// <summary>Neon in de keuzelijst: naam met alle kleuren erachter, zodat je ziet dat er iets te kiezen is.</summary>
    static DataTemplate NeonTemplate()
    {
        static FrameworkElementFactory Make(Type type, params (DependencyProperty Property, object Value)[] values)
        {
            var f = new FrameworkElementFactory(type);
            foreach (var (property, value) in values) f.SetValue(property, value);
            return f;
        }
        var name = Make(typeof(TextBlock), (VerticalAlignmentProperty, VerticalAlignment.Center));
        name.SetBinding(TextBlock.TextProperty, new Binding("."));
        var dots = Make(typeof(StackPanel), (StackPanel.OrientationProperty, Orientation.Horizontal));
        foreach (var c in NeonColors.All)
            dots.AppendChild(Make(typeof(Ellipse), (WidthProperty, 8.0), (HeightProperty, 8.0), (MarginProperty, new Thickness(1.5, 0, 1.5, 0)),
                (Shape.FillProperty, new SolidColorBrush(c.Line))));
        // Donkere ondergrond, net als bij de kleurkiezer: anders vallen geel en wit weg in het lichte thema.
        var pill = Make(typeof(Border), (Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(0x12, 0x12, 0x2A))), (Border.CornerRadiusProperty, new CornerRadius(8)),
            (Border.PaddingProperty, new Thickness(6, 4, 6, 4)), (MarginProperty, new Thickness(10, 0, 8, 0)), (VerticalAlignmentProperty, VerticalAlignment.Center));
        pill.AppendChild(dots);
        var row = Make(typeof(StackPanel), (StackPanel.OrientationProperty, Orientation.Horizontal));
        row.AppendChild(name);
        row.AppendChild(pill);
        row.AppendChild(Make(typeof(TextBlock), (TextBlock.TextProperty, L.F($"{NeonColors.All.Count} kleuren")), (TextBlock.FontSizeProperty, 12.0),
            (OpacityProperty, 0.75), (VerticalAlignmentProperty, VerticalAlignment.Center)));
        return new DataTemplate { VisualTree = row };
    }

    /// <summary>Rij oplichtende bolletjes; eroverheen bewegen toont de kleur in het voorbeeld, klikken kiest hem.</summary>
    UIElement BuildNeonPicker()
    {
        var wrap = new WrapPanel { Margin = new Thickness(-3, 0, 0, 0) };
        foreach (var c in NeonColors.All)
        {
            var dot = new Ellipse
            {
                Width = 20, Height = 20, Fill = new SolidColorBrush(c.Line),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = c.Line, BlurRadius = 9, ShadowDepth = 0, Opacity = 0.9 },
            };
            // Donkere ondergrond: zo zijn ook geel en wit goed zichtbaar in het lichte thema.
            var ring = new CutBorder
            {
                Width = 36, Height = 36, CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(2.5),
                Background = new SolidColorBrush(Color.FromRgb(0x12, 0x12, 0x2A)), BorderBrush = Brushes.Transparent, Child = dot,
            };
            _neonRings[c.Name] = ring;
            var b = Ui.Btn("", "Ghost");
            b.Content = ring;
            b.Padding = new Thickness(1);
            b.Margin = new Thickness(0, 0, 3, 3);
            b.ToolTip = L.T(c.Name);
            System.Windows.Automation.AutomationProperties.SetName(b, L.T(c.Name));
            b.Click += (_, _) => { _w.NeonColor = c.Name; UpdateNeonPicker(c.Name); RefreshPreview(); };
            b.MouseEnter += (_, _) => PreviewNeon(c.Name);
            b.MouseLeave += (_, _) => PreviewNeon(null);
            b.GotKeyboardFocus += (_, _) => PreviewNeon(c.Name);
            b.LostKeyboardFocus += (_, _) => PreviewNeon(null);
            wrap.Children.Add(b);
        }
        var sp = new StackPanel();
        sp.Children.Add(wrap);
        sp.Children.Add(_neonName);
        return sp;
    }

    void UpdateNeonPicker(string selected)
    {
        foreach (var (name, ring) in _neonRings) ring.BorderBrush = name == selected ? Ui.Accent : Brushes.Transparent;
        _neonName.Text = L.T(selected);
    }

    void PreviewNeon(string? color)
    {
        _neonName.Text = L.T(color ?? _w.NeonColor);
        var s = _w.Clone();
        s.NeonColor = color ?? _w.NeonColor;
        ShowInPreview(s);
    }

    // ---- Voorbeeld -----------------------------------------------------------

    /// <summary>Toont tijdelijk een andere stijl in het voorbeeld (null = de gekozen stijl). Wijzigt de instellingen niet.</summary>
    internal void PreviewStyle(string? name)
    {
        var s = _w.Clone();
        if (name != null)
        {
            s.Theme = name;
            if (name != _w.Theme && Themes.Get(name).PreferredFont is { } font) s.FontFamily = font;
        }
        ShowInPreview(s);
    }

    /// <summary>Toont tijdelijk een ander lettertype in het voorbeeld (null = het gekozen lettertype).</summary>
    void PreviewFont(string? family)
    {
        var s = _w.Clone();
        if (family != null) s.FontFamily = family;
        ShowInPreview(s);
    }

    /// <summary>Alleen voor de --render ontwikkelmodus: elk tabblad vastleggen en de schermkeuze controleren.</summary>
    internal void TestTabs(string outDir)
    {
        foreach (TabItem tab in _tabs.Items)
        {
            tab.IsSelected = true;
            string name = System.Windows.Automation.AutomationProperties.GetName(tab);
            PreviewRenderer.SaveWindow(this, System.IO.Path.Combine(outDir, $"tab-{name}.png"));
        }
        if (HasUnsavedChanges()) throw new InvalidOperationException("Bladeren door tabbladen is geen wijziging");
        _screen.SelectedIndex = 1;
        if (_w.WheelScreen != Screens.Primary || !HasUnsavedChanges()) throw new InvalidOperationException("Schermkeuze moet als wijziging tellen");
        _screen.SelectedIndex = 0;
        if (HasUnsavedChanges()) throw new InvalidOperationException("Schermkeuze terugzetten is geen wijziging");
    }

    /// <summary>Alleen voor de --render ontwikkelmodus: sluiten met wijzigingen. "Opslaan" wordt niet geklikt, dat zou echte instellingen schrijven.</summary>
    internal void TestCloseUnsaved(string outDir)
    {
        void Expect(bool ok, string what) { if (!ok) throw new InvalidOperationException(what); }
        bool closed = false;
        Closed += (_, _) => closed = true;
        _slots.Value = 12;
        Expect(HasUnsavedChanges(), "Aantal knoppen moet als wijziging tellen");
        MessageBoxResult answer = MessageBoxResult.Cancel;
        int asked = 0;
        Dialog.TestHook = d =>
        {
            asked++;
            PreviewRenderer.SaveWindow(d, System.IO.Path.Combine(outDir, "vraag-opslaan.png"));
            var peer = new System.Windows.Automation.Peers.ButtonAutomationPeer(d.Buttons[answer]);
            ((System.Windows.Automation.Provider.IInvokeProvider)peer).Invoke();
        };
        Close();
        Expect(asked == 1 && !closed && IsVisible && _w.SlotCount == 12, "Annuleren moet het venster met de wijziging open laten");
        answer = MessageBoxResult.No;
        Close();
        Expect(asked == 2 && closed && _app.Settings.SlotCount == 10, "Niet opslaan moet sluiten zonder te bewaren");
        Dialog.TestHook = null;
    }

    /// <summary>Alleen voor --selftest-language: taal kiezen (0 = Windows volgen) en op Opslaan klikken.</summary>
    internal void TestChooseLanguage(int index)
    {
        _language.SelectedIndex = index;
        UpdateSaveButton();
        if (!_saveButton.IsEnabled) throw new InvalidOperationException("Taal kiezen moet als wijziging tellen");
        _saveButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    }

    /// <summary>Alleen voor de --render ontwikkelmodus: de open keuzelijst met talen.</summary>
    internal FrameworkElement TestOpenLanguages()
    {
        _language.IsDropDownOpen = true;
        PreviewRenderer.Pump(300);
        return (FrameworkElement)((System.Windows.Controls.Primitives.Popup)_language.Template.FindName("PART_Popup", _language)).Child;
    }

    internal string TestState => $"{Title} | {_saveButton.Content is not null} | {_saveStatus.Text} | tab {_tabs.SelectedIndex} | wijzigingen {HasUnsavedChanges()}";

    internal void ShowTab(int index) { _tabs.SelectedIndex = index; UpdateLayout(); }

    /// <summary>Alleen voor de --render ontwikkelmodus: ruimte die op dit tabblad overblijft; negatief = er moet gescrold worden.</summary>
    internal double SpareHeight(int index)
    {
        ShowTab(index);
        var scroll = (ScrollViewer)((TabItem)_tabs.SelectedItem).Content;
        return scroll.ViewportHeight - ((FrameworkElement)scroll.Content).DesiredSize.Height;
    }

    /// <summary>Alleen voor de --render ontwikkelmodus: plek van de regels op de open bladzijde.</summary>
    internal Rect CardBounds()
    {
        var card = (FrameworkElement)((ScrollViewer)((TabItem)_tabs.SelectedItem).Content).Content;
        card.UpdateLayout();
        return card.TransformToAncestor((Visual)Content).TransformBounds(new Rect(-12, -8, card.ActualWidth + 24, card.DesiredSize.Height + 16));
    }

    /// <summary>Alleen voor de --render ontwikkelmodus.</summary>
    internal void TestRightClick(string outDir)
    {
        ShowTab(5);
        void Toggle() => _rcOn.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        _rcOn.IsChecked = false; Toggle();
        if (_rcAdmin.IsEnabled || _rcEnter.IsEnabled) throw new InvalidOperationException("Opties moeten grijs zijn als rechtsklik uit staat");
        _rcEnter.BringIntoView();
        PreviewRenderer.SaveWindow(this, System.IO.Path.Combine(outDir, "rechtsklik-uit.png"));
        _rcOn.IsChecked = true; Toggle();
        if (!_rcAdmin.IsEnabled || !_rcEnter.IsEnabled) throw new InvalidOperationException("Opties moeten weer aan zijn");
        PreviewRenderer.SaveWindow(this, System.IO.Path.Combine(outDir, "rechtsklik-aan.png"));
        if (HasUnsavedChanges()) throw new InvalidOperationException("Uit en weer aan is geen wijziging");
    }

    /// <summary>Alleen voor de --render ontwikkelmodus.</summary>
    internal void TestStylePreview(string outDir)
    {
        ShowTab(3);
        void Highlight(int i, bool on) => typeof(ComboBoxItem)
            .GetMethod("SetIsHighlighted", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(_theme.Items[i], new object[] { on });
        string file(string n) => System.IO.Path.Combine(outDir, n);
        int neon = Themes.All.ToList().FindIndex(t => t.Name == Themes.NeonName);

        Highlight(neon, true);
        if (HasUnsavedChanges()) throw new InvalidOperationException("Bladeren mag niets wijzigen");
        PreviewRenderer.SaveWindow(this, file("stijl-hover-neon.png"));
        Highlight(neon, false);
        PreviewStyle(null);

        _theme.SelectedIndex = neon;
        _w.NeonColor = "Fel oranje";
        UpdateNeonPicker(_w.NeonColor);
        RefreshPreview();
        if (!HasUnsavedChanges()) throw new InvalidOperationException("Neonkleur moet als wijziging tellen");
        UpdateLayout();
        ((FrameworkElement)_theme).BringIntoView(new Rect(0, -60, 100, 420));
        PreviewRenderer.SaveWindow(this, file("neonkleur-gekozen.png"));

        // Aanwijzen van een neonkleur via het echte MouseEnter-event van de knop
        void Mouse(string color, RoutedEvent ev)
        {
            DependencyObject d = _neonRings[color];
            while (d is not Button) d = VisualTreeHelper.GetParent(d);
            ((Button)d).RaiseEvent(new MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0) { RoutedEvent = ev });
        }
        string before = System.Text.Json.JsonSerializer.Serialize(_w, ConfigStore.Json);
        void Expect(bool ok, string what) { if (!ok) throw new InvalidOperationException(what); }
        Mouse("Limegroen", System.Windows.Input.Mouse.MouseEnterEvent);
        Expect(_preview.Shown.NeonColor == "Limegroen", "Neonkleur moet bij aanwijzen in het voorbeeld staan");
        PreviewRenderer.SaveWindow(this, file("neonkleur-hover.png"));
        Mouse("Limegroen", System.Windows.Input.Mouse.MouseLeaveEvent);
        Expect(_preview.Shown.NeonColor == "Fel oranje", "Na weggaan moet de gekozen neonkleur terugkomen");

        // Lettertype: lijst openen en een regel markeren
        _font.IsDropDownOpen = true;
        Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        var row = Enumerable.Range(0, _font.Items.Count).Select(i => _font.ItemContainerGenerator.ContainerFromIndex(i))
            .OfType<PreviewComboItem>().First(i => (string)i.Content != _w.FontFamily);
        typeof(ComboBoxItem).GetMethod("SetIsHighlighted", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(row, new object[] { true });
        Expect(_preview.Shown.FontFamily == (string)row.Content, "Lettertype moet bij aanwijzen in het voorbeeld staan");
        PreviewRenderer.SaveWindow(this, file("lettertype-hover.png"));
        _font.IsDropDownOpen = false;
        PreviewRenderer.Pump(600); // de lijst sluit met een korte animatie
        Expect(_preview.Shown.FontFamily == _w.FontFamily, "Na sluiten moet het gekozen lettertype terugkomen");
        Expect(before == System.Text.Json.JsonSerializer.Serialize(_w, ConfigStore.Json), "Aanwijzen mag de instellingen niet wijzigen");
    }

    void ShowInPreview(AppSettings s)
    {
        var theme = Themes.Get(s);
        _preview.Configure(s, theme);
        _dimOverlay.Background = new SolidColorBrush(s.DimScreen ? theme.Backdrop : Colors.Transparent);
    }

    /// <summary>Klik in het voorbeeld. Met "laatst gebruikt" op plek 1 staan de knoppen niet op hun eigen plek: zoek die dan op.</summary>
    void EditFromPreview(int index)
    {
        int real = RealIndex(index);
        if (real >= 0) _app.EditCommandAt(real);
        else _app.EditCommands();
    }

    int RealIndex(int index)
    {
        if (!_w.LastUsedFirst) return index;
        if (index == 0) return -1; // geen vaste plek in de indeling
        var item = _preview.Items[index];
        return item.IsPlaceholder ? index : _app.Commands.IndexOf(item);
    }

    /// <summary>Alleen voor de --render ontwikkelmodus: het laatst gebruikte command in het voorbeeld.</summary>
    internal void TestLastUsed(string outDir)
    {
        void Expect(bool ok, string what) { if (!ok) throw new InvalidOperationException(what); }
        LastUsed.Remember(_app.Commands[1].Items![2], save: false);
        Expect(!_w.LastUsedFirst && !_preview.Items[0].IsLastUsed, "Laatst gebruikt moet standaard uit staan");
        ShowTab(2);
        void Toggle(bool on) { _lastUsed.IsChecked = on; _lastUsed.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); }
        Toggle(true);
        Expect(HasUnsavedChanges() && _preview.Items[0].IsLastUsed && ReferenceEquals(_preview.Items[1], _app.Commands[0]), "Laatst gebruikt moet vooraan staan");
        Expect(RealIndex(0) == -1 && RealIndex(1) == 0 && RealIndex(3) == 2, "Klik in het voorbeeld moet de juiste knop openen");
        PreviewRenderer.SaveWindow(this, System.IO.Path.Combine(outDir, "laatst-gebruikt.png"));
        Toggle(false);
        Expect(!HasUnsavedChanges() && !_preview.Items[0].IsLastUsed, "Weer uitzetten moet alles terugzetten");
    }

    /// <summary>De command-editor heeft het aantal knoppen opgeslagen. Neem dat over, tenzij hier al iets anders gekozen is.</summary>
    internal void OnSlotCountSaved(int before, int now)
    {
        if (_w.SlotCount != before) return;
        _w.SlotCount = now;
        bool was = _loading;
        _loading = true;
        _slots.Value = now;
        _loading = was;
        RefreshPreview();
    }

    public void RefreshPreview()
    {
        ShowInPreview(_w);
        _preview.ClipboardPreview = App.GetClipboardText();
        if (_w.LastUsedFirst)
        {
            var ring = LastUsed.Arrange(_app.Commands, LastUsed.Find(_app.Commands), _w.SlotCount);
            _preview.SetItems(ring, "Roos Works Command Wheel", Math.Max(0, ring.Count - _w.SlotCount));
        }
        else _preview.SetItems(_app.Commands, "Roos Works Command Wheel");
        _preview.Hint = _w.SelectionMode == WheelSelectionMode.Hold
            ? L.T("Richt met de muis en laat de sneltoets los")
            : L.T("Richt en klik · Esc sluit");

        double eff = _w.EffectiveWheelSize;
        _effectiveSize.Text = eff > _w.WheelSize + 0.5
            ? L.F($"Automatisch vergroot naar {eff:0} px, zodat {_w.SlotCount} knoppen goed passen.")
            : L.F($"Werkelijke grootte: {eff:0} px.");
        _effectiveSize.Foreground = eff > _w.WheelSize + 0.5 ? Ui.Accent : Ui.Muted;
    }

    static string HotkeyIdle => L.T("Klik in het vak en druk de nieuwe combinatie in.");
    static string HotkeyChanged => L.T("Nieuwe sneltoets – wordt actief na Opslaan.");

    /// <summary>Invoerveld voor een sneltoets. Bij de annuleer-sneltoets zijn ook losse Esc en Pause toegestaan.</summary>
    UIElement BuildHotkeyField(out TextBox boxOut, out TextBlock hintOut, Func<string> get, Action<string> set, bool isCancel)
    {
        var box = new TextBox
        {
            IsReadOnly = true, IsReadOnlyCaretVisible = false, FontFamily = Look.Strong, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand, FontSize = 14,
        };
        var hint = Ui.Help(HotkeyIdle);
        string capturing = isCancel ? L.T("Klik ergens anders om te stoppen.") : L.T("Esc = stoppen zonder wijziging");

        box.GotKeyboardFocus += (_, _) =>
        {
            _app.SuspendHotkey();
            box.Text = isCancel ? L.T("Druk nu op een toets of combinatie…") : L.T("Druk nu op een toetscombinatie…");
            hint.Text = capturing;
        };
        box.LostKeyboardFocus += (_, _) =>
        {
            _app.ResumeHotkey();
            box.Text = get();
            if (hint.Text != HotkeyChanged) hint.Text = HotkeyIdle;
        };
        box.PreviewKeyDown += (_, e) =>
        {
            e.Handled = true;
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            var mods = Keyboard.Modifiers;
            if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) mods |= ModifierKeys.Windows;

            if (!isCancel && key == Key.Escape && mods == ModifierKeys.None) { _mode.Focus(); return; }
            if (Hotkey.IsModifierKey(key)) { box.Text = Hotkey.Format(mods, Key.None) + "+…"; return; }

            var hk = new Hotkey(mods, key);
            string? problem = HotkeyProblem(hk, isCancel);
            if (problem != null)
            {
                box.Text = hk.ToString();
                hint.Text = problem;
                return;
            }
            if (hk.ToString() != get())
            {
                set(hk.ToString());
                hint.Text = HotkeyChanged;
            }
            _mode.Focus();
        };

        boxOut = box;
        hintOut = hint;
        var sp = new StackPanel();
        sp.Children.Add(box);
        sp.Children.Add(hint);
        return sp;
    }

    string? HotkeyProblem(Hotkey hk, bool isCancel)
    {
        if (!(isCancel ? hk.IsValidCancel : hk.IsValid))
            return isCancel
                ? L.T("Gebruik Esc, Pause, een F-toets, of een combinatie met Ctrl, Alt, Shift of Win.")
                : L.T("Gebruik minstens één van Ctrl, Alt, Shift of Win (of alleen een F-toets).");
        if (isCancel && Hotkey.TryParse(_w.Hotkey, out var main) && hk == main) return L.F($"{hk} is al de sneltoets om het wiel te openen.");
        if (!isCancel && Hotkey.TryParseCancel(_w.CancelHotkey, out var cancel) && hk == cancel) return L.F($"{hk} is al de sneltoets om typen te annuleren.");
        return _app.FindCommandByHotkey(hk) is { } cmd ? L.F($"{hk} wordt al gebruikt door het command '{cmd.DisplayLabel}'.") : null;
    }

    /// <summary>Opslaan en toepassen; het venster blijft open.</summary>
    bool Save()
    {
        string language = L.Code;
        var error = _app.ApplySettings(_w.Clone());
        if (error != null)
        {
            Dialog.Message(this, DialogKind.Warning, L.T("Opslaan is niet gelukt"), error);
            return false;
        }
        _w = _app.Settings.Clone(); // genormaliseerde waarden overnemen
        if (L.Code != language && !_closing) { Dispatcher.InvokeAsync(_app.ReopenSettings); return true; }
        ConfirmSaved();
        return true;
    }

    internal void ConfirmSaved()
    {
        _saveStatus.Text = L.F($"✓  Opgeslagen om {DateTime.Now:HH:mm}");
        _saveStatus.Foreground = Ui.Success;
        UpdateSaveButton();
        _hotkeyHint.Text = _cancelHint.Text = HotkeyIdle;
        Ui.ShowToast((Grid)Content, L.T("Instellingen opgeslagen"));
    }

    /// <summary>Bij het wisselen van taal komt er een nieuw venster voor in de plaats.</summary>
    internal void TakePlaceOf(SettingsWindow old)
    {
        if (old.WindowState == WindowState.Normal)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = old.Left; Top = old.Top; Width = old.Width; Height = old.Height;
        }
        else WindowState = old.WindowState;
        _tabs.SelectedIndex = old._tabs.SelectedIndex;
    }
}

/// <summary>Keuzelijst-item dat meldt wanneer het gemarkeerd wordt (muis erover of pijltjestoetsen).</summary>
internal sealed class PreviewComboItem : ComboBoxItem
{
    readonly Action _highlighted;

    public PreviewComboItem(string text, Action highlighted) : this(highlighted) => Content = text;

    public PreviewComboItem(Action highlighted)
    {
        _highlighted = highlighted;
        // Impliciete stijlen gelden niet voor afgeleide typen.
        SetResourceReference(StyleProperty, typeof(ComboBoxItem));
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == IsHighlightedProperty && IsHighlighted) _highlighted();
    }
}

/// <summary>Keuzelijst met teksten die meldt welke regel gemarkeerd is, ook bij een lange (gevirtualiseerde) lijst.</summary>
internal sealed class PreviewComboBox : ComboBox
{
    public event Action<string>? Highlighted;

    public PreviewComboBox() => SetResourceReference(StyleProperty, typeof(ComboBox));

    protected override DependencyObject GetContainerForItemOverride()
    {
        PreviewComboItem item = null!;
        // De inhoud wordt pas later door WPF ingevuld, dus opvragen op het moment van markeren.
        item = new PreviewComboItem(() => { if (item.Content is string s) Highlighted?.Invoke(s); });
        return item;
    }
}