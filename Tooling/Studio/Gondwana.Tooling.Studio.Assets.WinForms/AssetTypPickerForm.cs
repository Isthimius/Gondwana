using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Assets.WinForms;

/// <summary>Reviews per-file types and destination names, and selects a dependency policy.</summary>
internal sealed class AssetTypePickerForm : Form
{
    private readonly DataGridView _files = new()
    {
        Dock = DockStyle.Fill,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        RowHeadersVisible = false
    };

    private readonly CheckBox _dependencies = new()
    {
        Text = "Import dependencies with Add (copy referenced files recursively)",
        AutoSize = true,
        Dock = DockStyle.Bottom,
        Padding = new Padding(8)
    };

    private readonly Label _notice = new()
    {
        Dock = DockStyle.Top,
        AutoSize = true,
        Padding = new Padding(8),
        UseMnemonic = false
    };

    private readonly HashSet<AssetsFileEntry> _existing;
    private bool _moveSources;

    /// <summary>Whether the selected loose files will be moved on disk.</summary>
    public bool MoveSources => _moveSources;

    /// <summary>Only Add can copy dependencies. Move acts on explicit selections only.</summary>
    public bool ImportDependencies => !_moveSources && _dependencies.Enabled && _dependencies.Checked;

    /// <summary>Gets reviewed source files, types, and exact entry names.</summary>
    public IReadOnlyList<AssetImportSource> Sources => _files.Rows.Cast<DataGridViewRow>().Select(row =>
        new AssetImportSource(
            (string)row.Tag!,
            row.Cells[1].Value is AssetTypes type ? type : throw new InvalidDataException("Select an asset type."),
            Convert.ToString(row.Cells[2].Value) ?? string.Empty)).ToArray();

    /// <summary>Creates a mixed-type file review dialog.</summary>
    /// <param name="filePaths">Selected loose files.</param>
    /// <param name="existing">Typed entries in the current archive, including pending edits.</param>
    /// <param name="target">Fixed identity for the Replace toolbar command.</param>
    public AssetTypePickerForm(
        IEnumerable<string> filePaths,
        IEnumerable<AssetsFileEntry>? existing = null,
        AssetsFileEntry? target = null)
    {
        Icon = ToolingBranding.CreateIcon();
        _existing = existing?.ToHashSet() ?? [];
        Text = "Add or move files into the archive";
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimumSize = new Size(580, 340);
        Size = new Size(850, 430);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        _files.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Source file", ReadOnly = true });

        _files.Columns.Add(
            new DataGridViewComboBoxColumn { HeaderText = "Asset type", DataSource = Enum.GetValues<AssetTypes>() });

        _files.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Destination entry" });

        foreach (var file in filePaths)
        {
            var type = target?.AssetType ?? AssetImportPlan.InferType(file);
            var row = _files.Rows[_files.Rows.Add(file, type, target?.AssetName ?? Path.GetFileName(file))];
            row.Tag = file;

            row.Cells[2].ReadOnly = target is not null;
            row.Cells[1].ReadOnly = target is not null || type is AssetTypes.TilesheetDefinition or AssetTypes.AnimationDefinition
                or AssetTypes.SceneDefinition or AssetTypes.SpriteDefinition or AssetTypes.AudioDefinition
                or AssetTypes.VideoDefinition;
        }

        var description = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(8),
            Text = (target is null
                ? "Add keeps the loose files. Save the archive to keep your edits."
                : "Add keeps the loose file and replaces the selected entry byte for byte. Save to persist.") +
                "\nMove saves the archive, updates references in scope and removes only the selected loose files." +
                "\nReview the changes before confirming. Moves cannot be undone."
        };

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(8)
        };

        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        var move = new Button { Text = "Move…", AutoSize = true };
        var add = new Button { Text = "Add…", AutoSize = true };
        ToolbarGlyphs.SetEditingGlyph(cancel, ToolbarGlyphs.EditingCommand.Cancel);
        ToolbarGlyphs.SetEditingGlyph(move, ToolbarGlyphs.EditingCommand.Move);
        ToolbarGlyphs.SetEditingGlyph(add, ToolbarGlyphs.EditingCommand.Import);
        add.Click += (_, _) => Complete(false);
        move.Click += (_, _) => Complete(true);
        buttons.Controls.AddRange([cancel, move, add]);
        Controls.Add(_files);
        Controls.Add(_notice);
        Controls.Add(description);
        _dependencies.Enabled = target is null;
        _dependencies.Visible = target is null;
        _dependencies.CheckedChanged += (_, _) => move.Enabled = !_dependencies.Checked;
        Controls.Add(_dependencies);
        Controls.Add(buttons);
        CancelButton = cancel;
        ToolingAppearance.Apply(this);

        void WrapLabels()
        {
            var width = new Size(ClientSize.Width, 0);
            description.MaximumSize = width;
            _notice.MaximumSize = width;
        }

        ClientSizeChanged += (_, _) => WrapLabels();
        WrapLabels();
        _files.CellValueChanged += (_, _) => UpdateNotice();
        _files.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_files.IsCurrentCellDirty && _files.CurrentCell is DataGridViewComboBoxCell)
                _files.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };

        UpdateNotice();
    }

    private void UpdateNotice()
    {
        bool match = _files.Rows.Cast<DataGridViewRow>().Any(row =>
            row.Cells[1].Value is AssetTypes type && row.Cells[2].Value is string name &&
            _existing.Contains(new() { AssetType = type, AssetName = name }));

        _notice.Text = match
            ? "Replace existing entries? Review matching names and types in the next step."
            : "Review the type and destination name for each file.";

        MessageColors.SetSeverity(_notice, match ? MessageSeverity.Warning : MessageSeverity.Info);
    }

    internal void Complete(bool moveSources)
    {
        if (!_files.EndEdit())
            return;

        _moveSources = moveSources;
        DialogResult = DialogResult.OK;
    }
}
