using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Oire.Sic.Models;
using Oire.Sic.Services;
using Oire.Sic.Utils;
using Oire.Sic.Utils.Enums;
using Serilog;
using WxKit;
using static Oire.Sic.Utils.Localization;
using Image = WxKit.Image;
using ImageConverter = Oire.Sic.Services.ImageConverter;
using ResizeMode = Oire.Sic.Models.ResizeMode;

namespace Oire.Sic;

public sealed partial class MainWindow: Frame {
    private const int FileNameColumn = 0;
    private const int StatusColumn = 4;

    private readonly List<ImageItem> _imageItems = [];
    private ImageItem? _selectedItem;
    private bool _hasPlaceholder;
    private bool _isAutoFilling;
    private bool _isLoadingFiles;

    // Set while ApplyPreset writes the controls, so their handlers neither auto-fill nor clear
    // the pin. Unlike _isAutoFilling, it's set once around the whole write.
    private bool _isApplyingPreset;

    // Whether a preset's sizes are pinned, so selecting an image doesn't overwrite them, and which
    // size boxes SIC! filled in from the selected image. PresetCapturer leaves those out of a new
    // preset.
    private readonly ResizeFieldTracker _resizeFields = new();
    private int _clipboardImageCount;

    // Formats a preset put in the dropdown although Settings hides them. They stay until SIC!
    // closes, and go through ImageConverter.GetDropdownFormats, never GetEnabledFormats.
    private readonly HashSet<string> _sessionFormats = new(StringComparer.OrdinalIgnoreCase);

    // Clipboard auto-detection (issue #36). _clipboardWatchArmed gates the watcher until the
    // window is first shown, so no prompt appears before the window is visible. Detection uses two
    // gates: Win32's monotonic sequence number is a cheap "did anything change at all" check,
    // and a content signature (hash of the image bytes / sorted file paths / link) suppresses
    // re-prompts when the user re-copies the *same* content (which bumps the sequence number but
    // not the signature). _clipboardPromptOpen guards against a second prompt opening while one
    // is already up.
    private uint _lastClipboardSequence;
    private string? _lastClipboardSignature;
    private bool _clipboardWatchArmed;
    private bool _clipboardPromptOpen;

    // Selecting a range of rows raises a selection event for each, so the preview, which decodes
    // the image, is updated once they are all in.
    private bool _selectionUpdatePending;

