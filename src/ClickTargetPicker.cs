using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace CommandWiel;

/// <summary>
/// "Klik om te plakken" (zoals ClickPaste): legt over elke monitor een bijna-onzichtbaar venster met een
/// kruisdradencursor. De eerstvolgende linkerklik bepaalt waar het command naartoe gaat.
/// Rechtsklik, Esc of 20 seconden niets doen annuleert.
/// </summary>
internal static class ClickTargetPicker
{
    public static Task<Native.POINT?> PickAsync(string what)
    {
        var tcs = new TaskCompletionSource<Native.POINT?>();
        var overlays = new List<Window>();
        var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        bool done = false;

        void Complete(Native.POINT? result)
        {
            if (done) return;
            done = true;
            timeout.Stop();
            foreach (var w in overlays) w.Close();
            tcs.TrySetResult(result);
        }

        timeout.Tick += (_, _) => Complete(null);

        Native.GetCursorPos(out var cursor);
        foreach (var rc in Native.GetMonitorRects())
        {
            bool hasCursor = cursor.X >= rc.Left && cursor.X < rc.Right && cursor.Y >= rc.Top && cursor.Y < rc.Bottom;
            var w = CreateOverlay(rc, what, hasCursor);
            w.MouseLeftButtonUp += (_, _) =>
            {
                Native.GetCursorPos(out var p);
                Complete(p);
            };
            w.MouseRightButtonUp += (_, _) => Complete(null);
            w.KeyDown += (_, e) => { if (e.Key == Key.Escape) Complete(null); };
            overlays.Add(w);
        }
        foreach (var w in overlays) w.Show();
        // Het venster onder de muis krijgt de focus (voor Esc).
        foreach (var w in overlays)
            if (w.Tag is true) { w.Activate(); Native.SetForegroundWindow(new WindowInteropHelper(w).Handle); }
        timeout.Start();
        return tcs.Task;
    }

    static Window CreateOverlay(Native.RECT rc, string what, bool hasCursor)
    {
        var banner = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(235, 17, 24, 39)),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(18, 10, 18, 10),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 28, 0, 0),
            IsHitTestVisible = false,
            Child = new TextBlock
            {
                Foreground = Brushes.White,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 14,
                Text = L.F($"Klik op de plek waar \"{what}\" moet komen   ·   rechtsklik of Esc = annuleren"),
            },
        };

        var w = new Window
        {
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            Topmost = true,
            ShowActivated = hasCursor,
            Background = new SolidColorBrush(Color.FromArgb(18, 37, 99, 235)),
            Cursor = Cursors.Cross,
            Content = new Grid { Children = { banner } },
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -20000, Top = -20000, Width = 100, Height = 100,
            Tag = hasCursor,
        };
        w.SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(w).Handle;
            Native.SetWindowPos(hwnd, IntPtr.Zero, rc.Left + 40, rc.Top + 40, 100, 100, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            w.WindowState = WindowState.Maximized;
        };
        return w;
    }
}
