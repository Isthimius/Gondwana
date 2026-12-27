using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Assets.WinForms;

/// <summary>Read-only draft and saved validation for the active GAF document.</summary>
internal sealed class AssetValidationPane : UserControl
{
    internal const string Title = "Validation";
    private readonly AssetEditSession _edits;
    private readonly ToolStripButton _draft;
    private readonly ToolStripButton _saved;
    private readonly ValidationTextBox _result = new() { WordWrap = true };
    private string? _sourcePath;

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
        _result.Clear();
        _draft.Enabled = _edits.History.IsDirty;
        _sourcePath = _edits.Archive.SourcePath;
        _saved.Enabled = File.Exists(_sourcePath);
    }

    private void ValidateArchive(bool saved)
    {
        var archive = _edits.Archive;
        string label = saved ? "Saved archive on disk" : "Draft in memory";
        var lines = new List<(string, MessageSeverity)>();

        try
        {
            // Studio opens a buffered snapshot. SourcePath identifies the file for both hosts.
            var report = saved
                ? AssetPackValidator.Validate(archive.SourcePath!, credentials: _ => archive.Password)
                : AssetPackValidator.Validate(archive);

            if (!report.IsValid)
                lines.Add(($"{label} · Validation failed", MessageSeverity.Error));
            else if (report.Diagnostics.Count > 0)
                lines.Add(($"{label} · Valid with warnings", MessageSeverity.Warning));
            else
                lines.Add(($"{label} · Valid", MessageSeverity.Success));

            foreach (var issue in report.Diagnostics.OrderBy(issue => issue.IsWarning))
                lines.Add(($"{issue.Code} · {issue.Source}\n{issue.Message}", issue.IsWarning ? MessageSeverity.Warning : MessageSeverity.Error));
        }
        catch (Exception ex)
        {
            lines.Add(($"{label} · {ex.Message}", MessageSeverity.Error));
        }

        _result.SetDiagnostics(lines);
    }
}
