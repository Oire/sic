using NetSparkleUpdater;
using NetSparkleUpdater.Enums;
using NetSparkleUpdater.Events;
using NetSparkleUpdater.Interfaces;
using Serilog;
using Oire.Sic.Utils;
using WxKit;
using static Oire.Sic.Utils.Localization;

namespace Oire.Sic.Services;

/// <summary>
/// NetSparkle's windows, made with WxKit: it finds, downloads, verifies, and runs the update, and
/// these ask the user. NetSparkle calls in from its own threads too, such as with the download's
/// progress, so each call goes to the GUI thread, where the windows are made when first shown.
/// </summary>
internal sealed class SicUIFactory(Window owner): IUIFactory {
    // The version the user chose to install, which the download window names.
    private string _installingVersion = "";

    // The window the update windows open over, while it is open.
    private Window? Parent => owner.IsDisposed ? null : owner;

    public bool HideReleaseNotes { get; set; }
    public bool HideSkipButton { get; set; }
    public bool HideRemindMeLaterButton { get; set; }
    public string? ReleaseNotesHTMLTemplate { get; set; }
    public string? AdditionalReleaseNotesHeaderHTML { get; set; }

    public IUpdateAvailable CreateUpdateAvailableWindow(List<AppCastItem> updates, ISignatureVerifier? signatureVerifier, string currentVersion = "", string appName = "SIC!", bool isUpdateAlreadyDownloaded = false) =>
        new UpdatePrompt(this, updates, currentVersion);

    public IDownloadProgress CreateProgressWindow(string downloadTitle, string actionButtonTitleAfterDownload) =>
        new DownloadProgress(this, _installingVersion);

    // Only NetSparkle's check at the user's request shows this, and UpdateService checks quietly
    // and says what it found itself.
    public ICheckingForUpdates ShowCheckingForUpdates() => new NoCheckingWindow();

    public void ShowUnknownInstallerFormatMessage(string downloadFileName) => Tell(
        _("The update was downloaded to \"{0}\", but SIC! doesn't know how to run it. Please run it yourself.", downloadFileName),
        MessageBoxIcon.Warning);

    public void ShowVersionIsUpToDate() => Tell(_("Your current version is up to date."), MessageBoxIcon.Information);

    public void ShowVersionIsSkippedByUserRequest() => Tell(_("The latest available update was previously skipped."), MessageBoxIcon.Information);

    public void ShowCannotDownloadAppcast(string? appcastUrl) => Tell(_("Unable to check for updates. Please try again later."), MessageBoxIcon.Warning);

    public bool CanShowToastMessages() => false;

    public void ShowToast(Action clickHandler) {
    }

    public void ShowDownloadErrorMessage(string message, string? appcastUrl) => Tell(
        _("The update could not be downloaded:\n{0}", message),
        MessageBoxIcon.Error);

    /// <summary>
    /// Closes SIC! once the installer is running, which waits for it to exit. Nothing can keep it
    /// open: <see cref="UpdateService"/> asked about the queue before the installer started.
    /// </summary>
    public void Shutdown() => OnGui(() => {
        Log.Information("SicUIFactory: Closing for the update's installer");
        if (!owner.IsDisposed) {
            owner.Close(force: true);
        }
    });

    private void Tell(string message, MessageBoxIcon icon) => OnGui(() =>
        DialogHelper.Show(message, _("Software Update"), MessageBoxButtons.OK, icon, owner.IsDisposed ? null : owner));

    // Runs the action on the GUI thread: now when called there, and otherwise once the event loop
    // gets to it. Once SIC! has closed, there is nothing left to show.
    private static void OnGui(Action action) {
        if (WxKit.Application.IsGuiThread) {
            action();
            return;
        }

        try {
            WxKit.Application.Post(action);
        } catch (InvalidOperationException) {
            Log.Debug("SicUIFactory: SIC! has closed, so an update window was not shown");
        }
    }

    private sealed class UpdatePrompt(SicUIFactory factory, List<AppCastItem> updates, string currentVersion): IUpdateAvailable {
        private UpdateAvailableDialog? _dialog;
        private bool _closed;
        private bool _hideReleaseNotes = factory.HideReleaseNotes;
        private bool _hideSkip = factory.HideSkipButton;
        private bool _hideRemind = factory.HideRemindMeLaterButton;

