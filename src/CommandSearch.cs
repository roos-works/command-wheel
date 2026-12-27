using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CommandWiel;

/// <summary>Zoekt in alle commands en mappen, voor het typen in het geopende wiel.</summary>
internal static class CommandSearch
{
    /// <param name="Path">Mappen waar het item in zit, bv. "Netwerk › DNS"; leeg in de hoofdring.</param>
    public sealed record Hit(CommandItem Item, string Path);

    /// <summary>
    /// Elk woord moet ergens voorkomen: naam, command, omschrijving of map. Treffers in de naam komen eerst.
    /// Hoofdletters en accenten maken niet uit.
    /// </summary>
    public static List<Hit> Find(IEnumerable<CommandItem> root, string query)
    {
        var words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return new();
        return All(root, "")
            .Select(h => (Hit: h, Score: words.Select(w => Score(h, w)).ToList()))
            .Where(x => x.Score.All(s => s > 0))
            .OrderByDescending(x => x.Score.Sum()) // stabiel: bij gelijke score de volgorde van het wiel
            .Select(x => x.Hit)
            .ToList();
    }

    static IEnumerable<Hit> All(IEnumerable<CommandItem> items, string path)
    {
        foreach (var i in items)
        {
            if (i.IsGroup || i.IsExecutable) yield return new Hit(i, path);
            if (!i.IsGroup) continue;
            foreach (var h in All(i.Items!, path.Length == 0 ? i.DisplayLabel : path + " › " + i.DisplayLabel)) yield return h;
        }
    }

    static int Score(Hit h, string word)
    {
        int at = IndexOf(h.Item.DisplayLabel, word);
        if (at == 0) return 100;
        if (at > 0) return char.IsLetterOrDigit(h.Item.DisplayLabel[at - 1]) ? 40 : 70; // begin van een woord telt zwaarder
        if (IndexOf(h.Item.Command, word) >= 0 || IndexOf(h.Item.Arguments, word) >= 0) return 20;
        if (IndexOf(h.Item.Description, word) >= 0) return 15;
        return IndexOf(h.Path, word) >= 0 ? 5 : 0;
    }

    static int IndexOf(string? text, string word) => string.IsNullOrEmpty(text) ? -1
        : CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, word, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);
}
