using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Sprites.Editing;

namespace Gondwana.Tooling.Studio.Sprites.WinForms;

public sealed partial class SpriteEditorControl
{
    private sealed record MachinePreview(AnimationStateMachineDefinition Machine, Dictionary<string, AnimationDefinition> Cycles);
    private readonly Dictionary<string, MachinePreview> _machines = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<AnimationDefinition, List<SpriteTilesheetSource>> _machineSheets = [];
    private readonly Label _stateCaption = new() { Dock = DockStyle.Bottom, AutoSize = true, Visible = false };

    private void LoadMachinePreviews()
    {
        var resolver = new AuthoringResourceResolver(_packages);
        foreach (var reference in Document.Definition.AnimationSources.Where(s => s.IsStateMachine))
            TryLoad(() =>
            {
                var source = StateMachineSource.From(reference, Document.BaseDirectory);
                var document = resolver.LoadAnimationDocument(source.Resource);
                var matches = document.StateMachines.Where(m => StringComparer.OrdinalIgnoreCase.Equals(m.Key, source.Key)).ToArray();
                if (matches.Length != 1)
                    throw new InvalidDataException($"Expected one machine '{source.Key}' in {source.Resource.Path}, found {matches.Length}.");
                var machine = matches[0];
                var cycles = new Dictionary<string, AnimationDefinition>(StringComparer.OrdinalIgnoreCase);
                _machines.Add(machine.Key, new(machine, cycles));
                foreach (var key in machine.States.Select(s => s.AnimationKey).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
                    TryLoad(() =>
                    {
                        var candidates = document.Definitions.Where(c => StringComparer.OrdinalIgnoreCase.Equals(c.Key, key)).Select(_ => source.Resource)
                            .Concat(document.AnimationSources.Where(s => StringComparer.OrdinalIgnoreCase.Equals(s.AnimationKey, key))
                                .Select(s => AuthoringResourceResolver.AnimationSource(s, source.Resource.BaseDirectory))).ToArray();
                        if (candidates.Length == 0 && PropertyAnimation(key) is { } existing)
                        {
                            cycles.Add(key, existing);
                            return;
                        }
                        if (candidates.Length != 1)
                            throw new InvalidDataException($"Machine '{machine.Key}' has {candidates.Length} sources for cycle '{key}'.");
                        var resource = candidates[0];
                        var clip = resource == source.Resource ? document.Definitions.Single(c => StringComparer.OrdinalIgnoreCase.Equals(c.Key, key)) :
                            resolver.LoadAnimation(resource, key);
                        cycles.Add(key, clip);
                        var sheets = new List<SpriteTilesheetSource>();
                        _machineSheets.Add(clip, sheets);
                        foreach (var sheet in clip.TilesheetSources)
                            TryLoad(() => sheets.Add(SpriteTilesheetSource.LoadResource(
                                AuthoringResourceResolver.TilesheetSource(sheet, resource.BaseDirectory), sheet.Tilesheet, _packages)), reference);
                    }, reference);
            }, reference);
    }
}
