using System.Text;
using NetSparkleUpdater;
using static Oire.Sic.Utils.Localization;

namespace Oire.Sic.Utils;

/// <summary>
/// Release notes as plain text, for a read-only text box, which a screen reader reads line by line
/// as it would any text. The appcast has them as plain text, which the release script checks, so they
/// are shown as they are.
/// </summary>
internal static class ReleaseNotes {
    /// <summary>
    /// The notes of each update, newest first, each under its title, or a line saying there are
    /// none.
    /// </summary>
    public static string Describe(IEnumerable<AppCastItem> updates) {
        ArgumentNullException.ThrowIfNull(updates);
        var text = new StringBuilder();
        foreach (var update in updates.OrderByDescending(update => ParseVersion(update.Version))) {
            var notes = (update.Description ?? "").ReplaceLineEndings("\n").Trim();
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

    private static Version ParseVersion(string? version) =>
        version is not null && Version.TryParse(version, out var parsed) ? parsed : new Version();
}
