using System;
using System.Globalization;
using System.Windows.Markup;

namespace WinPanel.Model;

/// <summary>Lingua dell'interfaccia: italiano o inglese. "Auto" = italiano se Windows e' in italiano, altrimenti
/// inglese. La stessa lingua va al pannello e al pannello web (campo "lang"). Cambiarla richiede il riavvio dell'app.</summary>
public static class Loc
{
    /// <summary>Lingua scelta nelle impostazioni: "" (automatica), "it" o "en".</summary>
    public static string Setting { get; private set; } = "";

    /// <summary>Lingua in uso: "it" o "en".</summary>
    public static string Lang { get; private set; } = Auto();

    public static bool It => Lang == "it";

    public static string Auto() =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("it", StringComparison.OrdinalIgnoreCase) ? "it" : "en";

    public static void Init(string? setting)
    {
        Setting = setting is "it" or "en" ? setting : "";
        Lang = Setting != "" ? Setting : Auto();
    }

    /// <summary>Testo nella lingua in uso.</summary>
    public static string T(string it, string en) => Lang == "it" ? it : en;
}

/// <summary>Testo tradotto nello XAML: Content="{m:T Salva, Save}".</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TExtension : MarkupExtension
{
    public string It { get; set; } = "";
    public string En { get; set; } = "";

    public TExtension() { }
    public TExtension(string it, string en) { It = it; En = en; }

    public override object ProvideValue(IServiceProvider serviceProvider) => Loc.T(It, En);
}
