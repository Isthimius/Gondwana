using System.ComponentModel;
using System.Runtime.InteropServices;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Navigation;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.WinForms.Panels;

internal sealed class DependencyExplorerPanel : UserControl
{
    private readonly TableLayoutPanel _queryHeader = new()
    {
        Dock = DockStyle.Top,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        ColumnCount = 3,
        RowCount = 2
    };

    private readonly Label _query = new() { AutoSize = true, Margin = Padding.Empty, UseMnemonic = false };
    private readonly Label _targetIcon = new() { Margin = new Padding(2, 0, 2, 0), Anchor = AnchorStyles.Top | AnchorStyles.Left };
    private readonly Label _target = new() { AutoSize = true, Margin = Padding.Empty, Anchor = AnchorStyles.Top | AnchorStyles.Left, UseMnemonic = false };
    private readonly Label _status = new() { Dock = DockStyle.Top, UseMnemonic = false };
    private readonly DependencyResultsTree _tree = new() { Dock = DockStyle.Fill, HideSelection = false, ShowNodeToolTips = true };
    private readonly ToolTip _tips = new();
    private readonly ContextMenuStrip _menu = new();

    private readonly ToolStripButton _memberScope = new("Selected Member")
    {
        Name = "DependencyScopeMember",
        ToolTipText = "Show references for the selected logical definition."
    };

    private readonly ToolStripButton _documentScope = new("Whole Document")
    {
        Name = "DependencyScopeDocument",
        ToolTipText = "Show references for every logical definition in this document."
    };

    internal event Action? RefreshRequested;
    internal event Action<bool>? ScopeRequested;
    internal event Action<ResourceAddress>? NavigateRequested;
    internal event Action<Control, ResourceAddress>? ResourceDragRequested;
    internal event Action<ResourceAddress, bool>? InspectRequested;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<bool> CanAcceptResourceDrop { get; set; } = () => true;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool? RequestedSection { get; set; }

    internal string Status => _target.Text.Length == 0
        ? _status.Text
        : $"{_query.Text}\nTarget: {_target.Text}\n{_status.Text}";

