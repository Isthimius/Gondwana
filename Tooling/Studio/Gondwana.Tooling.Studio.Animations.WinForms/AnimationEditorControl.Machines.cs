using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;

namespace Gondwana.Tooling.Studio.Animations.WinForms;

public sealed partial class AnimationEditorControl
{
    private Dictionary<string, MachineCycle> MachineCycles()
    {
        var candidates = Document.Definitions.Select(c => (c.Key, Cycle: (MachineCycle?)new MachineCycle(c, Document.BaseDirectory)))
            .Concat(_animationSources.Select(source => (source.Reference.AnimationKey,
                source.Definition is { } cycle && source.Resource is { } resource ? new MachineCycle(cycle, resource.BaseDirectory) : null)));
        return candidates.GroupBy(item => item.Item1, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() == 1 && group.First().Item2 is not null)
            .ToDictionary(group => group.Key, group => group.First().Item2!, StringComparer.OrdinalIgnoreCase);
    }

    private static IEnumerable<string> MachineCycleIssues(AnimationStateMachineDefinition machine, Dictionary<string, MachineCycle> cycles)
    {
        foreach (var key in machine.States.Select(s => s.AnimationKey).OfType<string>()
            .Concat(machine.Transitions.SelectMany(t => t.AnimationKeys)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!cycles.TryGetValue(key, out var clip) || clip.Definition.Frames.Count == 0)
                yield return $"Machine '{machine.Key}' cannot preview cycle '{key}'. Choose a unique, non-empty cycle or add its GANI source.";
        }

        foreach (var key in machine.Transitions.SelectMany(t => t.AnimationKeys).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!cycles.TryGetValue(key, out var clip))
                continue;
            if (clip.Definition.CycleType != CycleType.Simple)
                yield return $"Transition clip '{key}' on '{machine.Key}' must be a Simple cycle.";
            for (int i = 0; i < clip.Definition.Frames.Count; i++)
            {
                double seconds = clip.Definition.Frames[i].DurationSeconds ?? clip.Definition.ThrottleTime;
                if (!AnimationTransitionDefinition.IsPlayableDuration(seconds))
                    yield return $"Transition clip '{key}', frame {i + 1} on '{machine.Key}' needs a positive playable duration.";
            }
        }
    }

    private readonly ListBox _machineList = new()
    {
        Dock = DockStyle.Fill,
        AccessibleName = "State machines",
        DisplayMember = nameof(AnimationStateMachineDefinition.Key)
    };

    private ToolStripButton _editMachine = null!;
    private ToolStripButton _removeMachine = null!;
    private ToolStripButton _previewMachine = null!;

    private ToolStrip BuildMachineToolbar()
    {
        var bar = new PaneToolStrip("GaniStateMachinesToolbar");
        bar.AddCommand("Add…", ToolbarGlyphs.EditingCommand.Add, (_, _) => EditMachine(null), showText: true);
        _editMachine = bar.AddCommand("Edit…", ToolbarGlyphs.EditingCommand.Rename, (_, _) =>
        {
            if (_machineList.SelectedItem is AnimationStateMachineDefinition machine)
                EditMachine(machine);
        }, showText: true);
        _removeMachine = bar.AddCommand("Remove", ToolbarGlyphs.EditingCommand.Remove, (_, _) =>
        {
            if (_machineList.SelectedItem is AnimationStateMachineDefinition machine && Document.RemoveMachine(machine))
                RefreshMachineList();
        }, showText: true);
        _previewMachine = bar.AddCommand("Preview…", ToolbarGlyphs.EditingCommand.Play, (_, _) => PreviewMachine(), showText: true);
        _machineList.DoubleClick += (_, _) => _editMachine.PerformClick();
        _machineList.SelectedIndexChanged += (_, _) => UpdateMachineCommands();
        RefreshMachineList();
        return bar;
    }

    private void RefreshMachineList(AnimationStateMachineDefinition? preferred = null)
    {
        var machines = Document.StateMachines;

        if (!_machineList.Items.Cast<AnimationStateMachineDefinition>().SequenceEqual(machines))
        {
            var selected = preferred ?? _machineList.SelectedItem;
            int index = _machineList.SelectedIndex;
            _machineList.BeginUpdate();

            try
            {
                _machineList.Items.Clear();
                _machineList.Items.AddRange(machines.Cast<object>().ToArray());

                if (selected is not null && _machineList.Items.Contains(selected))
                    _machineList.SelectedItem = selected;
                else if (machines.Count > 0)
                    _machineList.SelectedIndex = Math.Clamp(index, 0, machines.Count - 1);
            }
            finally
            {
                _machineList.EndUpdate();
            }
        }

        UpdateMachineCommands();
    }

    private void UpdateMachineCommands()
    {
        bool selected = _machineList.SelectedIndex >= 0;
        _editMachine.Enabled = selected;
        _previewMachine.Enabled = selected;
        _removeMachine.Enabled = selected && (Document.Definitions.Count > 0 || Document.StateMachines.Count > 1);
    }

    private void EditMachine(AnimationStateMachineDefinition? original)
    {
        var seed = original ?? new AnimationStateMachineDefinition
        {
            Key = "movement",
            DefaultState = "Idle",
            States = [new() { Name = "Idle" }]
        };
        using var dialog = new MachineEditorDialog(seed, MachineCycles().Values.Select(c => c.Definition).ToArray(), result =>
        {
            Document.ApplyMachine(original, result);
            RefreshMachineList(result);
        });
        dialog.ShowDialog(this);
    }

    private void PreviewMachine()
    {
        if (_machineList.SelectedItem is not AnimationStateMachineDefinition machine)
            return;

        var cycles = MachineCycles();
        var issues = AnimationDefinitionSerializer.Instance.ValidateDocument(new() { StateMachines = [machine] })
            .Concat(MachineCycleIssues(machine, cycles)).ToArray();

        if (issues.Length > 0)
        {
            MessageBox.Show(this, string.Join(Environment.NewLine, issues), "Cannot preview machine");
            return;
        }

        using var player = new MachinePreviewDialog(machine, cycles, _packages, frame => ResolveFramePreview(frame));
        player.ShowDialog(this);
    }
}
