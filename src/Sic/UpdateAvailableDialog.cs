using NetSparkleUpdater;
using NetSparkleUpdater.Enums;
using Oire.Sic.Utils;
using WxKit;
using static Oire.Sic.Utils.Localization;

namespace Oire.Sic;

/// <summary>
/// Says that a new version is out, shows what changed, and asks what to do: install it, skip this
/// version, or be reminded later. It doesn't block the window behind it. A critical update can only
/// be installed or put off by closing the window.
/// </summary>
internal sealed class UpdateAvailableDialog: Dialog {
    /// <summary>The labels of the controls, which the tests check for clashing mnemonics.</summary>
    internal static IReadOnlyList<string> Labels => [InstallLabel, SkipLabel, RemindLabel, ReleaseNotesLabel];

    private static string InstallLabel => _("&Install Update");
    private static string SkipLabel => _("&Skip This Version");
    private static string RemindLabel => _("&Remind Me Later");
    private static string ReleaseNotesLabel => _("Release &notes:");

    /// <summary>Raised once, with what the user chose, or <see cref="UpdateAvailableResult.None"/> when they closed the window.</summary>
    public event Action<UpdateAvailableResult>? Responded;

    private bool _responded;

    public UpdateAvailableDialog(Window? parent, IReadOnlyList<AppCastItem> updates, string installedVersion, bool showSkip, bool showRemind, bool showReleaseNotes)
        : base(parent, _("Software Update"), style: DialogStyle.Default | DialogStyle.ResizeBorder) {
        TextDirection.Apply(this);
        var newest = ReleaseNotes.Newest(updates);
        var isCritical = updates.Any(update => update.IsCriticalUpdate);

        var header = new StaticText(this, _("A new version of SIC! is available"));
        using (var font = new Font(12, FontFamily.Default, FontStyle.Normal, FontWeight.Bold)) {
            header.Font = font;
        }

        var info = _("SIC! {0} is available. You have {1}. Would you like to download and install it now?", newest?.Version ?? "", installedVersion);
        if (isCritical) {
            info += "\n" + _("This is a critical update, so it can't be skipped.");
        }

        var infoLabel = new StaticText(this, info);
        infoLabel.Wrap(500);

        var installButton = new Button(this, InstallLabel);
        var skipButton = new Button(this, SkipLabel);
        var remindButton = new Button(this, RemindLabel);
        installButton.Click += (_, _) => Respond(UpdateAvailableResult.InstallUpdate);
        skipButton.Click += (_, _) => Respond(UpdateAvailableResult.SkipUpdate);
        remindButton.Click += (_, _) => Respond(UpdateAvailableResult.RemindMeLater);
        skipButton.IsEnabled = !isCritical;
        remindButton.IsEnabled = !isCritical;
        skipButton.Show(showSkip);
        remindButton.Show(showRemind);
        installButton.SetDefault();
        // Escape puts the update off, as Remind Me Later does, or as closing does for a critical one.
        EscapeId = remindButton.IsEnabled && showRemind ? remindButton.Id : StandardId.None;
        Closing += (_, e) => {
            Respond(UpdateAvailableResult.None);
            e.Skip(false);
            Destroy();
        };

        var layout = new BoxSizer(Orientation.Vertical);
        layout.Add(header, SizerFlags.Default.Border(Direction.Left | Direction.Right | Direction.Top, 12));
        layout.Add(infoLabel, SizerFlags.Default.Expand().Border(Direction.All, 12));
        if (showReleaseNotes) {
            // The label comes right before the box, so a screen reader names the box by it.
            var notesLabel = new StaticText(this, ReleaseNotesLabel);
            var notes = new TextCtrl(this, ReleaseNotes.Describe(updates), style: TextCtrlStyle.MultiLine | TextCtrlStyle.ReadOnly | TextCtrlStyle.Rich2, size: new Size(520, 260));
            layout.Add(notesLabel, SizerFlags.Default.Border(Direction.Left | Direction.Right, 12));
            layout.Add(notes, SizerFlags.Default.Proportion(1).Expand().Border(Direction.Left | Direction.Right | Direction.Bottom, 12));
        }

        var buttons = new BoxSizer(Orientation.Horizontal);
        buttons.Add(installButton, SizerFlags.Default.Border(Direction.Right, 6));
        buttons.Add(skipButton, SizerFlags.Default.Border(Direction.Right, 6));
        buttons.Add(remindButton);
        layout.Add(buttons, SizerFlags.Default.Right().Border(Direction.Left | Direction.Right | Direction.Bottom, 12));
        Sizer = layout;
        Fit();
        MinSize = Size;
        CenterOnParent();
        installButton.SetFocus();
    }

    /// <summary>Closes the window without an answer, as NetSparkle does once it has one.</summary>
    public void CloseQuietly() {
        _responded = true;
        if (!IsDisposed) {
            Destroy();
        }
    }

    private void Respond(UpdateAvailableResult result) {
        if (_responded) {
            return;
        }

        _responded = true;
        Responded?.Invoke(result);
    }
}
