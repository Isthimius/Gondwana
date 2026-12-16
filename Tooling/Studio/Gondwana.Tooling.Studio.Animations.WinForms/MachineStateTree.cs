using Gondwana.Drawing.Animation;

namespace Gondwana.Tooling.Studio.Animations.WinForms;

internal sealed class MachineRootNode : TreeNode
{
    internal TreeNode States { get; } = Group("States");
    internal TreeNode Parameters { get; } = Group("Parameters");

    internal MachineRootNode(AnimationStateMachineDefinition machine) : base(machine.Key)
    {
        Name = machine.Key;
        Tag = machine;
        ImageKey = SelectedImageKey = "machine";
        Nodes.AddRange([States, Parameters]);
    }

    private static TreeNode Group(string name) => new(name) { Name = name, ImageKey = "folder", SelectedImageKey = "folder" };

    internal static MachineRootNode? Of(TreeNode? node)
    {
        while (node?.Parent is { } parent)
            node = parent;

        return node as MachineRootNode;
    }
}

internal sealed class MachineParameterNode : TreeNode
{
    internal string Kind { get; private set; } = "";

    internal MachineParameterNode(string name, string kind)
    {
        ImageKey = SelectedImageKey = "parameter";
        SetParameter(name, kind);
    }

    internal void SetParameter(string name, string kind)
    {
        if (Text == name && Kind == kind)
            return;

        Name = Text = name;
        Kind = kind;
        ToolTipText = $"{name} · {kind}";
    }
}

// Text and CycleKey are the draft. Name identifies the applied state while the user edits its name.
internal sealed class MachineStateNode : TreeNode
{
    internal string? CycleKey { get; set; }
    internal string LastSyncedName { get; set; }

    internal MachineStateNode(string name, string? cycleKey) : base(name)
    {
        Name = LastSyncedName = name;
        CycleKey = cycleKey;
        ImageKey = SelectedImageKey = "state";
        UpdateNameHint();
    }

    internal void UpdateNameHint() => ToolTipText = $"{Text} · Double-click or press F2 to rename.";

    internal static MachineStateNode? Find(MachineRootNode root, string? name) =>
        root.States.Nodes.OfType<MachineStateNode>().FirstOrDefault(row => StringComparer.OrdinalIgnoreCase.Equals(row.Name, name));

    internal static IEnumerable<string> TransitionOnlyClips(AnimationStateMachineDefinition machine) =>
        machine.Transitions.SelectMany(edge => edge.AnimationKeys)
            .Except(machine.States.Select(state => state.AnimationKey).OfType<string>(), StringComparer.OrdinalIgnoreCase);
}

/// <summary>Places a native cycle selector alongside each visible state in the navigation tree.</summary>
internal sealed class MachineStateTree : TreeView
{
    private readonly Dictionary<MachineStateNode, ComboBox> _pickers = [];
    private string[] _cycles = [];
    private int _cycleColumnLeft;
    private bool _layingOut;
    private bool _loadingChoices;
    internal event Action? StateEdited;

    internal void SetCycleColumnLeft(int left)
    {
        if (_cycleColumnLeft == left)
            return;

        _cycleColumnLeft = left;
        Invalidate();
    }

    internal void SetCycles(IEnumerable<string> keys)
    {
        var choices = keys.Prepend("").ToArray();

        if (_cycles.SequenceEqual(choices))
            return;

        _cycles = choices;

        foreach (var (state, picker) in _pickers)
            LoadChoices(state, picker);
    }

    private void LoadChoices(MachineStateNode state, ComboBox picker)
    {
        _loadingChoices = true;

        try
        {
            string current = state.CycleKey ?? "";
            MachineEditorFields.Choices(picker, _cycles.Append(current), current);
        }
        finally
        {
            _loadingChoices = false;
        }
    }

    private ComboBox CreatePicker(MachineStateNode state)
    {
        var picker = MachineEditorFields.Selector($"Cycle (optional) for {state.Text}");
        picker.DrawMode = System.Windows.Forms.DrawMode.OwnerDrawFixed;
        picker.DrawItem += (_, e) => ToolingAppearance.DrawComboItemWithIcon(picker, e, ImageList, "animation");
        LoadChoices(state, picker);
        picker.Enter += (_, _) => SelectedNode = state;
        picker.DropDown += (_, _) =>
        {
            SelectedNode = state;

            if (SelectedNode != state)
                picker.DroppedDown = false;
        };
        picker.SelectedIndexChanged += (_, _) =>
        {
            if (_loadingChoices)
                return;

            SelectedNode = state;

            if (SelectedNode != state)
            {
                LoadChoices(state, picker);
                return;
            }

            state.CycleKey = picker.SelectedItem is string { Length: > 0 } key ? key : null;
            StateEdited?.Invoke();
        };
        Controls.Add(picker);
        return picker;
    }

