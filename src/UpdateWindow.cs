using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace CommandWiel;

/// <summary>Vraagt of de gebruiker wil bijwerken, met de keuze om deze versie niet meer te melden.</summary>
internal sealed class UpdateWindow : Window
{
    readonly App _app;
    readonly UpdateInfo _info;
    readonly CheckBox _skip;
    readonly Button _later = Ui.Btn(L.T("Later")), _update = Ui.Btn(L.T("Nu bijwerken"), "Primary");
    readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.Muted, TextWrapping = TextWrapping.Wrap };
    bool _busy, _launched;

    public UpdateWindow(App app, UpdateInfo info, bool automatic)
    {
        _app = app;
        _info = info;
        string version = info.Version.ToString(3);

        Ui.StyleWindow(this);
        Title = L.T("Roos Works Command Wheel – Update beschikbaar");
        Width = 540;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        // Een automatische melding is zichtbaar, maar pakt de focus niet af van het venster waarin je typt.
        Topmost = automatic;
        ShowActivated = !automatic;

        var body = new StackPanel { Margin = new Thickness(24, 20, 24, 8) };
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var img = new Image { Width = 52, Height = 52, Margin = new Thickness(0, 0, 16, 0) };
        try { img.Source = AppIcon.Large(); } catch { }
        head.Children.Add(img);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock { Text = L.T("Er is een nieuwe versie"), FontFamily = Look.Heading, FontSize = 21, FontWeight = FontWeights.SemiBold });
        titles.Children.Add(new TextBlock { Text = L.F($"Je hebt versie {Setup.CurrentVersionText}  →  nieuw: versie {version}"), Foreground = Ui.Muted, Margin = new Thickness(0, 3, 0, 0) });
        head.Children.Add(titles);
        body.Children.Add(head);

        var card = new StackPanel();
        if (info.Notes.Count > 0)
        {
            card.Children.Add(Ui.CardTitle(L.T("Wat is er nieuw")));
            foreach (var n in info.Notes)
                card.Children.Add(new TextBlock { Text = "•  " + n, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) });
        }
        var what = Ui.Help(L.T("Bij bijwerken sluit het programma even en start de nieuwe versie vanzelf. Je instellingen en commands blijven bewaard."));
        what.Foreground = Ui.B("Info"); // moet opvallen: het programma sluit even
        what.Margin = new Thickness(0, 8, 0, 0);
        card.Children.Add(what);
        body.Children.Add(Ui.Card(card, new Thickness(0)));

        _skip = new CheckBox { Content = L.F($"Niet meer vragen voor versie {version}"), Margin = new Thickness(2, 12, 0, 4), IsChecked = Updater.IsSkipped(info) };
        body.Children.Add(_skip);

        var footer = new DockPanel { Margin = new Thickness(24, 4, 24, 20) };
        foreach (var b in new[] { _update, _later })
        {
            b.MinWidth = 110;
            b.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(b, Dock.Right);
            footer.Children.Add(b);
        }
        footer.Children.Add(_status);
        _later.Click += (_, _) => Close();
        _update.Click += async (_, _) => await UpdateAsync();

        var root = new StackPanel();
        root.Children.Add(body);
        root.Children.Add(footer);
        Content = root;

        Closing += (_, e) =>
        {
            if (_busy) { e.Cancel = true; return; }
            if (!_launched) Updater.Skip(_info, _skip.IsChecked == true); // geldt ook bij sluiten met het kruisje
        };
    }

    async Task UpdateAsync()
    {
        SetBusy(true, L.T("Downloaden…"));
        try
        {
            string exe = await Updater.DownloadAsync(_info);
            SetBusy(false, "");
            if (!_app.CanCloseForUpdate())
            {
                _status.Text = L.T("Rond eerst je openstaande wijzigingen af.");
                return;
            }
            Updater.Launch(exe);
            _launched = true;
            Close();
        }
        catch (Exception ex)
        {
            SetBusy(false, "");
            Dialog.Message(this, DialogKind.Error, L.T("Bijwerken is niet gelukt"), ex.Message);
        }
    }

    void SetBusy(bool busy, string text)
    {
        _busy = busy;
        _status.Text = text;
        _later.IsEnabled = _update.IsEnabled = _skip.IsEnabled = !busy;
    }
}