    internal DependencyExplorerPanel()
    {
        var bar = new ToolStrip { Dock = DockStyle.Top, GripStyle = ToolStripGripStyle.Hidden };
        ToolbarGlyphs.AddEditingButton(bar, "Refresh / Rescan", ToolbarGlyphs.EditingCommand.Analyze, (_, _) => RefreshRequested?.Invoke());
        bar.Items.Add(new ToolStripSeparator());
        bar.Items.Add(new ToolStripLabel("Query:"));
        bar.Items.Add(_memberScope);
        bar.Items.Add(_documentScope);
        _memberScope.Click += (_, _) => ScopeRequested?.Invoke(false);
        _documentScope.Click += (_, _) => ScopeRequested?.Invoke(true);
        SetScope(wholeDocument: true, memberAvailable: false, hasTarget: false);
        ToolbarGlyphs.SetEditingGlyph(_menu.Items.Add("Open Referenced Definition", null, (_, _) => OpenSelection()), ToolbarGlyphs.EditingCommand.Reference);

        foreach (var title in new[] { "Find References", "Show Dependencies", "Show Dependents" })
        {
            var item = _menu.Items.Add(
                title,
                null,
                (_, _) =>
                {
                    if (_tree.SelectedNode?.Tag is ResourceAddress address)
                        InspectRequested?.Invoke(address with { FieldPath = null }, title != "Show Dependencies");
                });

            ToolbarGlyphs.SetEditingGlyph(item, title == "Find References"
                ? ToolbarGlyphs.EditingCommand.Reference
                : ToolbarGlyphs.EditingCommand.Dependencies);
        }

        _menu.Opening += (_, e) => e.Cancel = _tree.SelectedNode?.Tag is not ResourceAddress;
        _tree.ContextMenuStrip = _menu;

        _tree.NodeMouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Right)
                _tree.SelectedNode = e.Node;
        };

        _tree.ItemDrag += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && e.Item is TreeNode { Tag: ResourceAddress address })
                ResourceDragRequested?.Invoke(_tree, address);
        };

        _tree.NodeMouseDoubleClick += (_, _) => OpenSelection();

        _tree.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                OpenSelection();
                e.Handled = true;
            }
        };

        var targetCaption = new Label { Text = "Target:", AutoSize = true, Margin = Padding.Empty, Anchor = AnchorStyles.Top | AnchorStyles.Left };
        _queryHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _queryHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _queryHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _queryHeader.Controls.Add(_query, 0, 0);
        _queryHeader.SetColumnSpan(_query, 3);
        _queryHeader.Controls.Add(targetCaption, 0, 1);
        _queryHeader.Controls.Add(_targetIcon, 1, 1);
        _queryHeader.Controls.Add(_target, 2, 1);
        NavigationSizing.Attach(_tree, CreateResourceImages);

        Controls.Add(_tree);
        Controls.Add(_status);
        Controls.Add(_queryHeader);
        Controls.Add(bar);

        // Accept drops on the results, status summary and toolbar as well as the
        // panel itself, including when there are no existing query results.
        foreach (var surface in new Control[] { this, _tree, _status, _queryHeader, _query, targetCaption, _targetIcon, _target, bar })
        {
            surface.AllowDrop = true;
            surface.DragEnter += PreviewResourceDrop;
            surface.DragOver += PreviewResourceDrop;
            surface.DragDrop += InspectResourceDrop;
        }

        // The scan summary can span more lines as the pane narrows or DPI/font size grows.
        _status.SizeChanged += (_, _) => UpdateStatusHeight();
        _status.FontChanged += (_, _) => UpdateStatusHeight();
        ToolingAppearance.Apply(this);
        SetStatus("Select a saved document, drop a file or resource here, or use Find References in the working directory.");
    }

    private void PreviewResourceDrop(object? sender, DragEventArgs e) =>
        e.Effect = DropAddress(e) is not null ? DragDropEffects.Copy : DragDropEffects.None;

    private void InspectResourceDrop(object? sender, DragEventArgs e)
    {
        e.Effect = DragDropEffects.None;

        if (DropAddress(e) is not { } address)
            return;

        // A query reads saved content and never needs the deferred assignment
        // picker for a frame, layer, or member. Preserve any explicit member.
        InspectRequested?.Invoke(address with { FieldPath = null }, false);
        e.Effect = DragDropEffects.Copy;
    }

    private ResourceAddress? DropAddress(DragEventArgs e)
    {
        if (!CanAcceptResourceDrop() || (e.AllowedEffect & DragDropEffects.Copy) == 0)
            return null;

        try
        {
            var address = e.Data is ConsoleResourceDrag physical
                ? physical.Address
                : ResourceDragData.Read(e.Data)?.Address;

            if (address is null && e.Data is ITypedDataObject typed &&
                typed.TryGetData<string[]>(DataFormats.FileDrop, autoConvert: false, out var paths) &&
                paths is { Length: 1 } && Path.IsPathFullyQualified(paths[0]))
                address = new(new AssetLocation(AssetImportPlan.InferType(paths[0]), paths[0]));

            return address is not null && File.Exists(address.Location.Path) ? address : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or
                                   NotSupportedException or InvalidOperationException or COMException)
        {
            return null;
        }
    }

    /// <summary>Updates the mutually exclusive query choices without issuing another query.</summary>
    internal void SetScope(bool wholeDocument, bool memberAvailable, bool hasTarget)
    {
        _memberScope.Enabled = hasTarget && memberAvailable;
        _documentScope.Enabled = hasTarget;
        _memberScope.Checked = hasTarget && memberAvailable && !wholeDocument;
        _documentScope.Checked = hasTarget && (wholeDocument || !memberAvailable);
    }

    private void OpenSelection()
    {
        if (_tree.SelectedNode?.Tag is ResourceAddress address)
            NavigateRequested?.Invoke(address);
    }

    internal void ClearResults() => _tree.Nodes.Clear();

    internal void SetStatus(string text, ResourceAddress? target = null, MessageSeverity severity = MessageSeverity.Normal)
    {
        _query.Text = target?.Member is { } member ? $"Query: Selected member '{member}'" : "Query: Whole document";
        _target.Text = target?.Location.ToString() ?? string.Empty;
        _targetIcon.ImageKey = target is null ? string.Empty : ResourceIconKey(target.Location);
        _queryHeader.Visible = target is not null;
        _status.Text = text;
        MessageColors.SetSeverity(_status, severity);
        _tips.SetToolTip(_target, _target.Text);
        _tips.SetToolTip(_status, Status);
        UpdateStatusHeight();
    }

    private void UpdateStatusHeight()
    {
        if (_status.ClientSize.Width <= 0)
            return;

        // Measure at the actual docked width so wrapped lines stay above the results tree.
        var height = _status.GetPreferredSize(new Size(_status.ClientSize.Width, 0)).Height + 2;

        if (_status.Height != height)
            _status.Height = height;
    }

    internal void ShowResults(ResourceAddress target, DefinitionReferenceDiscovery scan, bool dirty)
    {
        var selected = _tree.SelectedNode?.Tag as ResourceAddress;
        bool outsideDependency = false;
        _tree.BeginUpdate();

        try
        {
            _tree.Nodes.Clear();
            var query = new DefinitionReferenceQuery(scan);
            Add("Dependencies / Used By This Resource", query.Dependencies(target), outbound: true);
            Add("Referenced By / Dependents", query.Dependents(target), outbound: false);
            AddRequirements("Requires", query.Requires(target), outbound: true);
            AddRequirements("Required by", query.RequiredBy(target), outbound: false);
            var unresolvedDependencies = query.UnresolvedDependencies(target);
            var unresolvedDependents = query.UnresolvedDependents(target);

            if (unresolvedDependencies.Count > 0)
                Add("Unresolved dependencies — see scan diagnostics", unresolvedDependencies, outbound: true, severity: MessageSeverity.Error);

            if (unresolvedDependents.Count > 0)
                Add("Unresolved inbound references — see scan diagnostics", unresolvedDependents, outbound: false, severity: MessageSeverity.Error);

            var unknown = query.UnspecifiedDependents(target);

            if (unknown.Count > 0)
                Add("Physical references — logical member unspecified", unknown, outbound: false, severity: MessageSeverity.Warning);

            var remote = _tree.Nodes.Add("External URI references (not fetched or navigable)");

            foreach (var item in query.ExternalDependencies(target))
                remote.Nodes.Add($"{item.Uri} — {item.Source}");

            if (remote.Nodes.Count > 0)
                MessageColors.SetSeverity(remote, MessageSeverity.Info);

            var problems = _tree.Nodes.Add($"Scan diagnostics ({scan.Problems.Count})");
            var problemSeverity = MessageSeverity.Normal;

            foreach (var problem in scan.Problems)
            {
                var prefix = $"{problem.Kind}:";
                var detail = $"{problem.Source}: {problem.Message}";
                var node = problem.SourceResource is { } source
                    ? new DependencyResultsTree.DiagnosticNode(prefix, detail, ResourceIconKey(source.Location))
                    : new TreeNode($"{prefix} {detail}");

                node.ToolTipText = node.Text;
                var severity = problem.Kind is ReferenceProblemKind.Inaccessible or ReferenceProblemKind.Authentication
                    ? MessageSeverity.Warning
                    : MessageSeverity.Error;
                MessageColors.SetSeverity(node, severity);

                if (problemSeverity != MessageSeverity.Error)
                    problemSeverity = severity;

                if (problem.Reference is { } reference)
                    node.Tag = new ResourceAddress(reference.Document, reference.Member, reference.ReferencePath);

                problems.Nodes.Add(node);
            }

            MessageColors.SetSeverity(problems, problemSeverity);
            _tree.ExpandAll();

            if (RequestedSection is { } dependents)
            {
                _tree.SelectedNode = _tree.Nodes[dependents ? 1 : 0];
                _tree.SelectedNode.EnsureVisible();
                RequestedSection = null;
            }

            bool outsideScope = !scan.IsWithinScope(target.Location);
            bool clean = scan.IsComplete && !dirty && !outsideScope && !outsideDependency &&
                unresolvedDependencies.Count == 0 && unresolvedDependents.Count == 0 && unknown.Count == 0;

            SetStatus(
                $"Scan scope: {scan.Scope}\n" +
                (scan.IsCancelled ? "Cancelled — partial results." :
                    scan.IsComplete ? "Completed scan." :
                    "Incomplete scan — see diagnostics; absence is not proof of no references.") +
                " Saved content only; arbitrary C# references are not discovered. Remote URIs are not fetched." +
                (outsideScope
                    ? " Query target is outside this scope; its outbound references were not inspected."
                    : "") +
                (outsideDependency ? " Some dependencies are outside the inspected scope." : "") +
                (dirty ? " Open editors have unsaved changes not represented here." : ""),
                target,
                clean ? MessageSeverity.Success : MessageSeverity.Warning);
        }
        finally
        {
            _tree.EndUpdate();
        }

        _tree.QueueReflow();

        void AddRequirements(string title, IReadOnlyList<AssetPackRequirement> requirements, bool outbound)
        {
            if (requirements.Count == 0)
                return;

            var group = _tree.Nodes.Add($"{title} ({requirements.Count})");

            foreach (var requirement in requirements)
            {
                var consumer = requirement.Consumer;
                var provider = requirement.Requested;
                var address = new ResourceAddress(new AssetLocation(AssetTypes.Misc, outbound ? provider.Path : consumer.Path));
                var icon = ResourceIconKey(address.Location);
                var text = $"{consumer.Id} {consumer.Version} requires {provider.Id} {provider.Version} — " +
                    $"{requirement.Status} — {provider.Path}" + (outbound ? "" : $" (from {consumer.Path})");
                var node = group.Nodes.Add(string.Empty, text, icon, icon);
                node.ToolTipText = text;

                if (!outbound || requirement.Found is not null || requirement.Problem == ReferenceProblemKind.Authentication)
                {
                    node.Tag = address;

                    if (address == selected)
                        _tree.SelectedNode = node;
                }

                if (requirement.Problem is { } problem)
                    MessageColors.SetSeverity(node, problem is ReferenceProblemKind.Authentication or ReferenceProblemKind.Inaccessible
                        ? MessageSeverity.Warning
                        : MessageSeverity.Error);
            }
        }

        void Add(
            string title,
            IReadOnlyList<DefinitionReference> references,
            bool outbound,
            MessageSeverity severity = MessageSeverity.Normal)
        {
            var root = _tree.Nodes.Add($"{title} ({references.Count})");
            MessageColors.SetSeverity(root, severity);

            foreach (var group in references.GroupBy(r => new ResourceAddress(outbound ? r.Target : r.Document)))
            {
                var icon = ResourceIconKey(group.Key.Location);
                var parent = root.Nodes.Add(string.Empty, group.Key.ToString(), icon, icon);
                parent.ToolTipText = parent.Text;
                bool outside = outbound && !scan.IsWithinScope(group.Key.Location);
                outsideDependency |= outside;
                var emphasis = outside && severity == MessageSeverity.Normal ? MessageSeverity.Warning : severity;

                if (emphasis != MessageSeverity.Normal)
                    MessageColors.SetSeverity(parent, emphasis);

                foreach (var reference in group)
                {
                    var address = outbound
                        ? new ResourceAddress(reference.Target, reference.Selector)
                        : new ResourceAddress(reference.Document, reference.Member, reference.ReferencePath);

                    var text = $"{address} — {reference.ReferencePath}" +
                               (outside ? " [outside inspected scope]" : "");

                    var node = parent.Nodes.Add(string.Empty, text, icon, icon);
                    node.Tag = address;
                    node.ToolTipText = text;

                    if (emphasis != MessageSeverity.Normal)
                        MessageColors.SetSeverity(node, emphasis);

                    if (address == selected)
                        _tree.SelectedNode = node;
                }
            }
        }
    }

    private static string ResourceIconKey(AssetLocation location) =>
        location.AssetType == AssetTypes.Misc && location.AssetEntryName is null && AssetArchiveFormat.IsArchive(location.Path)
            ? ToolingIconResources.GafFileName
            : AssetTypeIcons.FileName(location.AssetType);

    private ImageList CreateResourceImages(int pixels)
    {
        var images = new ImageList { ImageSize = new Size(pixels, pixels), ColorDepth = ColorDepth.Depth32Bit };

        try
        {
            // TreeView uses its first image for nodes without a key, including section headings.
            using var blank = new Bitmap(pixels, pixels);
            images.Images.Add(blank);
            _ = images.Handle;

            var files = Enum.GetValues<AssetTypes>().Select(AssetTypeIcons.FileName)
                .Append(ToolingIconResources.GafFileName).Distinct();

            foreach (var file in files)
            {
                using var bitmap = ToolingIconResources.CreateBitmap(IconProvider.Icons8, file, pixels);
                images.Images.Add(file, bitmap);
            }

            _targetIcon.ImageList = images;
            _targetIcon.Size = images.ImageSize;
            return images;
        }
        catch
        {
            images.Dispose();
            throw;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _menu.Dispose();
            _tips.Dispose();
        }

        base.Dispose(disposing);
    }
}
