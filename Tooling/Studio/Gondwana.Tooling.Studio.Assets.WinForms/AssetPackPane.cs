using Gondwana.Assets;
using Gondwana.Audio.GSND;
using Gondwana.Drawing.Animation;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Assets.WinForms;

/// <summary>Read-only contents and validation for the active GAF document.</summary>
internal sealed class AssetPackPane : UserControl
{
    internal const string Title = "Asset Pack";
    private readonly AssetEditSession _edits;
    private readonly ToolStripButton _saved;
    private readonly ValidationTextBox _summary = new() { AccessibleName = "Archive contents", WordWrap = true };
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
        var checks = new PaneToolStrip("GafPackChecks");

        checks.AddCommand(
            "Validate draft",
            ToolbarGlyphs.EditingCommand.Validate,
            (_, _) => ValidatePack(saved: false),
            showText: true);

        _saved = checks.AddCommand(
            "Validate saved",
            ToolbarGlyphs.EditingCommand.Analyze,
            (_, _) => ValidatePack(saved: true),
            showText: true);

        Controls.AddRange([_summary, _result, checks]);

        ToolingAppearance.Apply(this);
        checks.ShowItemToolTips = true;
        Resize += (_, _) => _result.Height = Math.Max(Font.Height * 3, Height / 3);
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

    // Defer reading native documents until the pane is visible.
    internal void RefreshArchive()
    {
        _result.Visible = false;
        _result.Clear();

        if (Visible)
            Populate();
    }

    private void Populate()
    {
        var archive = _edits.Archive;
        _saved.Enabled = File.Exists(archive.SourcePath);
        _summary.SetDiagnostics([("Archive contents", MessageSeverity.Info), .. Contents(archive)]);
    }

    private static IEnumerable<(string, MessageSeverity)> Contents(AssetsFile archive)
    {
        var entries = archive.GetAllEntries();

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

    internal void ValidatePack(bool saved)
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
        _result.Visible = true;
    }
}
