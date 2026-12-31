using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CommandWiel;

/// <summary>
/// Ontwikkelhulp: "Roos Works Command Wheel.exe --render &lt;map&gt;" schrijft per stijl een PNG van het wiel,
/// handig om stijlen te controleren zonder de sneltoets te gebruiken.
/// </summary>
internal static class PreviewRenderer
{
    public static int RenderAll(string outDir)
    {
        Directory.CreateDirectory(outDir);
        var items = DefaultCommands.Create();
        foreach (var theme in Themes.All)
        {
            var s = new AppSettings { Theme = theme.Name, FontFamily = theme.PreferredFont ?? "Segoe UI" };
            Render(s, theme, items, 1, Path.Combine(outDir, $"wiel-{theme.Name}.png"));
        }
        foreach (var c in NeonColors.All)
        {
            var s = new AppSettings { Theme = Themes.NeonName, NeonColor = c.Name };
            Render(s, Themes.Get(s), items, 1, Path.Combine(outDir, $"neon-{c.Name}.png"));
        }
        // Iconen in het midden, ook bij een klein wiel en een groot lettertype
        Render(new AppSettings(), Themes.Get("Modern"), items, -1, Path.Combine(outDir, "iconen-tandwiel.png"), CenterIcon.Settings);
        Render(new AppSettings(), Themes.Get("Modern"), items, -1, Path.Combine(outDir, "iconen-moersleutel.png"), CenterIcon.Editor);
        Render(new AppSettings { WheelSize = 300, SlotCount = 4 }, Themes.Get("Modern"), items, 0, Path.Combine(outDir, "iconen-klein.png"));
        Render(new AppSettings { WheelSize = 300, SlotCount = 4, FontSize = 24 }, Themes.Get("Modern"), items, 0, Path.Combine(outDir, "iconen-grote-letters.png"));
        // Submenu met command-voorbeeld in het midden
        var sub = new AppSettings();
        Render(sub, Themes.Get("Modern"), items[1].Items!, 2, Path.Combine(outDir, "wiel-submenu.png"));
        // 12 en 16 knoppen: wiel wordt automatisch groter, lege plekken zichtbaar
        Render(new AppSettings { SlotCount = 12 }, Themes.Get("Modern"), items, items.Count - 1, Path.Combine(outDir, "wiel-12-knoppen.png"));
        Render(new AppSettings { SlotCount = 16, Theme = "Klassiek" }, Themes.Get("Klassiek"), items, 3, Path.Combine(outDir, "wiel-16-knoppen.png"));
        // De rechte zijden van de huisstijl volgen het aantal plekken
        foreach (int slots in new[] { 4, 8, 16 })
            Render(new AppSettings { SlotCount = slots, Theme = "Roos Works" }, Themes.Get("Roos Works"), items, 1, Path.Combine(outDir, $"huisstijl-{slots}-knoppen.png"));

        // Vensters
        // Voorbeeldwaarden voor de nieuwe opties
        items[1].Items![2].Hotkey = "Ctrl+Alt+P";
        items[1].Items![2].Method = PasteMethod.Keyboard;
        items[1].Items![2].Speed = TypingSpeed.Slow;
        Render(new AppSettings(), Themes.Get("Modern"), items, 8, Path.Combine(outDir, "wiel-klembord-typen.png"));
        var app = new App();
        app.InitForPreview(new AppSettings { SlotCount = 10, UiTheme = UiTheme.Light }, items);
        foreach (var (theme, name) in new[] { (UiTheme.Dark, "donker"), (UiTheme.Light, "licht") })
        {
            Ui.SetTheme(theme);
            RenderTrayMenu(app, Path.Combine(outDir, $"systeemvak-menu-{name}.png"));
        }
        var editor = new CommandEditorWindow(app);
        ShowOffscreen(editor);
        editor.TestPlacement(outDir);
        editor.TestTabsAndBackup(outDir);
        editor.TestUndo(outDir);
        editor.TestOpeners(outDir);
        editor.TestRdp(outDir);
        editor.TestText(outDir);
        editor.SelectForPreview(1, 2);
        SaveWindow(editor, Path.Combine(outDir, "venster-editor.png"));
        editor.SelectForPreview(1, -1);
        SaveWindow(editor, Path.Combine(outDir, "venster-editor-map.png"));
        editor.SelectForPreview(8, -1);
        SaveWindow(editor, Path.Combine(outDir, "venster-editor-klembord-typen.png"));
        editor.SelectForPreview(1, 2);
        // Klein laptopscherm (1920 x 1080 op 200%)
        var tiny = new CommandEditorWindow(app) { MinWidth = 0, MinHeight = 0, Width = 960, Height = 516 };
        ShowOffscreen(tiny);
        SaveWindow(tiny, Path.Combine(outDir, "editor-klein-scherm.png"));
        tiny.Close();
        if (new AppSettings().UiTheme != UiTheme.System) throw new InvalidOperationException("Nieuwe installaties moeten het thema van Windows volgen");
        var settings = new SettingsWindow(app);
        ShowOffscreen(settings);
        SaveWindow(settings, Path.Combine(outDir, "venster-instellingen.png"));
        settings.TestTabs(outDir);
        TestSettingsFit(outDir, app.Commands);
        settings.TestRightClick(outDir);
        settings.TestLastUsed(outDir);
        settings.TestStylePreview(outDir);
        Ui.ShowToast((System.Windows.Controls.Grid)settings.Content, "Instellingen opgeslagen");
        Pump(1000);
        SaveWindow(settings, Path.Combine(outDir, "melding-zichtbaar.png"));
        Pump(2500);
        SaveWindow(settings, Path.Combine(outDir, "melding-weg.png"));
        var ask1 = new FillInWindow(new CommandItem { Label = "Poorttest", Command = "Test-NetConnection {vraag:Computernaam} -Port {vraag:Poort=443}" });
        ShowOffscreen(ask1);
        if (ask1.Boxes.Count != 2 || ask1.Boxes[1].Box.Text != "443" || ask1.Ok.IsEnabled) throw new InvalidOperationException("Leeg invulveld mag niet door");
        SaveWindow(ask1, Path.Combine(outDir, "invulvelden-leeg.png"));
        ask1.Boxes[0].Box.Text = "srv-dc01";
        if (!ask1.Ok.IsEnabled) throw new InvalidOperationException("Ingevuld moet door kunnen");
        SaveWindow(ask1, Path.Combine(outDir, "invulvelden.png"));
        ((System.Windows.Automation.Provider.IInvokeProvider)new System.Windows.Automation.Peers.ButtonAutomationPeer(ask1.Ok)).Invoke();
        Pump(50);
        if (ask1.Result != "Test-NetConnection srv-dc01 -Port 443") throw new InvalidOperationException("Verkeerd ingevuld: " + ask1.Result);
        var ask2 = new FillInWindow(new CommandItem { Label = "Extern bureaublad", Command = @"%windir%\system32\mstsc.exe", Arguments = "/v:{vraag:Server}", Action = CommandItem.ProgramAction });
        ShowOffscreen(ask2);
        ask2.Boxes[0].Box.Text = "srv-dc01";
        SaveWindow(ask2, Path.Combine(outDir, "invulvelden-programma.png"));
        ask2.Close();
        var text = new CommandItem { Label = "Antwoord", Icon = CommandItem.TextIcon, Action = CommandItem.TextAction, Command = "Beste {vraag:Naam},\n\nJe melding is opgelost.\n\nMet vriendelijke groet" };
        var ask3 = new FillInWindow(text);
        ShowOffscreen(ask3);
        ask3.Boxes[0].Box.Text = "Jan";
        SaveWindow(ask3, Path.Combine(outDir, "invulvelden-tekst.png"));
        ask3.Close();
        Render(new AppSettings(), Themes.Get("Modern"), new[] { text }, 0, Path.Combine(outDir, "wiel-standaardtekst.png"));
        var install = new SetupWindow(SetupMode.Install, app);
        ShowOffscreen(install);
        SaveWindow(install, Path.Combine(outDir, "setup-installeren.png"));
        var update = new SetupWindow(SetupMode.Update, app, new Version(1, 2, 0));
        ShowOffscreen(update);
        SaveWindow(update, Path.Combine(outDir, "setup-bijwerken.png"));
        var newVersion = new UpdateWindow(app, new UpdateInfo(new Version(1, 10, 0), "x.exe", "", new[] { "Voorbeeld van een nieuwe functie", "Voorbeeld van een opgeloste fout met een wat langere omschrijving, zodat de regel afbreekt" }), automatic: true);
        ShowOffscreen(newVersion);
        SaveWindow(newVersion, Path.Combine(outDir, "update-melding.png"));
        var license = new LicenseWindow { WindowStartupLocation = WindowStartupLocation.Manual };
        ShowOffscreen(license);
        if (!LicenseWindow.LicenseText.Contains("15. Disclaimer of Warranty") || !LicenseWindow.LicenseText.Contains("END OF TERMS AND CONDITIONS")) throw new InvalidOperationException("Licentietekst onvolledig");
        SaveWindow(license, Path.Combine(outDir, "licentie.png"));
        foreach (bool changed in new[] { false, true })
        {
            var ask = new LicenseWindow(ask: true, changed) { WindowStartupLocation = WindowStartupLocation.Manual };
            ShowOffscreen(ask);
            SaveWindow(ask, Path.Combine(outDir, changed ? "licentie-gewijzigd.png" : "licentie-akkoord.png"));
        }
        var again = new LicenseWindow(ask: true, again: true) { WindowStartupLocation = WindowStartupLocation.Manual };
        ShowOffscreen(again);
        SaveWindow(again, Path.Combine(outDir, "licentie-opnieuw.png"));
        foreach (var (name, make) in ReportingWindows())
        {
            var w = make();
            ShowOffscreen(w);
            SaveWindow(w, Path.Combine(outDir, name + ".png"));
            Ui.SetTheme(UiTheme.Dark);
            SaveWindow(w, Path.Combine(outDir, name + "-donker.png"));
            Ui.SetTheme(UiTheme.Light);
            w.Close();
        }
        var guide = new GuideWindow(app.Settings);
        ShowOffscreen(guide);
        guide.TestPages(outDir, "");
        var news = new ChangelogWindow();
        ShowOffscreen(news);
        SaveWindow(news, Path.Combine(outDir, "whats-new.png"));
        var releases = ChangelogWindow.Releases();
        if (releases.Count < 1 || !ChangelogWindow.IsCurrent(releases[0]) || releases.Any(r => r.Lines.Count == 0))
            throw new InvalidOperationException("De changelog begint niet met deze versie of is onvolledig");
        var about = new AboutWindow(app);
        ShowOffscreen(about);
        SaveWindow(about, Path.Combine(outDir, "about.png"));
        string state = Path.Combine(outDir, "license-test.json"), terms = LicenseWindow.LicenseText;
        void Expect(bool ok, string what) { if (!ok) throw new InvalidOperationException(what); }
        Expect(!LicenseAcceptance.IsAccepted(LicenseAcceptance.Load(state), terms), "Eerste keer moet om akkoord gevraagd worden");
        File.WriteAllText(state, $"{{\"sha256\":\"{LicenseAcceptance.Hash(terms)}\",\"round\":{LicenseAcceptance.Round}}}");
        Expect(!LicenseAcceptance.IsAccepted(LicenseAcceptance.Load(state), terms), "Akkoord van voor 1.22 zonder uitleg over berichten: opnieuw vragen");
        LicenseAcceptance.Save(terms, state);
        Expect(LicenseAcceptance.IsAccepted(LicenseAcceptance.Load(state), terms), "Na akkoord niet opnieuw vragen");
        Expect(LicenseAcceptance.IsAccepted(LicenseAcceptance.Load(state), terms.Replace("\n", "\r\n")), "Andere regeleinden zijn geen wijziging");
        Expect(!LicenseAcceptance.IsAccepted(LicenseAcceptance.Load(state), terms + " Extra."), "Gewijzigde voorwaarden: opnieuw vragen");
        File.WriteAllText(state, $"{{\"sha256\":\"{LicenseAcceptance.Hash(terms)}\"}}");
        Expect(!LicenseAcceptance.IsAccepted(LicenseAcceptance.Load(state), terms), "Akkoord van voor 1.14.2: opnieuw vragen");
        File.WriteAllText(state, "kapot");
        Expect(!LicenseAcceptance.IsAccepted(LicenseAcceptance.Load(state), terms), "Onleesbaar bestand: opnieuw vragen");
        var uninstall = new SetupWindow(SetupMode.Uninstall, app);
        ShowOffscreen(uninstall);
        SaveWindow(uninstall, Path.Combine(outDir, "setup-verwijderen.png"));

        RenderStart(app, outDir);

        // Meldingen: sluiten met wijzigingen, en van elke soort een voorbeeld
        var closing = new SettingsWindow(app);
        ShowOffscreen(closing);
        closing.TestCloseUnsaved(outDir);
        string shot = "";
        Dialog.TestHook = d => { SaveWindow(d, Path.Combine(outDir, shot)); d.Close(); };
        shot = "melding-verwijderen.png";
        Expect(!Dialog.Confirm(editor, "Map verwijderen?", "De map 'Netwerk' bevat 8 onderdelen. Die worden ook verwijderd.", "Verwijderen", danger: true), "Kruisje mag nooit bevestigen");
        shot = "melding-info.png";
        Dialog.Message(editor, DialogKind.Info, "Geen plek meer vrij", "'Hoofdring' is vol (10/10 knoppen). Maak een map aan om meer commands kwijt te kunnen, of verhoog het aantal knoppen per ring in de instellingen.");
        shot = "melding-riskant.png";
        Expect(!app.AskConfirm(new CommandItem { Label = "Server herstarten", Command = "Restart-Computer -Force", Enter = true, Confirm = true, Target = TargetMode.ClickToChoose }, false), "Kruisje mag een riskant command nooit uitvoeren");
        shot = "melding-riskant-programma.png";
        Expect(!app.AskConfirm(new CommandItem { Label = "Extern bureaublad", Command = @"%windir%\system32\mstsc.exe", Arguments = "/v:srv-dc01", Action = CommandItem.ProgramAction, Confirm = true }, true), "Kruisje mag een riskant programma nooit starten");
        shot = "melding-riskant-website.png";
        Expect(!app.AskConfirm(new CommandItem { Label = "Portal", Command = "https://portal.azure.com", Action = CommandItem.WebsiteAction, Browser = "Microsoft Edge", Private = true, Confirm = true }, false), "Kruisje mag een website nooit openen");
        shot = "melding-riskant-tekst.png";
        Expect(!app.AskConfirm(new CommandItem { Label = "Antwoord", Command = "Beste Jan,\n\nJe melding is opgelost.", Action = CommandItem.TextAction, Confirm = true }, false), "Kruisje mag een tekst nooit plakken");
        shot = "melding-importeren.png";
        Dialog.Confirm(editor, "Set importeren?", "Je huidige set wordt vervangen door 'set.json' (12 onderdelen).\n\nJe huidige set blijft in gebruik tot je op Opslaan klikt." +
            CommandEditorWindow.ProgramsIn(new() { new CommandItem { Label = "Extern bureaublad", Command = @"%windir%\system32\mstsc.exe", Arguments = "/v:{vraag:Server}", Action = CommandItem.ProgramAction }, new CommandItem { Label = "Services", Command = @"%windir%\system32\services.msc", Admin = true, Action = CommandItem.ProgramAction } }), "Vervangen");
        var backups = new BackupWindow(new() { new("", DateTime.Now, items), new("", DateTime.Now.AddDays(-1), items), new("", DateTime.Now.AddDays(-9), items.GetRange(0, 1)) });
        ShowOffscreen(backups);
        SaveWindow(backups, Path.Combine(outDir, "back-ups.png"));
        backups.Close();
        Ui.SetTheme(UiTheme.Dark);
        shot = "melding-fout-donker.png";
        Dialog.Message(editor, DialogKind.Error, "Bijwerken is niet gelukt", "De verbinding met de server is verbroken.");
        Dialog.TestHook = null;
        SaveWindow(editor, Path.Combine(outDir, "venster-editor-donker.png"));
        SaveWindow(settings, Path.Combine(outDir, "venster-instellingen-donker.png"));
        SaveWindow(about, Path.Combine(outDir, "about-donker.png"));
        guide.TestPages(outDir, "-donker");
        SaveWindow(news, Path.Combine(outDir, "whats-new-donker.png"));
        SaveWindow(install, Path.Combine(outDir, "setup-installeren-donker.png"));
        SaveWindow(uninstall, Path.Combine(outDir, "setup-verwijderen-donker.png"));
        RenderStart(app, outDir, "-donker");
        return 0;
    }