        // The window while it is open: the user may have closed it before NetSparkle calls.
        private UpdateAvailableDialog? Open => _dialog is { IsDisposed: false } ? _dialog : null;

        public event UserRespondedToUpdate? UserResponded;

        public UpdateAvailableResult Result { get; private set; } = UpdateAvailableResult.None;

        public AppCastItem CurrentItem => ReleaseNotes.Newest(updates) ?? new AppCastItem();

        public void Show() => OnGui(() => {
            if (_closed || _dialog is not null) {
                return;
            }

            _dialog = new UpdateAvailableDialog(factory.Parent, updates, currentVersion, !_hideSkip, !_hideRemind, !_hideReleaseNotes);
            _dialog.Responded += Respond;
            _dialog.Show();
            _dialog.Raise();
        });

        public void HideReleaseNotes() => _hideReleaseNotes = true;

        public void HideRemindMeLaterButton() => _hideRemind = true;

        public void HideSkipButton() => _hideSkip = true;

        public void BringToFront() => OnGui(() => Open?.Raise());

        public void Close() => OnGui(() => {
            _closed = true;
            Open?.CloseQuietly();
            _dialog = null;
        });

        private void Respond(UpdateAvailableResult result) {
            Result = result;
            var item = CurrentItem;
            Log.Information("SicUIFactory: Update {Version}: the user chose {Result}", item.Version, result);
            if (result == UpdateAvailableResult.InstallUpdate) {
                factory._installingVersion = item.Version ?? "";
            }

            UserResponded?.Invoke(this, new UpdateResponseEventArgs(result, item));
        }
    }

    private sealed class DownloadProgress(SicUIFactory factory, string version): IDownloadProgress {
        // What NetSparkle said before the window was shown, such as that a file already downloaded
        // is ready, which it says first.
        private readonly List<Action<DownloadProgressDialog>> _pending = [];
        private DownloadProgressDialog? _dialog;
        private bool _closed;

        // The window while it is open: the user may have closed it before NetSparkle calls.
        private DownloadProgressDialog? Open => _dialog is { IsDisposed: false } ? _dialog : null;

        public event DownloadInstallEventHandler? DownloadProcessCompleted;

        public void Show() => OnGui(() => {
            if (_closed || _dialog is not null) {
                return;
            }

            _dialog = new DownloadProgressDialog(factory.Parent, version);
            _dialog.Completed += install => DownloadProcessCompleted?.Invoke(this, new DownloadInstallEventArgs(install));
            _dialog.Show();
            _dialog.Raise();
            foreach (var action in _pending) {
                action(_dialog);
            }

            _pending.Clear();
        });

        public void OnDownloadProgressChanged(object sender, ItemDownloadProgressEventArgs args) =>
            Apply(dialog => dialog.ShowProgress(args.BytesReceived, args.TotalBytesToReceive, args.ProgressPercentage));

        public void FinishedDownloadingFile(bool isDownloadedFileValid) => Apply(dialog => dialog.Finish(isDownloadedFileValid));

        public bool DisplayErrorMessage(string errorMessage) {
            Apply(dialog => dialog.ShowError(errorMessage));
            return true;
        }

        public void SetDownloadAndInstallButtonEnabled(bool shouldBeEnabled) => Apply(dialog => dialog.SetInstallEnabled(shouldBeEnabled));

        public void Close() => OnGui(() => {
            _closed = true;
            _pending.Clear();
            Open?.CloseQuietly();
            _dialog = null;
        });

        // Runs the action on the window on the GUI thread, or keeps it for when the window is shown.
        private void Apply(Action<DownloadProgressDialog> action) => OnGui(() => {
            if (_dialog is null) {
                if (!_closed) {
                    _pending.Add(action);
                }
            } else if (Open is { } dialog) {
                action(dialog);
            }
        });
    }

    private sealed class NoCheckingWindow: ICheckingForUpdates {
        public event EventHandler? UpdatesUIClosing {
            add { }
            remove { }
        }

        public void Show() {
        }

        public void Close() {
        }
    }
}
