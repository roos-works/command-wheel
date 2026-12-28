using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;

namespace CommandWiel;

/// <summary>
/// Ontwikkelhulp: "Roos Works Command Wheel.exe --selftest &lt;bestand&gt;" test het typen en annuleren.
/// De getypte invoer wordt opgevangen en gaat niet naar Windows. Alleen voor de test van de echte hook wordt
/// één keer F24 verstuurd (een toets zonder functie, die de hook zelf tegenhoudt).
/// </summary>
internal static class SelfTest
{
    const uint VkEsc = 0x1B, VkCtrl = 0xA2, VkShift = 0xA0;

    public static int Run(string outFile)
    {
        var log = new StringBuilder();
        bool ok = true;
        void Check(string what, bool cond, string info = "")
        {
            log.AppendLine($"{(cond ? "OK  " : "MIS ")}  {what}{(info.Length > 0 ? "  [" + info + "]" : "")}");
            ok &= cond;
        }

        // ---- Sneltoetsen en instellingen
        Hotkey.TryParseCancel("Esc", out var esc);
        Check("Esc is geldig als annuleer-sneltoets", esc.Key == Key.Escape && esc.ToString() == "Esc");
        Check("Esc is niet geldig als wiel-sneltoets", !Hotkey.TryParse("Esc", out _));
        Check("Losse letter is niet geldig als annuleer-sneltoets", !Hotkey.TryParseCancel("A", out _));
        Check("Ctrl+Shift+X blijft gelijk na opslaan en laden",
            Hotkey.TryParseCancel("Ctrl+Shift+X", out var combo) && combo.ToString() == "Ctrl+Shift+X");

        var old = JsonSerializer.Deserialize<AppSettings>("{\"hotkey\":\"Ctrl+Shift+J\",\"theme\":\"Neon\"}", ConfigStore.Json)!;
        old.Normalize();
        Check("Instellingen van v1.6 krijgen de standaardwaarden", old.CancelHotkey == "Esc" && old.NeonColor == "Cyaan" && old.Hotkey == "Ctrl+Shift+J");
        old.CancelHotkey = "onzin"; old.NeonColor = "onzin"; old.Normalize();
        Check("Ongeldige waarden worden hersteld", old.CancelHotkey == "Esc" && old.NeonColor == "Cyaan");

        // ---- Herkennen van de annuleer-sneltoets
        var g = new TypingGuard(esc, installHook: false);
        Check("Eigen getypte toetsen annuleren niet", !g.HandleKey(VkEsc, false, TypingGuard.OwnInput) && !g.Cancelled);
        Check("Andere toetsen gaan gewoon door", !g.HandleKey(0x41, false, 0) && !g.Cancelled);
        Check("Esc annuleert en komt niet in het doelvenster", g.HandleKey(VkEsc, false, 0) && g.Cancelled);
        Check("Herhaling en loslaten van Esc ook tegengehouden", g.HandleKey(VkEsc, false, 0) && g.HandleKey(VkEsc, true, 0));

        g = new TypingGuard(combo, installHook: false);
        Check("X zonder Ctrl+Shift annuleert niet", !g.HandleKey(0x58, false, 0) && !g.Cancelled);
        g.HandleKey(VkCtrl, false, 0);
        Check("Ctrl+X annuleert niet", !g.HandleKey(0x58, false, 0) && !g.Cancelled);
        g.HandleKey(VkShift, false, 0);
        Check("Ctrl+Shift+X annuleert", g.HandleKey(0x58, false, 0) && g.Cancelled);

        // ---- Typen
        var sent = new List<Native.INPUT>();
        InputSender.TestSink = i => { lock (sent) sent.AddRange(i); };
        try
        {
            g = new TypingGuard(esc, installHook: false);
            bool done = KeyboardEmulator.Type(0, "ipconfig /all", TypingSpeed.Fastest, 0, enter: true, capsLock: false, g);
            Check("Korte tekst wordt afgemaakt, met Enter", done && sent[^1].U.ki.wScan == 0x1C && Balanced(sent));

            foreach (var speed in new[] { TypingSpeed.Slow, TypingSpeed.Normal, TypingSpeed.Fastest })
            {
                sent.Clear();
                g = new TypingGuard(esc, installHook: false);
                string text = string.Concat(Enumerable.Repeat("Hallo Wereld \"test\" ", 2000));
                var t = Task.Run(() => KeyboardEmulator.Type(0, text, speed, 0, enter: true, capsLock: false, g));
                Thread.Sleep(500);
                var sw = Stopwatch.StartNew();
                g.HandleKey(VkEsc, false, 0);
                bool stopped = t.Wait(2000);
                Check($"Lange tekst stopt na annuleren ({KeyboardEmulator.SpeedNames[(int)speed]})", stopped && !t.Result, $"na {sw.ElapsedMilliseconds} ms");
                Check("  geen toets blijft hangen en geen Enter verstuurd", Balanced(sent) && sent.All(i => i.U.ki.wScan != 0x1C), $"{sent.Count / 2} toetsen getypt");
            }

            sent.Clear();
            g = new TypingGuard(esc, installHook: false);
            var chunks = Task.Run(() => InputSender.TypeInChunks(new string('a', 100_000), g));
            Thread.Sleep(200);
            g.HandleKey(VkEsc, false, 0);
            Check("Methode 'Typen' stopt bij een lange tekst", chunks.Wait(1000) && !chunks.Result && sent.Count < 200_000, $"{sent.Count / 2} van 100000 tekens");

            sent.Clear();
            g = new TypingGuard(esc, installHook: false);
            Check("Methode 'Typen' maakt een lange tekst volledig af",
                InputSender.TypeInChunks(new string('b', 1234), g) && sent.Count == 2468 && Balanced(sent));
        }
        finally { InputSender.TestSink = null; }

        // ---- Standaardteksten
        static RichRun R(string t, bool b = false, bool i = false, bool u = false) => new() { Text = t, Bold = b, Italic = i, Underline = u };
        static RichParagraph P(RichList? l, params RichRun[] r) => new() { List = l, Runs = r.ToList() };
        static string J(object? o) => JsonSerializer.Serialize(o, ConfigStore.Json);
        var rich = new List<RichParagraph>
        {
            P(null, R("Beste "), R("{vraag:", b: true), R("Naam} é<&", b: true, i: true)), P(null), P(null, R("regel 1\nregel 2", u: true)),
            P(RichList.Bullet, R("a")), P(RichList.Bullet, R("b")), P(RichList.Number, R("een")), P(RichList.Number, R("twee")), P(null, R("Groet 😀")),
        };
        Check("Tekst zonder opmaak klopt", RichText.Plain(rich) == "Beste {vraag:Naam} é<&\n\nregel 1\nregel 2\n- a\n- b\n1. een\n2. twee\nGroet 😀", RichText.Plain(rich));
        Check("Tekstvak geeft dezelfde opmaak terug", J(RichText.FromDocument(RichText.ToDocument(rich))) == J(RichText.Clean(rich)), J(RichText.FromDocument(RichText.ToDocument(rich))));
        var filled = RichText.Fill(rich, _ => "Jan");
        Check("Invulveld dat half vet is wordt goed ingevuld", J(filled[0].Runs) == J(new[] { R("Beste "), R("Jan", b: true), R(" é<&", b: true, i: true) }), J(filled[0].Runs));
        string html = RichText.Html(filled);
        Check("HTML met opmaak, veilig gecodeerd", html.StartsWith("<p style=\"margin:0\">Beste <b>Jan</b><b><i> &#233;&lt;&amp;</i></b></p><p style=\"margin:0\">&nbsp;</p>") &&
            html.Contains("<u>regel 1<br>regel 2</u>") && html.Contains("<ul><li>a</li><li>b</li></ul><ol><li>een</li><li>twee</li></ol>"), html);
        string clip = RichText.ClipboardHtml("é😀<b>x</b>");
        byte[] bytes = Encoding.UTF8.GetBytes(clip);
        int Offset(string key) => int.Parse(clip.Substring(clip.IndexOf(key + ":", StringComparison.Ordinal) + key.Length + 1, 10));
        Check("Klembord-HTML wijst de juiste bytes aan", Encoding.UTF8.GetString(bytes[Offset("StartFragment")..Offset("EndFragment")]) == "é😀<b>x</b>" &&
            Encoding.UTF8.GetString(bytes[Offset("StartHTML")..Offset("EndHTML")]).StartsWith("<html>") && Offset("EndHTML") == bytes.Length, clip);
        var canned = new CommandItem { Label = "Groet", Action = CommandItem.TextAction, Rich = rich, Command = RichText.Plain(rich) };
        var data = RichText.ClipboardData(canned);
        Check("Klembord krijgt tekst en HTML", data.GetText().Contains("- a\r\n- b") && data.GetDataPresent(System.Windows.DataFormats.Html));
        Check("Zonder opmaak alleen gewone tekst", !RichText.ClipboardData(new CommandItem { Action = CommandItem.TextAction, Command = "x" }).GetDataPresent(System.Windows.DataFormats.Html));
        Check("Standaardtekst: klembord, geen Enter en geen rechtsklik", canned.UseMethod(PasteMethod.Type) == PasteMethod.Clipboard && !canned.PressesEnter(true) && !canned.CanRightClick && canned.IsExecutable);
        Check("Een command volgt de instellingen", new CommandItem { Command = "x" } is var c && c.UseMethod(PasteMethod.Type) == PasteMethod.Type && c.PressesEnter(true) && c.CanRightClick);
        string set = outFile + ".json";
        ConfigStore.ExportCommands(set, new() { canned });
        File.WriteAllText(set, File.ReadAllText(set).Replace("\"command\": \"Beste", "\"command\": \"Iets anders"));
        Check("Een aangepast bestand kan geen andere tekst tonen dan het plakt", ConfigStore.ParseCommandsFile(set)[0] is var read && read.Command == canned.Command && J(read.Rich) == J(RichText.Clean(rich)), read.Command ?? "");
        File.Delete(set);
        var opened = RichText.FromRtf(@"{\rtf1\ansi{\fonttbl{\f0 Arial;}}{\colortbl;\red255\green0\blue0;}\pard\f0\fs40\cf1 rood \b vet\b0\par}");
        Check("Plakken met opmaak: alleen wat we kennen blijft over", opened?[0].Runs is { Count: 2 } two && two[0].Text == "rood " && two[1] is { Text: "vet", Bold: true }, J(opened));

        // ---- Echte hook (F24)
        using (var real = new TypingGuard(new Hotkey(ModifierKeys.None, Key.F24)))
        {
            Check("Toetsenbord-hook start", !real.HookFailed);
            PressF24();
            var sw = Stopwatch.StartNew();
            while (!real.Cancelled && sw.ElapsedMilliseconds < 1000) Thread.Sleep(5);
            Check("Toets wordt via de echte hook herkend", real.Cancelled, $"na {sw.ElapsedMilliseconds} ms");
        }

        File.WriteAllText(outFile, log.ToString());
        return ok ? 0 : 1;
    }

    /// <summary>Is elke ingedrukte toets ook weer losgelaten?</summary>
    static bool Balanced(List<Native.INPUT> sent)
    {
        var down = new HashSet<(ushort, ushort)>();
        foreach (var i in sent)
        {
            var key = (i.U.ki.wVk, i.U.ki.wScan);
            if ((i.U.ki.dwFlags & Native.KEYEVENTF_KEYUP) != 0) { if (!down.Remove(key)) return false; }
            else down.Add(key);
        }
        return sent.Count > 0 && down.Count == 0;
    }

    static void PressF24()
    {
        Native.INPUT Key(uint flags) => new()
        {
            type = Native.INPUT_KEYBOARD, U = new Native.InputUnion { ki = new Native.KEYBDINPUT { wVk = 0x87, dwFlags = flags } },
        };
        var inputs = new[] { Key(0), Key(Native.KEYEVENTF_KEYUP) };
        Native.SendInput(2, inputs, Marshal.SizeOf<Native.INPUT>());
    }
}
