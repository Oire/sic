using Oire.Sic.Utils;
using Serilog;
using WxKit;
using static Oire.Sic.Utils.Localization;

namespace Oire.Sic;

/// <summary>Picks a folder of images to add, which kind of image, and whether to look in its subfolders.</summary>
internal sealed class AddFolderDialog: Dialog {
    private static (string Label, string[] Extensions)[] GetFilters() => [
        (_("All supported images"), ["*.jpg", "*.jpeg", "*.png", "*.webp", "*.ico", "*.bmp", "*.tif", "*.tiff", "*.gif", "*.avif", "*.heic", "*.heif"]),
        (_("JPEG images (*.jpg, *.jpeg)"), ["*.jpg", "*.jpeg"]),
        (_("PNG images (*.png)"), ["*.png"]),
        (_("WebP images (*.webp)"), ["*.webp"]),
        (_("ICO icons (*.ico)"), ["*.ico"]),
        (_("BMP images (*.bmp)"), ["*.bmp"]),
        (_("TIFF images (*.tif, *.tiff)"), ["*.tif", "*.tiff"]),
        (_("GIF images (*.gif)"), ["*.gif"]),
        (_("AVIF images (*.avif)"), ["*.avif"]),
        (_("HEIC images (*.heic, *.heif)"), ["*.heic", "*.heif"]),
    ];

    private readonly (string Label, string[] Extensions)[] _filters = GetFilters();
    private readonly TextCtrl _folderTextBox;
    private readonly Choice _filterComboBox;
    private readonly CheckBox _includeSubfoldersCheckBox;

    public string SelectedFolder => _folderTextBox.Value;
    public string[] SelectedExtensions => _filters[Math.Max(_filterComboBox.SelectedIndex, 0)].Extensions;
    public bool IncludeSubfolders => _includeSubfoldersCheckBox.IsChecked;

    public AddFolderDialog(Window parent) : base(parent, _("Add Folder")) {
        TextDirection.Apply(this);

        // A label just before each field, so a screen reader names the field after it.
        var folderLabel = new StaticText(this, _("&Folder:"));
        _folderTextBox = new TextCtrl(this, Config.General.LastInputFolder, style: TextCtrlStyle.ReadOnly);
        var browseButton = new Button(this, _("&Browse..."));
        var filterLabel = new StaticText(this, _("Fi&lter:"));
        _filterComboBox = new Choice(this, _filters.Select(filter => filter.Label));
        _filterComboBox.SelectedIndex = 0;
        _includeSubfoldersCheckBox = new CheckBox(this, _("Include &All Subfolders"));
        var okButton = new Button(this, _("&OK"), StandardId.Ok);
        var cancelButton = new Button(this, _("&Cancel"), StandardId.Cancel);
        okButton.SetDefault();

        var grid = new GridBagSizer(new Size(8, 8));
        grid.Add(folderLabel, new GridPosition(0, 0), flags: SizerFlags.Default.CenterVertical());
        grid.Add(_folderTextBox, new GridPosition(0, 1), flags: SizerFlags.Default.Expand().CenterVertical());
        grid.Add(browseButton, new GridPosition(0, 2));
        grid.Add(filterLabel, new GridPosition(1, 0), flags: SizerFlags.Default.CenterVertical());
        grid.Add(_filterComboBox, new GridPosition(1, 1), new GridSpan(1, 2), SizerFlags.Default.Expand());
        grid.Add(_includeSubfoldersCheckBox, new GridPosition(2, 1), new GridSpan(1, 2));
        grid.AddGrowableColumn(1);
        var buttons = new StdDialogButtonSizer();
        buttons.AddButton(okButton);
        buttons.AddButton(cancelButton);
        buttons.Realize();
        var layout = new BoxSizer(Orientation.Vertical);
        layout.Add(grid, SizerFlags.Default.Expand().Border(Direction.All, 12));
        layout.Add(buttons, SizerFlags.Default.Expand().Border(Direction.Left | Direction.Right | Direction.Bottom, 12));
        Sizer = layout;
        MinClientSize = new Size(480, -1);
        Fit();
        CenterOnParent();

        browseButton.Click += BrowseButton_Click;
        okButton.Click += OkButton_Click;
        browseButton.SetFocus();
    }

    private void BrowseButton_Click(object? sender, CommandEventArgs e) {
        using var dialog = new DirDialog(this, _("Select folder containing images"), _folderTextBox.Value, DirDialogStyle.DirectoryMustExist);

        if (dialog.ShowModal() == StandardId.Ok) {
            _folderTextBox.Value = dialog.Path;
        }
    }

    // Keeps the dialog open, and says why, until a folder is chosen, and remembers the folder.
    private void OkButton_Click(object? sender, CommandEventArgs e) {
        if (string.IsNullOrWhiteSpace(_folderTextBox.Value)) {
            Log.Debug("AddFolderDialog: No folder selected");
            DialogHelper.Show(_("Please select a folder."), _("No folder selected"), MessageBoxButtons.OK, MessageBoxIcon.Warning, this);
            return;
        }

        Config.General.LastInputFolder = _folderTextBox.Value;
        Config.Save();
        EndModal(StandardId.Ok);
    }
}
