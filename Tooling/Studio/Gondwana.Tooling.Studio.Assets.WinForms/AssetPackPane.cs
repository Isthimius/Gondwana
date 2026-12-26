using Gondwana.Assets;
using Gondwana.Audio.GSND;
using Gondwana.Drawing.Animation;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.Assets.WinForms;

/// <summary>Per-document asset pack inspection and authoring in the shared GAF editor.</summary>
internal sealed class AssetPackPane : UserControl
{
    internal const string Title = "Asset Pack";
    private readonly AssetEditSession _edits;
    private AssetPackPropertiesEditor? _properties;
    internal bool Editing => _properties is not null;
    internal event EventHandler? EditingChanged;
    private readonly ToolStripButton _create;
    private readonly ToolStripButton _edit;
    private readonly ToolStripButton _remove;
    private readonly ToolStripButton _draft;
    private readonly ToolStripButton _saved;
    private readonly PictureBox _thumbnail = new()
    {
        AccessibleName = "Pack thumbnail",
        Dock = DockStyle.Top,
        SizeMode = PictureBoxSizeMode.Zoom,
        Visible = false
    };
    private readonly ValidationTextBox _summary = new() { AccessibleName = "Pack properties and contents", WordWrap = true };
    private readonly ValidationTextBox _result = new()
    {
        AccessibleName = "Pack validation",
        Dock = DockStyle.Bottom,
        Visible = false,
        WordWrap = true
    };

    internal AssetPackPane(AssetEditSession edits)
    {
        Dock = DockStyle.Fill;
        _edits = edits;
        var commands = new PaneToolStrip("GafPackToolbar");
        _create = commands.AddCommand("Create", ToolbarGlyphs.EditingCommand.Add, Edit, showText: true);
        _edit = commands.AddCommand("Properties", ToolbarGlyphs.EditingCommand.Properties, Edit, showText: true);
        _remove = commands.AddCommand("Remove manifest", ToolbarGlyphs.EditingCommand.Remove, Remove);
        var checks = new PaneToolStrip("GafPackChecks");

        _draft = checks.AddCommand(
            "Validate draft",
            ToolbarGlyphs.EditingCommand.Validate,
            (_, _) => ValidatePack(saved: false),
            showText: true);

        _saved = checks.AddCommand(
            "Validate saved",
            ToolbarGlyphs.EditingCommand.Analyze,
            (_, _) => ValidatePack(saved: true),
            showText: true);

        Controls.AddRange([_summary, _thumbnail, _result, checks, commands]);

        // These toolbars are nested inside the pack control. The docking workspace only
        // restores tooltips on strips added directly to the pane after theming.
        ToolingAppearance.Apply(this);
        commands.ShowItemToolTips = checks.ShowItemToolTips = true;
        Resize += (_, _) =>
        {
            _thumbnail.Height = Math.Min(Font.Height * 7, Height / 4);
            _result.Height = Math.Max(Font.Height * 3, Height / 3);
        };
        VisibleChanged += ShowArchive;
    }

    internal void Detach() => VisibleChanged -= ShowArchive;

    private void ShowArchive(object? sender, EventArgs args)
    {
        if (Visible && !Disposing && !IsDisposed)
            Populate();
    }

    internal string Summary => _summary.Text;
    internal string Validation => _result.Text;

    // Do not repeatedly decode a thumbnail and inspect native documents for an inactive tab.
    internal void RefreshArchive()
    {
        _result.Visible = false;
        _result.Clear();
        ClearThumbnail();

        if (Visible)
            Populate();
    }

