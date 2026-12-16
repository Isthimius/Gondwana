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

internal abstract class MachineRowNode : TreeNode
{
    internal string LastSyncedName { get; set; }
    internal abstract string PickerName { get; }

    protected MachineRowNode(string name, string imageKey) : base(name)
    {
        Name = LastSyncedName = name;
        ImageKey = SelectedImageKey = imageKey;
        UpdateNameHint();
    }

    internal void UpdateNameHint() => ToolTipText = $"{Text} · Double-click or press F2 to rename.";
}

internal sealed class MachineParameterNode(string name, AnimationParameterKind kind) : MachineRowNode(name, "parameter")
{
    internal AnimationParameterKind Kind { get; set; } = kind;
    internal override string PickerName => $"Type for {Text}";
}

// Name identifies the applied state while Text holds the editable draft.
internal sealed class MachineStateNode(string name, string? cycleKey) : MachineRowNode(name, "state")
{
    internal string? CycleKey { get; set; } = cycleKey;
    internal override string PickerName => $"Cycle (optional) for {Text}";

    internal static MachineStateNode? Find(MachineRootNode root, string? name) =>
        root.States.Nodes.OfType<MachineStateNode>().FirstOrDefault(row => StringComparer.OrdinalIgnoreCase.Equals(row.Name, name));

    internal static IEnumerable<string> TransitionOnlyClips(AnimationStateMachineDefinition machine) =>
        machine.Transitions.SelectMany(edge => edge.AnimationKeys)
            .Except(machine.States.Select(state => state.AnimationKey).OfType<string>(), StringComparer.OrdinalIgnoreCase);
}

/// <summary>Places a cycle or type selector alongside each visible editable row.</summary>
internal sealed class MachineStateTree : TreeView
{
    private readonly Dictionary<MachineRowNode, ComboBox> _pickers = [];
    private readonly Panel _divider = new()
    {
        AccessibleName = "Name column width",
        AccessibleDescription = "Drag to resize, or use Ctrl+Left and Ctrl+Right in the tree.",
        Cursor = Cursors.VSplit
    };
    private string[] _cycles = [];
    private double _nameFraction = 0.5;
    private int _dragOffset;
    private bool _layingOut;
    private bool _loadingChoices;
    internal event Action? MappingEdited;
    internal event Action? DefinitionsEdited;

