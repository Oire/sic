using Oire.Sic.Utils;
using WxKit;
using static Oire.Sic.Utils.Localization;

namespace Oire.Sic;

/// <summary>
/// An update's download: how far it is, then Install once the download is verified, or why it
/// failed. It doesn't block the window behind it. Each change of state is also announced, since
/// the focus stays where it was while the download runs.
/// </summary>
internal sealed class DownloadProgressDialog: Dialog {
    /// <summary>The labels of the controls, which the tests check for clashing mnemonics.</summary>
    internal static IReadOnlyList<string> Labels => [InstallLabel, CancelLabel];

    private static string InstallLabel => _("&Install");
    private static string CancelLabel => _("&Cancel");

    /// <summary>
    /// Raised once, with true when the user chose to install, and false when they cancelled or
    /// closed the window.
    /// </summary>
    public event Action<bool>? Completed;

    private readonly StaticText _header;
    private readonly StaticText _status;
    private readonly Gauge _progress;
    private readonly Button _installButton;
    private readonly Button _cancelButton;
    private readonly LiveRegion _liveRegion;
    private bool _completed;
    private bool _unverified;
    private int _percent = -1;

    public DownloadProgressDialog(Window? parent, string version)
        : base(parent, _("Software Update"), style: DialogStyle.Caption | DialogStyle.SystemMenu | DialogStyle.CloseBox) {
        TextDirection.Apply(this);
        _header = new StaticText(this, _("Downloading SIC! {0}...", version));
        _status = new StaticText(this, "");
        _progress = new Gauge(this, 100);
        _installButton = new Button(this, InstallLabel);
        _cancelButton = new Button(this, CancelLabel);
        _liveRegion = new LiveRegion(this);
        _installButton.Click += (_, _) => Complete(install: true);
        _cancelButton.Click += (_, _) => Complete(install: false);
        _installButton.Hide();
        EscapeId = _cancelButton.Id;
        Closing += (_, e) => {
            Complete(install: false);
            e.Skip(false);
            Destroy();
        };

        var layout = new BoxSizer(Orientation.Vertical);
        layout.Add(_header, SizerFlags.Default.Expand().Border(Direction.Left | Direction.Right | Direction.Top, 12));
        layout.Add(_progress, SizerFlags.Default.Expand().Border(Direction.Left | Direction.Right | Direction.Top, 12));
        layout.Add(_status, SizerFlags.Default.Expand().Border(Direction.All, 12));
        var buttons = new BoxSizer(Orientation.Horizontal);
        buttons.Add(_installButton, SizerFlags.Default.Border(Direction.Right, 6));
        buttons.Add(_cancelButton);
        layout.Add(buttons, SizerFlags.Default.Right().Border(Direction.Left | Direction.Right | Direction.Bottom, 12));
        Sizer = layout;
        MinClientSize = new Size(460, -1);
        Fit();
        CenterOnParent();
        _cancelButton.SetFocus();
    }

    /// <summary>Shows how much has arrived, of how much when the server says.</summary>
    public void ShowProgress(long received, long total, int percent) {
        if (percent == _percent) {
            return;
        }

        _percent = percent;
        _progress.Value = Math.Clamp(percent, 0, 100);
        _status.Label = total > 0
            ? _("{0} of {1}", FormatSize(received), FormatSize(total))
            : FormatSize(received);
    }

    /// <summary>
    /// Ends the download: Install when the file is verified, and otherwise says that it can't be
    /// installed.
    /// </summary>
    public void Finish(bool isValid) {
        _progress.Hide();
        if (isValid) {
            _header.Label = _("The download is complete.");
            _status.Label = _("Choose Install to close SIC! and install the update.");
            _installButton.Show();
            _installButton.SetDefault();
            _installButton.SetFocus();
        } else {
            _unverified = true;
            _header.Label = _("The download could not be verified, so it won't be installed.");
            _status.Label = _("Please try again later, or download SIC! from its website.");
            _cancelButton.Label = _("&Close");
            _cancelButton.SetFocus();
        }

        Relayout();
        _liveRegion.Announce(_header.Label + " " + _status.Label);
    }

    /// <summary>Shows why the update can't be installed, such as a failed download, leaving only Close.</summary>
    public void ShowError(string message) {
        // NetSparkle follows a download that failed its check with its own, untranslated, word
        // for it, which says no more than the window already does.
        if (_unverified) {
            return;
        }

        _progress.Hide();
        _installButton.Hide();
        _header.Label = _("The update can't be installed.");
        _status.Label = message;
        _cancelButton.Label = _("&Close");
        _cancelButton.SetFocus();
        Relayout();
        _liveRegion.Announce(_header.Label + " " + message);
    }

    /// <summary>
    /// Lets the user choose Install, or not while SIC! gets ready to close. Disabling the button
    /// takes the focus from it, so it gets the focus back when SIC! stays open.
    /// </summary>
    public void SetInstallEnabled(bool enabled) {
        var returned = enabled && !_installButton.IsEnabled && _installButton.IsShown;
        _installButton.IsEnabled = enabled;
        if (returned) {
            Raise();
            _installButton.SetFocus();
        }
    }

    /// <summary>Closes the window without an answer, as NetSparkle does once it has one.</summary>
    public void CloseQuietly() {
        _completed = true;
        if (!IsDisposed) {
            Destroy();
        }
    }

    internal static string FormatSize(long bytes) => bytes >= 1024 * 1024
        ? _("{0:0.0} MB", bytes / (1024.0 * 1024.0))
        : _("{0:0} KB", Math.Ceiling(bytes / 1024.0));

    private void Relayout() {
        _status.Wrap(460);
        Fit();
        Layout();
    }

    private void Complete(bool install) {
        if (_completed) {
            return;
        }

        // Install can be chosen again if SIC! couldn't close; cancelling ends the window's part.
        _completed = !install;
        Completed?.Invoke(install);
    }
}
