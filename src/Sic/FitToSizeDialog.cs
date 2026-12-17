using Oire.Sic.Services;
using Oire.Sic.Utils;
using Serilog;
using WxKit;
using static Oire.Sic.Utils.Localization;

namespace Oire.Sic;

/// <summary>The file size an image has to fit in, and the width it may not go past.</summary>
internal sealed class FitToSizeDialog: Dialog {
    private readonly TextCtrl _maxSizeTextBox;
    private readonly CheckBox _limitWidthCheckBox;
    private readonly StaticText _maxWidthLabel;
    private readonly TextCtrl _maxWidthTextBox;

    /// <summary>The requested size budget in bytes.</summary>
    public long MaxBytes { get; private set; }

    /// <summary>The optional upper bound on output width in pixels, or <c>null</c> when not limited.</summary>
    public int? WidthLimit { get; private set; }

    public FitToSizeDialog(Window parent) : base(parent, _("Fit to File Size")) {
        TextDirection.Apply(this);

        // A label just before each box, so a screen reader names the box after it.
        var maxSizeLabel = new StaticText(this, _("Maximum file size (&KB):"));
        _maxSizeTextBox = new TextCtrl(this);
        _limitWidthCheckBox = new CheckBox(this, _("&Limit width (keeps proportions)"));
        _maxWidthLabel = new StaticText(this, _("Maximum &width (px):"));
        _maxWidthTextBox = new TextCtrl(this);
        var okButton = new Button(this, _("&OK"), StandardId.Ok);
        var cancelButton = new Button(this, _("&Cancel"), StandardId.Cancel);
        okButton.SetDefault();

        var grid = new GridBagSizer(new Size(8, 8));
        grid.Add(maxSizeLabel, new GridPosition(0, 0), flags: SizerFlags.Default.CenterVertical());
        grid.Add(_maxSizeTextBox, new GridPosition(0, 1), flags: SizerFlags.Default.Expand());
        grid.Add(_limitWidthCheckBox, new GridPosition(1, 0), new GridSpan(1, 2));
        grid.Add(_maxWidthLabel, new GridPosition(2, 0), flags: SizerFlags.Default.CenterVertical());
        grid.Add(_maxWidthTextBox, new GridPosition(2, 1), flags: SizerFlags.Default.Expand());
        grid.AddGrowableColumn(1);
        var buttons = new StdDialogButtonSizer();
        buttons.AddButton(okButton);
        buttons.AddButton(cancelButton);
        buttons.Realize();
        var layout = new BoxSizer(Orientation.Vertical);
        layout.Add(grid, SizerFlags.Default.Expand().Border(Direction.All, 12));
        layout.Add(buttons, SizerFlags.Default.Expand().Border(Direction.Left | Direction.Right | Direction.Bottom, 12));
        Sizer = layout;
        MinClientSize = new Size(380, -1);
        Fit();
        CenterOnParent();

        _maxWidthLabel.IsEnabled = false;
        _maxWidthTextBox.IsEnabled = false;
        _limitWidthCheckBox.CheckedChanged += LimitWidthCheckBox_CheckedChanged;
        _maxSizeTextBox.GotFocus += (_, e) => {
            WxKit.Application.Post(_maxSizeTextBox.SelectAll);
            e.Skip();
        };
        _maxWidthTextBox.GotFocus += (_, e) => {
            WxKit.Application.Post(_maxWidthTextBox.SelectAll);
            e.Skip();
        };
        okButton.Click += OkButton_Click;
        _maxSizeTextBox.SetFocus();
    }

    private void LimitWidthCheckBox_CheckedChanged(object? sender, CommandEventArgs e) {
        var enabled = _limitWidthCheckBox.IsChecked;
        _maxWidthLabel.IsEnabled = enabled;
        _maxWidthTextBox.IsEnabled = enabled;

        if (enabled) {
            _maxWidthTextBox.SetFocus();
        }
    }

    // Keeps the dialog open, and says why, until the size, and the width when limited, are valid.
    private void OkButton_Click(object? sender, CommandEventArgs e) {
        var sizeText = _maxSizeTextBox.Value.Trim();

        if (!int.TryParse(sizeText, out var kilobytes) || kilobytes < 1) {
            Log.Debug("FitToSizeDialog: Invalid size entered: {Input}", sizeText);
            DialogHelper.Show(
                _("Please enter a maximum file size in KB (a whole number of at least 1)."),
                _("Invalid size"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning, this);
            _maxSizeTextBox.SetFocus();
            _maxSizeTextBox.SelectAll();
            return;
        }

        int? width = null;

        if (_limitWidthCheckBox.IsChecked) {
            var widthText = _maxWidthTextBox.Value.Trim();

            if (!int.TryParse(widthText, out var w) || w < 1 || w > ResizeValidator.MaxDimension) {
                Log.Debug("FitToSizeDialog: Invalid width entered: {Input}", widthText);
                DialogHelper.Show(
                    _("Please enter a valid maximum width (1–{0}).", ResizeValidator.MaxDimension),
                    _("Invalid width"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning, this);
                _maxWidthTextBox.SetFocus();
                _maxWidthTextBox.SelectAll();
                return;
            }

            width = w;
        }

        MaxBytes = (long)kilobytes * 1024;
        WidthLimit = width;
        EndModal(StandardId.Ok);
    }
}