    /// <summary>Het menu van het systeemvak-icoon, zonder het te openen.</summary>
    static void RenderTrayMenu(App app, string path)
    {
        var menu = TrayIcon.BuildMenu(app);
        menu.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        menu.Arrange(new Rect(menu.DesiredSize));
        menu.UpdateLayout();
        SaveElement(menu, path);
    }

    /// <summary>De vraag bij de eerste start en dezelfde vraag vanuit de command-editor.</summary>
    static void RenderStart(App app, string outDir, string suffix = "")
    {
        foreach (bool reset in new[] { false, true })
        {
            var w = new StartWindow(app.Settings, reset);
            ShowOffscreen(w);
            if (reset) SaveWindow(w, Path.Combine(outDir, $"start-opnieuw{suffix}.png"));
            else w.TestPages(outDir, suffix);
            w.Close();
        }
    }

    static (string, Func<Window>)[] ReportingWindows() => new (string, Func<Window>)[]
    {
        ("licentie-gebruiksberichten", () => new LicenseWindow(ask: true, reporting: true) { WindowStartupLocation = WindowStartupLocation.Manual }),
        ("licentie-onderaan", () =>
        {
            var w = new LicenseWindow { WindowStartupLocation = WindowStartupLocation.Manual };
            w.Loaded += (_, _) => w.ScrollToEnd();
            return w;
        }),
        ("fout-melden", () => new BugReportWindow { WindowStartupLocation = WindowStartupLocation.Manual }),
    };

