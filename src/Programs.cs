using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CommandWiel;

/// <summary>Een programma uit het startmenu.</summary>
internal sealed class ProgramEntry : INotifyPropertyChanged
{
    public string Name { get; init; } = "";
    /// <summary>Wat er in commands.json komt: een pad met %ProgramFiles% e.d., of shell:AppsFolder\… voor Store-apps.</summary>
    public string Target { get; init; } = "";
    /// <summary>Parameters die in de snelkoppeling staan.</summary>
    public string? Arguments { get; init; }

    /// <summary>Wordt pas opgehaald als de regel in beeld komt.</summary>
    public ImageSource? Icon => ProgramIcons.Get(Target);
    public event PropertyChangedEventHandler? PropertyChanged;
    public override string ToString() => Name;
    internal void IconLoaded() => PropertyChanged?.Invoke(this, new(nameof(Icon)));
}

/// <summary>Eigen thread voor de Windows Verkenner-onderdelen: die zijn te traag voor de thread van de vensters.</summary>
internal static class ShellThread
{
    static readonly BlockingCollection<Action> Queue = new();

    static ShellThread()
    {
        var t = new Thread(() => { foreach (var work in Queue.GetConsumingEnumerable()) work(); }) { IsBackground = true, Name = "Shell" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    public static Task<T> Run<T>(Func<T> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Queue.Add(() => { try { done.SetResult(work()); } catch (Exception ex) { done.SetException(ex); } });
        return done.Task;
    }
}

/// <summary>Geïnstalleerde programma's en het starten ervan (knop "Programma").</summary>
internal static class Programs
{
    public const string StorePrefix = @"shell:AppsFolder\";
    static readonly string[] Extensions = { ".exe", ".msc", ".bat", ".cmd", ".com", ".lnk" };

    public static bool IsStore(string? target) => target != null && target.StartsWith(StorePrefix, StringComparison.OrdinalIgnoreCase);

    public static string Expand(string target) => IsStore(target) ? target : Environment.ExpandEnvironmentVariables(target.Trim().Trim('"'));

    static readonly (string Variable, string Folder)[] Folders = new[] { "LOCALAPPDATA", "APPDATA", "USERPROFILE", "ProgramFiles(x86)", "ProgramFiles", "ProgramData", "windir" }
        .Select(v => ("%" + v + "%", (Environment.GetEnvironmentVariable(v) ?? "").TrimEnd('\\'))).Where(f => f.Item2.Length > 3).ToArray();

    /// <summary>C:\Program Files\… wordt %ProgramFiles%\…, zodat een set ook bij een andere gebruiker of op een andere pc werkt.</summary>
    public static string Portable(string path)
    {
        foreach (var (variable, folder) in Folders)
            if (path.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase)) return variable + path[folder.Length..];
        return path;
    }

    public static bool SameTarget(string? a, string? b) => a != null && b != null && Expand(a).Equals(Expand(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>Korte naam: notepad++.exe, of WindowsCalculator bij een Store-app.</summary>
    public static string ShortName(string? target)
    {
        if (string.IsNullOrWhiteSpace(target)) return "";
        if (!IsStore(target)) { try { return Path.GetFileName(Expand(target)); } catch (ArgumentException) { return target; } }
        if (Find(target) is { } known) return known.Name;
        return target[StorePrefix.Length..].Split('_', '!')[0].Split('.')[^1];
    }

    /// <summary>Staat dit programma niet op deze pc? Bij twijfel (netwerkpad, lijst nog niet geladen) is het antwoord nee.</summary>
    public static bool IsMissing(string? target)
    {
        if (string.IsNullOrWhiteSpace(target)) return false;
        if (IsStore(target)) return Loaded is { Count: > 0 } && Find(target) == null;
        string path = Expand(target);
        return Path.IsPathFullyQualified(path) && !path.StartsWith(@"\\") && !File.Exists(path);
    }

    // ---- Lijst -----------------------------------------------------------------------------

    /// <summary>De laatst opgehaalde lijst; null zolang er nog niet gezocht is.</summary>
    public static List<ProgramEntry>? Loaded { get; private set; }

    public static ProgramEntry? Find(string? target) => target == null ? null : Loaded?.Find(p => SameTarget(p.Target, target));

    static Task<List<ProgramEntry>>? _loading;

    /// <summary>Haalt de lijst op de achtergrond (opnieuw) op.</summary>
    public static Task<List<ProgramEntry>> LoadAsync(bool refresh = false)
    {
        if (_loading == null || refresh && _loading.IsCompleted) _loading = Start();
        return _loading;

        static async Task<List<ProgramEntry>> Start()
        {
            List<ProgramEntry> list;
            try { list = await ShellThread.Run(ReadStartMenu); }
            catch (Exception ex) when (ex is COMException or InvalidOperationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { list = new(); }
            if (list.Count > 0 || Loaded == null) Loaded = list;
            return Loaded;
        }
    }

    static dynamic AppsFolder() =>
        ((dynamic)Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", throwOnError: true)!)!).NameSpace("shell:AppsFolder");

    static List<ProgramEntry> ReadStartMenu()
    {
        var list = new List<ProgramEntry>();
        foreach (dynamic item in AppsFolder().Items())
        {
            string name = item.Name, id = item.Path;
            string? path = item.ExtendedProperty("System.Link.TargetParsingPath") as string;
            if (Entry(name, id, path, string.IsNullOrEmpty(path) ? null : item.ExtendedProperty("System.Link.Arguments") as string) is { } e) list.Add(e);
        }
        return list.GroupBy(e => (e.Name.ToLowerInvariant(), e.Target.ToLowerInvariant(), e.Arguments)).Select(g => g.First())
            .OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Null = geen programma: een map, document, website of verwijderprogramma dat ook in het startmenu staat.</summary>
    internal static ProgramEntry? Entry(string name, string id, string? path, string? arguments)
    {
        if (string.IsNullOrWhiteSpace(name) || name.StartsWith("Uninstall ", StringComparison.OrdinalIgnoreCase) || name.EndsWith(" verwijderen", StringComparison.OrdinalIgnoreCase)) return null;
        if (string.IsNullOrEmpty(path)) return id.Contains("://") ? null : new ProgramEntry { Name = name, Target = StorePrefix + id };
        if (!Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)) return null;
        if (string.IsNullOrWhiteSpace(arguments) || arguments.StartsWith("--source-shortcut")) arguments = null; // alleen statistiek van Brave en Chrome
        return new ProgramEntry { Name = name, Target = Portable(path), Arguments = arguments };
    }

    public static List<ProgramEntry> Search(IEnumerable<ProgramEntry> all, string query)
    {
        var words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var compare = System.Globalization.CultureInfo.InvariantCulture.CompareInfo;
        const System.Globalization.CompareOptions loose = System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace;
        // Ook op bestandsnaam: "mstsc" vindt Verbinding met extern bureaublad.
        return all.Where(p => words.All(w => compare.IndexOf(p.Name, w, loose) >= 0 || !IsStore(p.Target) && compare.IndexOf(ShortName(p.Target), w, loose) >= 0))
            .OrderBy(p => words.Length > 0 && compare.IsPrefix(p.Name, words[0], loose) ? 0 : 1).ToList();
    }

    // ---- Starten ---------------------------------------------------------------------------

    static readonly ConcurrentDictionary<string, bool> Elevates = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Kan dit als administrator? Bij Store-apps hangt dat van het soort app af (Terminal wel, Rekenmachine niet).</summary>
    public static async Task<bool> CanElevateAsync(string target)
    {
        if (!IsStore(target)) return true;
        if (Elevates.TryGetValue(target, out bool known)) return known;
        try
        {
            return Elevates[target] = await ShellThread.Run(() =>
            {
                dynamic? item = AppsFolder().ParseName(target[StorePrefix.Length..]);
                if (item == null) return false;
                // 1 = UWP-app, die kan nooit als administrator. Niet via item.Verbs(): dat laadt het rechtsklikmenu
                // met uitbreidingen van andere programma's en kan blijven hangen.
                return item.ExtendedProperty("System.AppUserModel.HostEnvironment") is not { } host || Convert.ToInt32(host) != 1;
            });
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { return false; }
    }

    internal static ProcessStartInfo StartInfo(string target, string? arguments, bool admin)
    {
        string file = Expand(target);
        var psi = new ProcessStartInfo(file)
        {
            UseShellExecute = true, // ook .msc en .bat, en nodig voor "als administrator"
            Arguments = Environment.ExpandEnvironmentVariables(arguments ?? "").Trim(),
            WorkingDirectory = Path.IsPathFullyQualified(file) ? Path.GetDirectoryName(file) : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        };
        if (admin) psi.Verb = "runas";
        return psi;
    }

    /// <summary>Start het programma. False = de gebruiker heeft de UAC-vraag geweigerd.</summary>
    public static async Task<bool> StartAsync(CommandItem item, bool admin)
    {
        string target = item.Command!;
        if (IsMissing(target)) throw new InvalidOperationException(L.F($"{ShortName(target)} staat niet op deze pc. Kies bij deze knop opnieuw een programma."));
        if (admin && !await CanElevateAsync(target)) throw new InvalidOperationException(L.F($"{ShortName(target)} kan niet als administrator worden gestart."));
        var psi = StartInfo(target, item.Arguments, admin);
        try
        {
            Process.Start(psi)?.Dispose();
            return true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return false; } // ERROR_CANCELLED
    }
}

/// <summary>Iconen van programma's, op de achtergrond geladen. Loaded meldt (op de thread van de vensters) dat er een klaar is.</summary>
internal static class ProgramIcons
{
    static readonly ConcurrentDictionary<string, BitmapSource?> Cache = new(StringComparer.OrdinalIgnoreCase);
    static readonly ConcurrentDictionary<string, bool> Busy = new(StringComparer.OrdinalIgnoreCase);

    public static event EventHandler<EventArgs>? Loaded;

    /// <summary>Het icoon, of null als het er (nog) niet is.</summary>
    public static ImageSource? Get(string? target) => TryGet(target, out var icon) ? icon : null;

    /// <summary>False = wordt nog geladen. True met icon = null: er is geen icoon.</summary>
    public static bool TryGet(string? target, out ImageSource? icon)
    {
        icon = null;
        if (string.IsNullOrWhiteSpace(target)) return true;
        if (Cache.TryGetValue(target, out var known)) { icon = known; return true; }
        if (Busy.TryAdd(target, true)) _ = LoadAsync(target);
        return false;
    }

    public static void Preload(IEnumerable<CommandItem> items)
    {
        foreach (var i in items) if (i.IsProgram && string.IsNullOrWhiteSpace(i.Icon)) TryGet(i.Command, out _);
    }

    static async Task LoadAsync(string target)
    {
        BitmapSource? icon = null;
        try { icon = await ShellThread.Run(() => Read(Programs.Expand(target), 64)).ConfigureAwait(false); }
        catch (Exception ex) when (ex is COMException or IOException or ArgumentException or UnauthorizedAccessException) { }
        Cache[target] = icon;
        Busy.TryRemove(target, out _);
        if (Application.Current is { } app)
            _ = app.Dispatcher.InvokeAsync(() =>
            {
                foreach (var p in Programs.Loaded ?? new()) if (p.Target.Equals(target, StringComparison.OrdinalIgnoreCase)) p.IconLoaded();
                Loaded?.Invoke(null, EventArgs.Empty);
            });
    }

    static BitmapSource? Read(string path, int size)
    {
        var id = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref id, out var factory) != 0) return null;
        // 4 = SIIGBF_ICONONLY: geen miniatuur van de inhoud
        if (factory.GetImage(new SIZE { Width = size, Height = size }, 4, out var bitmap) != 0) return null;
        try
        {
            if (GetObject(bitmap, Marshal.SizeOf<BITMAP>(), out var info) == 0) return null;
            var header = new BITMAPINFOHEADER { Size = 40, Width = info.Width, Height = -Math.Abs(info.Height), Planes = 1, BitCount = 32 };
            var pixels = new byte[info.Width * Math.Abs(info.Height) * 4];
            IntPtr dc = GetDC(IntPtr.Zero);
            try { if (GetDIBits(dc, bitmap, 0, (uint)Math.Abs(info.Height), pixels, ref header, 0) == 0) return null; }
            finally { ReleaseDC(IntPtr.Zero, dc); }
            bool alpha = false;
            for (int i = 3; i < pixels.Length && !alpha; i += 4) alpha = pixels[i] != 0;
            var result = BitmapSource.Create(info.Width, Math.Abs(info.Height), 96, 96, alpha ? PixelFormats.Pbgra32 : PixelFormats.Bgr32, null, pixels, info.Width * 4);
            result.Freeze();
            return result;
        }
        finally { DeleteObject(bitmap); }
    }

    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int Width, Height; }
    [StructLayout(LayoutKind.Sequential)] struct BITMAP { public int Type, Width, Height, WidthBytes; public ushort Planes, BitsPixel; public IntPtr Bits; }
    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER { public uint Size; public int Width, Height; public ushort Planes, BitCount; public uint Compression, SizeImage; public int XPels, YPels; public uint ClrUsed, ClrImportant; }

    [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr bitmap); }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHCreateItemFromParsingName(string path, IntPtr context, ref Guid id, out IShellItemImageFactory item);
    [DllImport("gdi32.dll", EntryPoint = "GetObjectW")] static extern int GetObject(IntPtr handle, int size, out BITMAP info);
    [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr dc, IntPtr bitmap, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER info, uint usage);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr handle);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window, IntPtr dc);
}
