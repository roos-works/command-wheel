using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace CommandWiel;

/// <summary>Leest servers uit een CSV-bestand en maakt er RDP-knoppen van. Ook de uitvoer van Get-ADComputer | Export-Csv werkt.</summary>
internal static class RdpCsv
{
    public sealed record Server(string Name, string Host, string? Folder, string? User, string? Gateway, string? Description, bool Admin);
    /// <param name="Skipped">Regels die niet konden, met de reden.</param>
    public sealed record Result(List<Server> Servers, List<string> Skipped);

    public const int MaxServers = 2000;

    static readonly Dictionary<string, string[]> Columns = new()
    {
        // Eerst de meest precieze naam: in een export uit AD staan Name en DNSHostName allebei.
        ["host"] = new[] { "host", "hostname", "dnshostname", "fqdn", "server", "servername", "servernaam", "address", "ipaddress", "ipv4address", "ip", "adres", "ipadres", "computer", "computername", "computernaam", "serveur", "adresse", "servidor", "direccion", "rechner" },
        ["name"] = new[] { "name", "naam", "label", "displayname", "weergavenaam", "nom", "nombre" },
        ["port"] = new[] { "port", "poort", "puerto" },
        ["folder"] = new[] { "folder", "map", "group", "groep", "customer", "klant", "ordner", "gruppe", "kunde", "dossier", "groupe", "client", "carpeta", "grupo", "cliente" },
        ["user"] = new[] { "username", "user", "gebruikersnaam", "gebruiker", "benutzername", "benutzer", "utilisateur", "usuario" },
        ["gateway"] = new[] { "gateway", "rdgateway" },
        ["description"] = new[] { "description", "omschrijving", "beschreibung", "descripcion", "notes", "opmerking" },
        ["admin"] = new[] { "admin", "adminsession" },
    };

    /// <summary>"Computer Name" en "computer_name" tellen als "computername"; accenten maken niet uit.</summary>
    static string Key(string header) => string.Concat(header.Normalize(NormalizationForm.FormD)
        .Where(c => char.IsLetterOrDigit(c))).ToLowerInvariant();

