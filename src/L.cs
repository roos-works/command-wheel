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

    /// <summary>
    /// De enige lijst met talen; de volgorde is die van de keuzelijst. Taalnamen staan bewust in hun eigen taal.
    /// Nieuwe taal: regel hier, vlag in Flags.cs en src\talen\<code>.json.
    /// Een code met een streepje is een variant: en-US.json bevat alleen wat afwijkt van en.json.
    /// </summary>
    public static readonly (string Code, string Name, string Culture)[] Languages =
    {
        ("nl", "Nederlands", "nl-NL"), ("en", "English (UK)", "en-GB"), ("en-US", "English (US)", "en-US"),
        ("de", "Deutsch", "de-DE"), ("fr", "Fran\u00E7ais", "fr-FR"), ("es", "Espa\u00F1ol", "es-ES"),
    };

    static readonly Dictionary<string, string> None = new();
    static readonly Dictionary<string, Dictionary<string, string>> Loaded = new();
    static Dictionary<string, string> _map = None;

    /// <summary>De taal die nu gebruikt wordt: een Code uit Languages.</summary>
    public static string Code { get; private set; } = "nl";

    /// <summary>De taal waar een variant bij hoort: "en" bij en-US, anders de code zelf.</summary>
    public static string BaseOf(string code) => code.Split('-')[0];

    /// <summary>Voor namen van dagen en maanden.</summary>
    public static CultureInfo Culture => CultureInfo.GetCultureInfo(Languages.First(l => l.Code == Code).Culture);

    /// <summary>De taal die bij een instelling hoort. Kent de app de taal van Windows niet, dan Nederlands.</summary>
    public static string Resolve(string? setting)
    {
        if (Languages.Any(l => l.Code == setting)) return setting!;
        // Eerst de exacte variant (Amerikaans Engels), dan de taal: Australisch Engels wordt Brits.
        if (Languages.FirstOrDefault(l => l.Code.Contains('-') && l.Code == CultureInfo.CurrentUICulture.Name).Code is { } variant) return variant;
        string windows = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return Languages.Any(l => l.Code == windows) ? windows : "nl";
    }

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
            var own = s == null ? None : JsonSerializer.Deserialize<Dictionary<string, string>>(s) ?? None;
            if (BaseOf(code) is var parent && parent != code)
            {
                var all = new Dictionary<string, string>(Map(parent));
                foreach (var (key, text) in own) all[key] = text;
                own = all;
            }
            return Loaded[code] = own;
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
