using WxKit;

namespace Oire.Sic.Utils;

/// <summary>
/// Right-to-left support for the UI. Hebrew needs the whole window mirrored, which a window takes
/// from its layout direction, set before its contents are made, as they follow it.
/// </summary>
internal static class TextDirection {
    /// <summary>True when the active UI language is written right to left.</summary>
    public static bool IsRightToLeft => Localization.GetCurrentCulture().TextInfo.IsRightToLeft;

    /// <summary>
    /// Mirrors <paramref name="window"/> to match the active language, and un-mirrors it when the
    /// user switches back to a left-to-right one. Call it before making the window's contents, and
    /// after a language change, then lay the window out again.
    /// </summary>
    public static void Apply(TopLevelWindow window) {
        ArgumentNullException.ThrowIfNull(window);
        window.LayoutDirection = IsRightToLeft ? LayoutDirection.RightToLeft : LayoutDirection.LeftToRight;
    }
}