    internal MachineStateTree()
    {
        _divider.Paint += (_, e) =>
        {
            int x = _divider.Width / 2;
            using var pen = new Pen(ToolingAppearance.Palette.Border);
            e.Graphics.DrawLine(pen, x, 0, x, _divider.Height);
        };
        _divider.MouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                _dragOffset = e.X;
                _divider.Capture = true;
            }
        };
        _divider.MouseMove += (_, e) =>
        {
            if (_divider.Capture && e.Button == MouseButtons.Left)
                SetNameWidth(_divider.Left + e.X - _dragOffset);
        };
        _divider.MouseUp += (_, _) => _divider.Capture = false;
        Controls.Add(_divider);
        Resize += (_, _) => Invalidate();
    }

    private void SetNameWidth(int width)
    {
        if (ClientSize.Width > 0)
        {
            _nameFraction = (double)ClampNameWidth(width) / ClientSize.Width;
            Invalidate();
        }
    }

    private int ClampNameWidth(int width)
    {
        int maximum = Math.Max(0, ClientSize.Width - LogicalToDeviceUnits(64));
        return Math.Clamp(width, Math.Min(LogicalToDeviceUnits(40), maximum), maximum);
    }

    internal void SetCycles(IEnumerable<string> keys)
    {
        var choices = keys.Prepend("").ToArray();

        if (_cycles.SequenceEqual(choices))
            return;

        _cycles = choices;

        foreach (var (row, picker) in _pickers)
        {
            if (row is MachineStateNode)
                LoadChoices(row, picker);
        }
    }

    private void LoadChoices(MachineRowNode row, ComboBox picker)
    {
        _loadingChoices = true;

        try
        {
            if (row is MachineParameterNode parameter)
            {
                MachineEditorFields.Choices(picker, Enum.GetNames<AnimationParameterKind>(), parameter.Kind.ToString());
            }
            else if (row is MachineStateNode state)
            {
                string current = state.CycleKey ?? "";
                MachineEditorFields.Choices(picker, _cycles.Append(current), current);
            }
        }
        finally
        {
            _loadingChoices = false;
        }
    }

    private ComboBox CreatePicker(MachineRowNode row)
    {
        var picker = MachineEditorFields.Selector(row.PickerName);
        picker.DrawMode = System.Windows.Forms.DrawMode.OwnerDrawFixed;
        picker.DrawItem += (_, e) =>
        {
            string? icon = row is MachineParameterNode
                ? (e.Index < 0 ? picker.SelectedItem : picker.Items[e.Index]) as string
                : "animation";
            ToolingAppearance.DrawComboItemWithIcon(picker, e, ImageList, icon);
        };
        LoadChoices(row, picker);
        picker.Enter += (_, _) => SelectedNode = row;
        picker.DropDown += (_, _) =>
        {
            SelectedNode = row;

            if (SelectedNode != row)
                picker.DroppedDown = false;
        };
        picker.SelectedIndexChanged += (_, _) =>
        {
            if (_loadingChoices)
                return;

            SelectedNode = row;

            if (SelectedNode != row)
            {
                LoadChoices(row, picker);
                return;
            }

            if (row is MachineParameterNode parameter)
            {
                if (!Enum.TryParse<AnimationParameterKind>(picker.SelectedItem as string, out var kind) || !Enum.IsDefined(kind))
                {
                    LoadChoices(parameter, picker);
                    return;
                }

                parameter.Kind = kind;
                DefinitionsEdited?.Invoke();
            }
            else if (row is MachineStateNode state)
            {
                state.CycleKey = picker.SelectedItem is string { Length: > 0 } key ? key : null;
                MappingEdited?.Invoke();
            }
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
            var visible = new HashSet<MachineRowNode>();
            var dividerBounds = new Rectangle(ClampNameWidth((int)(ClientSize.Width * _nameFraction)), 0,
                LogicalToDeviceUnits(6), ClientSize.Height);

            if (_divider.Bounds != dividerBounds)
                _divider.Bounds = dividerBounds;

            int left = dividerBounds.Right;
            int width = Math.Max(1, ClientSize.Width - left - LogicalToDeviceUnits(3));

            var node = TopNode;
            int count = VisibleCount + 1;

            for (int index = 0; index < count && node is not null; index++, node = node.NextVisibleNode)
            {
                var bounds = node.Bounds;

                if (bounds.IsEmpty || bounds.Top >= ClientSize.Height)
                    break;

                if (node is not MachineRowNode state)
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

                string accessibleName = state.PickerName;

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

    internal void AddRow(TreeNode group)
    {
        var names = group.Nodes.OfType<MachineRowNode>().Select(node => node.Text).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool parameter = group == MachineRootNode.Of(group)?.Parameters;
        string prefix = parameter ? "Parameter" : "State";
        string name = prefix;

        for (int suffix = 2; names.Contains(name); suffix++)
            name = $"{prefix} {suffix}";

        MachineRowNode row = parameter ? new MachineParameterNode(name, AnimationParameterKind.Boolean) : new MachineStateNode(name, null);
        group.Nodes.Insert(SortedIndex(group, row), row);
        group.Expand();
        SelectedNode = row;
        row.EnsureVisible();
        DefinitionsEdited?.Invoke();
        Focus();
        row.BeginEdit();
    }

    protected override void OnNodeMouseDoubleClick(TreeNodeMouseClickEventArgs e)
    {
        base.OnNodeMouseDoubleClick(e);

        if (e.Button == MouseButtons.Left && e.Node is MachineRowNode { IsEditing: false } state &&
            state.Bounds.Contains(e.Location))
            state.BeginEdit();
    }

    protected override void OnBeforeLabelEdit(NodeLabelEditEventArgs e)
    {
        base.OnBeforeLabelEdit(e);
        e.CancelEdit = e.Node is not MachineRowNode;
    }

    protected override void OnAfterLabelEdit(NodeLabelEditEventArgs e)
    {
        base.OnAfterLabelEdit(e);
        e.CancelEdit = true;

        if (e.Node is not MachineRowNode state || e.Label is null || e.Label.Trim() == state.Text)
            return;

        state.Text = e.Label.Trim();

        if (state is MachineParameterNode)
            state.Name = state.Text;

        state.UpdateNameHint();
        DefinitionsEdited?.Invoke();

        // End the native edit before moving its row. Keep keyboard focus on the same row.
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

    private static int SortedIndex(TreeNode root, MachineRowNode state) =>
        root.Nodes.OfType<MachineRowNode>().Count(other => other != state &&
            StringComparer.OrdinalIgnoreCase.Compare(other.Text, state.Text) < 0);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Modifiers == Keys.Control && e.KeyCode is Keys.Left or Keys.Right)
        {
            SetNameWidth(_divider.Left + LogicalToDeviceUnits(e.KeyCode == Keys.Left ? -8 : 8));
            e.SuppressKeyPress = true;
        }
        else if (SelectedNode is MachineRowNode state)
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
