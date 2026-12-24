using System.Xml.Linq;
using NetSparkleUpdater;
using NetSparkleUpdater.AppCastHandlers;
using NetSparkleUpdater.Interfaces;
using Serilog;

namespace Oire.Sic.Services;

/// <summary>
/// Reads the appcast as NetSparkle does, with each update's release notes in the interface
/// language. The build adds them to each item as <c>&lt;oire:notes xml:lang="de"&gt;</c>, beside the
/// standard <c>&lt;description&gt;</c>, which stays in English and is all that copies older than 1.2
/// read. Notes in the interface language take the description's place before NetSparkle parses the
/// appcast; without them, or when they can't be read, the English ones stay.
/// </summary>
/// <param name="getLanguage">Gives the interface language's culture name. Asked on every read, since Settings can change it.</param>
/// <param name="logger">Where NetSparkle's own generator logs.</param>
internal sealed class LocalizedAppCastGenerator(Func<string> getLanguage, NetSparkleUpdater.Interfaces.ILogger? logger = null): IAppCastGenerator {
    /// <summary>The namespace of the notes elements, shared by all Oire apps, the same as in <c>installer/AppcastNotes.psm1</c>.</summary>
    public const string NotesNamespace = "https://oire.dev/xml-namespaces/appcast";

    private static readonly XName NotesElement = XName.Get("notes", NotesNamespace);
    private static readonly XName LanguageAttribute = XNamespace.Xml + "lang";

    private readonly XMLAppCastGenerator _inner = new(logger);

    public AppCast DeserializeAppCast(string appCastString) =>
        _inner.DeserializeAppCast(Localize(appCastString));

    public Task<AppCast> DeserializeAppCastAsync(string appCastString) =>
        _inner.DeserializeAppCastAsync(Localize(appCastString));

    public AppCast DeserializeAppCastFromFile(string filePath) =>
        DeserializeAppCast(File.ReadAllText(filePath));

    public async Task<AppCast> DeserializeAppCastFromFileAsync(string filePath) =>
        await DeserializeAppCastAsync(await File.ReadAllTextAsync(filePath).ConfigureAwait(false)).ConfigureAwait(false);

    public string SerializeAppCast(AppCast appCast) => _inner.SerializeAppCast(appCast);

    public Task<string> SerializeAppCastAsync(AppCast appCast) => _inner.SerializeAppCastAsync(appCast);

    public void SerializeAppCastToFile(AppCast appCast, string outputPath) =>
        _inner.SerializeAppCastToFile(appCast, outputPath);

    public Task SerializeAppCastToFileAsync(AppCast appCast, string outputPath) =>
        _inner.SerializeAppCastToFileAsync(appCast, outputPath);

    private string Localize(string appCast) {
        try {
            var language = getLanguage();
            var document = XDocument.Parse(appCast, LoadOptions.PreserveWhitespace);
            foreach (var item in document.Descendants("item")) {
                if (FindNotes(item, language) is { } notes) {
                    item.SetElementValue("description", notes);
                }
            }

            return document.ToString(SaveOptions.DisableFormatting);
        } catch (Exception ex) {
            // Notes must never stop an update check: NetSparkle gets the appcast as it came.
            Log.Warning(ex, "LocalizedAppCastGenerator: Failed to read the translated release notes");
            return appCast;
        }
    }

    /// <summary>
    /// The item's notes in exactly <paramref name="language"/>, otherwise in its primary language
    /// ("de" for "de-AT"), or null, which leaves the English description.
    /// </summary>
    private static string? FindNotes(XElement item, string language) =>
        FindExactNotes(item, language) ?? FindExactNotes(item, language.Split('-')[0]);

    private static string? FindExactNotes(XElement item, string language) => item
        .Elements(NotesElement)
        .Where(notes => string.Equals(notes.Attribute(LanguageAttribute)?.Value, language, StringComparison.OrdinalIgnoreCase))
        .Select(notes => notes.Value)
        .FirstOrDefault(text => !string.IsNullOrWhiteSpace(text));
}
