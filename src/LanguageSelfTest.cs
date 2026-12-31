using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;

namespace CommandWiel;

/// <summary>
/// Ontwikkelhulp: "--selftest-language &lt;bestand&gt;" kiest in het instellingenvenster andere talen en slaat echt op.
/// Werkt alleen met COMMANDWIEL_TEST_ROOT, zodat de instellingen van de gebruiker niet geraakt worden. De vensters zijn doorzichtig.
/// </summary>
internal static class LanguageSelfTest
{
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);

    public static int Run(string outFile)
    {
        var log = new StringBuilder();
        bool ok = true;
        void Check(string what, bool cond, string detail = "") { log.AppendLine($"{(cond ? "OK  " : "MIS ")}  {what}  {detail}"); ok &= cond; }
        try { RunChecks(Check); }
        catch (Exception ex) { log.AppendLine("FOUT  " + ex); ok = false; }
        File.WriteAllText(outFile, log.ToString());
        return ok ? 0 : 1;
    }

    static void RunChecks(Action<string, bool, string> check)
    {
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) =>
        {
            var h = new WindowInteropHelper((Window)s).Handle;
            SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80000);
            SetLayeredWindowAttributes(h, 0, 0, 2);
        }));

        check("Onbekende taal in het bestand volgt Windows", L.Resolve("xx") == L.Resolve(L.FollowWindows), "");
        var windows = System.Globalization.CultureInfo.CurrentUICulture;
        foreach (var (code, name, culture) in L.Languages)
        {
            System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo(culture);
            check($"{code}: volgt een Windows in die taal", L.Resolve(L.FollowWindows) == code, name);
            check($"{code}: heeft een vlag", Flags.Has(code), "");
            L.Set(code);
            check($"{code}: is vertaald", code == "nl" || L.T("Opslaan") != "Opslaan", L.T("Opslaan"));
        }
        System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("pl-PL");
        check("Windows in een onbekende taal geeft Nederlands", L.Resolve(L.FollowWindows) == "nl", "");
        System.Globalization.CultureInfo.CurrentUICulture = windows;
        foreach (var (name, code) in new[] { ("en-AU", "en"), ("en-US", "en-US"), ("de-AT", "de"), ("es-MX", "es") })
        {
            System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo(name);
            check($"Windows in {name} geeft {code}", L.Resolve(L.FollowWindows) == code, L.Resolve(L.FollowWindows));
        }
        System.Globalization.CultureInfo.CurrentUICulture = windows;
        L.Set("en-US");
        check("Amerikaans Engels", L.T("Licentie") == "License" && L.T("Opslaan") == "Save" && ChangelogWindow.ShowDate("27-12-2026") == "12/27/2026", L.T("Licentie") + " " + ChangelogWindow.ShowDate("27-12-2026"));
        L.Set("en");
        check("Brits Engels", L.T("Licentie") == "Licence" && ChangelogWindow.ShowDate("27-12-2026") == "27/12/2026", L.T("Licentie") + " " + ChangelogWindow.ShowDate("27-12-2026"));
        check("Engels", L.T("Opslaan") == "Save" && L.F($"Versie {1}") == "Version 1", L.T("Opslaan"));
        check("Woord met een andere betekenis", L.T("Verwijderen") == "Delete" && L.T("Verwijderen", "programma") == "Uninstall", "");
        string missing = "bestaat niet";
        check("Ontbrekende vertaling blijft Nederlands", L.T(missing) == missing, "");
        var dutch = ChangelogWindow.Releases("nl");
        foreach (var (code, _, _) in L.Languages)
        {
            if (code == "nl") continue;
            var news = ChangelogWindow.Releases(code);
            string Shape(System.Collections.Generic.List<ChangelogWindow.Release> list) => string.Join(" / ", System.Linq.Enumerable.Select(list, r => r.Title + ":" + string.Concat(System.Linq.Enumerable.Select(r.Lines, l => l.StartsWith("- ") ? '-' : '*'))));
            check($"{code}: What's new heeft dezelfde versies en regels", Shape(news) == Shape(dutch), "");
            check($"{code}: What's new is vertaald", news[0].Lines[1] != dutch[0].Lines[1], news[0].Lines[1]);
        }
        check("Standaardnaam herkend in elke taal", L.IsAny("Paste clipboard", "Klembord plakken") && L.IsAny("Klembord plakken", "Klembord plakken") && !L.IsAny("Mijn knop", "Klembord plakken"), "");
        L.Set("nl");

        check("Nieuwe installatie volgt Windows", ConfigStore.LoadSettings(out bool isNew).Language == L.FollowWindows && isNew, "");
        check("Dat blijft zo na opnieuw starten", ConfigStore.LoadSettings(out isNew).Language == L.FollowWindows && !isNew, "");
        File.WriteAllText(ConfigStore.SettingsPath, "{ \"FontSize\": 15 }");
        check("Instellingen van voor 1.18 blijven Nederlands", ConfigStore.LoadSettings(out _) is { Language: "nl", FontSize: 15 }, "");

        File.WriteAllText(ConfigStore.SettingsPath, "{ \"Language\": \"urk\" }");
        check("Het vervallen Urkers wordt Nederlands", ConfigStore.LoadSettings(out _).Language == "nl", "");

        var app = new App();
        app.InitForPreview(new AppSettings { Hotkey = "Ctrl+Alt+Shift+F22", Language = "nl" }, DefaultCommands.Create());
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        app.InitForSaving();
        StartSelfTest.Run(app, check);
        try
        {
            app.ShowSettings();
            PreviewRenderer.Pump(300);
            var first = app.OpenSettingsWindow!;
            first.ShowTab(2);
            foreach (var (index, code, title) in new[] { (2, "en", "Settings"), (3, "en-US", "Settings"), (4, "de", "Einstellungen"), (5, "fr", "Param\u00E8tres"), (6, "es", "Configuraci\u00F3n"), (1, "nl", "Instellingen") })
            {
                var before = app.OpenSettingsWindow!;
                var place = (before.Left, before.Top);
                before.TestChooseLanguage(index);
                PreviewRenderer.Pump(500);
                var now = app.OpenSettingsWindow;
                check($"{code}: venster opnieuw geopend in de nieuwe taal", now != null && now != before && L.Code == code && now.Title.EndsWith(title), now?.TestState ?? "geen venster");
                check($"{code}: zelfde plek en tabblad, niets meer te bewaren", now != null && (now.Left, now.Top) == place && now.TestState.EndsWith("tab 2 | wijzigingen False"), "");
                check($"{code}: menu in het systeemvak", app.TrayMenuText == title + "\u2026", app.TrayMenuText);
                check($"{code}: bewaard", ConfigStore.LoadSettings(out _).Language == code, "");
            }

            // Het menu echt openen, onzichtbaar
            var menu = app.TrayMenu();
            double shown = 0;
            menu.Opacity = 0;
            menu.Opened += (_, _) => shown = menu.ActualWidth;
            menu.IsOpen = true;
            PreviewRenderer.Pump(200);
            menu.IsOpen = false;
            check("menu in het systeemvak opent", shown > 200, $"{shown:0} breed");

            // Plek toevoegen in de command-editor: pas bij Opslaan in de instellingen, ook als die open staan.
            app.EditCommands();
            var editor = app.OpenEditorWindow!;
            int slots = app.Settings.SlotCount;
            editor.TestGrow();
            check("Plek toevoegen: nog niets bewaard", app.Settings.SlotCount == slots && ConfigStore.LoadSettings(out _).SlotCount == slots, "");
            check("Plek toevoegen: opslaan lukt", editor.TestSave(), "");
            check("Plek toevoegen: bewaard", app.Settings.SlotCount == slots + 1 && ConfigStore.LoadSettings(out _).SlotCount == slots + 1, $"{app.Settings.SlotCount}");
            check("Plek toevoegen: rest van de instellingen blijft", ConfigStore.LoadSettings(out _) is { Hotkey: "Ctrl+Alt+Shift+F22", Language: "nl" }, "");
            check("Plek toevoegen: open instellingen nemen het over", app.OpenSettingsWindow!.TestState.EndsWith("wijzigingen False"), app.OpenSettingsWindow.TestState);
            var text = System.Linq.Enumerable.Last(ConfigStore.LoadCommands());
            check("Standaardtekst met opmaak bewaard en teruggelezen", text.IsText && text.Rich?.Count == 2 && text.Command == "Beste {vraag:Naam},\n- punt", text.Command ?? "");
            editor.Close();
            app.OpenSettingsWindow!.Close();
            PreviewRenderer.Pump(100);
            check("Venster gesloten", app.OpenSettingsWindow == null, "");
        }
        finally { app.EndSaving(); }
    }
}
