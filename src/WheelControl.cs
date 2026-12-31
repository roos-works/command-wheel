using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace CommandWiel;

/// <summary>De aanklikbare iconen in het midden van het wiel.</summary>
internal enum CenterIcon { None, Settings, Editor }

/// <summary>Tekent het radiale wiel. Wordt gebruikt in het pop-upvenster én als voorbeeld in de instellingen.</summary>
internal sealed class WheelControl : FrameworkElement
{
    static readonly FontFamily IconFamily = new("Segoe UI Emoji, Segoe UI Symbol, Segoe Fluent Icons, Segoe MDL2 Assets");
    static readonly FontFamily SymbolFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    static readonly FontFamily MonoFamily = new("Cascadia Mono, Consolas, Courier New");

    IReadOnlyList<CommandItem> _items = Array.Empty<CommandItem>();
    WheelTheme _theme = Themes.All[0];
    AppSettings _s = new();
    FontFamily _family = new("Segoe UI");
    int _hover = -1;
    string _title = "Roos Works Command Wheel";
    string _hint = "";
    bool _pressEnterDefault;

    IReadOnlyList<CommandItem> _source = Array.Empty<CommandItem>();
    double _size = 480;

    /// <summary>Wat er in het wiel staat: precies SlotCount plekken, lege plekken zijn placeholders.</summary>
    public IReadOnlyList<CommandItem> Items => _items;

    /// <summary>Tekst op het klembord, getoond in het midden bij de klembordknop.</summary>
    public string? ClipboardPreview { get; set; }

    /// <summary>Zoektekst (null = er wordt niet gezocht); staat dan bovenaan in het midden.</summary>
    public string? Query { get; set; }
    /// <summary>Bij zoekresultaten: in welke map een item zit.</summary>
    public Func<CommandItem, string?>? PathOf { get; set; }

    public WheelControl()
    {
        // Programma-iconen worden op de achtergrond geladen.
        EventHandler<EventArgs> icons = (_, _) => InvalidateVisual();
        Loaded += (_, _) => { ProgramIcons.Loaded -= icons; ProgramIcons.Loaded += icons; };
        Unloaded += (_, _) => ProgramIcons.Loaded -= icons;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    }

    public int HoverIndex
    {
        get => _hover;
        set { if (_hover != value) { _hover = value; InvalidateVisual(); } }
    }

    public string Hint
    {
        get => _hint;
        set { if (_hint != value) { _hint = value; InvalidateVisual(); } }
    }

    public void Configure(AppSettings s, WheelTheme theme)
    {
        _s = s;
        _theme = theme;
        _pressEnterDefault = s.PressEnterByDefault;
        _family = Look.Font(s.FontFamily);
        _size = s.EffectiveWheelSize;
        Width = Height = _size;
        Opacity = s.Opacity;
        Effect = theme.Glow
            ? new DropShadowEffect { Color = theme.GlowColor, BlurRadius = 30, ShadowDepth = 0, Opacity = 0.45 }
            : null;
        BuildSlots();
        InvalidateVisual();
    }

    /// <summary>Extra plekken bovenop het ingestelde aantal (voor het laatst gebruikte command als de ring vol is).</summary>
    int _extra;

    public void SetItems(IReadOnlyList<CommandItem> items, string title, int extra = 0)
    {
        _extra = extra;
        _source = items;
        _title = title;
        _hover = -1;
        BuildSlots();
        InvalidateVisual();
    }

    void BuildSlots()
    {
        int n = Math.Clamp(_s.SlotCount, AppSettings.MinSlots, AppSettings.MaxSlots) + _extra;
        var slots = new List<CommandItem>(n);
        for (int i = 0; i < n; i++) slots.Add(i < _source.Count ? _source[i] : CommandItem.Empty);
        _items = slots;
    }

    public double WheelSize => _size;
    /// <summary>De instellingen die nu getoond worden (kan een tijdelijk voorbeeld zijn).</summary>
    internal AppSettings Shown => _s;

    // ---- Geometrie -------------------------------------------------------

    double Size => _size;
    double OuterR => Size / 2 - 16;
    double InnerR => OuterR * 0.36;
    Point Center => new(Size / 2, Size / 2);
    public double DeadZone => InnerR;