    public static Result Read(string path)
    {
        if (new FileInfo(path).Length > 5_000_000) throw new InvalidDataException(L.T("het bestand is te groot."));
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); // Excel mag het open hebben
        var data = new byte[fs.Length];
        fs.ReadExactly(data);
        return Parse(Decode(data));
    }

    /// <summary>Excel bewaart CSV vaak zonder UTF-8; dan zijn letters met accenten alleen zo goed te lezen.</summary>
    static string Decode(byte[] data)
    {
        try
        {
            using var r = new StreamReader(new MemoryStream(data), new UTF8Encoding(false, throwOnInvalidBytes: true), detectEncodingFromByteOrderMarks: true);
            return r.ReadToEnd();
        }
        catch (DecoderFallbackException) { return Encoding.Latin1.GetString(data); }
    }

    internal static Result Parse(string text)
    {
        char? delimiter = null;
        int first = 1;
        // Regels vóór de kopjes: "sep=;" van Excel en "#TYPE …" van Windows PowerShell.
        while (true)
        {
            int end = text.IndexOf('\n');
            string line = (end < 0 ? text : text[..end]).Trim();
            if (line.StartsWith("sep=", StringComparison.OrdinalIgnoreCase) && line.Length > 4) delimiter = line[4];
            else if (line.Length > 0 && !line.StartsWith("#TYPE", StringComparison.OrdinalIgnoreCase)) break;
            if (end < 0) throw new InvalidDataException(L.T("het bestand is leeg."));
            text = text[(end + 1)..];
            first++;
        }
        string top = text.Split('\n')[0];
        char sep = delimiter ?? new[] { ';', ',', '\t' }.OrderByDescending(c => top.Count(x => x == c)).First();
        var rows = Rows(text, sep, first);

        var headers = rows[0].Cells.ConvertAll(Key);
        int Column(string what) => Columns[what].Select(n => headers.IndexOf(n)).FirstOrDefault(i => i >= 0, -1);
        int host = Column("host"), name = Column("name"), port = Column("port"), folder = Column("folder"), user = Column("user"),
            gateway = Column("gateway"), description = Column("description"), admin = Column("admin");
        if (host < 0 && name < 0)
        {
            // Een gewone lijst met één server per regel mag ook, zonder kopje.
            if (rows.Any(r => r.Cells.Count > 1)) throw new InvalidDataException(L.T("er is geen kolom Host of Name gevonden. Zet de kolomnamen op de eerste regel."));
            host = 0;
        }
        else rows.RemoveAt(0);

        var servers = new List<Server>();
        var skipped = new List<string>();
        foreach (var (cells, line) in rows)
        {
            string Cell(int i) => i >= 0 && i < cells.Count ? cells[i].Trim() : "";
            string? Optional(int i) => Cell(i) is { Length: > 0 } v ? v : null;
            if (cells.All(string.IsNullOrWhiteSpace)) continue;
            if (servers.Count == MaxServers) { skipped.Add(L.F($"Alles na de eerste {MaxServers} servers is overgeslagen.")); break; }
            string address = Optional(host) ?? Cell(name), shown = Optional(name) ?? address;
            if (address.Length == 0) { skipped.Add(L.F($"Regel {line}: geen server ingevuld")); continue; }
            if (Optional(port) is { } p && p != "3389") address += ":" + p;
            if (Rdp.Normalize(address) is not { } good) { skipped.Add(L.F($"Regel {line}: '{address}' is geen geldige server")); continue; }
            string? gw = Optional(gateway);
            if (gw != null && Rdp.Normalize(gw) == null) { skipped.Add(L.F($"Regel {line}: '{gw}' is geen geldige gateway")); continue; }
            servers.Add(new(shown, good, Optional(folder), Optional(user), gw, Optional(description),
                Cell(admin).ToLowerInvariant() is "1" or "true" or "yes" or "ja" or "x" or "oui" or "si"));
        }
        if (servers.Count == 0) throw new InvalidDataException(skipped.Count > 0 ? L.T("er staan geen bruikbare servers in.") + " " + skipped[0] : L.T("er staan geen bruikbare servers in."));
        return new(servers, skipped);
    }

    /// <summary>Gewone CSV: velden tussen aanhalingstekens mogen het scheidingsteken, "" en regeleinden bevatten.</summary>
    static List<(List<string> Cells, int Line)> Rows(string text, char sep, int line)
    {
        var rows = new List<(List<string>, int)>();
        var cells = new List<string>();
        var cell = new StringBuilder();
        bool quoted = false;
        int start = line;
        void EndRow()
        {
            cells.Add(cell.ToString());
            cell.Clear();
            rows.Add((cells, start));
            cells = new();
        }
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\n') line++;
            if (quoted)
            {
                if (c != '"') cell.Append(c);
                else if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else quoted = false;
            }
            else if (c == '"' && cell.Length == 0) quoted = true;
            else if (c == sep) { cells.Add(cell.ToString()); cell.Clear(); }
            else if (c == '\n') { EndRow(); start = line; }
            else if (c != '\r') cell.Append(c);
        }
        if (cell.Length > 0 || cells.Count > 0) EndRow();
        return rows;
    }

    // ---- Knoppen maken -----------------------------------------------------------------------

    /// <param name="users">Gebruikersnamen overnemen; dat gaat via een .rdp-bestand.</param>
    /// <param name="known">Knoppen die er al zijn: dezelfde server komt er niet nog een keer in.</param>
    public static CommandItem? Build(IEnumerable<Server> servers, bool users, IEnumerable<CommandItem> known, int slots, out int duplicates)
    {
        var seen = known.Where(i => i.IsRdp && !i.IsRdpFile).Select(i => Rdp.Normalize(i.Command)).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        duplicates = 0;
        var loose = new List<CommandItem>();
        var folders = new List<CommandItem>();
        foreach (var s in servers)
        {
            if (!seen.Add(s.Host)) { duplicates++; continue; }
            var o = new RdpOptions { Gateway = s.Gateway, AdminSession = s.Admin ? true : null };
            if (users && s.User != null) { o.Extra = RdpExtra.Options; o.User = s.User; }
            var item = new CommandItem { Label = s.Name, Icon = CommandItem.RdpIcon, Command = s.Host, Description = s.Description, Action = CommandItem.RdpAction, Rdp = o.IsEmpty ? null : o };
            if (s.Folder == null) { loose.Add(item); continue; }
            var folder = folders.Find(f => f.Label.Equals(s.Folder, StringComparison.CurrentCultureIgnoreCase));
            if (folder == null) folders.Add(folder = new() { Label = s.Folder, Icon = "📁", Items = new() });
            folder.Items!.Add(item);
        }
        if (loose.Count + folders.Count == 0) return null;
        foreach (var f in folders) f.Items = Split(f.Items!, slots);
        return new CommandItem { Label = "RDP", Icon = CommandItem.RdpIcon, Items = Split(folders.OrderBy(f => f.Label, StringComparer.CurrentCultureIgnoreCase).Concat(loose).ToList(), slots) };
    }

    /// <summary>Past het niet in één ring, dan submappen als "srv01 – srv10", zo nodig in meer lagen.</summary>
    internal static List<CommandItem> Split(List<CommandItem> items, int slots)
    {
        while (items.Count > slots)
            items = items.Chunk(slots).Select(part => part.Length == 1 ? part[0] : new CommandItem
            {
                Label = $"{First(part[0])} – {Last(part[^1])}", Icon = "📁", Items = part.ToList(),
            }).ToList();
        return items;
        // Bij meer lagen niet "a – b – c – d", maar de eerste en de laatste.
        static string First(CommandItem i) => i.IsGroup && i.Label.Contains(" – ") ? i.Label.Split(" – ")[0] : i.DisplayLabel;
        static string Last(CommandItem i) => i.IsGroup && i.Label.Contains(" – ") ? i.Label.Split(" – ")[^1] : i.DisplayLabel;
    }

    /// <summary>Voorbeeldbestand, met het scheidingsteken dat Excel op deze pc verwacht.</summary>
    internal static string Example()
    {
        string s = CultureInfo.CurrentCulture.TextInfo.ListSeparator is ";" ? ";" : ",";
        var rows = new[]
        {
            new[] { "Name", "Host", "Port", "Folder", "Gateway", "Username", "Admin", "Description" },
            new[] { "Domain controller", "srv-dc01.contoso.com", "", "Contoso", "", "", "yes", "" },
            new[] { "File server", "10.0.0.20", "3390", "Contoso", "", @"CONTOSO\admin", "", "" },
            new[] { "RDS", "rds01.fabrikam.com", "", "Fabrikam", "gateway.fabrikam.com", "", "", "" },
        };
        return string.Concat(rows.Select(r => string.Join(s, r) + "\r\n"));
    }
}

