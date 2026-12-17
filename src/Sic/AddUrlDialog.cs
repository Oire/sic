using Oire.Sic.Utils;
using Serilog;
using WxKit;
using static Oire.Sic.Utils.Localization;

namespace Oire.Sic;

/// <summary>Asks for a link to an image to download and add to the queue.</summary>
internal sealed class AddUrlDialog: Dialog {
    private readonly TextCtrl _urlTextBox;

    public string Url => _urlTextBox.Value.Trim();

    public AddUrlDialog(Window parent) : base(parent, _("Add Image by Link")) {
        TextDirection.Apply(this);

        // The label comes just before the box, so a screen reader names the box after it.
        var urlLabel = new StaticText(this, _("&Link:"));
        _urlTextBox = new TextCtrl(this);
        var okButton = new Button(this, _("&OK"), StandardId.Ok);
        var cancelButton = new Button(this, _("&Cancel"), StandardId.Cancel);
        okButton.SetDefault();
        okButton.Click += OkButton_Click;

        var fields = new BoxSizer(Orientation.Horizontal);
        fields.Add(urlLabel, SizerFlags.Default.CenterVertical().Border(Direction.Right));
        fields.Add(_urlTextBox, new SizerFlags(1).Expand());
        var buttons = new StdDialogButtonSizer();
        buttons.AddButton(okButton);
        buttons.AddButton(cancelButton);
        buttons.Realize();
        var layout = new BoxSizer(Orientation.Vertical);
        layout.Add(fields, SizerFlags.Default.Expand().Border());
        layout.Add(buttons, SizerFlags.Default.Expand().Border(Direction.Left | Direction.Right | Direction.Bottom));
        Sizer = layout;
        MinClientSize = new Size(460, -1);
        Fit();
        CenterOnParent();
        _urlTextBox.SetFocus();
    }

    // Keeps the dialog open, and says why, until the link is one SIC! can download.
    private void OkButton_Click(object? sender, CommandEventArgs e) {
        if (string.IsNullOrWhiteSpace(_urlTextBox.Value)) {
            Log.Debug("AddUrlDialog: Empty URL submitted");
            DialogHelper.Show(_("Please enter a link."), _("No link entered"), MessageBoxButtons.OK, MessageBoxIcon.Warning, this);
            _urlTextBox.SetFocus();
            return;
        }

        if (!UrlHelper.IsValidHttpUrl(_urlTextBox.Value, out var parsedUrl) || parsedUrl.Length == 0) {
            Log.Debug("AddUrlDialog: Invalid URL submitted: {Url}", Url);
            DialogHelper.Show(
                _("Please enter a valid link starting with http:// or https://."),
                _("Invalid link"),
                MessageBoxButtons.OK, MessageBoxIcon.Warning, this);
            _urlTextBox.SetFocus();
            _urlTextBox.SelectAll();
            return;
        }

        EndModal(StandardId.Ok);
    }
}
