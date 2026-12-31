using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using WinForms = System.Windows.Forms;

namespace CommandWiel;

internal static class AppIcon
{
    static Stream Open() => typeof(AppIcon).Assembly.GetManifestResourceStream("wheel.ico")
                            ?? throw new InvalidOperationException("wheel.ico ontbreekt");

    public static System.Drawing.Icon Tray()
    {
        using var s = Open();
        return new System.Drawing.Icon(s, WinForms.SystemInformation.SmallIconSize);
    }

    public static BitmapFrame Wpf()
    {
        using var s = Open();
        var ms = new MemoryStream();
        s.CopyTo(ms);
        ms.Position = 0;
        return BitmapFrame.Create(ms, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
    }

    /// <summary>Grootste formaat uit het icoon (scherp op grote afbeeldingen).</summary>
    public static BitmapSource Large()
    {
        using var s = Open();
        var decoder = new IconBitmapDecoder(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        BitmapFrame best = decoder.Frames[0];
        foreach (var f in decoder.Frames) if (f.PixelWidth > best.PixelWidth) best = f;
        return best;
    }
}

/// <summary>Icoon in het systeemvak met menu.</summary>
internal sealed class TrayIcon : IDisposable
{
    readonly WinForms.NotifyIcon _icon;

    readonly App _app;

    public TrayIcon(App app)
    {
        _app = app;
        _icon = new WinForms.NotifyIcon { Icon = AppIcon.Tray(), Text = "Roos Works Command Wheel" };
        _icon.Visible = true;
        _icon.MouseUp += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Left) app.ShowSettings();
            else if (e.Button == WinForms.MouseButtons.Right) BuildMenu(app).IsOpen = true;
        };
    }

    /// <summary>Menu in de vormgeving van de vensters (zie Ui.cs). Wordt bij elke keer openen gemaakt, dus altijd in de huidige taal.</summary>
    public static ContextMenu BuildMenu(App app)
    {
        var menu = new ContextMenu { Placement = PlacementMode.MousePoint };
        void Add(string text, Action run, bool enabled = true)
        {
            var i = new MenuItem { Header = text, IsEnabled = enabled };
            i.Click += (_, _) => run();
            menu.Items.Add(i);
        }
        Add(L.T("Instellingen…"), app.ShowSettings);
        Add(L.T("Commands bewerken…"), () => app.EditCommands());
        menu.Items.Add(new Separator());
        Add(L.T("Opnieuw starten als administrator"), () => app.RestartAsAdmin(), !App.IsElevated);
        menu.Items.Add(new Separator());
        Add(L.T("About…"), () => app.ShowAbout());
        Add(L.T("Afsluiten"), () => app.Shutdown());
        // Zonder dit blijft het menu open als je ergens anders klikt.
        menu.Opened += (_, _) => { if (PresentationSource.FromVisual(menu) is HwndSource h) Native.SetForegroundWindow(h.Handle); };
        return menu;
    }

    /// <summary>Alleen voor --selftest-language.</summary>
    internal string MenuText => (string)((MenuItem)BuildMenu(_app).Items[0]).Header;

    public void Update(Hotkey hk)
    {
        string text = $"Roos Works Command Wheel – {hk}" + (App.IsElevated ? " (admin)" : "");
        _icon.Text = text.Length > 63 ? text[..63] : text;
    }

    public void Notify(string title, string text, bool warning = false) =>
        _icon.ShowBalloonTip(5000, title, text, warning ? WinForms.ToolTipIcon.Warning : WinForms.ToolTipIcon.Info);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
