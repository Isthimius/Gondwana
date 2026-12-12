using Gondwana.Tooling.Assets;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Editors request navigation from their host, which owns document activation.</summary>
internal interface ISourceNavigationEditor
{
    event Action<ResourceAddress>? OpenSourceRequested;
}

/// <summary>Keeps navigation identity separate from the tree tag used for selection and drag-and-drop.</summary>
internal sealed class SourceNavigationNode(string text, ResourceAddress? address) : TreeNode(text)
{
    internal ResourceAddress? Address { get; } = address;

    internal static void Attach(TreeView tree, Action<ResourceAddress> open)
    {
        tree.NodeMouseDoubleClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && e.Node is SourceNavigationNode { Address: { } target })
                open(target);
        };
    }
}