    private static readonly string[] ClipboardImageExtensions =
        [".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".ico", ".avif", ".heic", ".heif"];

    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();

    private readonly Timer _previewDebounceTimer = new();
    private UpdateService? _updateService;

    // The controls, made in the order Tab reaches them.
    private readonly Panel _panel;
    private readonly ListView _imageListView;
    private readonly StaticBitmap _previewBitmap;
    private readonly StaticText _formatLabel;
    private readonly Choice _formatComboBox;
    private readonly CheckBox _resizeCheckBox;
    private readonly StaticBoxSizer _resizeModeGroup;
    private readonly RadioButton _keepProportionsRadioButton;
    private readonly RadioButton _cropRadioButton;
    private readonly StaticText _widthLabel;
    private readonly TextCtrl _widthTextBox;
    private readonly StaticText _heightLabel;
    private readonly TextCtrl _heightTextBox;
    private readonly Button _convertSelectedButton;
    private readonly Button _convertButton;

    // What screen readers speak a status through when the status bar is an action's only feedback.
    private readonly LiveRegion _liveRegion;

    // The menu items whose state follows the queue.
    private MenuItem? _removeMenuItem;
    private MenuItem? _removeAllMenuItem;
    private MenuItem? _convertSelectedMenuItem;
    private MenuItem? _convertAllMenuItem;
    private MenuItem? _multiSizeIcoMenuItem;
    private MenuItem? _fitToSizeMenuItem;

    private sealed record BatchAddResult(List<ImageItem> Items, List<string> Errors, int SkippedPlaceholders);

    public MainWindow() : base(null, "SIC! — Simple Image Converter", size: new Size(900, 550)) {
        TextDirection.Apply(this);
        MinSize = new Size(640, 400);
        LoadIcon();

        _panel = new Panel(this);
        _imageListView = new ListView(_panel);
        for (var column = 0; column < 5; column++) {
            _imageListView.InsertColumn(column, string.Empty);
        }

        _imageListView.DragAcceptFiles(true);
        _previewBitmap = new StaticBitmap(_panel, null) {
            ScaleMode = ScaleMode.AspectFit,
        };
        _previewBitmap.DisableFocusFromKeyboard();
        _formatLabel = new StaticText(_panel, string.Empty);
        _formatComboBox = new Choice(_panel);
        _resizeCheckBox = new CheckBox(_panel, string.Empty);
        _resizeModeGroup = new StaticBoxSizer(Orientation.Horizontal, _panel);
        _keepProportionsRadioButton = new RadioButton(_resizeModeGroup.StaticBox!, string.Empty, style: RadioButtonStyle.Group) {
            IsChecked = true,
        };
        _cropRadioButton = new RadioButton(_resizeModeGroup.StaticBox!, string.Empty);
        _resizeModeGroup.Add(_keepProportionsRadioButton, SizerFlags.Default.Border(Direction.Right));
        _resizeModeGroup.Add(_cropRadioButton);
        _widthLabel = new StaticText(_panel, string.Empty);
        _widthTextBox = new TextCtrl(_panel);
        _heightLabel = new StaticText(_panel, string.Empty);
        _heightTextBox = new TextCtrl(_panel);
        _convertSelectedButton = new Button(_panel, string.Empty);
        _convertButton = new Button(_panel, string.Empty);
        using (var bold = _convertButton.Font) {
            _convertButton.Font = bold?.WithBold();
        }

        _liveRegion = new LiveRegion(_panel);

        LayOut();
        CreateStatusBar();
        ApplyTexts();
        SetResizeControlsEnabled(false);
        SetupEventHandlers();
        PopulateFormatComboBox();
        UpdateMenuState();
        UpdatePlaceholderState();
        Center();

        // Once the window is up and the event loop runs.
        WxKit.Application.Post(OnShown);
    }

    /// <summary>
    /// The layout, a grid of four even columns: the queue and the preview, then a row each for the
    /// format and Resize, the resize mode and Convert Selected, and the sizes and Convert All.
    /// </summary>
    private void LayOut() {
        var sizes = new BoxSizer(Orientation.Horizontal);
        sizes.Add(_widthLabel, SizerFlags.Default.CenterVertical().Border(Direction.Right));
        sizes.Add(_widthTextBox, new SizerFlags(1).CenterVertical().Border(Direction.Right));
        sizes.Add(_heightLabel, SizerFlags.Default.CenterVertical().Border(Direction.Right));
        sizes.Add(_heightTextBox, new SizerFlags(1).CenterVertical());

        var grid = new GridBagSizer(new Size(8, 6));
        grid.Add(_imageListView, new GridPosition(0, 0), new GridSpan(1, 2), SizerFlags.Default.Expand());
        grid.Add(_previewBitmap, new GridPosition(0, 2), new GridSpan(1, 2), SizerFlags.Default.Expand());
        grid.Add(_formatLabel, new GridPosition(1, 0), flags: SizerFlags.Default.CenterVertical());
        grid.Add(_formatComboBox, new GridPosition(1, 1), flags: SizerFlags.Default.Expand());
        grid.Add(_resizeCheckBox, new GridPosition(1, 2), new GridSpan(1, 2), SizerFlags.Default.CenterVertical());
        grid.Add(_resizeModeGroup, new GridPosition(2, 0), new GridSpan(1, 3), SizerFlags.Default.Expand());
        grid.Add(_convertSelectedButton, new GridPosition(2, 3), flags: SizerFlags.Default.Expand().Bottom());
        grid.Add(sizes, new GridPosition(3, 0), new GridSpan(1, 3), SizerFlags.Default.Expand());
        grid.Add(_convertButton, new GridPosition(3, 3), flags: SizerFlags.Default.Expand());
        grid.AddGrowableRow(0);
        for (var column = 0; column < 4; column++) {
            grid.AddGrowableColumn(column, 1);
        }

        var border = new BoxSizer(Orientation.Vertical);
        border.Add(grid, new SizerFlags(1).Expand().Border(Direction.All, 8));
        _panel.Sizer = border;
    }

    /// <summary>
    /// Every text in the window, in the active language, from its menus to its column headers. It
    /// runs at start and after a language change, which leaves the queue as it is.
    /// </summary>
    private void ApplyTexts() {
        _imageListView.Label = _("Images list");
        string[] headers = [_("File Name"), _("Format"), _("Dimensions"), _("Size"), _("Status")];
        for (var column = 0; column < headers.Length; column++) {
            using var header = new ListItem { Text = headers[column] };
            _imageListView.SetColumn(column, header);
        }

        _formatLabel.Label = _("Target &Format:");
        _resizeCheckBox.Label = _("Resi&ze");
        _resizeModeGroup.StaticBox!.Label = _("Resize &Mode:");
        _keepProportionsRadioButton.Label = _("&Keep proportions");
        _cropRadioButton.Label = _("&Crop");
        _widthLabel.Label = _("&Width:");
        _heightLabel.Label = _("&Height:");
        _convertSelectedButton.Label = _("Convert &Selected");
        _convertButton.Label = _("Convert &All");
        MenuBar = BuildMenuBar();
        if (_hasPlaceholder) {
            _imageListView.SetItem(0, FileNameColumn, _("Add your images here"));
        }

        AutoSizeListColumns();
        _panel.Layout();
        SetStatus(_("Ready"));
    }

    private void LoadIcon() {
        using var stream = typeof(MainWindow).Assembly.GetManifestResourceStream("sic.ico");
        if (stream is null) {
            return;
        }

        // The .ico holds several sizes; the title bar takes the one wxWidgets loads first.
        Image.AddIconHandler();
        using var image = Image.FromStream(stream, BitmapType.Ico);
        if (image is null) {
            return;
        }

        using var bitmap = new Bitmap(image);
        Icon = Icon.FromBitmap(bitmap);
    }

    /// <summary>
    /// Stands up the <see cref="UpdateService"/> and applies the user's two update preferences: an
    /// optional one-shot silent check now, and an optional background loop at the configured
    /// frequency. Both are independently toggled in Settings. A check that can't reach the network
    /// is logged and ignored — it never interrupts startup.
    /// </summary>
    private void OnShown() {
        if (IsDisposed) {
            return;
        }

        InitializeUpdates();

        // Now that the window is visible, the clipboard watcher is safe to run; do the
        // initial "on opening" check here. The Activated handler covers later focus gains.
        _clipboardWatchArmed = true;
        CheckClipboardForImport();
    }

    private void InitializeUpdates() {
        if (_updateService is not null) {
            return;
        }

        try {
            _updateService = new UpdateService(this, ConfirmExit);
        } catch (Exception ex) {
            Log.Error(ex, "Failed to initialize update service");
            return;
        }

        _updateService.ConfigurePeriodicChecks(Config.General.UpdateCheckInterval);

        if (Config.General.CheckForUpdatesOnStartup) {
            // Fire-and-forget: CheckForUpdatesAsync swallows its own exceptions, so the
            // discarded task can never surface a fault. announceNoUpdate: false keeps a
            // "you're up to date" or offline result silent — only an available update pops UI.
            // Named local instead of `_ = ...` because `_` is the GetText method here
            // (using static Localization).
            var discard = _updateService.CheckForUpdatesAsync(announceNoUpdate: false);
            GC.KeepAlive(discard);
        }
    }

    private void SetupEventHandlers() {
        _convertSelectedButton.Click += ConvertSelectedMenuItem_Click;
        _convertButton.Click += ConvertButton_Click;
        _resizeCheckBox.CheckedChanged += ResizeCheckBox_CheckedChanged;
        _keepProportionsRadioButton.Selected += ResizeModeRadioButton_CheckedChanged;
        _cropRadioButton.Selected += ResizeModeRadioButton_CheckedChanged;
        _widthTextBox.GotFocus += (_, e) => {
            WxKit.Application.Post(_widthTextBox.SelectAll);
            e.Skip();
        };
        _heightTextBox.GotFocus += (_, e) => {
            WxKit.Application.Post(_heightTextBox.SelectAll);
            e.Skip();
        };
        _widthTextBox.TextChanged += WidthTextBox_TextChanged;
        _heightTextBox.TextChanged += HeightTextBox_TextChanged;
        _imageListView.ItemSelected += (_, _) => ImageListView_SelectedIndexChanged();
        _imageListView.ItemDeselected += (_, _) => ImageListView_SelectedIndexChanged();
        _imageListView.DropFiles += ImageListView_DragDrop;

        // Preview debounce
        _previewDebounceTimer.Tick += (_, _) => UpdatePreview();

        // Keyboard: before any control sees the key.
        CharHook += MainWindow_KeyDown;

        // Clipboard auto-detection on focus (issue #36)
        Activated += MainWindow_Activated;

        // Closing
        Closing += MainWindow_FormClosing;
    }

    /// <summary>
    /// Brings the window to the front, restored if it was minimized, as a second launch of SIC!
    /// asks it to.
    /// </summary>
    public void BringToFront() {
        if (IsMinimized) {
            IsMinimized = false;
        }

        Raise();
    }

    private void PopulateFormatComboBox() {
        // Preserve the current pick across a refresh (e.g. after Settings narrows the list),
        // falling back to the first format when the previous one is no longer shown.
        var previous = _formatComboBox.Selection >= 0 ? _formatComboBox.StringSelection : null;

        _formatComboBox.Clear();
        var formats = ImageConverter.GetDropdownFormats(Config.General.GetEnabledFormatKeys(), _sessionFormats);
        foreach (var format in formats) {
            _formatComboBox.Append(format);
        }

        if (_formatComboBox.Count == 0) {
            return;
        }

        var index = previous != null ? _formatComboBox.FindString(previous, caseSensitive: true) : -1;
        _formatComboBox.Selection = index >= 0 ? index : 0;
    }

    private string? SelectedFormat => _formatComboBox.Selection >= 0 ? _formatComboBox.StringSelection : null;

    private void UpdateMenuState() {
        var hasItems = _imageItems.Count > 0;
        var hasSelection = hasItems && _imageListView.SelectedItemCount > 0;

        _convertSelectedButton.IsEnabled = hasSelection;
        _convertButton.IsEnabled = hasItems;

        // The Edit and Convert menus themselves stay enabled, since Convert > Presets works on an
        // empty queue.
        SetEnabled(_removeMenuItem, hasSelection);
        SetEnabled(_removeAllMenuItem, hasItems);
        SetEnabled(_convertSelectedMenuItem, hasSelection);
        SetEnabled(_convertAllMenuItem, hasItems);
        SetEnabled(_multiSizeIcoMenuItem, hasSelection);
        SetEnabled(_fitToSizeMenuItem, hasSelection);
    }

    private static void SetEnabled(MenuItem? item, bool enabled) {
        if (item is not null) {
            item.IsEnabled = enabled;
        }
    }

    // Placeholder management is split out of UpdateMenuState, so it runs only from the tail of
    // user-initiated add and remove flows, never from the list's own selection events.
    private void UpdatePlaceholderState() {
        if (_imageItems.Count > 0) {
            HidePlaceholder();
        } else {
            ShowPlaceholder();
        }
    }

    /// <summary>Drops the selection, so no row is selected.</summary>
    private void ClearListSelection() {
        foreach (var row in SelectedRows()) {
            _imageListView.Select(row, false);
        }
    }

    /// <summary>The selected rows, in order.</summary>
    private List<int> SelectedRows() {
        var rows = new List<int>();
        for (var row = _imageListView.FirstSelected; row >= 0; row = _imageListView.GetNextSelected(row)) {
            rows.Add((int)row);
        }

        return rows;
    }

    /// <summary>Selects and focuses one row, and scrolls it into view.</summary>
    private void SelectRow(int row) {
        _imageListView.Select(row);
        _imageListView.FocusedItem = row;
        _imageListView.EnsureVisible(row);
    }

    /// <summary>
    /// Re-measures every column against its content and header, so file names show in full.
    /// </summary>
    private void AutoSizeListColumns() {
        for (var column = 0; column < 5; column++) {
            _imageListView.SetColumnWidth(column, -2);
        }
    }

    /// <summary>Adds one row of the list, in column order.</summary>
    private void AddRow(ImageItem item) {
        var row = _imageListView.InsertItem(_imageListView.ItemCount, item.FileName);
        _imageListView.SetItem(row, 1, item.OriginalFormat);
        _imageListView.SetItem(row, 2, item.GetDimensionsDisplay());
        _imageListView.SetItem(row, 3, item.GetSizeDisplay());
        _imageListView.SetItem(row, StatusColumn, string.Empty);
    }

    private void SetRowStatus(int row, string status) => _imageListView.SetItem(row, StatusColumn, status);

    /// <summary>
    /// The whole menu bar, made again rather than changed, so a language change or a new preset
    /// takes effect at once.
    /// </summary>
    private MenuBar BuildMenuBar() {
        var file = new Menu();
        file.Append(StandardId.Any, Item(_("Add &Image..."), _("Ctrl+N"))).Click += AddImageMenuItem_Click;
        file.Append(StandardId.Any, Item(_("Add F&older..."), _("Ctrl+Shift+N"))).Click += AddFolderMenuItem_Click;
        file.Append(StandardId.Any, Item(_("Add Image by &Link..."), _("Ctrl+L"))).Click += AddByLinkMenuItem_Click;
        file.AppendSeparator();
        file.Append(StandardId.Preferences, Item(_("&Settings..."), _("Ctrl+,"))).Click += SettingsMenuItem_Click;
        file.AppendSeparator();
        file.Append(StandardId.Exit, Item(_("E&xit"), _("Alt+F4"))).Click += (_, _) => Close();

        var edit = new Menu();
        _removeMenuItem = edit.Append(StandardId.Any, Item(_("&Remove"), _("Del")));
        _removeMenuItem.Click += (_, _) => RemoveMenuItem_Click();
        _removeAllMenuItem = edit.Append(StandardId.Any, Item(_("Remove &All"), _("Ctrl+Shift+Del")));
        _removeAllMenuItem.Click += (_, _) => RemoveAllMenuItem_Click();

        var convert = new Menu();
        _convertSelectedMenuItem = convert.Append(StandardId.Any, Item(_("Convert &Selected"), _("F5")));
        _convertSelectedMenuItem.Click += ConvertSelectedMenuItem_Click;
        _convertAllMenuItem = convert.Append(StandardId.Any, Item(_("Convert &All"), _("Ctrl+Shift+F5")));
        _convertAllMenuItem.Click += ConvertButton_Click;
        convert.AppendSeparator();
        _multiSizeIcoMenuItem = convert.Append(StandardId.Any, Item(_("Create Multi-size &ICO..."), _("Ctrl+Alt+F5")));
        _multiSizeIcoMenuItem.Click += CreateMultiSizeIcoMenuItem_Click;
        _fitToSizeMenuItem = convert.Append(StandardId.Any, Item(_("&Fit to File Size..."), _("Ctrl+Alt+Shift+F5")));
        _fitToSizeMenuItem.Click += FitToFileSizeMenuItem_Click;
        PresetMenuBuilder.AddTo(convert, Config.Presets, ApplyPreset, AddPreset, ManagePresets);

        var help = new Menu();
        help.Append(StandardId.Any, Item(_("Read User &Manual"), _("F1"))).Click += UserManualMenuItem_Click;
        help.Append(StandardId.Any, _("Check for &Updates...")).Click += CheckForUpdatesMenuItem_Click;
        help.AppendSeparator();
        help.Append(StandardId.Any, Item(_("&Donate..."), _("Ctrl+Shift+D"))).Click += DonateMenuItem_Click;
        help.Append(StandardId.About, Item(_("&About SIC!..."), _("Shift+F1"))).Click += (_, _) => {
            using var dialog = new AboutDialog(this);
            dialog.ShowModal();
        };

        var bar = new MenuBar();
        bar.Append(file, _("&File"));
        bar.Append(edit, _("&Edit"));
        bar.Append(convert, _("&Convert"));
        bar.Append(help, _("&Help"));
        return bar;
    }

    /// <summary>
    /// A menu item's text and its shortcut, after a tab, which wxWidgets also takes as the key that
    /// chooses it. The shortcut is translated display text, so German shows Strg+N, which
    /// wxWidgets reads as well.
    /// </summary>
    private static string Item(string text, string shortcut) => $"{text}\t{shortcut}";

    private void ShowPlaceholder() {
        if (_hasPlaceholder) {
            return;
        }

        _hasPlaceholder = true;
        _imageListView.InsertItem(0, _("Add your images here"));
        _imageListView.SetItemTextColor(0, SystemSettings.GetColor(SystemColor.GrayText));
        // Select + focus so a screen reader announces the empty-list text.
        // The convert/remove handlers guard against _imageItems being empty,
        // so nothing acts on this fake selection.
        SelectRow(0);
    }

    private void HidePlaceholder() {
        if (!_hasPlaceholder) {
            return;
        }

        _hasPlaceholder = false;
        _imageListView.DeleteItem(0);
    }

    // --- File menu handlers ---

    private async void AddImageMenuItem_Click(object? sender, CommandEventArgs e) {
        using var dialog = new FileDialog(
            this,
            _("Select images to add"),
            wildcard: _("Image files") + "|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tiff;*.tif;*.webp;*.ico;*.avif;*.heic;*.heif|" + _("All files") + "|*.*",
            style: FileDialogStyle.Open | FileDialogStyle.FileMustExist | FileDialogStyle.Multiple);

        if (dialog.ShowModal() != StandardId.Ok) {
            return;
        }

        var paths = dialog.Paths;
        await AddFilesAsync(paths);
    }

    private async void AddFolderMenuItem_Click(object? sender, CommandEventArgs e) {
        SearchOption searchOption;
        string[] extensions;
        string folder;
        using (var dialog = new AddFolderDialog(this)) {
            if (dialog.ShowModal() != StandardId.Ok) {
                return;
            }

            searchOption = dialog.IncludeSubfolders ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
            extensions = dialog.SelectedExtensions;
            folder = dialog.SelectedFolder;
        }

        var files = FileHelper.EnumerateImageFiles(folder, extensions, searchOption).ToArray();

        if (files.Length == 0) {
            Log.Debug("AddFolderMenuItem_Click: No matching images in folder {Folder}", folder);
            DialogHelper.Show(_("No matching images found in the selected folder."), _("No images found"), MessageBoxButtons.OK, MessageBoxIcon.Information, this);
            return;
        }

        await AddFilesAsync(files, folder);
    }

    private async void AddByLinkMenuItem_Click(object? sender, CommandEventArgs e) {
        string url;
        using (var dialog = new AddUrlDialog(this)) {
            if (dialog.ShowModal() != StandardId.Ok) {
                return;
            }

            url = dialog.Url;
        }

        await PasteFromUrlAsync(url);
    }

    /// <summary>
    /// The row a single-image command should act on: the one with the focus when it is selected,
    /// and otherwise the first selected row.
    /// </summary>
    private int FocusedOrFirstSelectedIndex() {
        var focused = _imageListView.FocusedItem;
        return focused >= 0 && _imageListView.IsSelected(focused) ? (int)focused : (int)_imageListView.FirstSelected;
    }

    private void RemoveMenuItem_Click() {
        if (_imageItems.Count == 0 || _imageListView.SelectedItemCount == 0) {
            return;
        }

        // Descending, so removing one cannot shift the index of another still to go.
        var indices = SelectedRows().OrderByDescending(i => i).ToList();

        foreach (var removed in indices) {
            _imageItems.RemoveAt(removed);
            _imageListView.DeleteItem(removed);
        }

        // Land on the row that took the place of the first one removed, so the selection ends
        // up somewhere predictable rather than nowhere - a list with nothing selected announces
        // nothing when focus returns to it.
        var index = indices[^1];

        if (_imageListView.ItemCount > 0) {
            SelectRow(Math.Min(index, _imageListView.ItemCount - 1));
        } else {
            ClearPreview();
        }

        SetStatus(_n("1 image in queue", "{0} images in queue", _imageItems.Count, _imageItems.Count));
        UpdateMenuState();
        UpdatePlaceholderState();
    }

    private void RemoveAllMenuItem_Click() {
        ClearListSelection();
        _imageItems.Clear();
        _imageListView.DeleteAllItems();
        _hasPlaceholder = false;
        ClearPreview();
        SetStatus(_("Ready"));
        UpdateMenuState();
        UpdatePlaceholderState();
    }

    private void SettingsMenuItem_Click(object? sender, CommandEventArgs e) {
        var previousLanguage = Config.General.Language;
        bool updatePeriodicCheckChanged;
        using (var dialog = new SettingsDialog(this)) {
            if (dialog.ShowModal() != StandardId.Ok) {
                return;
            }

            updatePeriodicCheckChanged = dialog.UpdatePeriodicCheckChanged;
        }

        if (updatePeriodicCheckChanged) {
            _updateService?.ConfigurePeriodicChecks(Config.General.UpdateCheckInterval);
        }

        if (Config.General.Language != previousLanguage) {
            ApplyLocalization();
        }

        // The Images tab can change which target formats are offered — rebuild the dropdown.
        PopulateFormatComboBox();
    }

    /// <summary>
    /// Shows the window in the new language, and mirrors it for a right-to-left one, keeping the
    /// queue as it is.
    /// </summary>
    private void ApplyLocalization() {
        TextDirection.Apply(this);
        ApplyTexts();
        Layout();
    }

    // --- Convert handlers ---

    private bool TryGetConversionParams(out string targetFormat, out int? width, out int? height, out ResizeMode resizeMode) {
        targetFormat = "";
        width = null;
        height = null;
        resizeMode = ResizeMode.KeepProportions;

        if (SelectedFormat is not { } format) {
            Log.Debug("TryGetConversionParams: No format selected");
            DialogHelper.Show(_("Please select a target format."), _("No format selected"), MessageBoxButtons.OK, MessageBoxIcon.Warning, this);
            return false;
        }

        targetFormat = format;

        if (!_resizeCheckBox.IsChecked) {
            return true;
        }

        resizeMode = _cropRadioButton.IsChecked ? ResizeMode.Crop : ResizeMode.KeepProportions;
        var error = ResizeValidator.Validate(_widthTextBox.Value, _heightTextBox.Value, resizeMode, out width, out height);

        if (error == ResizeError.None) {
            return true;
        }

        Log.Debug("TryGetConversionParams: Invalid resize sizes ({Error}): {Width} x {Height}", error, _widthTextBox.Value, _heightTextBox.Value);
        DialogHelper.ShowResizeError(error, resizeMode, _widthTextBox, _heightTextBox);
        return false;
    }

    private string ValidateOutputFolder() {
        var outputFolder = Config.General.OutputFolder;

        if (!string.IsNullOrWhiteSpace(outputFolder)
            && !Utils.Constants.App.IsDefaultOutputFolder(outputFolder)
            && !Directory.Exists(outputFolder)) {
            Log.Warning("Custom output folder no longer exists: {Folder}", outputFolder);
            DialogHelper.Show(
                _("The output folder \"{0}\" no longer exists. The default folder will be used.", outputFolder),
                _("Output Folder Not Found"),
                MessageBoxButtons.OK, MessageBoxIcon.Warning, this);

            outputFolder = Utils.Constants.App.DefaultOutputFolder;
            Config.General.OutputFolder = outputFolder;
            Config.Save();
        }

        return outputFolder;
    }

    private async Task ConvertItemsAsync(List<int> indices) {
        if (!TryGetConversionParams(out var targetFormat, out var width, out var height, out var resizeMode)) {
            return;
        }

        var outputFolder = ValidateOutputFolder();

        _convertButton.IsEnabled = false;

        var totalCount = indices.Count;
        var converted = 0;
        var skipped = 0;
        var failed = 0;
        var wasCancelled = false;
        var convertedIndices = new List<int>();
        var progressDialog = new ProgressDialog(this, _("Converting..."), _("Preparing to convert..."));

        try {
            progressDialog.Show();

            await Task.Run(() => {
                for (var j = 0; j < totalCount; j++) {
                    if (progressDialog.IsCancelled) {
                        wasCancelled = true;
                        break;
                    }

                    var i = indices[j];
                    var item = _imageItems[i];
                    var number = j + 1;

                    progressDialog.UpdateMessage(_("Converting {0} ({1}/{2})...", item.FileName, number, totalCount));
                    progressDialog.UpdateProgress(number, totalCount);
                    OnGui(() => SetRowStatus(i, _("Converting...")));

                    if (ImageConverter.ShouldSkipConversion(item, targetFormat, width, height)) {
                        skipped++;
                        Log.Information("Skipped {FileName}: already in {Format} format", item.FileName, targetFormat);
                        OnGui(() => SetRowStatus(i, _("Skipped (same format)")));
                        continue;
                    }

                    var outputPath = ImageConverter.GenerateOutputPath(item, targetFormat, outputFolder, Config.General.SaveToSourceFolder);

                    if (File.Exists(outputPath)) {
                        var resolution = OnGui(() => ResolveFileConflict(outputPath));

                        switch (resolution) {
                            case ConflictResolution.Overwrite:
                                break;
                            case ConflictResolution.Rename:
                                outputPath = ImageConverter.GetConflictRenamePath(outputPath);
                                break;
                            case ConflictResolution.Skip:
                                skipped++;
                                OnGui(() => SetRowStatus(i, _("Skipped")));
                                continue;
                        }
                    }

                    try {
                        var dir = Path.GetDirectoryName(outputPath);
                        if (dir != null && !Directory.Exists(dir)) {
                            Directory.CreateDirectory(dir);
                        }

                        ImageConverter.Convert(item, targetFormat, outputPath, width, height, resizeMode);
                        converted++;
                        convertedIndices.Add(i);
                    } catch (Exception ex) {
                        failed++;
                        Log.Error("Failed to convert {FileName}: {Error}", item.FileName, ex.Message);
                        OnGui(() => {
                            SetRowStatus(i, _("Failed"));
                            DialogHelper.Show(_("Failed to convert {0}:\n{1}", item.FileName, ex.Message), _("Conversion Error"), MessageBoxButtons.OK, MessageBoxIcon.Error, this);
                        });
                    }
                }
            });
        } finally {
            progressDialog.Finish();
        }

        // Remove successfully converted items from queue (in reverse order to preserve indices),
        // with nothing selected, so no row the list is about to lose is selected.
        ClearListSelection();
        foreach (var index in convertedIndices.OrderByDescending(i => i)) {
            _imageItems.RemoveAt(index);
            _imageListView.DeleteItem(index);
        }

        ClearPreview();
        _convertButton.IsEnabled = true;

        var total = converted + skipped + failed;
        var summary = _n("Processed {0} image.", "Processed {0} images.", total, total);
        var parts = new List<string>();
        if (converted > 0) {
            parts.Add(_("{0} converted", converted));
        }

        if (skipped > 0) {
            parts.Add(_("{0} skipped", skipped));
        }

        if (failed > 0) {
            parts.Add(_("{0} failed", failed));
        }

        if (parts.Count > 0) {
            summary += " " + string.Join(_(", "), parts);
        }

        if (wasCancelled) {
            summary += " " + _("Cancelled.");
        }

        SetStatus(summary);
        UpdateMenuState();
        UpdatePlaceholderState();
        DialogHelper.Show(summary, _("Conversion Complete"), MessageBoxButtons.OK, MessageBoxIcon.Information, this);
    }

    private async void ConvertButton_Click(object? sender, CommandEventArgs e) {
        if (_imageItems.Count == 0) {
            Log.Debug("ConvertButton_Click: Attempted to convert with empty queue");
            DialogHelper.Show(_("No images to convert. Add some images first."), _("Nothing to convert"), MessageBoxButtons.OK, MessageBoxIcon.Information, this);
            return;
        }

        var allIndices = Enumerable.Range(0, _imageItems.Count).ToList();
        await ConvertItemsAsync(allIndices);
    }

    private async void ConvertSelectedMenuItem_Click(object? sender, CommandEventArgs e) {
        if (_imageItems.Count == 0 || _imageListView.SelectedItemCount == 0) {
            return;
        }

        await ConvertItemsAsync(SelectedRows());
    }

    /// <summary>Where the converted file goes, or null when the user skips it because one is there.</summary>
    private string? ResolveOutputPath(ImageItem item, string format) {
        var outputPath = ImageConverter.GenerateOutputPath(item, format, ValidateOutputFolder(), Config.General.SaveToSourceFolder);

        if (!File.Exists(outputPath)) {
            return outputPath;
        }

        return ResolveFileConflict(outputPath) switch {
            ConflictResolution.Overwrite => outputPath,
            ConflictResolution.Rename => ImageConverter.GetConflictRenamePath(outputPath),
            _ => null,
        };
    }

    /// <summary>Takes a converted image out of the queue, which leaves nothing selected.</summary>
    private void RemoveConverted(int index) {
        ClearListSelection();
        _imageItems.RemoveAt(index);
        _imageListView.DeleteItem(index);
        ClearPreview();
    }

    /// <remarks>
    /// One image in, one .ico out, so this works on the focused row even when several are
    /// selected - taking the topmost of a multiple selection would act on an image the user is
    /// not looking at.
    /// </remarks>
    private async void CreateMultiSizeIcoMenuItem_Click(object? sender, CommandEventArgs e) {
        if (_imageItems.Count == 0 || _imageListView.SelectedItemCount == 0) {
            return;
        }

        uint[] sizes;
        using (var presetDialog = new IcoPresetDialog(this)) {
            if (presetDialog.ShowModal() != StandardId.Ok) {
                return;
            }

            sizes = presetDialog.SelectedSizes;
        }

        var index = FocusedOrFirstSelectedIndex();
        var item = _imageItems[index];
        if (ResolveOutputPath(item, "ICO") is not { } outputPath) {
            return;
        }

        _convertButton.IsEnabled = false;
        var progressDialog = new ProgressDialog(this, _("Converting..."), _("Creating multi-size ICO..."));

        try {
            progressDialog.Show();
            SetRowStatus(index, _("Converting..."));

            await Task.Run(() => {
                var dir = Path.GetDirectoryName(outputPath);
                if (dir != null && !Directory.Exists(dir)) {
                    Directory.CreateDirectory(dir);
                }

                ImageConverter.CreateMultiSizeIco(item, outputPath, sizes);
            }).WaitAsync(progressDialog.CancellationToken);

            progressDialog.Finish();
            RemoveConverted(index);
            SetStatus(_("Multi-size ICO created: {0}", Path.GetFileName(outputPath)));
            UpdateMenuState();
            UpdatePlaceholderState();
            DialogHelper.Show(_("Multi-size ICO created successfully:\n{0}", outputPath), _("ICO Created"), MessageBoxButtons.OK, MessageBoxIcon.Information, this);
            return;
        } catch (OperationCanceledException) {
            SetRowStatus(index, "");
            SetStatus(_("Ready"));
        } catch (Exception ex) {
            Log.Error("Failed to create multi-size ICO for {FileName}: {Error}", item.FileName, ex.Message);
            SetRowStatus(index, _("Failed"));
            progressDialog.Finish();
            DialogHelper.Show(_("Failed to create multi-size ICO:\n{0}", ex.Message), _("Error"), MessageBoxButtons.OK, MessageBoxIcon.Error, this);
        } finally {
            progressDialog.Finish();
            _convertButton.IsEnabled = true;
        }

        UpdateMenuState();
        UpdatePlaceholderState();
    }

    private async void FitToFileSizeMenuItem_Click(object? sender, CommandEventArgs e) {
        if (_imageItems.Count == 0 || _imageListView.SelectedItemCount == 0) {
            return;
        }

        long maxBytes;
        int? maxWidth;
        using (var fitDialog = new FitToSizeDialog(this)) {
            if (fitDialog.ShowModal() != StandardId.Ok) {
                return;
            }

            maxBytes = fitDialog.MaxBytes;
            maxWidth = fitDialog.WidthLimit;
        }

        var index = FocusedOrFirstSelectedIndex();
        var item = _imageItems[index];
        var formats = ImageConverter.GetSizeFitFormats(ImageConverter.GetEnabledFormats(Config.General.GetEnabledFormatKeys()));

        // ICO and GIF are never fit-to-size candidates, so a queue targeting only those has nothing to try.
        if (formats.Count == 0) {
            DialogHelper.Show(
                _("ICO and GIF can't be fitted to a file size, and no other format is enabled.\nPlease enable at least one more target format in Settings."),
                _("No fit found"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information, this);
            return;
        }

        // Step 1: search for proposals. This runs many trial encodes, so it goes on a background
        // thread behind a cancellable progress dialog.
        IReadOnlyList<SizeFitProposal> proposals;
        var searchDialog = new ProgressDialog(this, _("Fitting..."), _("Looking for the best fit..."));

        try {
            searchDialog.Show();
            var token = searchDialog.CancellationToken;

            // The search reports each format as it starts, which turns the pulsing bar into a real
            // one and tells the user which format is holding things up (AVIF is much slower than
            // the rest).
            var examined = 0;
            var searchProgress = new Progress<string>(format => {
                examined++;
                searchDialog.UpdateMessage(_("Checking {0} ({1}/{2})...", format, examined, formats.Count));
                searchDialog.UpdateProgress(examined, formats.Count);
            });

            proposals = await Task.Run(() => ImageConverter.FindSizeFitProposals(item, formats, maxBytes, maxWidth, searchProgress, token)).WaitAsync(token);
        } catch (OperationCanceledException) {
            SetStatus(_("Ready"));
            return;
        } catch (Exception ex) {
            Log.Error("Failed to compute size-fit proposals for {FileName}: {Error}", item.FileName, ex.Message);
            searchDialog.Finish();
            DialogHelper.Show(_("Failed to analyze the image:\n{0}", ex.Message), _("Error"), MessageBoxButtons.OK, MessageBoxIcon.Error, this);
            return;
        } finally {
            searchDialog.Finish();
        }

        if (proposals.Count == 0) {
            DialogHelper.Show(
                _("None of the enabled formats can bring this image under {0} KB.\nTry a larger size, a smaller width, or enabling more formats in Settings.", maxBytes / 1024),
                _("No fit found"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information, this);
            return;
        }

        // Step 2: let the user pick one of the proposals.
        SizeFitProposal proposal;

        using (var resultsDialog = new FitToSizeResultsDialog(this, proposals)) {
            if (resultsDialog.ShowModal() != StandardId.Ok || resultsDialog.SelectedProposal is null) {
                return;
            }

            proposal = resultsDialog.SelectedProposal;
        }

        // Step 3: write the chosen proposal through the standard output-path + conflict handling.
        if (ResolveOutputPath(item, proposal.Format) is not { } outputPath) {
            return;
        }

        _convertButton.IsEnabled = false;
        var progressDialog = new ProgressDialog(this, _("Converting..."), _("Converting..."));

        try {
            progressDialog.Show();
            SetRowStatus(index, _("Converting..."));

            await Task.Run(() => {
                var dir = Path.GetDirectoryName(outputPath);
                if (dir != null && !Directory.Exists(dir)) {
                    Directory.CreateDirectory(dir);
                }

                ImageConverter.ConvertToProposal(item, proposal, outputPath);
            }).WaitAsync(progressDialog.CancellationToken);

            progressDialog.Finish();
            RemoveConverted(index);
            SetStatus(_("Converted: {0}", Path.GetFileName(outputPath)));
            UpdateMenuState();
            UpdatePlaceholderState();
            DialogHelper.Show(_("Image converted successfully:\n{0}", outputPath), _("Conversion Complete"), MessageBoxButtons.OK, MessageBoxIcon.Information, this);
            return;
        } catch (OperationCanceledException) {
            SetRowStatus(index, "");
            SetStatus(_("Ready"));
        } catch (Exception ex) {
            Log.Error("Failed to fit {FileName} to size: {Error}", item.FileName, ex.Message);
            SetRowStatus(index, _("Failed"));
            progressDialog.Finish();
            DialogHelper.Show(_("Failed to convert {0}:\n{1}", item.FileName, ex.Message), _("Conversion Error"), MessageBoxButtons.OK, MessageBoxIcon.Error, this);
        } finally {
            progressDialog.Finish();
            _convertButton.IsEnabled = true;
        }

        UpdateMenuState();
        UpdatePlaceholderState();
    }

    private void DonateMenuItem_Click(object? sender, CommandEventArgs e) {
        Process.Start(new ProcessStartInfo {
            FileName = "https://oire.org/donate",
            UseShellExecute = true,
        });
    }

    // --- Help menu handlers ---

    private void UserManualMenuItem_Click(object? sender, CommandEventArgs e) {
        var culture = Localization.GetCurrentCulture();
        var helpFolder = Utils.Constants.App.HelpFolder;
        var manualPath = Path.Combine(helpFolder, culture.Name, "manual.html");

        if (!File.Exists(manualPath)) {
            manualPath = Path.Combine(helpFolder, culture.TwoLetterISOLanguageName, "manual.html");
        }

        if (!File.Exists(manualPath)) {
            manualPath = Path.Combine(helpFolder, "en", "manual.html");
        }

        if (!File.Exists(manualPath)) {
            Log.Warning("User manual file not found at {Path}", manualPath);
            DialogHelper.Show(_("The user manual file could not be found."), _("User Manual"), MessageBoxButtons.OK, MessageBoxIcon.Warning, this);
            return;
        }

        Process.Start(new ProcessStartInfo {
            FileName = manualPath,
            UseShellExecute = true,
        });
    }

    private async void CheckForUpdatesMenuItem_Click(object? sender, CommandEventArgs e) {
        if (_updateService == null) {
            DialogHelper.Show(
                _("Unable to check for updates. Please try again later."),
                _("Software Update"),
                MessageBoxButtons.OK, MessageBoxIcon.Warning, this);
            return;
        }

        await _updateService.CheckForUpdatesAsync(announceNoUpdate: true);
    }

    // --- Controls and list handlers ---

    private void SetResizeControlsEnabled(bool enabled) {
        _resizeModeGroup.StaticBox!.IsEnabled = enabled;
        _widthLabel.IsEnabled = enabled;
        _widthTextBox.IsEnabled = enabled;
        _heightLabel.IsEnabled = enabled;
        _heightTextBox.IsEnabled = enabled;
    }

    private void ResizeCheckBox_CheckedChanged(object? sender, CommandEventArgs e) {
        var enabled = _resizeCheckBox.IsChecked;
        SetResizeControlsEnabled(enabled);

        // ApplyPreset writes the sizes itself and updates the preview once it's done.
        if (_isApplyingPreset) {
            return;
        }

        _resizeFields.ResizeSettingsChanged();

        if (enabled) {
            PopulateResizeFieldsFromSelection();
        }

        UpdatePreview();
    }

    private void PopulateResizeFieldsFromSelection() {
        if (_selectedItem == null) {
            return;
        }

        _isAutoFilling = true;
        try {
            _widthTextBox.Value = Math.Min(_selectedItem.Width, ResizeValidator.MaxDimension).ToString();
            _heightTextBox.Value = Math.Min(_selectedItem.Height, ResizeValidator.MaxDimension).ToString();
            _resizeFields.AutoFilled(DimensionBox.Both);
        } finally {
            _isAutoFilling = false;
        }
    }

    private void ResizeModeRadioButton_CheckedChanged(object? sender, CommandEventArgs e) {
        if (_isApplyingPreset) {
            return;
        }

        _resizeFields.ResizeSettingsChanged();

        if (!_cropRadioButton.IsChecked) {
            AutoFillFromWidth();
        }

        UpdatePreview();
    }

    private void WidthTextBox_TextChanged(object? sender, CommandEventArgs e) {
        if (_isApplyingPreset || _isAutoFilling) {
            return;
        }

        _resizeFields.UserEdited(DimensionBox.Width);

        if (!_cropRadioButton.IsChecked && _resizeCheckBox.IsChecked) {
            AutoFillFromWidth();
        }

        SchedulePreviewUpdate();
    }

    private void HeightTextBox_TextChanged(object? sender, CommandEventArgs e) {
        if (_isApplyingPreset || _isAutoFilling) {
            return;
        }

        _resizeFields.UserEdited(DimensionBox.Height);

        if (!_cropRadioButton.IsChecked && _resizeCheckBox.IsChecked) {
            AutoFillFromHeight();
        }

        SchedulePreviewUpdate();
    }

    private void AutoFillFromWidth() {
        if (_selectedItem == null || _selectedItem.Width <= 0) {
            return;
        }

        if (!int.TryParse(_widthTextBox.Value, out var w) || w < 1) {
            return;
        }

        var newHeight = ResizeValidator.ScaleDimension(w, _selectedItem.Width, _selectedItem.Height);
        _isAutoFilling = true;
        try {
            _heightTextBox.Value = newHeight.ToString();
            _resizeFields.AutoFilled(DimensionBox.Height);
        } finally {
            _isAutoFilling = false;
        }
    }

    private void AutoFillFromHeight() {
        if (_selectedItem == null || _selectedItem.Height <= 0) {
            return;
        }

        if (!int.TryParse(_heightTextBox.Value, out var h) || h < 1) {
            return;
        }

        var newWidth = ResizeValidator.ScaleDimension(h, _selectedItem.Height, _selectedItem.Width);
        _isAutoFilling = true;
        try {
            _widthTextBox.Value = newWidth.ToString();
            _resizeFields.AutoFilled(DimensionBox.Width);
        } finally {
            _isAutoFilling = false;
        }
    }

    /// <summary>
    /// Shows <paramref name="text"/> in the status bar as it is. With <paramref name="announce"/>,
    /// screen readers also speak it, for an action whose only feedback is the status bar: the
    /// status bar's text changing raises no event they follow.
    /// </summary>
    private void SetStatus(string text, bool announce = false) {
        SetStatusText(text);

        if (announce) {
            _liveRegion.Announce(text);
        }
    }

    /// <summary>
    /// Fills in the format and resize controls from <paramref name="preset"/> without converting.
    /// The preset's sizes are pinned, so selecting another image doesn't replace them.
    /// </summary>
    private void ApplyPreset(ConversionPreset preset) {
        // Unticking Resize disables the size controls, and disabling the focused one would send
        // focus on to an unrelated control. Move it to Resize first, which says why they went.
        var focus = Window.FindFocus();
        if (!preset.Resizes && (focus == _keepProportionsRadioButton || focus == _cropRadioButton || focus == _widthTextBox || focus == _heightTextBox)) {
            _resizeCheckBox.SetFocus();
        }

        _isApplyingPreset = true;
        try {
            if (_formatComboBox.FindString(preset.Format, caseSensitive: true) < 0) {
                _sessionFormats.Add(preset.Format);
                PopulateFormatComboBox();
            }

            _formatComboBox.Selection = _formatComboBox.FindString(preset.Format, caseSensitive: true);
            _resizeCheckBox.IsChecked = preset.Resizes;
            SetResizeControlsEnabled(preset.Resizes);
            if (preset.ResizeMode == ResizeMode.Crop) {
                _cropRadioButton.IsChecked = true;
            } else {
                _keepProportionsRadioButton.IsChecked = true;
            }

            _widthTextBox.Value = preset.Width?.ToString() ?? "";
            _heightTextBox.Value = preset.Height?.ToString() ?? "";
        } finally {
            _isApplyingPreset = false;
        }

        _resizeFields.PresetApplied(preset.Resizes);
        UpdatePreview();
        SetStatus(_("Preset applied: {0}", preset.Name), announce: true);
    }

    /// <summary>
    /// Opens the preset editor pre-filled from the current format and resize controls, and saves
    /// the new preset. The menu is rebuilt only after the dialog has closed.
    /// </summary>
    private void AddPreset() {
        var initial = PresetCapturer.Capture(
            SelectedFormat ?? "",
            _resizeCheckBox.IsChecked,
            _cropRadioButton.IsChecked ? ResizeMode.Crop : ResizeMode.KeepProportions,
            _widthTextBox.Value,
            _heightTextBox.Value,
            _resizeFields.AutoFilledBox);

        ConversionPreset? added;
        using (var dialog = new PresetDialog(this, initial, Config.Presets.Select(preset => preset.Name), isEdit: false)) {
            if (dialog.ShowModal() != StandardId.Ok) {
                return;
            }

            added = dialog.Result;
        }

        if (added is null) {
            return;
        }

        Config.Presets.Add(added);
        Config.Save();
        Log.Information("MainWindow: Added preset {Name}", added.Name);
        RebuildMenuLater();
    }

    /// <summary>Opens Manage Presets, and rebuilds the menu once it has closed if anything changed.</summary>
    private void ManagePresets() {
        bool changed;
        using (var dialog = new ManagePresetsDialog(this)) {
            dialog.Run();
            changed = dialog.Changed;
        }

        if (changed) {
            RebuildMenuLater();
        }
    }

    /// <summary>
    /// Makes the menu bar again once the menu command that asked for it has returned, since a
    /// command shouldn't replace the menu it came from while it runs.
    /// </summary>
    private void RebuildMenuLater() => WxKit.Application.Post(() => {
        if (!IsDisposed) {
            MenuBar = BuildMenuBar();
            UpdateMenuState();
        }
    });

    private void SchedulePreviewUpdate() {
        _previewDebounceTimer.Stop();
        _previewDebounceTimer.Start(TimeSpan.FromMilliseconds(300), oneShot: true);
    }

    private void ClearPreview() => _previewBitmap.Bitmap = null;

    private void UpdatePreview() {
        if (_selectedItem == null) {
            return;
        }

        int? resizeWidth = null, resizeHeight = null;
        var resizeMode = ResizeMode.KeepProportions;

        if (_resizeCheckBox.IsChecked) {
            resizeMode = _cropRadioButton.IsChecked ? ResizeMode.Crop : ResizeMode.KeepProportions;

            if (int.TryParse(_widthTextBox.Value, out var w) && w >= 1) {
                resizeWidth = w;
            }

            if (int.TryParse(_heightTextBox.Value, out var h) && h >= 1) {
                resizeHeight = h;
            }
        }

        try {
            var area = _previewBitmap.ClientSize;
            var preview = ImageConverter.GeneratePreview(
                _selectedItem, Math.Max(area.Width, 1), Math.Max(area.Height, 1),
                resizeWidth, resizeHeight, resizeMode);
            using var image = Image.FromStream(new MemoryStream(preview), BitmapType.Bmp);
            if (image is null) {
                ClearPreview();
                return;
            }

            _previewBitmap.Bitmap = new Bitmap(image);
        } catch (Exception ex) {
            Log.Warning("Failed to generate preview for {FileName}: {Error}", _selectedItem.FileName, ex.Message);
            ClearPreview();
        }
    }

    private void ImageListView_SelectedIndexChanged() {
        UpdateMenuState();
        if (_selectionUpdatePending) {
            return;
        }

        _selectionUpdatePending = true;
        WxKit.Application.Post(() => {
            _selectionUpdatePending = false;
            if (!IsDisposed) {
                OnSelectionChanged();
            }
        });
    }

    private void OnSelectionChanged() {
        UpdateMenuState();

        // Treat placeholder selection (or any selection when _imageItems is empty)
        // as "no real selection" — clear preview state but leave the placeholder
        // focused so screen readers can announce it.
        if (_imageListView.SelectedItemCount == 0 || _imageItems.Count == 0) {
            _selectedItem = null;
            ClearPreview();
            return;
        }

        // The focused row when it is part of the selection, otherwise the first selected one.
        // Extending a selection moves the focus, and previewing where the user actually is
        // beats previewing where they started.
        var item = _imageItems[FocusedOrFirstSelectedIndex()];
        _selectedItem = item;

        var focus = Window.FindFocus();
        if (_resizeCheckBox.IsChecked && !_resizeFields.SizesPinned && focus != _widthTextBox && focus != _heightTextBox) {
            PopulateResizeFieldsFromSelection();
        }

        UpdatePreview();
    }

    private async void ImageListView_DragDrop(object? sender, DropFilesEventArgs e) {
        await AddFilesAsync(e.Files);
    }

    private void MainWindow_KeyDown(object? sender, KeyEventArgs e) {
        var inTextBox = Window.FindFocus() is TextCtrl;
        if (e.KeyCode == KeyCode.Escape && !e.HasAnyModifiers) {
            Close();
        } else if (e.KeyCode == (KeyCode)'V' && e.Modifiers == KeyModifiers.Control && !inTextBox) {
            HandlePaste();
        } else {
            e.Skip();
        }
    }

    private void MainWindow_FormClosing(object? sender, CloseEventArgs e) {
        // An update asks before its installer starts, and then closes without a veto.
        if (e.CanVeto && !ConfirmExit()) {
            e.Veto();
            return;
        }

        _previewDebounceTimer.Dispose();
        _updateService?.Dispose();
        e.Skip();
    }

    /// <summary>
    /// Whether SIC! may close: asks when images are in the queue, unless Settings say not to.
    /// </summary>
    private bool ConfirmExit() =>
        _imageItems.Count == 0
        || !Config.General.ConfirmExitWithQueue
        || DialogHelper.Show(
            _("There are images in the queue. Are you sure you want to exit?"),
            _("Confirm Exit"),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question, this) == DialogResult.Yes;

    private void MainWindow_Activated(object? sender, ActivateEventArgs e) {
        e.Skip();
        // After the activation, so a prompt doesn't open while the window is still being raised.
        if (e.IsActive && _clipboardWatchArmed) {
            WxKit.Application.Post(() => {
                if (!IsDisposed) {
                    CheckClipboardForImport();
                }
            });
        }
    }

    /// <summary>
    /// Offers to import usable clipboard content (raw image, image files, or an image link)
    /// when the setting is on. A cheap sequence-number gate skips work when nothing changed; a
    /// content-signature gate skips re-prompting when the user re-copied the same content. On
    /// "Yes" it reuses the normal paste path so behavior matches an explicit Ctrl+V.
    /// </summary>
    private void CheckClipboardForImport() {
        if (!Config.General.DetectClipboardData || _clipboardPromptOpen) {
            return;
        }

        // Cheap first gate: the sequence number changes on every clipboard write, so an
        // unchanged number means nothing has happened since we last looked.
        var sequence = ClipboardSequence();
        if (sequence == _lastClipboardSequence) {
            return;
        }

        _lastClipboardSequence = sequence;

        var import = DescribeClipboardImport();
        if (import is null) {
            return;
        }

        // Content gate: re-copying the same image/files/link bumps the sequence number but
        // yields an identical signature, so we don't pester the user about it again.
        if (import.Signature == _lastClipboardSignature) {
            return;
        }

        _lastClipboardSignature = import.Signature;

        _clipboardPromptOpen = true;
        try {
            var answer = DialogHelper.Show(
                import.Prompt, _("Clipboard Content Detected"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, this);

            if (answer == DialogResult.Yes) {
                HandlePaste();
            }
        } finally {
            _clipboardPromptOpen = false;
        }
    }

    private static uint ClipboardSequence() => OperatingSystem.IsWindows() ? GetClipboardSequenceNumber() : 0;

    /// <summary>
    /// The clipboard's image as the bytes of a PNG file, which Magick.NET reads, or null when it
    /// has none.
    /// </summary>
    private static byte[]? ClipboardImageAsPng() {
        using var bitmap = WxKit.Clipboard.GetBitmap();
        using var image = bitmap?.ConvertToImage();
        if (image is null) {
            return null;
        }

        using var png = new MemoryStream();
        return image.SaveFile(png, BitmapType.Png) ? png.ToArray() : null;
    }

    private static List<string> ClipboardImageFiles() => (WxKit.Clipboard.GetFiles() ?? [])
        .Where(f => ClipboardImageExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
        .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
        .ToList();

    /// <summary>
    /// Describes importable clipboard content as a localized prompt plus a content signature
    /// (used to dedupe re-copies), or <c>null</c> when the clipboard holds nothing SIC! can add.
    /// Mirrors the source priority of <see cref="HandlePaste"/> (files, then raw image, then a
    /// link), but only offers links whose path looks like an image — passive detection should
    /// not pop up for every random URL on the clipboard.
    /// </summary>
    private static ClipboardImport? DescribeClipboardImport() {
        if (WxKit.Clipboard.HasFiles) {
            var imageFiles = ClipboardImageFiles();

            if (imageFiles.Count > 0) {
                var prompt = _n(
                    "The clipboard contains an image file. Add it to the queue?",
                    "The clipboard contains {0} image files. Add them to the queue?",
                    imageFiles.Count, imageFiles.Count);
                return new ClipboardImport(prompt, "files:" + string.Join("|", imageFiles));
            }
        } else if (WxKit.Clipboard.HasBitmap) {
            if (ClipboardImageAsPng() is not { } png) {
                return null;
            }

            var signature = "image:" + Convert.ToHexString(SHA256.HashData(png));
            return new ClipboardImport(_("The clipboard contains an image. Add it to the queue?"), signature);
        } else if (WxKit.Clipboard.HasText) {
            if (UrlHelper.IsValidHttpUrl(WxKit.Clipboard.GetText() ?? "", out var url)
                && ClipboardImageExtensions.Contains(
                    Path.GetExtension(new Uri(url).AbsolutePath), StringComparer.OrdinalIgnoreCase)) {
                return new ClipboardImport(
                    _("The clipboard contains a link:\n{0}\n\nDownload the image and add it to the queue?", url),
                    "url:" + url);
            }
        }

        return null;
    }

    /// <summary>A pending clipboard import: the localized prompt to show and a signature that
    /// uniquely identifies the content, so re-copying the same thing isn't offered twice.</summary>
    private sealed record ClipboardImport(string Prompt, string Signature);

    private async void HandlePaste() {
        // Record the payload we're about to consume so the auto-detect watcher doesn't
        // immediately re-offer the same content the next time the window regains focus.
        _lastClipboardSequence = ClipboardSequence();

        if (WxKit.Clipboard.HasFiles) {
            var paths = WxKit.Clipboard.GetFiles() ?? [];
            if (paths.Count > 0) {
                await AddFilesAsync(paths);
            }
        } else if (WxKit.Clipboard.HasBitmap) {
            if (ClipboardImageAsPng() is not { } data) {
                return;
            }

            try {
                _clipboardImageCount++;
                var suffix = _clipboardImageCount > 1 ? $"_{_clipboardImageCount}" : "";
                var item = ImageConverter.LoadFromBytes(data, $"clipboard_image{suffix}.png");
                AddImageItem(item);
                UpdateMenuState();
                UpdatePlaceholderState();
                SetStatus(_("Added image from clipboard"));
            } catch (Exception ex) {
                Log.Error("Failed to load clipboard image: {Error}", ex.Message);
                DialogHelper.Show(_("Failed to load clipboard image:\n{0}", ex.Message), _("Error"), MessageBoxButtons.OK, MessageBoxIcon.Error, this);
            }
        } else if (WxKit.Clipboard.HasText) {
            var text = (WxKit.Clipboard.GetText() ?? "").Trim();
            if (text.Length == 0) {
                return;
            }

            // The only thing SIC! can do with pasted text is treat it as an image link, so an
            // invalid one is an error worth surfacing — not a silent no-op. Same validation the
            // "Add by link" dialog uses.
            if (UrlHelper.IsValidHttpUrl(text, out var url)) {
                await PasteFromUrlAsync(url);
            } else {
                Log.Debug("Paste: clipboard text is not a valid http/https link");
                DialogHelper.Show(
                    _("The pasted text is not a valid link.\nLinks must start with http:// or https://."),
                    _("Invalid link"),
                    MessageBoxButtons.OK, MessageBoxIcon.Warning, this);
            }
        }
    }

    private async Task PasteFromUrlAsync(string url) {
        var progressDialog = new ProgressDialog(this, _("Downloading..."), _("Downloading image..."));

        try {
            progressDialog.Show();

            var progress = new Progress<(long BytesRead, long? TotalBytes)>(p => {
                if (p.TotalBytes.HasValue && p.TotalBytes.Value > 0) {
                    var current = (int)(p.BytesRead * 100 / p.TotalBytes.Value);
                    progressDialog.UpdateProgress(current, 100);
                    progressDialog.UpdateMessage(_("Downloading image... {0}%", current));
                } else {
                    progressDialog.UpdateMessage(_("Downloading image... ({0} KB)", p.BytesRead / 1024));
                }
            });

            var item = await ImageConverter.LoadFromUrl(url, progressDialog.CancellationToken, progress);
            progressDialog.Finish();

            AddImageItem(item);
            UpdateMenuState();
            UpdatePlaceholderState();
            SetStatus(_("Added {0} from URL", item.FileName));
        } catch (OperationCanceledException) {
            SetStatus(_("Ready"));
        } catch (UnsupportedImageException) {
            Log.Information("URL did not point to a supported image: {Url}", url);
            progressDialog.Finish();
            DialogHelper.Show(
                _("The link does not point to a supported image."),
                _("Error"),
                MessageBoxButtons.OK, MessageBoxIcon.Warning, this);
            SetStatus(_("Ready"));
        } catch (Exception ex) {
            Log.Error("Failed to load image from URL {Url}: {Error}", url, ex.Message);
            progressDialog.Finish();
            DialogHelper.Show(_("Failed to load image from URL:\n{0}", ex.Message), _("Error"), MessageBoxButtons.OK, MessageBoxIcon.Error, this);
            SetStatus(_("Ready"));
        } finally {
            progressDialog.Finish();
        }
    }

    // --- Shared helpers ---

    private async Task AddFilesAsync(IReadOnlyList<string> paths, string? basePath = null) {
        if (_isLoadingFiles) {
            return;
        }

        if (paths.Count == 1) {
            AddImageFromFile(paths[0], basePath);
            UpdateMenuState();
            UpdatePlaceholderState();
            return;
        }

        _isLoadingFiles = true;

        try {
            // Pre-scan for cloud placeholders (fast — attribute checks only)
            var localPaths = new List<string>();
            var cloudPaths = new List<string>();

            foreach (var path in paths) {
                if (FileHelper.IsCloudPlaceholder(path)) {
                    cloudPaths.Add(path);
                } else {
                    localPaths.Add(path);
                }
            }

            var skippedPlaceholders = 0;

            if (cloudPaths.Count > 0) {
                var answer = DialogHelper.Show(
                    _n(
                        "{0} file is stored in the cloud and needs to be downloaded first.\nDownload it?",
                        "{0} files are stored in the cloud and need to be downloaded first.\nDownload them?",
                        cloudPaths.Count, cloudPaths.Count),
                    _("Cloud Files"),
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question, this);

                if (answer == DialogResult.Yes) {
                    localPaths.AddRange(cloudPaths);
                } else {
                    skippedPlaceholders = cloudPaths.Count;
                }
            }

            if (localPaths.Count == 0) {
                if (skippedPlaceholders > 0) {
                    ShowBatchAddSummary(new BatchAddResult([], [], skippedPlaceholders));
                }

                return;
            }

            var pathsToLoad = localPaths;
            var totalCount = pathsToLoad.Count;
            var progressDialog = new ProgressDialog(this, _("Loading..."), _("Loading images ({0}/{1})...", 0, totalCount));

            try {
                progressDialog.Show();

                var result = await Task.Run(() => {
                    var items = new List<ImageItem>();
                    var errors = new List<string>();
                    var lastUpdateTick = Environment.TickCount64;

                    for (var i = 0; i < totalCount; i++) {
                        if (progressDialog.IsCancelled) {
                            break;
                        }

                        var path = pathsToLoad[i];
                        var fileName = Path.GetFileName(path);

                        var now = Environment.TickCount64;
                        if (i == 0 || i == totalCount - 1 || now - lastUpdateTick >= 250) {
                            lastUpdateTick = now;
                            var current = i + 1;
                            progressDialog.UpdateMessage(_("Loading images ({0}/{1})...", current, totalCount));
                            progressDialog.UpdateProgress(current, totalCount);
                        }

                        try {
                            var item = ImageConverter.LoadFromFile(path);
                            item.BasePath = basePath;
                            items.Add(item);
                        } catch (Exception ex) {
                            Log.Error("Failed to load image {Path}: {Error}", path, ex.Message);
                            errors.Add($"{fileName}: {ex.Message}");
                        }
                    }

                    return new BatchAddResult(items, errors, skippedPlaceholders);
                });

                progressDialog.Finish();

                // Batch-add to the list without per-item overhead: selecting every row as it is
                // added would decode each one for the preview, which freezes the UI on a large batch.
                HidePlaceholder();
                foreach (var item in result.Items) {
                    _imageItems.Add(item);
                    AddRow(item);
                }

                if (result.Items.Count > 0) {
                    AutoSizeListColumns();
                    SelectRow(_imageListView.ItemCount - 1);
                }

                SetStatus(_n("1 image in queue", "{0} images in queue", _imageItems.Count, _imageItems.Count));
                UpdateMenuState();
                UpdatePlaceholderState();
                _imageListView.SetFocus();

                if (result.Errors.Count > 0 || result.SkippedPlaceholders > 0) {
                    ShowBatchAddSummary(result);
                }
            } finally {
                progressDialog.Finish();
            }
        } finally {
            _isLoadingFiles = false;
        }
    }

    private void ShowBatchAddSummary(BatchAddResult result) {
        var parts = new List<string>();

        if (result.Items.Count > 0) {
            parts.Add(_n("{0} image loaded", "{0} images loaded", result.Items.Count, result.Items.Count));
        }

        if (result.SkippedPlaceholders > 0) {
            parts.Add(_n("{0} cloud-only file skipped", "{0} cloud-only files skipped", result.SkippedPlaceholders, result.SkippedPlaceholders));
        }

        if (result.Errors.Count > 0) {
            parts.Add(_n("{0} file failed to load", "{0} files failed to load", result.Errors.Count, result.Errors.Count));
        }

        var summary = string.Join("\n", parts);

        if (result.Errors.Count > 0) {
            summary += "\n\n" + _("Errors:") + "\n";
            var errorLines = result.Errors.Take(20).ToList();
            summary += string.Join("\n", errorLines);

            if (result.Errors.Count > 20) {
                summary += "\n" + _("...and {0} more", result.Errors.Count - 20);
            }
        }

        var icon = result.Errors.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information;
        DialogHelper.Show(summary, _("Add Images"), MessageBoxButtons.OK, icon, this);
    }

    private void AddImageFromFile(string path, string? basePath = null) {
        try {
            var item = ImageConverter.LoadFromFile(path);
            item.BasePath = basePath;
            AddImageItem(item);
        } catch (Exception ex) {
            Log.Error("Failed to load image {Path}: {Error}", path, ex.Message);
            DialogHelper.Show(_("Failed to load image:\n{0}\n{1}", path, ex.Message), _("Error"), MessageBoxButtons.OK, MessageBoxIcon.Error, this);
        }
    }

    private void AddImageItem(ImageItem item) {
        HidePlaceholder();
        _imageItems.Add(item);
        AddRow(item);
        AutoSizeListColumns();
        ClearListSelection();
        SelectRow(_imageListView.ItemCount - 1);
        SetStatus(_n("1 image in queue", "{0} images in queue", _imageItems.Count, _imageItems.Count));
    }

    /// <summary>
    /// Asks what to do about a file that's already there: overwrite it, write beside it under a
    /// new name, or skip the image. Escape skips.
    /// </summary>
    private ConflictResolution ResolveFileConflict(string outputPath) {
        var fileName = Path.GetFileName(outputPath);

        using var dialog = new Dialog(this, _("File Already Exists"));
        TextDirection.Apply(dialog);
        var message = new StaticText(dialog, _("The file \"{0}\" already exists.\nWhat would you like to do?", fileName));
        var overwrite = new Button(dialog, _("Overwrite"));
        var rename = new Button(dialog, _("Rename"));
        var skip = new Button(dialog, _("Skip"));
        overwrite.Click += (_, _) => dialog.EndModal((int)ConflictResolution.Overwrite);
        rename.Click += (_, _) => dialog.EndModal((int)ConflictResolution.Rename);
        skip.Click += (_, _) => dialog.EndModal((int)ConflictResolution.Skip);
        overwrite.SetDefault();
        dialog.EscapeId = (int)ConflictResolution.Skip;

        var buttons = new BoxSizer(Orientation.Horizontal);
        buttons.Add(overwrite, SizerFlags.Default.Border(Direction.Right));
        buttons.Add(rename, SizerFlags.Default.Border(Direction.Right));
        buttons.Add(skip);
        var layout = new BoxSizer(Orientation.Vertical);
        layout.Add(message, SizerFlags.Default.Border());
        layout.Add(buttons, SizerFlags.Default.Border(Direction.Left | Direction.Right | Direction.Bottom));
        dialog.Sizer = layout;
        dialog.Fit();
        dialog.CenterOnParent();
        overwrite.SetFocus();

        var result = dialog.ShowModal();
        return Enum.IsDefined((ConflictResolution)result) ? (ConflictResolution)result : ConflictResolution.Skip;
    }

    /// <summary>
    /// Runs <paramref name="action"/> on the GUI thread and waits for it, from a background task,
    /// such as a conversion asking what to do about a file that's already there.
    /// </summary>
    private static T OnGui<T>(Func<T> action) {
        if (WxKit.Application.IsGuiThread) {
            return action();
        }

        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        WxKit.Application.Post(() => {
            try {
                done.SetResult(action());
            } catch (Exception ex) {
                done.SetException(ex);
            }
        });
        return done.Task.GetAwaiter().GetResult();
    }

    private static void OnGui(Action action) => OnGui(() => {
        action();
        return 0;
    });

    // The dialog's return codes, past the standard ids, so none is taken for a button of its own.
    private enum ConflictResolution {
        Overwrite = 7001,
        Rename = 7002,
        Skip = 7003,
    }
}
