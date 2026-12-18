using Gondwana.Tooling.Editing;
using Gondwana.Video.GVID;

namespace Gondwana.Tooling.Studio.Plugin.Video;

internal sealed class ClipBrowser : UserControl
{
    private readonly TreeView _tree = new() { Dock = DockStyle.Fill, HideSelection = false };
    private readonly EditHistory _history;
    private readonly VideoDefinitionDocument _model;
    private readonly ToolStripButton _remove = new("Remove");
    internal event Action? SelectionChanged;
    internal object? Selection => _tree.SelectedNode?.Tag;
    internal VideoDefinition? Definition => (_tree.SelectedNode?.Parent ?? _tree.SelectedNode)?.Tag as VideoDefinition;

    internal ClipBrowser(VideoDefinitionDocument model, EditHistory history)
    {
        _model = model;
        _history = history;
        Dock = DockStyle.Fill;
        var bar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden };
        bar.Items.Add("+ Definition", null, (_, _) => AddDefinition());
        bar.Items.Add("+ Clip", null, (_, _) => AddClip(null));
        bar.Items.Add("Browse…", null, (_, _) => Browse());
        bar.Items.Add(_remove);
        _remove.Click += (_, _) => RemoveSelected();
        Controls.AddRange([_tree, bar]);

        foreach (var definition in model.Definitions)
        {
            var node = new TreeNode(definition.Key) { Tag = definition };
            _tree.Nodes.Add(node);

            foreach (var clip in definition.Resources)
                node.Nodes.Add(new TreeNode(clip.Key) { Tag = clip });

            node.Expand();
        }

        _tree.AfterSelect += (_, _) =>
        {
            _remove.Enabled = Selection is VideoResourceDefinition || _model.Definitions.Count > 1;
            SelectionChanged?.Invoke();
        };
        _remove.Enabled = false;
        _tree.SelectedNode = _tree.Nodes.Cast<TreeNode>().FirstOrDefault();
    }

    internal bool SelectDefinition(string key)
    {
        foreach (TreeNode node in _tree.Nodes)
        {
            if (node.Text != key)
                continue;

            _tree.SelectedNode = node;
            return true;
        }

        return false;
    }

    internal void RefreshLabels()
    {
        foreach (TreeNode node in _tree.Nodes)
        {
            node.Text = ((VideoDefinition)node.Tag!).Key;

            foreach (TreeNode child in node.Nodes)
                child.Text = ((VideoResourceDefinition)child.Tag!).Key;
        }

        _remove.Enabled = Selection is VideoResourceDefinition || _model.Definitions.Count > 1;
    }

    private static string Unique(string prefix, IEnumerable<string> keys)
    {
        var used = keys.ToHashSet(StringComparer.Ordinal);
        var key = prefix;

        for (int i = 2; used.Contains(key); i++)
            key = prefix + i;

        return key;
    }

    internal void AddDefinition()
    {
        var key = Unique("video", _model.Definitions.Select(item => item.Key));
        var definition = new VideoDefinition { Key = key };
        Edit(_model.Definitions, definition, new TreeNode(key) { Tag = definition }, null, true);
    }

    private void Browse()
    {
        using var dialog = new OpenFileDialog
        {
            Filter = "Videos|*.mp4;*.webm;*.mkv;*.mov;*.avi|All files|*.*",
            Multiselect = true
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        using var transaction = _history.BeginTransaction("Add video files");

        foreach (var file in dialog.FileNames)
            AddClip(file);

        transaction.Commit();
    }

    private void AddClip(string? file)
    {
        if (Definition is not { } definition)
            return;

        var key = Unique(Path.GetFileNameWithoutExtension(file) ?? "clip", definition.Resources.Select(item => item.Key));
        var clip = new VideoResourceDefinition
        {
            Key = key,
            FilePath = file is null ? null : Path.GetRelativePath(_model.BaseDirectory!, file)
        };
        var parent = _tree.SelectedNode!.Parent ?? _tree.SelectedNode;
        Edit(definition.Resources, clip, new TreeNode(key) { Tag = clip }, parent, true);
    }

    private void RemoveSelected()
    {
        if (_tree.SelectedNode is not { } node || Definition is not { } definition)
            return;

        if (node.Tag is VideoResourceDefinition clip)
            Edit(definition.Resources, clip, node, node.Parent, false);
        else if (_model.Definitions.Count > 1)
            Edit(_model.Definitions, definition, node, null, false);
    }

    private void Edit<T>(List<T> list, T item, TreeNode node, TreeNode? parent, bool adding)
    {
        var nodes = parent?.Nodes ?? _tree.Nodes;
        int index = adding ? list.Count : list.IndexOf(item);

        void Insert()
        {
            list.Insert(index, item);
            nodes.Insert(index, node);
            parent?.Expand();
            _tree.SelectedNode = node;
        }

        void Remove()
        {
            list.RemoveAt(index);
            node.Remove();
            if (_tree.Nodes.Count == 0)
            {
                _tree.SelectedNode = null;
                _remove.Enabled = false;
                SelectionChanged?.Invoke();
            }
            else
                _tree.SelectedNode = parent ?? _tree.Nodes[Math.Max(0, index - 1)];
        }

        if (adding)
            _history.Execute("Add " + node.Text, Insert, Remove);
        else
            _history.Execute("Remove " + node.Text, Remove, Insert);
    }
}
