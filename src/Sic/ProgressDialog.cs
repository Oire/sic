using Oire.Sic.Utils;
using WxKit;
using static Oire.Sic.Utils.Localization;

namespace Oire.Sic;

/// <summary>
/// A long task's progress: what it is doing, a bar that pulses until the task says how far it is,
/// and Cancel. It doesn't block the window behind it. A background thread can update it, and read
/// whether it was cancelled, since both go through the GUI thread.
/// </summary>
internal sealed class ProgressDialog: Dialog {
    private readonly CancellationTokenSource _cts = new();
    private readonly StaticText _messageLabel;
    private readonly Gauge _progressBar;
    private readonly Button _cancelOperationButton;
    private readonly Timer _pulse = new();

    public CancellationToken CancellationToken => _cts.Token;
    public bool IsCancelled => _cts.IsCancellationRequested;

    public ProgressDialog(Window parent, string title, string message)
        : base(parent, title, style: DialogStyle.Caption | DialogStyle.SystemMenu) {
        TextDirection.Apply(this);

        _messageLabel = new StaticText(this, message);
        _progressBar = new Gauge(this, 100);
        _cancelOperationButton = new Button(this, _("&Cancel"), StandardId.Cancel);
        _cancelOperationButton.Click += (_, _) => Cancel();
        // Escape and the close box cancel too, rather than hiding the dialog mid-task.
        Closing += (_, e) => {
            if (e.CanCancel) {
                e.Cancel = true;
            }

            Cancel();
        };

        var layout = new BoxSizer(Orientation.Vertical);
        layout.Add(_messageLabel, SizerFlags.Default.Border().Expand());
        layout.Add(_progressBar, SizerFlags.Default.Border(Direction.Left | Direction.Right).Expand());
        layout.Add(_cancelOperationButton, SizerFlags.Default.Border().Center());
        Sizer = layout;
        MinClientSize = new Size(460, -1);
        Fit();
        CenterOnParent();

        // Until the task reports its progress, the bar pulses, so it is seen to be busy.
        _pulse.Tick += (_, _) => _progressBar.Pulse();
        _pulse.Start(TimeSpan.FromMilliseconds(100));
    }

    private void Cancel() {
        _cts.Cancel();
        _cancelOperationButton.IsEnabled = false;
    }

    /// <summary>Shows what the task is doing, from any thread.</summary>
    public void UpdateMessage(string message) => OnGuiThread(() => _messageLabel.Label = message);

    /// <summary>Shows how far the task is, from any thread.</summary>
    public void UpdateProgress(int current, int total) => OnGuiThread(() => {
        _pulse.Stop();
        _progressBar.Range = Math.Max(total, 1);
        _progressBar.Value = Math.Clamp(current, 0, Math.Max(total, 1));
    });

    /// <summary>Closes the dialog once the task is over.</summary>
    public void Finish() {
        _pulse.Dispose();
        if (!IsDisposed) {
            Destroy();
        }
    }

    private void OnGuiThread(Action action) {
        if (WxKit.Application.IsGuiThread) {
            if (!IsDisposed) {
                action();
            }

            return;
        }

        WxKit.Application.Post(() => {
            if (!IsDisposed) {
                action();
            }
        });
    }
}
