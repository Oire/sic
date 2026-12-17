using System.Globalization;
using WxKit;
using App = Oire.Sic.Utils.Constants.App;

namespace Oire.Sic.Utils;

/// <summary>
/// The UI language, and gettext's shortcuts over WxKit's translations. The catalogs are the
/// <c>locale/&lt;code&gt;/Sic.po</c> files, which the build compiles and embeds in the executable,
/// with wxWidgets' own catalogs for the same languages, so its stock labels and dialogs follow the
/// same setting.
/// </summary>
internal static class Localization {
    /// <summary>The catalogs' domain, the name of <c>Sic.po</c>, which the build embeds as <c>Sic.mo</c>.</summary>
    public const string Domain = "Sic";

    private static string? _languageOverride;

    // SIC!'s own assembly, which its catalogs are embedded in, whatever runs it, such as the tests' host.
    private static readonly EmbeddedTranslationsLoader Catalogs = new(typeof(Localization).Assembly);

    /// <summary>
    /// Sets the UI language, from Settings or the command line, and translates into it from here
    /// on. Windows made before keep the text they were made with. Call it before the GUI starts,
    /// or on its thread.
    /// </summary>
    /// <param name="language">A culture name, such as "de" or "pt-BR", or <see cref="App.SystemLanguageName"/> for the system's.</param>
    public static void SetLanguage(string? language) {
        _languageOverride = language;
        var culture = GetCurrentCulture();
        Thread.CurrentThread.CurrentUICulture = culture;
        Thread.CurrentThread.CurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        var translations = new Translations(Catalogs) { Language = culture.Name.Replace('-', '_') };
        translations.AddStandardCatalog();
        translations.AddCatalog(Domain);
        Translations.Current = translations;
        // A window with nothing to take its direction from, such as a message box with no window
        // under it, takes the application's.
        Application.LayoutDirection = culture.TextInfo.IsRightToLeft ? LayoutDirection.RightToLeft : LayoutDirection.LeftToRight;
    }

    /// <summary>
    /// Whether <paramref name="language"/> can be stored as the UI language: exactly
    /// <see cref="App.SystemLanguageName"/>, or the name of a culture Windows knows. Anything else
    /// would make <see cref="GetCurrentCulture"/> throw at startup.
    /// </summary>
    public static bool IsValidLanguageName(string? language) {
        if (string.IsNullOrWhiteSpace(language)) {
            return false;
        }

        if (language == App.SystemLanguageName) {
            return true;
        }

        try {
            return CultureInfo.GetCultureInfo(language, predefinedOnly: true).Name.Length > 0;
        } catch (CultureNotFoundException) {
            return false;
        }
    }

    /// <summary>
    /// The languages SIC! is translated into, by their culture names, such as "de", from the
    /// catalogs embedded in it. English, which the strings are written in, has none.
    /// </summary>
    public static IReadOnlyList<string> AvailableLanguages { get; } = [.. Catalogs
        .GetAvailableTranslations(Domain)
        .Select(code => code.Replace('_', '-'))
        .Order(StringComparer.OrdinalIgnoreCase)];

    public static CultureInfo GetCurrentCulture() {
        // The language override if set, otherwise the system's.
        var culture = string.IsNullOrWhiteSpace(_languageOverride) || _languageOverride == App.SystemLanguageName
            ? CultureInfo.InstalledUICulture
            : new CultureInfo(_languageOverride);

        if (!IsTranslatedInto(culture.Name)) {
            culture = IsTranslatedInto(culture.Parent.Name)
                // The parent culture, such as "de" for "de-AT".
                ? new CultureInfo(culture.Parent.Name)
                // English, when SIC! isn't translated into either.
                : new CultureInfo("en-US");
        }

        return culture;
    }

    /// <summary>
    /// Whether SIC! is translated into <paramref name="cultureName"/>. The invariant culture, which
    /// is the parent of a neutral culture such as "pl", has an empty name, which never is.
    /// </summary>
    private static bool IsTranslatedInto(string cultureName) =>
        !string.IsNullOrEmpty(cultureName) && AvailableLanguages.Contains(cultureName, StringComparer.OrdinalIgnoreCase);

    public static string _(string text) => Gettext._(text);

    public static string _(string text, params object?[] args) => Gettext._(text, args);

    public static string _n(string text, string pluralText, long n) => Gettext._n(text, pluralText, n);

    public static string _n(string text, string pluralText, long n, params object?[] args) => Gettext._n(text, pluralText, n, args);

    public static string _p(string context, string text) => Gettext._p(context, text);

    public static string _p(string context, string text, params object?[] args) => Gettext._p(context, text, args);

    public static string _pn(string context, string text, string pluralText, long n) => Gettext._pn(context, text, pluralText, n);

    public static string _pn(string context, string text, string pluralText, long n, params object?[] args) => Gettext._pn(context, text, pluralText, n, args);
}
