using System;
using System.Linq;

namespace CommandWiel;

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        // Schermafbeeldingen ook maken als er geen beeldscherm is, zoals bij een verbroken Extern bureaublad: anders blijven ze zonder melding leeg.
        if (args.Length >= 1 && args[0].StartsWith("--render"))
            AppContext.SetSwitch("Switch.System.Windows.Media.ShouldRenderEvenWhenNoDisplayDevicesAreAvailable", true);

        if (args.Length >= 2 && args[0] == "--render")
        {
            try { return PreviewRenderer.RenderAll(args[1]); }
            catch (Exception ex)
            {
                System.IO.Directory.CreateDirectory(args[1]);
                System.IO.File.WriteAllText(System.IO.Path.Combine(args[1], "error.txt"), ex.ToString());
                return 2;
            }
        }

        // Voor --selftest-wheel: schrijft op met welke parameters een programma is gestart.
        if (args.Length >= 2 && args[0] == "--echo")
        {
            System.IO.File.WriteAllText(args[1], string.Join("|", args[2..]) + "|" + Environment.CurrentDirectory);
            return 0;
        }

        if (args.Length >= 3 && args[0] == "--render-language")
        {
            try { return PreviewRenderer.RenderLanguage(args[1], args[2]); }
            catch (Exception ex)
            {
                System.IO.File.WriteAllText(System.IO.Path.Combine(args[1], "error.txt"), ex.ToString());
                return 2;
            }
        }

        if (args.Length >= 2 && args[0] == "--selftest-language" && Setup.IsTestMode) return LanguageSelfTest.Run(args[1]);

        if (args.Length >= 2 && args[0] == "--render-guide") return PreviewRenderer.RenderGuide(args[1]);

        if (args.Length >= 2 && args[0] == "--selftest") return SelfTest.Run(args[1]);

        if (args.Length >= 2 && args[0] == "--selftest-terminal") return TerminalSelfTest.Run(args[1]);
        if (args.Length >= 2 && args[0] == "--selftest-wt") return TerminalSelfTest.RunWindowsTerminal(args[1]);

        if (args.Length >= 2 && args[0] == "--selftest-wheel") return WheelSelfTest.Run(args[1]);
        if (args.Length >= 2 && args[0] == "--selftest-rdp") return RdpSelfTest.Run(args[1]);
        if (args.Length >= 2 && args[0] == "--selftest-window") return WindowSelfTest.Run(args[1]);

        if (args.Length >= 2 && args[0] == "--selftest-update")
            return System.Threading.Tasks.Task.Run(() => UpdateSelfTest.RunAsync(args[1])).GetAwaiter().GetResult();

        if (args.Length >= 2 && args[0] == "--selftest-reporting" && Setup.IsTestMode) return ReportingSelfTest.Run(args[1], live: args.Contains("--live"));

        if (args.Length >= 1 && args[0] == "--selftest-setup" && Setup.IsTestMode)
            return SetupSelfTest.Run();

        // Installatie/update-controle en "één exemplaar tegelijk" gebeuren in App.OnStartup,
        // zodat een nieuwe versie een draaiend exemplaar eerst kan afsluiten.
        var app = new App();
        return app.Run();
    }
}
