using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace CommandWiel;

/// <summary>
/// Ontwikkelhulp: "Roos Works Command Wheel.exe --selftest-terminal &lt;bestand&gt;" start echte, onzichtbare PowerShell-vensters
/// en leest terug wat erin staat. Zonder administratorrechten (dat zou een UAC-vraag geven).
/// </summary>
internal static class TerminalSelfTest
{
    public static int Run(string outFile)
    {
        var log = new StringBuilder();
        bool ok = true;
        void Check(string what, bool cond, string info = "")
        {
            log.AppendLine($"{(cond ? "OK  " : "MIS ")}  {what}{(cond ? "" : "\n--- scherm:\n" + info + "\n---")}");
            ok &= cond;
        }

        // ---- Welke keuze geldt
        var s = new AppSettings();
        CommandItem Cmd(bool? admin = null, bool? enter = null) => new() { Label = "x", Command = "echo x", Admin = admin, Enter = enter };
        Check("Standaard: geen administrator, klaarzetten", !App.UseAdmin(Cmd(), s) && !App.UseEnter(Cmd(), s));
        s.RightClickAdmin = s.RightClickEnter = true;
        Check("Instelling geldt voor alle commands", App.UseAdmin(Cmd(), s) && App.UseEnter(Cmd(), s));
        Check("Keuze per command gaat voor", !App.UseAdmin(Cmd(admin: false), s) && !App.UseEnter(Cmd(enter: false), s));
        var stored = JsonSerializer.Deserialize<CommandItem>(JsonSerializer.Serialize(Cmd(admin: true).DeepClone(), ConfigStore.Json), ConfigStore.Json)!;
        Check("Keuze per command blijft bewaard", stored.Admin == true);
        Check("Administrator vraagt om verhoging, normaal niet",
            TerminalLauncher.StartInfo("x", true, false).Verb == "runas" && TerminalLauncher.StartInfo("x", false, false).Verb == "");
        Check("Rechtsklik: mappen, klembordknoppen en websites doen niet mee", new CommandItem { Command = "x" }.CanRightClick && new CommandItem { Command = "x", Action = CommandItem.ProgramAction }.CanRightClick && !new CommandItem { Command = "x", Action = CommandItem.WebsiteAction }.CanRightClick
            && !new CommandItem { Command = "x", Action = CommandItem.RdpAction }.CanRightClick && !new CommandItem { Items = new() }.CanRightClick && !new CommandItem { Action = CommandItem.ClipboardAction }.CanRightClick
            && !CommandItem.Empty.CanRightClick);

        // ---- Echte PowerShell
        string marker = Path.Combine(Path.GetTempPath(), "rcw-" + Guid.NewGuid().ToString("N"));
        var cases = new (string What, string Command, bool Execute, Func<string, int, bool> Expect)[]
        {
            ("Klaarzetten voert niet uit", $"New-Item '{marker}'", false, (t, _) => t.Contains("> New-Item") && !File.Exists(marker)),
            ("Aanhalingstekens, $ en backslash blijven gelijk", "echo \"a b\" 'it''s’ $HOME C:\\x\\\"", false, (t, _) => t.Contains("> echo \"a b\" 'it''s’ $HOME C:\\x\\\"")),
            ("Cursor staat op {cursor}, ook met Enter aan", "mstsc /v:{cursor} /f", true, (t, x) => t.Contains("> mstsc /v: /f") && Line(t, "> mstsc").IndexOf(" /f") == x),
            ("Meerdere regels", "echo een\r\necho twee", false, (t, _) => t.Contains("> echo een\n>> echo twee")),
            ("Direct uitvoeren", "echo (\"ui\" + \"tgevoerd\")", true, (t, _) => t.Contains("> echo (\"ui\" + \"tgevoerd\")\nuitgevoerd\n")),
        };
        var running = new List<Process>();
        try
        {
            foreach (var c in cases)
            {
                var psi = TerminalLauncher.StartInfo(c.Command, false, c.Execute);
                psi.WindowStyle = ProcessWindowStyle.Hidden; // verder precies zoals het programma het doet
                running.Add(Process.Start(psi)!);
            }
            for (int i = 0; i < cases.Length; i++)
            {
                string text = "";
                bool good = false;
                for (var sw = Stopwatch.StartNew(); !good && sw.ElapsedMilliseconds < 20000; Thread.Sleep(200))
                {
                    (text, int x) = ReadScreen(running[i].Id);
                    good = cases[i].Expect(text, x);
                }
                Check(cases[i].What, good, text);
            }
        }
        finally
        {
            foreach (var p in running) { try { p.Kill(); } catch { } p.Dispose(); }
            File.Delete(marker);
        }

        File.WriteAllText(outFile, log.ToString());
        return ok ? 0 : 1;
    }

