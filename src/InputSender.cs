using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace CommandWiel;

/// <summary>Zet het vorige venster terug op de voorgrond en typt of plakt daar het command.</summary>
internal static class InputSender
{
    const ushort VK_RETURN = 0x0D, VK_CONTROL = 0x11, VK_LEFT = 0x25, VK_V = 0x56, VK_MASK = 0xE8;
    static readonly int[] ModifierVks = { 0x10, 0x11, 0x12, 0x5B, 0x5C };
    static readonly ushort[] SideModifierVks = { 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0x5B, 0x5C };

    /// <summary>Klikt (namens de gebruiker) op een schermpunt, zodat dat venster/veld de focus krijgt.</summary>
    public static async Task ClickAtAsync(Native.POINT p)
    {
        Native.SetCursorPos(p.X, p.Y);
        await Task.Delay(30);
        var inputs = new List<Native.INPUT>
        {
            new() { type = Native.INPUT_MOUSE, U = new Native.InputUnion { mi = new Native.MOUSEINPUT { dwFlags = Native.MOUSEEVENTF_LEFTDOWN } } },
            new() { type = Native.INPUT_MOUSE, U = new Native.InputUnion { mi = new Native.MOUSEINPUT { dwFlags = Native.MOUSEEVENTF_LEFTUP } } },
        };
        Send(inputs);
        await Task.Delay(150);
    }

    /// <summary>Is er een typactie bezig? (Dan geen tweede starten: de teksten zouden door elkaar lopen.)</summary>
    public static bool IsBusy { get; private set; }

    /// <param name="data">Standaardtekst: wat er op het klembord komt, met opmaak. Alleen gebruikt bij de methode Klembord.</param>
    /// <summary>Typt/plakt de tekst. Geeft false terug als de gebruiker het typen met de annuleer-sneltoets heeft gestopt.</summary>
    public static async Task<bool> SendAsync(IntPtr target, string command, bool enter, PasteMethod method,
        bool interpretCursor, TypingSpeed speed, Hotkey cancel, System.Windows.DataObject? data = null)
    {
        IsBusy = true;
        try { return await SendCoreAsync(target, command, enter, method, interpretCursor, speed, cancel, data); }
        finally { IsBusy = false; }
    }

    /// <summary>"Typen" gaat in blokken van deze grootte, zodat ook een lange tekst te annuleren is.</summary>
    const int TypeChunk = 200;

    static async Task<bool> SendCoreAsync(IntPtr target, string command, bool enter, PasteMethod method,
        bool interpretCursor, TypingSpeed speed, Hotkey cancel, System.Windows.DataObject? data)
    {
        string text = command.Replace("\r\n", "\n").Replace("\r", "\n");
        int cursorBack = 0;
        int marker = interpretCursor ? text.IndexOf("{cursor}", StringComparison.OrdinalIgnoreCase) : -1;
        if (marker >= 0)
        {
            text = text.Remove(marker, "{cursor}".Length);
            cursorBack = text.Length - marker;
            enter = false;
        }

        // Wachten tot de gebruiker de sneltoets (Ctrl/Alt/Shift/Win) heeft losgelaten.
        var sw = Stopwatch.StartNew();
        while (AnyModifierDown() && sw.ElapsedMilliseconds < 1500) await Task.Delay(15);
        if (AnyModifierDown()) ReleaseModifiers();

        if (target != IntPtr.Zero && Native.IsWindow(target))
        {
            FocusWindow(target);
            await Task.Delay(80);
        }

        if (method == PasteMethod.Keyboard)
        {
            bool caps = (Native.GetKeyState(0x14) & 1) != 0;
            using var guard = new TypingGuard(cancel);
            bool completed = await Task.Run(() => KeyboardEmulator.Type(target, text, speed, cursorBack, enter, caps, guard));
            if (!completed) MaskModifiers(cancel);
            return completed;
        }

        if (method == PasteMethod.Clipboard) await PasteViaClipboardAsync(text, data);
        else if (text.Length <= TypeChunk) Send(TypeInputs(text));
        else
        {
            using var guard = new TypingGuard(cancel);
            bool completed = await Task.Run(() => TypeInChunks(text, guard));
            if (!completed)
            {
                MaskModifiers(cancel);
                return false;
            }
        }

        if (cursorBack > 0)
        {
            await Task.Delay(method == PasteMethod.Clipboard ? 60 : 20);
            var inputs = new List<Native.INPUT>();
            for (int i = 0; i < cursorBack; i++) AddKey(inputs, VK_LEFT, extended: true);
            Send(inputs);
        }

        if (enter)
        {
            await Task.Delay(method == PasteMethod.Clipboard ? 60 : 25);
            var inputs = new List<Native.INPUT>();
            AddKey(inputs, VK_RETURN);
            Send(inputs);
        }
        return true;
    }

    internal static bool TypeInChunks(string text, TypingGuard guard)
    {
        for (int i = 0; i < text.Length; i += TypeChunk)
        {
            if (!guard.WaitUntilClear()) return false;
            Send(TypeInputs(text.Substring(i, Math.Min(TypeChunk, text.Length - i))));
            System.Threading.Thread.Sleep(15);
        }
        return !guard.Cancelled;
    }

