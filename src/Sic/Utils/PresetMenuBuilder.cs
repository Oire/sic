using Oire.Sic.Models;
using Oire.Sic.Services;
using WxKit;
using static Oire.Sic.Utils.Localization;

namespace Oire.Sic.Utils;

/// <summary>
/// One row of the Presets submenu: its text, or null for a separator, whether it can be chosen,
/// and what choosing it does.
/// </summary>
internal sealed record PresetMenuItem(string? Text, bool IsEnabled, Action? OnChoose) {
    public bool IsSeparator => Text is null;
}

/// <summary>
/// Builds the Convert > Presets submenu: the saved presets, then Add Preset and Manage Presets.
/// <see cref="Items"/> is the submenu as data, which tests read without a GUI, and
/// <see cref="AddTo"/> makes it a menu.
/// </summary>
internal static class PresetMenuBuilder {
    /// <summary>The submenu's title.</summary>
    public static string Title => _("&Presets");

    /// <summary>
    /// The submenu's rows. Each preset is listed by name, with its ampersands escaped so a name
    /// such as "R&amp;D" shows as it is and never takes a mnemonic. An empty list shows one
    /// disabled "No presets yet" row, so a screen reader says why the top of the menu has no presets.
    /// </summary>
    /// <param name="presets">The saved presets, in the user's order.</param>
    /// <param name="onApply">Runs with the chosen preset.</param>
    /// <param name="onAdd">Runs when Add Preset is chosen.</param>
    /// <param name="onManage">Runs when Manage Presets is chosen.</param>
    public static IReadOnlyList<PresetMenuItem> Items(
        IReadOnlyList<ConversionPreset> presets,
        Action<ConversionPreset> onApply, Action onAdd, Action onManage) {
        ArgumentNullException.ThrowIfNull(presets);
        ArgumentNullException.ThrowIfNull(onApply);
        ArgumentNullException.ThrowIfNull(onAdd);
        ArgumentNullException.ThrowIfNull(onManage);

        var items = new List<PresetMenuItem>();
        if (presets.Count == 0) {
            items.Add(new(_("No presets yet"), IsEnabled: false, OnChoose: null));
        } else {
            foreach (var preset in presets) {
                items.Add(new(PresetValidator.EscapeAmpersands(preset.Name), IsEnabled: true, () => onApply(preset)));
            }
        }

        items.Add(new(Text: null, IsEnabled: true, OnChoose: null));
        items.Add(new(_("&Add Preset..."), IsEnabled: true, onAdd));
        items.Add(new(_("&Manage Presets..."), IsEnabled: true, onManage));
        return items;
    }

    /// <summary>Appends a separator and the Presets submenu to <paramref name="convert"/>.</summary>
    /// <param name="convert">The Convert menu to append to.</param>
    /// <param name="presets">The saved presets, in the user's order.</param>
    /// <param name="onApply">Runs with the chosen preset.</param>
    /// <param name="onAdd">Runs when Add Preset is chosen.</param>
    /// <param name="onManage">Runs when Manage Presets is chosen.</param>
    public static void AddTo(
        Menu convert, IReadOnlyList<ConversionPreset> presets,
        Action<ConversionPreset> onApply, Action onAdd, Action onManage) {
        ArgumentNullException.ThrowIfNull(convert);

        var menu = new Menu();
        foreach (var item in Items(presets, onApply, onAdd, onManage)) {
            if (item.IsSeparator) {
                menu.AppendSeparator();
                continue;
            }

            var added = menu.Append(StandardId.Any, item.Text!);
            if (!item.IsEnabled) {
                added.IsEnabled = false;
            }

            if (item.OnChoose is { } choose) {
                added.Click += (_, _) => choose();
            }
        }

        convert.AppendSeparator();
        convert.AppendSubMenu(menu, Title);
    }
}
