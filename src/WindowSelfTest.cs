using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;

namespace CommandWiel;

/// <summary>
/// Ontwikkelhulp: "--selftest-window &lt;bestand&gt;" controleert of vensters altijd binnen het scherm openen en te verplaatsen zijn.
/// De vensters zijn doorzichtig en pakken de focus niet. "Verplaatsen" zet de muis even op de titelbalk; daarna gaat hij terug.
/// </summary>
internal static class WindowSelfTest
{
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);

    public static int Run(string outFile)
    {
        var log = new StringBuilder();
        bool ok = true;
        void Check(string what, bool cond, string detail = "") { log.AppendLine($"{(cond ? "OK  " : "MIS ")}  {what}  {detail}"); ok &= cond; }
        try { RunChecks(Check); }
        catch (Exception ex) { log.AppendLine("FOUT  " + ex); ok = false; }
        File.WriteAllText(outFile, log.ToString());
        return ok ? 0 : 1;
    }

    static IntPtr ShowInvisible(Window w)
    {
        w.ShowActivated = false;
        w.ShowInTaskbar = false;
        w.SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(w).Handle;
            SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80000 /* WS_EX_LAYERED */);
            SetLayeredWindowAttributes(h, 0, 0, 2);
        };
        w.Show();
        PreviewRenderer.Pump(300);
        return new WindowInteropHelper(w).Handle;
    }

    static Native.RECT Rect(IntPtr h) { Native.GetWindowRect(h, out var r); return r; }
    static string R(Native.RECT r) => $"[{r.Left},{r.Top},{r.Right},{r.Bottom}]";

    static Native.RECT Work(Native.RECT r)
    {
        var mi = new Native.MONITORINFO { cbSize = Marshal.SizeOf<Native.MONITORINFO>() };
        Native.GetMonitorInfo(Native.MonitorFromPoint(new Native.POINT { X = (r.Left + r.Right) / 2, Y = (r.Top + r.Bottom) / 2 }, Native.MONITOR_DEFAULTTONEAREST), ref mi);
        return mi.rcWork;
    }

    static bool Inside(Native.RECT r)
    {
        var w = Work(r);
        return r.Left >= w.Left && r.Top >= w.Top && r.Right <= w.Right && r.Bottom <= w.Bottom;
    }

    /// <summary>Zoals rechtsklik in de taakbalk en "Verplaatsen", daarna drie keer pijl omlaag en Enter.</summary>
    static void MoveWithKeyboard(IntPtr h)
    {
        Native.GetCursorPos(out var cursor);
        _ = Task.Run(async () =>
        {
            await Task.Delay(150);
            for (int i = 0; i < 3; i++) { PostMessage(h, 0x100, (IntPtr)0x28, IntPtr.Zero); await Task.Delay(30); }
            PostMessage(h, 0x100, (IntPtr)0x0D, IntPtr.Zero);
            await Task.Delay(700);
            PostMessage(h, 0x1F /* WM_CANCELMODE */, IntPtr.Zero, IntPtr.Zero);
        });
        SendMessage(h, 0x112, (IntPtr)0xF010, IntPtr.Zero);
        Native.SetCursorPos(cursor.X, cursor.Y);
        PreviewRenderer.Pump(900);
    }

    static void RunChecks(Action<string, bool, string> check)
    {
        var app = new App();
        app.InitForPreview(new AppSettings(), DefaultCommands.Create());
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

        foreach (var (name, make) in new (string, Func<Window>)[] { ("Command-editor", () => new CommandEditorWindow(app)), ("Instellingen", () => new SettingsWindow(app)), ("Changelog", () => new ChangelogWindow { WindowStartupLocation = WindowStartupLocation.CenterScreen }) })
        {
            var normal = make();
            var h = ShowInvisible(normal);
            check(name + " opent binnen het scherm", Inside(Rect(h)), $"{R(Rect(h))} werkgebied {R(Work(Rect(h)))}");
            normal.Close();

            // Alsof het scherm veel te klein is
            var big = make();
            big.MinWidth = 4000; big.MinHeight = 3000; big.Width = 5000; big.Height = 4000;
            h = ShowInvisible(big);
            check(name + ", te groot voor het scherm", Inside(Rect(h)), $"{R(Rect(h))} werkgebied {R(Work(Rect(h)))}");
            big.Close();
        }

        var w = new CommandEditorWindow(app);
        var hwnd = ShowInvisible(w);
        var before = Rect(hwnd);
        MoveWithKeyboard(hwnd);
        check("Verplaatsen met de pijltjes werkt", Rect(hwnd).Top > before.Top, $"{R(before)} -> {R(Rect(hwnd))}");

        Native.SetWindowPos(hwnd, IntPtr.Zero, before.Left, Work(before).Top - 300, before.Right - before.Left, before.Bottom - before.Top, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        PreviewRenderer.Pump(60);
        before = Rect(hwnd);
        MoveWithKeyboard(hwnd);
        check("Verplaatsen haalt een titelbalk buiten beeld terug", Rect(hwnd).Top >= Work(Rect(hwnd)).Top, $"{R(before)} -> {R(Rect(hwnd))}");
        w.Close();
    }
}