    /// <summary>Voorkomt dat het loslaten van Win of Alt na de annuleer-sneltoets het Startmenu of een menubalk opent.</summary>
    static void MaskModifiers(Hotkey cancel)
    {
        if ((cancel.Modifiers & (System.Windows.Input.ModifierKeys.Windows | System.Windows.Input.ModifierKeys.Alt)) == 0) return;
        var inputs = new List<Native.INPUT>();
        AddKey(inputs, VK_MASK);
        Send(inputs);
    }

    internal static bool AnyModifierDown()
    {
        foreach (int vk in ModifierVks) if (Native.IsKeyDown(vk)) return true;
        return false;
    }

    static void ReleaseModifiers()
    {
        var inputs = new List<Native.INPUT>();
        // "Masker"-toets voorkomt dat het loslaten van Win/Alt het Startmenu of een menubalk opent.
        AddKey(inputs, VK_MASK);
        foreach (ushort vk in SideModifierVks)
            if (Native.IsKeyDown(vk)) inputs.Add(Key(vk, Native.KEYEVENTF_KEYUP));
        Send(inputs);
    }

    static void FocusWindow(IntPtr hwnd)
    {
        if (Native.IsIconic(hwnd)) Native.ShowWindow(hwnd, 9 /* SW_RESTORE */);
        if (Native.GetForegroundWindow() == hwnd) return;

        uint me = Native.GetCurrentThreadId();
        uint fg = Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out _);
        bool attached = fg != 0 && fg != me && Native.AttachThreadInput(me, fg, true);
        try
        {
            Native.SetForegroundWindow(hwnd);
            Native.BringWindowToTop(hwnd);
        }
        finally
        {
            if (attached) Native.AttachThreadInput(me, fg, false);
        }
    }

    static List<Native.INPUT> TypeInputs(string text)
    {
        var inputs = new List<Native.INPUT>(text.Length * 2);
        foreach (char ch in text)
        {
            if (ch == '\n') { AddKey(inputs, VK_RETURN); continue; }
            inputs.Add(Unicode(ch, 0));
            inputs.Add(Unicode(ch, Native.KEYEVENTF_KEYUP));
        }
        return inputs;
    }

    static async Task PasteViaClipboardAsync(string text, System.Windows.DataObject? data)
    {
        string? previous = null;
        try { if (System.Windows.Clipboard.ContainsText()) previous = System.Windows.Clipboard.GetText(); } catch { }

        if (!await TrySetClipboardAsync(data ?? (object)text))
        {
            // Een standaardtekst nooit ongevraagd typen: elke nieuwe regel is dan een Enter, en die verstuurt in een chat het bericht.
            if (data != null) throw new InvalidOperationException(L.T("Het klembord is in gebruik door een ander programma. Probeer het opnieuw."));
            Send(TypeInputs(text)); // klembord bezet: dan maar typen
            return;
        }
        await Task.Delay(30);

        var inputs = new List<Native.INPUT>
        {
            Key(VK_CONTROL, 0), Key(VK_V, 0), Key(VK_V, Native.KEYEVENTF_KEYUP), Key(VK_CONTROL, Native.KEYEVENTF_KEYUP),
        };
        Send(inputs);

        await Task.Delay(data != null ? 1000 : 400); // Outlook en Word halen de tekst soms pas later op
        if (previous != null) await TrySetClipboardAsync(previous);
    }

    static async Task<bool> TrySetClipboardAsync(object data)
    {
        for (int i = 0; i < 10; i++)
        {
            try { System.Windows.Clipboard.SetDataObject(data, true); return true; }
            catch (COMException) { await Task.Delay(30); }
        }
        return false;
    }

    static void AddKey(List<Native.INPUT> list, ushort vk, bool extended = false)
    {
        uint ext = extended ? Native.KEYEVENTF_EXTENDEDKEY : 0;
        list.Add(Key(vk, ext));
        list.Add(Key(vk, ext | Native.KEYEVENTF_KEYUP));
    }

    static Native.INPUT Key(ushort vk, uint flags) => new()
    {
        type = Native.INPUT_KEYBOARD,
        U = new Native.InputUnion { ki = new Native.KEYBDINPUT { wVk = vk, dwFlags = flags, dwExtraInfo = TypingGuard.OwnInput } },
    };

    internal static Native.INPUT Unicode(char ch, uint flags) => new()
    {
        type = Native.INPUT_KEYBOARD,
        U = new Native.InputUnion { ki = new Native.KEYBDINPUT { wScan = ch, dwFlags = Native.KEYEVENTF_UNICODE | flags, dwExtraInfo = TypingGuard.OwnInput } },
    };

    /// <summary>Alleen voor de zelftest: vangt invoer op in plaats van die naar Windows te sturen.</summary>
    internal static Action<List<Native.INPUT>>? TestSink;

    internal static void Send(List<Native.INPUT> inputs)
    {
        if (inputs.Count == 0) return;
        if (TestSink != null) { TestSink(inputs); return; }
        Native.SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<Native.INPUT>());
    }
}
