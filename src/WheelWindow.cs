using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace CommandWiel;

/// <summary>
/// Schermvullend, transparant venster met het wiel bij de muis of midden op een gekozen scherm.
/// Slepen aan de middelste cirkel verplaatst het wiel, ook naar een ander scherm.
/// Selectie gaat op muisrichting (zoals een wapenwiel in games), klikken, cijfertoetsen of pijltjes.
/// </summary>
internal sealed class WheelWindow : Window
{
    readonly AppSettings _s;
    readonly Hotkey _hotkey;
    readonly WheelControl _wheel = new();
    readonly Canvas _canvas = new();
    readonly Stack<(IReadOnlyList<CommandItem> Items, string Title)> _stack = new();
    readonly DispatcherTimer _timer;
    readonly bool _test;

    readonly IReadOnlyList<CommandItem> _root;
    IReadOnlyList<CommandItem> _items;
    string? _query;
    /// <summary>Aantal zoekresultaten dat in het wiel staat.</summary>
    int _found;
    string _title = "Roos Works Command Wheel";
    Point _center;
    /// <summary>Gewenste plek van het midden van het wiel, in schermpixels.</summary>
    Native.POINT _anchor;
    IntPtr _monitor;
    /// <summary>Tijdens slepen: waar de muis het wiel vastpakte en waar het midden toen lag.</summary>
    (Native.POINT Cursor, Native.POINT Anchor)? _grab;
    bool _dragging, _moved;
    double _fit = 1;
    Native.POINT _lastCursor;
    bool _hold;
    bool _done;
    DateTime _openedAt;

    public CommandItem? Chosen { get; private set; }
    /// <summary>Gekozen met de rechtermuisknop: in een nieuw PowerShell-venster openen, of een programma als administrator.</summary>
    public bool TerminalRequested { get; private set; }
    /// <summary>Gebruiker klikte op het tandwiel: instellingen openen.</summary>
    public bool SettingsRequested { get; private set; }
    /// <summary>Gebruiker klikte op de moersleutel: command-editor openen.</summary>
    public bool EditorRequested { get; private set; }