    /// <summary>"--render-language &lt;map&gt; &lt;taalcode&gt;": alle vensters in een andere taal, om te zien of de teksten passen.</summary>
    public static int RenderLanguage(string outDir, string code)
    {
        Directory.CreateDirectory(outDir);
        L.Set(code);
        if (L.Code != code) throw new ArgumentException("Onbekende taal: " + code);
        string Shot(string name) => Path.Combine(outDir, name + ".png");
        var app = new App();
        var items = DefaultCommands.Create();
        app.InitForPreview(new AppSettings { UiTheme = UiTheme.Light, Language = code }, items);
        Render(new AppSettings(), Themes.Get("Modern"), items, 1, Shot("wiel"));
        Render(new AppSettings(), Themes.Get("Modern"), items, 8, Shot("wiel-klembord"));

        RenderTrayMenu(app, Shot("systeemvak-menu"));

        var editor = new CommandEditorWindow(app);
        ShowOffscreen(editor);
        editor.RenderAll(outDir);
        var settings = new SettingsWindow(app);
        ShowOffscreen(settings);
        for (int i = 0; i < 6; i++) { settings.ShowTab(i); SaveWindow(settings, Shot($"instellingen-{i + 1}")); }
        settings.ShowTab(0);
        SaveElement(settings.TestOpenLanguages(), Shot("talen"));
        var guide = new GuideWindow(app.Settings);
        ShowOffscreen(guide);
        guide.TestPages(outDir, "");
        foreach (var (name, make) in new (string, Func<Window>)[]
        {
            ("setup-installeren", () => new SetupWindow(SetupMode.Install, app)), ("setup-bijwerken", () => new SetupWindow(SetupMode.Update, app, new Version(1, 2, 0))),
            ("setup-nieuwer", () => new SetupWindow(SetupMode.NewerInstalled, app, new Version(9, 0, 0))), ("setup-verwijderen", () => new SetupWindow(SetupMode.Uninstall, app)),
            ("update", () => new UpdateWindow(app, new UpdateInfo(new Version(1, 99, 0), "x.exe", "", new[] { "…" }), automatic: true)),
            ("licentie", () => new LicenseWindow(ask: true, again: true)), ("about", () => new AboutWindow(app)), ("changelog", () => new ChangelogWindow()),
            ("rdp-csv", () => TestCsvWindow(outDir)),
            ("invulvelden", () => new FillInWindow(new CommandItem { Label = "ping", Command = "ping {vraag:Server}" })),
            ("back-ups", () => new BackupWindow(new() { new("", DateTime.Now, items), new("", DateTime.Now.AddDays(-9), items.GetRange(0, 1)) })),
        }.Concat(ReportingWindows()))
        {
            var w = make();
            ShowOffscreen(w);
            SaveWindow(w, Shot(name));
            w.Close();
        }
        RenderStart(app, outDir);
        string shot = "";
        Dialog.TestHook = d => { SaveWindow(d, Shot(shot)); d.Close(); };
        shot = "vraag-opslaan"; Dialog.AskSave(editor, L.T("je commands"));
        shot = "vraag-riskant"; app.AskConfirm(new CommandItem { Label = "Server", Command = "Restart-Computer -Force", Enter = true, Confirm = true }, false);
        shot = "vraag-programma"; app.AskConfirm(new CommandItem { Label = "RDP", Command = @"%windir%\system32\mstsc.exe", Action = CommandItem.ProgramAction, Confirm = true }, true);
        shot = "vraag-rdp"; app.AskConfirm(new CommandItem { Label = "DC", Command = "srv-dc01", Action = CommandItem.RdpAction, Confirm = true }, false);
        shot = "vraag-tekst"; app.AskConfirm(new CommandItem { Label = "Abc", Command = "Abc", Enter = true, Action = CommandItem.TextAction, Confirm = true }, false);
        shot = "vraag-website"; app.AskConfirm(new CommandItem { Label = "Portal", Command = "https://portal.azure.com", Action = CommandItem.WebsiteAction, Private = true, Confirm = true }, false);
        Dialog.TestHook = null;
        return 0;
    }

