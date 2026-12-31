using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;

namespace CommandWiel;

/// <summary>
/// Ontwikkelhulp: "--selftest-wheel &lt;bestand&gt;" opent het wiel onzichtbaar op elk aangesloten scherm en versleept het.
/// De muis en het actieve venster van de gebruiker blijven met rust.
/// </summary>
internal static class WheelSelfTest
{
    public static int Run(string outFile)
    {
        var log = new StringBuilder();
        bool ok = true;
        void Check(string what, bool cond, string detail = "") { log.AppendLine($"{(cond ? "OK  " : "MIS ")}  {what}{(cond ? "" : "  " + detail)}"); ok &= cond; }
        try { RunChecks(Check, outFile); }
        catch (Exception ex) { log.AppendLine("FOUT  " + ex); ok = false; }
        File.WriteAllText(outFile, log.ToString());
        return ok ? 0 : 1;
    }

    static void RunChecks(Action<string, bool, string> check, string outFile)
    {
        var app = new App();
        var items = DefaultCommands.Create();
        app.InitForPreview(new AppSettings(), items);
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

        WheelWindow Open(string screen)
        {
            var s = new AppSettings { WheelScreen = screen, Animations = false };
            var w = new WheelWindow(s, Themes.Get(s), items, default, test: true);
            w.Show();
            PreviewRenderer.Pump(150);
            return w;
        }
        static bool Same(Native.RECT a, Native.RECT b) => a.Left == b.Left && a.Top == b.Top && a.Right == b.Right && a.Bottom == b.Bottom;
        static bool Near(Point p, Native.POINT q) => Math.Abs(p.X - q.X) <= 2 && Math.Abs(p.Y - q.Y) <= 2;
        static string R(Native.RECT r) => $"[{r.Left},{r.Top},{r.Right},{r.Bottom}]";

        var all = Screens.All();
        var primary = all.First(s => s.Primary);
        check($"{all.Count} scherm(en) met een eigen id", all.Select(s => s.Id).Distinct().Count() == all.Count, "");
        foreach (var c in Screens.Choices(Screens.Mouse)) check("Keuze: " + c.Text, true, "");

        foreach (var s in all)
        {
            var w = Open(s.Id);
            check($"Opent midden op {s.Width}x{s.Height} bij x={s.Bounds.Left}", Same(w.ScreenBounds, s.Bounds) && Near(w.ScreenCenter, s.Center),
                $"venster {R(w.ScreenBounds)}, midden {w.ScreenCenter}");
            w.Cancel();
        }

        var p = Open(Screens.Primary);
        check("Primair scherm", Same(p.ScreenBounds, primary.Bounds) && Near(p.ScreenCenter, primary.Center), R(p.ScreenBounds));
        p.Cancel();
        var gone = Open("bestaat-niet");
        check("Niet aangesloten scherm: primair scherm", Same(gone.ScreenBounds, primary.Bounds), R(gone.ScreenBounds));
        check("Niet aangesloten scherm blijft in de keuzelijst", Screens.Choices("bestaat-niet")[^1].Value == "bestaat-niet", "");
        gone.Cancel();
        var mouse = Open(Screens.Mouse);
        check("Bij de muis: op een aangesloten scherm", all.Any(s => Same(s.Bounds, mouse.ScreenBounds)), R(mouse.ScreenBounds));
        mouse.Cancel();

        // Slepen
        var d = Open(Screens.Primary);
        var at = primary.Center;
        d.BeginDrag(at);
        d.DragTo(new Native.POINT { X = at.X + 2, Y = at.Y + 2 });
        check("Trillen van de muis is nog geen slepen", Near(d.ScreenCenter, at) && !d.EndDrag(), d.ScreenCenter.ToString());

        d.BeginDrag(new Native.POINT { X = at.X + 20, Y = at.Y - 10 });
        d.DragTo(new Native.POINT { X = at.X + 220, Y = at.Y + 90 });
        check("Wiel volgt de muis vanaf het punt waar je hem vastpakt", Near(d.ScreenCenter, new Native.POINT { X = at.X + 200, Y = at.Y + 100 }), d.ScreenCenter.ToString());
        d.DragTo(new Native.POINT { X = primary.Bounds.Left, Y = primary.Bounds.Top });
        var tl = d.ScreenCenter;
        check("Wiel blijft helemaal in beeld", tl.X - primary.Bounds.Left > 200 && tl.Y - primary.Bounds.Top > 200, tl.ToString());
        foreach (var s in all.Where(s => !s.Primary).Append(primary))
        {
            d.DragTo(new Native.POINT { X = s.Center.X + 20, Y = s.Center.Y - 10 });
            PreviewRenderer.Pump(60);
            check($"Slepen naar scherm bij x={s.Bounds.Left}", Same(d.ScreenBounds, s.Bounds) && Near(d.ScreenCenter, s.Center),
                $"venster {R(d.ScreenBounds)}, midden {d.ScreenCenter}");
        }
        check("Loslaten na slepen telt niet als klik", d.EndDrag() && d.IsVisible, "");
        PreviewRenderer.Pump(60);
        check("Wiel blijft na loslaten staan", Near(d.ScreenCenter, primary.Center), d.ScreenCenter.ToString());
        d.Cancel();

        TestSearch(Open, check, Path.GetDirectoryName(outFile)!);
        TestBackups(check);
        TestFillIn(check);
        TestLastUsed(check, Path.GetDirectoryName(outFile)!);
        TestOpeners(check, Path.GetDirectoryName(outFile)!);
        // Onzichtbaar venster met dezelfde plaatsing als About
        var small = new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true, Opacity = 0, ShowActivated = false, ShowInTaskbar = false, Width = 440, SizeToContent = SizeToContent.Height, Content = new System.Windows.Controls.Border { Height = 400 } };
        Ui.CenterOnPrimary(small);
        small.Show();
        PreviewRenderer.Pump(60);
        Native.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(small).Handle, out var sr);
        check("About opent midden op het primaire scherm", Near(new Point((sr.Left + sr.Right) / 2.0, (sr.Top + sr.Bottom) / 2.0), primary.Center) && sr.Bottom - sr.Top >= 400, R(sr));
        small.Close();
    }

    static void TestSearch(Func<string, WheelWindow> open, Action<string, bool, string> check, string outDir)
    {
        static CommandItem Cmd(string n, string c, string? d = null) => new() { Label = n, Command = c, Description = d };
        var set = new List<CommandItem>
        {
            Cmd("Ping", "ping dns.server"),
            new() { Label = "Netwerk", Items = new() { Cmd("DNS legen", "ipconfig /flushdns"), Cmd("Café-wifi", "netsh wlan"), CommandItem.Empty } },
            Cmd("Mijn DNS", "nslookup"),
        };
        string Names(string q) => string.Join(",", CommandSearch.Find(set, q).Select(h => h.Item.Label));
        check("Zoeken: naam gaat voor command", Names("dns") == "DNS legen,Mijn DNS,Ping", Names("dns"));
        check("Zoeken: meerdere woorden en map", Names("netwerk leg") == "DNS legen", Names("netwerk leg"));
        check("Zoeken: accenten maken niet uit", Names("CAFE") == "Café-wifi", Names("CAFE"));
        check("Zoeken: niets gevonden", Names("xyz") == "" && Names("  ") == "", "");

        var w = open(Screens.Primary);
        string first = w.Wheel.Items[0].DisplayLabel;
        check("Spatie begint geen zoekactie", !w.TypeText(" ") && w.Query == null, "");
        foreach (char c in "dns") w.TypeText(c.ToString());
        check("Typen toont resultaten, eerste gekozen", w.Query == "dns" && w.Wheel.HoverIndex == 0 && !w.Wheel.Items[0].IsPlaceholder, w.Query ?? "null");
        PreviewRenderer.Pump(60);
        PreviewRenderer.SaveElement(w.Wheel, Path.Combine(outDir, "zoeken.png"));
        w.HandleKey(System.Windows.Input.Key.Back);
        check("Backspace wist een letter", w.Query == "dn", w.Query ?? "null");
        w.HandleKey(System.Windows.Input.Key.Escape);
        check("Esc stopt eerst met zoeken", w.Query == null && w.IsVisible && w.Wheel.Items[0].DisplayLabel == first, "");
        foreach (char c in "zzzz") w.TypeText(c.ToString());
        w.HandleKey(System.Windows.Input.Key.Enter);
        check("Enter zonder resultaat doet niets", w.IsVisible && w.Chosen == null, "");
        w.HandleKey(System.Windows.Input.Key.Escape);
        foreach (char c in "dns") w.TypeText(c.ToString());
        w.HandleKey(System.Windows.Input.Key.Enter);
        check("Enter kiest het eerste resultaat", w.Chosen != null || w.Query == null && w.IsVisible, ""); // een map gaat open
        w.Cancel();
    }

    static void TestFillIn(Action<string, bool, string> check)
    {
        const string cmd = "Test-NetConnection {vraag:Computer} -Port {VRAAG: Poort = 443 }; ping {vraag:computer}";
        var fields = FillIn.Fields(cmd);
        check("Invulvelden: elke naam één keer, met standaardwaarde", fields.Count == 2 && fields[0] == ("Computer", "") && fields[1] == ("Poort", "443"), string.Join("|", fields));
        string done = FillIn.Apply(cmd, n => n.StartsWith("C", StringComparison.OrdinalIgnoreCase) ? "srv$1" : "443");
        check("Invulvelden: overal ingevuld, ook met $ in de waarde", done == "Test-NetConnection srv$1 -Port 443; ping srv$1", done);
        check("Invulvelden: gewone accolades blijven met rust", !FillIn.Has("Get-Process | ForEach-Object { $_.Id } {cursor}") && !FillIn.Has(null) && FillIn.Has("ping {vraag}"), "");
        check("Invulvelden: leesbaar in het wiel", FillIn.Show("ping {vraag:Naam=x}") == "ping ‹Naam›", FillIn.Show("ping {vraag:Naam=x}"));
        check("Lettertypes: gewone wel, symbolen niet", FontList.HasLetters(new("Segoe UI")) && FontList.HasLetters(new("Consolas")) && !FontList.HasLetters(new("Wingdings"))
            && !FontList.HasLetters(new("Segoe MDL2 Assets")) && FontList.Readable.Value.Contains("Georgia") && !FontList.Readable.Value.Contains("Symbol"), FontList.Readable.Value.Count.ToString());
    }

    static void TestLastUsed(Action<string, bool, string> check, string outDir)
    {
        static CommandItem Cmd(string n) => new() { Label = n, Command = "echo " + n };
        string Names(IEnumerable<CommandItem> l) => string.Join(",", l.Select(i => i.IsPlaceholder ? "-" : i.Label));
        var set = new List<CommandItem> { Cmd("a"), Cmd("b"), CommandItem.Empty, new() { Label = "map", Items = new() { Cmd("m") } }, new() { Label = "k", Action = CommandItem.ClipboardAction } };
        string file = Path.Combine(outDir, "last-used-test.json");

        LastUsed.Load(file);
        check("Laatst gebruikt: eerst nog niets", LastUsed.Find(set) == null && Names(LastUsed.Arrange(set, null, 10)) == "-,a,b,map,k", Names(LastUsed.Arrange(set, null, 10)));
        LastUsed.Remember(set[3].Items![0], save: true, file);
        LastUsed.Remember(set[4], save: true, file);
        LastUsed.Load(file);
        check("Laatst gebruikt: blijft bewaard, klembordknop telt niet mee", ReferenceEquals(LastUsed.Find(set), set[3].Items![0]), "");
        var ring = LastUsed.Arrange(set, LastUsed.Find(set), 10);
        check("Laatst gebruikt: vooraan, schuift op tot de lege plek", Names(ring) == "m,a,b,map,k" && ring[0].IsLastUsed && ReferenceEquals(ring[3], set[3]), Names(ring));
        var full = LastUsed.Arrange(new[] { Cmd("1"), Cmd("2"), Cmd("3"), Cmd("4"), Cmd("verborgen") }, set[0], 4);
        check("Laatst gebruikt: volle ring krijgt een plek erbij", Names(full) == "a,1,2,3,4", Names(full));
        set[3].Items![0].Command = "iets anders";
        check("Laatst gebruikt: verwijderd of gewijzigd command komt niet terug", LastUsed.Find(set) == null, "");
        File.Delete(file);

        // In het echte wiel, met een volle ring van 16: plek 1 kiezen, map in en terug, zoeken.
        var many = Enumerable.Range(1, 16).Select(i => i == 2 ? new CommandItem { Label = "map", Items = new() { Cmd("in map") } } : Cmd("knop " + i)).ToList();
        foreach (int slots in new[] { 10, 16 })
        {
            var s = new AppSettings { SlotCount = slots, LastUsedFirst = true, WheelScreen = Screens.Primary, Animations = false };
            var w = new WheelWindow(s, Themes.Get(s), many, default, test: true, lastUsed: many[1].Items![0]);
            w.Show();
            PreviewRenderer.Pump(120);
            check($"Wiel met {slots} knoppen: één plek erbij", w.Wheel.Items.Count == slots + 1 && w.Wheel.Items[0].IsLastUsed && w.Wheel.Items[slots].Label == "knop " + slots, w.Wheel.Items.Count.ToString());
            w.Wheel.HoverIndex = 0;
            PreviewRenderer.Pump(60);
            PreviewRenderer.SaveElement(w.Wheel, Path.Combine(outDir, $"laatst-{slots}.png"));
            w.HandleKey(System.Windows.Input.Key.D3);
            check("  map opent met het gewone aantal plekken", w.Wheel.Items.Count == slots && w.Wheel.Items[0].Label == "in map", w.Wheel.Items.Count.ToString());
            w.HandleKey(System.Windows.Input.Key.Back);
            foreach (char c in "in map") w.TypeText(c.ToString());
            check("  zoeken vindt het command één keer", w.Wheel.Items.Count(i => !i.IsPlaceholder) == 1 && !w.Wheel.Items[0].IsLastUsed, "");
            w.HandleKey(System.Windows.Input.Key.Escape);
            w.HandleKey(System.Windows.Input.Key.D1);
            check("  toets 1 kiest het laatst gebruikte command", w.Chosen?.Command == "echo in map", w.Chosen?.Command ?? "niets");
        }
        var off = new AppSettings { WheelScreen = Screens.Primary, Animations = false };
        var plain = new WheelWindow(off, Themes.Get(off), many, default, test: true, lastUsed: many[3]);
        plain.Show();
        check("Standaard uit: wiel ongewijzigd", !off.LastUsedFirst && plain.Wheel.Items.Count == 10 && ReferenceEquals(plain.Wheel.Items[0], many[0]), "");
        plain.Cancel();
        LastUsed.Load(file);

        var demo = DefaultCommands.Create();
        foreach (var t in Themes.All)
            foreach (bool hover in new[] { false, true })
            {
                var s = new AppSettings { Theme = t.Name, FontFamily = t.PreferredFont ?? "Segoe UI" };
                var w = new WheelControl();
                w.Configure(s, t);
                w.SetItems(LastUsed.Arrange(demo, demo[1].Items![2], s.SlotCount), "Roos Works Command Wheel");
                w.HoverIndex = hover ? 0 : 3;
                w.Measure(new Size(2000, 2000));
                w.Arrange(new Rect(w.DesiredSize));
                PreviewRenderer.SaveElement(w, Path.Combine(outDir, $"recent-{t.Name}{(hover ? "-hover" : "")}.png"));
            }
    }

    static void TestOpeners(Action<string, bool, string> check, string outDir)
    {
        // ---- Websites
        void Url(string input, string? expected) => check($"Adres {input}", Browsers.Normalize(input) == expected, Browsers.Normalize(input) ?? "geweigerd");
        Url("portal.azure.com", "https://portal.azure.com/");
        Url(" http://srv:8080/a b ", "http://srv:8080/a%20b");
        Url("localhost:5000", "https://localhost:5000/");
        Url("https://x.nl/?q=\" --flag", "https://x.nl/?q=%22%20--flag");
        foreach (var bad in new[] { "", "file:///c:/x.exe", "javascript:alert(1)", "ms-settings://x", "https://", "twee woorden" }) Url(bad, null);
        string Fill(string url, string value) => FillIn.Apply(url, _ => value, Browsers.Encode);
        check("Invulveld in het adres: gecodeerd na de servernaam", Fill("https://x.nl/t/{vraag:Nr}?q={vraag:Nr}", "a b/c&d") == "https://x.nl/t/a%20b/c%26d?q=a%20b%2Fc%26d", Fill("https://x.nl/t/{vraag:Nr}?q={vraag:Nr}", "a b/c&d"));
        check("Invulveld als servernaam: zoals getypt", Fill("https://{vraag:Server}/admin", "srv:8443") == "https://srv:8443/admin" && Fill("{vraag:Adres}", "x.nl/a?b=c") == "x.nl/a?b=c", "");
        check("Adres met invulvelden is geldig", Browsers.IsValid("https://srv:{vraag:Poort}/{vraag:Pad}") && !Browsers.IsValid("ftp://{vraag:Server}"), "");
        check("Opdrachtregel van een browser", Browsers.ExeFrom("\"C:\\a b\\x.exe\" -url") == @"C:\a b\x.exe" && Browsers.ExeFrom(@"C:\a b\y.exe -z") == @"C:\a b\y.exe" && Browsers.ExeFrom("") == null, "");
        var real = Browsers.All();
        check($"Browsers op deze pc: {string.Join(", ", real.Select(b => b.Name))}; standaard: {Browsers.Default(real)?.Name ?? "onbekend"}", real.Count > 0 && real.All(b => File.Exists(b.Exe)), "");

        Browser edge = new("Microsoft Edge", @"C:\e\msedge.exe", "--inprivate"), odd = new("Vreemd", @"C:\v\vreemd.exe", null);
        var set = new List<Browser> { edge, odd };
        CommandItem Site(string? browser, bool priv) => new() { Label = "s", Action = CommandItem.WebsiteAction, Command = "x.nl", Browser = browser, Private = priv ? true : null };
        string Start(CommandItem i, Browser? std) { var p = Browsers.StartInfo(i, set, std); return $"{p.FileName} {string.Join(" ", p.ArgumentList)} {p.UseShellExecute}"; }
        check("Standaardbrowser", Start(Site(null, false), odd) == "https://x.nl/  True", Start(Site(null, false), odd));
        check("Gekozen browser, privé", Start(Site("microsoft edge", true), odd) == @"C:\e\msedge.exe --inprivate https://x.nl/ False", Start(Site("microsoft edge", true), odd));
        check("Browser ontbreekt: standaardbrowser", Start(Site("Netscape", false), edge) == "https://x.nl/  True" && Start(Site("Netscape", true), edge).Contains("--inprivate"), "");
        bool refused = false;
        try { Start(Site("Vreemd", true), edge); } catch (InvalidOperationException) { refused = true; }
        check("Privé niet mogelijk: niet stilletjes gewoon openen", refused, "");

        // ---- Programma's
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        check("Pad wordt overdraagbaar", Programs.Portable(pf + @"\A\b.exe") == @"%ProgramFiles%\A\b.exe" && Programs.Expand(@"%ProgramFiles%\A\b.exe") == pf + @"\A\b.exe" && Programs.Portable(@"D:\x.exe") == @"D:\x.exe"
            && Programs.Portable(pf + @" (x86)\A\b.exe") == @"%ProgramFiles(x86)%\A\b.exe", Programs.Portable(pf + @" (x86)\A\b.exe"));
        check("Geen programma: map, website, document, verwijderen", Programs.Entry("Map", @"C:\GitHub", @"C:\GitHub", null) == null && Programs.Entry("Hulp", "https://x.nl", "https://x.nl", null) == null
            && Programs.Entry("Leesmij", "x", @"C:\a.txt", null) == null && Programs.Entry("Uninstall X", "x", @"C:\u.exe", null) == null, "");
        check("Store-app en snelkoppeling met parameters", Programs.Entry("R", "A_1!App", null, null)?.Target == @"shell:AppsFolder\A_1!App" && Programs.Entry("P", "x", win + @"\p.exe", "-a")?.Arguments == "-a", "");
        check("Ontbrekend programma", Programs.IsMissing(@"C:\bestaat\niet.exe") && !Programs.IsMissing(@"%windir%\explorer.exe") && !Programs.IsMissing(@"\\server\deel\x.exe"), "");
        var psi = Programs.StartInfo(@"%windir%\system32\services.msc", "%windir% x", admin: true);
        check("Starten als administrator", psi.Verb == "runas" && psi.FileName.StartsWith(win) && psi.Arguments == win + " x" && psi.WorkingDirectory!.EndsWith("system32", StringComparison.OrdinalIgnoreCase), psi.Arguments);

        // Echt starten: dit programma zelf, onzichtbaar.
        string echo = Path.Combine(outDir, "echo test.txt");
        var item = new CommandItem { Label = "Echo", Action = CommandItem.ProgramAction, Command = Programs.Portable(Environment.ProcessPath!), Arguments = $"--echo \"{echo}\" \"a b\" {{vraag:X}}" };
        item.FillText = FillIn.Apply(item.FillText!, _ => "srv$1");
        check("  invulveld komt in de parameters, niet in het pad", item.Arguments!.EndsWith("srv$1") && !item.Command.Contains("srv$1"), item.Arguments);
        var run = Programs.StartAsync(item, admin: false);
        for (int i = 0; i < 100 && !(run.IsCompleted && File.Exists(echo) && new FileInfo(echo).Length > 0); i++) PreviewRenderer.Pump(100);
        PreviewRenderer.Pump(100);
        string got = File.Exists(echo) ? File.ReadAllText(echo) : "niet gestart " + run.Exception?.Message;
        check("Programma start met parameters, in zijn eigen map", got == "a b|srv$1|" + Path.GetDirectoryName(Environment.ProcessPath), got);
        File.Delete(echo);

        var elevate = System.Threading.Tasks.Task.Run(async () =>
        {
            var apps = (await Programs.LoadAsync()).Where(p => Programs.IsStore(p.Target)).ToList();
            foreach (var p in apps) await Programs.CanElevateAsync(p.Target);
            var calc = apps.Find(p => p.Target.Contains("WindowsCalculator")); var term = apps.Find(p => p.Target.Contains("WindowsTerminal"));
            return (calc == null || !await Programs.CanElevateAsync(calc.Target)) && (term == null || await Programs.CanElevateAsync(term.Target));
        });
        check("Als administrator bij alle Store-apps bekend: Terminal wel, Rekenmachine niet", elevate.Wait(15000) && elevate.Result, "");

        // ---- In het wiel
        var ring = new List<CommandItem>
        {
            new() { Label = "Portal", Icon = "🌐", Action = CommandItem.WebsiteAction, Command = "https://portal.azure.com", Browser = "Microsoft Edge", Private = true },
            new() { Label = "Extern bureaublad", Action = CommandItem.ProgramAction, Command = @"%windir%\system32\mstsc.exe", Arguments = "/v:{vraag:Server}", Admin = true },
            new() { Label = "Verkenner", Action = CommandItem.ProgramAction, Command = @"%windir%\explorer.exe" },
            new() { Label = "Weg", Action = CommandItem.ProgramAction, Command = @"C:\bestaat\niet.exe" },
        };
        LastUsed.Remember(ring[1], save: false);
        check("Laatst gebruikt kent programma's", ReferenceEquals(LastUsed.Find(ring), ring[1]), "");
        ring.Add(new() { Label = "Extern bureaublad", Action = CommandItem.ProgramAction, Command = ring[1].Command, Arguments = "/admin" });
        check("Laatst gebruikt: zelfde programma met andere parameters is een ander", ReferenceEquals(LastUsed.Find(ring), ring[1]), "");
        LastUsed.Load("bestaat-niet");
        check("Zoeken op parameter", CommandSearch.Find(ring, "/admin").Count == 1, "");
        ProgramIcons.Preload(ring);
        for (int i = 0; i < 100 && !ring.Where(r => r.IsProgram).All(r => ProgramIcons.TryGet(r.Command, out _)); i++) PreviewRenderer.Pump(50);
        check("Iconen: wel van bestaande programma's, niet van een ontbrekend", ProgramIcons.Get(ring[1].Command) != null && ProgramIcons.Get(ring[2].Command) != null && ProgramIcons.Get(ring[3].Command) == null, "");
        for (int hover = 0; hover < 2; hover++)
        {
            var w = new WheelControl();
            var s = new AppSettings();
            w.Configure(s, Themes.Get(s));
            w.SetItems(ring, "Roos Works Command Wheel");
            w.HoverIndex = hover;
            w.Measure(new Size(2000, 2000));
            w.Arrange(new Rect(w.DesiredSize));
            PreviewRenderer.SaveElement(w, Path.Combine(outDir, $"openen-{hover}.png"));
        }
        var ws = new AppSettings { WheelScreen = Screens.Primary, Animations = false };
        var wheel = new WheelWindow(ws, Themes.Get(ws), ring, default, test: true);
        wheel.Show();
        PreviewRenderer.Pump(120);
        wheel.HandleKey(System.Windows.Input.Key.D1);
        check("Toets 1 kiest de website", ReferenceEquals(wheel.Chosen, ring[0]), "");
    }

    static void TestBackups(Action<string, bool, string> check)
    {
        string dir = Path.Combine(Path.GetTempPath(), "rwcw-backup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string file = Path.Combine(dir, "commands.json"), store = Path.Combine(dir, "backups");
            Backups.Create(file, "x", store);
            check("Back-up: eerste keer is er niets te bewaren", Backups.List(store).Count == 0, "");
            var start = new DateTime(2026, 1, 1, 12, 0, 0);
            for (int i = 0; i < Backups.Keep + 5; i++)
            {
                ConfigStore.ExportCommands(file, new() { new CommandItem { Label = "v" + i, Command = "echo", Target = TargetMode.ClickToChoose, Confirm = true } });
                File.SetLastWriteTime(file, start.AddMinutes(i));
                Backups.Create(file, File.ReadAllText(file), store); // gelijk: geen back-up
                Backups.Create(file, "anders", store);
            }
            var list = Backups.List(store);
            check($"Back-up: laatste {Backups.Keep} bewaard, nieuwste eerst", list.Count == Backups.Keep && list[0].Commands[0].Label == "v" + (Backups.Keep + 4), list.Count.ToString());
            check("Back-up: plakplek en bevestiging blijven bewaard", list[0].Commands[0] is { Target: TargetMode.ClickToChoose, Confirm: true }, "");
            File.WriteAllText(list[0].Path, "kapot");
            check("Back-up: kapot bestand wordt overgeslagen", Backups.List(store).Count == Backups.Keep - 1, "");
        }
        finally { Directory.Delete(dir, true); }
    }
}