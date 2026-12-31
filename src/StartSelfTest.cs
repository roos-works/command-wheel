using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CommandWiel;

/// <summary>Onderdeel van --selftest-language: de vraag bij de eerste start en de kant-en-klare sets. Alleen met COMMANDWIEL_TEST_ROOT.</summary>
internal static class StartSelfTest
{
    /// <summary>De vraag bij de eerste start: elke set, leeg, sluiten zonder keuze en geen vraag als er al een set is.</summary>
    public static void Run(App app, Action<string, bool, string> check)
    {
        int asked = 0;
        bool Start(Action<StartWindow> answer, bool fresh = true)
        {
            if (fresh) File.Delete(ConfigStore.CommandsPath);
            asked = 0;
            StartWindow.TestHook = w => { asked++; answer(w); };
            try { return app.ChooseFirstSet(); }
            finally { StartWindow.TestHook = null; }
        }
        static string Names(IEnumerable<CommandItem> set) => string.Join("|", App.AllItems(set).Select(i => i.DisplayLabel));

        check("Eerste start: leeg wiel", Start(w => w.TestChoose(-1)) && asked == 1 && ConfigStore.LoadCommands().Count == 0, $"{asked}x gevraagd");
        check("Leeg wiel: niet nog eens gevraagd en blijft leeg", !Start(w => w.Close(), fresh: false) && asked == 0 && ConfigStore.LoadCommands().Count == 0, "");
        check("Leeg wiel: laden lukt", app.ReloadCommands(notify: false) && app.Commands.Count == 0, "");
        check("Eerste start: sluiten zonder keuze geeft de basisset", !Start(w => w.Close()) && Names(ConfigStore.LoadCommands()) == Names(Profiles.Basic()), "");
        for (int i = 0; i < Profiles.All.Count; i++)
        {
            int index = i;
            var p = Profiles.All[i];
            var set = p.Create();
            bool ok = !Start(w => w.TestChoose(index)) && Names(ConfigStore.LoadCommands()) == Names(set) && set.Count > 0;
            check($"Eerste start: {p.Name} bewaard en teruggelezen", ok, Names(ConfigStore.LoadCommands()));
        }

        string was = L.Code;
        foreach (var (code, _, _) in L.Languages)
        {
            L.Set(code);
            foreach (var p in Profiles.All)
            {
                var set = p.Create();
                var rings = App.AllItems(set).Where(i => i.IsGroup).Select(i => i.Items!).Append(set).ToList();
                check($"{code} {p.Name}: ten hoogste 10 knoppen per ring", rings.All(r => r.Count is > 0 and <= 10), "");
                check($"{code} {p.Name}: elke knop werkt en heeft een naam", App.AllItems(set).All(i => i.IsGroup || i.IsExecutable && i.Label.Length > 0), "");
                // Een vertaalfout in een invulveld zou letterlijk in een bericht aan een klant belanden.
                check($"{code} {p.Name}: invulvelden kloppen", App.AllItems(set).All(i => i.FillText is not { } t ||
                    t.Count(c => c == '{') == t.Split("{vraag:").Length - 1 + t.Split("{cursor}").Length - 1 && t.Count(c => c == '{') == t.Count(c => c == '}')), "");
                check($"{code} {p.Name}: programma's bestaan", App.AllItems(set).Where(i => i.IsProgram).All(i => File.Exists(Environment.ExpandEnvironmentVariables(i.Command!))), "");
            }
        }
        L.Set(was);

        // Opnieuw beginnen in de editor: pas definitief na Opslaan, en terug te halen.
        ConfigStore.SaveCommands(Profiles.Basic());
        app.ReloadCommands(notify: false);
        app.EditCommands();
        var editor = app.OpenEditorWindow!;
        editor.Replace(new());
        check("Opnieuw beginnen: nog niets bewaard", ConfigStore.LoadCommands().Count > 0, "");
        check("Opnieuw beginnen: leeg wiel opslaan lukt", editor.TestSave() && ConfigStore.LoadCommands().Count == 0 && app.Commands.Count == 0, "");
        editor.Replace(DefaultCommands.Create());
        check("Opnieuw beginnen: andere set opslaan lukt", editor.TestSave() && Names(ConfigStore.LoadCommands()) == Names(DefaultCommands.Create()), "");
        editor.Close();
    }
}