    public WheelWindow(AppSettings s, WheelTheme theme, IReadOnlyList<CommandItem> root, Hotkey hotkey, bool test = false, CommandItem? lastUsed = null)
    {
        _s = s;
        _test = test;
        _hotkey = hotkey;
        _root = _items = root; // zoeken gaat altijd door de gewone set
        if (s.LastUsedFirst) _items = LastUsed.Arrange(root, lastUsed, s.SlotCount);
        _hold = s.SelectionMode == WheelSelectionMode.Hold;

        Title = "Roos Works Command Wheel";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = -20000; Top = -20000; Width = 100; Height = 100;
        // Bijna-transparant i.p.v. helemaal transparant, zodat klikken naast het wiel ook bij ons binnenkomen.
        Background = new SolidColorBrush(s.DimScreen ? theme.Backdrop : Color.FromArgb(1, 0, 0, 0));
        if (s.Animations || test) Opacity = 0;
        if (test) ShowActivated = false;

        _wheel.Configure(s, theme);
        _wheel.ClipboardPreview = App.GetClipboardText();
        _wheel.RenderTransformOrigin = new Point(0.5, 0.5);
        _canvas.Children.Add(_wheel);
        Content = _canvas;
        UpdateWheel();

        Native.GetCursorPos(out _lastCursor);
        _anchor = Screens.OpenAt(s.WheelScreen, _lastCursor);

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        SizeChanged += (_, _) => PlaceWheel();
        Deactivated += (_, _) => Finish(null);
        KeyDown += OnKeyDown;
        TextInput += (_, e) => { if (TypeText(e.Text)) e.Handled = true; };
        MouseDown += OnMouseDown;
        MouseUp += OnMouseUp;

        _timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(15) };
        _timer.Tick += (_, _) => Tick();
    }

    void OnSourceInitialized(object? sender, EventArgs e) =>
        CoverMonitor(Native.MonitorFromPoint(_anchor, Native.MONITOR_DEFAULTTONEAREST));

    /// <summary>Legt het venster precies over een heel scherm.</summary>
    void CoverMonitor(IntPtr monitor)
    {
        var mi = new Native.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFO>() };
        if (!Native.GetMonitorInfo(monitor, ref mi)) return;
        _monitor = monitor;
        var hwnd = new WindowInteropHelper(this).Handle;
        var r = mi.rcMonitor;
        // Twee keer: bij een scherm met een andere schaal past WPF de grootte na de eerste keer zelf nog aan.
        for (int i = 0; i < 2; i++)
            Native.SetWindowPos(hwnd, IntPtr.Zero, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
    }
    void OnLoaded(object? sender, RoutedEventArgs e)
    {
        PlaceWheel();
        _openedAt = DateTime.UtcNow;
        if (_test) return;

        if (_s.Animations)
        {
            var scale = new ScaleTransform(0.82, 0.82);
            _wheel.RenderTransform = scale;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var dur = TimeSpan.FromMilliseconds(140);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, dur) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, dur) { EasingFunction = ease });
            BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(110)));
        }

        Activate();
        Native.SetForegroundWindow(new WindowInteropHelper(this).Handle);
        Focus();
        _timer.Start();
    }

    void PlaceWheel()
    {
        if (PresentationSource.FromVisual(this) == null || ActualWidth < 200) return;
        Point p = PointFromScreen(new Point(_anchor.X, _anchor.Y));
        // Past het (automatisch vergrote) wiel niet op het scherm, dan verkleinen we het passend.
        double size = _wheel.WheelSize;
        _fit = Math.Min(1, Math.Min((ActualHeight - 24) / size, (ActualWidth - 24) / size));
        _wheel.LayoutTransform = _fit < 1 ? new ScaleTransform(_fit, _fit) : Transform.Identity;
        double half = size * _fit / 2;
        double x = Math.Clamp(p.X, half, Math.Max(half, ActualWidth - half));
        double y = Math.Clamp(p.Y, half, Math.Max(half, ActualHeight - half));
        Canvas.SetLeft(_wheel, x - half);
        Canvas.SetTop(_wheel, y - half);
        _center = new Point(x, y);

        if (_moved || _test) return;
        // Muis naar het midden van het wiel zetten, zodat de richting altijd vanaf het midden telt.
        Point screen = PointToScreen(_center);
        Native.SetCursorPos((int)Math.Round(screen.X), (int)Math.Round(screen.Y));
        Native.GetCursorPos(out _lastCursor);
    }

    // ---- Slepen ------------------------------------------------------------

    internal void BeginDrag(Native.POINT cursor)
    {
        Point c = PointToScreen(_center);
        _grab = (cursor, new Native.POINT { X = (int)Math.Round(c.X), Y = (int)Math.Round(c.Y) });
        _dragging = false;
    }

    internal void DragTo(Native.POINT cursor)
    {
        if (_grab is not { } g) return;
        int dx = cursor.X - g.Cursor.X, dy = cursor.Y - g.Cursor.Y;
        if (!_dragging && dx * dx + dy * dy < 6 * 6) return; // een klik met een trillende hand blijft een klik
        _dragging = _moved = true;
        _wheel.HoverIndex = -1;
        _wheel.HoverIcon = CenterIcon.None;
        _anchor = new Native.POINT { X = g.Anchor.X + dx, Y = g.Anchor.Y + dy };
        var monitor = Native.MonitorFromPoint(cursor, Native.MONITOR_DEFAULTTONEAREST);
        if (monitor != _monitor)
        {
            CoverMonitor(monitor);
            UpdateLayout();
        }
        PlaceWheel();
    }

    /// <summary>Stopt met slepen. True als het wiel echt versleept is (dan is loslaten geen klik).</summary>
    internal bool EndDrag()
    {
        bool dragged = _grab != null && _dragging;
        _grab = null;
        _dragging = false;
        if (IsMouseCaptured) ReleaseMouseCapture();
        _lastCursor = new Native.POINT { X = int.MinValue }; // aangewezen knop opnieuw bepalen
        return dragged;
    }

    /// <summary>Voor de zelftest: plek van het venster en van het midden van het wiel, in schermpixels.</summary>
    internal Native.RECT ScreenBounds { get { Native.GetWindowRect(new WindowInteropHelper(this).Handle, out var r); return r; } }
    internal Point ScreenCenter => PointToScreen(_center);

    void Tick()
    {
        if (_done || PresentationSource.FromVisual(this) == null) return;

        Native.GetCursorPos(out var cp);
        if (_grab != null)
        {
            if (Mouse.LeftButton == MouseButtonState.Released) EndDrag(); // loslaten gemist
            else
            {
                DragTo(cp);
                if (_dragging && _hold && !Native.IsKeyDown((int)_hotkey.Vk))
                {
                    // Sneltoets losgelaten tijdens het slepen: wiel open laten en met klikken verder.
                    _hold = false;
                    UpdateWheel();
                }
                if (_dragging) return;
            }
        }
        if (cp.X != _lastCursor.X || cp.Y != _lastCursor.Y)
        {
            _lastCursor = cp;
            Point p = PointFromScreen(new Point(cp.X, cp.Y));
            Point local = TranslatePoint(p, _wheel);
            _wheel.HoverIcon = _wheel.IconAt(local);
            int at = _wheel.HoverIcon != CenterIcon.None ? -1 : IndexAt(p);
            // Bij zoeken blijft het gekozen resultaat staan zolang de muis geen ander resultaat aanwijst.
            if (_query == null || at >= 0 && at < _found) _wheel.HoverIndex = at;
            Cursor = _wheel.HoverIcon == CenterIcon.None && InCenter(p) ? Cursors.SizeAll : null;
        }

        if (_hold && !Native.IsKeyDown((int)_hotkey.Vk))
        {
            _hold = false;
            bool quickTap = DateTime.UtcNow - _openedAt < TimeSpan.FromMilliseconds(350);
            if (_wheel.HoverIndex < 0 && _wheel.HoverIcon == CenterIcon.None && quickTap)
            {
                // Sneltoets alleen kort aangetikt: wiel open laten en met klikken verder.
                UpdateWheel();
                return;
            }
            if (_wheel.HoverIcon != CenterIcon.None) OpenIcon(_wheel.HoverIcon);
            else if (_wheel.HoverIndex < 0) Finish(null);
            else Choose(_wheel.HoverIndex);
        }
    }

    int IndexAt(Point p) => _wheel.IndexFromOffset(p - _center, _wheel.DeadZone * 0.8 * _fit);

    // ---- Zoeken ------------------------------------------------------------

    /// <summary>Getypte tekst: begint met zoeken of vult de zoektekst aan. False = niet gebruikt.</summary>
    internal bool TypeText(string text)
    {
        if (_hold || _done || text.Length == 0 || char.IsControl(text[0])) return false;
        if (_query == null && string.IsNullOrWhiteSpace(text)) return false;
        _query += text;
        UpdateWheel();
        return true;
    }

    void EndSearch()
    {
        _query = null;
        UpdateWheel();
        _lastCursor = new Native.POINT { X = int.MinValue };
    }

    void ShowResults(string query)
    {
        var hits = CommandSearch.Find(_root, query);
        int slots = _wheel.Items.Count;
        _found = Math.Min(hits.Count, slots);
        _wheel.Query = query;
        _wheel.PathOf = item => hits.Find(h => ReferenceEquals(h.Item, item))?.Path;
        _wheel.SetItems(hits.ConvertAll(h => h.Item), L.T("Niets gevonden"));
        _wheel.Hint = hits.Count > slots ? L.F($"{hits.Count - slots} meer: typ verder · Esc = stoppen") : L.T("Enter = kiezen · Esc = stoppen met zoeken");
        _wheel.HoverIndex = _found > 0 ? 0 : -1;
    }

    /// <summary>Voor de zelftest.</summary>
    internal string? Query => _query;
    internal WheelControl Wheel => _wheel;

    void UpdateWheel()
    {
        if (_query != null) { ShowResults(_query); return; }
        _wheel.Query = null;
        _wheel.SetItems(_items, _title, _stack.Count == 0 && _s.LastUsedFirst ? Math.Max(0, _items.Count - _s.SlotCount) : 0);
        _wheel.Hint = _hold
            ? L.T("Richt met de muis en laat de sneltoets los")
            : _stack.Count > 0
                ? _s.RightClickTerminal ? L.T("Klik in het midden om terug te gaan") : L.T("Klik in het midden of rechts om terug te gaan")
                : _s.RightClickTerminal ? L.T("Klik = plakken · rechtsklik = PowerShell · typ = zoeken") : L.T("Richt en klik · typ om te zoeken");
    }

    void Choose(int index)
    {
        if (_done || index < 0) return;
        var shown = _wheel.Items;
        if (index >= shown.Count) return;
        var item = shown[index];
        if (item.IsPlaceholder) return;
        if (item.IsGroup)
        {
            _stack.Push((_items, _title));
            _items = item.Items!;
            _title = item.DisplayLabel;
            _query = null;
            _hold = false;
            UpdateWheel();
            return;
        }
        if (!item.IsClipboard && string.IsNullOrEmpty(item.Command)) return;
        Finish(item);
    }

    void Back()
    {
        if (_query != null) { EndSearch(); return; }
        if (_stack.Count > 0)
        {
            (_items, _title) = _stack.Pop();
            UpdateWheel();
        }
        else Finish(null);
    }

    void Finish(CommandItem? item)
    {
        if (_done) return;
        _done = true;
        Chosen = item;
        _timer.Stop();
        Close();
    }

    bool InCenter(Point p) => (p - _center).Length <= _wheel.DeadZone * _fit;

    void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || _wheel.IconAt(e.GetPosition(_wheel)) != CenterIcon.None || !InCenter(e.GetPosition(this))) return;
        Native.GetCursorPos(out var cursor);
        BeginDrag(cursor);
        CaptureMouse();
    }

    void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left ? EndDrag() : _grab != null) return;
        if (e.ChangedButton == MouseButton.Left && _wheel.IconAt(e.GetPosition(_wheel)) is var icon and not CenterIcon.None)
        {
            OpenIcon(icon);
            return;
        }
        if (e.ChangedButton == MouseButton.Left)
        {
            int at = _query == null ? _wheel.HoverIndex : IndexAt(e.GetPosition(this));
            if (at >= 0) Choose(at);
            else Back();
        }
        else if (e.ChangedButton == MouseButton.Right)
        {
            int i = _wheel.HoverIcon != CenterIcon.None ? -1 : _query == null ? _wheel.HoverIndex : IndexAt(e.GetPosition(this));
            if (_s.RightClickTerminal && i >= 0 && i < _wheel.Items.Count && _wheel.Items[i].CanRightClick)
            {
                TerminalRequested = true;
                Finish(_wheel.Items[i]);
            }
            else Back();
        }
    }

    void OnKeyDown(object sender, KeyEventArgs e)
    {
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        // Bij zoeken mogen Backspace en de pijltjes ingedrukt blijven.
        if (e.IsRepeat && (_query == null || key is Key.Enter or Key.Escape) || _hold) return;
        if (HandleKey(key)) e.Handled = true;
    }

    internal bool HandleKey(Key key)
    {
        int n = _query == null ? _wheel.Items.Count : _found;
        switch (key)
        {
            case Key.Escape:
                if (_query != null) EndSearch();
                else Finish(null);
                break;
            case Key.Back when _query is { Length: > 1 }: _query = _query[..^1]; UpdateWheel(); break;
            case Key.Back: Back(); break;
            case Key.Enter:
                if (_wheel.HoverIndex >= 0) Choose(_wheel.HoverIndex);
                else if (_query != null && _found > 0) Choose(0);
                break;
            case Key.Right: case Key.Down:
                _wheel.HoverIndex = n == 0 ? -1 : (_wheel.HoverIndex + 1 + n) % n; break;
            case Key.Left: case Key.Up:
                _wheel.HoverIndex = n == 0 ? -1 : (_wheel.HoverIndex < 0 ? n - 1 : (_wheel.HoverIndex - 1 + n) % n); break;
            case >= Key.D1 and <= Key.D9 when _query == null: Choose(key - Key.D1); break;
            case >= Key.NumPad1 and <= Key.NumPad9 when _query == null: Choose(key - Key.NumPad1); break;
            default: return false;
        }
        return true;
    }

    void OpenIcon(CenterIcon icon)
    {
        SettingsRequested = icon == CenterIcon.Settings;
        EditorRequested = icon == CenterIcon.Editor;
        Finish(null);
    }

    /// <summary>Sluit het wiel zonder keuze (bv. als de sneltoets nogmaals wordt ingedrukt).</summary>
    public void Cancel() => Finish(null);
}
