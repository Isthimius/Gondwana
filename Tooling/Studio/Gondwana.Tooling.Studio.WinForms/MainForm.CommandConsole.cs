using System.ComponentModel;
using Gondwana.Assets;
using Gondwana.Tooling.Studio.Core.Commands;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.WinForms;

public sealed partial class MainForm
{
    private bool _cliMutation;
    private DockContent? _consoleTool;

    private void InitializeCommandConsole()
    {
        _commandConsole.PrepareMutation = PrepareConsoleMutation;
        _commandConsole.RunMutation = (run, token) => Browser.RunWithoutArchiveReadsAsync(run, token);
        _commandConsole.RequestPassword = path => AssetPassword(path);
        Browser.CliRequested += ShowResourceCommand;
        Browser.CliDiagnosticsRequested += () => ShowResourceCommand(
            new AssetLocation(AssetTypes.Misc, Browser.WorkingDirectory), "Project diagnostics");
    }

    private void ShowResourceCommand(AssetLocation location, string action)
    {
        _consoleTool?.Show(Workspace);
        _consoleTool?.Activate();
        _commandConsole.DraftResource(location, action, execute: false);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, bool> ConfirmConsoleMutation { get; set; } = warning =>
        ThemedMessageBox.Show(warning, "Review CLI content changes",
            MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.OK;

    internal async Task<IDisposable?> PrepareConsoleMutation(string command, string directory, CancellationToken token)
    {
        if (_disposed || _cliMutation || _packAllProgress is not null || _savingAll || _documents.Any(document => document.Saves.Busy) ||
            !string.Equals(directory, Browser.WorkingDirectory, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Studio is busy or its working directory changed. Retry the command.");

        if (!CommitConsoleEdits())
            return null;

        bool dirty = _documents.Any(tab => tab.Document.Dirty());
        string warning = $"Review this saved-content command:\n\n{command}\n\nWorking directory: {directory}\n\n" +
                         "Changes are outside Studio Undo/Redo. Cancellation does not roll back committed changes. " +
                         "Open editors will remain unchanged and external changes will be detected by the source monitor.";

        if (dirty)
            warning += "\n\nSave All modified documents before executing, or cancel.";

        if (!ConfirmConsoleMutation(warning))
            return null;

        token.ThrowIfCancellationRequested();

        if (dirty && !await SaveAllDocuments())
            return null;

        token.ThrowIfCancellationRequested();

        if (_disposed || _savingAll || _documents.Any(document => document.Saves.Busy) ||
            !string.Equals(directory, Browser.WorkingDirectory, StringComparison.OrdinalIgnoreCase) ||
            !CommitConsoleEdits() || _documents.Any(tab => tab.Document.Dirty()))
            return null;

        var arguments = ConsoleCommandInput.Parse(command);

        // The existing reference-aware relocation/deletion workflow deliberately
        // requires all affected editor models to be closed. Retain that boundary.
        if (arguments.Length >= 2 && arguments[0] == "assets" && arguments[1] is "move" or "delete")
            ValidateContentOperation(null);

        var controls = _documents.Cast<Control>().Concat(_tools.Where(tool => tool != _consoleTool))
            .Concat([StudioToolbar, MainMenuStrip!]).Distinct().Select(control => (Control: control, control.Enabled)).ToArray();
        _cliMutation = true;

        try
        {
            foreach (var entry in controls)
                entry.Control.Enabled = false;

            InvalidateDependencies();
            _undoRedo.Refresh();
            return new ConsoleMutationLease(() => FinishConsoleMutation(controls));
        }
        catch
        {
            FinishConsoleMutation(controls);
            throw;
        }
    }

    private bool CommitConsoleEdits()
    {
        foreach (var tab in _documents.ToArray())
            if (!tab.IsDisposed && !tab.Document.CommitEdits())
                return false;

        return true;
    }

    private void FinishConsoleMutation((Control Control, bool Enabled)[] controls)
    {
        try
        {
            if (!_disposed && !IsDisposed)
            {
                // Do not adopt new versions or reload editors. The existing
                // source registrations compare to their accepted baselines.
                _packages.Clear();
                InvalidateDependencies();
                VerifyDocumentSources();
                Browser.RefreshDirectory();
                SyncActiveDocumentSelection();
            }
        }
        catch (Exception)
        {
            _output.Log("Warning: CLI content changed or may have changed. Refresh Studio to verify sources.");
        }
        finally
        {
            _cliMutation = false;

            foreach (var entry in controls)
                if (!entry.Control.IsDisposed)
                    entry.Control.Enabled = entry.Enabled;

            if (!_disposed && !IsDisposed)
            {
                _undoRedo.Refresh();
                UpdateToolbarState();
            }
        }
    }

    private sealed class ConsoleMutationLease(Action release) : IDisposable
    {
        private Action? _release = release;

        public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke();
    }
}
