using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;

namespace CommandWiel;

internal sealed class App : Application
{
    HotkeyManager _hotkeys = null!;
    TrayIcon _tray = null!;
    WheelWindow? _wheel;
    SettingsWindow? _settingsWindow;
    CommandEditorWindow? _editorWindow;
    DateTime _ignoreWatcherUntil;
    FileSystemWatcher? _watcher;
    DispatcherTimer? _reloadDebounce;
    Hotkey _currentHotkey;

    public AppSettings Settings { get; private set; } = new();
    public List<CommandItem> Commands { get; private set; } = new();
    public static bool IsElevated => Environment.IsPrivilegedProcess;

    /// <summary>Alleen voor de --render ontwikkelmodus: app-gegevens zetten zonder op te starten.</summary>
    internal void InitForPreview(AppSettings settings, List<CommandItem> commands)
    {
        _previewOnly = true;
        Settings = settings;
        Commands = commands;
        Ui.Install(this);
        Ui.SetTheme(settings.UiTheme);
    }

    /// <summary>Alleen voor --selftest-language: genoeg om instellingen echt op te slaan (in de testmap).</summary>
    internal void InitForSaving()
    {
        if (!Setup.IsTestMode) throw new InvalidOperationException("Alleen in een testmap");
        _hotkeys = new HotkeyManager();
        _tray = new TrayIcon(this);
    }

    internal SettingsWindow? OpenSettingsWindow => _settingsWindow;
    internal CommandEditorWindow? OpenEditorWindow => _editorWindow;
    internal string TrayMenuText => _tray.MenuText;
    internal System.Windows.Controls.ContextMenu TrayMenu() => TrayIcon.BuildMenu(this);
    internal void EndSaving() { _hotkeys.Dispose(); _tray.Dispose(); }

    bool _previewOnly;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (_previewOnly) return; // --render: niets registreren of laden
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Ui.Install(this);
        DispatcherUnhandledException += (_, ex) =>
        {
            // Bewust de standaardmelding van Windows: die werkt ook als de eigen vensters het probleem zijn.
            MessageBox.Show(L.T("Onverwachte fout: ") + ex.Exception.Message, "Roos Works Command Wheel",
                MessageBoxButton.OK, MessageBoxImage.Error);
            ex.Handled = true;
        };

        var args = Environment.GetCommandLineArgs().Skip(1).ToArray();
        Settings = ConfigStore.LoadSettings(out bool firstRun);
        L.Set(Settings.Language);
        Ui.SetTheme(Settings.UiTheme);

        // ---- Installatie / update / verwijderen ----
        if (args.Contains("--uninstall"))
        {
            new SetupWindow(SetupMode.Uninstall, this).ShowDialog();
            Shutdown();
            return;
        }
        // Nieuwe installatie: eerst akkoord. Bij bijwerken juist eerst de oude versie vervangen: t/m v1.12 kent die de
        // licentievraag niet, dus wie weigerde kon daarmee zonder akkoord verder. De nieuwe versie vraagt het bij elke start.
        bool updating = !Setup.RunningFromInstallDir && Setup.IsInstalled;
        if (!updating && !LicenseAcceptance.Ensure() || !HandleSetupOnStartup() || !LicenseAcceptance.Ensure())
        {
            Shutdown();
            return;
        }

        if (Setup.IsTestMode)
        {
            // tools\test-license.ps1: tot hier komt alleen wie akkoord is. Niet echt starten, dat raakt sneltoetsen en autostart.
            System.IO.File.WriteAllText(Path.Combine(Setup.TestRoot!, "gestart.txt"), Setup.CurrentVersionText);
            // tools\test-reporting.ps1: berichten naar een ontvanger op deze pc, om te zien wat er bij het starten verstuurd wordt.
            if (Environment.GetEnvironmentVariable("COMMANDWIEL_TEST_REPORT_URL") is { Length: > 0 } url && new Uri(url).IsLoopback)
            {
                RoosWorksReporting.Address = new Uri(url);
                UsageReporting.Start();
                var wait = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                wait.Tick += (_, _) => Shutdown();
                wait.Start();
                return;
            }
            Shutdown();
            return;
        }

