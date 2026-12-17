namespace Oire.Sic.Tests;

/// <summary>
/// The mnemonics in menu and control labels: the letter after an <c>&amp;</c>, which Alt and the
/// letter choose the item by. <c>&amp;&amp;</c> is an ampersand, not a mnemonic.
/// </summary>
internal static class Mnemonics {
    /// <summary>The label's mnemonic, upper-cased as Windows matches it, or null when it has none.</summary>
    public static char? Extract(string label) {
        ArgumentNullException.ThrowIfNull(label);
        for (var index = 0; index < label.Length - 1; index++) {
            if (label[index] != '&') {
                continue;
            }

            if (label[index + 1] == '&') {
                index++;
                continue;
            }

            return char.ToUpperInvariant(label[index + 1]);
        }

        return null;
    }

    /// <summary>Each mnemonic two or more of the labels share, with the labels that share it.</summary>
    public static IEnumerable<string> Duplicates(IEnumerable<string> labels) =>
        labels
            .Select(label => (Label: label, Mnemonic: Extract(label)))
            .Where(item => item.Mnemonic is not null)
            .GroupBy(item => item.Mnemonic)
            .Where(group => group.Count() > 1)
            .Select(group => $"{group.Key}: {string.Join(", ", group.Select(item => $"\"{item.Label}\""))}");
}
