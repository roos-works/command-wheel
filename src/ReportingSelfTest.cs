using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace CommandWiel;

/// <summary>
/// Ontwikkelhulp: "--selftest-reporting &lt;bestand&gt;" (met COMMANDWIEL_TEST_ROOT) test gebruiksberichten en foutmeldingen tegen een ontvanger op
/// deze pc, ook in een release. Alleen een ontwikkelversie met "--live" stuurt één bericht en één melding naar het testadres van roos-works.com.
/// </summary>
internal static class ReportingSelfTest
{
    public static int Run(string outFile, bool live)
    {
        var log = new StringBuilder();
        bool ok = true;
        void Check(string what, bool cond, string detail = "") { log.AppendLine($"{(cond ? "OK  " : "MIS ")}  {what}  {detail}"); ok &= cond; }
        try { RunChecks(Check, live); }
        catch (Exception ex) { log.AppendLine("FOUT  " + ex); ok = false; }
        File.WriteAllText(outFile, log.ToString());
        return ok ? 0 : 1;
    }

    static void RunChecks(Action<string, bool, string> check, bool live)
    {
        check("Windows 11 wordt herkend", UsageReporting.OsName("Windows 10 Pro", "25H2", 26200) == "Windows 11 25H2", "");
        check("Windows 10", UsageReporting.OsName("Windows 10 Enterprise", "22H2", 19045) == "Windows 10 22H2", "");
        check("Server zonder editie", UsageReporting.OsName("Windows Server 2022 Datacenter", "21H2", 20348) == "Windows Server 2022 21H2", "");
        check("Server R2 en onbekende versie", UsageReporting.OsName("Windows Server 2012 R2 Standard", null, 9600) == "Windows Server 2012 R2", "");
        check("Rare waarden komen er niet in", UsageReporting.OsName(null, "a/b\\c", 26200) == "Windows 11", "");
        check("Deze pc past in de regels", Regex.IsMatch(UsageReporting.Os, @"^[A-Za-z0-9 ._()-]{1,60}$"), UsageReporting.Os);

        string file = Path.Combine(ConfigStore.Dir, "installation.json");
        var id = UsageReporting.InstallId();
        check("Installatienummer is willekeurig (versie 4)", id?.ToString()[14] == '4', "");
        check("Installatienummer blijft gelijk", UsageReporting.InstallId() == id, "");
        File.WriteAllText(file, "kapot");
        check("Onleesbaar bestand geeft een nieuw nummer", UsageReporting.InstallId() is { } again && again != id && UsageReporting.InstallId() == again, "");
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
            check("Niet te lezen: geen nummer, dus geen bericht", UsageReporting.InstallId() == null, "");
        ConfigStore.SaveSettings(new AppSettings());
        string number = UsageReporting.InstallId().ToString()!;
        check("Nummer staat niet in de instellingen", !File.ReadAllText(ConfigStore.SettingsPath).Contains(number), "");
        UsageReporting.DeleteInstallId();
        check("Verwijderen wist het nummer", !File.Exists(file), "");

        var app = new App();
        // In de echte app doet Application.Run dit: antwoorden komen dan terug op de thread van het venster.
        System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        app.InitForPreview(new AppSettings { Language = "nl" }, DefaultCommands.Create());
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        bool Has(DependencyObject root, string text) => Texts(root).Any(t => t.Contains(text));
        var about = Open(new AboutWindow(app));
        var license = Open(new LicenseWindow());
        check("Fout melden is te vinden", Has(about, "Fout melden"), "");
        check("Uitleg over berichten is te lezen", Has(license, "Cloudflare"), "");
        about.Close();
        license.Close();
#if DEBUG
        const string address = "https://api-test.roos-works.com";
#else
        const string address = "https://api.roos-works.com";
        live = false; // nooit testberichten in de echte cijfers
#endif
        check("Het adres hoort bij deze soort build", RoosWorksReporting.Address.OriginalString == address, RoosWorksReporting.Address.OriginalString);
        UsageReporting.Start();
        check("Een test begint nooit met berichten naar roos-works.com", !File.Exists(file), "");
        TestSending(check, live);
    }

