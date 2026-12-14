using Gondwana.Assets;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

internal sealed record SpriteStateSelection(string? MachineKey, bool InheritMachine, List<string>? LocalNames, string? Initial, bool InheritInitial);

/// <summary>Edits an initial state with the same source identity and inheritance rules in both hosts.</summary>
internal sealed class SpriteStateDialog : Form
{
    private readonly ComboBox _machine = Picker("Machine");
    private readonly ComboBox _initial = Picker("Initial state");
    private readonly TextBox _names = new() { Multiline = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, AccessibleName = "Valid states" };
    private readonly CheckBox _inheritNames = new() { Text = "Inherit local states", AutoSize = true };
    private readonly Label _message = new() { AutoSize = true, MaximumSize = new Size(560, 0) };
    private readonly Dictionary<StateMachineSource, string[]> _members = [];
    private readonly SpriteConfigurationDefinition _defaults;
    private readonly bool _placement;
    private readonly AuthoringResourceResolver _resolver;
    private bool _refreshing;
    private readonly record struct Option(string Label)
    {
        public override string ToString() => Label;
    }
    private static readonly Option Inherit = new("Inherit from template");
    private static readonly Option Local = new("Local states");
    private static readonly Option Default = new("Use default state");

    internal StateMachineSource? Source => _machine.SelectedItem as StateMachineSource;
    internal bool InheritMachine => Equals(_machine.SelectedItem, Inherit);
    internal bool InheritInitial => Equals(_initial.SelectedItem, Inherit);
    internal string? Initial => _initial.SelectedItem as string;
    internal SpriteStateSelection Selection => new(Source?.Key, InheritMachine, LocalNames, Initial, InheritInitial);
    internal List<string>? LocalNames => _names.ReadOnly ? null : [.. Names()];

    internal SpriteStateDialog(AssetPackageCatalog packages, string directory, IEnumerable<StateMachineSource> sources,
        SpriteConfigurationDefinition defaults, SpriteOverrideDefinition? overrides = null, bool placement = false)
    {
        _defaults = defaults;
        _placement = placement;
        _resolver = new(packages);
        Text = placement ? "Sprite placement states" : "Sprite template states";
        Size = new Size(670, 510);
        StartPosition = FormStartPosition.CenterParent;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(9), ColumnCount = 1, RowCount = 9 };
        for (int i = 0; i < layout.RowCount; i++)
            layout.RowStyles.Add(i == 4 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var files = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        files.Controls.Add(MakeButton("Choose GANI…", () =>
        {
            using var open = new OpenFileDialog { Filter = "Animation definitions|*.gani", InitialDirectory = directory };
            if (open.ShowDialog(this) == DialogResult.OK)
                AddFile(new(open.FileName, AssetTypes.AnimationDefinition), null);
        }));
        files.Controls.Add(MakeButton("Choose from GAF…", () => PackedResourcePicker.PickAndApply(this, packages,
            directory, AssetTypes.AnimationDefinition, result => AddFile(result.Resource, result.Member), stateMachines: true)));
        var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        var ok = MakeButton("Apply", Apply);
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        footer.Controls.AddRange([cancel, ok]);
        layout.Controls.Add(new Label { Text = "State machine", AutoSize = true });
        layout.Controls.Add(_machine);
        layout.Controls.Add(files);
        var namesHeader = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        namesHeader.Controls.AddRange([new Label { Text = "Valid states (one per line)", AutoSize = true }, _inheritNames]);
        layout.Controls.Add(namesHeader);
        layout.Controls.Add(_names);
        layout.Controls.Add(new Label { Text = "Initial state", AutoSize = true });
        layout.Controls.Add(_initial);
        layout.Controls.Add(_message);
        layout.Controls.Add(footer);
        Controls.Add(layout);
        CancelButton = cancel;
        AcceptButton = ok;
        if (placement)
            _machine.Items.Add(Inherit);
        _machine.Items.Add(Local);
        _machine.Items.AddRange(sources.Distinct().Cast<object>().ToArray());
        string? key = placement ? overrides?.AnimationStateMachineKey : defaults.AnimationStateMachineKey;
        _machine.SelectedItem = placement && overrides?.AnimationStateMachineKeySpecified != true ? (object)Inherit : key is null ? Local :
            UniqueSource(key) ?? (object)AddMissing(key);
        _inheritNames.Visible = placement;
        _inheritNames.Checked = placement && overrides?.ValidStates is null;
        _names.Lines = (overrides?.ValidStates ?? defaults.ValidStates ?? []).ToArray();
        RefreshFields();
        _initial.SelectedItem = placement && overrides?.CurrentStateSpecified != true ? (object)Inherit :
            (placement ? overrides?.CurrentState : defaults.CurrentState) is { } current ? FindInitial(current) : Default;
        _machine.SelectedIndexChanged += (_, _) => RefreshFields();
        _inheritNames.CheckedChanged += (_, _) => RefreshFields();
        _names.TextChanged += (_, _) => { if (!_refreshing) RefreshInitial(); };
        ToolingAppearance.Apply(this);

        Option AddMissing(string name)
        {
            var option = new Option($"Unresolved machine '{name}'");
            _machine.Items.Add(option);
            return option;
        }

        void AddFile(AuthoringResource resource, string? requested)
        {
            var document = _resolver.LoadAnimationDocument(resource);
            var choices = document.StateMachines.Where(m => requested is null || Same(m.Key, requested)).ToList();
            if (choices.Count == 0 || (requested is not null && choices.Count != 1))
                throw new InvalidDataException("Select a GANI containing the requested machine.");
            foreach (var machine in choices)
            {
                var source = new StateMachineSource(machine.Key, resource);
                if (!_machine.Items.Contains(source))
                    _machine.Items.Add(source);
                _members[source] = machine.States.Select(s => s.Name).ToArray();
            }
            _machine.SelectedItem = new StateMachineSource(choices[0].Key, resource);
            RefreshFields();
        }
    }

