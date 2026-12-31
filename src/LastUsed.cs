using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace CommandWiel;

/// <summary>
/// Het laatst gebruikte command, voor plek 1 in het wiel (Instellingen › Wiel). Klembordknoppen tellen niet mee: die staan al vast in
/// het wiel en zouden het command steeds verdringen. Staat in een eigen bestand, los van de instellingen en commands.
/// </summary>
internal static class LastUsed
{
    static CommandItem? _item;
    static string FilePath => Path.Combine(ConfigStore.Dir, "last-used.json");

    public static void Load(string? path = null)
    {
        try { _item = JsonSerializer.Deserialize<CommandItem>(File.ReadAllText(path ?? FilePath), ConfigStore.Json); }
        catch { _item = null; } // nog niets gebruikt, of onleesbaar
    }

    /// <summary>Onthoudt dit command (met de invulvelden er nog in). Alleen naar schijf als de optie aan staat.</summary>
    public static void Remember(CommandItem item, bool save, string? path = null)
    {
        if (item.IsClipboard || !item.IsExecutable) return;
        _item = item.DeepClone();
        if (!save) return;
        try { File.WriteAllText(path ?? FilePath, JsonSerializer.Serialize(_item, ConfigStore.Json)); }
        catch { /* niet fataal: dan is het na opnieuw starten vergeten */ }
    }

    /// <summary>Zoekt het command op in de huidige set, zodat wijzigingen gelden en een verwijderd command niet terugkomt.</summary>
    public static CommandItem? Find(IEnumerable<CommandItem> commands)
    {
        if (_item == null) return null;
        var same = App.AllItems(commands).Where(i => i.IsExecutable && !i.IsClipboard && i.SameAction(_item)).ToList();
        return same.FirstOrDefault(i => i.Label == _item.Label) ?? same.FirstOrDefault();
    }

    /// <summary>
    /// De hoofdring met het laatst gebruikte command (of een lege plek) vooraan. De knoppen schuiven op tot de eerste lege plek;
    /// is er geen, dan komt er één plek bij, zodat er nooit een knop wegvalt.
    /// </summary>
    public static List<CommandItem> Arrange(IReadOnlyList<CommandItem> ring, CommandItem? last, int slots)
    {
        var list = ring.Take(slots).ToList();
        int gap = list.FindIndex(i => i.IsPlaceholder);
        if (gap >= 0) list.RemoveAt(gap);
        var first = CommandItem.Empty;
        if (last != null)
        {
            first = last.DeepClone();
            first.IsLastUsed = true;
        }
        list.Insert(0, first);
        return list;
    }
}