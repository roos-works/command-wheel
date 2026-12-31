using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;

namespace CommandWiel;

public sealed class WheelTheme
{
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public Color Backdrop { get; init; }
    public Color RingFill { get; init; }
    public double RingPadding { get; init; } = 8;
    public Color Segment { get; init; }
    public Color SegmentHover { get; init; }
    public Color Stroke { get; init; }
    public double StrokeThickness { get; init; }
    public Color HoverStroke { get; init; }
    public double HoverStrokeThickness { get; init; }
    public Color Text { get; init; }
    public Color TextHover { get; init; }
    public Color SubText { get; init; }
    public Color CenterFill { get; init; }
    public Color CenterStroke { get; init; }
    public Color CenterText { get; init; }
    public double Gap { get; init; } = 4;
    public double HoverPop { get; init; } = 4;
    public bool Glow { get; init; }
    public Color GlowColor { get; init; }
    public string? PreferredFont { get; init; }
    /// <summary>Rechte zijden en afgesneden hoeken in plaats van een cirkel.</summary>
    public bool Faceted { get; init; }
}

public static class Themes
{
    static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static readonly IReadOnlyList<WheelTheme> All = new[]
    {
        new WheelTheme
        {
            Name = L.Mark("Modern"), Description = L.Mark("Donkergrijs met blauw accent, afgeronde tussenruimtes"),
            Backdrop = C("#66000000"), RingFill = C("#E6181A20"), RingPadding = 8,
            Segment = C("#FF262A33"), SegmentHover = C("#FF3B82F6"),
            Stroke = C("#00000000"), StrokeThickness = 0, HoverStroke = C("#FF93C5FD"), HoverStrokeThickness = 1,
            Text = C("#FFE5E7EB"), TextHover = C("#FFFFFFFF"), SubText = C("#FF9CA3AF"),
            CenterFill = C("#FF111318"), CenterStroke = C("#FF2E3440"), CenterText = C("#FFFFFFFF"),
            Gap = 6, HoverPop = 6, Glow = true, GlowColor = C("#FF3B82F6"),
        },
        new WheelTheme
        {
            // Zelfde kleuren, vorm en lettertype als Shutdown Timer en Share Manager. De naam wordt niet vertaald.
            Name = "Roos Works", Description = L.Mark("Huisstijl van Roos Works: marineblauw met koraalrood en rechte hoeken"),
            Backdrop = C("#73060B14"), RingFill = C("#F50E1726"), RingPadding = 9,
            Segment = C("#FF17233A"), SegmentHover = C("#FFFF4D6D"),
            Stroke = C("#FF33466A"), StrokeThickness = 1.2, HoverStroke = C("#FFFF4D6D"), HoverStrokeThickness = 1.2,
            Text = C("#FFF4F7FB"), TextHover = C("#FF0E1726"), SubText = C("#FFA8B5CB"),
            CenterFill = C("#FF0E1726"), CenterStroke = C("#FFFF4D6D"), CenterText = C("#FFF4F7FB"),
            Gap = 6, HoverPop = 5, PreferredFont = "Chakra Petch", Faceted = true,
        },
        new WheelTheme
        {
            Name = L.Mark("Klassiek"), Description = L.Mark("Game-stijl: half doorzichtig zwart, wit oplichtend segment"),
            Backdrop = C("#80000000"), RingFill = C("#A0000000"), RingPadding = 4,
            Segment = C("#B0181818"), SegmentHover = C("#F2FFFFFF"),
            Stroke = C("#70FFFFFF"), StrokeThickness = 1.5, HoverStroke = C("#FFFFFFFF"), HoverStrokeThickness = 2,
            Text = C("#FFF2F2F2"), TextHover = C("#FF000000"), SubText = C("#FFBDBDBD"),
            CenterFill = C("#D0000000"), CenterStroke = C("#90FFFFFF"), CenterText = C("#FFFFFFFF"),
            Gap = 2, HoverPop = 0, Glow = false,
        },
        new WheelTheme
        {
            Name = L.Mark("Donker"), Description = L.Mark("Zwart en grijs met amberkleurige rand bij selectie"),
            Backdrop = C("#73000000"), RingFill = C("#F00E0E0E"), RingPadding = 6,
            Segment = C("#FF1C1C1C"), SegmentHover = C("#FF3A3A3A"),
            Stroke = C("#FF2A2A2A"), StrokeThickness = 1, HoverStroke = C("#FFF59E0B"), HoverStrokeThickness = 2.5,
            Text = C("#FFD4D4D4"), TextHover = C("#FFFFFFFF"), SubText = C("#FF8A8A8A"),
            CenterFill = C("#FF0A0A0A"), CenterStroke = C("#FF2A2A2A"), CenterText = C("#FFF5F5F5"),
            Gap = 3, HoverPop = 3, Glow = false,
        },
        new WheelTheme
        {
            Name = L.Mark("Licht"), Description = L.Mark("Wit en lichtgrijs met blauw accent"),
            Backdrop = C("#33000000"), RingFill = C("#F5FFFFFF"), RingPadding = 8,
            Segment = C("#FFF1F3F6"), SegmentHover = C("#FF2563EB"),
            Stroke = C("#FFE2E5EA"), StrokeThickness = 1, HoverStroke = C("#FF1D4ED8"), HoverStrokeThickness = 1,
            Text = C("#FF1F2937"), TextHover = C("#FFFFFFFF"), SubText = C("#FF6B7280"),
            CenterFill = C("#FFFFFFFF"), CenterStroke = C("#FFE2E5EA"), CenterText = C("#FF111827"),
            Gap = 4, HoverPop = 4, Glow = true, GlowColor = C("#FF000000"),
        },
        new WheelTheme
        {
            Name = L.Mark("Neon"), Description = L.Mark("Donkerblauw met oplichtende neonlijnen; kies hieronder de kleur"),
            Backdrop = C("#8005050F"), RingFill = C("#E80B0B1A"), RingPadding = 6,
            // De kleur zit alleen in de randen en de gloed; tekst, iconen en vlakken blijven neutraal.
            Segment = C("#FF12122A"), SegmentHover = C("#FF2A2A52"),
            Stroke = C("#FF00C8E0"), StrokeThickness = 1.5, HoverStroke = C("#FFFF2BD6"), HoverStrokeThickness = 2.5,
            Text = Colors.White, TextHover = Colors.White, SubText = Colors.White,
            CenterFill = C("#FF07070F"), CenterStroke = C("#FF00C8E0"), CenterText = Colors.White,
            Gap = 5, HoverPop = 5, Glow = true, GlowColor = C("#FF00E5FF"),
        },
        new WheelTheme
        {
            Name = L.Mark("Terminal"), Description = L.Mark("Zwart met groene terminaltekst"),
            Backdrop = C("#80000000"), RingFill = C("#F2000000"), RingPadding = 6,
            Segment = C("#FF001400"), SegmentHover = C("#FF0B3D1A"),
            Stroke = C("#FF1F7A3A"), StrokeThickness = 1, HoverStroke = C("#FF33FF66"), HoverStrokeThickness = 2,
            Text = C("#FF33FF66"), TextHover = C("#FFC6FFD5"), SubText = C("#FF1F9E4A"),
            CenterFill = C("#FF000000"), CenterStroke = C("#FF33FF66"), CenterText = C("#FF33FF66"),
            Gap = 3, HoverPop = 0, Glow = true, GlowColor = C("#FF22CC55"), PreferredFont = "Consolas",
        },
        new WheelTheme
        {
            Name = L.Mark("Poolnacht"), Description = L.Mark("Rustig leiblauw met ijsblauw accent"),
            Backdrop = C("#66000000"), RingFill = C("#F02E3440"), RingPadding = 7,
            Segment = C("#FF3B4252"), SegmentHover = C("#FF88C0D0"),
            Stroke = C("#FF4C566A"), StrokeThickness = 1, HoverStroke = C("#FFE5F4F8"), HoverStrokeThickness = 1.5,
            Text = C("#FFE5E9F0"), TextHover = C("#FF1F2733"), SubText = C("#FFB4BFD1"),
            CenterFill = C("#FF2A303B"), CenterStroke = C("#FF4C566A"), CenterText = C("#FFECEFF4"),
            Gap = 4, HoverPop = 5,
        },
        new WheelTheme
        {
            Name = L.Mark("Middernacht"), Description = L.Mark("Diep paars met roze selectie"),
            Backdrop = C("#70080510"), RingFill = C("#F01E1A2E"), RingPadding = 7,
            Segment = C("#FF2D2744"), SegmentHover = C("#FFFF79C6"),
            Stroke = C("#FF4B3F72"), StrokeThickness = 1, HoverStroke = C("#FFFFC2E5"), HoverStrokeThickness = 1.5,
            Text = C("#FFF3EFFF"), TextHover = C("#FF2A0F22"), SubText = C("#FFB9A7E8"),
            CenterFill = C("#FF171325"), CenterStroke = C("#FFBD93F9"), CenterText = C("#FFFFFFFF"),
            Gap = 5, HoverPop = 6, Glow = true, GlowColor = C("#FF8B5CF6"),
        },
        new WheelTheme
        {
            Name = L.Mark("Zonsondergang"), Description = L.Mark("Warm pruimrood met oranje gloed"),
            Backdrop = C("#70120508"), RingFill = C("#F02B1220"), RingPadding = 7,
            Segment = C("#FF451C31"), SegmentHover = C("#FFFF8A3D"),
            Stroke = C("#FF7A2F45"), StrokeThickness = 1, HoverStroke = C("#FFFFD29A"), HoverStrokeThickness = 2,
            Text = C("#FFFFEADF"), TextHover = C("#FF331005"), SubText = C("#FFE8A99A"),
            CenterFill = C("#FF210D19"), CenterStroke = C("#FFFF8A3D"), CenterText = C("#FFFFF4EC"),
            Gap = 4, HoverPop = 6, Glow = true, GlowColor = C("#FFFF5E3A"),
        },
        new WheelTheme
        {
            Name = L.Mark("Bos"), Description = L.Mark("Donkergroen met zachtgeel accent"),
            Backdrop = C("#66000000"), RingFill = C("#F0142019"), RingPadding = 7,
            Segment = C("#FF20352A"), SegmentHover = C("#FFD9C56B"),
            Stroke = C("#FF355443"), StrokeThickness = 1, HoverStroke = C("#FFF3E9B5"), HoverStrokeThickness = 1.5,
            Text = C("#FFE6EFE4"), TextHover = C("#FF1B2413"), SubText = C("#FF9DBBA3"),
            CenterFill = C("#FF0F1913"), CenterStroke = C("#FF4E7A60"), CenterText = C("#FFF4F7EE"),
            Gap = 4, HoverPop = 4,
        },
        new WheelTheme
        {
            Name = L.Mark("Blauwdruk"), Description = L.Mark("Technische tekening: witte lijnen op blauw"),
            Backdrop = C("#66001028"), RingFill = C("#F00B3A75"), RingPadding = 10,
            Segment = C("#FF0F4A94"), SegmentHover = C("#FFFFFFFF"),
            Stroke = C("#FFA9CDF5"), StrokeThickness = 1.2, HoverStroke = C("#FFFFFFFF"), HoverStrokeThickness = 2,
            Text = C("#FFF2F8FF"), TextHover = C("#FF0B3A75"), SubText = C("#FFBBD9FA"),
            CenterFill = C("#FF0B3A75"), CenterStroke = C("#FFFFFFFF"), CenterText = C("#FFFFFFFF"),
            Gap = 0, HoverPop = 6, PreferredFont = "Consolas",
        },
        new WheelTheme
        {
            Name = L.Mark("Papier"), Description = L.Mark("Gebroken wit met inkt en terracotta"),
            Backdrop = C("#40201408"), RingFill = C("#F7EFE6D5"), RingPadding = 7,
            Segment = C("#FFFAF5EA"), SegmentHover = C("#FFB4492D"),
            Stroke = C("#FFD8C9AE"), StrokeThickness = 1, HoverStroke = C("#FF8A331D"), HoverStrokeThickness = 1,
            Text = C("#FF3A2E22"), TextHover = C("#FFFFFFFF"), SubText = C("#FF75634C"),
            CenterFill = C("#FFFFFBF2"), CenterStroke = C("#FFD8C9AE"), CenterText = C("#FF2C2118"),
            Gap = 4, HoverPop = 4, Glow = true, GlowColor = C("#FF000000"), PreferredFont = "Georgia",
        },
        new WheelTheme
        {
            // Zo donker dat witte tekst ook boven een wit venster leesbaar blijft (contrast ruim 4,5), ook zonder dimmen.
            Name = L.Mark("Glas"), Description = L.Mark("Doorzichtig, je scherm blijft zichtbaar"),
            Backdrop = C("#33000000"), RingFill = C("#66101828"), RingPadding = 7,
            Segment = C("#73101828"), SegmentHover = C("#E6FFFFFF"),
            Stroke = C("#80FFFFFF"), StrokeThickness = 1, HoverStroke = C("#FFFFFFFF"), HoverStrokeThickness = 1.5,
            Text = C("#FFFFFFFF"), TextHover = C("#FF111827"), SubText = C("#FFF1F5F9"),
            CenterFill = C("#8C101828"), CenterStroke = C("#99FFFFFF"), CenterText = C("#FFFFFFFF"),
            Gap = 6, HoverPop = 5,
        },
        new WheelTheme
        {
            Name = L.Mark("Hoog contrast"), Description = L.Mark("Zwart, wit en geel: maximaal leesbaar"),
            Backdrop = C("#99000000"), RingFill = C("#FF000000"), RingPadding = 7,
            Segment = C("#FF000000"), SegmentHover = C("#FFFFE600"),
            Stroke = C("#FFFFFFFF"), StrokeThickness = 2, HoverStroke = C("#FFFFFFFF"), HoverStrokeThickness = 3,
            Text = C("#FFFFFFFF"), TextHover = C("#FF000000"), SubText = C("#FFFFFFFF"),
            CenterFill = C("#FF000000"), CenterStroke = C("#FFFFE600"), CenterText = C("#FFFFFFFF"),
            Gap = 6, HoverPop = 4,
        },
    };