    /// <summary>Segment-index voor een richting vanaf het midden (0 = boven, met de klok mee).</summary>
    public int IndexFromOffset(Vector v, double deadZone)
    {
        int n = _items.Count;
        if (n == 0 || v.Length < deadZone) return -1;
        double seg = 360.0 / n;
        double ang = Math.Atan2(v.Y, v.X) * 180 / Math.PI + 90 + seg / 2;
        ang %= 360;
        if (ang < 0) ang += 360;
        return Math.Min(n - 1, (int)(ang / seg));
    }

    public int IndexFromPoint(Point p) => IndexFromOffset(p - Center, InnerR);

    // ---- Tandwiel (instellingen) en moersleutel (commands) onderin de middelste cirkel ------

    CenterIcon _hoverIcon;
    public CenterIcon HoverIcon
    {
        get => _hoverIcon;
        set { if (_hoverIcon != value) { _hoverIcon = value; InvalidateVisual(); } }
    }

    double IconRadius => Math.Clamp(_s.FontSize * 1.05, 10, Math.Max(10, InnerR * 0.24));

    Point IconCenter(CenterIcon icon)
    {
        double dx = IconRadius + 4;
        return new Point(Center.X + (icon == CenterIcon.Settings ? -dx : dx), Center.Y + InnerR - IconRadius - 8);
    }

    /// <summary>Welk icoon ligt er onder dit punt (in coördinaten van het wiel)?</summary>
    public CenterIcon IconAt(Point p)
    {
        foreach (var icon in new[] { CenterIcon.Settings, CenterIcon.Editor })
            if ((p - IconCenter(icon)).Length <= IconRadius + 2) return icon;
        return CenterIcon.None;
    }

