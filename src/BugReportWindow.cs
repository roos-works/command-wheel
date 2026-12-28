using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace CommandWiel;

/// <summary>Een fout melden bij Roos Works. Er wordt alleen iets verstuurd als de gebruiker op Versturen drukt.</summary>
internal sealed class BugReportWindow : Window
{
    internal const int MaxLength = 4000;

    /// <summary>Tekst die nog niet verstuurd is, zodat hij er na sluiten en opnieuw openen nog staat (alleen in het geheugen).</summary>
    static string _draft = "";

    internal readonly TextBox Input;
    internal readonly Button SendButton;
    internal readonly TextBlock Status, Count;
    readonly CancellationTokenSource _closed = new();
    bool _sending;

    public BugReportWindow()
    {
        Ui.StyleWindow(this);
        Title = L.T("Roos Works Command Wheel – Fout melden");
        Width = 560; Height = 560; MinWidth = 440; MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        Input = new TextBox
        {
            Text = _draft, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalContentAlignment = VerticalAlignment.Top, MinHeight = 120,
        };
        System.Windows.Automation.AutomationProperties.SetName(Input, L.T("Wat ging er mis?"));
        Count = Ui.Help("");
        Count.HorizontalAlignment = HorizontalAlignment.Right;
        // Precies de waarden die worden verstuurd.
        var along = Ui.Help(L.F($"Dit wordt meegestuurd: {UsageReporting.AppName} {UsageReporting.Version}, {UsageReporting.Os}"));
        var warning = Ui.Help(L.T("Zet geen wachtwoorden of klantgegevens in je melding. We bewaren meldingen. We kunnen niet antwoorden, tenzij je zelf je e-mailadres erbij zet."));
        Status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), MinHeight = 18 };

        var card = new DockPanel();
        foreach (var e in new UIElement[] { Status, warning, along, Count }) { DockPanel.SetDock(e, Dock.Bottom); card.Children.Add(e); }
        card.Children.Add(Input);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(24, 12, 24, 18) };
        var cancel = Ui.Btn(L.T("Annuleren"));
        cancel.MinWidth = 110;
        cancel.IsCancel = true;
        cancel.Click += (_, _) => Close();
        SendButton = Ui.Btn(L.T("Versturen"), "Primary");
        SendButton.MinWidth = 110;
        SendButton.Margin = new Thickness(8, 0, 0, 0);
        SendButton.Click += async (_, _) => await SendAsync();
        buttons.Children.Add(cancel);
        buttons.Children.Add(SendButton);

        var root = new DockPanel();
        var header = Ui.PageHeader(L.T("Fout melden"), L.T("Wat ging er mis, en wat deed je op dat moment?"));
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(header);
        root.Children.Add(buttons);
        root.Children.Add(Ui.Card(card, new Thickness(24, 0, 24, 0)));
        Content = root;

        Input.TextChanged += (_, _) => { _draft = Input.Text; if (Input.Text.Length > 0) Status.Text = ""; Refresh(); };
        Loaded += (_, _) => { Input.CaretIndex = Input.Text.Length; Input.Focus(); };
        Closed += (_, _) => _closed.Cancel();
        Refresh();
    }

    /// <summary>Wat er verstuurd wordt; een nieuwe regel telt als één teken.</summary>
    internal string Message => Input.Text.Replace("\r\n", "\n");

    void Refresh()
    {
        int length = Message.Length;
        Count.Text = L.F($"{length} van {MaxLength} tekens");
        Count.Foreground = length > MaxLength ? Ui.Warning : Ui.Muted;
        SendButton.IsEnabled = !_sending && length <= MaxLength && !string.IsNullOrWhiteSpace(Input.Text);
        Input.IsReadOnly = _sending;
    }

    async System.Threading.Tasks.Task SendAsync()
    {
        if (_sending) return;
        _sending = true;
        Refresh();
        Show(L.T("Bezig met versturen…"), Ui.Muted);
        try
        {
            var result = await UsageReporting.SendBugReportAsync(Message, _closed.Token);
            _sending = false;
            if (result == SendResult.Sent)
            {
                Input.Clear(); // ook de bewaarde tekst
                Show(L.T("Bedankt! Je melding is verstuurd."), Ui.Success);
            }
            else Show(result switch
            {
                SendResult.TooMany => L.T("Er zijn te veel meldingen verstuurd. Je tekst blijft staan; probeer het later opnieuw."),
                SendResult.Refused => L.T("De melding is niet aangenomen, door een fout in de app. Je tekst blijft staan."),
                _ => L.T("Versturen is niet gelukt. Je tekst blijft staan; probeer het later opnieuw."),
            }, Ui.Warning);
        }
        catch (OperationCanceledException) { } // venster gesloten
        finally { _sending = false; Refresh(); }
    }

    void Show(string text, System.Windows.Media.Brush color) { Status.Text = text; Status.Foreground = color; }
}
