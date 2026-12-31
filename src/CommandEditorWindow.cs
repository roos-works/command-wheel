using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using EditingCommands = System.Windows.Documents.EditingCommands;

namespace CommandWiel;

/// <summary>Grafische editor voor mappen, commands en klembordknoppen, met live voorbeeld van het wiel.</summary>
internal sealed class CommandEditorWindow : Window
{
    static readonly string[] IconChoices =
    {
        "📡", "🌐", "📶", "🖥", "💻", "💾", "🗄", "⚙", "🔧", "🛠", "🧰", "🔐", "🔑", "🛡", "👤", "👥",
        "📋", "📁", "📂", "🗂", "🔍", "🧪", "🚀", "⚡", "🔌", "🖨", "☁", "🔄", "⏻", "🧹", "📝", "📊",
        "📈", "✅", "❌", "⚠", "🌍", "🏢", "📞", "✉", "🕒", "🗑", "🖱", "⌨", "🔔", "⭐", "❓", "🐞",
    };

    readonly App _app;
    List<CommandItem> _root = new();
    readonly TreeView _tree = new();
    readonly Dictionary<CommandItem, TreeViewItem> _nodes = new();
    readonly HashSet<CommandItem> _expanded = new();
    EmptySlot? _emptySlot;
    readonly ContentControl _detailHost = new() { Focusable = false, Margin = new Thickness(0, 0, 20, 0) };
    readonly Grid _traces = Look.Traces();
    readonly WheelControl _preview = new();
    readonly TextBlock _ringInfo = new() { Foreground = Ui.Muted, FontSize = 12, Margin = new Thickness(0, 0, 0, 8) };
    readonly TextBlock _breadcrumb = new() { Foreground = Brushes.White, Opacity = 0.9, FontSize = 13 };
    readonly Button _saveButton = Ui.Btn(L.T("Opslaan"), "Primary");
    readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
    Button _up = null!, _down = null!, _dup = null!, _del = null!;
    CommandItem? _selected;
    bool _dirty, _rebuilding;
    TextBox? _nameBox;
    readonly Button _undoButton = Ui.Btn(L.T("Ongedaan maken")), _redoButton = Ui.Btn(L.T("Opnieuw"));

    /// <summary>Aantal plekken per ring. Een toegevoegde plek komt pas bij Opslaan in de instellingen.</summary>
    int Slots { get; set; }
    /// <summary>Het aantal volgens de instellingen, zoals de editor dat het laatst zag.</summary>
    int _settingSlots;
    readonly Button _grow = Ui.Btn(L.T("Plek toevoegen")), _growPreview = Ui.Btn("", "Primary", "＋");

