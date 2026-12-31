using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace CommandWiel;

/// <summary>Lettertypes voor de keuzelijst: alles op deze pc wat gewone letters toont, dus geen icoontjes of lege blokjes.</summary>
internal static class FontList
{
    const string Needed = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

    /// <summary>Eén keer bepaald per keer dat het programma draait.</summary>
    public static readonly Lazy<List<string>> Readable = new(() => Fonts.SystemFontFamilies
        .Where(f => !f.Source.Contains('#') && HasLetters(f))
        .Select(f => f.Source)
        .Concat(Look.OwnFonts)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(s => s, StringComparer.CurrentCultureIgnoreCase)
        .ToList());

    internal static bool HasLetters(FontFamily family)
    {
        try
        {
            var face = new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            // Samengesteld lettertype (Global User Interface): verwijst naar gewone lettertypes.
            if (!face.TryGetGlyphTypeface(out var glyphs)) return true;
            // Symbol = Wingdings en dergelijke: die geven voor elke letter wel een teken, maar geen letter.
            return !glyphs.Symbol && Needed.All(c => glyphs.CharacterToGlyphMap.ContainsKey(c));
        }
        catch { return false; } // beschadigd lettertype
    }
}