/// <summary>Legt uit hoe het CSV-bestand eruit moet zien, laat zien wat er gevonden is en voegt het toe.</summary>
internal sealed class RdpCsvWindow : Window
{
    readonly List<CommandItem> _known;
    readonly int _slots;
    readonly TextBlock _summary = new() { FontFamily = Look.Strong, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _names = new() { TextWrapping = TextWrapping.Wrap, FontFamily = Ui.Mono, FontSize = 12, LineHeight = 18, Margin = new Thickness(0, 6, 0, 0) };
    readonly Border _found;
    readonly StackPanel _userRow = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 10, 0, 0) };
    internal readonly CheckBox Users = new() { Content = L.T("Gebruikersnamen overnemen") };
    internal readonly Button Add = Ui.Btn(L.T("Toevoegen"), "Primary");
    RdpCsv.Result? _result;

    /// <summary>De map met de nieuwe knoppen, of null bij annuleren.</summary>
    public CommandItem? Folder { get; private set; }

    public RdpCsvWindow(IEnumerable<CommandItem> known, int slots)
    {
        _known = known.ToList();
        _slots = slots;
        Ui.StyleWindow(this);
        Title = L.T("RDP-servers importeren");
        Width = 580;
        SizeToContent = SizeToContent.Height;
        MaxHeight = 760;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var body = new StackPanel { Margin = new Thickness(24, 20, 24, 18) };
        body.Children.Add(new TextBlock { Text = L.T("RDP-servers uit een CSV-bestand"), FontFamily = Look.Heading, FontSize = 18, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock
        {
            Text = L.T("De knoppen komen erbij, in een nieuwe map. Je huidige knoppen blijven staan."), Foreground = Ui.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 12),
        });
        var how = new StackPanel();
        how.Children.Add(new TextBlock { Text = L.T("Kolomnamen op de eerste regel. Alleen Host (of Name) is verplicht:"), TextWrapping = TextWrapping.Wrap });
        how.Children.Add(new TextBlock { Text = "Name, Host, Port, Folder, Gateway, Username, Admin, Description", FontFamily = Ui.Mono, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
        how.Children.Add(Ui.Help(L.T("Een export van Get-ADComputer werkt ook. Andere kolommen worden overgeslagen, ook wachtwoorden.")));
        body.Children.Add(Ui.Card(how, new Thickness(0)));

        var choose = Ui.Btn(L.T("CSV kiezen…"));
        choose.Click += (_, _) => Choose();
        var example = Ui.Btn(L.T("Voorbeeld opslaan…"), "Ghost");
        example.Margin = new Thickness(8, 0, 0, 0);
        example.Click += (_, _) => SaveExample();
        var pick = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        pick.Children.Add(choose);
        pick.Children.Add(example);
        body.Children.Add(pick);

        var found = new StackPanel();
        found.Children.Add(_summary);
        found.Children.Add(new ScrollViewer { Content = _names, MaxHeight = 170, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Foreground = Ui.Text });
        _userRow.Children.Add(Users);
        _userRow.Children.Add(Ui.Help(L.T("Dit gebruikt een .rdp-bestand: Windows toont dan bij elke keer verbinden een beveiligingswaarschuwing.")));
        found.Children.Add(_userRow);
        _found = Ui.Card(found, new Thickness(0, 12, 0, 0));
        _found.Visibility = Visibility.Collapsed;
        body.Children.Add(_found);

        var cancel = Ui.Btn(L.T("Annuleren"));
        cancel.IsCancel = true;
        cancel.MinWidth = Add.MinWidth = 96;
        Add.Margin = new Thickness(8, 0, 0, 0);
        Add.IsEnabled = false;
        Add.IsDefault = true;
        Add.Click += (_, _) => { Folder = Make(out _); Close(); };
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(24, 12, 24, 14) };
        row.Children.Add(cancel);
        row.Children.Add(Add);
        var footer = new Border { Background = Ui.CardBg, BorderBrush = Ui.CardBorder, BorderThickness = new Thickness(0, 1, 0, 0), Child = row };
        var root = new DockPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Foreground = Ui.Text });
        Content = root;
    }

    CommandItem? Make(out int duplicates) => RdpCsv.Build(_result!.Servers, Users.IsChecked == true, _known, _slots, out duplicates);

    void Choose()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = L.T("CSV-bestand (*.csv;*.txt)|*.csv;*.txt"), Title = L.T("CSV kiezen…") };
        if (dlg.ShowDialog(this) == true) Show(dlg.FileName);
    }

    internal void Show(string path)
    {
        _result = null;
        Add.IsEnabled = false;
        _found.Visibility = Visibility.Collapsed;
        try { _result = RdpCsv.Read(path); }
        catch (Exception ex)
        {
            Dialog.Message(this, DialogKind.Error, L.T("Importeren is mislukt"), L.T("Dit bestand kon niet worden gelezen: ") + ex.Message);
            return;
        }
        var folder = Make(out int duplicates);
        int fresh = _result.Servers.Count - duplicates;
        _summary.Text = L.F($"{fresh} nieuwe servers in {Path.GetFileName(path)}") + (duplicates > 0 ? L.F($"  ·  {duplicates} staan er al in") : "");
        var lines = new List<string>();
        lines.AddRange(_result.Skipped.Select(s => "⚠ " + s));
        if (folder != null)
            lines.AddRange(App.AllItems(new[] { folder }).Where(i => i.IsRdp).Select(i => i.Label.Equals(i.Command, StringComparison.OrdinalIgnoreCase) ? i.Label : $"{i.Label}  ({i.Command})"));
        _names.Text = string.Join("\n", lines);
        _userRow.Visibility = _result.Servers.Any(s => s.User != null) ? Visibility.Visible : Visibility.Collapsed;
        _found.Visibility = Visibility.Visible;
        Add.IsEnabled = folder != null;
    }

    void SaveExample()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog { Filter = L.T("CSV-bestand (*.csv;*.txt)|*.csv;*.txt"), FileName = "rdp-servers.csv", Title = L.T("Voorbeeld opslaan…") };
        if (dlg.ShowDialog(this) != true) return;
        try { File.WriteAllText(dlg.FileName, RdpCsv.Example(), new UTF8Encoding(true)); }
        catch (Exception ex) { Dialog.Message(this, DialogKind.Error, L.T("Opslaan is mislukt"), ex.Message); }
    }
}
