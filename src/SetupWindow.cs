using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CommandWiel;

internal enum SetupMode { Install, Update, NewerInstalled, Uninstall }

/// <summary>Installeren, bijwerken en verwijderen, in dezelfde stijl (licht/donker) als de andere vensters.</summary>
internal sealed class SetupWindow : Window
{
    readonly SetupMode _mode;
    readonly App _app;
    readonly Version? _installed;
    readonly StackPanel _body = new();
    readonly DockPanel _footer = new() { LastChildFill = false, Margin = new Thickness(24, 4, 24, 20) };
    readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.Muted };
    bool _continueRunning;
    public bool Uninstalled { get; private set; }
    CheckBox? _startMenu, _desktop, _autostart, _keepSettings;

    static bool OthersRunning => Setup.OtherInstances().Count > 0;

    public SetupWindow(SetupMode mode, App app, Version? installed = null, bool startNow = false)
    {
        _mode = mode;
        _app = app;
        _installed = installed;

        Ui.StyleWindow(this);
        Title = mode switch
        {
            SetupMode.Install => L.T("Roos Works Command Wheel installeren"),
            SetupMode.Update => L.T("Roos Works Command Wheel bijwerken"),
            SetupMode.Uninstall => L.T("Roos Works Command Wheel verwijderen"),
            _ => "Roos Works Command Wheel",
        };
        Width = 600;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = mode != SetupMode.Uninstall;

        var root = new DockPanel();
        DockPanel.SetDock(_footer, Dock.Bottom);
        root.Children.Add(_footer);
        _body.Margin = new Thickness(24, 20, 24, 8);
        root.Children.Add(_body);
        Content = root;

        Build();
        Loaded += (_, _) =>
        {
            Topmost = false;
            Activate();
            if (startNow && mode == SetupMode.Update) _ = RunInstallAsync(update: true);
        };
    }

    /// <summary>Toont het venster. Geeft true terug als dit exemplaar daarna gewoon moet doorstarten.</summary>
    public bool ShowSetup()
    {
        ShowDialog();
        return _continueRunning;
    }

    // ---- Opbouw ------------------------------------------------------------------------

    void Header(string title, string subtitle)
    {
        var g = new Grid { Margin = new Thickness(0, 0, 0, 16) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        var img = new Image { Width = 56, Height = 56, Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
        try { img.Source = AppIcon.Large(); } catch { }
        g.Children.Add(img);
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(new TextBlock { Text = title, FontFamily = Look.Heading, FontSize = 21, FontWeight = FontWeights.SemiBold });
        sp.Children.Add(new TextBlock { Text = subtitle, Foreground = Ui.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
        Grid.SetColumn(sp, 1);
        g.Children.Add(sp);
        _body.Children.Add(g);
    }

    static UIElement Bullet(string icon, string text)
    {
        var g = new Grid { Margin = new Thickness(0, 4, 0, 4) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.Children.Add(new TextBlock { Text = icon, FontFamily = Ui.IconFont, Foreground = Ui.Accent, VerticalAlignment = VerticalAlignment.Top });
        var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        Grid.SetColumn(t, 1);
        g.Children.Add(t);
        return g;
    }

    Button AddButton(string text, string style, Dock dock, Action onClick)
    {
        var b = Ui.Btn(text, style);
        b.MinWidth = 110;
        b.Margin = dock == Dock.Right ? new Thickness(8, 0, 0, 0) : new Thickness(0, 0, 8, 0);
        b.Click += (_, _) => onClick();
        DockPanel.SetDock(b, dock);
        _footer.Children.Add(b);
        return b;
    }

    void Build()
    {
        string mine = Setup.CurrentVersionText;
        bool running = OthersRunning;

        switch (_mode)
        {
            case SetupMode.Install:
            {
                Header(L.T("Roos Works Command Wheel installeren"), L.F($"Versie {mine} · alleen voor jouw account, zonder administratorrechten"));
                var card = new StackPanel();
                card.Children.Add(Ui.CardTitle(L.T("Installatie")));
                card.Children.Add(Ui.Row(L.T("Map"), new TextBlock
                {
                    Text = Setup.InstallDir, FontFamily = Ui.Mono, FontSize = 12, Foreground = Ui.Muted,
                    TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 7, 0, 0),
                }, labelWidth: 110));
                _startMenu = new CheckBox { Content = L.T("Snelkoppeling in het Startmenu"), IsChecked = true };
                _desktop = new CheckBox { Content = L.T("Snelkoppeling op het bureaublad"), IsChecked = false };
                _autostart = new CheckBox { Content = L.T("Starten bij aanmelden in Windows"), IsChecked = true };
                var opts = new StackPanel();
                opts.Children.Add(_startMenu);
                opts.Children.Add(_desktop);
                opts.Children.Add(_autostart);
                card.Children.Add(Ui.Row(L.T("Opties"), opts, labelWidth: 110));
                card.Children.Add(Ui.Help(L.T("Roos Works Command Wheel wordt bij Windows geregistreerd: verwijderen kan via Instellingen › Apps › Geïnstalleerde apps.")));
                _body.Children.Add(Ui.Card(card, new Thickness(0)));

                AddButton(L.T("Annuleren"), "Ghost", Dock.Left, Close);
                AddButton(L.T("Installeren"), "Primary", Dock.Right, () => _ = RunInstallAsync(update: false));
                AddButton(L.T("Alleen nu uitvoeren"), "", Dock.Right, RunOnce);
                break;
            }
            case SetupMode.Update:
            {
                Header(L.T("Update beschikbaar"), L.F($"Geïnstalleerd: versie {_installed?.ToString(3)}  →  nieuw: versie {mine}"));
                var card = new StackPanel();
                card.Children.Add(Ui.CardTitle(L.T("Wat er gebeurt")));
                if (running) card.Children.Add(Bullet("⏹", L.T("De huidige versie draait nu en wordt automatisch afgesloten.")));
                card.Children.Add(Bullet("📦", L.T("De geïnstalleerde versie wordt vervangen door versie ") + mine + "."));
                card.Children.Add(Bullet("💾", L.T("Je instellingen en commands blijven bewaard.")));
                card.Children.Add(Bullet("▶", L.T("Daarna start de nieuwe versie vanzelf.")));
                _body.Children.Add(Ui.Card(card, new Thickness(0)));

                AddButton(L.T("Annuleren"), "Ghost", Dock.Left, Close);
                AddButton(L.T("Bijwerken"), "Primary", Dock.Right, () => _ = RunInstallAsync(update: true));
                AddButton(L.T("Alleen nu uitvoeren"), "", Dock.Right, RunOnce);
                break;
            }
            case SetupMode.NewerInstalled:
            {
                Header(L.T("Er is een nieuwere versie geïnstalleerd"),
                    L.F($"Geïnstalleerd: versie {_installed?.ToString(3)} · deze: versie {mine}"));
                var card = new StackPanel();
                card.Children.Add(Bullet("ℹ", L.T("Je start een oudere versie dan de geïnstalleerde. Meestal wil je de geïnstalleerde versie gebruiken.")));
                _body.Children.Add(Ui.Card(card, new Thickness(0)));

                AddButton(L.T("Annuleren"), "Ghost", Dock.Left, Close);
                AddButton(L.T("Geïnstalleerde starten"), "Primary", Dock.Right, () =>
                {
                    if (!running) Setup.LaunchInstalled();
                    Close();
                });
                AddButton(L.T("Toch deze uitvoeren"), "", Dock.Right, RunOnce);
                break;
            }
            case SetupMode.Uninstall:
            {
                Header(L.T("Roos Works Command Wheel verwijderen"), L.F($"Versie {Setup.InstalledVersion?.ToString(3) ?? mine}"));
                var card = new StackPanel();
                card.Children.Add(Ui.CardTitle(L.T("Verwijderen", "programma")));
                if (running) card.Children.Add(Bullet("⏹", L.T("Roos Works Command Wheel draait nu en wordt automatisch afgesloten.")));
                card.Children.Add(Bullet("🧹", L.T("Programma, snelkoppelingen, autostart en de registratie bij Windows worden verwijderd.")));
                _keepSettings = new CheckBox
                {
                    Content = L.T("Instellingen en commands bewaren (voor een latere herinstallatie)"), IsChecked = true,
                    Margin = new Thickness(0, 10, 0, 0),
                };
                card.Children.Add(_keepSettings);
                card.Children.Add(Ui.Help(L.T("Ze staan in ") + ConfigStore.Dir));
                _body.Children.Add(Ui.Card(card, new Thickness(0)));

                AddButton(L.T("Annuleren"), "", Dock.Right, Close);
                AddButton(L.T("Verwijderen", "programma"), "Danger", Dock.Right, () => _ = RunUninstallAsync());
                break;
            }
        }

        DockPanel.SetDock(_status, Dock.Left);
        _footer.Children.Add(_status);
    }

    void SetBusy(string text)
    {
        _status.Text = text;
        foreach (var b in _footer.Children.OfType<Button>()) b.IsEnabled = false;
    }

    void ShowDone(string icon, string title, string text)
    {
        _body.Children.Clear();
        _footer.Children.Clear();
        Header(icon + "  " + title, text);
        AddButton(L.T("Sluiten"), "Primary", Dock.Right, Close);
    }

    // ---- Acties ----------------------------------------------------------------------------

    void RunOnce()
    {
        // Een ander exemplaar zou de sneltoets bezet houden: dat sluiten we eerst.
        if (OthersRunning)
        {
            var err = Setup.CloseOtherInstances();
            if (err != null) { Dialog.Message(this, DialogKind.Warning, L.T("Afsluiten is niet gelukt"), err); return; }
        }
        _continueRunning = true;
        Close();
    }

    async Task RunInstallAsync(bool update)
    {
        bool startMenu = _startMenu?.IsChecked == true;
        bool desktop = _desktop?.IsChecked == true;
        bool? autostart = _autostart?.IsChecked;

        SetBusy(OthersRunning ? L.T("Roos Works Command Wheel afsluiten…") : update ? L.T("Bijwerken…") : L.T("Installeren…"));
        try
        {
            string? err = await Task.Run(Setup.CloseOtherInstances);
            if (err != null)
            {
                Dialog.Message(this, DialogKind.Warning, L.T("Afsluiten is niet gelukt"), err);
                _status.Text = "";
                foreach (var b in _footer.Children.OfType<Button>()) b.IsEnabled = true;
                return;
            }
            _status.Text = update ? L.T("Bijwerken…") : L.T("Installeren…");
            await Task.Run(() => Setup.Install(startMenu, desktop));

            if (autostart != null)
            {
                var s = _app.Settings.Clone();
                s.StartWithWindows = autostart.Value;
                ConfigStore.SaveSettings(s);
                StartupHelper.SetFor(Setup.InstalledExe, autostart.Value);
            }
            else if (_app.Settings.StartWithWindows)
            {
                StartupHelper.SetFor(Setup.InstalledExe, true);
            }

            Setup.LaunchInstalled((update ? "--updated" : "--installed") + " --restart");
            _continueRunning = false;
            Close();
        }
        catch (Exception ex)
        {
            Dialog.Message(this, DialogKind.Error, update ? L.T("Bijwerken is mislukt") : L.T("Installeren is mislukt"), ex.Message);
            _status.Text = "";
            foreach (var b in _footer.Children.OfType<Button>()) b.IsEnabled = true;
        }
    }

    async Task RunUninstallAsync()
    {
        bool keep = _keepSettings?.IsChecked == true;
        SetBusy(L.T("Verwijderen…"));
        string? err = await Task.Run(Setup.CloseOtherInstances);
        if (err != null)
        {
            Dialog.Message(this, DialogKind.Warning, L.T("Afsluiten is niet gelukt"), err);
            _status.Text = "";
            foreach (var b in _footer.Children.OfType<Button>()) b.IsEnabled = true;
            return;
        }
        await Task.Run(() => Setup.Uninstall(keep));
        Uninstalled = true;
        ShowDone("✓", L.T("Roos Works Command Wheel is verwijderd"),
            keep ? L.T("Je instellingen en commands zijn bewaard en worden gebruikt als je Roos Works Command Wheel opnieuw installeert.")
                 : L.T("Ook je instellingen en commands zijn verwijderd."));
    }
}