    static Point Polar(Point c, double deg, double r)
    {
        double a = deg * Math.PI / 180;
        return new Point(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a));
    }

    static double Deg(double rad) => rad * 180 / Math.PI;

    // ---- Stijl met rechte zijden ----

    /// <summary>Rechte zijden per knop: minstens acht in het hele wiel, zodat ook weinig knoppen een mooie vorm geven.</summary>
    static int SidesPerItem(int n) => (int)Math.Ceiling(8.0 / Math.Max(1, n));

    /// <summary>Afstand van het midden tot een rechte zijde, bij hoekpunten op afstand r.</summary>
    double ToEdge(double r) => _theme.Faceted ? r * Math.Cos(Math.PI / (_items.Count * SidesPerItem(_items.Count))) : r;

    /// <summary>Cirkel, of bij een stijl met rechte zijden de veelhoek waarvan de hoeken tussen de knoppen liggen.</summary>
    void DrawDisc(DrawingContext dc, Brush fill, Pen? pen, double r)
    {
        int n = _items.Count;
        if (!_theme.Faceted || n == 0) { dc.DrawEllipse(fill, pen, Center, r, r); return; }
        int sides = n * SidesPerItem(n);
        double first = -90 - 180.0 / n;
        dc.DrawGeometry(fill, pen, Polygon(Enumerable.Range(0, sides).Select(k => Polar(Center, first + k * 360.0 / sides, r))));
    }

    static Geometry Polygon(IEnumerable<Point> points)
    {
        var all = points.ToList();
        var g = new StreamGeometry();
        using (var x = g.Open())
        {
            x.BeginFigure(all[0], true, true);
            x.PolyLineTo(all.Skip(1).ToList(), true, true);
        }
        g.Freeze();
        return g;
    }

    /// <summary>Knop met rechte zijden; de twee buitenste hoeken zijn afgesneden.</summary>
    static Geometry FacetedSegment(Point c, double a0, double a1, double go, double gi, double R, double r, int sides)
    {
        List<Point> Edge(double from, double to, double radius) =>
            Enumerable.Range(0, sides + 1).Select(k => Polar(c, from + (to - from) * k / sides, radius)).ToList();
        var outer = Edge(a0 + go, a1 - go, R);
        var inner = Edge(a1 - gi, a0 + gi, r);
        static Point Toward(Point from, Point to, double d) { var v = to - from; v.Normalize(); return from + v * d; }
        double cut = Math.Min(9, (outer[1] - outer[0]).Length * 0.2);
        var points = new List<Point> { Toward(outer[0], inner[^1], cut), Toward(outer[0], outer[1], cut) };
        points.AddRange(outer.Skip(1).Take(sides - 1));
        points.Add(Toward(outer[^1], outer[^2], cut));
        points.Add(Toward(outer[^1], inner[0], cut));
        points.AddRange(inner);
        return Polygon(points);
    }

    Geometry SegmentGeometry(int i, int n, Vector offset)
    {
        double R = OuterR, r = InnerR + 6;
        Point c = Center + offset;
        if (n == 1)
            return new CombinedGeometry(GeometryCombineMode.Exclude,
                new EllipseGeometry(c, R, R), new EllipseGeometry(c, r, r));

        double seg = 360.0 / n;
        double mid = i * seg - 90;
        double a0 = mid - seg / 2, a1 = mid + seg / 2;
        double gap = _theme.Gap;
        double go = Deg(Math.Asin(Math.Min(1, gap / 2 / R)));
        double gi = Deg(Math.Asin(Math.Min(1, gap / 2 / r)));
        if (_theme.Faceted) return FacetedSegment(c, a0, a1, go, gi, R, r, SidesPerItem(n));

        var fig = new PathFigure { StartPoint = Polar(c, a0 + go, R), IsClosed = true, IsFilled = true };
        fig.Segments.Add(new ArcSegment(Polar(c, a1 - go, R), new Size(R, R), 0, (a1 - go) - (a0 + go) > 180,
            SweepDirection.Clockwise, true));
        fig.Segments.Add(new LineSegment(Polar(c, a1 - gi, r), true));
        fig.Segments.Add(new ArcSegment(Polar(c, a0 + gi, r), new Size(r, r), 0, (a1 - gi) - (a0 + gi) > 180,
            SweepDirection.Counterclockwise, true));
        var g = new PathGeometry();
        g.Figures.Add(fig);
        return g;
    }

    // ---- Tekenen ---------------------------------------------------------

    static Brush B(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    static Pen? P(Color c, double t) { if (t <= 0 || c.A == 0) return null; var p = new Pen(B(c), t); p.Freeze(); return p; }

    FormattedText Text(string s, FontFamily fam, double size, Color color, FontWeight weight, double maxWidth,
        int maxLines = 1)
    {
        var ft = new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(fam, FontStyles.Normal, weight, FontStretches.Normal), size, B(color),
            VisualTreeHelper.GetDpi(this).PixelsPerDip)
        {
            MaxTextWidth = Math.Max(10, maxWidth),
            MaxLineCount = maxLines,
            Trimming = TextTrimming.CharacterEllipsis,
            TextAlignment = TextAlignment.Center,
        };
        return ft;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var t = _theme;
        int n = _items.Count;
        double R = OuterR;

        DrawDisc(dc, B(t.RingFill), null, R + t.RingPadding);

        double seg = n > 0 ? 360.0 / n : 360;
        // Eerst de niet-geselecteerde segmenten, dan het geselecteerde (zodat de rand er bovenop ligt).
        // Het laatst gebruikte command komt daartussen, anders valt zijn rand deels achter de buren.
        for (int pass = 0; pass < 3; pass++)
        {
            for (int i = 0; i < n; i++)
            {
                bool empty = _items[i].IsPlaceholder;
                bool hover = i == _hover && !empty;
                if (pass != (hover ? 2 : _items[i].IsLastUsed ? 1 : 0)) continue;
                double mid = i * seg - 90;
                Vector off = hover && n > 1 ? (Polar(new Point(0, 0), mid, t.HoverPop) - new Point(0, 0)) : new Vector();
                var geo = SegmentGeometry(i, n, off);
                if (empty)
                {
                    // Lege plek: vaag segment zonder tekst.
                    dc.PushOpacity(i == _hover ? 0.6 : 0.38);
                    dc.DrawGeometry(B(t.Segment), P(t.Stroke, t.StrokeThickness), geo);
                    dc.Pop();
                    dc.PushOpacity(i == _hover ? 0.9 : 0.6);
                    DrawEmptyLabel(dc, i, n);
                    dc.Pop();
                    continue;
                }
                if (_items[i].IsLastUsed && !hover)
                {
                    var (accent, solid) = RecentAccent();
                    dc.DrawGeometry(B(solid ? Mix(t.Segment, accent, 0.25) : t.Segment), P(accent, 3), geo);
                }
                else dc.DrawGeometry(B(hover ? t.SegmentHover : t.Segment),
                    hover ? P(t.HoverStroke, t.HoverStrokeThickness) : P(t.Stroke, t.StrokeThickness), geo);
                DrawLabel(dc, _items[i], i, n, hover, off);
            }
        }

        DrawDisc(dc, B(t.CenterFill), P(t.CenterStroke, 1.5), InnerR);
        DrawCenter(dc);
        DrawIcon(dc, CenterIcon.Settings, "\uE713"); // tandwiel
        DrawIcon(dc, CenterIcon.Editor, "\uE90F");   // moersleutel
    }

    /// <summary>
    /// Kleur voor de laatst gebruikte knop: de selectiekleur van de stijl. Valt die te weinig op (Neon, Donker, Terminal), dan de kleur van de
    /// selectierand; Solid = false, en de vlakken en tekst blijven dan neutraal, zoals bij die stijlen hoort.
    /// </summary>
    (Color Color, bool Solid) RecentAccent()
    {
        static double Lum(Color c)
        {
            static double F(byte b) { double v = b / 255.0; return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }
            return 0.2126 * F(c.R) + 0.7152 * F(c.G) + 0.0722 * F(c.B);
        }
        double a = Lum(_theme.SegmentHover), b = Lum(_theme.Segment);
        bool solid = (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05) >= 3;
        var c = solid ? _theme.SegmentHover : _theme.HoverStroke;
        return (Color.FromRgb(c.R, c.G, c.B), solid);
    }

    static Color Mix(Color a, Color b, double part)
    {
        byte M(byte x, byte y) => (byte)Math.Round(x + (y - x) * part);
        return Color.FromArgb(a.A, M(a.R, b.R), M(a.G, b.G), M(a.B, b.B));
    }

    /// <summary>Label met klokje: "Laatst gebruikt", korter als de knop smal is.</summary>
    void DrawRecentBadge(DrawingContext dc, double x, double y, double maxW, bool hover)
    {
        var (accent, solid) = RecentAccent();
        Color back = hover ? _theme.TextHover : solid ? accent : _theme.Segment;
        Color fore = hover ? _theme.SegmentHover : solid ? _theme.TextHover : _theme.Text;
        fore = Color.FromRgb(fore.R, fore.G, fore.B);
        double size = BadgeFont, h = BadgeHeight;
        var clock = Text("\uE81C", SymbolFont, size, fore, FontWeights.Normal, 60);
        FormattedText? text = null;
        foreach (var s in new[] { L.T("Laatst gebruikt"), L.T("Laatst") })
        {
            var f = Text(s, _family, size, fore, FontWeights.SemiBold, 400);
            if (clock.Width + 4 + f.Width + 14 > maxW) continue;
            text = f;
            break;
        }
        double w = clock.Width + (text == null ? 0 : 4 + text.Width) + 14, left = x - w / 2;
        dc.DrawRoundedRectangle(B(back), solid || hover ? null : P(accent, 1.5), new Rect(left, y, w, h), h / 2, h / 2);
        clock.TextAlignment = TextAlignment.Left;
        dc.DrawText(clock, new Point(left + 7, y + (h - clock.Height) / 2));
        if (text == null) return;
        text.TextAlignment = TextAlignment.Left;
        dc.DrawText(text, new Point(left + 7 + clock.Width + 4, y + (h - text.Height) / 2));
    }

    double BadgeFont => Math.Max(9, _s.FontSize * 0.8);
    double BadgeHeight => Math.Ceiling(BadgeFont * 1.33) + 5;

    void DrawLabel(DrawingContext dc, CommandItem it, int i, int n, bool hover, Vector off)
    {
        var t = _theme;
        double seg = 360.0 / n;
        double mid = n == 1 ? -90 : i * seg - 90;
        double ringW = OuterR - InnerR;
        double rm = InnerR + 6 + (OuterR - InnerR - 6) * 0.5;
        Point c = Polar(Center, mid, rm) + off;
        double maxW = n <= 2 ? ringW * 1.5 : Math.Min(2 * rm * Math.Sin(Math.PI / n) * 0.82, ringW * 1.35);

        Color col = hover ? t.TextHover : t.Text;
        // Een programma zonder eigen icoon krijgt dat van het programma zelf.
        ImageSource? image = null;
        string? glyph = it.Icon;
        if (it.IsProgram && string.IsNullOrWhiteSpace(glyph) && ProgramIcons.TryGet(it.Command, out image) && image == null) glyph = "🚀";
        FormattedText? icon = string.IsNullOrWhiteSpace(glyph)
            ? null : Text(glyph, IconFamily, _s.FontSize * 1.7, col, FontWeights.Normal, maxW);
        double imageSize = image == null ? 0 : _s.FontSize * 2;
        string label = it.DisplayLabel + (it.IsGroup ? " ›" : "");
        var lt = Text(label, _family, _s.FontSize, col, hover ? FontWeights.SemiBold : FontWeights.Normal, maxW, 2);


        double h = (icon?.Height ?? 0) + (icon != null ? 2 : 0) + (image != null ? imageSize + 4 : 0) + lt.Height + (it.IsLastUsed ? BadgeHeight + 5 : 0);
        double y = c.Y - h / 2;
        if (image != null)
        {
            dc.DrawImage(image, new Rect(c.X - imageSize / 2, y, imageSize, imageSize));
            y += imageSize + 4;
        }
        if (icon != null)
        {
            dc.DrawText(icon, new Point(c.X - maxW / 2, y));
            y += icon.Height + 2;
        }
        dc.DrawText(lt, new Point(c.X - maxW / 2, y));
        if (it.IsLastUsed) DrawRecentBadge(dc, c.X, y + lt.Height + 5, maxW * 1.15, hover);

        if (_s.ShowNumbers && i < 9 && n > 1)
        {
            var nt = Text((i + 1).ToString(), _family, Math.Max(8, _s.FontSize * 0.72), hover ? t.TextHover : t.SubText,
                FontWeights.Normal, 30);
            Point np = Polar(Center, mid, (SidesPerItem(n) == 1 ? ToEdge(OuterR) : OuterR) - 11) + off;
            dc.DrawText(nt, new Point(np.X - 15, np.Y - nt.Height / 2));
        }
    }

    void DrawIcon(DrawingContext dc, CenterIcon icon, string glyph)
    {
        var t = _theme;
        double r = IconRadius;
        Point c = IconCenter(icon);
        bool hover = _hoverIcon == icon;
        if (hover) dc.DrawEllipse(B(t.SegmentHover), P(t.HoverStroke, t.HoverStrokeThickness), c, r, r);
        // Uit het Windows-iconenlettertype; de emoji-varianten zijn op dit formaat slecht herkenbaar.
        var g = Text(glyph, SymbolFont, r * 1.15, hover ? t.TextHover : t.SubText, FontWeights.Normal, r * 3);
        dc.DrawText(g, new Point(c.X - r * 1.5, c.Y - g.Height / 2));
    }

    void DrawEmptyLabel(DrawingContext dc, int i, int n)
    {
        double seg = 360.0 / n;
        double mid = n == 1 ? -90 : i * seg - 90;
        double rm = InnerR + 6 + (OuterR - InnerR - 6) * 0.5;
        Point c = Polar(Center, mid, rm);
        double maxW = Math.Min(2 * rm * Math.Sin(Math.PI / n) * 0.82, (OuterR - InnerR) * 1.35);
        var lt = Text(L.T("(Leeg)"), _family, _s.FontSize * 0.92, _theme.SubText, FontWeights.Normal, maxW);
        dc.DrawText(lt, new Point(c.X - maxW / 2, c.Y - lt.Height / 2));
    }

    void DrawCenter(DrawingContext dc)
    {
        var t = _theme;
        double w = InnerR * 1.55;
        var lines = new List<FormattedText>();
        if (Query != null && _hoverIcon == CenterIcon.None)
            lines.Add(Text("🔍 " + Query + "▏", _family, _s.FontSize, t.CenterText, FontWeights.SemiBold, w));

        if (_hoverIcon != CenterIcon.None)
        {
            lines.Add(Text(_hoverIcon == CenterIcon.Settings ? L.T("Instellingen") : L.T("Commands bewerken"), _family, _s.FontSize * 1.1,
                t.CenterText, FontWeights.SemiBold, w, 2));
        }
        else if (_hover >= 0 && _hover < _items.Count && !_items[_hover].IsPlaceholder)
        {
            var it = _items[_hover];
            lines.Add(Text(it.DisplayLabel, _family, _s.FontSize * 1.1, t.CenterText, FontWeights.SemiBold, w, Query == null ? 2 : 1));
            if (Query != null && PathOf?.Invoke(it) is { Length: > 0 } path)
                lines.Add(Text(L.T("in ") + path, _family, _s.FontSize * 0.78, t.SubText, FontWeights.Normal, w));
            if (it.IsGroup)
            {
                lines.Add(Text(L.F($"Map · {Ring.Count(it.Items!)} knoppen"), _family, _s.FontSize * 0.85, t.SubText,
                    FontWeights.Normal, w));
            }
            else if (it.IsClipboard)
            {
                string clip = (ClipboardPreview ?? "").Trim();
                string shown = clip.Length == 0 ? L.T("(klembord is leeg)") : clip.Length > 120 ? clip[..120] + "…" : clip;
                lines.Add(Text(shown, MonoFamily, _s.FontSize * 0.82, t.SubText, FontWeights.Normal, w, 3));
                if (it.Enter ?? _pressEnterDefault)
                    lines.Add(Text(L.T("⏎ voert direct uit"), _family, _s.FontSize * 0.78, t.SubText, FontWeights.Normal, w));
            }
            else if (it.IsText)
            {
                if (_s.ShowCommandPreview && !string.IsNullOrWhiteSpace(it.Command))
                {
                    string shown = FillIn.Show(it.Command.Length > 300 ? it.Command[..300] : it.Command);
                    lines.Add(Text(string.Join("\n", shown.Split('\n', StringSplitOptions.RemoveEmptyEntries)), _family, _s.FontSize * 0.85, t.SubText, FontWeights.Normal, w, Query == null ? 3 : 1));
                }
                else if (!string.IsNullOrWhiteSpace(it.Description))
                    lines.Add(Text(it.Description!, _family, _s.FontSize * 0.85, t.SubText, FontWeights.Normal, w, 2));
                if (it.PressesEnter(_pressEnterDefault))
                    lines.Add(Text(L.T("⏎ drukt daarna op Enter"), _family, _s.FontSize * 0.78, t.SubText, FontWeights.Normal, w));
            }
            else if (it.IsOpener)
            {
                if (_s.ShowCommandPreview)
                    lines.Add(Text(FillIn.Show(it.ActionText), MonoFamily, _s.FontSize * 0.82, t.SubText, FontWeights.Normal, w, Query == null ? 3 : 1));
                else if (!string.IsNullOrWhiteSpace(it.Description))
                    lines.Add(Text(it.Description!, _family, _s.FontSize * 0.85, t.SubText, FontWeights.Normal, w, 2));
                string? how = it.IsRdp ? (it.Rdp?.AdminSession == true && !it.IsRdpFile ? L.T("beheersessie") : null) : it.IsProgram ? (it.Admin == true ? L.T("start als administrator") : null)
                    : it.Browser == null && it.Private != true ? null : L.F($"in {it.Browser ?? L.T("standaardbrowser")}{(it.Private == true ? L.T(", privé") : "")}");
                if (how != null) lines.Add(Text(how, _family, _s.FontSize * 0.78, t.SubText, FontWeights.Normal, w, 2));
            }
            else
            {
                if (_s.ShowCommandPreview && !string.IsNullOrEmpty(it.Command))
                    lines.Add(Text(FillIn.Show(it.Command).Replace("{cursor}", "…"), MonoFamily, _s.FontSize * 0.82, t.SubText,
                        FontWeights.Normal, w, Query == null ? 3 : 1));
                else if (!string.IsNullOrWhiteSpace(it.Description))
                    lines.Add(Text(it.Description!, _family, _s.FontSize * 0.85, t.SubText, FontWeights.Normal, w, 2));

                bool cursor = it.Command?.Contains("{cursor}") == true;
                bool enter = !cursor && (it.Enter ?? _pressEnterDefault);
                if (enter)
                    lines.Add(Text(L.T("⏎ voert direct uit"), _family, _s.FontSize * 0.78, t.SubText, FontWeights.Normal, w));
            }
            if (it.Confirm == true && !it.IsGroup)
                lines.Add(Text(L.T("⚠ vraagt eerst om bevestiging"), _family, _s.FontSize * 0.78, t.SubText, FontWeights.Normal, w));
            if (!it.IsGroup && Query == null && !string.IsNullOrWhiteSpace(it.Hotkey))
                lines.Add(Text("⌨ " + it.Hotkey, _family, _s.FontSize * 0.78, t.SubText, FontWeights.SemiBold, w));
        }
        else
        {
            lines.Add(Text(_title, _family, _s.FontSize * 1.15, t.CenterText, FontWeights.SemiBold, w, 2));
            if (!string.IsNullOrEmpty(_hint))
                lines.Add(Text(_hint, _family, _s.FontSize * 0.8, t.SubText, FontWeights.Normal, w, 3));
        }

        const double spacing = 4;
        double total = -spacing;
        foreach (var l in lines) total += l.Height + spacing;
        double y = Center.Y - (IconRadius + 4) / 2 - total / 2;
        foreach (var l in lines)
        {
            dc.DrawText(l, new Point(Center.X - w / 2, y));
            y += l.Height + spacing;
        }
    }
}
