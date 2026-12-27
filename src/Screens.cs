using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace CommandWiel;

/// <summary>Een aangesloten beeldscherm. Id blijft gelijk na herstarten, de Windows-naam (\\.\DISPLAY5) niet altijd.</summary>
internal sealed record ScreenInfo(IntPtr Handle, string Id, bool Primary, Native.RECT Bounds)
{
    public int Width => Bounds.Right - Bounds.Left;
    public int Height => Bounds.Bottom - Bounds.Top;
    public Native.POINT Center => new() { X = Bounds.Left + Width / 2, Y = Bounds.Top + Height / 2 };
}

/// <summary>Aangesloten beeldschermen en de keuze op welk scherm het wiel opent.</summary>
internal static class Screens
{
    /// <summary>Waarden van AppSettings.WheelScreen; elke andere waarde is de Id van een beeldscherm.</summary>
    public const string Mouse = "mouse", Primary = "primary";

    /// <summary>Primair scherm eerst, daarna van links naar rechts.</summary>
    public static List<ScreenInfo> All()
    {
        var list = new List<ScreenInfo>();
        EnumMonitors((h, _) =>
        {
            var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            if (!GetMonitorInfo(h, ref mi)) return;
            var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            string id = EnumDisplayDevices(mi.szDevice, 0, ref dd, 1 /* EDD_GET_DEVICE_INTERFACE_NAME */) && dd.DeviceID.Length > 0
                ? dd.DeviceID : mi.szDevice;
            list.Add(new ScreenInfo(h, id, (mi.dwFlags & 1) != 0, mi.rcMonitor));
        });
        return list.OrderByDescending(s => s.Primary).ThenBy(s => s.Bounds.Left).ThenBy(s => s.Bounds.Top).ToList();
    }

    /// <summary>Per scherm het deel zonder taakbalk.</summary>
    public static List<Native.RECT> WorkAreas()
    {
        var list = new List<Native.RECT>();
        EnumMonitors((h, _) =>
        {
            var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            if (GetMonitorInfo(h, ref mi)) list.Add(mi.rcWork);
        });
        return list;
    }

    /// <summary>Het punt waar het midden van het wiel moet komen: bij de muis, of midden op het gekozen scherm.</summary>
    public static Native.POINT OpenAt(string setting, Native.POINT cursor)
    {
        if (setting == Mouse) return cursor;
        var all = All();
        // Niet (meer) aangesloten: dan het primaire scherm.
        var screen = all.FirstOrDefault(s => s.Id == setting) ?? all.FirstOrDefault(s => s.Primary);
        return screen?.Center ?? cursor;
    }

    /// <summary>Keuzes voor de instellingen, met de waarde die bewaard wordt.</summary>
    public static List<(string Value, string Text)> Choices(string current)
    {
        var all = All();
        var list = new List<(string Value, string Text)> { (Mouse, L.T("Bij de muis")) };
        var primary = all.FirstOrDefault(s => s.Primary);
        list.Add((Primary, L.T("Primair scherm") + (primary == null ? "" : $" ({primary.Width} × {primary.Height})")));
        string[] rank = { L.T("Tweede"), L.T("Derde"), L.T("Vierde"), L.T("Vijfde"), L.T("Zesde") };
        int i = 0;
        foreach (var s in all.Where(s => !s.Primary))
        {
            string name = i < rank.Length ? L.F($"{rank[i]} scherm") : L.F($"Scherm {i + 2}");
            list.Add((s.Id, $"{name} ({(primary == null ? "" : Side(s.Bounds, primary.Bounds) + ", ")}{s.Width} × {s.Height})"));
            i++;
        }
        if (list.All(c => c.Value != current)) list.Add((current, L.T("Gekozen scherm (nu niet aangesloten)")));
        return list;
    }

    /// <summary>Ligging ten opzichte van het primaire scherm.</summary>
    static string Side(Native.RECT s, Native.RECT p) =>
        s.Right <= p.Left ? L.T("links") : s.Left >= p.Right ? L.T("rechts") : s.Bottom <= p.Top ? L.T("boven") : L.T("onder");

    static void EnumMonitors(Action<IntPtr, Native.RECT> add) =>
        Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr dc, ref Native.RECT rc, IntPtr d) => { add(h, rc); return true; }, IntPtr.Zero);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MONITORINFOEX
    {
        public int cbSize;
        public Native.RECT rcMonitor, rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public uint StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr hMon, ref MONITORINFOEX mi);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string device, uint index, ref DISPLAY_DEVICE dd, uint flags);
}