    public CommandEditorWindow(App app)
    {
        _app = app;
        Slots = _settingSlots = app.Settings.SlotCount;
        Ui.StyleWindow(this);
        Title = L.F($"Roos Works Command Wheel {Setup.CurrentVersionText} – Commands bewerken");
        Width = 1650; Height = 1025; MinWidth = 1020; MinHeight = 620;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(400) });
        root.ColumnDefinitions.Add(new ColumnDefinition());
        root.Children.Add(BuildTreeSide());

        var main = new Grid { Margin = new Thickness(32, 0, 32, 0) };
        main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        main.RowDefinitions.Add(new RowDefinition());
        main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var title = new TextBlock
        {
            Text = L.T("Commands bewerken"), FontFamily = Look.Heading, FontSize = 26, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 34, 0, 18), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
        };
        main.Children.Add(title);
        var transfer = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 34, 0, 18),
        };
        var import = Ui.Btn(L.T("Importeren…"));
        import.ToolTip = L.T("Een set commands uit een bestand laden");
        import.Click += (_, _) => Import();
        var export = Ui.Btn(L.T("Exporteren…"));
        export.ToolTip = L.T("Deze set commands in een bestand bewaren");
        export.Margin = new Thickness(8, 0, 0, 0);
        export.Click += (_, _) => Export();
        var backups = Ui.Btn(L.T("Restore"));
        backups.ToolTip = L.T("Een eerder opgeslagen set terugzetten");
        backups.Margin = new Thickness(0, 0, 8, 0);
        backups.Click += (_, _) => RestoreBackup();
        transfer.Children.Add(backups);
        transfer.Children.Add(import);
        transfer.Children.Add(export);
        main.Children.Add(transfer);

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star), MinWidth = 420 });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var preview = BuildPreviewSide();
        Grid.SetColumn(preview, 1);
        body.Children.Add(_detailHost);
        body.Children.Add(preview);
        Grid.SetRow(body, 1);
        main.Children.Add(body);
        // Smal venster (klein laptopscherm): zonder voorbeeld, zodat het bewerken zelf genoeg ruimte houdt.
        root.SizeChanged += (_, e) =>
        {
            bool narrow = e.NewSize.Width < 1080;
            preview.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
            body.ColumnDefinitions[1].Width = narrow ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            // Opgemeten, want de knoppen zijn niet in elke taal even breed.
            title.Visibility = Visibility.Visible;
            title.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            transfer.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (title.DesiredSize.Width + transfer.DesiredSize.Width + 16 > e.NewSize.Width - 464) title.Visibility = Visibility.Collapsed;
            _undoButton.Content = narrow ? Glyph("\uE7A7") : L.T("Ongedaan maken");
            _redoButton.Content = narrow ? Glyph("\uE7A6") : L.T("Opnieuw");
            _status.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
            _traces.Visibility = e.NewSize.Height < 800 ? Visibility.Collapsed : Visibility.Visible;
        };

        var footer = BuildFooter();
        Grid.SetRow(footer, 2);
        main.Children.Add(footer);
        Grid.SetColumn(main, 1);
        root.Children.Add(main);
        Look.OwnTitleBar(this, root);
        Content = root;

        PreviewKeyDown += OnPreviewKeyDown;
        Closing += OnClosing;

        Load(_app.Commands);
        ProgramIcons.Loaded += OnIconLoaded;
        Closed += (_, _) => ProgramIcons.Loaded -= OnIconLoaded;
        _ = LoadProgramsAsync();
    }

    /// <summary>Zoekt op de achtergrond welke programma's er zijn; daarna kloppen ook de namen en "niet gevonden" in de indeling.</summary>
    async System.Threading.Tasks.Task LoadProgramsAsync()
    {
        await Programs.LoadAsync(refresh: true);
        foreach (var it in App.AllItems(_root).Where(i => i.IsProgram)) RefreshHeader(it);
    }

    void OnIconLoaded(object? sender, EventArgs e)
    {
        foreach (var it in App.AllItems(_root).Where(i => i.IsProgram && string.IsNullOrWhiteSpace(i.Icon))) RefreshHeader(it);
    }

    /// <summary>De soorten knoppen die je kunt toevoegen. Zonder Create: servers uit een CSV-bestand, die komen samen in een map.</summary>
    static (string Text, string Icon, string Tip, string About, Func<CommandItem>? Create)[] Kinds => new (string, string, string, string, Func<CommandItem>?)[]
    {
        (L.T("Command"), "＋", L.T("Nieuw command toevoegen"), L.T("Tekst plakken of typen in een venster"), NewCommand),
        (L.T("Standaardtekst"), CommandItem.TextIcon, L.T("Knop die een vaste tekst plakt, met of zonder opmaak"), L.T("Plakt een vaste tekst, ook met opmaak"), NewText),
        (L.T("Map"), "📁", L.T("Nieuwe map (submenu) toevoegen"), L.T("Submenu met eigen knoppen"), NewFolder),
        (L.T("Klembord"), "📋", L.T("Knop die de inhoud van het klembord plakt"), L.T("Plakt of typt wat je hebt gekopieerd"), NewClipboard),
        (L.T("Website"), "🌐", L.T("Knop die een website opent in een browser naar keuze"), L.T("Opent een adres in een browser naar keuze"), NewWebsite),
        (L.T("Programma"), "🚀", L.T("Knop die een geïnstalleerd programma start"), L.T("Start een geïnstalleerd programma"), NewProgram),
        ("RDP", CommandItem.RdpIcon, L.T("Knop die verbinding maakt met een server via Extern bureaublad"), L.T("Verbindt met een server via Extern bureaublad"), NewRdp),
        (L.T("RDP uit CSV…"), "📥", L.T("Knoppen toevoegen voor alle servers in een CSV-bestand"), L.T("Maakt een map met knoppen voor een lijst servers"), null),
    };

    /// <summary>Grote knop met icoon, naam en korte uitleg, voor een lege plek.</summary>
    internal static Button Tile(string text, string icon, string about, bool primary)
    {
        var badge = new CutBorder
        {
            Width = 44, Height = 44, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center,
            Background = primary ? Ui.Accent : Ui.BadgeBg,
            Child = new TextBlock
            {
                Text = icon, FontFamily = Ui.IconFont, FontSize = 21, Foreground = primary ? Ui.B("OnAccent") : Ui.Accent,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(new TextBlock { Text = text, FontFamily = Look.Heading, FontSize = 16, FontWeight = FontWeights.SemiBold });
        words.Children.Add(new TextBlock { Text = about, FontSize = 12, Foreground = Ui.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        var row = new DockPanel();
        DockPanel.SetDock(badge, Dock.Left);
        row.Children.Add(badge);
        row.Children.Add(words);
        var b = new Button { Content = row, Style = (Style)Application.Current.FindResource("Tile"), Height = 88, Margin = new Thickness(0, 0, 12, 12) };
        System.Windows.Automation.AutomationProperties.SetName(b, text);
        System.Windows.Automation.AutomationProperties.SetHelpText(b, about);
        return b;
    }

    // ---- Opbouw ---------------------------------------------------------------

    /// <summary>Zijpaneel met de indeling van het wiel.</summary>
    UIElement BuildTreeSide()
    {
        var dock = new DockPanel();

        var top = new StackPanel();
        DockPanel.SetDock(top, Dock.Top);
        top.Children.Add(Ui.CardTitle(L.T("Indeling")));
        top.Children.Add(_ringInfo);
        var how = Ui.Help(L.T("Klik op een lege plek om er iets neer te zetten."));
        how.Margin = new Thickness(0, -4, 0, 10);
        top.Children.Add(how);
        dock.Children.Add(top);

        var bottom = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        for (int i = 0; i < 4; i++) bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = i == 3 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
        _up = Ui.Btn("", "", "▲"); _up.ToolTip = L.T("Eén plek eerder in het wiel (ook naar een leeg vak)"); _up.Click += (_, _) => Move(-1);
        _down = Ui.Btn("", "", "▼"); _down.ToolTip = L.T("Eén plek later in het wiel (ook naar een leeg vak)"); _down.Click += (_, _) => Move(1);
        _down.Margin = new Thickness(6, 0, 0, 0);
        _dup = Ui.Btn(L.T("Dupliceren")); _dup.Margin = new Thickness(6, 0, 0, 0); _dup.Click += (_, _) => Duplicate();
        _del = Ui.Btn(L.T("Verwijderen"), "Danger"); _del.HorizontalAlignment = HorizontalAlignment.Right; _del.Click += (_, _) => Delete();
        Grid.SetColumn(_down, 1); Grid.SetColumn(_dup, 2); Grid.SetColumn(_del, 3);
        bottom.Children.Add(_up); bottom.Children.Add(_down); bottom.Children.Add(_dup); bottom.Children.Add(_del);
        DockPanel.SetDock(bottom, Dock.Bottom);
        dock.Children.Add(bottom);

        _grow.Margin = new Thickness(0, 10, 0, 0);
        _growPreview.Width = _growPreview.Height = 40;
        _growPreview.FontSize = 20;
        _growPreview.Padding = new Thickness(0);
        _growPreview.HorizontalAlignment = HorizontalAlignment.Right;
        _growPreview.VerticalAlignment = VerticalAlignment.Bottom;
        _growPreview.Margin = new Thickness(0, 0, 14, 14);
        foreach (var b in new[] { _grow, _growPreview })
        {
            b.ToolTip = GrowTip;
            System.Windows.Automation.AutomationProperties.SetName(b, L.T("Plek toevoegen"));
            b.Click += (_, _) => Grow(CurrentRing);
        }
        DockPanel.SetDock(_grow, Dock.Bottom);
        dock.Children.Add(_grow);

        ScrollViewer.SetHorizontalScrollBarVisibility(_tree, ScrollBarVisibility.Disabled);
        _tree.SelectedItemChanged += (_, _) =>
        {
            if (_rebuilding) return;
            var tag = (_tree.SelectedItem as TreeViewItem)?.Tag;
            _selected = tag as CommandItem;
            _emptySlot = tag as EmptySlot;
            RememberPath();
            ShowDetail();
            RefreshPreview();
            UpdateButtons();
        };
        dock.Children.Add(_tree);

        var side = new DockPanel();
        var name = Look.AppName();
        DockPanel.SetDock(name, Dock.Top);
        side.Children.Add(name);
        DockPanel.SetDock(_traces, Dock.Bottom);
        side.Children.Add(_traces);
        side.Children.Add(new Border { Child = dock, Padding = new Thickness(24, 4, 14, 14) });
        return new Border { Background = Ui.Side, Child = side };
    }


    /// <summary>Alleen voor de --render ontwikkelmodus: de indeling in het zijpaneel, tot deze hoogte.</summary>
    internal Rect TreeBounds(double height)
    {
        var card = (FrameworkElement)((FrameworkElement)_tree.Parent).Parent;
        return new Rect(card.TranslatePoint(new Point(0, 0), (UIElement)Content), new Size(card.ActualWidth, height));
    }

    FrameworkElement BuildPreviewSide()
    {
        var dock = new DockPanel();
        var title = Ui.CardTitle(L.T("Voorbeeld"));
        DockPanel.SetDock(title, Dock.Top);
        dock.Children.Add(title);
        var help = Ui.Help(L.T("Klik op een knop om hem te bewerken, op een lege plek om er iets neer te zetten, " +
                           "of in het midden om een map omhoog te gaan."));
        help.Margin = new Thickness(0, 8, 0, 0);
        DockPanel.SetDock(help, Dock.Bottom);
        dock.Children.Add(help);

        var stage = new Grid();
        stage.Children.Add(Look.Stage());
        _breadcrumb.Margin = new Thickness(14, 10, 14, 0);
        _breadcrumb.VerticalAlignment = VerticalAlignment.Top;
        stage.Children.Add(_breadcrumb);
        stage.Children.Add(new Viewbox
        {
            Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(14, 36, 14, 14),
            Child = _preview,
        });
        _preview.Cursor = Cursors.Hand;
        _preview.MouseLeftButtonUp += OnPreviewClick;
        stage.Children.Add(_growPreview);
        dock.Children.Add(stage);
        return dock;
    }

    static TextBlock Glyph(string icon) => new() { Text = icon, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontWeight = FontWeights.Normal };

    UIElement BuildFooter()
    {
        var bar = new DockPanel { Margin = new Thickness(0, 16, 0, 22), LastChildFill = false };
        var defaults = Ui.Btn(L.T("Opnieuw beginnen…"));
        defaults.ToolTip = L.T("Vervang alles door een leeg wiel of een kant-en-klare set");
        defaults.Click += (_, _) =>
        {
            var start = new StartWindow(_app.Settings, reset: true) { Owner = this };
            start.ShowDialog();
            if (start.Chosen is { } set) Replace(set);
        };
        DockPanel.SetDock(defaults, Dock.Left);
        bar.Children.Add(defaults);
        System.Windows.Automation.AutomationProperties.SetName(_undoButton, L.T("Ongedaan maken"));
        System.Windows.Automation.AutomationProperties.SetName(_redoButton, L.T("Opnieuw"));
        _undoButton.ToolTip = L.T("Laatste wijziging ongedaan maken (Ctrl+Z)");
        _undoButton.Click += (_, _) => Undo();
        _redoButton.ToolTip = L.T("Ongedaan gemaakte wijziging opnieuw uitvoeren (Ctrl+Y)");
        _redoButton.Click += (_, _) => Redo();
        foreach (var b in new[] { _undoButton, _redoButton })
        {
            b.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(b, Dock.Left);
            bar.Children.Add(b);
        }
        DockPanel.SetDock(_status, Dock.Left);
        bar.Children.Add(_status);

        var save = _saveButton;
        save.MinWidth = 110;
        save.IsEnabled = false;
        save.Click += (_, _) => Save();
        var close = Ui.Btn(L.T("Sluiten"));
        close.MinWidth = 100;
        close.Margin = new Thickness(0, 0, 8, 0);
        close.Click += (_, _) => Close();
        DockPanel.SetDock(save, Dock.Right);
        DockPanel.SetDock(close, Dock.Right);
        bar.Children.Add(save);
        bar.Children.Add(close);
        return bar;
    }

    // ---- Model ------------------------------------------------------------------

    /// <summary>Vervangt alles door een andere set; terug te halen met Ongedaan maken en pas definitief na Opslaan.</summary>
    internal void Replace(List<CommandItem> set)
    {
        Load(set, undoable: true);
        MarkDirty();
    }

    /// <param name="undoable">true = de vorige indeling is met Ongedaan maken terug te halen (importeren, back-up, standaardset).</param>
    void Load(IEnumerable<CommandItem> items, bool undoable = false)
    {
        _root = items.Select(i => i.DeepClone()).ToList();
        _expanded.Clear();
        _fresh.Clear();
        _emptySlot = null;
        _dirty = false;
        if (undoable) Record();
        else
        {
            _undo.Clear();
            _redo.Clear();
            _current = _saved = Capture();
        }
        UpdateStatus();
        RebuildTree(_root.FirstOrDefault(i => !i.IsPlaceholder));
    }

    // ---- Ongedaan maken -----------------------------------------------------------

    /// <summary>Een eerdere indeling. Path = de plek die toen gekozen was (index per ring), om dezelfde knop weer te tonen.</summary>
    sealed record State(string Json, List<CommandItem> Items, int Slots, int[]? Path)
    {
        public bool Same(State o) => Json == o.Json && Slots == o.Slots;
    }

    const int MaxUndo = 100;
    readonly List<State> _undo = new(), _redo = new();
    State _current = new("", new(), 0, null), _saved = new("", new(), 0, null);
    int[]? _path;
    TextBoxBase? _typingIn;
    /// <summary>Het grote tekstvak van een standaardtekst, als dat open staat.</summary>
    RichTextBox? _richBox;
    DateTime _typedAt;
    readonly Dictionary<string, TextBox> _fields = new();

    State Capture() => new(JsonSerializer.Serialize(_root, ConfigStore.Json), _root.ConvertAll(i => i.DeepClone()), Slots, _path);

    /// <summary>Tekstvak in de details. Ctrl+Z loopt daar ook via Ongedaan maken, dus niet via het geheugen van het tekstvak zelf.</summary>
    TextBox Field(string key, TextBox box)
    {
        box.IsUndoEnabled = false;
        _fields[key] = box;
        return box;
    }

    /// <summary>Legt een wijziging vast. Doortypen in hetzelfde vak telt als één stap.</summary>
    void Record()
    {
        var now = Capture();
        if (now.Same(_current)) return;
        TextBoxBase? box = _richBox is { IsKeyboardFocused: true } ? _richBox : _fields.Values.FirstOrDefault(b => b.IsKeyboardFocused);
        bool typing = box != null && ReferenceEquals(box, _typingIn) && DateTime.UtcNow - _typedAt < TimeSpan.FromSeconds(1.2);
        _typingIn = box;
        _typedAt = DateTime.UtcNow;
        if (!typing || _undo.Count == 0)
        {
            _undo.Add(_current with { Path = _path });
            if (_undo.Count > MaxUndo) _undo.RemoveAt(0);
        }
        _redo.Clear();
        _current = now;
    }

    internal void Undo() => Step(_undo, _redo);
    internal void Redo() => Step(_redo, _undo);

    void Step(List<State> from, List<State> to)
    {
        if (from.Count == 0) return;
        var state = from[^1];
        from.RemoveAt(from.Count - 1);
        to.Add(_current with { Path = _path });
        string? field = _fields.FirstOrDefault(f => f.Value.IsKeyboardFocused).Key;
        bool inText = _richBox is { IsKeyboardFocused: true };

        var open = _expanded.Select(PathOf).Where(p => p != null).ToList();
        _root = state.Items.ConvertAll(i => i.DeepClone());
        Slots = state.Slots;
        _expanded.Clear();
        foreach (var p in open)
            if (ItemAt(p!, out _) is { IsGroup: true } folder) _expanded.Add(folder);
        _current = state;
        _typingIn = null;
        _dirty = !state.Same(_saved);
        UpdateStatus();

        List<CommandItem>? ring = null;
        var item = state.Path == null ? null : ItemAt(state.Path, out ring);
        if (item is { IsPlaceholder: false }) RebuildTree(item);
        else RebuildTree(null, ring == null ? null : new EmptySlot(ring, state.Path![^1]));

        // Verder typen in hetzelfde vak moet kunnen.
        if (field != null && _fields.TryGetValue(field, out var box))
        {
            box.Focus();
            box.CaretIndex = box.Text.Length;
        }
        else if (inText && _richBox != null)
        {
            _richBox.Focus();
            _richBox.CaretPosition = _richBox.Document.ContentEnd;
        }
        else _tree.Focus();
    }

    int[]? PathOf(CommandItem item)
    {
        var path = new List<int>();
        for (CommandItem? i = item; i != null;)
        {
            if (ParentList(i) is not { } ring) return null;
            path.Insert(0, ring.IndexOf(i));
            i = OwnerOf(ring);
        }
        return path.ToArray();
    }

    CommandItem? ItemAt(int[] path, out List<CommandItem>? ring)
    {
        ring = _root;
        for (int d = 0; ; d++)
        {
            var item = path[d] < ring.Count ? ring[path[d]] : CommandItem.Empty;
            if (d == path.Length - 1) return item;
            if (!item.IsGroup) { ring = null; return null; }
            ring = item.Items!;
        }
    }

    /// <summary>Onthoudt wat er gekozen is, zodat Ongedaan maken daar weer naartoe gaat.</summary>
    void RememberPath() => _path = _selected != null ? PathOf(_selected)
        : _emptySlot == null ? null
        : OwnerOf(_emptySlot.Ring) is { } owner ? PathOf(owner)?.Append(_emptySlot.Index).ToArray()
        : new[] { _emptySlot.Index };

    static CommandItem NewCommand() => new() { Label = L.T("Nieuw command"), Command = "" };
    static CommandItem NewFolder() => new() { Label = L.T("Nieuwe map"), Icon = "📁", Items = new List<CommandItem>() };
    static CommandItem NewWebsite() => new() { Label = L.T("Website"), Icon = "🌐", Command = "", Action = CommandItem.WebsiteAction };
    static CommandItem NewProgram() => new() { Label = L.T("Programma"), Command = "", Action = CommandItem.ProgramAction };
    static CommandItem NewRdp() => new() { Label = "RDP", Icon = CommandItem.RdpIcon, Command = "", Action = CommandItem.RdpAction };
    static CommandItem NewText() => new() { Label = L.T("Standaardtekst"), Icon = CommandItem.TextIcon, Command = "", Action = CommandItem.TextAction };
    static CommandItem NewClipboard() => new() { Label = L.T("Klembord plakken"), Icon = "📋", Action = CommandItem.ClipboardAction };

    List<CommandItem>? ParentList(CommandItem item) => FindParent(_root, item);

    static List<CommandItem>? FindParent(List<CommandItem> list, CommandItem item)
    {
        if (list.Contains(item)) return list;
        foreach (var f in list.Where(i => i.IsGroup))
        {
            var r = FindParent(f.Items!, item);
            if (r != null) return r;
        }
        return null;
    }

    CommandItem? OwnerOf(List<CommandItem> list) => FindOwner(_root, list);

    static CommandItem? FindOwner(List<CommandItem> scope, List<CommandItem> list)
    {
        foreach (var f in scope.Where(i => i.IsGroup))
        {
            if (ReferenceEquals(f.Items, list)) return f;
            var r = FindOwner(f.Items!, list);
            if (r != null) return r;
        }
        return null;
    }

    string RingName(List<CommandItem> list)
    {
        var parts = new List<string>();
        var owner = OwnerOf(list);
        while (owner != null)
        {
            parts.Insert(0, owner.DisplayLabel);
            var parent = ParentList(owner);
            owner = parent == null ? null : OwnerOf(parent);
        }
        return parts.Count == 0 ? L.T("Hoofdring") : L.T("Hoofdring › ") + string.Join(" › ", parts);
    }

    IEnumerable<(string Name, List<CommandItem> List)> AllRings(CommandItem? exclude)
    {
        yield return (RingName(_root), _root);
        foreach (var r in Rings(_root, exclude)) yield return r;
    }

    IEnumerable<(string, List<CommandItem>)> Rings(List<CommandItem> list, CommandItem? exclude)
    {
        foreach (var f in list.Where(i => i.IsGroup && !ReferenceEquals(i, exclude)))
        {
            yield return (RingName(f.Items!), f.Items!);
            foreach (var r in Rings(f.Items!, exclude)) yield return r;
        }
    }

    // ---- Bewerkingen ------------------------------------------------------------

    /// <summary>Voegt toe op de gekozen lege plek, of anders op de eerstvolgende vrije plek. Andere knoppen schuiven nooit op.</summary>
    void AddItem(CommandItem item, List<CommandItem>? into = null, int? at = null)
    {
        List<CommandItem> target;
        int from = 0;
        if (into != null) { target = into; from = at ?? 0; }
        else if (_emptySlot != null) { target = _emptySlot.Ring; from = _emptySlot.Index; }
        else if (_selected == null) target = _root;
        else if (_selected.IsGroup) target = _selected.Items!;
        else { target = ParentList(_selected) ?? _root; from = target.IndexOf(_selected) + 1; }

        int index = Ring.FirstFree(target, Slots, from);
        if (index < 0)
        {
            Full(target);
            return;
        }
        Ring.Put(target, index, item);
        _fresh[item] = JsonSerializer.Serialize(item, ConfigStore.Json);
        MarkDirty();
        RebuildTree(item);
        Dispatcher.InvokeAsync(() => { _nameBox?.Focus(); _nameBox?.SelectAll(); },
            System.Windows.Threading.DispatcherPriority.Input);
    }

    static string GrowTip => L.T("Eén plek erbij in elke ring: de hoofdring en alle mappen. Minder plekken kan bij Instellingen › Wiel.");
    bool CanGrow(List<CommandItem> ring) => Slots < AppSettings.MaxSlots && Ring.FirstFree(ring, Slots) < 0;

    /// <summary>Maakt elke ring één plek groter en kiest die nieuwe plek, zodat je meteen ziet wat je er kunt neerzetten.</summary>
    void Grow(List<CommandItem> ring)
    {
        if (!CanGrow(ring)) return;
        int at = Slots++;
        MarkDirty();
        if (Ring.IsFree(ring, at)) RebuildTree(null, new EmptySlot(ring, at));
        else RebuildTree(ring[at]); // hier stond nog een verborgen knop: die is nu weer zichtbaar
    }

    /// <summary>Net toegevoegde knoppen, met hoe ze begonnen. Tot het opslaan kun je daarbij terug naar de keuze van de soort.</summary>
    readonly Dictionary<CommandItem, string> _fresh = new();
    Button? _back;

    /// <summary>Terug naar de keuze: maakt de plek weer leeg. Vraagt eerst om bevestiging als er al iets is ingevuld.</summary>
    void BackToChoice(CommandItem item)
    {
        if (ParentList(item) is not { } ring) return;
        if (JsonSerializer.Serialize(item, ConfigStore.Json) != _fresh.GetValueOrDefault(item) &&
            !Dialog.Confirm(this, L.T("Terug naar de keuze?"), L.F($"Wat je bij '{item.DisplayLabel}' hebt ingevuld, vervalt."), L.T("Terug"), danger: true)) return;
        int i = ring.IndexOf(item);
        Ring.Clear(ring, i);
        _fresh.Remove(item);
        MarkDirty();
        _dirty = !_current.Same(_saved); // alles weer zoals het was: niets op te slaan
        UpdateStatus();
        RebuildTree(null, new EmptySlot(ring, i));
        _tree.Focus();
    }

    void Delete()
    {
        if (_selected == null) return;
        var list = ParentList(_selected);
        if (list == null) return;
        if (_selected.IsGroup && _selected.Items!.Count > 0 &&
            !Dialog.Confirm(this, L.T("Map verwijderen?"), L.F($"De map '{_selected.DisplayLabel}' bevat {(CountAll(_selected.Items!) is 1 ? L.T("1 onderdeel. Dat wordt") : L.F($"{CountAll(_selected.Items!)} onderdelen. Die worden"))} ook verwijderd."), L.T("Verwijderen"), danger: true))
            return;
        int i = list.IndexOf(_selected);
        Ring.Clear(list, i); // de andere knoppen blijven op hun plek
        MarkDirty();
        RebuildTree(null, new EmptySlot(list, i));
    }

    internal static int CountAll(List<CommandItem> items) => items.Where(i => !i.IsPlaceholder).Sum(i => 1 + (i.IsGroup ? CountAll(i.Items!) : 0));

    void Move(int delta)
    {
        if (_selected == null) return;
        var list = ParentList(_selected)!;
        MoveToIndex(list.IndexOf(_selected) + delta);
    }

    /// <summary>Zet de gekozen knop op een andere plek in dezelfde ring; staat daar al iets, dan wisselen ze.</summary>
    void MoveToIndex(int to)
    {
        if (_selected == null) return;
        var list = ParentList(_selected)!;
        int i = list.IndexOf(_selected);
        if (to == i || to < 0 || to >= Math.Max(Slots, list.Count)) return;
        Ring.Swap(list, i, to);
        MarkDirty();
        RebuildTree(_selected);
    }

    void Duplicate()
    {
        if (_selected == null) return;
        var list = ParentList(_selected)!;
        int free = Ring.FirstFree(list, Slots, list.IndexOf(_selected) + 1);
        if (free < 0) { Full(list); return; }
        var copy = _selected.DeepClone();
        copy.Label = _selected.DisplayLabel + L.T(" (kopie)");
        Ring.Put(list, free, copy);
        MarkDirty();
        RebuildTree(copy);
    }

    void MoveToRing(List<CommandItem> target)
    {
        if (_selected == null) return;
        var from = ParentList(_selected)!;
        if (ReferenceEquals(from, target)) return;
        int free = Ring.FirstFree(target, Slots);
        if (free < 0)
        {
            Full(target);
            ShowDetail();
            return;
        }
        Ring.Clear(from, from.IndexOf(_selected));
        Ring.Put(target, free, _selected);
        MarkDirty();
        RebuildTree(_selected);
    }

    // ---- Boom -------------------------------------------------------------------

    void RebuildTree(CommandItem? select, EmptySlot? selectSlot = null)
    {
        _rebuilding = true;
        _slotNodes.Clear();
        _tree.Items.Clear();
        _nodes.Clear();
        AddNodes(_tree.Items, _root);
        _rebuilding = false;

        if (select != null && _nodes.TryGetValue(select, out var node))
        {
            for (var p = node.Parent as TreeViewItem; p != null; p = p.Parent as TreeViewItem) p.IsExpanded = true;
            node.IsSelected = true;
            node.BringIntoView();
            if (ReferenceEquals(_selected, select)) { ShowDetail(); RefreshPreview(); UpdateButtons(); }
        }
        else
        {
            _selected = null;
            _emptySlot = null;
            if (selectSlot != null && _slotNodes.TryGetValue(selectSlot, out var slotNode))
            {
                _emptySlot = selectSlot;
                for (var p = slotNode.Parent as TreeViewItem; p != null; p = p.Parent as TreeViewItem) p.IsExpanded = true;
                slotNode.IsSelected = true;
                slotNode.BringIntoView();
            }
            ShowDetail();
            RefreshPreview();
            UpdateButtons();
        }
        RememberPath();
    }

    /// <summary>Lege plek in een ring (wordt als "(Leeg)" in de indeling getoond).</summary>
    sealed record EmptySlot(List<CommandItem> Ring, int Index);

    readonly Dictionary<EmptySlot, TreeViewItem> _slotNodes = new();

    void AddNodes(ItemCollection target, List<CommandItem> ring)
    {
        for (int i = 0; i < Math.Max(Slots, ring.Count); i++)
        {
            if (!Ring.IsFree(ring, i)) { target.Add(CreateNode(ring[i])); continue; }
            if (i >= Slots) continue; // gat buiten het zichtbare deel van de ring
            var slot = new EmptySlot(ring, i);
            var node = new TreeViewItem { Tag = slot, Header = BuildEmptyHeader(i) };
            _slotNodes[slot] = node;
            target.Add(node);
        }
    }

    TreeViewItem CreateNode(CommandItem it)
    {
        var node = new TreeViewItem { Tag = it, Header = BuildHeader(it) };
        _nodes[it] = node;
        if (it.IsGroup)
        {
            AddNodes(node.Items, it.Items!);
            // Mappen staan standaard dicht; wat de gebruiker opent blijft open.
            node.IsExpanded = _expanded.Contains(it);
            node.Expanded += (_, e) => { if (ReferenceEquals(e.OriginalSource, node)) _expanded.Add(it); };
            node.Collapsed += (_, e) => { if (ReferenceEquals(e.OriginalSource, node)) _expanded.Remove(it); };
        }
        return node;
    }

    static Border NumberPill(int index, bool active = true) => new CutBorder
    {
        Background = active ? Ui.BadgeBg : Brushes.Transparent,
        BorderBrush = active ? Brushes.Transparent : Ui.CardBorder,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(6),
        MinWidth = 24, Height = 20, Margin = new Thickness(0, 0, 8, 0),
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock
        {
            Text = (index + 1).ToString(), FontSize = 11.5, FontFamily = Look.Strong, FontWeight = FontWeights.SemiBold,
            Foreground = active ? Ui.Text : Ui.Muted, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 5, 1),
        },
    };

    static object BuildEmptyHeader(int index)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Opacity = 0.85 };
        sp.Children.Add(NumberPill(index, active: false));
        sp.Children.Add(new TextBlock
        {
            Text = L.T("(Leeg)"), Foreground = Ui.Muted, FontStyle = FontStyles.Italic, VerticalAlignment = VerticalAlignment.Center,
        });
        return sp;
    }

    object BuildHeader(CommandItem it)
    {
        var list = ParentList(it);
        int index = list?.IndexOf(it) ?? 0;

        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        g.Children.Add(NumberPill(index, active: index < Slots));

        string icon = !string.IsNullOrWhiteSpace(it.Icon) ? it.Icon! : KindIcon(it);
        FrameworkElement iconView = new TextBlock
        {
            Text = icon, FontFamily = Ui.IconFont, FontSize = 15, VerticalAlignment = VerticalAlignment.Center,
            Foreground = string.IsNullOrWhiteSpace(it.Icon) ? Ui.Muted : Ui.Text,
        };
        if (it.IsProgram && string.IsNullOrWhiteSpace(it.Icon) && ProgramIcons.Get(it.Command) is { } image)
        {
            iconView = new Image { Source = image, Width = 18, Height = 18, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(iconView, BitmapScalingMode.HighQuality);
        }
        Grid.SetColumn(iconView, 1);
        g.Children.Add(iconView);

        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(new TextBlock
        {
            Text = it.DisplayLabel, FontFamily = it.IsGroup ? Look.Strong : Look.Body, FontWeight = it.IsGroup ? FontWeights.SemiBold : FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        TextBlock sub;
        if (it.IsGroup)
            sub = new TextBlock { Text = L.F($"{Ring.Count(it.Items!)}/{Slots} knoppen"), Foreground = Ui.Muted, FontSize = 11.5 };
        else if (it.IsClipboard)
            sub = new TextBlock
            {
                Text = it.IsClipboardType
                    ? L.F($"Typt het klembord (toetsenbord, {KeyboardEmulator.SpeedNames[(int)(it.Speed ?? TypingSpeed.Normal)]})")
                    : L.T("Plakt de inhoud van het klembord"),
                Foreground = Ui.Muted, FontSize = 11.5,
            };
        else if (Problem(it) is { } problem)
            sub = new TextBlock { Text = problem, Foreground = Ui.Warning, FontSize = 11.5, FontStyle = FontStyles.Italic };
        else if (it.IsProgram && Programs.IsMissing(it.Command) || it.IsRdpFile && Programs.IsMissing(it.Rdp!.File))
            sub = new TextBlock { Text = L.T("niet gevonden op deze pc"), Foreground = Ui.Warning, FontSize = 11.5, FontStyle = FontStyles.Italic };
        else if (it.IsText)
            sub = new TextBlock { Text = (it.Command!.Length > 200 ? it.Command[..200] : it.Command).Replace("\n", " "), Foreground = Ui.Muted, FontSize = 11.5 };
        else
            sub = new TextBlock { Text = it.ActionText.Replace("\n", " ⏎ "), Foreground = Ui.Muted, FontSize = 11.5, FontFamily = Ui.Mono };
        sub.TextTrimming = TextTrimming.CharacterEllipsis;
        sp.Children.Add(sub);
        Grid.SetColumn(sp, 2);
        g.Children.Add(sp);

        var badges = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(badges, 3);
        g.Children.Add(badges);
        if (!it.IsGroup && !string.IsNullOrWhiteSpace(it.Hotkey))
        {
            badges.Children.Add(new CutBorder
            {
                Background = Ui.BadgeBg, CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 1, 6, 2),
                Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = "⌨ " + it.Hotkey, FontSize = 11, Foreground = Ui.Text },
                ToolTip = L.T("Sneltoets voor dit command"),
            });
        }
        if (index >= Slots)
        {
            var badge = new CutBorder
            {
                Background = Ui.WarningBg, CornerRadius = new CornerRadius(5),
                Padding = new Thickness(6, 1, 6, 2), Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = L.T("verborgen"), FontSize = 11, Foreground = Ui.Warning },
                ToolTip = L.F($"Deze ring toont maar {Slots} knoppen. Verhoog het aantal in de instellingen of verplaats dit item."),
            };
            badges.Children.Add(badge);
        }
        return g;
    }

    static string KindIcon(CommandItem it) => it.IsGroup ? "📁" : it.IsClipboard ? "📋" : it.IsWebsite ? "🌐" : it.IsProgram ? "🚀" : it.IsRdp ? CommandItem.RdpIcon : it.IsText ? CommandItem.TextIcon : "⌨";

    /// <summary>Wat er aan deze knop nog ontbreekt, of null als hij compleet is.</summary>
    static string? Problem(CommandItem it) =>
        it.IsRdp ? Rdp.Problem(it)
        : it.IsWebsite ? string.IsNullOrWhiteSpace(it.Command) ? L.T("nog geen adres ingevuld") : Browsers.IsValid(it.Command) ? null : L.T("geen geldig webadres")
        : !string.IsNullOrWhiteSpace(it.Command) ? null
        : it.IsText ? L.T("nog geen tekst ingevuld")
        : it.IsProgram ? L.T("nog geen programma gekozen") : L.T("nog geen command ingevuld");

    void RefreshHeader(CommandItem it)
    {
        if (_nodes.TryGetValue(it, out var node)) node.Header = BuildHeader(it);
        var owner = ParentList(it) is { } l ? OwnerOf(l) : null;
        if (owner != null && _nodes.TryGetValue(owner, out var on)) on.Header = BuildHeader(owner);
    }

    void UpdateButtons()
    {
        bool has = _selected != null;
        var list = has ? ParentList(_selected!) : null;
        int i = list?.IndexOf(_selected!) ?? -1;
        _up.IsEnabled = has && i > 0;
        _down.IsEnabled = has && list != null && i < Math.Max(Slots, list.Count) - 1;
        _dup.IsEnabled = has;
        _del.IsEnabled = has;
    }

    // ---- Details ------------------------------------------------------------------

    /// <summary>Laatst gekozen tabblad; blijft staan als je een andere knop aanklikt.</summary>
    int _detailTab;

    static ScrollViewer Scroll(UIElement content) => new()
    {
        Content = content, Foreground = Ui.Text, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 12, 0),
    };

    TabControl BuildTabs(params (string Title, UIElement Content)[] pages)
    {
        var tabs = new TabControl { Style = (Style)FindResource("SegmentTabs"), ItemContainerStyle = (Style)FindResource("SegmentTab") };
        foreach (var (title, content) in pages)
        {
            var tab = new TabItem { Header = new TextBlock { Text = title, FontFamily = Look.Strong, FontWeight = FontWeights.SemiBold }, Content = Scroll(content) };
            System.Windows.Automation.AutomationProperties.SetName(tab, title);
            tabs.Items.Add(tab);
        }
        tabs.SelectedIndex = Math.Min(_detailTab, pages.Length - 1);
        tabs.SelectionChanged += (_, e) => { if (ReferenceEquals(e.OriginalSource, tabs)) _detailTab = tabs.SelectedIndex; };
        return tabs;
    }

    void ShowDetail()
    {
        _nameBox = null;
        _richBox = null;
        _back = null;
        _fields.Clear();
        var it = _selected;
        if (it == null && _emptySlot != null)
        {
            var slot = _emptySlot;
            var ep = new StackPanel();
            ep.Children.Add(Ui.CardTitle(L.F($"Lege plek {slot.Index + 1}")));
            ep.Children.Add(Ui.Help(L.F($"Deze plek in '{RingName(slot.Ring)}' is nog leeg en staat in het wiel als \"(Leeg)\". Wat wil je hier neerzetten?")));
            var opts = new UniformGrid { Columns = 2, Margin = new Thickness(0, 14, -12, 0) };
            foreach (var (text, icon, _, about, create) in Kinds)
            {
                var b = Tile(text, icon, about, primary: text == L.T("Command"));
                b.Click += (_, _) => { if (create == null) ImportServers(slot.Ring, slot.Index); else AddItem(create(), slot.Ring, slot.Index); };
                opts.Children.Add(b);
            }
            ep.Children.Add(opts);
            _detailHost.Content = Scroll(ep);
            return;
        }
        if (it == null)
        {
            var empty = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 60, 0, 0) };
            empty.Children.Add(new TextBlock { Text = "🖱", FontFamily = Ui.IconFont, FontSize = 36, HorizontalAlignment = HorizontalAlignment.Center, Foreground = Ui.Muted });
            empty.Children.Add(new TextBlock
            {
                Text = L.T("Selecteer links een knop,\neen map of een lege plek."), TextAlignment = TextAlignment.Center,
                Foreground = Ui.Muted, Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Center,
            });
            _detailHost.Content = empty;
            return;
        }

        // Command en klembordknop: drie tabbladen. Een map heeft weinig opties en blijft één pagina.
        var p = new StackPanel();
        var run = new StackPanel();
        var where = it.IsGroup ? p : new StackPanel();
        string type = it.IsGroup ? L.T("Map") : it.IsClipboard ? L.T("Klembordknop") : it.IsWebsite ? L.T("Website") : it.IsProgram ? L.T("Programma") : it.IsRdp ? L.T("RDP-verbinding") : it.IsText ? L.T("Standaardtekst") : L.T("Command");
        bool opens = it.IsOpener;

        // Naam
        _nameBox = Field("naam", new TextBox { Text = it.Label });
        _nameBox.TextChanged += (_, _) => { it.Label = _nameBox.Text; Changed(it); };
        p.Children.Add(Ui.Row(L.T("Naam"), _nameBox, labelWidth: 120));

        // Icoon
        var iconBox = Field("icoon", new TextBox { Text = it.Icon ?? "", Width = 64, FontFamily = Ui.IconFont, FontSize = 16, TextAlignment = TextAlignment.Center });
        iconBox.TextChanged += (_, _) => { it.Icon = string.IsNullOrWhiteSpace(iconBox.Text) ? null : iconBox.Text.Trim(); Changed(it); };
        var pick = Ui.Btn(L.T("Kies…"));
        pick.Margin = new Thickness(8, 0, 0, 0);
        pick.Click += (_, _) => ShowIconPicker(pick, iconBox);
        var none = Ui.Btn("", "Ghost", "✕");
        none.ToolTip = it.IsProgram ? L.T("Het icoon van het programma zelf gebruiken") : L.T("Geen icoon");
        none.Margin = new Thickness(4, 0, 0, 0);
        none.Click += (_, _) => iconBox.Text = "";
        var iconRow = new StackPanel { Orientation = Orientation.Horizontal };
        iconRow.Children.Add(iconBox);
        iconRow.Children.Add(pick);
        iconRow.Children.Add(none);
        p.Children.Add(Ui.Row(L.T("Icoon"), iconRow, it.IsProgram ? L.T("Leeg = het icoon van het programma zelf.") : null, labelWidth: 120));

        if (it.IsWebsite) AddWebsiteRows(p, it);
        if (it.IsProgram) AddProgramRows(p, it);
        var extra = new StackPanel();
        if (it.IsRdp)
        {
            AddRdpRows(p, it);
            AddRdpExtraRows(extra, it);
        }

        if (it.IsText) AddTextRows(p, it);

        if (!it.IsGroup && !it.IsClipboard && !it.IsText && !opens)
        {
            var cmd = Field("command", new TextBox
            {
                Text = it.Command ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontFamily = Ui.Mono,
                MinHeight = 96, VerticalContentAlignment = VerticalAlignment.Top,
            });
            ScrollViewer.SetVerticalScrollBarVisibility(cmd, ScrollBarVisibility.Auto);
            cmd.TextChanged += (_, _) => { it.Command = cmd.Text; Changed(it); };
            var cursorBtn = Ui.Btn(L.T("{cursor} invoegen"), "Ghost");
            var askBtn = AskButton(cmd);
            var insert = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            insert.Children.Add(askBtn);
            insert.Children.Add(cursorBtn);
            cursorBtn.Click += (_, _) =>
            {
                int at = cmd.CaretIndex;
                cmd.Text = cmd.Text.Insert(at, "{cursor}");
                cmd.CaretIndex = at + "{cursor}".Length;
                cmd.Focus();
            };
            var cmdStack = new StackPanel();
            cmdStack.Children.Add(cmd);
            cmdStack.Children.Add(insert);
            cmdStack.Children.Add(Ui.Help(L.T("{vraag:Computernaam} vraagt eerst om die waarde; met {vraag:Poort=443} staat er al iets ingevuld. Meer velden mag, en automatisch Enter blijft werken.")));
            cmdStack.Children.Add(Ui.Help(L.T("{cursor} zet de cursor op die plek, zodat je zelf iets kunt aanvullen (bv. mstsc /v:{cursor}). " +
                                          "Er wordt dan nooit automatisch Enter gegeven. Meerdere regels = meerdere commands.")));
            p.Children.Add(Ui.Row(L.T("Command"), cmdStack, labelWidth: 120));
        }

        if (it.IsClipboard)
        {
            var kind = new ComboBox();
            kind.Items.Add(L.T("Klembord plakken"));
            kind.Items.Add(L.T("Klembord typen (toetsenbord-emulatie)"));
            kind.SelectedIndex = it.IsClipboardType ? 1 : 0;
            kind.SelectionChanged += (_, _) =>
            {
                bool type = kind.SelectedIndex == 1;
                // Standaardnaam en -icoon meeveranderen als de gebruiker die niet zelf had aangepast.
                if (it.Label.Length == 0 || L.IsAny(it.Label, "Klembord plakken", "Klembord typen")) it.Label = type ? L.T("Klembord typen") : L.T("Klembord plakken");
                if (it.Icon is null or "📋" or "⌨") it.Icon = type ? "⌨" : "📋";
                it.Action = type ? CommandItem.ClipboardTypeAction : CommandItem.ClipboardAction;
                if (type) { it.Method = null; it.Speed = null; }
                Changed(it);
                ShowDetail();
            };
            p.Children.Add(Ui.Row(L.T("Soort"), kind, it.IsClipboardType
                ? L.T("Typt de tekst op het klembord als echte toetsaanslagen (toetsenbord-emulatie), los van je standaardinstellingen. " +
                  "Handig voor VM-consoles, iLO/iDRAC en vensters die plakken weigeren.")
                : L.T("Plakt de tekst die op dat moment op het klembord staat, met de plakmethode hieronder. " +
                  "In het wiel zie je in het midden wat er geplakt gaat worden."), labelWidth: 120));
            if (it.IsClipboardType)
            {
                var clipSpeed = new ComboBox();
                foreach (var s in KeyboardEmulator.SpeedNames) clipSpeed.Items.Add(s);
                clipSpeed.SelectedIndex = (int)(it.Speed ?? TypingSpeed.Normal);
                clipSpeed.SelectionChanged += (_, _) =>
                {
                    var chosen = (TypingSpeed)clipSpeed.SelectedIndex;
                    it.Speed = chosen == TypingSpeed.Normal ? null : chosen; // Normaal = standaard voor deze knop
                    Changed(it);
                };
                run.Children.Add(Ui.Row(L.T("Typsnelheid"), clipSpeed,
                    L.T("Standaard Normaal. Kies Langzaam voor trage consoles, Snelst voor lange teksten."), labelWidth: 120));
            }
        }

        var desc = Field("omschrijving", new TextBox { Text = it.Description ?? "" });
        desc.TextChanged += (_, _) => { it.Description = string.IsNullOrWhiteSpace(desc.Text) ? null : desc.Text; MarkDirty(); };
        p.Children.Add(Ui.Row(L.T("Omschrijving"), desc, L.T("Optioneel, alleen voor jezelf."), labelWidth: 120));

        if (!it.IsGroup)
        {
            // Rood kader, zodat deze optie opvalt; de schakelaar zelf wordt ook rood.
            var confirmTitle = new TextBlock { Text = L.T("⚠  Riskant Command"), FontFamily = Look.Strong, FontWeight = FontWeights.SemiBold, FontSize = 14, Foreground = Ui.B("DangerText") };
            var confirm = new CheckBox { Style = (Style)FindResource("DangerCheck"), Content = confirmTitle, IsChecked = it.Confirm == true };
            System.Windows.Automation.AutomationProperties.SetName(confirm, L.T("Riskant Command"));
            confirm.Click += (_, _) => { it.Confirm = confirm.IsChecked == true ? true : null; Changed(it); };
            var risk = new StackPanel();
            risk.Children.Add(confirm);
            var riskHelp = Ui.Help(L.T("Vraagt eerst om bevestiging. Handig voor commands die iets herstarten of verwijderen. Geldt ook bij rechtsklik en bij de eigen sneltoets."));
            if (opens || it.IsText) riskHelp.Text = L.T("Vraagt eerst om bevestiging, ook bij de eigen sneltoets.");
            riskHelp.Foreground = Ui.Text;
            riskHelp.Margin = new Thickness(46, 4, 0, 0);
            risk.Children.Add(riskHelp);
            // RDP heeft geen tabblad Uitvoeren: daar staan de extra opties op die plek.
            (it.IsRdp ? where : run).Children.Add(new CutBorder
            {
                Child = risk, Background = Ui.B("DangerHover"), BorderBrush = Ui.B("DangerText"), BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(9), Padding = new Thickness(14, 11, 14, 12), Margin = new Thickness(0, 2, 0, 10),
            });

            if (!opens) AddPasteRows(run, it);

            where.Children.Add(Ui.Row(L.T("Sneltoets"), BuildHotkeyEditor(it),
                L.T("Druk deze combinatie overal in Windows om deze knop direct te gebruiken, zonder het wiel. Actief na Opslaan."),
                labelWidth: 120));
        }

        AddPlaceRows(p, where, it);

        var page = new DockPanel();
        var title = Ui.CardTitle(type);
        var heading = new DockPanel();
        DockPanel.SetDock(heading, Dock.Top);
        if (_fresh.ContainsKey(it))
        {
            var back = Ui.Btn(L.T("Terug"));
            back.ToolTip = L.T("Iets anders kiezen voor deze plek");
            back.Margin = new Thickness(0, 0, 14, 10);
            back.Click += (_, _) => BackToChoice(it);
            System.Windows.Automation.AutomationProperties.SetName(back, L.T("Terug"));
            title.VerticalAlignment = VerticalAlignment.Center;
            title.Margin = new Thickness(0, 0, 0, 10);
            heading.Children.Add(_back = back);
        }
        heading.Children.Add(title);
        page.Children.Add(heading);
        page.Children.Add(it.IsGroup ? Scroll(p) : BuildTabs((L.T("Inhoud"), p), it.IsRdp ? (L.T("Extra (.rdp)"), extra) : (L.T("Uitvoeren"), run), (opens ? L.T("Sneltoets en plek") : L.T("Plak en sneltoets"), where)));
        _detailHost.Content = page;
    }

    /// <summary>Groot tekstvak met opmaak, over de hele breedte.</summary>
    void AddTextRows(StackPanel p, CommandItem it)
    {
        var box = _richBox = new RichTextBox
        {
            Height = 330, FontSize = 14, IsUndoEnabled = false, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Document = RichText.ToDocument(it.Rich ?? RichText.FromPlain(it.Command ?? "")),
        };
        System.Windows.Automation.AutomationProperties.SetName(box, L.T("Tekst"));
        // Wat we niet bewaren, hoort hier ook niet te werken.
        var blocked = new ICommand[]
        {
            EditingCommands.AlignCenter, EditingCommands.AlignJustify, EditingCommands.AlignLeft, EditingCommands.AlignRight, EditingCommands.IncreaseFontSize, EditingCommands.DecreaseFontSize,
            EditingCommands.ToggleSubscript, EditingCommands.ToggleSuperscript, EditingCommands.IncreaseIndentation, EditingCommands.DecreaseIndentation,
        };
        CommandManager.AddPreviewExecutedHandler(box, (_, e) => { if (blocked.Contains(e.Command)) e.Handled = true; });
        box.TextChanged += (_, _) =>
        {
            var text = RichText.FromDocument(box.Document);
            string plain = RichText.Plain(text);
            bool layout = plain == it.Command; // alleen opmaak: een eigen stap voor Ongedaan maken, los van het typen
            it.Command = plain;
            it.Rich = RichText.Clean(text);
            if (layout) _typingIn = null;
            Changed(it);
            if (layout) _typingIn = null;
        };
        DataObject.AddPastingHandler(box, (_, e) =>
        {
            _typingIn = null; // plakken is een eigen stap
            string plain = e.DataObject.GetData(DataFormats.UnicodeText) as string ?? "";
            var rich = e.IsDragDrop ? null : RichText.FromRtf(e.DataObject.GetData(DataFormats.Rtf) as string);
            if (rich == null)
            {
                e.DataObject = new DataObject(DataFormats.UnicodeText, plain);
                e.FormatToApply = DataFormats.UnicodeText;
                return;
            }
            e.CancelCommand();
            RichText.Insert(box, rich);
        });

        var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        var states = new List<(Button Button, Func<bool> On)>();
        Button Tool(string text, string tip, Action act, Func<bool>? on = null)
        {
            var b = Ui.Btn(text, "Ghost");
            b.ToolTip = tip;
            b.Focusable = false; // de selectie in het tekstvak moet blijven staan
            b.MinWidth = 36;
            b.Padding = new Thickness(9, 5, 9, 5);
            b.Margin = new Thickness(0, 0, 3, 0);
            System.Windows.Automation.AutomationProperties.SetName(b, tip);
            b.Click += (_, _) => { box.Focus(); act(); ShowState(); };
            if (on != null) states.Add((b, on));
            bar.Children.Add(b);
            return b;
        }
        void ShowState()
        {
            foreach (var (b, on) in states)
                if (on()) b.Background = Ui.BadgeBg; else b.ClearValue(BackgroundProperty);
        }
        bool InList(bool numbers) => box.Selection.Start.Paragraph?.Parent is System.Windows.Documents.ListItem { List.MarkerStyle: var m } && m == (numbers ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc);
        Tool("B", L.T("Vet (Ctrl+B)"), () => EditingCommands.ToggleBold.Execute(null, box),
            () => Equals(box.Selection.GetPropertyValue(System.Windows.Documents.TextElement.FontWeightProperty), FontWeights.Bold)).FontWeight = FontWeights.Bold;
        Tool("I", L.T("Cursief (Ctrl+I)"), () => EditingCommands.ToggleItalic.Execute(null, box),
            () => Equals(box.Selection.GetPropertyValue(System.Windows.Documents.TextElement.FontStyleProperty), FontStyles.Italic)).FontStyle = FontStyles.Italic;
        Tool("", L.T("Onderstrepen (Ctrl+U)"), () => EditingCommands.ToggleUnderline.Execute(null, box),
            () => box.Selection.GetPropertyValue(System.Windows.Documents.Inline.TextDecorationsProperty) is TextDecorationCollection { Count: > 0 }).Content = new TextBlock { Text = "U", TextDecorations = TextDecorations.Underline };
        Tool("•  " + L.T("Lijst"), L.T("Opsomming"), () => EditingCommands.ToggleBullets.Execute(null, box), () => InList(false));
        Tool("1.  " + L.T("Lijst"), L.T("Genummerde lijst"), () => EditingCommands.ToggleNumbering.Execute(null, box), () => InList(true));
        Tool(L.T("Opmaak wissen"), L.T("Wist vet, cursief en onderstrepen in de selectie, of in de hele tekst als er niets geselecteerd is"), () =>
            (box.Selection.IsEmpty ? new System.Windows.Documents.TextRange(box.Document.ContentStart, box.Document.ContentEnd) : box.Selection).ClearAllProperties());
        Tool(L.T("{vraag:…} invoegen"), L.T("Vraagt bij het gebruiken eerst om een waarde, zoals een naam of ticketnummer"), () => RichText.InsertField(box));
        box.SelectionChanged += (_, _) => ShowState();

        var head = new TextBlock { Text = L.T("Tekst"), Margin = new Thickness(0, 8, 0, 4) };
        p.Children.Add(head);
        p.Children.Add(bar);
        p.Children.Add(box);
        var help = Ui.Help(L.T("Met {vraag:Naam} vraagt de app eerst om die waarde, bijvoorbeeld Beste {vraag:Naam}. Lettertype en kleur volgen het programma waarin je plakt."));
        help.Margin = new Thickness(0, 5, 0, 8);
        p.Children.Add(help);
    }

    /// <summary>Knop die een invulveld in dit tekstvak zet en meteen de naam selecteert.</summary>
    static Button AskButton(TextBox box)
    {
        var ask = Ui.Btn(L.T("{vraag:…} invoegen"), "Ghost");
        ask.Click += (_, _) =>
        {
            const string field = "{vraag:Naam}";
            int at = box.CaretIndex;
            box.Text = box.Text.Insert(at, field);
            box.Focus();
            box.Select(at + "{vraag:".Length, "Naam".Length); // meteen de naam te typen
        };
        ask.HorizontalAlignment = HorizontalAlignment.Left;
        return ask;
    }

    void AddWebsiteRows(StackPanel p, CommandItem it)
    {
        var address = Field("command", new TextBox { Text = it.Command ?? "", FontFamily = Ui.Mono });
        var wrong = new TextBlock { Text = L.T("Dit is geen geldig webadres. Alleen http en https kunnen."), FontSize = 11.5, Foreground = Ui.Warning, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) };
        void Check() => wrong.Visibility = string.IsNullOrWhiteSpace(it.Command) || Browsers.IsValid(it.Command) ? Visibility.Collapsed : Visibility.Visible;
        address.TextChanged += (_, _) => { it.Command = address.Text; Check(); Changed(it); };
        Check();
        var ask = AskButton(address);
        ask.Margin = new Thickness(0, 6, 0, 0);
        var stack = new StackPanel();
        stack.Children.Add(address);
        stack.Children.Add(wrong);
        stack.Children.Add(ask);
        p.Children.Add(Ui.Row(L.T("Adres"), stack, L.T("Bijvoorbeeld portal.azure.com. Met https://voorbeeld.nl/ticket/{vraag:Ticketnummer} wordt er eerst om een waarde gevraagd."), labelWidth: 120));

        var all = Browsers.All();
        var standard = Browsers.Default(all);
        var names = all.ConvertAll(b => b.Name);
        bool missing = !string.IsNullOrEmpty(it.Browser) && !names.Contains(it.Browser, StringComparer.OrdinalIgnoreCase);
        if (missing) names.Add(it.Browser!);
        var browser = new ComboBox();
        System.Windows.Automation.AutomationProperties.SetName(browser, L.T("Browser"));
        browser.ItemTemplate = ProgramPicker.RowTemplate();
        TextSearch.SetTextPath(browser, nameof(ProgramEntry.Name));
        static ProgramEntry Entry(string name, Browser? b) => new() { Name = name, Target = b?.Exe ?? "" };
        browser.Items.Add(Entry(standard == null ? L.T("Standaardbrowser") : L.F($"Standaardbrowser (nu: {standard.Name})"), standard));
        foreach (var n in names) browser.Items.Add(all.Find(b => b.Name == n) is { } known ? Entry(n, known) : Entry(n + L.T("  (niet gevonden)"), null));
        EventHandler<EventArgs> icons = (_, _) => { foreach (ProgramEntry entry in browser.Items) entry.IconLoaded(); };
        browser.Loaded += (_, _) => { ProgramIcons.Loaded -= icons; ProgramIcons.Loaded += icons; icons(null, EventArgs.Empty); };
        browser.Unloaded += (_, _) => ProgramIcons.Loaded -= icons;
        browser.SelectedIndex = 1 + names.FindIndex(n => n.Equals(it.Browser, StringComparison.OrdinalIgnoreCase));
        var priv = new CheckBox { Content = L.T("In een privévenster openen"), IsChecked = it.Private == true };
        void CheckPrivate()
        {
            var b = browser.SelectedIndex <= 0 ? standard : all.Find(b => b.Name == names[browser.SelectedIndex - 1]) ?? standard;
            // Een vinkje dat al aan staat moet altijd uit te zetten zijn.
            priv.IsEnabled = b?.PrivateFlag != null || it.Private == true;
            priv.ToolTip = priv.IsEnabled ? null : L.T("Van deze browser is niet bekend hoe een privévenster wordt geopend.");
        }
        browser.SelectionChanged += (_, _) =>
        {
            it.Browser = browser.SelectedIndex <= 0 ? null : names[browser.SelectedIndex - 1];
            CheckPrivate();
            Changed(it);
        };
        priv.Click += (_, _) => { it.Private = priv.IsChecked == true ? true : null; CheckPrivate(); Changed(it); };
        CheckPrivate();
        p.Children.Add(Ui.Row(L.T("Browser"), browser, missing ? L.T("Deze browser staat niet op deze pc. De website opent dan in de standaardbrowser.") : null, labelWidth: 120));
        p.Children.Add(Ui.Row(L.T("Privé"), priv, L.T("Handig als je met een ander account wilt inloggen."), labelWidth: 120));
    }

    void AddProgramRows(StackPanel p, CommandItem it)
    {
        void Use(string name, string target, string? arguments)
        {
            // Naam en parameters meeveranderen, tenzij je die zelf hebt aangepast.
            var old = Programs.Find(it.Command);
            if (it.Label.Length == 0 || L.IsAny(it.Label, "Programma") || it.Label == old?.Name || it.Label == System.IO.Path.GetFileNameWithoutExtension(Programs.ShortName(it.Command))) it.Label = name;
            if (string.IsNullOrWhiteSpace(it.Arguments) || it.Arguments == old?.Arguments) it.Arguments = arguments;
            it.Command = target;
            if (it.Admin == true && Programs.IsStore(target)) it.Admin = null;
            Changed(it);
            ShowDetail();
        }

        var picker = new ProgramPicker(it.Command);
        picker.Picked += e => Use(e.Name, e.Target, e.Arguments);
        var browse = Ui.Btn(L.T("Bladeren…"));
        browse.Margin = new Thickness(8, 0, 0, 0);
        browse.ToolTip = L.T("Een programma kiezen dat niet in de lijst staat");
        browse.Click += (_, _) =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = L.T("Programma's (*.exe;*.msc;*.bat;*.cmd;*.lnk)|*.exe;*.msc;*.bat;*.cmd;*.lnk"), Title = L.T("Programma kiezen") };
            if (dlg.ShowDialog(this) == true) Use(Path.GetFileNameWithoutExtension(dlg.FileName), Programs.Portable(dlg.FileName), null);
        };
        var row = new DockPanel();
        DockPanel.SetDock(browse, Dock.Right);
        row.Children.Add(browse);
        row.Children.Add(picker);
        p.Children.Add(Ui.Row(L.T("Programma"), row, L.T("Dezelfde programma's als in het startmenu. Staat het er niet bij, gebruik dan Bladeren…"), labelWidth: 120));

        var args = Field("parameters", new TextBox { Text = it.Arguments ?? "", FontFamily = Ui.Mono });
        args.TextChanged += (_, _) => { it.Arguments = string.IsNullOrWhiteSpace(args.Text) ? null : args.Text; Changed(it); };
        var ask = AskButton(args);
        ask.Margin = new Thickness(0, 6, 0, 0);
        var stack = new StackPanel();
        stack.Children.Add(args);
        stack.Children.Add(ask);
        p.Children.Add(Ui.Row(L.T("Parameters"), stack, L.T("Optioneel. Bijvoorbeeld /v:{vraag:Server} bij Extern bureaublad; er wordt dan eerst om de server gevraagd."), labelWidth: 120));

        var admin = new CheckBox { Content = L.T("Als administrator starten"), IsChecked = it.Admin == true };
        admin.Click += (_, _) => { it.Admin = admin.IsChecked == true ? true : null; Changed(it); };
        var adminHelp = Ui.Help(_app.Settings.RightClickTerminal
            ? L.T("Windows vraagt elke keer om toestemming. Voor één keer kan ook: klik in het wiel met rechts.") : L.T("Windows vraagt elke keer om toestemming."));
        var rights = new StackPanel();
        rights.Children.Add(admin);
        rights.Children.Add(adminHelp);
        p.Children.Add(Ui.Row(L.T("Rechten"), rights, labelWidth: 120));
        if (Programs.IsStore(it.Command)) _ = CheckAdminAsync(it.Command!);

        async System.Threading.Tasks.Task CheckAdminAsync(string target)
        {
            admin.IsEnabled = it.Admin == true;
            if (await Programs.CanElevateAsync(target)) { admin.IsEnabled = true; return; }
            adminHelp.Text = L.T("Windows kan deze app niet als administrator starten.");
        }
    }

    /// <summary>Past een RDP-optie aan. Is daarna alles weer standaard, dan komt er niets in commands.json.</summary>
    void SetRdp(CommandItem it, Action<RdpOptions> change)
    {
        var o = it.Rdp ?? new RdpOptions();
        change(o);
        it.Rdp = o.IsEmpty ? null : o;
        Changed(it);
    }

    static ComboBox Choice(int selected, params string[] names)
    {
        var box = new ComboBox();
        foreach (var n in names) box.Items.Add(n);
        box.SelectedIndex = selected;
        return box;
    }

    static StackPanel Column(params UIElement[] items)
    {
        var sp = new StackPanel();
        foreach (var i in items) sp.Children.Add(i);
        return sp;
    }

    /// <summary>De basisopties: die gaan als parameter mee naar mstsc, zonder .rdp-bestand en dus zonder waarschuwing.</summary>
    void AddRdpRows(StackPanel p, CommandItem it)
    {
        if (it.IsRdpFile)
        {
            p.Children.Add(Ui.Row(L.T("Server"), new TextBlock { Text = Programs.ShortName(it.Rdp!.File), FontFamily = Ui.Mono, Margin = new Thickness(0, 7, 0, 0), TextWrapping = TextWrapping.Wrap },
                L.T("Deze knop opent een .rdp-bestand. De server en alle opties staan daarin; het bestand kies je op het tabblad Extra."), labelWidth: 120));
            return;
        }
        var now = it.Rdp ?? new RdpOptions();
        TextBlock Wrong(string text) => new() { Text = text, FontSize = 11.5, Foreground = Ui.Warning, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0), Visibility = Visibility.Collapsed };
        static void Show(TextBlock t, bool wrong) => t.Visibility = wrong ? Visibility.Visible : Visibility.Collapsed;

        var host = Field("command", new TextBox { Text = it.Command ?? "", FontFamily = Ui.Mono });
        var badHost = Wrong(L.T("Dit is geen geldige servernaam of IP-adres."));
        void CheckHost() => Show(badHost, !string.IsNullOrWhiteSpace(it.Command) && !Rdp.IsValid(it.Command));
        host.TextChanged += (_, _) =>
        {
            // De naam gaat mee met de server, tenzij je die zelf hebt aangepast.
            string old = (it.Command ?? "").Trim(), fresh = host.Text.Trim();
            bool follow = it.Label.Length == 0 || it.Label == "RDP" || it.Label == old;
            it.Command = host.Text;
            CheckHost();
            if (follow && !FillIn.Has(fresh) && !fresh.Contains('{')) _nameBox!.Text = fresh.Length == 0 ? "RDP" : fresh;
            Changed(it);
        };
        CheckHost();
        var ask = AskButton(host);
        ask.Margin = new Thickness(0, 6, 0, 0);
        p.Children.Add(Ui.Row(L.T("Server"), Column(host, badHost, ask), L.T("Naam of IP-adres, met een andere poort als srv01:3390. Met {vraag:Server} wordt er eerst om de server gevraagd."), labelWidth: 120));

        var screen = Choice(now.Screen is { } s ? (int)s + 1 : 0, L.T("Zoals ingesteld in Extern bureaublad"), L.T("Volledig scherm"), L.T("Volledig scherm, op alle beeldschermen"), L.T("Venster"));
        TextBox Size(string key, int? value, int standard, Action<RdpOptions, int?> set)
        {
            var box = Field(key, new TextBox { Text = (value ?? standard).ToString(), Width = 76 });
            box.TextChanged += (_, _) => SetRdp(it, o => set(o, int.TryParse(box.Text.Trim(), out int n) ? n == standard ? null : n : 0)); // 0 = ongeldig
            return box;
        }
        var size = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0), Visibility = now.Screen == RdpScreen.Window ? Visibility.Visible : Visibility.Collapsed };
        size.Children.Add(Size("breedte", now.Width, Rdp.DefaultWidth, (o, n) => o.Width = n));
        size.Children.Add(new TextBlock { Text = "×", Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        size.Children.Add(Size("hoogte", now.Height, Rdp.DefaultHeight, (o, n) => o.Height = n));
        size.Children.Add(new TextBlock { Text = L.F($"pixels ({Rdp.MinSize} tot {Rdp.MaxSize})"), Foreground = Ui.Muted, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        screen.SelectionChanged += (_, _) =>
        {
            size.Visibility = screen.SelectedIndex == 3 ? Visibility.Visible : Visibility.Collapsed;
            SetRdp(it, o => o.Screen = screen.SelectedIndex <= 0 ? null : (RdpScreen)(screen.SelectedIndex - 1));
        };
        p.Children.Add(Ui.Row(L.T("Beeld"), Column(screen, size), labelWidth: 120));

        CheckBox Check(string text, bool on, Action<RdpOptions, bool?> set)
        {
            var box = new CheckBox { Content = text, IsChecked = on };
            box.Click += (_, _) => SetRdp(it, o => set(o, box.IsChecked == true ? true : null));
            return box;
        }
        p.Children.Add(Ui.Row(L.T("Sessie"), Check(L.T("Beheersessie (/admin)"), now.AdminSession == true, (o, on) => o.AdminSession = on),
            L.T("Voorheen /console. Verbindt ook als een RDS-server geen licentie of sessie meer vrij heeft."), labelWidth: 120));
        p.Children.Add(Ui.Row(L.T("Aanmelden"), Check(L.T("Altijd om aanmeldgegevens vragen"), now.Prompt == true, (o, on) => o.Prompt = on),
            L.T("Handig als je met meer accounts werkt. De app bewaart nooit wachtwoorden; dat kan Windows zelf doen."), labelWidth: 120));

        var gateway = Field("gateway", new TextBox { Text = now.Gateway ?? "", FontFamily = Ui.Mono });
        var badGateway = Wrong(L.T("Dit is geen geldige servernaam of IP-adres."));
        void CheckGateway() => Show(badGateway, !string.IsNullOrWhiteSpace(it.Rdp?.Gateway) && Rdp.Normalize(it.Rdp.Gateway) == null);
        gateway.TextChanged += (_, _) => { SetRdp(it, o => o.Gateway = string.IsNullOrWhiteSpace(gateway.Text) ? null : gateway.Text.Trim()); CheckGateway(); };
        CheckGateway();
        p.Children.Add(Ui.Row(L.T("RD Gateway"), Column(gateway, badGateway), L.T("Optioneel, voor klanten die je via een gateway bereikt."), labelWidth: 120));

        var protection = Choice(now.Protection is { } pr ? (int)pr + 1 : 0, L.T("Normaal"), "Restricted Admin", "Remote Credential Guard");
        protection.SelectionChanged += (_, _) => SetRdp(it, o => o.Protection = protection.SelectedIndex <= 0 ? null : (RdpProtection)(protection.SelectedIndex - 1));
        p.Children.Add(Ui.Row(L.T("Beveiliging"), protection, L.T("De laatste twee sturen je wachtwoord niet naar de server. De server moet dat ondersteunen."), labelWidth: 120));
    }

    /// <summary>Alles waar een .rdp-bestand voor nodig is, met de waarschuwing die Windows daarbij toont.</summary>
    void AddRdpExtraRows(StackPanel p, CommandItem it)
    {
        var now = it.Rdp ?? new RdpOptions();
        p.Children.Add(new CutBorder
        {
            Background = Ui.WarningBg, BorderBrush = Ui.Warning, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(9),
            Padding = new Thickness(14, 11, 14, 12), Margin = new Thickness(0, 2, 0, 10),
            Child = Column(
                new TextBlock { Text = L.T("⚠  Windows vraagt dan elke keer om bevestiging"), FontFamily = Look.Strong, FontWeight = FontWeights.SemiBold, FontSize = 14, Foreground = Ui.Warning, TextWrapping = TextWrapping.Wrap },
                new TextBlock
                {
                    Text = L.T("Voor deze opties maakt de app bij elke verbinding een tijdelijk .rdp-bestand. Windows toont daarbij altijd een beveiligingswaarschuwing, omdat het bestand niet ondertekend is. " +
                               "Wat je wilt delen, zoals het klembord, moet je in die melding zelf nog aanvinken."),
                    TextWrapping = TextWrapping.Wrap, FontSize = 12, LineHeight = 17, Margin = new Thickness(0, 5, 0, 0),
                }),
        });

        var use = Choice(now.Extra is { } x ? (int)x + 1 : 0, L.T("Niet gebruiken (geen waarschuwing)"), L.T("Extra opties gebruiken"), L.T("Een bestaand .rdp-bestand openen"));
        use.SelectionChanged += (_, _) =>
        {
            SetRdp(it, o => o.Extra = use.SelectedIndex <= 0 ? null : (RdpExtra)(use.SelectedIndex - 1));
            ShowDetail();
        };
        p.Children.Add(Ui.Row(L.T(".rdp-bestand"), use, now.Extra == null ? L.T("Klembord, schijven en geluid volgen dan wat je in Extern bureaublad zelf hebt ingesteld.") : null, labelWidth: 120));

        if (now.Extra == RdpExtra.File)
        {
            var path = Field("rdpbestand", new TextBox { Text = now.File ?? "", FontFamily = Ui.Mono });
            path.TextChanged += (_, _) => SetRdp(it, o => o.File = string.IsNullOrWhiteSpace(path.Text) ? null : path.Text.Trim().Trim('"'));
            var browse = Ui.Btn(L.T("Bladeren…"));
            browse.Margin = new Thickness(8, 0, 0, 0);
            browse.Click += (_, _) =>
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Filter = L.T("Extern-bureaubladbestand (*.rdp)|*.rdp"), Title = L.T("Een bestaand .rdp-bestand openen") };
                if (dlg.ShowDialog(this) != true) return;
                path.Text = Programs.Portable(dlg.FileName);
                if (it.Label.Length == 0 || it.Label == "RDP") _nameBox!.Text = Path.GetFileNameWithoutExtension(dlg.FileName);
            };
            var row = new DockPanel();
            DockPanel.SetDock(browse, Dock.Right);
            row.Children.Add(browse);
            row.Children.Add(path);
            p.Children.Add(Ui.Row(L.T("Bestand"), row, L.T("Bij exporteren gaat alleen de verwijzing mee, niet het bestand zelf."), labelWidth: 120));
            return;
        }
        if (now.Extra == null) return;

        var user = Field("gebruiker", new TextBox { Text = now.User ?? "" });
        user.TextChanged += (_, _) => SetRdp(it, o => o.User = string.IsNullOrWhiteSpace(user.Text) ? null : user.Text.Trim());
        p.Children.Add(Ui.Row(L.T("Gebruikersnaam"), user, L.T(@"Alvast ingevuld bij het aanmelden, bijvoorbeeld DOMEIN\naam. Gaat ook mee bij exporteren."), labelWidth: 120));

        CheckBox Share(string text, bool on, Action<RdpOptions, bool> set)
        {
            var box = new CheckBox { Content = text, IsChecked = on, Margin = new Thickness(0, 5, 0, 3) };
            box.Click += (_, _) => SetRdp(it, o => set(o, box.IsChecked == true));
            return box;
        }
        p.Children.Add(Ui.Row(L.T("Delen"), Column(
            Share(L.T("Klembord"), now.Clipboard != false, (o, on) => o.Clipboard = on ? null : false),
            Share(L.T("Schijven van deze pc"), now.Drives == true, (o, on) => o.Drives = on ? true : null),
            Share(L.T("Printers"), now.Printers == true, (o, on) => o.Printers = on ? true : null)),
            L.T("Windows biedt deze onderdelen aan in de melding. Vink ze daar aan."), labelWidth: 120));
        var sound = Choice((int)(now.Sound ?? RdpSound.Local), L.T("Op deze pc afspelen"), L.T("Op de server afspelen"), L.T("Uit"));
        sound.SelectionChanged += (_, _) => SetRdp(it, o => o.Sound = sound.SelectedIndex <= 0 ? null : (RdpSound)sound.SelectedIndex);
        p.Children.Add(Ui.Row(L.T("Geluid"), sound, labelWidth: 120));
    }

    /// <summary>Servers uit een CSV-bestand: komen als nieuwe map op de gekozen plek, naast wat er al is.</summary>
    void ImportServers(List<CommandItem> ring, int? index = null)
    {
        var w = new RdpCsvWindow(App.AllItems(_root), Slots) { Owner = this };
        w.ShowDialog();
        if (w.Folder is { } folder) AddServers(folder, ring, index);
    }

    void AddServers(CommandItem folder, List<CommandItem> ring, int? index = null)
    {
        int count = CountAll(_root);
        AddItem(folder, ring, index);
        if (CountAll(_root) == count) return; // geen plek; dat is al gemeld
        _expanded.Add(folder);
        if (_nodes.TryGetValue(folder, out var node)) node.IsExpanded = true;
        Ui.ShowToast((Grid)Content, L.T("Geïmporteerd – klik op Opslaan"));
    }

    void AddPasteRows(StackPanel run, CommandItem it)
    {
        string[] targetNames = { L.T("Laatst actieve venster"), L.T("Zelf de plek aanklikken (zoals ClickPaste)") };
        var target = new ComboBox();
        target.Items.Add(L.F($"Standaard (nu: {(_app.Settings.TargetMode == TargetMode.ClickToChoose ? L.T("zelf de plek aanklikken") : L.T("laatst actieve venster"))})"));
        foreach (var n in targetNames) target.Items.Add(n);
        target.SelectedIndex = it.Target switch { null => 0, TargetMode.ClickToChoose => 2, _ => 1 };
        target.SelectionChanged += (_, _) =>
        {
            it.Target = target.SelectedIndex switch { 1 => default(TargetMode), 2 => TargetMode.ClickToChoose, _ => null };
            Changed(it);
        };
        run.Children.Add(Ui.Row(L.T("Plakken in"), target, labelWidth: 120));

        if (it.IsText)
        {
            AddTextPasteRows(run, it);
            return;
        }

        UIElement? rightClick = null; // komt onder de plakopties
        var enter = new ComboBox();
        enter.Items.Add(L.T("Standaard uit de instellingen"));
        enter.Items.Add(L.T("Altijd Enter – direct uitvoeren"));
        enter.Items.Add(L.T("Nooit Enter – alleen klaarzetten"));
        enter.SelectedIndex = it.Enter switch { null => 0, true => 1, false => 2 };
        enter.SelectionChanged += (_, _) =>
        {
            it.Enter = enter.SelectedIndex switch { 1 => true, 2 => false, _ => null };
            Changed(it);
        };
        run.Children.Add(Ui.Row(L.T("Enter"), enter, it.IsClipboard
            ? L.F($"Standaard bij plakken: {(_app.Settings.PressEnterByDefault ? L.T("wel") : L.T("geen"))} Enter.")
            : L.F($"Geldt voor plakken en voor rechtsklik. Standaard bij plakken: {(_app.Settings.PressEnterByDefault ? L.T("wel") : L.T("geen"))} Enter") +
              (_app.Settings.RightClickTerminal ? L.F($", bij rechtsklik: {(_app.Settings.RightClickEnter ? L.T("wel") : L.T("geen"))} Enter.") : "."), labelWidth: 120));

        if (!it.IsClipboard)
        {
            bool on = _app.Settings.RightClickTerminal;
            var admin = new ComboBox { IsEnabled = on };
            admin.Items.Add(L.F($"Standaard (nu: {(_app.Settings.RightClickAdmin ? L.T("als administrator") : L.T("normaal"))})"));
            admin.Items.Add(L.T("Altijd als administrator"));
            admin.Items.Add(L.T("Altijd normaal, zonder administrator"));
            admin.SelectedIndex = it.Admin switch { null => 0, true => 1, false => 2 };
            admin.SelectionChanged += (_, _) =>
            {
                it.Admin = admin.SelectedIndex switch { 1 => true, 2 => false, _ => null };
                Changed(it);
            };
            rightClick = Ui.Row(L.T("Rechtsklik"), admin, on
                ? L.T("Rechtsklik in het wiel opent dit command in een nieuw PowerShell-venster.")
                : L.T("Uitgeschakeld bij Instellingen › Rechtsklik."), labelWidth: 120);
        }

        // Plakmethode en snelheid (niet bij "Klembord typen": die is vast)
        if (!it.IsClipboardType)
        {
            string[] methodNames = { L.T("Typen"), L.T("Klembord + Ctrl+V"), L.T("Toetsenbord-emulatie") };
            var method = new ComboBox();
            method.Items.Add(L.F($"Standaard (nu: {methodNames[(int)_app.Settings.PasteMethod]})"));
            foreach (var m in methodNames) method.Items.Add(m);
            method.SelectedIndex = it.Method is { } pm ? (int)pm + 1 : 0;
            method.SelectionChanged += (_, _) =>
            {
                it.Method = method.SelectedIndex == 0 ? null : (PasteMethod)(method.SelectedIndex - 1);
                if ((it.Method ?? _app.Settings.PasteMethod) != PasteMethod.Keyboard) it.Speed = null;
                Changed(it);
                ShowDetail();
            };
            run.Children.Add(Ui.Row(L.T("Plakmethode"), method, L.T("'Standaard' volgt de keuze bij Instellingen › Plakken."), labelWidth: 120));

            if ((it.Method ?? _app.Settings.PasteMethod) == PasteMethod.Keyboard) AddSpeedRow(run, it);
        }

        if (rightClick != null) run.Children.Add(rightClick);
    }

    void AddSpeedRow(StackPanel run, CommandItem it)
    {
        var speed = new ComboBox();
        speed.Items.Add(L.F($"Standaard (nu: {KeyboardEmulator.SpeedNames[(int)_app.Settings.TypingSpeed]})"));
        foreach (var s in KeyboardEmulator.SpeedNames) speed.Items.Add(s);
        speed.SelectedIndex = it.Speed is { } ts ? (int)ts + 1 : 0;
        speed.SelectionChanged += (_, _) =>
        {
            it.Speed = speed.SelectedIndex == 0 ? null : (TypingSpeed)(speed.SelectedIndex - 1);
            Changed(it);
        };
        run.Children.Add(Ui.Row(L.T("Typsnelheid"), speed, labelWidth: 120));
    }

    /// <summary>Een standaardtekst volgt voor Enter en plakmethode niet de algemene instellingen: die zijn voor commands bedoeld.</summary>
    void AddTextPasteRows(StackPanel run, CommandItem it)
    {
        var enter = Choice(it.Enter == true ? 1 : 0, L.T("Geen Enter"), L.T("Enter na het plakken"));
        enter.SelectionChanged += (_, _) => { it.Enter = enter.SelectedIndex == 1 ? true : null; Changed(it); };
        run.Children.Add(Ui.Row(L.T("Enter"), enter, L.T("In de meeste chatprogramma's verstuurt Enter het bericht meteen."), labelWidth: 120));

        var methods = new[] { PasteMethod.Clipboard, PasteMethod.Type, PasteMethod.Keyboard };
        var now = it.UseMethod(_app.Settings.PasteMethod);
        var method = Choice(Array.IndexOf(methods, now), L.T("Klembord + Ctrl+V, met opmaak"), L.T("Typen, zonder opmaak"), L.T("Toetsenbord-emulatie, zonder opmaak"));
        method.SelectionChanged += (_, _) =>
        {
            var chosen = methods[method.SelectedIndex];
            it.Method = chosen == PasteMethod.Clipboard ? null : chosen;
            if (chosen != PasteMethod.Keyboard) it.Speed = null;
            Changed(it);
            ShowDetail();
        };
        run.Children.Add(Ui.Row(L.T("Plakmethode"), method, now == PasteMethod.Clipboard
            ? L.T("Een programma dat geen opmaak kent, krijgt gewone tekst. Daarna staat je eigen tekst weer op het klembord.")
            : L.T("Let op: elke nieuwe regel wordt als Enter getypt. In een chat verstuurt dat het bericht regel voor regel."), labelWidth: 120));
        if (now == PasteMethod.Keyboard) AddSpeedRow(run, it);
    }

    /// <summary>Map en plek in het wiel, en bij een map de knoppen om er iets in te zetten.</summary>
    void AddPlaceRows(StackPanel p, StackPanel where, CommandItem it)
    {
        var place = new ComboBox();
        var rings = AllRings(it.IsGroup ? it : null).ToList();
        var current = ParentList(it);
        foreach (var r in rings) place.Items.Add($"{r.Name}  ({Ring.Count(r.List)}/{Slots})");
        place.SelectedIndex = rings.FindIndex(r => ReferenceEquals(r.List, current));
        place.SelectionChanged += (_, _) =>
        {
            if (place.SelectedIndex >= 0) MoveToRing(rings[place.SelectedIndex].List);
        };
        where.Children.Add(Ui.Row(L.T("Map"), place, L.T("Verplaats naar een andere map; de knop komt daar op de eerste vrije plek."), labelWidth: 120));

        var spot = new ComboBox();
        int at = current!.IndexOf(it), spots = Math.Max(Slots, at + 1);
        for (int i = 0; i < spots; i++)
            spot.Items.Add($"{i + 1}  –  " + (i == at ? L.T("deze knop") : Ring.IsFree(current, i) ? L.T("(Leeg)") : L.T("wisselen met ") + current[i].DisplayLabel));
        spot.SelectedIndex = at;
        spot.SelectionChanged += (_, _) => MoveToIndex(spot.SelectedIndex);
        where.Children.Add(Ui.Row(L.T("Plek in het wiel"), spot, L.T("Kies elke gewenste plek, ook na lege vakken. Eén plek opschuiven kan met ▲ ▼."), labelWidth: 120));

        if (it.IsGroup)
        {
            var actions = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            foreach (var (text, icon, tip, _, create) in Kinds)
            {
                var b = Ui.Btn(text == L.T("Map") ? L.T("Submap") : text);
                b.ToolTip = tip;
                b.Margin = new Thickness(0, 0, 8, 8);
                b.Click += (_, _) => { if (create == null) ImportServers(it.Items!); else AddItem(create(), it.Items); };
                actions.Children.Add(b);
            }
            if (CanGrow(it.Items!))
            {
                var more = Ui.Btn(L.T("Plek toevoegen"), "Primary");
                more.ToolTip = GrowTip;
                more.Margin = new Thickness(0, 0, 8, 8);
                more.Click += (_, _) => Grow(it.Items!);
                actions.Children.Insert(0, more);
            }
            p.Children.Add(Ui.Row(L.T("Inhoud"), actions, L.F($"Deze map bevat {Ring.Count(it.Items!)} van de {Slots} knoppen."), labelWidth: 120));
        }
    }

    /// <summary>Invoerveld voor een sneltoets per command, met verwijderknop.</summary>
    UIElement BuildHotkeyEditor(CommandItem it)
    {
        string emptyText = L.T("Geen – klik om in te stellen");
        var box = new TextBox
        {
            IsReadOnly = true, IsReadOnlyCaretVisible = false, Cursor = Cursors.Hand,
            Text = string.IsNullOrWhiteSpace(it.Hotkey) ? emptyText : it.Hotkey,
            FontWeight = string.IsNullOrWhiteSpace(it.Hotkey) ? FontWeights.Normal : FontWeights.SemiBold,
            Foreground = string.IsNullOrWhiteSpace(it.Hotkey) ? Ui.Muted : Ui.Text,
        };
        var hint = new TextBlock { FontSize = 11.5, Foreground = Ui.Warning, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) };
        var clear = Ui.Btn("", "Danger", "✕");
        clear.ToolTip = L.T("Sneltoets verwijderen");
        clear.Margin = new Thickness(6, 0, 0, 0);
        clear.IsEnabled = !string.IsNullOrWhiteSpace(it.Hotkey);

        void Show()
        {
            bool has = !string.IsNullOrWhiteSpace(it.Hotkey);
            box.Text = has ? it.Hotkey : emptyText;
            box.FontWeight = has ? FontWeights.SemiBold : FontWeights.Normal;
            box.Foreground = has ? Ui.Text : Ui.Muted;
            clear.IsEnabled = has;
        }

        clear.Click += (_, _) =>
        {
            it.Hotkey = null;
            hint.Text = "";
            Show();
            Changed(it);
        };
        box.GotKeyboardFocus += (_, _) =>
        {
            _app.SuspendHotkey(); // zodat bestaande sneltoetsen niet afgaan tijdens het intoetsen
            box.Text = L.T("Druk nu een toetscombinatie in…  (Esc = annuleren)");
            box.Foreground = Ui.Accent;
        };
        box.LostKeyboardFocus += (_, _) => { _app.ResumeHotkey(); Show(); };
        box.PreviewKeyDown += (_, e) =>
        {
            e.Handled = true;
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            var mods = Keyboard.Modifiers;
            if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) mods |= ModifierKeys.Windows;
            if (key == Key.Escape && mods == ModifierKeys.None) { Keyboard.ClearFocus(); _tree.Focus(); return; }
            if (Hotkey.IsModifierKey(key)) { box.Text = Hotkey.Format(mods, Key.None) + "+…"; return; }

            var hk = new Hotkey(mods, key);
            if (!hk.IsValid)
            {
                hint.Text = L.T("Gebruik minstens één van Ctrl, Alt, Shift of Win (of alleen een F-toets).");
                return;
            }
            if (hk == _app.MainHotkey)
            {
                hint.Text = L.F($"{hk} is al de sneltoets van het wiel zelf.");
                return;
            }
            if (hk == _app.TypingCancelHotkey)
            {
                hint.Text = L.F($"{hk} is al de sneltoets om typen te annuleren.");
                return;
            }
            var other = FindByHotkey(_root, hk, it);
            if (other != null)
            {
                hint.Text = L.F($"{hk} wordt al gebruikt door '{other.DisplayLabel}'.");
                return;
            }
            hint.Text = "";
            it.Hotkey = hk.ToString();
            Changed(it);
            _tree.Focus();
        };

        var row = new DockPanel();
        DockPanel.SetDock(clear, Dock.Right);
        row.Children.Add(clear);
        row.Children.Add(box);
        var sp = new StackPanel();
        sp.Children.Add(row);
        sp.Children.Add(hint);
        return sp;
    }

    static CommandItem? FindByHotkey(List<CommandItem> list, Hotkey hk, CommandItem except)
    {
        foreach (var i in list)
        {
            if (!ReferenceEquals(i, except) && Hotkey.TryParse(i.Hotkey, out var h) && h == hk) return i;
            if (i.IsGroup && FindByHotkey(i.Items!, hk, except) is { } found) return found;
        }
        return null;
    }

    void ShowIconPicker(Button anchor, TextBox target)
    {
        var grid = new UniformGrid { Columns = 8 };
        var popup = new Popup
        {
            PlacementTarget = anchor, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade,
        };
        foreach (var icon in IconChoices)
        {
            var b = new Button
            {
                Content = icon, FontFamily = Ui.IconFont, FontSize = 18, Width = 38, Height = 38, Padding = new Thickness(0),
                MinHeight = 0, Style = (Style)FindResource("Ghost"),
            };
            b.Click += (_, _) => { target.Text = icon; popup.IsOpen = false; };
            grid.Children.Add(b);
        }
        popup.Child = new CutBorder
        {
            Background = Ui.Popup, BorderBrush = Ui.CardBorder, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10), Padding = new Thickness(6), Margin = new Thickness(0, 4, 12, 12),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = 0.18 },
            Child = grid,
        };
        popup.IsOpen = true;
    }

    void Changed(CommandItem it)
    {
        MarkDirty();
        RefreshHeader(it);
        RefreshPreview();
    }

    // ---- Voorbeeld ------------------------------------------------------------------

    List<CommandItem> CurrentRing => _selected != null ? ParentList(_selected) ?? _root : _emptySlot?.Ring ?? _root;

    void RefreshPreview()
    {
        var ring = CurrentRing;
        var shown = _app.Settings;
        if (Slots != shown.SlotCount) { shown = shown.Clone(); shown.SlotCount = Slots; }
        _preview.Configure(shown, Themes.Get(shown));
        _grow.Visibility = _growPreview.Visibility = CanGrow(ring) ? Visibility.Visible : Visibility.Collapsed;
        _preview.ClipboardPreview = App.GetClipboardText();
        var owner = OwnerOf(ring);
        _preview.SetItems(ring, owner?.DisplayLabel ?? "Roos Works Command Wheel");
        _preview.Hint = owner != null ? L.T("Klik hier om terug te gaan") : L.T("Klik op een lege plek om toe te voegen");
        int idx = _selected != null ? ring.IndexOf(_selected) : -1;
        if (_emptySlot != null) idx = _emptySlot.Index;
        _preview.HoverIndex = idx >= 0 && idx < Slots ? idx : -1;
        _breadcrumb.Text = RingName(ring);

        _ringInfo.Text = L.F($"{RingName(ring)}: {Ring.Count(ring)} van {Slots} knoppen gebruikt");
        _ringInfo.Foreground = ring.Count > Slots ? Ui.Warning : Ui.Muted;
    }

    void OnPreviewClick(object sender, MouseButtonEventArgs e)
    {
        ClickPreview(_preview.IndexFromPoint(e.GetPosition(_preview)));
    }

    void ClickPreview(int idx)
    {
        var ring = CurrentRing;
        if (idx < 0)
        {
            var owner = OwnerOf(ring);
            if (owner != null) RebuildTreeSelect(owner);
            return;
        }
        if (!Ring.IsFree(ring, idx)) RebuildTreeSelect(ring[idx]);
        else SelectNode(_slotNodes.GetValueOrDefault(new EmptySlot(ring, idx))); // in het midden kies je wat er komt
    }

    /// <summary>Kiest een plek in de hoofdring. Een al geopende editor kan niet-opgeslagen verplaatsingen hebben: zoek de knop dan op.</summary>
    internal void SelectSlot(int index, CommandItem expected)
    {
        if (expected.IsPlaceholder)
        {
            SelectNode(_slotNodes.GetValueOrDefault(new EmptySlot(_root, index)));
            return;
        }
        bool Same(CommandItem i) => !i.IsPlaceholder && i.Label == expected.Label && i.SameAction(expected);
        var item = index < _root.Count && Same(_root[index]) ? _root[index]
            : _root.FirstOrDefault(Same) ?? (index < _root.Count ? _root[index] : null);
        if (item == null) return;
        RebuildTreeSelect(item);
        if (item.IsGroup && _nodes.TryGetValue(item, out var folder)) folder.IsExpanded = true; // inhoud meteen in beeld
    }

    void RebuildTreeSelect(CommandItem item) => SelectNode(_nodes.GetValueOrDefault(item));

    static void SelectNode(TreeViewItem? node)
    {
        if (node == null) return;
        for (var p = node.Parent as TreeViewItem; p != null; p = p.Parent as TreeViewItem) p.IsExpanded = true;
        node.IsSelected = true;
        node.BringIntoView();
    }

    // ---- Opslaan, importeren, exporteren ----------------------------------------

    void MarkDirty()
    {
        if (_rebuilding) return;
        _dirty = true;
        Record();
        UpdateStatus();
    }

    void UpdateStatus()
    {
        _status.Text = _dirty ? L.T("●  Niet-opgeslagen wijzigingen") : "";
        _saveButton.IsEnabled = _dirty;
        _undoButton.IsEnabled = _undo.Count > 0;
        _redoButton.IsEnabled = _redo.Count > 0;
        _status.Foreground = Ui.Warning;
    }

    bool Save()
    {
        var missing = new List<string>();
        CollectMissing(_root, missing);
        if (missing.Count > 0)
        {
            Dialog.Message(this, DialogKind.Warning, L.T("Nog niet alles is ingevuld"), L.T("Deze knoppen zijn nog niet compleet:\n\n• ") + string.Join("\n• ", missing.Take(10)) +
                 L.T("\n\nVul ze in of verwijder ze."));
            return false;
        }
        try
        {
            _app.SaveCommands(_root.Select(i => i.DeepClone()).ToList());
            if (Slots != _app.Settings.SlotCount) _app.SaveSlotCount(Slots);
            _settingSlots = Slots;
        }
        catch (Exception ex)
        {
            Dialog.Message(this, DialogKind.Error, L.T("Opslaan is mislukt"), ex.Message);
            return false;
        }
        _dirty = false;
        _fresh.Clear();
        if (_back != null) _back.Visibility = Visibility.Collapsed;
        _saved = _current;
        _typingIn = null;
        _saveButton.IsEnabled = false;
        Ui.ShowToast((Grid)Content, L.T("Commands opgeslagen"));
        _status.Text = L.T("✓  Opgeslagen – het wiel gebruikt de nieuwe indeling");
        _status.Foreground = Ui.Success;
        return true;
    }

    void CollectMissing(List<CommandItem> list, List<string> missing)
    {
        foreach (var i in list)
        {
            if (i.IsGroup) CollectMissing(i.Items!, missing);
            else if (!i.IsPlaceholder && !i.IsClipboard && Problem(i) is { } problem) missing.Add($"{RingName(list)} › {i.DisplayLabel}: {problem}");
        }
    }

    internal void Import()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = L.T("Roos Works Command Wheel-bestand (*.json)|*.json"), Title = L.T("Commands importeren") };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var list = ConfigStore.ParseCommandsFile(dlg.FileName);
            string hidden = list.Count > Slots ? L.F($"\n\nLet op: de set gebruikt {list.Count} plekken en je wiel toont er {Slots}. Verhoog dan het aantal knoppen in de instellingen.") : "";
            if (!Dialog.Confirm(this, L.T("Set importeren?"), L.F($"Je huidige set wordt vervangen door '{Path.GetFileName(dlg.FileName)}' ({CountAll(list)} onderdelen).\n\nJe huidige set blijft in gebruik tot je op Opslaan klikt.") + hidden + ProgramsIn(list), L.T("Vervangen"))) return;
            Load(list, undoable: true);
            MarkDirty();
            Ui.ShowToast((Grid)Content, L.T("Geïmporteerd – klik op Opslaan"));
        }
        catch (Exception ex)
        {
            Dialog.Message(this, DialogKind.Error, L.T("Importeren is mislukt"), L.T("Dit bestand kon niet worden gelezen: ") + ex.Message);
        }
    }

    /// <summary>Een set van een ander kan programma's starten: laat vooraf zien welke.</summary>
    internal static string ProgramsIn(List<CommandItem> list)
    {
        var lines = App.AllItems(list).Where(i => i.IsProgram && i.IsExecutable)
            .Select(i => $"• {i.DisplayLabel}: {Programs.Expand(i.Command!)} {i.Arguments}".TrimEnd() + (i.Admin == true ? L.T(" (als administrator)") : "")).Distinct().ToList();
        string text = lines.Count == 0 ? "" : L.T("\n\nDeze set heeft knoppen die een programma starten. Controleer of je ze vertrouwt:\n") + string.Join("\n", lines);
        var servers = App.AllItems(list).Where(i => i.IsRdp && i.IsExecutable).Select(i => i.ActionText).Distinct().ToList();
        if (servers.Count > 0)
            text += L.T("\n\nDeze set heeft knoppen die met deze servers verbinden:\n") + string.Join("\n", servers.Take(10).Select(s => "• " + s)) +
                    (servers.Count > 10 ? "\n" + L.F($"• en nog {servers.Count - 10}") : "");
        return text;
    }

    void RestoreBackup()
    {
        var w = new BackupWindow(Backups.List()) { Owner = this };
        if (w.ShowDialog() != true || w.Chosen is not { } backup) return;
        if (_dirty && !Dialog.Confirm(this, L.T("Back-up terugzetten?"), L.T("Je hebt wijzigingen die nog niet zijn opgeslagen. Die worden vervangen door de back-up."), L.T("Terugzetten"), danger: true)) return;
        ApplyBackup(backup);
    }

    void ApplyBackup(Backups.Entry backup)
    {
        Load(backup.Commands, undoable: true);
        MarkDirty();
        Ui.ShowToast((Grid)Content, L.T("Back-up teruggezet – klik op Opslaan"));
    }

    void Export()
    {
        if (ExportWithDialog(this, _root) == null) return;
        Ui.ShowToast((Grid)Content, L.T("Commands geëxporteerd"));
    }

    /// <summary>Vraagt een bestandsnaam en schrijft de set weg. Geeft het pad terug, of null bij annuleren of een fout.</summary>
    internal static string? ExportWithDialog(Window owner, List<CommandItem> commands)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Roos Works Command Wheel-bestand (*.json)|*.json", FileName = $"Roos Works Command Wheel commands {DateTime.Now:yyyy-MM-dd}.json",
            Title = L.T("Commands exporteren"),
        };
        if (dlg.ShowDialog(owner) != true) return null;
        try
        {
            ConfigStore.ExportCommands(dlg.FileName, commands);
            return dlg.FileName;
        }
        catch (Exception ex)
        {
            Dialog.Message(owner, DialogKind.Error, L.T("Exporteren is mislukt"), ex.Message);
            return null;
        }
    }
    /// <summary>Instellingen (bv. aantal knoppen) zijn gewijzigd.</summary>
    public void OnSettingsChanged()
    {
        bool was = _dirty;
        int slots = _app.Settings.SlotCount;
        if (slots != _settingSlots)
        {
            // Een nieuwe keuze in de instellingen gaat voor, ook voor de stappen van Ongedaan maken.
            Slots = _settingSlots = slots;
            foreach (var steps in new[] { _undo, _redo })
                for (int i = 0; i < steps.Count; i++) steps[i] = steps[i] with { Slots = slots };
            _current = _current with { Slots = slots };
            _saved = _saved with { Slots = slots };
            if (_emptySlot?.Index >= slots) _emptySlot = null;
            was = !_current.Same(_saved);
        }
        RebuildTree(_selected, _emptySlot);
        _dirty = was;
        UpdateStatus();
    }

    /// <summary>Alleen voor de --render ontwikkelmodus.</summary>
    internal void SelectForPreview(int rootIndex, int childIndex)
    {
        var item = _root[rootIndex];
        if (childIndex >= 0 && item.IsGroup) item = item.Items![childIndex];
        RebuildTreeSelect(item);
    }

    /// <summary>Alleen voor de --render ontwikkelmodus: tabbladen en het terugzetten van een back-up.</summary>
    /// <summary>Alleen voor --render-language: elke soort knop en een lege plek.</summary>
    internal void RenderAll(string outDir)
    {
        void Save(string name) => PreviewRenderer.SaveWindow(this, Path.Combine(outDir, $"editor-{name}.png"));
        void Tabs(string name)
        {
            for (int i = 0; i < 3; i++) { _detailTab = i; ShowDetail(); Save($"{name}-{i + 1}"); }
            _detailTab = 0;
        }
        SelectForPreview(1, 2); Tabs("command");
        SelectForPreview(1, -1); Save("map");
        SelectForPreview(8, -1); Tabs("klembord");
        foreach (var (item, name) in new[] { (NewText(), "tekst"), (NewWebsite(), "website"), (NewProgram(), "programma"), (NewRdp(), "rdp"),
            (new CommandItem { Label = "srv-dc01", Command = "srv-dc01", Action = CommandItem.RdpAction, Rdp = new() { Screen = RdpScreen.Window, Extra = RdpExtra.Options } }, "rdp-extra") })
        {
            _root[0] = item;
            RebuildTree(item);
            Tabs(name);
        }
        Ring.Clear(_root, 0);
        RebuildTree(null, new EmptySlot(_root, 0)); Save("lege-plek");
    }

    internal void TestTabsAndBackup(string outDir)
    {
        void Expect(bool ok, string what) { if (!ok) throw new InvalidOperationException(what); }
        TabControl Tabs() => ((DockPanel)_detailHost.Content).Children.OfType<TabControl>().Single();
        SelectForPreview(1, 2);
        foreach (var i in new[] { 0, 2, 1 })
        {
            Tabs().SelectedIndex = i;
            PreviewRenderer.SaveWindow(this, Path.Combine(outDir, $"editor-tab-{i + 1}.png"));
        }
        _selected!.Confirm = true;
        ShowDetail();
        PreviewRenderer.SaveWindow(this, Path.Combine(outDir, "editor-riskant-aan.png"));
        Ui.SetTheme(UiTheme.Dark);
        PreviewRenderer.SaveWindow(this, Path.Combine(outDir, "editor-riskant-donker.png"));
        Ui.SetTheme(UiTheme.Light);
        _selected.Confirm = null;
        SelectForPreview(1, 3);
        Expect(Tabs().SelectedIndex == 1, "Gekozen tabblad moet blijven staan bij een andere knop");
        var combo = ((StackPanel)((ScrollViewer)((TabItem)Tabs().Items[1]).Content).Content);
        Expect(combo.Children.Count >= 5, "Tabblad Uitvoeren mist opties");
        _detailTab = 0;
        ApplyBackup(new Backups.Entry("", DateTime.Now, new() { new CommandItem { Label = "oud", Command = "echo oud" } }));
        Expect(_dirty && _saveButton.IsEnabled && _root.Count == 1 && _root[0].Label == "oud", "Back-up moet klaarstaan om op te slaan");
        Load(_app.Commands);
    }

    /// <summary>Alleen voor de --render ontwikkelmodus: plaatsen op lege vakken, verplaatsen, verwijderen, export en import.</summary>
    internal void TestPlacement(string outDir)
    {
        void Expect(bool ok, string what) { if (!ok) throw new InvalidOperationException(what); }
        string Layout(List<CommandItem> l) => string.Join(",", l.Select(i => i.IsPlaceholder ? "-" : i.Label));
        static CommandItem Cmd(string n) => new() { Label = n, Command = "echo " + n };

        // Klik in het voorbeeld van de instellingen
        var saved = new[] { Cmd("a"), CommandItem.Empty, new CommandItem { Label = "map", Items = new() { Cmd("m") } }, Cmd("c") };
        Load(saved);
        SelectSlot(3, saved[3]);
        Expect(_selected == _root[3] && _nameBox?.Text == "c", "Klik op command moet dat command openen");
        SelectSlot(2, saved[2]);
        Expect(_selected == _root[2] && _nodes[_root[2]].IsExpanded, "Klik op map moet de map kiezen en uitklappen");
        SelectSlot(1, saved[1]);
        Expect(_selected == null && _emptySlot?.Index == 1 && Layout(_root) == "a,-,map,c", "Klik op leeg vak kiest alleen de plek");
        SelectSlot(3, saved[3]);
        MoveToIndex(6);
        SelectSlot(0, saved[0]);
        SelectSlot(3, saved[3]);
        Expect(_selected == _root[6], "Verplaatst command moet teruggevonden worden");

        Load(new[] { Cmd("a"), Cmd("b"), Cmd("c") });
        _slotNodes[new EmptySlot(_root, 7)].IsSelected = true;            // plek 8 aanklikken
        AddItem(Cmd("x"));                                                // tegel in het midden
        Expect(Layout(_root) == "a,b,c,-,-,-,-,x", "Plek 8 via tegel: " + Layout(_root));
        PreviewRenderer.SaveWindow(this, Path.Combine(outDir, "plaatsing-plek-8.png"));
        AddItem(Cmd("y"), _root, 5);                                      // klik in het voorbeeld / knop bij lege plek
        Expect(Layout(_root) == "a,b,c,-,-,y,-,x", "Plek 6: " + Layout(_root));
        MoveToIndex(9);
        Expect(Layout(_root) == "a,b,c,-,-,-,-,x,-,y", "Verplaatsen naar plek 10: " + Layout(_root));
        Move(-1);
        Expect(Layout(_root) == "a,b,c,-,-,-,-,x,y", "Omhoog: " + Layout(_root));
        MoveToIndex(0);
        Expect(Layout(_root) == "y,b,c,-,-,-,-,x,a", "Wisselen: " + Layout(_root));
        RebuildTreeSelect(_root[1]);
        Delete();
        Expect(Layout(_root) == "y,-,c,-,-,-,-,x,a" && _emptySlot?.Index == 1, "Verwijderen schuift niet op: " + Layout(_root));
        AddItem(NewFolder());
        AddItem(Cmd("m"), _root[1].Items, 4);
        Expect(Layout(_root[1].Items!) == "-,-,-,-,m", "Plek 5 in map: " + Layout(_root[1].Items!));

        string file = Path.Combine(outDir, "export-test.json");
        ConfigStore.ExportCommands(file, _root);
        var back = ConfigStore.ParseCommandsFile(file);
        Expect(JsonSerializer.Serialize(back, ConfigStore.Json) == JsonSerializer.Serialize(_root, ConfigStore.Json)
               && back[3].IsPlaceholder && back[1].Items![4].Label == "m", "Export en import moeten gelijk zijn");
        var missing = new List<string>();
        CollectMissing(back, missing);
        Expect(missing.Count == 0 && CountAll(back) == 6, $"Lege vakken mogen opslaan niet blokkeren ({missing.Count}, {CountAll(back)})");
        File.WriteAllText(file, "{\"hotkey\":\"Ctrl+Alt+Space\"}");
        bool refused = false;
        try { ConfigStore.ParseCommandsFile(file); } catch (InvalidDataException) { refused = true; }
        Expect(refused, "Een ander json-bestand moet geweigerd worden");
        File.Delete(file);
        Load(_app.Commands);
    }

    /// <summary>Alleen voor de --render ontwikkelmodus: ongedaan maken en opnieuw, bij elke soort wijziging.</summary>
    internal void TestUndo(string outDir)
    {
        void Expect(bool ok, string what) { if (!ok) throw new InvalidOperationException("Ongedaan maken: " + what); }
        string Json() => JsonSerializer.Serialize(_root, ConfigStore.Json);
        static CommandItem Cmd(string n) => new() { Label = n, Command = "echo " + n };
        Load(new[] { Cmd("a"), new CommandItem { Label = "map", Items = new() { Cmd("m"), Cmd("n") } }, Cmd("c") });
        Expect(!_undoButton.IsEnabled && !_redoButton.IsEnabled, "knoppen horen eerst grijs te zijn");
        var states = new List<string> { Json() };
        void Did(string what) { Expect(Json() != states[^1], what + " wijzigde niets"); states.Add(Json()); }

        RebuildTreeSelect(_root[1].Items![1]);
        Delete(); Did("verwijderen in map");
        RebuildTreeSelect(_root[0]);
        MoveToIndex(5); Did("verplaatsen");
        Duplicate(); Did("dupliceren");
        MoveToRing(_root[1].Items!); Did("naar map");
        _nameBox!.Text = "andere naam"; Did("naam");
        _fields["command"].Text = "echo {vraag:Naam}"; Did("command");
        _selected!.Confirm = true; Changed(_selected); Did("riskant");
        AddItem(NewFolder(), _root, 7); Did("map toevoegen");
        _expanded.Add(_root[1]);
        Load(new[] { Cmd("import") }, undoable: true); MarkDirty(); Did("importeren");
        PreviewRenderer.SaveWindow(this, Path.Combine(outDir, "editor-ongedaan.png"));

        for (int i = states.Count - 2; i >= 0; i--) { Undo(); Expect(Json() == states[i], $"stap {i} klopt niet"); }
        Expect(!_dirty && !_saveButton.IsEnabled && !_undoButton.IsEnabled && _redoButton.IsEnabled, "terug bij het begin is er niets op te slaan");
        Expect(_selected?.Label == "n", "het teruggehaalde command moet gekozen zijn, niet " + (_selected?.Label ?? "niets"));
        for (int i = 1; i < states.Count; i++) { Redo(); Expect(Json() == states[i], $"opnieuw, stap {i} klopt niet"); }
        Expect(_dirty && !_redoButton.IsEnabled, "na alles opnieuw is er iets op te slaan");
        Undo();
        RebuildTreeSelect(_root[2]);
        Delete();
        Expect(_redo.Count == 0, "een nieuwe wijziging wist Opnieuw");
        Load(_app.Commands);
    }

    /// <summary>Alleen voor de --render ontwikkelmodus: de knoppen Website en Programma.</summary>
    internal void TestOpeners(string outDir)
    {
        void Expect(bool ok, string what) { if (!ok) throw new InvalidOperationException("Website/programma: " + what); }
        string Shot(string n) => Path.Combine(outDir, n + ".png");
        static T? Child<T>(DependencyObject o, Func<T, bool>? ok = null) where T : DependencyObject
        {
            foreach (var c in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>())
                if (c is T t && (ok == null || ok(t))) return t; else if (Child(c, ok) is { } found) return found;
            return null;
        }
        void Wait(Func<bool> until) { for (int i = 0; i < 200 && !until(); i++) PreviewRenderer.Pump(50); }
        // De testmodus draait buiten de berichtenlus; zonder dit komt code na een await op een andere thread terecht.
        System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(Dispatcher));
        PreviewRenderer.Pump(3000); // tot de melding van de vorige test weg is
        var missing = new List<string>();
        Load(new[] { new CommandItem { Label = "a", Command = "echo a" } });

        Expect(Title.Contains(Setup.CurrentVersionText), "versie hoort in de titelbalk");
        SelectSlot(4, CommandItem.Empty);
        PreviewRenderer.SaveWindow(this, Shot("editor-lege-plek"));
        Ui.SetTheme(UiTheme.Dark);
        PreviewRenderer.SaveWindow(this, Shot("editor-lege-plek-donker"));
        Ui.SetTheme(UiTheme.Light);
        var tile = Child<Button>((DependencyObject)_detailHost.Content, b => System.Windows.Automation.AutomationProperties.GetName(b) == "Website")!;
        tile.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Expect(_root.Count == 5 && _root[4].IsWebsite && ReferenceEquals(_selected, _root[4]), "tegel Website moet plek 5 vullen");

        // Terug naar de keuze
        Button? Back() => Child<Button>((DependencyObject)_detailHost.Content, b => System.Windows.Automation.AutomationProperties.GetName(b) == "Terug");
        void Press(Button b) => b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        PreviewRenderer.SaveWindow(this, Shot("editor-terug"));
        Press(Back()!);
        Expect(_root.Count == 1 && _selected == null && _emptySlot?.Index == 4 && !_dirty && !_saveButton.IsEnabled, "Terug moet plek 5 weer leeg maken, zonder iets om op te slaan");
        Press(Child<Button>((DependencyObject)_detailHost.Content, b => System.Windows.Automation.AutomationProperties.GetName(b) == "Map")!);
        Expect(_root[4].IsGroup && Back() != null, "na Terug moet een map te kiezen zijn");
        PreviewRenderer.SaveWindow(this, Shot("editor-terug-map"));
        var folder = _root[4];
        AddItem(NewCommand(), folder.Items, 2);
        Press(Back()!);
        Expect(folder.Items!.Count == 0 && ReferenceEquals(_emptySlot?.Ring, folder.Items) && _emptySlot.Index == 2, "Terug in een map blijft in die map");
        AddItem(NewCommand(), folder.Items, 2);
        _fields["command"].Text = "echo x";
        bool asked = false;
        Dialog.TestHook = d => { asked = true; PreviewRenderer.SaveWindow(d, Shot("vraag-terug")); d.Close(); };
        Press(Back()!);
        Dialog.TestHook = null;
        Expect(asked && folder.Items!.Count == 3, "ingevuld: eerst vragen, en bij Annuleren blijft alles staan");
        RebuildTreeSelect(_root[0]);
        Expect(Back() == null, "geen Terug bij een bestaande knop");
        Undo(); Redo();

        // Klik in het voorbeeld op een lege plek: alleen kiezen, niets aanmaken
        Load(new[] { new CommandItem { Label = "a", Command = "echo a" }, new CommandItem { Label = "map", Items = new() { new CommandItem { Label = "m", Command = "echo m" } } } });
        ClickPreview(6);
        Expect(!_dirty && _root.Count == 2 && _emptySlot?.Index == 6 && Child<Button>((DependencyObject)_detailHost.Content, b => System.Windows.Automation.AutomationProperties.GetName(b) == "Programma") != null, "lege plek in het voorbeeld toont de keuzes");
        RebuildTreeSelect(_root[1].Items![0]);
        ClickPreview(3);
        Expect(!_dirty && ReferenceEquals(_emptySlot?.Ring, _root[1].Items) && _emptySlot!.Index == 3, "lege plek in een map via het voorbeeld");
        Load(new[] { new CommandItem { Label = "a", Command = "echo a" } });

        AddItem(NewWebsite());
        CollectMissing(_root, missing);
        Expect(missing.Count == 1 && missing[0].EndsWith("nog geen adres ingevuld"), "leeg adres moet gemeld worden");
        _fields["command"].Text = "file:///c:/windows/notepad.exe";
        Expect(Problem(_selected!) == "geen geldig webadres", "file: mag niet");
        PreviewRenderer.SaveWindow(this, Shot("editor-website-fout"));
        _fields["command"].Text = "https://voorbeeld.nl/ticket/{vraag:Ticketnummer}";
        Expect(Problem(_selected!) == null, "adres met invulveld is goed");
        var browser = Child<ComboBox>((DependencyObject)_detailHost.Content)!;
        Expect(browser.SelectedIndex == 0 && _selected!.Browser == null, "standaard de standaardbrowser");
        if (Browsers.All() is { Count: > 0 } all)
        {
            browser.SelectedIndex = 1;
            Expect(_selected!.Browser == all[0].Name, "gekozen browser");
            Wait(() => browser.Items.Cast<ProgramEntry>().All(b => b.Target == "" || b.Icon != null));
            Expect(browser.Items.Cast<ProgramEntry>().All(b => b.Target == "" || b.Icon != null), "browsericonen ontbreken");
            browser.IsDropDownOpen = true;
            PreviewRenderer.Pump(400);
            PreviewRenderer.SaveElement((FrameworkElement)((System.Windows.Controls.Primitives.Popup)browser.Template.FindName("PART_Popup", browser)).Child, Shot("browser-lijst"));
            browser.IsDropDownOpen = false;
        }
        PreviewRenderer.SaveWindow(this, Shot("editor-website"));
        _selected!.Browser = "Netscape Navigator";
        ShowDetail();
        PreviewRenderer.SaveWindow(this, Shot("editor-website-geen-browser"));

        AddItem(NewProgram());
        Wait(() => Programs.Loaded != null);
        Expect(Programs.Loaded!.Count > 10, "te weinig programma's gevonden: " + Programs.Loaded.Count);
        ProgramPicker Picker() => Child<ProgramPicker>((DependencyObject)_detailHost.Content)!;
        PreviewRenderer.Pump(100);
        PreviewRenderer.SaveWindow(this, Shot("editor-programma-leeg"));
        var picker = Picker();
        picker.Open();
        PreviewRenderer.Pump(1500);
        PreviewRenderer.SaveElement(picker.List, Shot("programma-lijst"));
        picker.Open();
        Expect(picker.Search("bestaatechtniet") == 0, "zoeken zonder resultaat");
        PreviewRenderer.Pump(200);
        Expect(picker.IsOpen, "keuzelijst sluit tijdens het zoeken");
        PreviewRenderer.SaveElement(picker.List, Shot("programma-lijst-niets"));
        picker.Open();
        PreviewRenderer.Pump(100);
        Expect(picker.Search("mstsc") >= 1, "extern bureaublad niet gevonden op bestandsnaam");
        PreviewRenderer.Pump(800);
        PreviewRenderer.SaveElement(picker.List, Shot("programma-lijst-zoeken"));
        picker.PickSelected();
        Expect(Programs.ShortName(_selected!.Command).Equals("mstsc.exe", StringComparison.OrdinalIgnoreCase) && _selected.Command!.StartsWith("%windir%", StringComparison.OrdinalIgnoreCase), "gekozen: " + _selected.Command);
        Expect(_selected.Label == Programs.Find(_selected.Command)!.Name, "naam moet meeveranderen, niet " + _selected.Label);
        _fields["parameters"].Text = "/v:{vraag:Server}";
        Child<CheckBox>((DependencyObject)_detailHost.Content, c => Equals(c.Content, "Als administrator starten"))!.IsChecked = true;
        _selected.Admin = true;
        Changed(_selected);
        Wait(() => ProgramIcons.TryGet(_selected.Command, out _));
        PreviewRenderer.Pump(200);
        PreviewRenderer.SaveWindow(this, Shot("editor-programma"));
        Expect(ProgramIcons.Get(_selected.Command) != null, "icoon van mstsc ontbreekt");
        _detailTab = 1; ShowDetail();
        PreviewRenderer.SaveWindow(this, Shot("editor-programma-uitvoeren"));
        _detailTab = 0; ShowDetail();
        Ui.SetTheme(UiTheme.Dark);
        picker = Picker();
        picker.Open();
        PreviewRenderer.Pump(400);
        PreviewRenderer.SaveWindow(this, Shot("editor-programma-donker"));
        PreviewRenderer.SaveElement(picker.List, Shot("programma-lijst-donker"));
        picker.Close();
        Ui.SetTheme(UiTheme.Light);

        Expect(ProgramsIn(_root).Contains("mstsc.exe /v:{vraag:Server} (als administrator)"), "import moet programma's tonen: " + ProgramsIn(_root));
        Expect(ProgramsIn(new() { new CommandItem { Command = "x" } }) == "", "alleen programma's tonen");
        string file = Path.Combine(outDir, "export-test.json");
        ConfigStore.ExportCommands(file, _root);
        Expect(JsonSerializer.Serialize(ConfigStore.ParseCommandsFile(file), ConfigStore.Json) == JsonSerializer.Serialize(_root, ConfigStore.Json), "export en import moeten gelijk zijn");
        File.Delete(file);

        // Store-app en een programma dat er niet is
        if (Programs.Loaded.Find(p => p.Target.Contains("WindowsCalculator")) is { } store)
        {
            _selected.Command = store.Target; _selected.Admin = null;
            Changed(_selected);
            ShowDetail();
            bool Told() => Child<TextBlock>((DependencyObject)_detailHost.Content, t => t.Text == "Windows kan deze app niet als administrator starten.") != null;
            Wait(Told);
            Expect(Told(), "uitleg bij een Store-app die niet als administrator kan");
            Expect(!Child<CheckBox>((DependencyObject)_detailHost.Content, c => Equals(c.Content, "Als administrator starten"))!.IsEnabled, "Rekenmachine kan niet als administrator");
            PreviewRenderer.SaveWindow(this, Shot("editor-programma-store"));
        }
        _selected.Command = @"%ProgramFiles%\Bestaat niet\weg.exe";
        Changed(_selected);
        ShowDetail();
        PreviewRenderer.Pump(300);
        PreviewRenderer.SaveWindow(this, Shot("editor-programma-weg"));
        Undo();
        Load(_app.Commands);
    }

    /// <summary>Alleen voor de --render ontwikkelmodus: RDP-knoppen, de extra opties en servers uit een CSV-bestand.</summary>
    internal void TestRdp(string outDir)
    {
        void Expect(bool ok, string what) { if (!ok) throw new InvalidOperationException("RDP: " + what); }
        string Shot(string n) => Path.Combine(outDir, n + ".png");
        string Json() => JsonSerializer.Serialize(_root, ConfigStore.Json);
        IEnumerable<T> All<T>(DependencyObject o) where T : DependencyObject =>
            LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>().SelectMany(c => (c is T t ? new[] { t } : Array.Empty<T>()).Concat(All<T>(c)));
        T[] Here<T>() where T : DependencyObject => All<T>((DependencyObject)_detailHost.Content).ToArray();
        void Tick(string text)
        {
            var box = Here<CheckBox>().Single(c => Equals(c.Content, text));
            _tree.Focus(); // een echte klik haalt de focus ook uit het tekstvak
            box.IsChecked = box.IsChecked != true;
            box.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }

        Load(new[] { new CommandItem { Label = "a", Command = "echo a" } });
        AddItem(NewRdp());
        Expect(Problem(_selected!) == "nog geen server ingevuld", "lege server moet gemeld worden");
        PreviewRenderer.SaveWindow(this, Shot("editor-rdp-leeg"));
        _fields["command"].Text = "srv dc01 /shadow:1";
        Expect(Problem(_selected!) == "geen geldige servernaam", "geen parameters via de servernaam");
        PreviewRenderer.SaveWindow(this, Shot("editor-rdp-fout"));
        _fields["command"].Text = "srv-dc01:3390";
        Expect(Problem(_selected!) == null && _selected!.Label == "srv-dc01:3390", "naam moet meegaan met de server, niet " + _selected!.Label);
        _nameBox!.Text = "Domeincontroller";
        _fields["command"].Text = "srv-dc01";
        Expect(_selected.Label == "Domeincontroller" && _selected.Rdp == null, "eigen naam blijft staan, en zonder opties niets in het bestand");

        string before = Json();
        Tick("Beheersessie (/admin)");
        Expect(_selected.Rdp?.AdminSession == true, "beheersessie");
        Tick("Beheersessie (/admin)");
        Expect(Json() == before, "uitzetten laat niets achter");
        Undo();
        Expect(_selected!.Rdp?.AdminSession == true, "ongedaan maken geldt ook voor de opties");
        Here<ComboBox>().First(c => c.Items.Contains("Volledig scherm")).SelectedIndex = 3;
        _fields["breedte"].Text = "19x";
        Expect(Problem(_selected) == "geen geldige venstergrootte", "venstergrootte controleren");
        _fields["breedte"].Text = "1920";
        _fields["hoogte"].Text = "1080";
        _fields["gateway"].Text = "gateway.contoso.com";
        Expect(Problem(_selected) == null && _selected.Rdp is { Screen: RdpScreen.Window, Width: 1920, Height: 1080, Gateway: "gateway.contoso.com" }, "opties");
        PreviewRenderer.SaveWindow(this, Shot("editor-rdp"));
        _detailTab = 1; ShowDetail();
        PreviewRenderer.SaveWindow(this, Shot("editor-rdp-extra-uit"));
        Here<ComboBox>().First(c => c.Items.Contains("Extra opties gebruiken")).SelectedIndex = 1;
        _fields["gebruiker"].Text = @"CONTOSO\admin";
        Tick("Klembord");
        Expect(_selected.Rdp is { Extra: RdpExtra.Options, User: @"CONTOSO\admin", Clipboard: false }, "extra opties");
        PreviewRenderer.SaveWindow(this, Shot("editor-rdp-extra"));
        Ui.SetTheme(UiTheme.Dark);
        PreviewRenderer.SaveWindow(this, Shot("editor-rdp-extra-donker"));
        Ui.SetTheme(UiTheme.Light);
        Duplicate();
        Expect(!ReferenceEquals(_root[1].Rdp, _root[2].Rdp) && _root[1].Rdp == _root[2].Rdp, "een kopie heeft eigen opties");
        Here<ComboBox>().First(c => c.Items.Contains("Extra opties gebruiken")).SelectedIndex = 2;
        Expect(_selected!.IsRdpFile && !_selected.IsExecutable && Problem(_selected) == "nog geen .rdp-bestand gekozen", "bestand nog kiezen");
        _fields["rdpbestand"].Text = @"%USERPROFILE%\Bestaat niet\klant.rdp";
        Expect(Problem(_selected) == null && _selected.IsExecutable && _selected.FillText == null && _selected.ActionText == "klant.rdp", "bestaand .rdp-bestand");
        PreviewRenderer.SaveWindow(this, Shot("editor-rdp-bestand"));
        _detailTab = 0; ShowDetail();
        PreviewRenderer.SaveWindow(this, Shot("editor-rdp-bestand-inhoud"));
        _detailTab = 2; ShowDetail();
        PreviewRenderer.SaveWindow(this, Shot("editor-rdp-plek"));
        _detailTab = 0;

        string file = Path.Combine(outDir, "export-test.json");
        ConfigStore.ExportCommands(file, _root);
        Expect(JsonSerializer.Serialize(ConfigStore.ParseCommandsFile(file), ConfigStore.Json) == Json(), "export en import moeten gelijk zijn");
        File.Delete(file);
        Expect(ProgramsIn(_root).Contains("• srv-dc01") && ProgramsIn(_root).Contains("• klant.rdp"), "import moet de servers tonen");

        // CSV: één stap om ongedaan te maken, en dezelfde servers komen er geen tweede keer in.
        string csv = Path.Combine(outDir, "servers-test.csv");
        File.WriteAllText(csv, "Name;Host;Folder;Username\r\nDC;srv-dc01;;\r\nA;srv-a;Contoso;CONTOSO\\jan\r\nB;srv-b;Contoso;\r\nFout;srv b;;\r\n");
        RebuildTree(null, new EmptySlot(_root, 5));
        Expect(All<Button>((DependencyObject)_detailHost.Content).Any(b => System.Windows.Automation.AutomationProperties.GetName(b) == "RDP uit CSV…"), "CSV staat bij de keuzes voor een lege plek");
        PreviewRenderer.SaveWindow(this, Shot("editor-rdp-lege-plek"));
        var w = new RdpCsvWindow(App.AllItems(_root), Slots) { Owner = this };
        PreviewRenderer.ShowOffscreen(w);
        PreviewRenderer.SaveWindow(w, Shot("rdp-csv-leeg"));
        w.Show(csv);
        PreviewRenderer.SaveWindow(w, Shot("rdp-csv"));
        Expect(w.Add.IsEnabled, "toevoegen moet kunnen");
        w.Add.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        before = Json();
        AddServers(w.Folder!, _root, 5);
        Expect(_root[5].Items is { Count: 1 } added && added[0].Label == "Contoso" && added[0].Items!.Count == 2 && added[0].Items![0].Rdp == null, "map met de nieuwe servers op de gekozen plek");
        PreviewRenderer.SaveWindow(this, Shot("editor-rdp-csv"));
        Undo();
        Expect(Json() == before, "import in één stap ongedaan maken");
        Redo();
        var again = new RdpCsvWindow(App.AllItems(_root), Slots) { Owner = this };
        PreviewRenderer.ShowOffscreen(again);
        again.Show(csv);
        Expect(!again.Add.IsEnabled, "alles staat er al in");
        again.Close();
        File.Delete(csv);
        PreviewRenderer.Pump(3000); // tot de melding weg is
        Load(_app.Commands);
    }

    /// <summary>Alleen voor --selftest-language (testmap): een volle ring, een plek erbij en daarop een standaardtekst.</summary>
    internal void TestGrow()
    {
        for (int i = 0; i < Slots; i++) if (Ring.IsFree(_root, i)) Ring.Put(_root, i, new CommandItem { Label = "x" + i, Command = "echo x" });
        RebuildTree(_root[0]);
        Grow(_root);
        var text = NewText();
        text.Rich = new() { new() { Runs = new() { new() { Text = "Beste {vraag:Naam}," , Bold = true } } }, new() { List = RichList.Bullet, Runs = new() { new() { Text = "punt" } } } };
        text.Command = RichText.Plain(text.Rich);
        AddItem(text);
    }
    internal bool TestSave() => Save() && !_dirty;

    /// <summary>Alleen voor de --render ontwikkelmodus: standaardteksten en de knop om een plek toe te voegen.</summary>
    internal void TestText(string outDir)
    {
        void Expect(bool ok, string what) { if (!ok) throw new InvalidOperationException("Tekst: " + what); }
        string Shot(string n) => Path.Combine(outDir, n + ".png");
        void Press(Button b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        // Plek toevoegen
        Load(Enumerable.Range(0, Slots).Select(i => new CommandItem { Label = "knop " + (i + 1), Command = "echo " + i }));
        int start = Slots;
        Expect(_grow.Visibility == Visibility.Visible && _growPreview.Visibility == Visibility.Visible, "volle ring: ＋ in beeld");
        PreviewRenderer.SaveWindow(this, Shot("editor-vol"));
        Press(_grow);
        Expect(Slots == start + 1 && _emptySlot?.Index == start && _dirty && _preview.Items.Count == start + 1 && _grow.Visibility == Visibility.Collapsed, "＋ geeft een lege plek en kiest die");
        PreviewRenderer.SaveWindow(this, Shot("editor-plek-erbij"));
        AddItem(NewCommand());
        Expect(_root.Count == start + 1 && _grow.Visibility == Visibility.Visible, "nieuwe plek vullen");
        Undo(); Undo();
        Expect(Slots == start && !_dirty && _root.Count == start, "Ongedaan maken haalt de plek weer weg");
        Redo();
        Expect(Slots == start + 1 && _dirty, "Opnieuw geeft de plek terug");
        for (int i = 0; i < 20; i++) { if (Ring.FirstFree(_root, Slots) is >= 0 and var free) Ring.Put(_root, free, new CommandItem { Label = "v", Command = "echo" }); Grow(_root); }
        Expect(Slots == AppSettings.MaxSlots && _app.Settings.SlotCount == start, "niet verder dan het maximum, en niets in de instellingen voor Opslaan");
        while (Ring.FirstFree(_root, Slots) is >= 0 and var free) Ring.Put(_root, free, new CommandItem { Label = "v", Command = "echo" });
        RebuildTree(_root[0]);
        Expect(_grow.Visibility == Visibility.Collapsed && _growPreview.Visibility == Visibility.Collapsed, "op het maximum geen ＋");
        PreviewRenderer.SaveWindow(this, Shot("editor-16-vol"));
        Slots = start;
        Load(new[] { new CommandItem { Label = "map", Items = Enumerable.Range(0, start).Select(i => new CommandItem { Label = "m" + i, Command = "echo" }).ToList() } });
        PreviewRenderer.SaveWindow(this, Shot("editor-volle-map"));
        Grow(_root[0].Items!);
        Expect(ReferenceEquals(_emptySlot?.Ring, _root[0].Items) && _emptySlot!.Index == start, "plek erbij in een map");
        Slots = start;

        // Standaardtekst
        Load(new[] { new CommandItem { Label = "a", Command = "echo a" } });
        AddItem(NewText());
        Expect(Problem(_selected!) == "nog geen tekst ingevuld", "lege tekst melden");
        PreviewRenderer.SaveWindow(this, Shot("editor-tekst-leeg"));
        var box = _richBox!;
        box.Selection.Text = "Beste ";
        box.CaretPosition = box.Document.ContentEnd;
        RichText.InsertField(box);
        Expect(box.Selection.Text == "Naam", "naam van het invulveld geselecteerd, niet: " + box.Selection.Text);
        Expect(_selected!.Command == "Beste {vraag:Naam}" && _selected.Rich == null, "zonder opmaak alleen tekst: " + _selected.Command);
        EditingCommands.ToggleBold.Execute(null, box);
        Expect(_selected.Rich?[0].Runs!.Single(r => r.Bold).Text == "Naam", "vet");
        Undo();
        Expect(_selected!.Rich == null && _selected.Command == "Beste {vraag:Naam}", "vet ongedaan maken");
        box = _richBox!;
        box.CaretPosition = box.Document.ContentEnd;
        RichText.Insert(box, new() { new() { Runs = new() { new() { Text = " en " }, new() { Text = "vet", Bold = true } } }, new() { List = RichList.Bullet, Runs = new() { new() { Text = "punt 1" } } }, new() { List = RichList.Bullet, Runs = new() { new() { Text = "punt 2" } } } });
        Expect(_selected.Command!.StartsWith("Beste {vraag:Naam} en vet\n- punt 1\n- punt 2"), "opgemaakte tekst plakken: " + _selected.Command);
        box.CaretPosition = box.Document.ContentStart;
        EditingCommands.ToggleNumbering.Execute(null, box);
        Expect(_selected.Rich![0].List == RichList.Number, "genummerde lijst");
        Undo();
        box = _richBox!;
        box.SelectAll();
        EditingCommands.AlignCenter.Execute(null, box);
        Expect(box.Selection.GetPropertyValue(System.Windows.Documents.Block.TextAlignmentProperty) is not TextAlignment.Center, "uitlijnen bestaat niet: " + box.Selection.GetPropertyValue(System.Windows.Documents.Block.TextAlignmentProperty));
        _selected!.Rich = new()
        {
            new() { Runs = new() { new() { Text = "Beste {vraag:Naam}," } } }, new(),
            new() { Runs = new() { new() { Text = "Je melding is " }, new() { Text = "opgelost", Bold = true }, new() { Text = ". Wil je nog " }, new() { Text = "even", Italic = true }, new() { Text = " het volgende doen?" } } },
            new() { List = RichList.Number, Runs = new() { new() { Text = "Start je pc opnieuw op." } } }, new() { List = RichList.Number, Runs = new() { new() { Text = "Controleer of je kunt inloggen." } } }, new(),
            new() { Runs = new() { new() { Text = "Met vriendelijke groet," } } }, new() { Runs = new() { new() { Text = "Servicedesk", Underline = true } } },
        };
        _selected.Command = RichText.Plain(_selected.Rich);
        _nameBox!.Text = "Melding opgelost";
        Changed(_selected);
        ShowDetail();
        PreviewRenderer.SaveWindow(this, Shot("editor-tekst"));
        Ui.SetTheme(UiTheme.Dark);
        PreviewRenderer.SaveWindow(this, Shot("editor-tekst-donker"));
        Ui.SetTheme(UiTheme.Light);
        _detailTab = 1; ShowDetail();
        PreviewRenderer.SaveWindow(this, Shot("editor-tekst-uitvoeren"));
        _selected.Method = PasteMethod.Keyboard; ShowDetail();
        PreviewRenderer.SaveWindow(this, Shot("editor-tekst-typen"));
        _detailTab = 0;
        Load(_app.Commands);
    }

    /// <summary>commands.json is buiten de editor gewijzigd.</summary>
    public void OnExternalChange()
    {
        if (!_dirty) Load(_app.Commands);
    }

    void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control) { Save(); e.Handled = true; }
        else if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control) { Undo(); e.Handled = true; }
        else if (e.Key == Key.Y && Keyboard.Modifiers == ModifierKeys.Control ||
                 e.Key == Key.Z && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)) { Redo(); e.Handled = true; }
        else if (e.Key == Key.Delete && _tree.IsKeyboardFocusWithin) { Delete(); e.Handled = true; }
    }

    void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!_dirty) return;
        var r = Dialog.AskSave(this, L.T("je commands"));
        if (r == MessageBoxResult.Cancel || (r == MessageBoxResult.Yes && !Save())) e.Cancel = true;
    }

    void Full(List<CommandItem> ring) =>
        Dialog.Message(this, DialogKind.Info, L.T("Geen plek meer vrij"), L.F($"'{RingName(ring)}' is vol ({Ring.Count(ring)}/{Slots} knoppen).") +
            (CanGrow(ring) ? L.T(" Klik op ＋ Plek toevoegen, of zet knoppen in een map.") : L.T(" Meer plekken kan niet: zet knoppen in een map.")));
}
