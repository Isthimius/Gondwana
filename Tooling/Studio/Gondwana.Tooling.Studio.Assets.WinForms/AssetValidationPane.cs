using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Assets.WinForms;

/// <summary>Checks the active draft or saved GAF and offers a separate, reviewed copy operation.</summary>
internal sealed class AssetValidationPane : UserControl
{
    internal const string Title = "Validation";
    private readonly AssetEditSession _edits;
    private readonly ToolStripButton _draft;
    private readonly ToolStripButton _saved;
    private readonly CheckBox _selfContained = new() { Text = "Require self-contained GAF", AutoSize = true };
    private readonly ValidationTextBox _result = new() { WordWrap = true };
    private readonly List<(int Start, int End, AssetLocation Location)> _external = [];
    private string? _sourcePath;

    internal event Action<AssetLocation>? CopyRequested;

    internal AssetValidationPane(AssetEditSession edits)
    {
        Dock = DockStyle.Fill;
        _edits = edits;
        var checks = new PaneToolStrip("GafValidationChecks");

        _draft = checks.AddCommand(
            "Validate draft",
            ToolbarGlyphs.EditingCommand.Validate,
            (_, _) => ValidateArchive(saved: false),
            showText: true);

        _saved = checks.AddCommand(
            "Validate saved",
            ToolbarGlyphs.EditingCommand.Analyze,
            (_, _) => ValidateArchive(saved: true),
            showText: true);

        checks.Items.Add(new ToolStripSeparator());
        checks.Items.Add(new ToolStripControlHost(_selfContained)
        {
            ToolTipText = "Check whether this archive can be used without other GAFs or loose files."
        });
        _selfContained.CheckedChanged += (_, _) => ClearResults();
        ConfigureResultMenu();
        Controls.AddRange([_result, checks]);

        ToolingAppearance.Apply(this);
        checks.ShowItemToolTips = true;
        RefreshArchive();
        VisibleChanged += (_, _) =>
        {
            if (Visible && !Disposing && !IsDisposed)
                _saved.Enabled = File.Exists(_sourcePath);
        };
    }

    internal string Validation => _result.Text;

    internal void RefreshArchive()
    {
        ClearResults();
        _draft.Enabled = _edits.History.IsDirty;
        _sourcePath = _edits.Archive.SourcePath;
        _saved.Enabled = File.Exists(_sourcePath);
    }

    private void ClearResults()
    {
        _external.Clear();
        _result.Clear();
    }

    private void ConfigureResultMenu()
    {
        var menu = new ContextMenuStrip();
        var copy = menu.Items.Add("Copy", null, (_, _) => _result.Copy());
        menu.Items.Add("Select all", null, (_, _) => _result.SelectAll());
        var separator = new ToolStripSeparator();
        menu.Items.Add(separator);
        var import = menu.Items.Add("Copy dependency…");
        AssetLocation? selected = null;

        int? contextIndex = null;
        _result.MouseDown += (_, e) =>
        {
            contextIndex = null;

            if (e.Button == MouseButtons.Right)
            {
                var index = _result.GetCharIndexFromPosition(e.Location);
                contextIndex = index;

                if (index < _result.SelectionStart || index >= _result.SelectionStart + _result.SelectionLength)
                    _result.Select(index, 0);
            }
        };

        menu.Opening += (_, _) =>
        {
            copy.Enabled = _result.SelectionLength > 0;
            var index = contextIndex ?? _result.SelectionStart;
            contextIndex = null;
            selected = _external.FirstOrDefault(span => index >= span.Start && index < span.End).Location;
            import.Visible = separator.Visible = selected is not null;

            if (selected is not null)
            {
                string source = Path.GetFileName(selected.Path);
                string label = selected.AssetEntryName is { } entry ? $"{entry} from {source}" : source;
                import.Text = $"Copy {label.Replace("&", "&&")} into this GAF…";
            }
        };

        import.Click += (_, _) =>
        {
            if (selected is not null && _external.Any(span => span.Location == selected))
                CopyRequested?.Invoke(selected);
        };

        _result.ContextMenuStrip = menu;
        Disposed += (_, _) => menu.Dispose();
        ToolingAppearance.Apply(menu);
    }

    private void ValidateArchive(bool saved)
    {
        var archive = _edits.Archive;
        string label = saved ? "Saved archive on disk" : "Draft in memory";
        var lines = new List<(string Text, MessageSeverity Severity)>();
        ClearResults();

        try
        {
            // Studio opens a buffered snapshot. SourcePath identifies the file for both hosts.
            var credentials = AssetOperationDialog.Credentials(this, archive.SourcePath is { } path
                ? new Dictionary<string, string?> { [path] = archive.Password }
                : null);
            var report = (_selfContained.Checked, saved) switch
            {
                (true, true) => AssetPackValidator.Validate(archive.SourcePath!, credentials),
                (true, false) => AssetPackValidator.Validate(archive),
                (false, true) => AssetPackValidator.ValidateAuthoring(archive.SourcePath!, credentials),
                (false, false) => AssetPackValidator.ValidateAuthoring(archive, credentials)
            };

            if (!report.IsValid)
                lines.Add(($"{label} · Validation failed", MessageSeverity.Error));
            else if (report.Diagnostics.Count > 0)
                lines.Add(($"{label} · Valid with warnings", MessageSeverity.Warning));
            else
                lines.Add(($"{label} · Valid", MessageSeverity.Success));

            if (report.Diagnostics.Any(issue => issue.ExternalLocation is not null))
                lines.Add(("Right-click an external dependency to review copying it into this GAF.", MessageSeverity.Normal));

            // ValidationTextBox normalizes newlines. Keep typed locations, never parse user paths from the text.
            int offset = lines.Sum(line => line.Text.Length + 1);

            foreach (var issue in report.Diagnostics.OrderBy(issue => issue.IsWarning))
            {
                string text = $"{issue.Code} · {issue.Source}\n{issue.Message}".ReplaceLineEndings("\n");

                if (issue.ExternalLocation is { } location)
                    _external.Add((offset, offset + text.Length, location));

                lines.Add((text, issue.IsWarning ? MessageSeverity.Warning : MessageSeverity.Error));
                offset += text.Length + 1;
            }
        }
        catch (OperationCanceledException)
        {
            lines.Add(($"{label} · Validation cancelled", MessageSeverity.Warning));
        }
        catch (Exception ex)
        {
            lines.Add(($"{label} · {ex.Message}", MessageSeverity.Error));
        }

        _result.SetDiagnostics(lines);
    }
}