    private static ComboBox Picker(string name) => new() { AccessibleName = name, Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    private static bool Same(string? a, string? b) => StringComparer.OrdinalIgnoreCase.Equals(a, b);
    private IEnumerable<string> Names() => _names.Lines.Select(s => s.Trim()).Where(s => s.Length > 0);

    private Button MakeButton(string text, Action action)
    {
        var button = new Button { Text = text, AutoSize = true };
        button.Click += (_, _) =>
        {
            try
            { action(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { _message.Text = ex.Message; }
        };
        return button;
    }

    private object FindInitial(string name)
    {
        var match = _initial.Items.OfType<string>().FirstOrDefault(s => Same(s, name));
        if (match is not null)
            return match;
        _initial.Items.Add(name);
        return name;
    }

    private StateMachineSource? UniqueSource(string key)
    {
        var matches = _machine.Items.OfType<StateMachineSource>().Where(s => Same(s.Key, key)).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    private StateMachineSource? EffectiveSource() => InheritMachine && _defaults.AnimationStateMachineKey is { } key
        ? UniqueSource(key)
        : Source;

    private string[]? _localDraft;
    private void RefreshFields()
    {
        _refreshing = true;
        if (!_names.ReadOnly)
            _localDraft = _names.Lines;
        var source = EffectiveSource();
        bool bound = source is not null || InheritMachine && _defaults.AnimationStateMachineKey is not null;
        bool unresolved = source is null && !Equals(_machine.SelectedItem, Local) && !InheritMachine || bound && source is null;
        _inheritNames.Enabled = !bound && !unresolved;
        _names.ReadOnly = bound || unresolved || _placement && _inheritNames.Checked;
        _message.Text = unresolved ? "The machine source is missing. Choose its GANI to restore the binding." : "";
        try
        {
            if (source is not null && !_members.ContainsKey(source))
            {
                var machine = _resolver.LoadAnimationDocument(source.Resource).StateMachines.Single(m => Same(m.Key, source.Key));
                _members[source] = machine.States.Select(s => s.Name).ToArray();
            }
            _names.Lines = source is not null ? _members[source] : unresolved ? [] :
                _names.ReadOnly ? (InheritMachine || _defaults.AnimationStateMachineKey is null ? (_defaults.ValidStates ?? []).ToArray() : []) :
                _localDraft ?? [];
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _names.Lines = [];
            _message.Text = ex.Message;
        }
        finally { _refreshing = false; }
        RefreshInitial();
    }

    private void RefreshInitial()
    {
        object? previous = _initial.SelectedItem;
        _initial.Items.Clear();
        if (_placement)
            _initial.Items.Add(Inherit);
        _initial.Items.Add(Default);
        _initial.Items.AddRange(Names().Distinct(StringComparer.OrdinalIgnoreCase).Cast<object>().ToArray());
        _initial.SelectedItem = previous is string name ? FindInitial(name) : previous ?? (_placement ? Inherit : Default);
    }

    private void Apply()
    {
        if ((_names.ReadOnly && EffectiveSource() is { } s && !_members.ContainsKey(s)) ||
            (InheritMachine && _defaults.AnimationStateMachineKey is not null && EffectiveSource() is null) ||
            (!InheritMachine && Source is null && !Equals(_machine.SelectedItem, Local)))
            throw new InvalidDataException("Choose a resolvable machine or local states.");
        var names = Names().ToArray();
        if (names.Length != names.Distinct(StringComparer.OrdinalIgnoreCase).Count())
            throw new InvalidDataException("State names must be unique.");
        if (Initial is { } name && !names.Contains(name, StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException($"Choose a valid initial state. '{name}' is no longer available.");
        DialogResult = DialogResult.OK;
    }
}
