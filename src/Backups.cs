using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace CommandWiel;

/// <summary>Bewaart de vorige versies van commands.json. De datum in de naam is het moment waarop die versie was opgeslagen.</summary>
internal static class Backups
{
    public const int Keep = 20;
    const string Prefix = "commands ", Format = "yyyy-MM-dd HHmmss";

    public sealed record Entry(string Path, DateTime SavedAt, List<CommandItem> Commands);

    public static string Dir => System.IO.Path.Combine(ConfigStore.Dir, "backups");

    /// <summary>Aanroepen vlak vóór het overschrijven. Doet niets als er nog geen bestand is of de inhoud gelijk blijft.</summary>
    public static void Create(string file, string newContent, string? dir = null)
    {
        dir ??= Dir;
        if (!File.Exists(file) || File.ReadAllText(file) == newContent) return;
        Directory.CreateDirectory(dir);
        string name = Prefix + File.GetLastWriteTime(file).ToString(Format, CultureInfo.InvariantCulture) + ".json";
        File.Copy(file, System.IO.Path.Combine(dir, name), overwrite: true);
        foreach (var old in Files(dir).Skip(Keep)) File.Delete(old);
    }

    /// <summary>Nieuwste eerst. De naam bevat de datum, dus sorteren op naam is sorteren op tijd.</summary>
    static IEnumerable<string> Files(string dir) =>
        !Directory.Exists(dir) ? Array.Empty<string>()
        : Directory.GetFiles(dir, Prefix + "*.json").Where(f => SavedAt(f) != null).OrderByDescending(f => f, StringComparer.Ordinal).ToArray();

    static DateTime? SavedAt(string file) =>
        DateTime.TryParseExact(System.IO.Path.GetFileNameWithoutExtension(file)[Prefix.Length..], Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;

    public static List<Entry> List(string? dir = null)
    {
        var list = new List<Entry>();
        foreach (var f in Files(dir ?? Dir))
        {
            try { list.Add(new Entry(f, SavedAt(f)!.Value, ConfigStore.ParseCommandsFile(f))); }
            catch { /* onleesbare back-up (bv. een kapot, met de hand bewerkt bestand): niet aanbieden */ }
        }
        return list;
    }
}

/// <summary>Kiest een eerdere versie van de commands. DialogResult true = Chosen terugzetten.</summary>
internal sealed class BackupWindow : Window
{
    public Backups.Entry? Chosen { get; private set; }

    public BackupWindow(List<Backups.Entry> entries)
    {
        Ui.StyleWindow(this);
        Title = L.T("Roos Works Command Wheel – Back-ups");
        Width = 620; Height = 560; MinWidth = 460; MinHeight = 320;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var list = new StackPanel();
        if (entries.Count == 0)
            list.Children.Add(new TextBlock
            {
                Text = L.T("Er zijn nog geen back-ups. De eerste wordt gemaakt zodra je een wijziging opslaat."),
                TextWrapping = TextWrapping.Wrap, Foreground = Ui.Muted, Margin = new Thickness(2, 6, 0, 0),
            });
        foreach (var e in entries) list.Children.Add(Row(e));

        var close = Ui.Btn(L.T("Sluiten"));
        close.MinWidth = 110;
        close.IsCancel = true;
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.Margin = new Thickness(24, 8, 24, 18);

        var root = new DockPanel();
        var header = Ui.PageHeader(L.T("Back-ups"), L.F($"Bij elke keer opslaan wordt je vorige set bewaard; de laatste {Backups.Keep} blijven staan. Een teruggezette set wordt pas gebruikt als je daarna op Opslaan klikt."));
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(close, Dock.Bottom);
        root.Children.Add(header);
        root.Children.Add(close);
        root.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(24, 0, 24, 0) });
        Content = root;
    }

    UIElement Row(Backups.Entry e)
    {
        var restore = Ui.Btn(L.T("Terugzetten"));
        restore.VerticalAlignment = VerticalAlignment.Center;
        restore.Margin = new Thickness(14, 0, 0, 0);
        restore.Click += (_, _) => { Chosen = e; DialogResult = true; };
        DockPanel.SetDock(restore, Dock.Right);

        int count = CommandEditorWindow.CountAll(e.Commands);
        var info = new StackPanel();
        info.Children.Add(new TextBlock { Text = When(e.SavedAt), FontFamily = Look.Strong, FontWeight = FontWeights.SemiBold });
        var names = Ui.Help($"{count} {(count == 1 ? L.T("onderdeel") : L.T("onderdelen"))}: " + string.Join(", ", e.Commands.Where(i => !i.IsPlaceholder).Select(i => i.DisplayLabel)));
        names.TextWrapping = TextWrapping.NoWrap;
        names.TextTrimming = TextTrimming.CharacterEllipsis;
        info.Children.Add(names);

        var dock = new DockPanel();
        dock.Children.Add(restore);
        dock.Children.Add(info);
        return Ui.Card(dock, new Thickness(0, 0, 0, 8));
    }

    static string When(DateTime t)
    {
        string day = t.Date == DateTime.Today ? L.T("Vandaag") : t.Date == DateTime.Today.AddDays(-1) ? L.T("Gisteren")
            : t.ToString(L.T("dddd d MMMM yyyy"), L.Culture);
        return $"{char.ToUpper(day[0])}{day[1..]}, {t:HH:mm}";
    }
}
