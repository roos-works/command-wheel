using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Threading;

namespace CommandWiel;

/// <summary>
/// Bewaakt één typactie: herkent de annuleer-sneltoets en houdt bij of de gebruiker zelf Ctrl/Alt/Shift/Win vasthoudt.
/// Gebruikt een toetsenbord-hook die alléén tijdens het typen actief is. Een gewone sneltoetsregistratie volstaat niet:
/// die werkt niet in een RDP-venster op volledig scherm en mist de toets zodra wij zelf net Shift indrukken.
/// Er wordt niets opgeslagen; alle andere toetsen gaan ongewijzigd door.
/// </summary>
internal sealed class TypingGuard : IDisposable
{
    /// <summary>Kenmerk op onze eigen toetsaanslagen, zodat we die van de gebruiker kunnen onderscheiden.</summary>
    public static readonly IntPtr OwnInput = new(0x52534857);

    readonly Hotkey _cancel;
    readonly uint _vk;
    readonly HookProc _proc; // referentie vasthouden: Windows roept deze aan
    volatile bool _cancelled, _swallowUntilUp;
    volatile int _heldModifiers; // bitmasker, zie ModifierBit
    IntPtr _hook;
    Dispatcher? _hookDispatcher;

    public TypingGuard(Hotkey cancel, bool installHook = true)
    {
        _cancel = cancel;
        _vk = cancel.Vk;
        _proc = OnHook;
        HookFailed = false;
        if (installHook) StartHook();
    }

    public bool HookFailed { get; private set; }

    public bool Cancelled => _cancelled || (HookFailed && Native.IsKeyDown((int)_vk));

    /// <summary>
    /// Wacht zolang de gebruiker zelf een Ctrl/Alt/Shift/Win-toets vasthoudt (anders zou bv. "c" Ctrl+C worden).
    /// Alleen aanroepen als wij zelf geen toets ingedrukt hebben. Geeft false terug als er geannuleerd is.
    /// </summary>
    public bool WaitUntilClear()
    {
        int idle = 0;
        while (_heldModifiers != 0 && !Cancelled)
        {
            // Loslaten gemist (bv. door het vergrendelscherm)? Dan na ± 0,1 s gewoon verdergaan.
            if (InputSender.AnyModifierDown()) idle = 0;
            else if (++idle > 20) { _heldModifiers = 0; break; }
            Thread.Sleep(5);
        }
        return !Cancelled;
    }

    // ---- Toetsen beoordelen ------------------------------------------------------------------

    /// <summary>Verwerkt één toetsgebeurtenis. Geeft true terug als de toets niet mag doorgaan naar het doelvenster.</summary>
    internal bool HandleKey(uint vk, bool up, IntPtr extraInfo)
    {
        if (extraInfo == OwnInput) return false;

        int bit = ModifierBit(vk);
        if (bit != 0)
        {
            if (up) _heldModifiers &= ~bit; else _heldModifiers |= bit;
            return false;
        }
        if (vk != _vk) return false;

        if (up)
        {
            bool swallow = _swallowUntilUp;
            _swallowUntilUp = false;
            return swallow;
        }
        if (_swallowUntilUp) return true; // toets wordt nog vastgehouden (herhaling)
        if (HeldModifiers() != _cancel.Modifiers) return false;
        _swallowUntilUp = true;
        _cancelled = true;
        return true;
    }

    static int ModifierBit(uint vk) => vk switch
    {
        0xA0 or 0x10 => 1, 0xA1 => 2,   // Shift links/rechts
        0xA2 or 0x11 => 4, 0xA3 => 8,   // Ctrl
        0xA4 or 0x12 => 16, 0xA5 => 32, // Alt
        0x5B => 64, 0x5C => 128,        // Win
        _ => 0,
    };

    ModifierKeys HeldModifiers()
    {
        int h = _heldModifiers;
        var m = ModifierKeys.None;
        if ((h & 3) != 0) m |= ModifierKeys.Shift;
        if ((h & 12) != 0) m |= ModifierKeys.Control;
        if ((h & 48) != 0) m |= ModifierKeys.Alt;
        if ((h & 192) != 0) m |= ModifierKeys.Windows;
        return m;
    }

    // ---- Hook ----------------------------------------------------------------------------------

    void StartHook()
    {
        // Eigen thread: zo blijft de hook snel reageren, ook als een venster van ons even bezig is.
        using var ready = new ManualResetEventSlim();
        var t = new Thread(() =>
        {
            _hookDispatcher = Dispatcher.CurrentDispatcher;
            _hook = SetWindowsHookEx(13 /* WH_KEYBOARD_LL */, _proc, GetModuleHandle(null), 0);
            HookFailed = _hook == IntPtr.Zero;
            ready.Set();
            if (HookFailed) return;
            Dispatcher.Run();
            UnhookWindowsHookEx(_hook);
        }) { IsBackground = true, Name = "TypingGuard" };
        t.Start();
        ready.Wait();
    }

    IntPtr OnHook(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            var k = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
            bool up = (int)wParam is 0x0101 or 0x0105; // WM_KEYUP / WM_SYSKEYUP
            if (HandleKey(k.vkCode, up, k.dwExtraInfo)) return 1;
        }
        return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
    }

    public void Dispose()
    {
        var d = _hookDispatcher;
        if (d == null || HookFailed) return;
        // Na annuleren blijven we actief tot de toets los is: anders komt de herhaling ervan alsnog in het doelvenster.
        Task.Run(() =>
        {
            var sw = Stopwatch.StartNew();
            while (_swallowUntilUp && sw.ElapsedMilliseconds < 3000) Thread.Sleep(10);
            d.InvokeShutdown();
        });
    }

    delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr dwExtraInfo; }

    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr hMod, uint threadId);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string? name);
}
