using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using NetSparkleUpdater;
using static Oire.Sic.Utils.Localization;

namespace Oire.Sic.Utils;

/// <summary>
/// Release notes as plain text, for a read-only text box, which a screen reader reads line by line
/// as it would any text. The appcast writes them in Markdown, and could in HTML.
/// </summary>
internal static partial class ReleaseNotes {
    /// <summary>
    /// The notes of each update, newest first, each under its title, or a line saying there are
    /// none.
    /// </summary>
    public static string Describe(IEnumerable<AppCastItem> updates) {
        ArgumentNullException.ThrowIfNull(updates);
        var text = new StringBuilder();
        foreach (var update in updates.OrderByDescending(update => ParseVersion(update.Version))) {
            var notes = ToPlainText(update.Description ?? "");
            if (notes.Length == 0) {
                continue;
            }

            if (text.Length > 0) {
                text.Append("\n\n");
            }

            text.Append(_("SIC! {0}", update.Version ?? "")).Append('\n').Append(notes);
        }

        return text.Length > 0 ? text.ToString() : _("No release notes were published with this update.");
    }

    /// <summary>
    /// The newest of the updates, by version, or null when there are none.
    /// </summary>
    public static AppCastItem? Newest(IEnumerable<AppCastItem> updates) =>
        updates.OrderByDescending(update => ParseVersion(update.Version)).FirstOrDefault();

    /// <summary>
    /// Markdown or HTML as plain text: emphasis, code marks, and tags dropped, links as their
    /// text, headings as plain lines, and list items as bullets.
    /// </summary>
    public static string ToPlainText(string notes) {
        ArgumentNullException.ThrowIfNull(notes);
        var text = notes.Replace("\r\n", "\n").Replace('\r', '\n');
        if (HtmlTag().IsMatch(text)) {
            text = BlockTag().Replace(text, "\n");
            text = ListItemTag().Replace(text, "\n- ");
            text = HtmlTag().Replace(text, "");
        }

        text = WebUtility.HtmlDecode(text);
        text = Link().Replace(text, "$1");
        text = Emphasis().Replace(text, "$2");
        text = Code().Replace(text, "$1");
        var lines = text.Split('\n').Select(line => {
            var trimmed = line.Trim();
            trimmed = Heading().Replace(trimmed, "");
            return ListItem().Replace(trimmed, "• ");
        });

        return BlankLines().Replace(string.Join('\n', lines), "\n\n").Trim();
    }

    private static Version ParseVersion(string? version) =>
        version is not null && Version.TryParse(version, out var parsed) ? parsed : new Version();

    [GeneratedRegex(@"<[a-zA-Z/!][^>]*>")]
    private static partial Regex HtmlTag();

    [GeneratedRegex(@"<\s*(br|/p|/div|/h[1-6]|/li|/ul|/ol)\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockTag();

    [GeneratedRegex(@"<\s*li\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex ListItemTag();

    [GeneratedRegex(@"!?\[([^\]]*)\]\([^)]*\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"(\*\*|__)(.+?)\1")]
    private static partial Regex Emphasis();

    [GeneratedRegex(@"`([^`]*)`")]
    private static partial Regex Code();

    [GeneratedRegex(@"^#{1,6}\s+")]
    private static partial Regex Heading();

    [GeneratedRegex(@"^[-*+]\s+")]
    private static partial Regex ListItem();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex BlankLines();
}
