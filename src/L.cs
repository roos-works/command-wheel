using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace CommandWiel;

/// <summary>
/// Teksten in de gekozen taal. De Nederlandse tekst in de code is de sleutel; de vertalingen staan in src\talen\&lt;taal&gt;.json.
/// Ontbreekt er een, dan blijft de Nederlandse tekst staan. "src\tools\talen" controleert of alles vertaald is.
/// </summary>
internal static class L
{
    /// <summary>Instelling: de taal van Windows volgen.</summary>
    public const string FollowWindows = "system";

    /// <summary>Taalnamen staan bewust in hun eigen taal.</summary>
    public static readonly (string Code, string Name)[] Languages = { ("nl", "Nederlands"), ("en", "English"), ("urk", "Urkers") };

    static readonly Dictionary<string, string> None = new();
    static readonly Dictionary<string, Dictionary<string, string>> Loaded = new();
    static Dictionary<string, string> _map = None;

    /// <summary>De taal die nu gebruikt wordt: nl, en of urk.</summary>
    public static string Code { get; private set; } = "nl";

    /// <summary>Voor namen van dagen en maanden. Voor Urkers kent Windows geen eigen namen.</summary>
    public static CultureInfo Culture => CultureInfo.GetCultureInfo(Code == "en" ? "en-GB" : "nl-NL");

    /// <summary>De taal die bij een instelling hoort. Windows in een andere taal dan Engels geeft Nederlands.</summary>
    public static string Resolve(string? setting) =>
        Languages.Any(l => l.Code == setting) ? setting! : CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en" ? "en" : "nl";

    public static void Set(string? setting)
    {
        Code = Resolve(setting);
        _map = Map(Code);
    }

    static Dictionary<string, string> Map(string code)
    {
        if (code == "nl") return None;
        lock (Loaded)
        {
            if (Loaded.TryGetValue(code, out var known)) return known;
            using var s = typeof(L).Assembly.GetManifestResourceStream($"talen/{code}.json");
            return Loaded[code] = s == null ? None : JsonSerializer.Deserialize<Dictionary<string, string>>(s) ?? None;
        }
    }

    /// <param name="context">Voor een woord dat op deze plek anders vertaald moet worden; de sleutel is dan "context|tekst".</param>
    public static string T(string dutch, string? context = null) => Find(_map, dutch, context);

    static string Find(Dictionary<string, string> map, string dutch, string? context = null) =>
        context != null && map.TryGetValue(context + "|" + dutch, out var special) && special.Length > 0 ? special
        : map.TryGetValue(dutch, out var text) && text.Length > 0 ? text : dutch;

    /// <summary>Tekst met ingevulde waarden, bijvoorbeeld L.F($"Versie {v}"). De sleutel is "Versie {0}".</summary>
    public static string F(FormattableString dutch)
    {
        try { return string.Format(CultureInfo.CurrentCulture, T(dutch.Format), dutch.GetArguments()); }
        catch (FormatException) { return dutch.ToString(CultureInfo.CurrentCulture); } // fout in een vertaling
    }

    /// <summary>Markeert een tekst die pas bij het tonen vertaald wordt, omdat de Nederlandse naam ook bewaard wordt (stijlen, neonkleuren).</summary>
    public static string Mark(string dutch) => dutch;

    /// <summary>Is dit een van deze standaardnamen, in welke taal dan ook? Een knop houdt zijn naam als je van taal wisselt.</summary>
    public static bool IsAny(string text, params string[] dutch) =>
        dutch.Any(d => d == text || Languages.Any(l => Find(Map(l.Code), d) == text));
}
