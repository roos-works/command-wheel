using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace CommandWiel;

/// <summary>Klein venster met de versie, de licentie en een controle op updates. Te openen via het systeemvak-icoon.</summary>
internal sealed class AboutWindow : Window
{
    public AboutWindow(App app)
    {
        Ui.StyleWindow(this);
        Title = L.T("Roos Works Command Wheel – About");
        Width = 440;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;

        var body = new StackPanel { Margin = new Thickness(24, 22, 24, 4) };
        var img = new Image { Width = 64, Height = 64, HorizontalAlignment = HorizontalAlignment.Center };
        try { img.Source = AppIcon.Large(); } catch { }
        body.Children.Add(img);
        body.Children.Add(new TextBlock
        {
            Text = "Roos Works Command Wheel", FontFamily = Look.Heading, FontSize = 21, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 10, 0, 0),
        });
        body.Children.Add(new TextBlock
        {
            Text = VersionText(), Foreground = Ui.Muted, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 16),
        });

        var card = new StackPanel();
        var check = Ui.Btn(L.T("Check for updates"), "Primary");
        check.HorizontalAlignment = HorizontalAlignment.Center;
        var result = Ui.Help(L.T("Er wordt ook automatisch gecontroleerd."));
        result.TextAlignment = TextAlignment.Center;
        result.Margin = new Thickness(0, 8, 0, 0);
        check.Click += async (_, _) =>
        {
            check.IsEnabled = false;
            result.Text = L.T("Bezig met controleren…");
            result.Text = await app.CheckForUpdatesAsync(manual: true);
            check.IsEnabled = true;
        };
        card.Children.Add(check);
        card.Children.Add(result);
        if (Updater.Enabled) body.Children.Add(Ui.Card(card, new Thickness(0)));

        var report = Ui.Btn(L.T("Fout melden…"));
        report.HorizontalAlignment = HorizontalAlignment.Center;
        report.Margin = new Thickness(0, 14, 0, 0);
        report.Click += (_, _) => new BugReportWindow { Owner = this }.ShowDialog();
        body.Children.Add(report);

        var link = new Hyperlink(new Run(L.T("Licentie en gebruiksberichten bekijken"))) { Foreground = Ui.Accent };
        link.Click += (_, _) => LicenseWindow.Show(this);
        body.Children.Add(new TextBlock(link) { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 16, 0, 0) });
        body.Children.Add(new TextBlock
        {
            Text = "© 2026 Roos Works", Foreground = Ui.Muted, FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 6, 0, 0),
        });

        var close = Ui.Btn(L.T("Sluiten"));
        close.MinWidth = 110;
        close.IsCancel = true;
        close.HorizontalAlignment = HorizontalAlignment.Center;
        close.Margin = new Thickness(24, 16, 24, 12);
        close.Click += (_, _) => Close();

        var root = new StackPanel();
        root.Children.Add(body);
        root.Children.Add(Ui.WithCredit(close));
        Content = root;
    }

    /// <summary>De geïnstalleerde versie; draait er een losse kopie, dan staat die er ook bij.</summary>
    static string VersionText()
    {
        string mine = Setup.CurrentVersionText;
        if (Setup.RunningFromInstallDir) return L.F($"Versie {mine}");
        return Setup.InstalledVersion is { } v
            ? L.F($"Geïnstalleerde versie: {v.ToString(3)}\nNu gestart: losse kopie, versie {mine}")
            : L.F($"Versie {mine} (losse kopie, niet geïnstalleerd)");
    }
}