    /// <summary>De stijl volgens de instellingen, bij Neon met de gekozen lijnkleur.</summary>
    public static WheelTheme Get(AppSettings s)
    {
        var t = Get(s.Theme);
        return t.Name == NeonName ? NeonColors.Apply(t, NeonColors.Get(s.NeonColor)) : t;
    }

    public const string NeonName = "Neon";

    public static WheelTheme Get(string? name) =>
        All.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) ?? All[0];
}

/// <summary>Een neonkleur: Line = kleur van de lijnen, Hover = contrasterende kleur van de geselecteerde knop.</summary>
public sealed record NeonColor(string Name, Color Line, Color Hover);

public static class NeonColors
{
    public const string Default = "Cyaan";
    static readonly string DefaultName = L.Mark("Cyaan");

    static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    static readonly Color Pink = C("#FF2BD6"), Cyan = C("#00E5FF");

    public static readonly IReadOnlyList<NeonColor> All = new[]
    {
        new NeonColor(DefaultName, Cyan, Pink),
        new NeonColor(L.Mark("Elektrisch blauw"), C("#3D7BFF"), Pink),
        new NeonColor(L.Mark("Paars"), C("#A855FF"), Cyan),
        new NeonColor(L.Mark("Knalroze"), Pink, Cyan),
        new NeonColor(L.Mark("Neonrood"), C("#FF2D4A"), Cyan),
        new NeonColor(L.Mark("Fel oranje"), C("#FF7A00"), Cyan),
        new NeonColor(L.Mark("Neongeel"), C("#FFE600"), Pink),
        new NeonColor(L.Mark("Limegroen"), C("#9DFF00"), Pink),
        new NeonColor(L.Mark("Mintgroen"), C("#00FFB2"), Pink),
        new NeonColor(L.Mark("IJswit"), C("#E8F1FF"), Pink),
    };

    public static NeonColor Get(string? name) =>
        All.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)) ?? All[0];

    /// <summary>Neon-stijl met een andere kleur voor randen en gloed; cyaan is de oorspronkelijke stijl.</summary>
    public static WheelTheme Apply(WheelTheme n, NeonColor c)
    {
        if (c.Name == Default) return n;
        return new WheelTheme
        {
            Name = n.Name, Description = n.Description, Backdrop = n.Backdrop, RingFill = n.RingFill, RingPadding = n.RingPadding,
            Segment = n.Segment, SegmentHover = n.SegmentHover,
            Stroke = c.Line, StrokeThickness = n.StrokeThickness, HoverStroke = c.Hover, HoverStrokeThickness = n.HoverStrokeThickness,
            Text = n.Text, TextHover = n.TextHover, SubText = n.SubText,
            CenterFill = n.CenterFill, CenterStroke = c.Line, CenterText = n.CenterText,
            Gap = n.Gap, HoverPop = n.HoverPop, Glow = true, GlowColor = c.Line, PreferredFont = n.PreferredFont,
        };
    }
}