    static Window TestCsvWindow(string outDir)
    {
        string csv = Path.Combine(outDir, "servers-test.csv");
        File.WriteAllText(csv, RdpCsv.Example() + "x;a b\r\n,a b\r\n");
        var w = new RdpCsvWindow(new[] { new CommandItem { Action = CommandItem.RdpAction, Command = "rds01.fabrikam.com" } }, 10);
        w.Show(csv);
        File.Delete(csv);
        return w;
    }

    /// <summary>
    /// "--render-guide src\guide": maakt de schermafbeeldingen voor de handleiding opnieuw. Daarna nog een keer bouwen, want ze zitten in de exe.
    /// </summary>
    public static int RenderGuide(string outDir)
    {
        Directory.CreateDirectory(outDir);
        var app = new App();
        // Nederlands zonder achtervoegsel.
        foreach (var (code, _, _) in L.Languages.Where(l => L.BaseOf(l.Code) == l.Code)) // een variant gebruikt de beelden van de taal zelf
        foreach (var theme in new[] { UiTheme.Light, UiTheme.Dark })
        {
            L.Set(code);
            app.InitForPreview(new AppSettings { UiTheme = theme }, DefaultCommands.Create());
            var editor = new CommandEditorWindow(app);
            ShowOffscreen(editor);
            editor.SelectForPreview(1, 2);
            var settings = new SettingsWindow(app);
            ShowOffscreen(settings);
            string suffix = (theme == UiTheme.Dark ? "-donker" : "-licht") + (code == "nl" ? "" : "-" + code) + ".png";
            SaveWindow(editor, Path.Combine(outDir, "indeling" + suffix), editor.TreeBounds(473));
            settings.ShowTab(4);
            SaveWindow(settings, Path.Combine(outDir, "plakken" + suffix), settings.CardBounds());
            settings.ShowTab(5);
            SaveWindow(settings, Path.Combine(outDir, "rechtsklik" + suffix), settings.CardBounds());
        }
        return 0;
    }

