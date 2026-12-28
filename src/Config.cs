using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CommandWiel;

public enum WheelSelectionMode { Click, Hold }
public enum PasteMethod { Type, Clipboard, Keyboard }
public enum TypingSpeed { Slow, Normal, Fast, Faster, Fastest }
public enum UiTheme { Light, Dark, System }
public enum TargetMode { LastWindow, ClickToChoose }

/// <summary>Gebruikersinstellingen (settings.json).</summary>
public sealed class AppSettings
{
    public string Hotkey { get; set; } = "Ctrl+Alt+Space";
    /// <summary>Stopt een lopende typactie. Mag ook een losse toets zijn (Esc, Pause).</summary>
    public string CancelHotkey { get; set; } = "Esc";
    public WheelSelectionMode SelectionMode { get; set; } = WheelSelectionMode.Click;
    public string Theme { get; set; } = "Modern";
    /// <summary>Kleur van de lijnen bij de stijl Neon (naam uit NeonColors).</summary>
    public string NeonColor { get; set; } = NeonColors.Default;
    public double WheelSize { get; set; } = 480;
    public int SlotCount { get; set; } = 10;
    /// <summary>Waar het wiel opent: "mouse", "primary" of de Id van een beeldscherm (zie Screens).</summary>
    public string WheelScreen { get; set; } = Screens.Mouse;
    public string FontFamily { get; set; } = "Segoe UI";
    public double FontSize { get; set; } = 13;
    public double Opacity { get; set; } = 0.97;
    public bool DimScreen { get; set; } = true;
    public bool Animations { get; set; } = true;
    public bool ShowCommandPreview { get; set; } = true;
    public bool ShowNumbers { get; set; } = true;
    public PasteMethod PasteMethod { get; set; } = PasteMethod.Type;
    public TypingSpeed TypingSpeed { get; set; } = TypingSpeed.Normal;
    public UiTheme UiTheme { get; set; } = UiTheme.System;
    /// <summary>"system" = de taal van Windows, anders een taalcode zoals nl of en (zie L.Languages).</summary>
    public string Language { get; set; } = L.FollowWindows;
    public bool PressEnterByDefault { get; set; } = false;
    public TargetMode TargetMode { get; set; } = TargetMode.LastWindow;
    public bool StartWithWindows { get; set; } = false;
    /// <summary>Rechtsklik op een command opent een nieuw PowerShell-venster met het command erin.</summary>
    public bool RightClickTerminal { get; set; } = true;
    public bool RightClickAdmin { get; set; } = false;
    public bool RightClickEnter { get; set; } = false;

    /// <summary>Plek 1 van de hoofdring is het laatst gebruikte command; de andere knoppen schuiven op.</summary>
    public bool LastUsedFirst { get; set; } = false;

    public const int MinSlots = 4, MaxSlots = 16;

    public AppSettings Clone() => (AppSettings)MemberwiseClone();

    /// <summary>
    /// Werkelijke grootte van het wiel: de ingestelde grootte, maar automatisch groter als er zoveel
    /// knoppen zijn dat de tekst anders niet meer past.
    /// </summary>
    public double EffectiveWheelSize
    {
        get
        {
            int n = Math.Clamp(SlotCount, MinSlots, MaxSlots);
            double chord = FontSize * 6.8;                       // benodigde breedte per knop
            double labelRadius = chord / 2 / Math.Sin(Math.PI / n);
            double needed = 2 * ((labelRadius - 3) / 0.68 + 16);  // zie geometrie in WheelControl
            return Math.Max(WheelSize, Math.Ceiling(needed / 10) * 10);
        }
    }

