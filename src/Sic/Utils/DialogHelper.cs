using Oire.Sic.Models;
using Oire.Sic.Services;
using Oire.Sic.Utils.Enums;
using WxKit;

namespace Oire.Sic.Utils;

/// <summary>The buttons a message box offers.</summary>
internal enum MessageBoxButtons {
    OK,
    YesNo,
}

/// <summary>The icon a message box shows, which also tells screen readers what kind of message it is.</summary>
internal enum MessageBoxIcon {
    Information,
    Warning,
    Error,
    Question,
    Exclamation,
}

/// <summary>The button that closed a message box.</summary>
internal enum DialogResult {
    None,
    OK,
    Cancel,
    Yes,
    No,
}

/// <summary>
/// Message boxes, which SIC! shows only through here, so they all look and read the same, in the
/// active language, over the window the user is in.
/// </summary>
internal static class DialogHelper {
    public static DialogResult Show(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon, Window? parent = null) {
        var style = MessageDialogStyle.Center | (buttons == MessageBoxButtons.YesNo ? MessageDialogStyle.YesNo : MessageDialogStyle.Ok) | icon switch {
            MessageBoxIcon.Warning or MessageBoxIcon.Exclamation => MessageDialogStyle.IconWarning,
            MessageBoxIcon.Error => MessageDialogStyle.IconError,
            MessageBoxIcon.Question => MessageDialogStyle.IconQuestion,
            _ => MessageDialogStyle.IconInformation,
        };

        return MessageBox.Show(text, caption, style, TopLevelOf(parent ?? Window.FindFocus())) switch {
            StandardId.Yes => DialogResult.Yes,
            StandardId.No => DialogResult.No,
            StandardId.Cancel => DialogResult.Cancel,
            _ => DialogResult.OK,
        };
    }

    /// <summary>
    /// The window a message box goes over: the dialog or frame that holds <paramref name="window"/>,
    /// or null, for wxWidgets to pick the active one.
    /// </summary>
    private static Window? TopLevelOf(Window? window) {
        for (var current = window; current is not null; current = current.Parent) {
            if (current is TopLevelWindow) {
                return current;
            }
        }

        return null;
    }

    /// <summary>
    /// Shows the warning <see cref="ResizeErrorDescriber"/> gives for <paramref name="error"/>, then
    /// focuses and selects the size box it names, so the user can retype it at once.
    /// </summary>
    public static void ShowResizeError(ResizeError error, ResizeMode mode, TextCtrl widthBox, TextCtrl heightBox) {
        ArgumentNullException.ThrowIfNull(widthBox);
        ArgumentNullException.ThrowIfNull(heightBox);

        var (message, caption, focus) = ResizeErrorDescriber.Describe(error, mode);
        Show(message, caption, MessageBoxButtons.OK, MessageBoxIcon.Warning, widthBox);

        var box = focus == DimensionBox.Height ? heightBox : widthBox;
        box.SetFocus();
        box.SelectAll();
    }
}