        // ---- Eén exemplaar tegelijk ----
        _mutex = new Mutex(false, @"Local\RoosWorksCommandWheel.SingleInstance");
        try { _ownsMutex = _mutex.WaitOne(args.Contains("--restart") ? 8000 : 0); }
        catch (AbandonedMutexException) { _ownsMutex = true; }
        if (!_ownsMutex)
        {
            Dialog.Message(null, DialogKind.Info, L.T("Roos Works Command Wheel draait al"), L.T("Je vindt het icoon in het systeemvak (rechtsonder)."));
            Shutdown();
            return;
        }
        if (args.Contains("--installed")) firstRun = true;
        bool updated = args.Contains("--updated");
        bool startEmpty = ChooseFirstSet();
        ListenForExitSignal();

        ReloadCommands(notify: false);
        LastUsed.Load();
        StartupHelper.Apply(Settings.StartWithWindows);

        _hotkeys = new HotkeyManager();
        _hotkeys.Pressed += OnHotkey;
        _hotkeys.CommandPressed += OnCommandHotkey;
        _tray = new TrayIcon(this);

        if (!Hotkey.TryParse(Settings.Hotkey, out _currentHotkey) || !_hotkeys.Register(_currentHotkey))
        {
            _tray.Notify(L.T("Sneltoets niet beschikbaar"),
                L.F($"{Settings.Hotkey} is al in gebruik. Kies een andere sneltoets in de instellingen."), true);
            ShowSettings();
        }
        else if (updated)
        {
            _tray.Notify(L.T("Roos Works Command Wheel bijgewerkt"), L.F($"Je gebruikt nu versie {Setup.CurrentVersionText}. Instellingen en commands zijn bewaard."));
        }
        else if (firstRun)
        {
            _tray.Notify(L.T("Roos Works Command Wheel draait"),
                L.F($"Druk op {_currentHotkey} in een PowerShell- of cmd-venster. Rechtsklik op dit icoon voor instellingen."));
        }
        _tray.Update(_currentHotkey);
        RegisterCommandHotkeys(notify: true);
        WatchCommandsFile();
        StartUpdateChecks();
        UsageReporting.Start(); // hier is altijd al akkoord gegeven
        if (startEmpty) EditCommands();
    }

    /// <summary>
    /// Is er nog geen set, dan kiest de gebruiker er een. Zonder keuze sluiten geeft de basisset. True = de gebruiker koos een leeg wiel.
    /// Hoort voor ListenForExitSignal: sluit een installer ons af terwijl de vraag open staat, dan mag er niets bewaard worden.
    /// </summary>
    internal bool ChooseFirstSet()
    {
        if (System.IO.File.Exists(ConfigStore.CommandsPath)) return false;
        var start = new StartWindow(Settings);
        start.ShowDialog();
        try { ConfigStore.SaveCommands(start.Chosen ?? Profiles.Basic()); }
        catch { return false; } // ReloadCommands probeert het opnieuw en meldt de fout
        return start.Chosen?.Count == 0;
    }

    // ---- Updates ---------------------------------------------------------------------------

    static readonly TimeSpan CheckInterval = TimeSpan.FromHours(24), AskAgainAfter = TimeSpan.FromHours(24);
    DispatcherTimer? _updateTimer;
    DateTime _lastCheck = DateTime.MinValue, _lastAsked = DateTime.MinValue;
    Version? _lastAskedVersion;
    UpdateWindow? _updateWindow;

    /// <summary>Kort na het opstarten en daarna elke 24 uur; bij geen verbinding na een kwartier opnieuw.</summary>
    void StartUpdateChecks()
    {
        if (!Updater.Enabled) return;
        _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        _updateTimer.Tick += async (_, _) =>
        {
            _updateTimer.Interval = TimeSpan.FromMinutes(15);
            Updater.CleanUp();
            if (DateTime.UtcNow - _lastCheck < CheckInterval) return;
            // Niet storen terwijl het wiel open is of er getypt wordt.
            if (_wheel != null || InputSender.IsBusy) { _updateTimer.Interval = TimeSpan.FromSeconds(30); return; }
            await CheckForUpdatesAsync(manual: false);
        };
        _updateTimer.Start();
    }

    /// <summary>Kijkt of er een nieuwe versie is en vraagt dan of de gebruiker wil bijwerken. Geeft de uitkomst als tekst terug.</summary>
    public async Task<string> CheckForUpdatesAsync(bool manual)
    {
        try
        {
            var info = await Updater.GetLatestAsync();
            _lastCheck = DateTime.UtcNow;
            if (!Updater.IsNewer(info)) return L.F($"Je gebruikt de nieuwste versie ({Setup.CurrentVersionText}).");

            bool askedRecently = info.Version == _lastAskedVersion && DateTime.UtcNow - _lastAsked < AskAgainAfter - TimeSpan.FromMinutes(30); // iets ruimer, zodat de controle van morgen weer vraagt
            if (_updateWindow != null) { if (manual) _updateWindow.Activate(); }
            else if (manual || (!Updater.IsSkipped(info) && !askedRecently))
            {
                _lastAsked = DateTime.UtcNow;
                _lastAskedVersion = info.Version;
                _updateWindow = new UpdateWindow(this, info, automatic: !manual);
                _updateWindow.Closed += (_, _) => _updateWindow = null;
                _updateWindow.Show();
            }
            return L.F($"Versie {info.Version.ToString(3)} is beschikbaar.");
        }
        catch (Exception ex)
        {
            return L.T("Controleren is niet gelukt: ") + ex.Message;
        }
    }

    /// <summary>Sluit de open vensters, met de gewone vraag om wijzigingen op te slaan. False = de gebruiker annuleerde of er wordt nog getypt.</summary>
    public bool CanCloseForUpdate()
    {
        if (InputSender.IsBusy) return false;
        _editorWindow?.Close();
        if (_editorWindow != null) return false;
        _settingsWindow?.Close();
        return _settingsWindow == null;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_previewOnly) { base.OnExit(e); return; }
        UsageReporting.Stop();
        _updateTimer?.Stop();
        _watcher?.Dispose();
        _hotkeys?.Dispose();
        _tray?.Dispose();
        _exitSignal?.Dispose();
        if (_ownsMutex) { try { _mutex?.ReleaseMutex(); } catch { } }
        _mutex?.Dispose();
        base.OnExit(e);
    }

    Mutex? _mutex;
    bool _ownsMutex;
    EventWaitHandle? _exitSignal;

    /// <summary>Een installer/update kan ons via een benoemd signaal netjes laten afsluiten.</summary>
    void ListenForExitSignal()
    {
        try
        {
            _exitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, Setup.ExitEventName);
            var signal = _exitSignal;
            var t = new Thread(() =>
            {
                try
                {
                    signal.WaitOne();
                    Dispatcher.InvokeAsync(Shutdown);
                }
                catch (ObjectDisposedException) { }
            }) { IsBackground = true, Name = "ExitSignal" };
            t.Start();
        }
        catch { /* niet fatal: dan sluit de installer ons geforceerd af */ }
    }

    /// <summary>
    /// Bepaalt bij het opstarten of er geïnstalleerd/bijgewerkt moet worden.
    /// Geeft false terug als dit exemplaar moet stoppen (bv. omdat de geïnstalleerde versie is gestart).
    /// </summary>
    bool HandleSetupOnStartup()
    {
        if (Setup.RunningFromInstallDir) return true;
        var installed = Setup.InstalledVersion;
        var mine = Setup.CurrentVersion;

        if (installed == null)
            return new SetupWindow(SetupMode.Install, this).ShowSetup();
        if (mine > installed)
            // Na "Nu bijwerken" is er al toestemming gegeven: dan niet nog eens vragen.
            return new SetupWindow(SetupMode.Update, this, installed, Environment.GetCommandLineArgs().Contains(Updater.ApplyArgument)).ShowSetup();
        if (mine == installed)
        {
            // Zelfde versie al geïnstalleerd: gewoon de geïnstalleerde starten.
            Setup.LaunchInstalled();
            return false;
        }
        return new SetupWindow(SetupMode.NewerInstalled, this, installed).ShowSetup();
    }

    // ---- Wiel ------------------------------------------------------------

    void OnHotkey()
    {
        if (_wheel != null) { _wheel.Cancel(); return; }
        if (_confirming) return;
        if (InputSender.IsBusy) { NotifyBusy(); return; } // het wiel zou de getypte tekens opvangen

        IntPtr target = Native.GetForegroundWindow();
        var wheel = new WheelWindow(Settings, Themes.Get(Settings), Commands, _currentHotkey, lastUsed: LastUsed.Find(Commands));
        _wheel = wheel;
        wheel.Closed += (_, _) =>
        {
            _wheel = null;
            if (wheel.SettingsRequested) ShowSettings();
            else if (wheel.EditorRequested) EditCommands();
            else if (wheel.Chosen is { } item)
            {
                // Pas na het sluiten van het wiel, want er kan nog een vraag komen.
                Dispatcher.InvokeAsync(() => RunItem(target, item, wheel.TerminalRequested));
            }
        };
        wheel.Show();
    }

    bool _confirming;

    /// <summary>Voert een gekozen command uit: eerst de invulvelden, dan bij een riskant command de bevestiging (met de ingevulde tekst).</summary>
    void RunItem(IntPtr target, CommandItem item, bool terminal)
    {
        if (_confirming) return;
        var chosen = item;
        _confirming = true;
        try
        {
            if (!item.IsClipboard && FillIn.Has(item.FillText))
            {
                if (InputSender.IsBusy) { NotifyBusy(); return; }
                if (FillInWindow.Ask(item) is not { } filled) return;
                item = filled;
            }
            if (item.Confirm == true && !AskConfirm(item, terminal)) return;
        }
        finally { _confirming = false; }
        LastUsed.Remember(chosen, save: Settings.LastUsedFirst);
        if (item.IsOpener) _ = OpenAsync(item, admin: terminal);
        else if (terminal) OpenInTerminal(item);
        else _ = SendCommandAsync(target, item);
    }

    /// <summary>Opent een website of RDP-verbinding, of start een programma.</summary>
    async Task OpenAsync(CommandItem item, bool admin)
    {
        await EnterReleasedAsync();
        try
        {
            if (item.IsWebsite) Browsers.Open(item);
            else if (item.IsRdp) Rdp.Open(item);
            else await Programs.StartAsync(item, admin || item.Admin == true);
        }
        catch (Exception ex) { _tray.Notify(L.F($"'{item.DisplayLabel}' openen is mislukt"), ex.Message, true); }
    }

    /// <summary>Met Enter gekozen of bevestigd: wachten tot die los is, anders komt hij door herhaling ook in het volgende venster.</summary>
    static async Task EnterReleasedAsync()
    {
        for (int i = 0; i < 100 && Native.IsKeyDown(0x0D); i++) await Task.Delay(15);
    }

    internal bool AskConfirm(CommandItem item, bool terminal)
    {
        string text = (item.IsClipboard ? GetClipboardText() : item.IsProgram ? $"{Programs.Expand(item.Command!)} {item.Arguments}" : item.IsRdpFile ? Programs.Expand(item.Rdp!.File ?? "") : item.Command ?? "").Trim();
        if (text.Length > 400) text = text[..400] + "…";
        if (item.IsWebsite)
            return Dialog.Confirm(null, L.F($"'{item.DisplayLabel}' openen?"), L.F($"Deze website wordt geopend in {item.Browser ?? L.T("je standaardbrowser")}{(item.Private == true ? L.T(", in een privévenster") : "")}:"),
                L.T("Doorgaan"), danger: true, command: text);
        if (item.IsRdp)
            return Dialog.Confirm(null, L.F($"'{item.DisplayLabel}' openen?"), L.T("Er wordt een RDP-verbinding gemaakt met:"), L.T("Doorgaan"), danger: true, command: text);
        if (item.IsProgram)
            return Dialog.Confirm(null, L.F($"'{item.DisplayLabel}' starten?"), L.F($"Dit programma wordt gestart{(terminal || item.Admin == true ? L.T(" als administrator") : "")}:"),
                L.T("Doorgaan"), danger: true, command: text);
        bool cursor = !item.IsClipboard && !item.IsText && text.Contains("{cursor}");
        bool enter = !cursor && (terminal ? UseEnter(item, Settings) : item.PressesEnter(Settings.PressEnterByDefault));
        string what = terminal
            ? (UseAdmin(item, Settings) ? L.T("geopend in PowerShell als administrator") : L.T("geopend in een nieuw PowerShell-venster"))
            : UseTarget(item, Settings) == TargetMode.ClickToChoose ? L.T("geplakt op de plek die je hierna aanklikt") : L.T("geplakt in het laatst actieve venster");
        if (item.IsText)
            return Dialog.Confirm(null, L.F($"'{item.DisplayLabel}' plakken?"),
                L.F($"Deze tekst wordt {what}{(enter ? L.T(", gevolgd door Enter") : L.T(", zonder Enter"))}:"), L.T("Doorgaan"), danger: true, command: text);
        return Dialog.Confirm(null, L.F($"'{item.DisplayLabel}' uitvoeren?"),
            L.F($"Dit command wordt {what}{(enter ? L.T(" en direct uitgevoerd") : L.T(", zonder Enter"))}:"), L.T("Doorgaan"), danger: true, command: text);
    }

    internal static TargetMode UseTarget(CommandItem item, AppSettings s) => item.Target ?? s.TargetMode;
    internal static bool UseAdmin(CommandItem item, AppSettings s) => item.Admin ?? s.RightClickAdmin;
    internal static bool UseEnter(CommandItem item, AppSettings s) => item.Enter ?? s.RightClickEnter;

    void OpenInTerminal(CommandItem item)
    {
        try { TerminalLauncher.Open(item.Command!, UseAdmin(item, Settings), UseEnter(item, Settings)); }
        catch (Exception ex) { _tray.Notify(L.T("PowerShell openen mislukt"), ex.Message, true); }
    }

    Hotkey CancelHotkey => Hotkey.TryParseCancel(Settings.CancelHotkey, out var hk) ? hk : new Hotkey(default, System.Windows.Input.Key.Escape);

    void NotifyBusy() => _tray.Notify(L.T("Er wordt nog getypt"), L.F($"Wacht tot het klaar is, of druk op {CancelHotkey} om te annuleren."));

    async Task SendCommandAsync(IntPtr target, CommandItem item)
    {
        if (InputSender.IsBusy) { NotifyBusy(); return; }
        await EnterReleasedAsync();

        string text;
        if (item.IsClipboard)
        {
            text = GetClipboardText();
            if (text.Length == 0)
            {
                _tray.Notify(L.T("Klembord is leeg"), L.T("Er staat geen tekst op het klembord om te plakken."), true);
                return;
            }
        }
        else text = item.Command ?? "";

        if (UseTarget(item, Settings) == TargetMode.ClickToChoose)
        {
            var point = await ClickTargetPicker.PickAsync(item.DisplayLabel);
            if (point is not { } p) return;
            target = Native.RootWindowFromPoint(p);
            if (!CheckElevation(target)) return;
            await Task.Delay(60);
            await InputSender.ClickAtAsync(p);
        }
        else
        {
            // Eigen vensters (bv. instellingen) zijn geen zinvol doel.
            if (target != IntPtr.Zero)
            {
                Native.GetWindowThreadProcessId(target, out uint pid);
                if (pid == (uint)Environment.ProcessId) target = IntPtr.Zero;
            }
            if (!CheckElevation(target)) return;
        }

        bool enter = item.PressesEnter(Settings.PressEnterByDefault);
        try
        {
            // Per command overschrijfbaar; "Klembord typen" typt altijd met toetsenbord-emulatie (standaard snelheid Normaal).
            PasteMethod method = item.IsClipboardType ? PasteMethod.Keyboard : item.UseMethod(Settings.PasteMethod);
            TypingSpeed speed = item.IsClipboardType ? item.Speed ?? TypingSpeed.Normal : item.Speed ?? Settings.TypingSpeed;
            var cancel = CancelHotkey;
            bool completed = await InputSender.SendAsync(target, text, enter, method, !item.IsClipboard && !item.IsText, speed, cancel,
                item.IsText ? RichText.ClipboardData(item) : null);
            if (!completed) _tray.Notify(L.T("Typen geannuleerd"), L.F($"Gestopt met {cancel}; de rest van de tekst is niet getypt."));
        }
        catch (Exception ex)
        {
            _tray.Notify(L.T("Plakken mislukt"), ex.Message, true);
        }
    }

    bool CheckElevation(IntPtr target)
    {
        if (IsElevated || !Native.IsWindowElevated(target)) return true;
        _tray.Notify(L.T("Venster draait als administrator"),
            L.T("Windows blokkeert invoer naar vensters met administratorrechten. Kies in het menu van het " +
            "systeemvak-icoon 'Opnieuw starten als administrator'."), true);
        return false;
    }

    public static string GetClipboardText()
    {
        for (int i = 0; i < 5; i++)
        {
            try { return Clipboard.ContainsText() ? Clipboard.GetText() : ""; }
            catch (System.Runtime.InteropServices.COMException) { System.Threading.Thread.Sleep(30); }
        }
        return "";
    }
    // ---- Instellingen ----------------------------------------------------

    public void ShowSettings()
    {
        if (_settingsWindow != null)
        {
            if (_settingsWindow.WindowState == WindowState.Minimized) _settingsWindow.WindowState = WindowState.Normal;
            _settingsWindow.Activate();
            return;
        }
        _settingsWindow = new SettingsWindow(this);
        _settingsWindow.Closed += (_, _) => { _settingsWindow = null; ResumeHotkey(); };
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    /// <summary>Andere taal gekozen: het instellingenvenster opnieuw opbouwen, op dezelfde plek en hetzelfde tabblad.</summary>
    public void ReopenSettings()
    {
        if (_settingsWindow is not { } old) return;
        var fresh = new SettingsWindow(this);
        fresh.TakePlaceOf(old);
        old.Close();
        _settingsWindow = fresh;
        fresh.Closed += (_, _) => { _settingsWindow = null; ResumeHotkey(); };
        fresh.Show();
        fresh.Activate();
        fresh.ConfirmSaved();
    }

    /// <summary>Past nieuwe instellingen toe. Geeft een foutmelding terug, of null als alles gelukt is.</summary>
    public string? ApplySettings(AppSettings s)
    {
        s.Normalize();
        if (!Hotkey.TryParse(s.Hotkey, out var hk))
            return L.F($"'{s.Hotkey}' is geen geldige sneltoets.");
        if (Hotkey.TryParseCancel(s.CancelHotkey, out var cancel) && cancel == hk)
            return L.F($"{hk} kan niet zowel het wiel openen als het typen annuleren. Kies twee verschillende sneltoetsen.");

        if (!_hotkeys.Register(hk))
        {
            _hotkeys.Register(_currentHotkey);
            return L.F($"De sneltoets {hk} is al in gebruik door Windows of een ander programma. Kies een andere combinatie.");
        }

        _currentHotkey = hk;
        Settings = s;
        Ui.SetTheme(s.UiTheme);
        if (L.Resolve(s.Language) != L.Code)
            L.Set(s.Language);
        ConfigStore.SaveSettings(s);
        StartupHelper.Apply(s.StartWithWindows);
        _tray.Update(hk);
        RegisterCommandHotkeys(notify: true);
        _editorWindow?.OnSettingsChanged();
        return null;
    }

    /// <summary>De command-editor heeft plekken toegevoegd: alleen het aantal knoppen per ring aanpassen.</summary>
    public void SaveSlotCount(int slots)
    {
        int before = Settings.SlotCount;
        var s = Settings.Clone();
        s.SlotCount = slots;
        s.Normalize();
        ConfigStore.SaveSettings(s);
        Settings = s;
        _settingsWindow?.OnSlotCountSaved(before, s.SlotCount);
    }

    /// <summary>Tijdelijk uitschakelen terwijl de gebruiker een nieuwe sneltoets intoetst.</summary>
    public void SuspendHotkey()
    {
        _hotkeys.Unregister();
        _hotkeys.UnregisterCommands();
    }

    public void ResumeHotkey()
    {
        _hotkeys.Register(_currentHotkey);
        RegisterCommandHotkeys(notify: false);
    }

    public Hotkey MainHotkey => _currentHotkey;
    public Hotkey TypingCancelHotkey => CancelHotkey;

    /// <summary>Het command dat deze sneltoets al gebruikt, of null.</summary>
    public CommandItem? FindCommandByHotkey(Hotkey hk) =>
        AllItems(Commands).FirstOrDefault(i => Hotkey.TryParse(i.Hotkey, out var h) && h == hk);

    // ---- Sneltoetsen per command -------------------------------------------------------------

    readonly List<CommandItem> _hotkeyItems = new();

    internal static IEnumerable<CommandItem> AllItems(IEnumerable<CommandItem> items)
    {
        foreach (var i in items)
        {
            yield return i;
            if (i.IsGroup) foreach (var c in AllItems(i.Items!)) yield return c;
        }
    }

    /// <summary>(Her)registreert de sneltoetsen van alle commands.</summary>
    void RegisterCommandHotkeys(bool notify)
    {
        if (_hotkeys == null) return;
        _hotkeyItems.Clear();
        var keys = new List<Hotkey>();
        var problems = new List<string>();
        var seen = new HashSet<Hotkey> { _currentHotkey };
        foreach (var item in AllItems(Commands))
        {
            if (string.IsNullOrWhiteSpace(item.Hotkey) || !item.IsExecutable) continue;
            if (!Hotkey.TryParse(item.Hotkey, out var hk)) { problems.Add(L.F($"{item.DisplayLabel}: '{item.Hotkey}' is ongeldig")); continue; }
            if (!seen.Add(hk)) { problems.Add(L.F($"{item.DisplayLabel}: {hk} wordt al gebruikt")); continue; }
            _hotkeyItems.Add(item);
            keys.Add(hk);
        }
        var ok = _hotkeys.RegisterCommands(keys);
        for (int i = 0; i < ok.Length; i++)
            if (!ok[i]) problems.Add(L.F($"{_hotkeyItems[i].DisplayLabel}: {keys[i]} is al in gebruik door Windows of een ander programma"));
        if (notify && problems.Count > 0)
            _tray?.Notify(L.T("Niet alle sneltoetsen werken"), string.Join("\n", problems.Take(4)), true);
    }

    void OnCommandHotkey(int index)
    {
        if (index < 0 || index >= _hotkeyItems.Count) return;
        _wheel?.Cancel();
        IntPtr target = Native.GetForegroundWindow();
        RunItem(target, _hotkeyItems[index], terminal: false);
    }

    // ---- Commands ----------------------------------------------------------

    public bool ReloadCommands(bool notify)
    {
        try
        {
            Commands = ConfigStore.LoadCommands();
            ProgramIcons.Preload(AllItems(Commands));
            RegisterCommandHotkeys(notify);
            if (notify) _tray?.Notify(L.T("Commands geladen"), L.F($"{Ring.Count(Commands)} knoppen in de hoofdring."));
            _settingsWindow?.RefreshPreview();
            return true;
        }
        catch (Exception ex)
        {
            if (Commands.Count == 0) Commands = DefaultCommands.Create();
            string msg = L.T("Fout in commands.json: ") + ex.Message + L.T(" De vorige versie blijft in gebruik.");
            if (_tray != null) _tray.Notify(L.T("Commands niet geladen"), msg, true);
            else Dialog.Message(null, DialogKind.Warning, L.T("Commands niet geladen"), msg);
            return false;
        }
    }

    void WatchCommandsFile()
    {
        _reloadDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _reloadDebounce.Tick += (_, _) =>
        {
            _reloadDebounce.Stop();
            if (DateTime.UtcNow < _ignoreWatcherUntil) return;
            ReloadCommands(notify: true);
            _editorWindow?.OnExternalChange();
        };

        _watcher = new FileSystemWatcher(ConfigStore.Dir, "commands.json")
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            EnableRaisingEvents = true,
        };
        FileSystemEventHandler h = (_, _) => Dispatcher.InvokeAsync(() => { _reloadDebounce.Stop(); _reloadDebounce.Start(); });
        _watcher.Changed += h;
        _watcher.Created += h;
        _watcher.Renamed += (_, _) => Dispatcher.InvokeAsync(() => { _reloadDebounce.Stop(); _reloadDebounce.Start(); });
    }

    /// <summary>Opent de editor en laat daar een bestand kiezen; pas na Opslaan is de import definitief.</summary>
    public void ImportCommands()
    {
        EditCommands();
        _editorWindow?.Import();
    }

    /// <summary>Opent de editor bij de knop op deze plek in de hoofdring (klik in het voorbeeld van de instellingen).</summary>
    public void EditCommandAt(int index)
    {
        EditCommands();
        _editorWindow?.SelectSlot(index, index < Commands.Count ? Commands[index] : CommandItem.Empty);
    }

    public void EditCommands()
    {
        if (_editorWindow != null)
        {
            if (_editorWindow.WindowState == WindowState.Minimized) _editorWindow.WindowState = WindowState.Normal;
            _editorWindow.Activate();
            return;
        }
        _editorWindow = new CommandEditorWindow(this);
        _editorWindow.Closed += (_, _) => _editorWindow = null;
        _editorWindow.Show();
        _editorWindow.Activate();
    }

    AboutWindow? _aboutWindow;

    public void ShowAbout()
    {
        if (_aboutWindow == null)
        {
            _aboutWindow = new AboutWindow(this);
            Ui.CenterOnPrimary(_aboutWindow);
            _aboutWindow.Closed += (_, _) => _aboutWindow = null;
            _aboutWindow.Show();
        }
        if (_aboutWindow.WindowState == WindowState.Minimized) _aboutWindow.WindowState = WindowState.Normal;
        _aboutWindow.Activate();
    }

    /// <summary>Opslaan vanuit de editor: direct toepassen, zonder melding van de bestandsbewaker.</summary>
    public void SaveCommands(List<CommandItem> commands)
    {
        _ignoreWatcherUntil = DateTime.UtcNow.AddSeconds(2);
        ConfigStore.SaveCommands(commands);
        Commands = commands.ConvertAll(c => c.DeepClone());
        ProgramIcons.Preload(AllItems(Commands));
        RegisterCommandHotkeys(notify: true);
        _settingsWindow?.RefreshPreview();
    }

    public void OpenConfigFolder()
    {
        Directory.CreateDirectory(ConfigStore.Dir);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{ConfigStore.Dir}\"") { UseShellExecute = true });
    }

    /// <summary>Vanuit de instellingen: installeren (losse versie) of verwijderen (geïnstalleerde versie).</summary>
    public void InstallFromSettings()
    {
        var w = new SetupWindow(Setup.IsInstalled ? SetupMode.Update : SetupMode.Install, this, Setup.InstalledVersion);
        if (!w.ShowSetup()) Shutdown(); // de geïnstalleerde versie neemt het over
    }

    public void UninstallFromSettings()
    {
        var w = new SetupWindow(SetupMode.Uninstall, this);
        w.ShowDialog();
        if (w.Uninstalled) Shutdown();
    }

    public void RestartAsAdmin()
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--restart")
            {
                UseShellExecute = true,
                Verb = "runas",
            });
            Shutdown();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // UAC-vraag geannuleerd: gewoon doordraaien.
        }
    }
}

/// <summary>Start met Windows via HKCU\...\Run.</summary>
internal static class StartupHelper
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Name = "Roos Works Command Wheel";

    public static void Apply(bool enabled)
    {
        if (Setup.IsTestMode) return;
        // Een losse (niet-geïnstalleerde) kopie mag de autostart van de geïnstalleerde versie niet overnemen.
        if (!Setup.RunningFromInstallDir && Setup.IsInstalled) return;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (key == null) return;
            if (enabled) key.SetValue(Name, $"\"{Environment.ProcessPath}\"");
            else if (key.GetValue(Name) != null) key.DeleteValue(Name, false);
        }
        catch { /* niet fataal */ }
    }

    public static void Remove()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (key?.GetValue(Name) != null) key.DeleteValue(Name, false);
        }
        catch { }
    }

    /// <summary>Autostart direct naar een bepaald exe-pad zetten (bij installatie).</summary>
    public static void SetFor(string exePath, bool enabled)
    {
        if (Setup.IsTestMode) return;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (key == null) return;
            if (enabled) key.SetValue(Name, $"\"{exePath}\"");
            else if (key.GetValue(Name) != null) key.DeleteValue(Name, false);
        }
        catch { }
    }
}