    public void Normalize()
    {
        if (string.IsNullOrWhiteSpace(Hotkey)) Hotkey = "Ctrl+Alt+Space";
        if (string.IsNullOrWhiteSpace(FontFamily)) FontFamily = "Segoe UI";
        if (!CommandWiel.Hotkey.TryParseCancel(CancelHotkey, out _)) CancelHotkey = "Esc";
        if (string.IsNullOrWhiteSpace(WheelScreen)) WheelScreen = Screens.Mouse;
        if (Language == "urk") Language = "nl"; // Urkers is vervallen in 1.18.4; niet ineens Engels op een Engelse Windows
        if (!L.Languages.Any(l => l.Code == Language)) Language = L.FollowWindows;
        Theme = Themes.Get(Theme).Name;
        NeonColor = NeonColors.Get(NeonColor).Name;
        WheelSize = Math.Clamp(WheelSize, 280, 900);
        FontSize = Math.Clamp(FontSize, 8, 28);
        Opacity = Math.Clamp(Opacity, 0.3, 1.0);
        SlotCount = Math.Clamp(SlotCount, MinSlots, MaxSlots);
    }
}

/// <summary>Eén segment in het wiel: een command óf een groep met sub-items.</summary>
public sealed class CommandItem
{
    public string Label { get; set; } = "";
    public string? Icon { get; set; }
    public string? Command { get; set; }
    public string? Description { get; set; }
    /// <summary>null = standaardinstelling gebruiken; true/false = per command overschrijven.</summary>
    public bool? Enter { get; set; }
    /// <summary>Plakmethode voor dit command; null = standaardinstelling.</summary>
    public PasteMethod? Method { get; set; }
    /// <summary>Typsnelheid bij toetsenbord-emulatie; null = standaardinstelling.</summary>
    public TypingSpeed? Speed { get; set; }
    /// <summary>PowerShell-venster (rechtsklik) als administrator openen; null = standaardinstelling.</summary>
    public bool? Admin { get; set; }
    /// <summary>Waar dit command geplakt wordt; null = standaardinstelling.</summary>
    public TargetMode? Target { get; set; }
    /// <summary>true = eerst om bevestiging vragen (riskant command); null = niet.</summary>
    public bool? Confirm { get; set; }
    /// <summary>Eigen globale sneltoets voor dit command (bv. "Ctrl+Alt+1"); null = geen.</summary>
    public string? Hotkey { get; set; }
    /// <summary>
    /// Speciale actie i.p.v. een command: "clipboard" = klembord plakken,
    /// "clipboard-type" = klembord typen met toetsenbord-emulatie op snelheid Normaal,
    /// "website" = Command is een webadres, "program" = Command is een programma (pad of shell:AppsFolder\…),
    /// "rdp" = Command is een server (met eventueel :poort), de rest staat in Rdp,
    /// "text" = Command is een standaardtekst, met de eventuele opmaak in Rich.
    /// </summary>
    public string? Action { get; set; }
    /// <summary>Website: naam van de browser; null = de standaardbrowser.</summary>
    public string? Browser { get; set; }
    /// <summary>Website: in een privévenster openen.</summary>
    public bool? Private { get; set; }
    /// <summary>Programma: parameters.</summary>
    public string? Arguments { get; set; }
    /// <summary>RDP: opties; null = alles standaard.</summary>
    public RdpOptions? Rdp { get; set; }
    /// <summary>Standaardtekst: de tekst met opmaak; null = geen opmaak. Command is altijd dezelfde tekst zonder opmaak.</summary>
    public List<RichParagraph>? Rich { get; set; }
    public List<CommandItem>? Items { get; set; }

    public const string ClipboardAction = "clipboard";
    public const string ClipboardTypeAction = "clipboard-type";
    public const string WebsiteAction = "website";
    public const string ProgramAction = "program";
    public const string RdpAction = "rdp";
    public const string RdpIcon = "🖥";
    public const string TextAction = "text";
    public const string TextIcon = "📝";

