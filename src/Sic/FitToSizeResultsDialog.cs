using Oire.Sic.Models;
using Oire.Sic.Utils;
using WxKit;
using static Oire.Sic.Utils.Localization;

namespace Oire.Sic;

/// <summary>The formats, sizes, and qualities an image fits the budget at, best first, to convert to one.</summary>
internal sealed class FitToSizeResultsDialog: Dialog {
    private readonly List<SizeFitProposal> _proposals;
    private readonly ListBox _resultsListBox;

    /// <summary>The proposal the user chose, valid only after the dialog returns <see cref="StandardId.Ok"/>.</summary>
    public SizeFitProposal? SelectedProposal {
        get {
            var index = _resultsListBox.SelectedIndex;
            return index >= 0 && index < _proposals.Count ? _proposals[index] : null;
        }
    }

    public FitToSizeResultsDialog(Window parent, IReadOnlyList<SizeFitProposal> proposals) : base(parent, _("Fit to File Size — Results"), style: DialogStyle.Default | DialogStyle.ResizeBorder) {
        _proposals = [.. proposals];
        TextDirection.Apply(this);

        // The label just before the list, so a screen reader names the list after it.
        var introLabel = new StaticText(this, _("C&hoose a result to convert to:"));
        _resultsListBox = new ListBox(this, _proposals.Select(Describe), size: new Size(-1, 160));
        var convertButton = new Button(this, _("Con&vert"), StandardId.Ok);
        var cancelButton = new Button(this, _("&Cancel"), StandardId.Cancel);
        convertButton.SetDefault();

        var buttons = new StdDialogButtonSizer();
        buttons.AddButton(convertButton);
        buttons.AddButton(cancelButton);
        buttons.Realize();
        var layout = new BoxSizer(Orientation.Vertical);
        layout.Add(introLabel, SizerFlags.Default.Border(Direction.Left | Direction.Right | Direction.Top, 12));
        layout.Add(_resultsListBox, new SizerFlags(1).Expand().Border(Direction.All, 12));
        layout.Add(buttons, SizerFlags.Default.Expand().Border(Direction.Left | Direction.Right | Direction.Bottom, 12));
        Sizer = layout;
        MinClientSize = new Size(480, -1);
        Fit();
        CenterOnParent();

        if (_resultsListBox.Items.Count > 0) {
            // The proposals arrive ranked best-first, so the recommended one sits at the top.
            _resultsListBox.SelectedIndex = 0;
        }

        // Enter and a double click on a result convert to it, as the Convert button does.
        _resultsListBox.ItemDoubleClicked += (_, _) => EndModal(StandardId.Ok);
        _resultsListBox.SetFocus();
    }

    private static string Describe(SizeFitProposal proposal) {
        var dimensions = _("{0}x{1}", proposal.Width, proposal.Height);
        var size = FormatSize(proposal.FileSize);

        var description = proposal.Quality.HasValue
            ? _("{0} — {1}, quality {2}% — {3}", proposal.Format, dimensions, proposal.Quality.Value, size)
            : _("{0} — {1}, full quality — {2}", proposal.Format, dimensions, size);

        return proposal.Recommended ? _("{0} (recommended)", description) : description;
    }

    private static string FormatSize(long bytes) {
        return bytes switch {
            < 1024 => _("{0} B", bytes),
            < 1024 * 1024 => _("{0} KB", (bytes / 1024.0).ToString("F1")),
            _ => _("{0} MB", (bytes / (1024.0 * 1024.0)).ToString("F1")),
        };
    }
}