    private void Populate()
    {
        if (Editing)
            return;

        ClearThumbnail();
        var archive = _edits.Archive;
        _saved.Enabled = File.Exists(archive.SourcePath);
        _edit.Available = _remove.Available = _create.Available = _draft.Enabled = false;
        var lines = new List<(string, MessageSeverity)>();

        try
        {
            var manifest = AssetPackManifest.Read(archive);
            _create.Available = manifest is null;
            _edit.Available = _remove.Available = _draft.Enabled = manifest is not null;

            if (manifest is null)
            {
                lines.Add(("Ordinary archive", MessageSeverity.Info));
                lines.Add(("Choose Create to describe a reusable asset pack. Your existing keys stay unchanged.", MessageSeverity.Normal));
            }
            else
            {
                lines.Add((manifest.DisplayName, MessageSeverity.Info));
                lines.Add(($"{manifest.Id}  ·  {manifest.Version}", MessageSeverity.Normal));
                AddField("Author", manifest.Author);
                AddField("Description", manifest.Description);
                AddField("Minimum engine", manifest.MinimumEngineVersion);
                AddField("License", manifest.License);
                AddField("License entry", manifest.LicenseEntry);
                AddField("Thumbnail", manifest.ThumbnailEntry);
                lines.Add(($"\nDependencies ({manifest.Dependencies.Count})", MessageSeverity.Info));

                foreach (var dependency in manifest.Dependencies)
                    lines.Add(($"{dependency.Id}  ·  {dependency.Version}", MessageSeverity.Normal));

                if (manifest.ThumbnailEntry is { } name)
                {
                    using var stream = archive.Get(AssetTypes.Image, name)!;
                    using var catalog = new AssetPackageCatalog { EnforcePreviewLimits = true };
                    _thumbnail.Image = AuthoringPreviewImage.Decode(stream, catalog);
                    _thumbnail.Visible = true;
                }
            }
        }
        catch (Exception ex)
        {
            lines.Add((ex.Message, MessageSeverity.Error));
        }

        lines.Add(("\nArchive contents", MessageSeverity.Info));
        lines.AddRange(Contents(archive));
        _summary.SetDiagnostics(lines);

        void AddField(string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
                lines.Add(($"{label}  ·  {value}", MessageSeverity.Normal));
        }
    }

