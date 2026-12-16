namespace Gondwana.Tooling.Studio.Animations.WinForms;

public sealed partial class AnimationEditorControl
{
    private static void AttachNodeMenu(TreeView tree, Func<TreeNode, (string Text, ToolStripButton Command)?> commandFor)
    {
        var menu = new ContextMenuStrip();
        var item = new ToolStripMenuItem();
        menu.Items.Add(item);
        tree.ContextMenuStrip = menu;
        tree.Disposed += (_, _) => menu.Dispose();

        // A mouse request targets the row under the pointer. The keyboard menu targets the selection.
        bool useMouseTarget = false;
        TreeNode? mouseTarget = null;
        TreeNode? target = null;
        tree.MouseDown += (_, e) =>
        {
            useMouseTarget = e.Button == MouseButtons.Right;
            mouseTarget = useMouseTarget ? tree.GetNodeAt(e.Location) : null;
        };
        tree.KeyDown += (_, _) => useMouseTarget = false;
        menu.Opening += (_, e) =>
        {
            target = useMouseTarget ? mouseTarget : tree.SelectedNode;
            useMouseTarget = false;

            if (target is null || target.TreeView != tree || commandFor(target) is not { } action)
            {
                e.Cancel = true;
                return;
            }

            tree.SelectedNode = target;

            if (tree.SelectedNode != target)
            {
                e.Cancel = true;
                return;
            }

            item.Text = action.Text.Replace("&", "&&");
            item.Image = action.Command.Image;
            item.Enabled = action.Command.Enabled;
        };
        item.Click += (_, _) =>
        {
            if (target is not null && target.TreeView == tree && tree.SelectedNode == target && commandFor(target) is { Command.Enabled: true } action)
                action.Command.PerformClick();
        };
    }
}
