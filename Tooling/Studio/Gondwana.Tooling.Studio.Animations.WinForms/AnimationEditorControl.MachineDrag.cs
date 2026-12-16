using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;

namespace Gondwana.Tooling.Studio.Animations.WinForms;

public sealed partial class AnimationEditorControl
{
    private const string MachineCycleFormat = "Gondwana.Studio.Gani.MachineCycle";
    private readonly string _machineDragPrefix = Guid.NewGuid().ToString("N") + "/";

    private void WireMachineCycleDrop()
    {
        _animationSourceTree.ItemDrag += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && e.Item is TreeNode node && CreateMachineCycleDrag(node) is { } data)
                _animationSourceTree.DoDragDrop(data, DragDropEffects.Copy);
        };

        _machineTree.DragEnter += MachineDragOver;
        _machineTree.DragOver += MachineDragOver;
        _machineTree.DragDrop += (_, e) =>
        {
            e.Effect = DragDropEffects.None;

            if (MachineDropTarget(e) is not { } target || !MachineCycles().ContainsKey(target.Key))
                return;

            bool editingTarget = ReferenceEquals(target.Machine, _machineEditor?.Machine);

            if (!CommitMachineEdits())
                return;

            var machine = editingTarget ? _machineEditor!.Machine : target.Machine;

            if (!Document.AddMachineCycle(machine, target.Key))
                return;

            RefreshMachineTree();
            var root = (MachineRootNode)_machineTree.Nodes[machine.Key]!;
            root.States.Expand();
            _machineTree.SelectedNode = FindCycleNode(root, target.Key, null);
            _machineTree.SelectedNode?.EnsureVisible();
            e.Effect = DragDropEffects.Copy;
        };
    }

    // Document-local drags can refer to unsaved cycles. The usual drag handle still exports saved assets.
    internal DataObject? CreateMachineCycleDrag(TreeNode node)
    {
        var cycle = node.Tag switch
        {
            AnimationDefinition local => local,
            AnimationSourceEntry entry => entry.Definition,
            _ => null
        };

        if (node.TreeView != _animationSourceTree || cycle is null ||
            !MachineCycles().TryGetValue(cycle.Key, out var resolved) || !ReferenceEquals(cycle, resolved.Definition))
            return null;

        var data = new DataObject();
        data.SetData(MachineCycleFormat, autoConvert: false, _machineDragPrefix + cycle.Key);
        return data;
    }

    private void MachineDragOver(object? sender, DragEventArgs e) =>
        e.Effect = MachineDropTarget(e) is null ? DragDropEffects.None : DragDropEffects.Copy;

    private (AnimationStateMachineDefinition Machine, string Key)? MachineDropTarget(DragEventArgs e)
    {
        if ((e.AllowedEffect & DragDropEffects.Copy) == 0 || Document.History.InTransaction || Document.History.IsExecuting ||
            e.Data is not ITypedDataObject data || !data.TryGetData<string>(MachineCycleFormat, autoConvert: false, out var payload) ||
            !payload.StartsWith(_machineDragPrefix, StringComparison.Ordinal))
            return null;

        var node = _machineTree.GetNodeAt(_machineTree.PointToClient(new Point(e.X, e.Y)));
        var root = MachineRootNode.Of(node);
        string key = payload[_machineDragPrefix.Length..];

        if (root?.Tag is not AnimationStateMachineDefinition machine || node == root.Parameters || node is MachineParameterNode ||
            machine.ReferencedCycleKeys().Contains(key, StringComparer.OrdinalIgnoreCase))
            return null;

        return (machine, key);
    }
}