    [JsonIgnore] public bool IsWebsite => string.Equals(Action, WebsiteAction, StringComparison.OrdinalIgnoreCase);
    [JsonIgnore] public bool IsProgram => string.Equals(Action, ProgramAction, StringComparison.OrdinalIgnoreCase);
    [JsonIgnore] public bool IsRdp => string.Equals(Action, RdpAction, StringComparison.OrdinalIgnoreCase);
    /// <summary>Standaardtekst: gaat naar elk programma, niet alleen naar een console.</summary>
    [JsonIgnore] public bool IsText => string.Equals(Action, TextAction, StringComparison.OrdinalIgnoreCase);
    /// <summary>Komt er na het plakken een Enter? Bij een standaardtekst alleen als dat bij de knop zelf is ingesteld: in een chat verstuurt Enter het bericht.</summary>
    public bool PressesEnter(bool standard) => Enter ?? (standard && !IsText);
    /// <summary>Plakmethode. Een standaardtekst gaat via het klembord, tenzij de knop iets anders zegt: alleen zo blijft de opmaak behouden.</summary>
    public PasteMethod UseMethod(PasteMethod standard) => Method ?? (IsText ? PasteMethod.Clipboard : standard);
    /// <summary>RDP-knop die een bestaand .rdp-bestand opent; de server staat dan in dat bestand.</summary>
    [JsonIgnore] public bool IsRdpFile => IsRdp && Rdp?.Extra == RdpExtra.File;
    /// <summary>Opent iets, in plaats van te typen of te plakken.</summary>
    [JsonIgnore] public bool IsOpener => IsWebsite || IsProgram || IsRdp;
    /// <summary>De tekst waar invulvelden in kunnen staan. Bij een programma zijn dat alleen de parameters.</summary>
    [JsonIgnore]
    public string? FillText
    {
        get => IsRdpFile ? null : IsProgram ? Arguments : Command;
        set { if (IsProgram) Arguments = value; else Command = value; }
    }
    /// <summary>Wat er gebeurt, leesbaar: het command, het adres of het programma met de parameters.</summary>
    [JsonIgnore] public string ActionText => IsRdpFile ? Programs.ShortName(Rdp!.File) : IsProgram ? $"{Programs.ShortName(Command)} {Arguments}".Trim() : Command ?? "";

    public bool SameAction(CommandItem o)
    {
        static bool Eq(string? a, string? b) => (a ?? "") == (b ?? "");
        return Eq(Action, o.Action) && Eq(Command, o.Command) && Eq(Arguments, o.Arguments) && Eq(Browser, o.Browser) && Rdp == o.Rdp && IsGroup == o.IsGroup;
    }

    [JsonIgnore] public bool IsGroup => Items != null;
    /// <summary>Klembordknop (plakken of typen).</summary>
    [JsonIgnore] public bool IsClipboard => IsClipboardType || string.Equals(Action, ClipboardAction, StringComparison.OrdinalIgnoreCase);
    [JsonIgnore] public bool IsClipboardType => string.Equals(Action, ClipboardTypeAction, StringComparison.OrdinalIgnoreCase);
    /// <summary>Kan dit item uitgevoerd worden (en dus een sneltoets hebben)?</summary>
    [JsonIgnore] public bool IsExecutable => !IsGroup && !IsPlaceholder && (IsClipboard || !string.IsNullOrWhiteSpace(IsRdpFile ? Rdp!.File : Command));
    /// <summary>
    /// Doet een rechtsklik iets? Een command gaat naar een nieuw PowerShell-venster, een programma start als administrator.
    /// Klembordknoppen niet: onbekende tekst hoort daar niet vanzelf in.
    /// </summary>
    [JsonIgnore] public bool CanRightClick => IsExecutable && !IsClipboard && !IsWebsite && !IsRdp && !IsText;
    [JsonIgnore] public bool IsPlaceholder { get; init; }
    /// <summary>Kopie van een command die in het wiel als "laatst gebruikt" op plek 1 staat.</summary>
    [JsonIgnore] public bool IsLastUsed { get; set; }
    [JsonIgnore] public string DisplayLabel => !string.IsNullOrWhiteSpace(Label) ? Label
        : IsText ? L.T("Standaardtekst") : IsClipboardType ? L.T("Klembord typen") : IsClipboard ? L.T("Klembord plakken") : IsGroup ? L.T("Nieuwe map") : IsRdp ? ActionText is { Length: > 0 } server ? server : "RDP" : string.IsNullOrWhiteSpace(Command) ? IsWebsite ? L.T("Website") : IsProgram ? L.T("Programma") : L.T("(Leeg)") : IsProgram ? Programs.ShortName(Command) : Command!;

