using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Assets.WinForms;

/// <summary>Rebuilds the preview when either copy option changes. Only the displayed plan can be applied.</summary>
internal sealed class AssetCopyPreviewForm : Form
{
    internal AssetImportPlan? Plan { get; private set; }

    internal AssetCopyPreviewForm(AssetLocation source, string destination, int dpi, Func<bool, bool, AssetImportPlan> prepare)
    {
        var (details, copy) = AssetOperationDialog.ConfigureReview(this,
            $"Copy {source.AssetEntryName ?? Path.GetFileName(source.Path)} into {Path.GetFileName(destination)}",
            [], "Copy", dpi);
        ShowInTaskbar = false;
        var options = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Padding = new Padding(ToolbarSizing.Pixels(8, dpi)),
            AutoSize = true
        };
        var dependencies = new CheckBox { Text = "Include dependencies", Checked = true, AutoSize = true };
        var references = new CheckBox { Text = "Update matching references in the destination", Checked = true, AutoSize = true };
        options.Controls.AddRange([dependencies, references]);
        Controls.Add(options);
        ToolingAppearance.Apply(options);

        dependencies.CheckedChanged += (_, _) => RefreshPlan();
        references.CheckedChanged += (_, _) => RefreshPlan();
        RefreshPlan();

        void RefreshPlan()
        {
            Plan = null;
            copy.Enabled = false;
            var lines = new List<(string, MessageSeverity)>
            {
                ($"From {source}\nTo {destination}", MessageSeverity.Normal),
                ("The source stays unchanged. Save the destination to keep this copy.", MessageSeverity.Normal)
            };

            try
            {
                var plan = prepare(dependencies.Checked, references.Checked);
                bool changes = plan.AdditionCount + plan.ReplacementCount > 0;
                lines.Add((changes
                    ? $"New entries: {plan.AdditionCount}. Existing definitions to update: {plan.ReplacementCount}."
                    : "Already present. No changes needed.", MessageSeverity.Success));
                lines.AddRange(plan.Preview.Select(line => (line, AssetPlanMessages.SeverityFor(line))));
                Plan = plan;
                copy.Enabled = changes;
            }
            catch (OperationCanceledException)
            {
                lines.Add(("Copy cancelled.", MessageSeverity.Warning));
            }
            catch (Exception ex)
            {
                lines.Add(($"Cannot copy. {ex.Message}", MessageSeverity.Error));
            }

            details.SetDiagnostics(lines);
            details.Select(0, 0);
            details.ScrollToCaret();
        }
    }
}