    private static bool IsManifest(AssetsFileEntry entry) =>
        entry.AssetType == AssetTypes.Misc &&
        string.Equals(entry.AssetName, AssetPackManifest.EntryName, StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<(string, MessageSeverity)> Contents(AssetsFile archive)
    {
        var entries = archive.GetAllEntries().Where(entry => !IsManifest(entry));

        foreach (var group in entries.GroupBy(entry => entry.AssetType).OrderBy(group => group.Key))
        {
            if (!PackDefinitionDocument.IsNative(group.Key))
            {
                yield return ($"{AssetRecord.FormatType(group.Key)}  ·  {group.Count()} file(s)", MessageSeverity.Normal);
                continue;
            }

            foreach (var entry in group.OrderBy(entry => entry.AssetName, StringComparer.OrdinalIgnoreCase))
            {
                (string, MessageSeverity) line;

                try
                {
                    using var stream = archive.Get(group.Key, entry.AssetName)!;
                    using var buffer = new MemoryStream();
                    stream.CopyTo(buffer);
                    var document = PackDefinitionDocument.Read(group.Key, buffer.ToArray(), entry.AssetName)!;
                    var members = document.Members().Select(member => member.Member switch
                    {
                        AnimationStateMachineDefinition => $"state machine {member.Identity}",
                        AudioDefinition audio => $"{member.Identity} ({audio.Resources.Count} sounds)",
                        _ => member.Identity
                    }).ToArray();
                    line = ($"{entry.AssetName} ({members.Length})\n{string.Join(", ", members)}", MessageSeverity.Normal);
                }
                catch (Exception ex)
                {
                    line = ($"{entry.AssetName} · {ex.Message}", MessageSeverity.Error);
                }

                yield return line;
            }
        }
    }

    private void Edit(object? sender, EventArgs args)
    {
        try
        {
            var archive = _edits.Archive;
            var original = AssetPackManifest.Read(archive);

            if (_properties is not null)
                return;

            _properties = new AssetPackPropertiesEditor(archive, original, DeviceDpi, updated =>
            {
                if (!ReferenceEquals(archive, _edits.Archive) || original?.ToJson() != AssetPackManifest.Read(archive)?.ToJson())
                    throw new InvalidOperationException("Pack metadata changed while editing. Cancel and reopen Properties to review it.");

                Apply(updated);
            }, EndEdit);

            Controls.Add(_properties);
            _properties.BringToFront();

            foreach (var toolbar in Controls.OfType<ToolStrip>())
                toolbar.Visible = false;

            _thumbnail.Visible = _summary.Visible = _result.Visible = false;
            EditingChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            _result.SetDiagnostics([(ex.Message, MessageSeverity.Error)]);
            _result.Visible = true;
        }
    }

    private void EndEdit()
    {
        _properties?.Dispose();
        _properties = null;

        foreach (var toolbar in Controls.OfType<ToolStrip>())
            toolbar.Visible = true;

        _summary.Visible = true;
        RefreshArchive();
        EditingChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Remove(object? sender, EventArgs args)
    {
        if (ThemedMessageBox.Show(
                this,
                "Remove only the pack manifest? All assets will remain in this archive.",
                "Remove asset pack metadata",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        try
        {
            Apply(null);
        }
        catch (Exception ex)
        {
            _result.SetDiagnostics([(ex.Message, MessageSeverity.Error)]);
            _result.Visible = true;
        }
    }

    internal bool Apply(AssetPackManifest? manifest) => _edits.SetPackManifest(manifest);

    internal void ValidatePack(bool saved)
    {
        var archive = _edits.Archive;
        string label = saved ? "Saved archive on disk" : "Draft in memory";
        var lines = new List<(string, MessageSeverity)>();

        try
        {
            // Studio opens a buffered snapshot. SourcePath identifies the file for both hosts.
            var sourcePath = Path.GetFullPath(archive.SourcePath!);
            var prompt = AssetOperationDialog.Credentials(this, new Dictionary<string, string?> { [sourcePath] = archive.Password });

            string? Password(string path)
            {
                if (string.Equals(sourcePath, path, StringComparison.OrdinalIgnoreCase))
                    return archive.Password;

                if (!File.Exists(path))
                    return null;

                using var zip = System.IO.Compression.ZipFile.OpenRead(path);
                return zip.Entries.Any(entry => entry.IsEncrypted) ? prompt(path) : null;
            }

            var report = saved
                ? AssetPackValidator.Validate(sourcePath, credentials: Password)
                : AssetPackValidator.Validate(archive, credentials: Password);

            if (saved && report.Diagnostics is [{ Code: "pack.manifest.missing" }] &&
                _edits.History.IsDirty && archive.GetAllEntries().Any(IsManifest))
            {
                lines.Add(("Saved archive on disk · No manifest", MessageSeverity.Warning));
                lines.Add(("The pack manifest is only in your draft. Choose Validate draft to check it now, " +
                    "or choose Save, then Validate saved.", MessageSeverity.Info));
            }
            else
            {
                if (!report.IsValid)
                    lines.Add(($"{label} · Validation failed", MessageSeverity.Error));
                else if (report.Diagnostics.Count > 0)
                    lines.Add(($"{label} · Valid with warnings", MessageSeverity.Warning));
                else
                    lines.Add(($"{label} · Valid", MessageSeverity.Success));

                foreach (var issue in report.Diagnostics.OrderBy(issue => issue.IsWarning))
                    lines.Add(($"{issue.Code} · {issue.Source}\n{issue.Message}", issue.IsWarning ? MessageSeverity.Warning : MessageSeverity.Error));

                if (report.IsValid)
                    lines.Add(("Load order · " + string.Join(" → ", report.LoadOrder.Select(pack => pack.Id)), MessageSeverity.Info));
            }
        }
        catch (OperationCanceledException)
        {
            lines.Add(($"{label} · Validation cancelled", MessageSeverity.Info));
        }
        catch (Exception ex)
        {
            lines.Add(($"{label} · {ex.Message}", MessageSeverity.Error));
        }

        _result.SetDiagnostics(lines);
        _result.Visible = true;
    }

    private void ClearThumbnail()
    {
        var image = _thumbnail.Image;
        _thumbnail.Image = null;
        _thumbnail.Visible = false;
        image?.Dispose();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
            ClearThumbnail();

        base.Dispose(disposing);
    }
}