    /// <summary>
    /// "--selftest-wt &lt;bestand&gt;": opent kort twee zichtbare Terminal-vensters, zonder administratorrechten maar verder met
    /// dezelfde opdrachtregel. Het command schrijft zijn uitvoer weg en sluit het venster.
    /// </summary>
    public static int RunWindowsTerminal(string outFile)
    {
        string dir = Path.Combine(Path.GetTempPath(), "rcw-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string a = Path.Combine(dir, "a.txt"), b = Path.Combine(dir, "b.txt");
        const string text = "a;b \"c d\" $HOME \\\" %TEMP% é";
        var log = new StringBuilder();
        bool ok = true;
        void Check(string what, bool cond) { log.AppendLine($"{(cond ? "OK  " : "MIS ")}  {what}"); ok &= cond; }
        string Wait(string file)
        {
            for (var sw = Stopwatch.StartNew(); sw.ElapsedMilliseconds < 25000; Thread.Sleep(200))
                try { if (File.Exists(file)) return File.ReadAllText(file); } catch (IOException) { }
            return "";
        }
        try
        {
            Check("Administrator gebruikt Terminal op deze pc", TerminalLauncher.StartInfo("x", true, false).FileName.EndsWith("wt.exe"));
            Check("Gewoon venster blijft via Windows gaan", App.IsElevated || TerminalLauncher.StartInfo("x", false, false).FileName.EndsWith("powershell.exe"));

            Process.Start(TerminalLauncher.StartInfo($"[IO.File]::WriteAllText({TerminalLauncher.Quote(a)}, {TerminalLauncher.Quote(text)} + \"|$env:WT_SESSION|$PWD\"); exit", false, true, terminal: true))?.Dispose();
            var parts = Wait(a).Split('|');
            Check("Uitvoeren in Terminal, tekens blijven gelijk", parts[0] == text);
            Check("Draait echt in Windows Terminal", parts.Length == 3 && parts[1].Length > 0);
            Check("Start in de gebruikersmap", parts.Length == 3 && parts[2] == Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

            // Klaarzetten: hetzelfde OnIdle-mechanisme, dat hier de invoerregel terugleest in plaats van te wachten op Enter.
            string probe = $"$l = $null; $n = 0; [Microsoft.PowerShell.PSConsoleReadLine]::GetBufferState([ref]$l, [ref]$n); [IO.File]::WriteAllText({TerminalLauncher.Quote(b)}, \"$l|$n\"); [Environment]::Exit(0)";
            var psi = TerminalLauncher.StartInfo("mstsc /v:{cursor}; echo \"a b\"", false, false, terminal: true);
            string script = Encoding.Unicode.GetString(Convert.FromBase64String(psi.ArgumentList[^1])).Replace("SetCursorPosition(9)", "SetCursorPosition(9); " + probe);
            psi.ArgumentList[^1] = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            Process.Start(psi)?.Dispose();
            Check("Klaarzetten in Terminal, cursor op de juiste plek", Wait(b) == "mstsc /v:; echo \"a b\"|9");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
        File.WriteAllText(outFile, log.ToString());
        return ok ? 0 : 1;
    }

    static string Line(string text, string containing) => text.Split('\n').FirstOrDefault(l => l.Contains(containing)) ?? "";

    [StructLayout(LayoutKind.Sequential)]
    struct BufferInfo { public short SizeX, SizeY, CursorX, CursorY; public ushort Attr; public short L, T, R, B, MaxX, MaxY; }

    [DllImport("kernel32.dll")] static extern bool AttachConsole(uint pid);
    [DllImport("kernel32.dll")] static extern bool FreeConsole();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr template);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool ReadConsoleOutputCharacter(IntPtr h, [Out] char[] buf, uint len, uint coord, out uint read);
    [DllImport("kernel32.dll")] static extern bool GetConsoleScreenBufferInfo(IntPtr h, out BufferInfo info);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    static (string Text, int CursorX) ReadScreen(int pid)
    {
        if (!AttachConsole((uint)pid)) return ("", -1);
        try
        {
            IntPtr h = CreateFile("CONOUT$", 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (!GetConsoleScreenBufferInfo(h, out var info)) return ("", -1);
            var sb = new StringBuilder();
            for (int y = 0; y < Math.Min(info.SizeY, info.CursorY + 4); y++)
            {
                var row = new char[info.SizeX];
                ReadConsoleOutputCharacter(h, row, (uint)row.Length, (uint)y << 16, out uint n);
                sb.Append(new string(row, 0, (int)n).TrimEnd()).Append('\n');
            }
            CloseHandle(h);
            return (sb.ToString(), info.CursorX);
        }
        finally { FreeConsole(); }
    }
}