    // The native tree scrolls for mouse, keyboard and EnsureVisible. Position from actual node
    // bounds after it paints, so folding a machine or changing navigation size follows the same path.
    protected override void WndProc(ref Message m)
    {
        const int WM_PAINT = 0x000F;
        const int TVM_SETITEMHEIGHT = 0x111B;

        // Navigation sizing also sets the row height when DPI or icon size changes. Reserve
        // room for a combo in that request. Setting ItemHeight during paint can recreate the HWND.
        if (m.Msg == TVM_SETITEMHEIGHT && m.WParam.ToInt32() > 0)
        {
            int height = Math.Max(m.WParam.ToInt32(), Font.Height + LogicalToDeviceUnits(10));
            m.WParam = (height + 1) & ~1;
        }

        base.WndProc(ref m);

        if (m.Msg == WM_PAINT && !_layingOut && !Disposing && !IsDisposed)
            LayoutPickers();
    }

    private void LayoutPickers()
    {
        _layingOut = true;

        try
        {
            var visible = new HashSet<MachineStateNode>();
            int left = Math.Min(_cycleColumnLeft, Math.Max(0, ClientSize.Width - 1));
            int width = Math.Max(1, ClientSize.Width - left - LogicalToDeviceUnits(3));

            var node = TopNode;
            int count = VisibleCount + 1;

            for (int index = 0; index < count && node is not null; index++, node = node.NextVisibleNode)
            {
                var bounds = node.Bounds;

                if (bounds.IsEmpty || bounds.Top >= ClientSize.Height)
                    break;

                if (node is not MachineStateNode state)
                    continue;

                visible.Add(state);

                if (!_pickers.TryGetValue(state, out var picker))
                    _pickers.Add(state, picker = CreatePicker(state));

                var location = new Point(left, bounds.Top + (bounds.Height - picker.Height) / 2);

                if (picker.Width != width)
                    picker.Width = width;

                if (picker.Location != location)
                    picker.Location = location;

                if (picker.TabIndex != index)
                    picker.TabIndex = index;

                string accessibleName = $"Cycle (optional) for {state.Text}";

                if (picker.AccessibleName != accessibleName)
                    picker.AccessibleName = accessibleName;
            }

            foreach (var state in _pickers.Keys.Except(visible).ToArray())
            {
                _pickers[state].Dispose();
                _pickers.Remove(state);
            }
        }
        finally
        {
            _layingOut = false;
        }
    }

    internal void AddState(TreeNode root)
    {
        var names = root.Nodes.OfType<MachineStateNode>().Select(state => state.Text).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string name = "State";

        for (int suffix = 2; names.Contains(name); suffix++)
            name = $"State {suffix}";

        var row = new MachineStateNode(name, null);
        InsertState(root, row);
        root.Expand();
        SelectedNode = row;
        row.EnsureVisible();
        StateEdited?.Invoke();
        Focus();
        row.BeginEdit();
    }

    protected override void OnNodeMouseDoubleClick(TreeNodeMouseClickEventArgs e)
    {
        base.OnNodeMouseDoubleClick(e);

        if (e.Button == MouseButtons.Left && e.Node is MachineStateNode { IsEditing: false } state &&
            state.Bounds.Contains(e.Location))
            state.BeginEdit();
    }

    protected override void OnBeforeLabelEdit(NodeLabelEditEventArgs e)
    {
        base.OnBeforeLabelEdit(e);
        e.CancelEdit = e.Node is not MachineStateNode;
    }

    protected override void OnAfterLabelEdit(NodeLabelEditEventArgs e)
    {
        base.OnAfterLabelEdit(e);
        e.CancelEdit = true;

        if (e.Node is not MachineStateNode state || e.Label is null || e.Label.Trim() == state.Text)
            return;

        state.Text = e.Label.Trim();
        state.UpdateNameHint();
        StateEdited?.Invoke();

        // End the native edit before moving its row. Keep keyboard focus on the same state.
        if (!IsHandleCreated || Disposing || IsDisposed)
            return;

        BeginInvoke(() =>
        {
            if (IsDisposed || state.TreeView != this || state.Parent is not { } root)
                return;

            int index = SortedIndex(root, state);

            if (state.Index != index)
            {
                bool selected = SelectedNode == state;
                state.Remove();
                root.Nodes.Insert(index, state);

                if (selected)
                    SelectedNode = state;
            }

            Invalidate();
        });
    }

    private static int SortedIndex(TreeNode root, MachineStateNode state) =>
        root.Nodes.OfType<MachineStateNode>().Count(other => other != state &&
            StringComparer.OrdinalIgnoreCase.Compare(other.Text, state.Text) < 0);

    private static void InsertState(TreeNode root, MachineStateNode state) =>
        root.Nodes.Insert(SortedIndex(root, state), state);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (SelectedNode is MachineStateNode state)
        {
            if (e.KeyData == Keys.F2)
            {
                state.BeginEdit();
                e.SuppressKeyPress = true;
            }
            else if (e.KeyData == Keys.F4 && _pickers.TryGetValue(state, out var picker))
            {
                picker.Focus();
                picker.DroppedDown = true;
                e.SuppressKeyPress = true;
            }
        }

        base.OnKeyDown(e);
    }
}