    /// <summary>Instellingen moet in elke taal zonder scrollen passen, ook met Neon (dat heeft een regel meer).</summary>
    static void TestSettingsFit(string outDir, System.Collections.Generic.List<CommandItem> items)
    {
        var app = (App)Application.Current;
        var before = app.Settings;
        string was = L.Code;
        var lines = new System.Collections.Generic.List<string>();
        double least = double.MaxValue;
        foreach (var (code, _, _) in L.Languages)
        {
            L.Set(code);
            app.InitForPreview(new AppSettings { UiTheme = UiTheme.Light, Language = code, Theme = "Neon" }, items);
            var w = new SettingsWindow(app);
            ShowOffscreen(w);
            for (int i = 0; i < 6; i++)
            {
                double spare = w.SpareHeight(i);
                least = Math.Min(least, spare);
                lines.Add($"{code} tabblad {i + 1}: {spare:0} over");
            }
            w.Close();
        }
        L.Set(was);
        app.InitForPreview(before, items);
        File.WriteAllLines(Path.Combine(outDir, "instellingen-hoogte.txt"), lines);
        if (least < 15) throw new InvalidOperationException("Instellingen past niet zonder scrollen:\n" + string.Join("\n", lines));
    }

    internal static void ShowOffscreen(Window w)
    {
        w.WindowStartupLocation = WindowStartupLocation.Manual;
        w.Left = -32000; w.Top = -32000;
        w.ShowActivated = false;
        w.ShowInTaskbar = false;
        w.Show();
    }