    public static readonly CommandItem Empty = new() { IsPlaceholder = true };

    public CommandItem DeepClone() => IsPlaceholder ? Empty : new()
    {
        Label = Label, Icon = Icon, Command = Command, Description = Description, Enter = Enter, Action = Action,
        Method = Method, Speed = Speed, Hotkey = Hotkey, Admin = Admin, Target = Target, Confirm = Confirm, Browser = Browser, Private = Private, Arguments = Arguments,
        Rdp = Rdp == null ? null : Rdp with { },
        Rich = Rich, // wordt nooit gewijzigd, alleen vervangen
        Items = Items?.ConvertAll(i => i.DeepClone()),
    };
}

/// <summary>
/// Hulpfuncties voor een ring. De index in de lijst is de plek in het wiel; open plekken tussen knoppen zijn
/// CommandItem.Empty (in het bestand een leeg item), zodat elke knop op zijn eigen plek blijft staan.
/// </summary>
public static class Ring
{
    public static int Count(IEnumerable<CommandItem> ring) => ring.Count(i => !i.IsPlaceholder);

    public static bool IsFree(List<CommandItem> ring, int index) => index >= ring.Count || ring[index].IsPlaceholder;

    /// <summary>Eerste vrije plek vanaf "from" (daarna vooraan verder zoeken), of -1 als de ring vol is.</summary>
    public static int FirstFree(List<CommandItem> ring, int slots, int from = 0)
    {
        for (int i = 0; i < slots; i++)
        {
            int at = (Math.Max(0, from) + i) % slots;
            if (IsFree(ring, at)) return at;
        }
        return -1;
    }

    public static void Put(List<CommandItem> ring, int index, CommandItem item)
    {
        while (ring.Count <= index) ring.Add(CommandItem.Empty);
        ring[index] = item;
        Trim(ring);
    }

    public static void Clear(List<CommandItem> ring, int index) => Put(ring, index, CommandItem.Empty);

    public static void Swap(List<CommandItem> ring, int a, int b)
    {
        while (ring.Count <= Math.Max(a, b)) ring.Add(CommandItem.Empty);
        (ring[a], ring[b]) = (ring[b], ring[a]);
        Trim(ring);
    }

    /// <summary>Lege plekken na de laatste knop hoeven niet bewaard te worden.</summary>
    public static void Trim(List<CommandItem> ring)
    {
        while (ring.Count > 0 && ring[^1].IsPlaceholder) ring.RemoveAt(ring.Count - 1);
    }
}

public sealed class CommandsFile
{
    public string? Info { get; set; }
    public List<CommandItem> Commands { get; set; } = new();
}

public static class ConfigStore
{
    public const int MaxItemsPerRing = AppSettings.MaxSlots;

    public static string Dir => Setup.TestRoot != null ? Path.Combine(Setup.TestRoot, "Config") :
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Roos Works Command Wheel");
    public static string SettingsPath => Path.Combine(Dir, "settings.json");
    public static string CommandsPath => Path.Combine(Dir, "commands.json");

    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    public static AppSettings LoadSettings(out bool firstRun)
    {
        firstRun = !File.Exists(SettingsPath);
        AppSettings s;
        try
        {
            string text = firstRun ? "" : File.ReadAllText(SettingsPath);
            s = firstRun ? new AppSettings() : JsonSerializer.Deserialize<AppSettings>(text, Json) ?? new AppSettings();
            // Instellingen van vóór 1.18 kennen geen taal. Toen was de app altijd Nederlands; dat blijft zo, ook op een Engelse Windows.
            if (!firstRun && !text.Contains("\"Language\"", StringComparison.OrdinalIgnoreCase)) s.Language = "nl";
        }
        catch
        {
            s = new AppSettings();
        }
        s.Normalize();
        if (firstRun) SaveSettings(s);
        return s;
    }

