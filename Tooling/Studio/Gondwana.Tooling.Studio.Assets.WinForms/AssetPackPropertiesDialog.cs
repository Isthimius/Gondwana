using Gondwana.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Assets.WinForms;

/// <summary>Edits a private copy. Only a successful Apply creates a document history entry.</summary>
internal sealed class AssetPackPropertiesDialog : Form
{
    private readonly TextBox _id = new();
    private readonly TextBox _version = new();
    private readonly TextBox _displayName = new();
    private readonly TextBox _author = new();
    private readonly TextBox _minimum = new();
    private readonly TextBox _description = new() { Multiline = true, ScrollBars = ScrollBars.Vertical };
    private readonly TextBox _license = new();
    private readonly ComboBox _licenseEntry = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _thumbnail = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Label _error = new() { AutoSize = true, UseMnemonic = false };
    private readonly DataGridView _dependencies = new()
    {
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        AllowUserToResizeRows = false,
        AllowUserToAddRows = true,
        AllowUserToDeleteRows = true,
        MultiSelect = false
    };

    internal AssetPackManifest Manifest { get; private set; } = null!;

    internal AssetPackPropertiesDialog(AssetsFile archive, AssetPackManifest? manifest, int dpi)
    {
        int Px(int size) => ToolbarSizing.Pixels(size, dpi);

        Text = manifest is null ? "Create asset pack" : "Asset pack properties";
        Icon = ToolingBranding.CreateIcon();
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.None;
        MinimizeBox = false;
        ShowInTaskbar = false;
        MinimumSize = new(Px(420), Px(325));
        ClientSize = new(Px(580), Px(605));
        var layout = new TableLayoutPanel
        {
            AutoScroll = true,
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 0,
            Padding = new Padding(Px(12))
        };
        layout.ColumnStyles.Add(new(SizeType.AutoSize));
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));

        void Field(string name, Control value)
        {
            var label = new Label { Text = name, Anchor = AnchorStyles.Left, AutoSize = true };
            value.AccessibleName = name;
            value.Dock = DockStyle.Fill;
            var row = layout.RowCount++;
            layout.RowStyles.Add(new(SizeType.AutoSize));
            layout.Controls.Add(label, 0, row);
            layout.Controls.Add(value, 1, row);
        }

        void FullWidth(Control control)
        {
            var row = layout.RowCount++;
            layout.RowStyles.Add(new(SizeType.AutoSize));
            layout.Controls.Add(control, 0, row);
            layout.SetColumnSpan(control, 2);
        }

        var filename = Path.GetFileNameWithoutExtension(archive.FilePath);
        _id.Text = manifest?.Id ?? (AssetPackManifest.IsValidId(filename) ? filename : "");
        _version.Text = manifest?.Version ?? "1.0.0";
        _displayName.Text = manifest?.DisplayName ?? filename;
        _minimum.Text = manifest?.MinimumEngineVersion;
        _author.Text = manifest?.Author;
        _description.Text = manifest?.Description;
        _description.MinimumSize = new(0, Px(52));
        _license.Text = manifest?.License;
        FullWidth(new Label { AutoSize = true, Text = "Use a stable ID, for example siege.fortifications. Existing asset keys stay unchanged." });
        Field("Pack ID", _id);
        Field("Version", _version);
        Field("Display name", _displayName);
        Field("Author", _author);
        Field("Description", _description);
        Field("Minimum engine", _minimum);
        Field("License", _license);
        Field("License entry", _licenseEntry);
        Field("Thumbnail", _thumbnail);
        var entries = archive.GetAllEntries();
        Choices(_licenseEntry, AssetTypes.Misc, manifest?.LicenseEntry);
        Choices(_thumbnail, AssetTypes.Image, manifest?.ThumbnailEntry);

        void Choices(ComboBox picker, AssetTypes type, string? selected)
        {
            picker.Items.Add("(None)");

            foreach (var entry in entries.Where(entry => entry.AssetType == type).OrderBy(entry => entry.AssetName))
            {
                if (type == AssetTypes.Misc && string.Equals(entry.AssetName, AssetPackManifest.EntryName, StringComparison.OrdinalIgnoreCase))
                    continue;

                var index = picker.Items.Add(entry.AssetName);

                if (string.Equals(entry.AssetName, selected, StringComparison.OrdinalIgnoreCase))
                    picker.SelectedIndex = index;
            }

            if (picker.SelectedIndex < 0)
                picker.SelectedIndex = 0;
        }

        FullWidth(new Label { AutoSize = true, Text = "Direct dependencies  ·  Select a row and press Delete to remove it." });
        _dependencies.AccessibleName = "Direct dependencies";
        _dependencies.Dock = DockStyle.Top;
        _dependencies.Height = Px(135);
        _dependencies.Columns.Add("Id", "Pack ID");
        _dependencies.Columns.Add("Version", "Exact version");
        _dependencies.Columns[0].SortMode = DataGridViewColumnSortMode.NotSortable;
        _dependencies.Columns[1].SortMode = DataGridViewColumnSortMode.NotSortable;

        if (manifest is not null)
            foreach (var dependency in manifest.Dependencies)
                _dependencies.Rows.Add(dependency.Id, dependency.Version);

        FullWidth(_dependencies);
        var bottom = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft,
            Dock = DockStyle.Bottom,
            AutoSize = true,
            Padding = new Padding(Px(8))
        };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        var apply = new Button { Text = "Apply", AutoSize = true };
        ToolbarGlyphs.SetEditingGlyph(cancel, ToolbarGlyphs.EditingCommand.Cancel);
        ToolbarGlyphs.SetEditingGlyph(apply, ToolbarGlyphs.EditingCommand.Apply);
        bottom.Controls.AddRange([cancel, apply]);
        CancelButton = cancel;
        AcceptButton = apply;
        _error.Dock = DockStyle.Bottom;
        _error.Padding = new Padding(Px(8), 0, Px(8), 0);
        _error.MaximumSize = new Size(Px(550), 0);
        Controls.AddRange([layout, _error, bottom]);
        ToolingAppearance.Apply(this);
        MessageColors.SetSeverity(_error, MessageSeverity.Error);
        apply.Click += (_, _) =>
        {
            try
            {
                Manifest = ReadFields();
                Manifest.ValidateEntries(archive);
                DialogResult = DialogResult.OK;
            }
            catch (InvalidDataException ex)
            {
                _error.Text = ex.Message;
            }
        };
    }

    internal AssetPackManifest ReadFields()
    {
        static string? Optional(TextBox field) => string.IsNullOrWhiteSpace(field.Text) ? null : field.Text;
        static string? Entry(ComboBox picker) => picker.SelectedIndex > 0 ? (string?)picker.SelectedItem : null;

        if (!_dependencies.EndEdit())
            throw new InvalidDataException("Finish editing the dependency row before applying.");

        var result = new AssetPackManifest
        {
            Id = _id.Text,
            Version = _version.Text,
            DisplayName = _displayName.Text,
            Author = Optional(_author),
            Description = Optional(_description),
            MinimumEngineVersion = Optional(_minimum),
            License = Optional(_license),
            LicenseEntry = Entry(_licenseEntry),
            ThumbnailEntry = Entry(_thumbnail)
        };

        foreach (DataGridViewRow row in _dependencies.Rows)
        {
            if (!row.IsNewRow)
                result.Dependencies.Add(new()
                {
                    Id = row.Cells[0].Value?.ToString() ?? "",
                    Version = row.Cells[1].Value?.ToString() ?? ""
                });
        }

        result.Validate();
        return result;
    }
}
