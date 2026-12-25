using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Plugin.ProjectDiagnostics;

/// <summary>Read-only, host-themed presentation. Owns its UI timer; never scans files itself.</summary>
internal sealed class ProjectDiagnosticsPanel : UserControl
{
    private sealed record ProblemRow(ProjectProblem Problem)
    {
        // Discovery failures limit scan coverage. The remaining problems describe invalid content.
        internal MessageSeverity Severity => Problem.Property == "Discovery"
            ? MessageSeverity.Warning
            : MessageSeverity.Error;

        public override string ToString() => $"{Problem.SourcePath} — {Problem.Property} — {Problem.Reason}";
    }

    private readonly TreeView _definitions = new()
    { Dock = DockStyle.Fill, ShowNodeToolTips = true, HideSelection = false };

    private readonly ListBox _problems = new()
    { Dock = DockStyle.Fill, HorizontalScrollbar = true, IntegralHeight = false };

    private readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 42, AutoEllipsis = true };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 100 };

    /// <summary>Creates the results pane and starts its UI polling timer.</summary>
    /// <param name="rescan">Callback invoked by the Rescan button on the UI thread.</param>
    /// <param name="poll">Callback invoked by the UI timer to apply completed scan results.</param>
    public ProjectDiagnosticsPanel(Action rescan, Action poll)
    {
        var button = new Button { Text = "Rescan", Dock = DockStyle.Top, Height = 30 };
        ToolbarGlyphs.SetEditingGlyph(button, ToolbarGlyphs.EditingCommand.Analyze);
        button.Click += (_, _) => rescan();
        MessageColors.SetItemSeverity(_problems, index => ((ProblemRow)_problems.Items[index]!).Severity);
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
        split.Panel1.Controls.Add(_definitions);
        split.Panel1.Controls.Add(new Label { Text = "Definitions", Dock = DockStyle.Top });
        split.Panel2.Controls.Add(_problems);
        split.Panel2.Controls.Add(new Label { Text = "Problems (source — property — reason)", Dock = DockStyle.Top });
        Controls.Add(split);
        Controls.Add(button);
        Controls.Add(_status);
        _timer.Tick += (_, _) => poll();
        _timer.Start();
        Clear("No working directory.");
    }

    /// <summary>Clears displayed definitions and problems and replaces the status text unless the panel is disposed.</summary>
    /// <param name="status">Status text to display beneath the results.</param>
    /// <param name="severity">Emphasis for the new status, reset on every scan.</param>
    public void Clear(string status, MessageSeverity severity = MessageSeverity.Normal)
    {
        if (IsDisposed)
            return;

        _definitions.Nodes.Clear();
        _problems.Items.Clear();
        _status.Text = status;
        MessageColors.SetSeverity(_status, severity);
    }

    /// <summary>Replaces displayed definitions, references, problems, and counts with the completed scan.</summary>
    /// <param name="result">Scan data to render on the UI thread; no engine models are retained.</param>
    public void ShowResult(ProjectScanResult result)
    {
        if (IsDisposed)
            return;

        int failures = result.Definitions.Count(d => !d.Loaded);
        var rows = result.Problems.Select(problem => new ProblemRow(problem)).ToArray();
        var errors = rows.Where(row => row.Severity == MessageSeverity.Error)
            .Select(row => row.Problem.SourcePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool incomplete = rows.Any(row => row.Severity == MessageSeverity.Warning);
        var status = $"{result.Definitions.Count} definitions; {failures} load failures; {rows.Length} problems.";
        Clear(
            incomplete ? $"{status} Incomplete scan." : status,
            failures > 0 || errors.Count > 0 ? MessageSeverity.Error :
            incomplete ? MessageSeverity.Warning : MessageSeverity.Success);

        _definitions.BeginUpdate();
        _problems.BeginUpdate();

        try
        {
            foreach (var definition in result.Definitions)
            {
                bool hasErrors = errors.Contains(definition.RelativePath);
                var state = !definition.Loaded ? "Load failed" : hasErrors ? "Loaded with errors" : "Loaded";
                var node = _definitions.Nodes.Add($"{definition.RelativePath} [{definition.Format}] — {state}");

                if (!definition.Loaded || hasErrors)
                    MessageColors.SetSeverity(node, MessageSeverity.Error);

                foreach (var reference in definition.References)
                {
                    var child = node.Nodes.Add(
                        $"{(reference.Problem is null ? "→" : "!")} {reference.Property}: {reference.Value}");
                    child.ToolTipText = reference.Problem ?? reference.ResolvedPath ?? "External URI; not fetched.";

                    if (reference.Problem is not null)
                        MessageColors.SetSeverity(child, MessageSeverity.Error);
                    else if (reference.ResolvedPath is null)
                        MessageColors.SetSeverity(child, MessageSeverity.Info);
                }
            }

            _problems.Items.AddRange(rows);
        }
        finally
        {
            _definitions.EndUpdate();
            _problems.EndUpdate();
        }
    }

    /// <summary>Disposes the polling timer and the panel's child controls.</summary>
    /// <param name="disposing">Whether to dispose the managed polling timer.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _timer.Dispose();

        base.Dispose(disposing);
    }
}
