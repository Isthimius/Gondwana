using System.ComponentModel;
using System.Text.Json;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Core.Commands;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;

namespace Gondwana.Tooling.Studio.WinForms.Panels;

internal sealed partial class CommandConsolePanel
{
    private readonly ToolStripButton _credentials = new("Use credentials") { CheckOnClick = true, ToolTipText = "Prompt for archive credentials for the next invocation" };

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, string, CancellationToken, Task<IDisposable?>>? PrepareMutation { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<Func<Task<CliProcessResult>>, CancellationToken, Task<CliProcessResult>>? RunMutation { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, string?>? RequestPassword { get; set; }

    private void InitializeIntegration(ToolStrip toolbar)
    {
        ToolbarGlyphs.SetEditingGlyph(_credentials, ToolbarGlyphs.EditingCommand.Warning, toolbar.ImageScalingSize.Width);
        toolbar.Items.Insert(3, _credentials);

        foreach (Control target in new Control[] { this, _input, _transcript })
        {
            target.AllowDrop = true;
            target.DragEnter += (_, e) =>
                e.Effect = ConsoleDropAddress(e) is not null
                    ? DragDropEffects.Copy : DragDropEffects.None;
            target.DragOver += (_, e) =>
                e.Effect = ConsoleDropAddress(e) is not null
                    ? DragDropEffects.Copy : DragDropEffects.None;
            target.DragDrop += (_, e) =>
            {
                e.Effect = DragDropEffects.None;

                if (ConsoleDropAddress(e) is not { } address)
                    return;

                DraftResource(address.Location, "Inspect", execute: false);
                e.Effect = DragDropEffects.Copy;
            };
        }
    }

    private ResourceAddress? ConsoleDropAddress(DragEventArgs e) =>
        _cancellation is not null || (e.AllowedEffect & DragDropEffects.Copy) == 0
            ? null
            : e.Data is ConsoleResourceDrag physical
                ? physical.Address
                : ResourceDragData.Read(e.Data)?.Address;

    internal void DraftResource(AssetLocation location, string action, bool execute)
    {
        if (_cancellation is not null)
            return;

        string[] arguments = ConsoleResourceCommands.Create(location, _workingDirectory, action);
        DismissCompletion();
        SetInput(string.Join(' ', arguments.Select(ConsoleCompletion.Quote)));
        _historyIndex = -1;
        _input.Focus();

        if (execute)
            Start();
    }

    private (string[] Arguments, string? Input) PrepareCredentials(
        CliCatalogSnapshot catalog, ConsoleExecutionPlan plan, string[] arguments, string directory, bool useCredentials)
    {
        if (!useCredentials)
            return (arguments, null);

        if (!plan.AllowsCredentials)
            throw new InvalidOperationException("This command does not accept Studio archive credentials.");

        var command = catalog.Catalog.GetProperty("commands").EnumerateArray()
            .Single(item => item.GetProperty("name").GetString() == plan.Label);
        var options = command.GetProperty("options").EnumerateArray().ToArray();
        string input;
        string option;

        if (options.Any(item => item.GetProperty("name").GetString() == "--credentials"))
        {
            using var dialog = new OpenFileDialog
            {
                Title = "Choose protected archives for this invocation",
                Filter = "Archives|*.gaf;*.zip;*.assets",
                Multiselect = true,
                InitialDirectory = directory,
                RestoreDirectory = true
            };

            if (dialog.ShowDialog(this) != DialogResult.OK)
                throw new OperationCanceledException();

            var credentials = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (string path in dialog.FileNames)
            {
                string? password = RequestPassword?.Invoke(path);

                if (password is null)
                    throw new OperationCanceledException();

                credentials[Path.GetFullPath(path)] = password;
            }

            input = JsonSerializer.Serialize(new { credentials });
            option = "--credentials=@studio-stdin";
        }
        else if (options.Any(item => item.GetProperty("name").GetString() == "--password"))
        {
            string? password = RequestPassword?.Invoke("this CLI invocation");

            if (password is null)
                throw new OperationCanceledException();

            input = JsonSerializer.Serialize(new { password });
            option = "--password=@studio-stdin";
        }
        else
            throw new InvalidOperationException("This command has no supported archive credential option.");

        if (input.Length > 65_536)
            throw new InvalidOperationException("Credential input exceeds the supported size.");

        return ([.. arguments, option], input);
    }
}

internal sealed class ConsoleResourceDrag(ResourceAddress address) : DataObject
{
    internal ResourceAddress Address { get; } = address;
}
