using System;
using System.Collections.Generic;
using System.Threading;

namespace CommandWiel;

/// <summary>
/// Toetsenbord-emulatie: typt tekst als losse toetsaanslagen met scancodes, precies zoals een fysiek
/// toetsenbord ze aanlevert (incl. Shift/AltGr en dode toetsen van de toetsenbordindeling van het doelvenster),
/// met instelbare snelheid en een kleine menselijke variatie. Werkt daardoor ook in RDP/VM-consoles,
/// iLO/iDRAC en programma's die geplakte of "Unicode"-invoer weigeren.
/// De annuleer-sneltoets (zie TypingGuard) stopt het typen tussen twee tekens in.
/// </summary>
internal static class KeyboardEmulator
{
    // (tijd tussen toetsen in ms, hoe lang een toets ingedrukt blijft, variatie)
    static readonly (int Interval, int Hold, double Jitter)[] Speeds =
    {
        (110, 35, 0.30), // Langzaam   ± 9 tekens/s
        (55, 20, 0.25),  // Normaal    ± 15 tekens/s
        (25, 10, 0.20),  // Snel       ± 30 tekens/s
        (10, 4, 0.10),   // Nog sneller± 70 tekens/s
        (2, 1, 0.0),     // Snelst
    };

    public static string[] SpeedNames => new[] { L.T("Langzaam"), L.T("Normaal"), L.T("Snel"), L.T("Nog sneller"), L.T("Snelst") };

    const ushort SC_LSHIFT = 0x2A, SC_LCTRL = 0x1D, SC_LALT = 0x38, SC_ENTER = 0x1C, SC_TAB = 0x0F,
                 SC_SPACE = 0x39, SC_LEFT = 0x4B;

    /// <returns>false als de gebruiker heeft geannuleerd.</returns>
    public static bool Type(IntPtr target, string text, TypingSpeed speed, int cursorBack, bool enter, bool capsLock, TypingGuard guard)
    {
        var (interval, hold, jitter) = Speeds[Math.Clamp((int)speed, 0, Speeds.Length - 1)];
        var rnd = new Random();
        IntPtr hkl = Native.GetKeyboardLayout(target != IntPtr.Zero ? Native.GetWindowThreadProcessId(target, out _) : 0);
        if (hkl == IntPtr.Zero) hkl = Native.GetKeyboardLayout(0);

        void Pause(int ms)
        {
            if (ms <= 0) return;
            double j = jitter > 0 ? 1 + (rnd.NextDouble() * 2 - 1) * jitter : 1;
            Thread.Sleep(Math.Max(1, (int)Math.Round(ms * j)));
        }

        Native.timeBeginPeriod(1); // nauwkeurige korte pauzes
        try
        {
            foreach (char ch in text)
            {
                if (!guard.WaitUntilClear()) return false;

                if (ch == '\n') Tap(SC_ENTER, false, hold, Pause);
                else if (ch == '\t') Tap(SC_TAB, false, hold, Pause);
                else TypeChar(ch, hkl, hold, capsLock, Pause);

                Pause(interval);
            }

            for (int i = 0; i < cursorBack; i++)
            {
                if (!guard.WaitUntilClear()) return false;
                Tap(SC_LEFT, true, hold, Pause);
                Pause(Math.Max(1, interval / 2));
            }

            if (enter)
            {
                Pause(interval + 20);
                if (!guard.WaitUntilClear()) return false;
                Tap(SC_ENTER, false, hold, Pause);
            }
            return !guard.Cancelled;
        }
        finally
        {
            Native.timeEndPeriod(1);
        }
    }

    static void TypeChar(char ch, IntPtr hkl, int hold, bool capsLock, Action<int> pause)
    {
        short vks = Native.VkKeyScanEx(ch, hkl);
        if (vks == -1)
        {
            // Teken bestaat niet op deze toetsenbordindeling: dan als Unicode versturen.
            InputSender.Send(new List<Native.INPUT> { InputSender.Unicode(ch, 0), InputSender.Unicode(ch, Native.KEYEVENTF_KEYUP) });
            return;
        }

        uint vk = (uint)(vks & 0xFF);
        int state = (vks >> 8) & 0xFF;
        uint sc = Native.MapVirtualKeyEx(vk, 4 /* MAPVK_VK_TO_VSC_EX */, hkl);
        ushort scan = (ushort)(sc & 0xFF);
        bool ext = (sc & 0xFF00) == 0xE000 || (sc & 0xFF00) == 0xE100;
        if (scan == 0)
        {
            InputSender.Send(new List<Native.INPUT> { InputSender.Unicode(ch, 0), InputSender.Unicode(ch, Native.KEYEVENTF_KEYUP) });
            return;
        }

        bool shift = (state & 1) != 0;
        if (capsLock && char.IsLetter(ch)) shift = !shift; // Caps Lock keert Shift om bij letters
        bool ctrl = (state & 2) != 0, alt = (state & 4) != 0; // Ctrl+Alt = AltGr

        if (shift) Key(SC_LSHIFT, false, false);
        if (ctrl) Key(SC_LCTRL, false, false);
        if (alt) Key(SC_LALT, false, false);
        if (shift || ctrl || alt) pause(Math.Max(1, hold / 2));

        Key(scan, ext, false);
        pause(hold);
        Key(scan, ext, true);

        if (alt) Key(SC_LALT, false, true);
        if (ctrl) Key(SC_LCTRL, false, true);
        if (shift) Key(SC_LSHIFT, false, true);

        // Dode toets (bv. ' " ` ~ ^ op US-Internationaal): met een spatie erachter komt het teken zelf.
        if (IsDeadKey(vk, scan, shift, ctrl, alt, hkl))
        {
            pause(Math.Max(1, hold / 2));
            Tap(SC_SPACE, false, hold, pause);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int ToUnicodeEx(uint vk, uint scan, byte[] state, System.Text.StringBuilder buf, int cch, uint flags, IntPtr hkl);

    /// <summary>Is deze toets (met deze Shift/Ctrl/Alt-stand) een dode toets op de indeling?</summary>
    static bool IsDeadKey(uint vk, uint scan, bool shift, bool ctrl, bool alt, IntPtr hkl)
    {
        var state = new byte[256];
        if (shift) state[0x10] = 0x80;
        if (ctrl) state[0x11] = 0x80;
        if (alt) state[0x12] = 0x80;
        var buf = new System.Text.StringBuilder(8);
        // flag 4: wijzigt de toetsenbordstatus van Windows niet (Windows 10 1607+)
        return ToUnicodeEx(vk, scan, state, buf, buf.Capacity, 4, hkl) < 0;
    }

    static void Tap(ushort scan, bool ext, int hold, Action<int> pause)
    {
        Key(scan, ext, false);
        pause(hold);
        Key(scan, ext, true);
    }

    static void Key(ushort scan, bool ext, bool up)
    {
        uint flags = Native.KEYEVENTF_SCANCODE;
        if (ext) flags |= Native.KEYEVENTF_EXTENDEDKEY;
        if (up) flags |= Native.KEYEVENTF_KEYUP;
        InputSender.Send(new List<Native.INPUT>
        {
            new()
            {
                type = Native.INPUT_KEYBOARD,
                U = new Native.InputUnion { ki = new Native.KEYBDINPUT { wScan = scan, dwFlags = flags, dwExtraInfo = TypingGuard.OwnInput } },
            },
        });
    }
}