    public static void SaveSettings(AppSettings s)
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(s, Json));
    }

    public static void EnsureCommandsFile()
    {
        if (File.Exists(CommandsPath)) return;
        Directory.CreateDirectory(Dir);
        var file = new CommandsFile { Info = DefaultCommands.Info, Commands = DefaultCommands.Create() };
        File.WriteAllText(CommandsPath, JsonSerializer.Serialize(file, Json));
    }

    /// <summary>Leest commands.json. Gooit een exception met een duidelijke melding bij ongeldige JSON.</summary>
    public static List<CommandItem> LoadCommands()
    {
        EnsureCommandsFile();
        string text = ReadShared(CommandsPath);
        var file = JsonSerializer.Deserialize<CommandsFile>(text, Json)
                   ?? throw new InvalidDataException(L.T("commands.json is leeg."));
        return Sanitize(file.Commands);
    }

    public static void SaveCommands(List<CommandItem> commands)
    {
        Directory.CreateDirectory(Dir);
        var file = new CommandsFile { Info = DefaultCommands.Info, Commands = commands };
        string tmp = CommandsPath + ".tmp", json = JsonSerializer.Serialize(file, Json);
        File.WriteAllText(tmp, json);
        try { Backups.Create(CommandsPath, json); } catch { /* een mislukte back-up mag het opslaan niet tegenhouden */ }
        File.Move(tmp, CommandsPath, overwrite: true);
    }

    public static List<CommandItem> ParseCommandsFile(string path)
    {
        var file = JsonSerializer.Deserialize<CommandsFile>(ReadShared(path), Json)
                   ?? throw new InvalidDataException(L.T("Het bestand is leeg."));
        var list = Sanitize(file.Commands);
        if (list.Count == 0) throw new InvalidDataException(L.T("er staan geen commands in."));
        return list;
    }

    /// <summary>Schrijft een set commands naar een los bestand (export).</summary>
    public static void ExportCommands(string path, List<CommandItem> commands) =>
        File.WriteAllText(path, JsonSerializer.Serialize(new CommandsFile { Info = DefaultCommands.Info, Commands = commands }, Json));

    static List<CommandItem> Sanitize(List<CommandItem>? items)
    {
        if (items == null) return new();
        var result = items
            // Een leeg item is een open plek: laten staan, anders schuiven de volgende knoppen op.
            .Select(i => i != null && (i.IsGroup || i.IsClipboard || i.IsOpener || i.IsText || !string.IsNullOrEmpty(i.Command) || !string.IsNullOrWhiteSpace(i.Label))
                ? i : CommandItem.Empty)
            .Take(MaxItemsPerRing)
            .ToList();
        Ring.Trim(result);
        foreach (var i in result)
        {
            if (i.Items != null) i.Items = Sanitize(i.Items);
            // De tekst zonder opmaak volgt altijd uit die met opmaak: zo kan een bestand niet iets anders tonen dan het plakt.
            if (i.Rich != null) i.Rich = i.IsText ? RichText.Clean(i.Rich) : null;
            if (i.Rich != null) i.Command = RichText.Plain(i.Rich);
        }
        return result;
    }

    static string ReadShared(string path)
    {
        // Notepad e.d. kunnen het bestand nog even vasthouden: een paar keer opnieuw proberen.
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var sr = new StreamReader(fs);
                return sr.ReadToEnd();
            }
            catch (IOException) when (attempt < 5)
            {
                System.Threading.Thread.Sleep(80);
            }
        }
    }
}
