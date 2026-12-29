using Gondwana.Tooling.Assets;

namespace Gondwana.Tooling.Studio.Assets.WinForms;

/// <summary>Reviews one saved-content move before Studio updates the working directory.</summary>
public sealed class AssetPackAllPreviewForm : Form
{
    /// <summary>Shows all consequences of the proposed batch, with Cancel as the default.</summary>
    public AssetPackAllPreviewForm(AssetPackAllPlan plan, int dpi, bool rebuilt, string? blocker)
    {
        var action = plan.Destinations.Count > 1 ? "Move files to GAFs" : "Move files to GAF";

        if (plan.ReplacementCount > 0)
            action += " and replace entries";

        var summary = new List<string>();

        if (rebuilt)
            summary.Add("Inputs changed. Review this updated plan before moving any files.");

        summary.Add("Pack All will move these files. Studio will update the references and remove the listed originals " +
            "from disk after all destinations are saved successfully. To keep the originals, cancel and use Add / Import → Add.");
        summary.Add("This action is outside Undo. Check external projects and file paths in C# separately.");
        summary.Add("");

        AssetOperationDialog.ConfigureReview(
            this, "Pack All — review changes to disk", summary.Concat(plan.Preview), action, dpi, blocker);

        ShowInTaskbar = false;
    }
}
