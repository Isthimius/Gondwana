using System.ComponentModel;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Assets.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.WinForms;

public sealed partial class MainForm
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<Form, DialogResult> ReviewUnpack { get; set; }

    internal async Task<bool> UnpackAsync(string? archive = null)
    {
        if (PackageOperationBusy)
            return false;

        var title = archive is null ? "Unpack All" : "Unpack";
        var directory = Browser.WorkingDirectory;
        var credentials = new Dictionary<string, string?>(_archivePasswords, StringComparer.OrdinalIgnoreCase);
        bool committed = false;

        try
        {
            await RunPackageOperationAsync(title, async progress =>
            {
                progress.ReportImmediately(new("Checking archives, references and output paths…"));
                var plan = await Browser.RunArchiveReadAsync(
                    () => Task.Run(() => AssetUnpackPlan.Create(archive ?? directory,
                        path => GetPackagePassword(path, credentials))),
                    CancellationToken.None).ConfigureAwait(false);

                if (plan.Outputs.Count == 0)
                {
                    await RunSaveUiAsync(() =>
                    {
                        var message = plan.Archives.Count == 0
                            ? "No GAFs found in the working directory."
                            : "No files to unpack. The archives are empty or their loose copies are already current.";
                        _output.Log("Info: " + message);
                        _statusBar.Report(message, MessageSeverity.Info);
                    });
                    return false;
                }

                var reviewedLines = plan.Preview.Count;
                Task<bool>? mutation = null;
                await RunSaveUiAsync(() =>
                {
                    var blocker = UnpackBlocker(plan, directory);
                    var summary = new[]
                    {
                        $"Write {plan.Outputs.Count} files beside their source GAFs. Keep the archives and their entries unchanged.",
                        "Loose definitions will use the exported copies of their dependencies. This action is outside Undo.",
                        $"Archives: {plan.Archives.Count}. Existing files to replace: {plan.Replacements}.",
                        ""
                    };
                    var action = plan.Replacements == 0 ? "Unpack" : "Unpack and replace files";
                    using var preview = AssetOperationDialog.CreateReview(
                        title + " — review changes to disk", summary.Concat(plan.Preview), action, DeviceDpi, blocker);

                    if (ReviewUnpack(preview) != DialogResult.OK || blocker is not null)
                        return;

                    progress.ReportImmediately(new("Writing loose files…"));
                    mutation = Browser.RunWithoutArchiveReadsAsync(async () =>
                    {
                        await RunSaveUiAsync(() =>
                        {
                            if (UnpackBlocker(plan, directory) is { } reason)
                                throw new InvalidOperationException(reason);
                        });
                        await Task.Run(() => plan.Commit()).ConfigureAwait(false);
                        return true;
                    }, CancellationToken.None);
                });

                if (mutation is null)
                    return false;

                committed = await mutation.ConfigureAwait(false);
                await RunSaveUiAsync(() =>
                {
                    foreach (var path in plan.Archives)
                        _archivePasswords[path] = credentials.GetValueOrDefault(path);

                    foreach (var warning in plan.Preview.Skip(reviewedLines))
                        _output.Log("Warning: " + warning);

                    var message = $"Unpacked {plan.Outputs.Count} files. Source archives are unchanged.";
                    _output.Log("Success: " + message);
                    _statusBar.Report(message, MessageSeverity.Success);
                });
                return committed;
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!committed)
        {
            return false;
        }
        catch (Exception ex)
        {
            await RunSaveUiAsync(() =>
            {
                if (!committed)
                {
                    ReportError(ex);
                    return;
                }

                var message = $"Unpack completed. Studio could not finish refreshing. {ex.Message}";
                _output.Log("Warning: " + message);
                _statusBar.Report(message, MessageSeverity.Warning);
            });
        }

        return committed;
    }

    private string? UnpackBlocker(AssetUnpackPlan plan, string directory)
    {
        if (!StringComparer.OrdinalIgnoreCase.Equals(Browser.WorkingDirectory, directory))
            return "The working directory changed. Start unpacking again.";

        foreach (var tab in _documents.Where(tab => !tab.IsDisposed))
        {
            var model = tab.Document;

            if (model.Location is not { } location)
                continue;

            if (plan.Outputs.Contains(location.Path, StringComparer.OrdinalIgnoreCase))
                return $"Save and close {model.Caption} before replacing it.";

            if (plan.Archives.Contains(location.Path, StringComparer.OrdinalIgnoreCase) &&
                (tab.Saves.Busy || model.Dirty() || !model.CanSave() || model.ContentStale))
                return $"Save or reload {model.Caption} before unpacking its archive.";
        }

        return null;
    }
}
