using System;
using System.IO;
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
        BuildMenu();
        _icon.Visible = true;
        _icon.MouseClick += (_, e) => { if (e.Button == WinForms.MouseButtons.Left) app.ShowSettings(); };
    }

    /// <summary>Menu in de huidige taal; ook na het wisselen van taal.</summary>
    public void BuildMenu()
    {
        var app = _app;
        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add(L.T("Instellingen…"), null, (_, _) => app.ShowSettings());
        menu.Items.Add(L.T("Commands bewerken…"), null, (_, _) => app.EditCommands());
        menu.Items.Add(new WinForms.ToolStripSeparator());
        var admin = menu.Items.Add(L.T("Opnieuw starten als administrator"), null, (_, _) => app.RestartAsAdmin());
        admin.Enabled = !App.IsElevated;
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(L.T("About…"), null, (_, _) => app.ShowAbout());
        menu.Items.Add(L.T("Afsluiten"), null, (_, _) => app.Shutdown());

        var old = _icon.ContextMenuStrip;
        _icon.ContextMenuStrip = menu;
        old?.Dispose();
    }

    /// <summary>Alleen voor --selftest-language.</summary>
    internal string MenuText => _icon.ContextMenuStrip!.Items[0].Text ?? "";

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
