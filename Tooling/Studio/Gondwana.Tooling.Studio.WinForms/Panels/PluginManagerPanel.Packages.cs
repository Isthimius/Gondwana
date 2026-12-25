using System.ComponentModel;
using Gondwana.Tooling.Studio.Core.Extensibility;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.WinForms.Panels;

internal sealed partial class PluginManagerPanel
{
    private readonly PluginPackageOperations? _operations;
    internal ContextMenuStrip SourceMenu { get; } = new();
    private string? _sourceUpdateId;
    private bool _busy;
    private readonly int _uiThread = Environment.CurrentManagedThreadId;
    internal Button InstallButton { get; } = new() { Text = "Install Plugin…", AutoSize = true };
    internal Button UpdateButton { get; } = new() { Text = "Update from File…", AutoSize = true };
    internal Button RemoveButton { get; } = new() { Text = "Uninstall…", AutoSize = true };
    internal Button CancelButton { get; } = new() { Text = "Cancel Pending Operation", AutoSize = true };

    internal DataGridView PendingGrid { get; } = new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        MultiSelect = false,
        RowHeadersVisible = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.AllCells,
        AccessibleName = "Pending plugin package operations",
        ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableAlwaysIncludeHeaderText
    };

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<PluginPackagePreview, bool> ConfirmPackage { get; set; } = ShowPreview;

    private Control CreatePackageActions()
    {
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        ToolbarGlyphs.SetEditingGlyph(InstallButton, ToolbarGlyphs.EditingCommand.Install);
        ToolbarGlyphs.SetEditingGlyph(RemoveButton, ToolbarGlyphs.EditingCommand.Uninstall);
        ToolbarGlyphs.SetEditingGlyph(CancelButton, ToolbarGlyphs.EditingCommand.Cancel);
        actions.Controls.AddRange([InstallButton, UpdateButton, RemoveButton, CancelButton]);

        foreach (var title in new[] { "Pending plugin", "Operation", "State", "Diagnostics" })
            PendingGrid.Columns.Add(
                new DataGridViewTextBoxColumn
                { HeaderText = title, SortMode = DataGridViewColumnSortMode.NotSortable });

        InstallButton.Click += (_, _) => ChooseSource(InstallButton, null);
        UpdateButton.Click += (_, _) => ChooseSource(UpdateButton, SelectedPackageId);
        RemoveButton.Click += async (_, _) => await RunPackageChange(null, SelectedPackageId, remove: true);

        CancelButton.Click += async (_, _) =>
        {
            if (PendingGrid.CurrentRow?.Tag is not PluginPackageOperation operation)
                return;

            await RunBusy(() => Task.Run(() => _operations!.Cancel(operation.PluginId)));
        };

        PendingGrid.CurrentCellChanged += (_, _) =>
        {
            UpdateActions();

            if (PendingGrid.Focused)
                ShowPendingDetails();
        };

        PendingGrid.Enter += (_, _) => ShowPendingDetails();
        Grid.Enter += (_, _) => ShowSelection();

        // Keep the menu alive through WinForms' close/click handling and any file picker.
        // Install and Update share it; their current target is captured per selection.
        SourceMenu.Items.Add(
            "ZIP archive…",
            null,
            async (_, _) =>
            {
                var updateId = _sourceUpdateId;

                using var dialog = new OpenFileDialog
                { Filter = "Plugin ZIP archives (*.zip)|*.zip", Title = "Select local plugin package" };

                if (dialog.ShowDialog(this) == DialogResult.OK)
                    await RunPackageChange(dialog.FileName, updateId);
            });

        SourceMenu.Items.Add(
            "Package directory…",
            null,
            async (_, _) =>
            {
                var updateId = _sourceUpdateId;

                using var dialog = new FolderBrowserDialog
                {
                    Description = "Select the package directory containing plugin.json",
                    UseDescriptionForTitle = true
                };

                if (dialog.ShowDialog(this) == DialogResult.OK)
                    await RunPackageChange(dialog.SelectedPath, updateId);
            });

        ToolingAppearance.Apply(SourceMenu);
        return actions;
    }

    private string? SelectedPackageId => SelectedRecords?.FirstOrDefault()?.PreferenceId;

    private void ChooseSource(Control button, string? updateId)
    {
        _sourceUpdateId = updateId;
        SourceMenu.Show(button, new Point(0, button.Height));
    }

    internal async Task RunPackageChange(string? source, string? id, bool remove = false)
    {
        await RunBusy(async () =>
        {
            PluginPackagePreview? preview = null;

            try
            {
                preview = await Task.Run(() =>
                    remove ? _operations!.PreviewRemoval(id!) : _operations!.Preview(source!, id));

                if (!await OnUi(() => ConfirmPackage(preview)))
                    return;

                await OnUi(() =>
                {
                    StatusLabel.Text = "Saving reviewed package operation…";
                    MessageColors.SetSeverity(StatusLabel, MessageSeverity.Info);
                    return true;
                });

                await Task.Run(() => _operations!.Queue(preview, confirmed: true, replacementConfirmed: true));
            }
            finally
            {
                if (preview is not null)
                    await Task.Run(() => _operations!.Discard(preview));
            }
        });
    }

    // Embedded hosts may not install a SynchronizationContext. Dispatch explicitly.
    private Task<T> OnUi<T>(Func<T> action)
    {
        if (IsDisposed || Disposing)
            return Task.FromResult(default(T)!);

        if (Environment.CurrentManagedThreadId == _uiThread)
            return Task.FromResult(action());

        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);

        try
        {
            BeginInvoke(() =>
            {
                try
                {
                    completion.SetResult(IsDisposed || Disposing ? default! : action());
                }
                catch (Exception ex)
                {
                    completion.SetException(ex);
                }
            });
        }
        catch (InvalidOperationException) when (IsDisposed || Disposing || !IsHandleCreated)
        {
            completion.SetResult(default!);
        }

        return completion.Task;
    }

    private async Task RunBusy(Func<Task> operation)
    {
        if (!await OnUi(() =>
            {
                if (_busy || _operations is null)
                    return false;

                _busy = true;
                _saveError = null;
                UpdateActions();
                EnabledChoice.Enabled = false;
                StatusLabel.Text = "Inspecting and staging plugin files. Current plugins remain unchanged…";
                MessageColors.SetSeverity(StatusLabel, MessageSeverity.Info);
                UseWaitCursor = true;
                return true;
            }))
            return;

        string? failure = null;

        try
        {
            await operation();
        }
        catch (Exception ex)
        {
            failure = "Package operation failed: " + ex.Message;
            _operations!.ReportFailure(ex.ToString());
        }
        finally
        {
            await OnUi(() =>
            {
                _busy = false;
                _saveError = failure;
                UseWaitCursor = false;
                RefreshSnapshot();
                return true;
            });
        }
    }

    private void RefreshOperations()
    {
        if (_operations is null)
            return;

        _operations.Refresh();
        var selected = (PendingGrid.CurrentRow?.Tag as PluginPackageOperation)?.PluginId;
        PendingGrid.Rows.Clear();
        DataGridViewRow? restore = null;

        foreach (var operation in _operations.Operations)
        {
            var index = PendingGrid.Rows.Add(
                operation.Name,
                operation.Kind,
                operation.State,
                operation.Diagnostic ?? "Applies before discovery at the next safe startup.");

            var row = PendingGrid.Rows[index];
            row.Tag = operation;
            row.Cells[2].Style.ForeColor = MessageColors.For(OperationSeverity(operation));
            row.Cells[3].Style.ForeColor = row.Cells[2].Style.ForeColor;

            if (operation.PluginId == selected)
                restore = PendingGrid.Rows[index];
        }

        if (PendingGrid.Rows.Count > 0)
            PendingGrid.CurrentCell = (restore ?? PendingGrid.Rows[0]).Cells[0];

        UpdateActions();
    }

    private void UpdateActions()
    {
        var available = !_busy && _operations?.CanManage == true;
        InstallButton.Enabled = available;
        var records = SelectedRecords;
        var id = SelectedPackageId;
        var pending = _operations?.Operations.FirstOrDefault(o => o.PluginId == id);

        var managed = available && id is not null && records is { Length: > 0 } &&
                      records.Select(r => r.SourceDirectory).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1 &&
                      !PluginPackageOperations.IsBundled(id, records[0].SourceDirectory);

        UpdateButton.Enabled = managed && (pending is null || pending is
        { Kind: PluginPackageOperationKind.Update, State: PluginPackageOperationState.Pending });

        RemoveButton.Enabled = managed && pending is null;

        CancelButton.Enabled = available && PendingGrid.CurrentRow?.Tag is PluginPackageOperation
        {
            State: PluginPackageOperationState.Pending or PluginPackageOperationState.Failed
        };
    }

    internal static MessageSeverity OperationSeverity(PluginPackageOperation operation) => operation.State switch
    {
        PluginPackageOperationState.Failed or PluginPackageOperationState.RecoveryRequired => MessageSeverity.Error,
        PluginPackageOperationState.Committed when operation.Diagnostic is null => MessageSeverity.Success,
        PluginPackageOperationState.Applying => MessageSeverity.Info,
        _ => MessageSeverity.Warning
    };

    private void ShowPendingDetails()
    {
        if (PendingGrid.CurrentRow?.Tag is not PluginPackageOperation operation)
            return;

        var severity = OperationSeverity(operation);
        DetailsBox.SetDiagnostics(
        [
            ($"Package operation: {operation.Kind}", MessageSeverity.Info),
            ($"Plugin: {operation.Name}", MessageSeverity.Normal),
            ($"ID: {operation.PluginId}", MessageSeverity.Normal),
            ($"Installed version: {operation.PreviousVersion ?? operation.Version}", MessageSeverity.Normal),
            ($"Proposed version: {operation.Version}", MessageSeverity.Normal),
            ($"State: {operation.State}", severity),
            ($"Destination: {Path.Combine(_operations!.PluginRoot, operation.Folder)}", MessageSeverity.Normal),
            ($"Diagnostics: {operation.Diagnostic ?? "Restart required; close all Studio instances before restarting."}", severity),
            ("Activation preferences are unchanged. Current plugin instances remain loaded until exit.", MessageSeverity.Normal)
        ]);
        DetailsBox.Select(0, 0);
    }

    private static IEnumerable<(string Text, MessageSeverity Severity)> PreviewMessages(PluginPackagePreview preview)
    {
        var m = preview.Manifest;
        yield return ($"{preview.Operation.Kind}: {m.Name}", MessageSeverity.Info);
        yield return ($"ID: {m.Id}", MessageSeverity.Normal);
        yield return ($"Version: {m.Version}", MessageSeverity.Normal);
        yield return ($"Installed version: {preview.Operation.PreviousVersion ?? "Not applicable"}", MessageSeverity.Normal);
        yield return ($"Change: {preview.VersionChange}", MessageSeverity.Info);
        yield return ($"Author: {m.Author ?? "Not declared"}", MessageSeverity.Normal);
        yield return ($"Description: {m.Description ?? "Not declared"}", MessageSeverity.Normal);
        yield return ($"Entry assembly: {m.EntryAssembly}", MessageSeverity.Normal);
        yield return ($"Contract: {m.ContractVersion} (Studio supports {PluginManifest.SupportedContractVersion})", MessageSeverity.Normal);
        yield return ($"Destination: {preview.Destination}", MessageSeverity.Normal);
        yield return ($"Dependency/support files: {string.Join(", ", preview.Dependencies)}", MessageSeverity.Normal);
        yield return ("", MessageSeverity.Normal);
        yield return ("Changes take effect before discovery at the next safe startup. Close all other Studio instances first. Activation preferences are preserved.", MessageSeverity.Warning);
        yield return ("", MessageSeverity.Normal);
        yield return (PluginPackagePreview.TrustWarning, MessageSeverity.Warning);
    }

    internal static string PreviewText(PluginPackagePreview preview) =>
        string.Join(Environment.NewLine, PreviewMessages(preview).Select(message => message.Text));

    private static bool ShowPreview(PluginPackagePreview preview)
    {
        using var dialog = new Form
        {
            Text = "Review plugin package operation",
            Size = new Size(720, 540),
            MinimumSize = new Size(480, 340),
            StartPosition = FormStartPosition.CenterParent,
            AutoScaleMode = AutoScaleMode.Dpi,
            MinimizeBox = false,
            MaximizeBox = false
        };

        var details = new ValidationTextBox { AccessibleName = "Plugin package review and trust warning" };
        details.SetDiagnostics(PreviewMessages(preview));

        var consent = new CheckBox
        {
            Text = "I confirm this " + preview.VersionChange.ToLowerInvariant() + ".",
            AutoSize = true,
            Dock = DockStyle.Bottom
        };

        var buttons = new FlowLayoutPanel
        { AutoSize = true, Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft };

        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };

        var accept = new Button
        { Text = "Confirm for next startup", AutoSize = true, Enabled = false, DialogResult = DialogResult.OK };

        ToolbarGlyphs.SetEditingGlyph(cancel, ToolbarGlyphs.EditingCommand.Cancel);

        consent.CheckedChanged += (_, _) => accept.Enabled = consent.Checked;
        buttons.Controls.AddRange([cancel, accept]);
        dialog.Controls.Add(details);
        dialog.Controls.Add(consent);
        dialog.Controls.Add(buttons);
        dialog.AcceptButton = accept;
        dialog.CancelButton = cancel;
        ToolingAppearance.Apply(dialog);
        return dialog.ShowDialog() == DialogResult.OK;
    }
}
