using System.Security.Cryptography;
using System.Text;

namespace Oire.Sic.Utils;

/// <summary>
/// Keeps the GUI to one instance per data folder. Two windows sharing one <c>sic.json</c> would
/// overwrite each other's changes, so a second launch hands over to the running window instead,
/// through WxKit's <see cref="WxKit.SingleInstance"/>. Everything is keyed by the data folder, so
/// separate portable copies, or a portable and an installed copy, each with their own config,
/// still run side by side. The CLI never takes it.
/// </summary>
internal static class SingleInstanceGuard {
    /// <summary>The name the instance for <paramref name="dataFolder"/> claims.</summary>
    public static string GetName(string dataFolder) => $"Oire.Sic.{GetInstanceKey(dataFolder)}";

    /// <summary>
    /// A short, stable key for <paramref name="dataFolder"/>: the first 16 hex digits of the
    /// SHA-256 of its full path, upper-cased and without a trailing backslash, so paths differing
    /// only by case or a trailing separator share a key.
    /// </summary>
    public static string GetInstanceKey(string dataFolder) {
        var normalized = Path.GetFullPath(dataFolder).TrimEnd('\\').ToUpperInvariant();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))[..16];
    }
}
