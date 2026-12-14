using Gondwana.Drawing.Animation;
using Gondwana.Tooling.Studio.Shared.WinForms;
using static Gondwana.Tooling.Studio.Animations.WinForms.MachineEditorFields;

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

    private void ShowMachines()
    {
        using var manager = new Form { Text = "State machines", Size = new Size(650, 390), StartPosition = FormStartPosition.CenterParent };
        var list = new ListBox { Dock = DockStyle.Fill, AccessibleName = "State machines", DisplayMember = nameof(AnimationStateMachineDefinition.Key) };
        var edit = Button("Edit…", () => Edit(list.SelectedItem as AnimationStateMachineDefinition));
        var remove = Button("Remove", () =>
        {
            if (list.SelectedItem is AnimationStateMachineDefinition machine && Document.RemoveMachine(machine))
                RefreshList(null);
        });
        var preview = Button("Preview…", () =>
        {
            if (list.SelectedItem is not AnimationStateMachineDefinition machine)
                return;
            var cycles = MachineCycles();
            var issues = Gondwana.Drawing.Animation.GANI.AnimationDefinitionSerializer.Instance.ValidateDocument(new() { StateMachines = [machine] })
                .Concat(MachineCycleIssues(machine, cycles)).ToArray();
            if (issues.Length > 0)
            {
                MessageBox.Show(manager, string.Join(Environment.NewLine, issues), "Cannot preview machine");
                return;
            }
            using var player = new MachinePreviewDialog(machine, cycles, _packages, frame => ResolveFramePreview(frame));
            player.ShowDialog(manager);
        });
        list.SelectedIndexChanged += (_, _) =>
        {
            preview.Enabled = edit.Enabled = list.SelectedIndex >= 0;
            remove.Enabled = edit.Enabled && (Document.Definitions.Count > 0 || Document.StateMachines.Count > 1);
        };
        list.DoubleClick += (_, _) => edit.PerformClick();
        manager.Controls.Add(list);
        manager.Controls.Add(Bar(Button("Add…", () => Edit(null)), edit, remove, preview));
        edit.Enabled = remove.Enabled = preview.Enabled = false;
        RefreshList(null);
        ToolingAppearance.Apply(manager);
        manager.ShowDialog(this);

        void RefreshList(string? key)
        {
            list.Items.Clear();
            list.Items.AddRange(Document.StateMachines.Cast<object>().ToArray());
            if (list.Items.Count > 0)
                list.SelectedItem = Document.StateMachines.FirstOrDefault(m => m.Key == key) ?? Document.StateMachines[0];
        }

        void Edit(AnimationStateMachineDefinition? original)
        {
            var seed = original ?? new AnimationStateMachineDefinition { Key = "movement", DefaultState = "Idle", States = [new() { Name = "Idle" }] };
            using var dialog = new MachineEditorDialog(seed, MachineCycles().Values.Select(c => c.Definition).ToArray(), result =>
            {
                Document.ApplyMachine(original, result);
                RefreshList(result.Key);
            });
            dialog.ShowDialog(manager);
        }
    }
}