    static T Open<T>(T w) where T : Window
    {
        w.WindowStartupLocation = WindowStartupLocation.Manual;
        w.Left = w.Top = -10000;
        w.ShowInTaskbar = w.ShowActivated = false;
        w.Show();
        PreviewRenderer.Pump(100);
        return w;
    }

    static IEnumerable<string> Texts(DependencyObject o)
    {
        if (o is TextBlock t) yield return new System.Windows.Documents.TextRange(t.ContentStart, t.ContentEnd).Text;
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(o); i++)
            foreach (var s in Texts(System.Windows.Media.VisualTreeHelper.GetChild(o, i))) yield return s;
    }

    static T Wait<T>(Task<T> task)
    {
        for (int i = 0; i < 300 && !task.IsCompleted; i++) PreviewRenderer.Pump(50);
        return task.IsCompleted ? task.Result : throw new TimeoutException();
    }

    static void TestSending(Action<string, bool, string> check, bool live)
    {
        var real = RoosWorksReporting.Address;
        var got = new List<(string Path, string Type, string Body)>();
        int answer = 204, delay = 0;
        using var server = new HttpListener();
        string url = $"http://localhost:{Random.Shared.Next(20000, 60000)}/";
        server.Prefixes.Add(url);
        server.Start();
        _ = Task.Run(async () =>
        {
            while (true)
            {
                HttpListenerContext c;
                try { c = await server.GetContextAsync(); } catch { return; }
                using var r = new StreamReader(c.Request.InputStream, Encoding.UTF8);
                string body = await r.ReadToEndAsync();
                lock (got) got.Add((c.Request.Url!.AbsolutePath, c.Request.ContentType ?? "", body));
                await Task.Delay(delay);
                if (answer == 302) c.Response.RedirectLocation = url + "elders";
                c.Response.StatusCode = answer;
                c.Response.Close();
            }
        });
        int Received() { lock (got) return got.Count; }
        static string Fields(string json) => string.Join(",", JsonDocument.Parse(json).RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal));
        RoosWorksReporting.Address = new Uri(url);

        UsageReporting.Start();
        UsageReporting.Start();
        PreviewRenderer.Pump(1200);
        check("Eén bericht bij het starten", Received() == 1, $"{Received()}");
        var (path, type, sent) = got[0];
        var json = JsonDocument.Parse(sent).RootElement;
        check("Naar het juiste adres, als JSON", path == "/v1/checkin" && type.StartsWith("application/json"), type);
        check("Alleen de afgesproken velden", Fields(sent) == "app,install,os,version", sent);
        check("Met de juiste waarden", json.GetProperty("install").GetString() == UsageReporting.InstallId().ToString()
            && json.GetProperty("app").GetString() == "command-wheel" && json.GetProperty("version").GetString() == Setup.CurrentVersionText && json.GetProperty("os").GetString() == UsageReporting.Os, "");
        UsageReporting.Stop();

        got.Clear();
        using (var fast = new RoosWorksReporting("command-wheel", "1.0.0", "Windows 11") { Interval = TimeSpan.FromMilliseconds(900), Tick = TimeSpan.FromMilliseconds(100) })
        {
            answer = 500;
            fast.StartCheckins(Guid.NewGuid());
            PreviewRenderer.Pump(600);
            check("Een mislukt bericht wordt niet herhaald", Received() == 1, $"{Received()}");
            PreviewRenderer.Pump(800);
            check("Na de ingestelde tijd volgt het volgende", Received() == 2, $"{Received()}");
            fast.StopCheckins();
            PreviewRenderer.Pump(1200);
            check("Na stoppen komt er niets meer", Received() == 2, $"{Received()}");
        }

        got.Clear();
        var w = Open(new BugReportWindow());
        void Click() { if (w.SendButton.IsEnabled) w.SendButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); }
        void Done() { for (int i = 0; i < 300 && w.Input.IsReadOnly; i++) PreviewRenderer.Pump(50); }
        check("Lege melding kan niet verstuurd worden", !w.SendButton.IsEnabled, "");
        w.Input.Text = " \r\n ";
        check("Alleen spaties ook niet", !w.SendButton.IsEnabled, "");
        w.Input.Text = new string('x', 4001);
        check("Te lang kan niet", !w.SendButton.IsEnabled && w.Count.Text.Contains("4001"), w.Count.Text);
        w.Input.Text = new string('x', 3998) + "\r\ny";
        check("Precies 4000 kan, een nieuwe regel telt als één teken", w.SendButton.IsEnabled && w.Message.Length == 4000, w.Count.Text);
        check("Op het scherm staan de waarden die verstuurd worden", Texts(w).Any(t => t.EndsWith($"command-wheel {Setup.CurrentVersionText}, {UsageReporting.Os}")), "");
        check("Openen en typen verstuurt niets", Received() == 0, "");

        const string text = "Het wiel \"opent\" niet.\r\nTweede régel €";
        foreach (var (status, part) in new[] { (429, "te veel"), (400, "niet aangenomen"), (500, "niet gelukt"), (302, "niet gelukt") })
        {
            answer = status;
            w.Input.Text = text;
            Click(); Done();
            check($"Antwoord {status}: tekst blijft staan", w.Input.Text == text && w.Status.Text.Contains(part) && w.SendButton.IsEnabled, w.Status.Text);
        }
        check("Elke keer één poging en geen omleiding gevolgd", Received() == 4 && got.All(g => g.Path == "/v1/bugreport"), $"{Received()}");
        w.Close();
        w = Open(new BugReportWindow());
        check("Niet verstuurde tekst staat er na opnieuw openen nog", w.Input.Text == text, "");
        got.Clear();
        (answer, delay) = (204, 400);
        Click();
        check("Tijdens het versturen staat de knop uit", !w.SendButton.IsEnabled && w.Input.IsReadOnly, "");
        Click(); Done();
        check("Verstuurd: bedankt en tekst leeg", w.Input.Text == "" && w.Status.Text.StartsWith("Bedankt"), w.Status.Text);
        check("Eén keer verstuurd, zonder installatienummer", Received() == 1 && Fields(got[0].Body) == "app,os,text,version", got[0].Body);
        check("Tekst komt goed over", JsonDocument.Parse(got[0].Body).RootElement.GetProperty("text").GetString() == text.Replace("\r\n", "\n"), "");
        server.Stop();
        w.Input.Text = text;
        Click(); Done();
        check("Zonder verbinding: tekst blijft staan", w.Input.Text == text && w.Status.Text.Contains("niet gelukt"), w.Status.Text);
        w.Input.Clear();
        w.Close();
        UsageReporting.Stop();

        if (!live) return;
        RoosWorksReporting.Address = real;
        // Hetzelfde als bij een start, maar dan met de uitkomst erbij.
        using var http = new System.Net.Http.HttpClient();
        var checkin = Wait(http.PostAsync(new Uri(real, "/v1/checkin"), new System.Net.Http.StringContent(sent, Encoding.UTF8, "application/json")));
        check($"Testadres {real.Host}: gebruiksbericht aangenomen", (int)checkin.StatusCode == 204, $"{(int)checkin.StatusCode}");
        var report = Wait(UsageReporting.SendBugReportAsync("Testmelding van de zelftest van Command Wheel.\nTweede regel.", default));
        check($"Testadres {real.Host}: foutmelding aangenomen", report == SendResult.Sent, report.ToString());
        UsageReporting.Stop();
    }
}
