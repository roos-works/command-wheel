using System;
using System.Collections.Generic;
using System.Windows.Input;
using System.Windows.Interop;

namespace CommandWiel;

/// <summary>Een toetscombinatie, als tekst opgeslagen als bv. "Ctrl+Alt+Space".</summary>
public readonly record struct Hotkey(ModifierKeys Modifiers, Key Key)
{
    public bool IsValid =>
        Key != Key.None && !IsModifierKey(Key) &&
        (Modifiers != ModifierKeys.None || (Key >= Key.F1 && Key <= Key.F24));

    /// <summary>Voor de annuleer-sneltoets mag ook een losse Esc of Pause: die is alleen tijdens het typen actief.</summary>
    public bool IsValidCancel => IsValid || (Modifiers == ModifierKeys.None && Key is Key.Escape or Key.Pause);

    public uint Vk => (uint)KeyInterop.VirtualKeyFromKey(Key);

    public static bool IsModifierKey(Key k) => k is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
        or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.System;

    public override string ToString() => Format(Modifiers, Key);

    public static string Format(ModifierKeys mods, Key key)
    {
        var parts = new List<string>();
        if (mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (mods.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (mods.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        if (key != Key.None) parts.Add(KeyName(key));
        return string.Join("+", parts);
    }

    static string KeyName(Key k) => k switch
    {
        >= Key.D0 and <= Key.D9 => ((int)(k - Key.D0)).ToString(),
        Key.Oem3 => "`",
        Key.OemMinus => "-",
        Key.OemPlus => "=",
        Key.OemComma => ",",
        Key.OemPeriod => ".",
        Key.Oem2 => "/",
        Key.Oem5 => "\\",
        Key.Oem1 => ";",
        Key.Oem7 => "'",
        Key.Oem4 => "[",
        Key.Oem6 => "]",
        Key.Return => "Enter",
        Key.Next => "PageDown",
        Key.Prior => "PageUp",
        Key.Back => "Backspace",
        Key.Capital => "CapsLock",
        Key.Escape => "Esc",
        _ => k.ToString(),
    };

    static readonly Dictionary<string, Key> Specials = new(StringComparer.OrdinalIgnoreCase)
    {
        ["`"] = Key.Oem3, ["-"] = Key.OemMinus, ["="] = Key.OemPlus, [","] = Key.OemComma, ["."] = Key.OemPeriod,
        ["/"] = Key.Oem2, ["\\"] = Key.Oem5, [";"] = Key.Oem1, ["'"] = Key.Oem7, ["["] = Key.Oem4, ["]"] = Key.Oem6,
        ["Enter"] = Key.Return, ["PageDown"] = Key.Next, ["PageUp"] = Key.Prior, ["Backspace"] = Key.Back,
        ["CapsLock"] = Key.Capital, ["Spatie"] = Key.Space, ["Esc"] = Key.Escape,
    };

    public static bool TryParseCancel(string? text, out Hotkey hotkey)
    {
        TryParse(text, out hotkey);
        return hotkey.IsValidCancel;
    }

    public static bool TryParse(string? text, out Hotkey hotkey)
    {
        hotkey = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var mods = ModifierKeys.None;
        Key key = Key.None;
        // "+" als laatste toets mag niet stuk gaan bij splitsen: we splitsen alleen op '+' tussen tokens.
        var tokens = text.Split('+', StringSplitOptions.TrimEntries);
        for (int i = 0; i < tokens.Length; i++)
        {
            string t = tokens[i];
            if (t.Length == 0) continue;
            switch (t.ToLowerInvariant())
            {
                case "ctrl": case "control": mods |= ModifierKeys.Control; continue;
                case "alt": mods |= ModifierKeys.Alt; continue;
                case "shift": mods |= ModifierKeys.Shift; continue;
                case "win": case "windows": mods |= ModifierKeys.Windows; continue;
            }
            if (t.Length == 1 && char.IsDigit(t[0])) key = Key.D0 + (t[0] - '0');
            else if (Specials.TryGetValue(t, out var sk)) key = sk;
            else if (Enum.TryParse(t, true, out Key k)) key = k;
            else return false;
        }
        hotkey = new Hotkey(mods, key);
        return hotkey.IsValid;
    }
}

/// <summary>Registreert één globale sneltoets via een onzichtbaar message-only venster.</summary>
internal sealed class HotkeyManager : IDisposable
{
    const int Id = 0xC0DE;
    readonly HwndSource _source;
    bool _registered;

    public event Action? Pressed;

    public HotkeyManager()
    {
        var p = new HwndSourceParameters("Roos Works Command WheelHotkey")
        {
            ParentWindow = new IntPtr(-3), // HWND_MESSAGE
            WindowStyle = 0,
        };
        _source = new HwndSource(p);
        _source.AddHook(WndProc);
    }

    public bool Register(Hotkey hk)
    {
        Unregister();
        if (!hk.IsValid) return false;
        _registered = Native.RegisterHotKey(_source.Handle, Id, (uint)hk.Modifiers | Native.MOD_NOREPEAT, hk.Vk);
        return _registered;
    }

    public void Unregister()
    {
        if (!_registered) return;
        Native.UnregisterHotKey(_source.Handle, Id);
        _registered = false;
    }

    // ---- Sneltoetsen per command -------------------------------------------------------

    const int CommandIdBase = 0xD000;
    readonly List<int> _commandIds = new();

    /// <summary>Wordt aangeroepen met de index uit de lijst die aan RegisterCommands is gegeven.</summary>
    public event Action<int>? CommandPressed;

    /// <summary>
    /// Registreert sneltoetsen voor commands. Geeft per index terug of het gelukt is
    /// (mislukt = al in gebruik door Windows of een ander programma, of ongeldig).
    /// </summary>
    public bool[] RegisterCommands(IReadOnlyList<Hotkey> hotkeys)
    {
        UnregisterCommands();
        var ok = new bool[hotkeys.Count];
        for (int i = 0; i < hotkeys.Count && i < 0x1000; i++)
        {
            int id = CommandIdBase + i;
            var hk = hotkeys[i];
            ok[i] = hk.IsValid && Native.RegisterHotKey(_source.Handle, id, (uint)hk.Modifiers | Native.MOD_NOREPEAT, hk.Vk);
            if (ok[i]) _commandIds.Add(id);
        }
        return ok;
    }

    public void UnregisterCommands()
    {
        foreach (int id in _commandIds) Native.UnregisterHotKey(_source.Handle, id);
        _commandIds.Clear();
    }

    IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != Native.WM_HOTKEY) return IntPtr.Zero;
        int id = wParam.ToInt32();
        if (id == Id)
        {
            handled = true;
            Pressed?.Invoke();
        }
        else if (id >= CommandIdBase && id < CommandIdBase + 0x1000)
        {
            handled = true;
            CommandPressed?.Invoke(id - CommandIdBase);
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        Unregister();
        UnregisterCommands();
        _source.Dispose();
    }
}
