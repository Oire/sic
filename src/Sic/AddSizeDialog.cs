using Oire.Sic.Utils;
using Serilog;
using WxKit;
using static Oire.Sic.Utils.Localization;

namespace Oire.Sic;

/// <summary>Asks for one size, in pixels, to add to a custom ICO.</summary>
internal sealed class AddSizeDialog: Dialog {
    private const uint MinimumSize = 16;
    private const uint MaximumSize = 512;

    private readonly TextCtrl _sizeTextBox;

    public uint EnteredSize { get; private set; }

    public AddSizeDialog(Window parent) : base(parent, _("Add Size")) {
        TextDirection.Apply(this);

        // The label just before the box, so a screen reader names the box after it.
        var sizeLabel = new StaticText(this, _("Si&ze (16–512):"));
        _sizeTextBox = new TextCtrl(this);
        var okButton = new Button(this, _("&OK"), StandardId.Ok);
        var cancelButton = new Button(this, _("&Cancel"), StandardId.Cancel);
        okButton.SetDefault();

        var field = new BoxSizer(Orientation.Horizontal);
        field.Add(sizeLabel, SizerFlags.Default.CenterVertical().Border(Direction.Right));
        field.Add(_sizeTextBox, new SizerFlags(1).CenterVertical());
        var buttons = new StdDialogButtonSizer();
        buttons.AddButton(okButton);
        buttons.AddButton(cancelButton);
        buttons.Realize();
        var layout = new BoxSizer(Orientation.Vertical);
        layout.Add(field, SizerFlags.Default.Expand().Border(Direction.All, 12));
        layout.Add(buttons, SizerFlags.Default.Expand().Border(Direction.Left | Direction.Right | Direction.Bottom, 12));
        Sizer = layout;
        MinClientSize = new Size(300, -1);
        Fit();
        CenterOnParent();

        okButton.Click += OkButton_Click;
        _sizeTextBox.SetFocus();
    }

    // Keeps the dialog open, and says why, until the size is a number in range.
    private void OkButton_Click(object? sender, CommandEventArgs e) {
        var text = _sizeTextBox.Value.Trim();

        if (!uint.TryParse(text, out var value) || value < MinimumSize || value > MaximumSize) {
            Log.Debug("AddSizeDialog: Invalid size entered: {Input}", text);
            DialogHelper.Show(
                _("Please enter a number between {0} and {1}.", MinimumSize, MaximumSize),
                _("Invalid Size"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning, this);
            _sizeTextBox.SetFocus();
            _sizeTextBox.SelectAll();
            return;
        }

        EnteredSize = value;
        EndModal(StandardId.Ok);
    }
}