    internal static void Pump(int ms)
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        System.Windows.Threading.Dispatcher.PushFrame(frame);
    }

    /// <summary>Legt een los element (het wiel) vast op een effen achtergrond.</summary>
    internal static void SaveElement(FrameworkElement e, string path)
    {
        int w = (int)Math.Ceiling(e.ActualWidth), h = (int)Math.Ceiling(e.ActualHeight);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x33, 0x44, 0x66)), null, new Rect(0, 0, w, h));
            dc.DrawRectangle(new VisualBrush(e) { Stretch = Stretch.None }, null, new Rect(0, 0, w, h));
        }
        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(path);
        enc.Save(fs);
    }

    /// <param name="part">Alleen dit deel, dubbel zo scherp (voor de handleiding).</param>
    internal static void SaveWindow(Window w, string path, Rect? part = null)
    {
        var content = (FrameworkElement)w.Content;
        // Layout en pending werk laten afronden
        w.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        content.UpdateLayout();
        var area = part ?? new Rect(0, 0, (int)content.ActualWidth, (int)content.ActualHeight);
        int scale = part == null ? 1 : 2;
        var rtb = new RenderTargetBitmap((int)(area.Width * scale), (int)(area.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        var bg = new DrawingVisual();
        using (var dc = bg.RenderOpen())
        {
            dc.PushTransform(new TranslateTransform(-area.X, -area.Y));
            dc.DrawRectangle(w.Background, null, new Rect(0, 0, content.ActualWidth, content.ActualHeight));
            // Vaste uitsnede: anders laat de brush lege randen weg en verschuift het beeld.
            var all = new Rect(0, 0, content.ActualWidth, content.ActualHeight);
            dc.DrawRectangle(new VisualBrush(content) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = all, Stretch = Stretch.None }, null, all);
        }
        rtb.Render(bg);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(path);
        enc.Save(fs);
    }

    static void Render(AppSettings s, WheelTheme theme, System.Collections.Generic.IReadOnlyList<CommandItem> items,
        int hover, string path, CenterIcon icon = CenterIcon.None)
    {
        double size = s.EffectiveWheelSize + 60;
        var wheel = new WheelControl();
        wheel.Configure(s, theme);
        wheel.SetItems(items, "Roos Works Command Wheel");
        wheel.Hint = "Richt en klik · Esc sluit";
        wheel.HoverIndex = hover;
        wheel.HoverIcon = icon;

        var host = new System.Windows.Controls.Grid
        {
            Width = size, Height = size,
            Background = new LinearGradientBrush(Color.FromRgb(0x1E, 0x3A, 0x5F), Color.FromRgb(0x4A, 0x3B, 0x6B), 35),
        };
        host.Children.Add(new System.Windows.Shapes.Rectangle { Fill = new SolidColorBrush(theme.Backdrop) });
        host.Children.Add(wheel);
        host.Measure(new Size(size, size));
        host.Arrange(new Rect(0, 0, size, size));
        host.UpdateLayout();

        var rtb = new RenderTargetBitmap((int)size, (int)size, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(host);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(path);
        enc.Save(fs);
    }
}
