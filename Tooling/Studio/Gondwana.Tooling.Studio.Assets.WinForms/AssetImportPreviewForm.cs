using Gondwana.Tooling.Assets;

namespace Gondwana.Tooling.Studio.Assets.WinForms;

/// <summary>Displays the fully prepared import before the archive is modified.</summary>
internal sealed class AssetImportPreviewForm : Form
{
    /// <summary>Creates the final review dialog.</summary>
    /// <param name="plan">The validated plan.</param>
    /// <param name="dpi">The display scale of the owner.</param>
    internal AssetImportPreviewForm(AssetImportPlan plan, int dpi = 96)
    {
        var action = plan.ReplacementCount == 0 ? "Add" : "Add and replace";
        var summary = "Changes remain unsaved until Save. Keep loose files. " +
            $"New entries: {plan.AdditionCount}. Replacements: {plan.ReplacementCount}." +
            (plan.ReplacementCount > 0 ? " Check references to renamed or removed members." : "");

        AssetOperationDialog.ConfigureReview(
            this,
            $"{action} — keep the loose files",
            plan.Preview.Prepend(summary),
            action,
            dpi);

        ShowInTaskbar = false;
    }
}
