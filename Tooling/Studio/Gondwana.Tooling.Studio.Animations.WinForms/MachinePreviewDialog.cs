using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Tilesheets.Sources;
using static Gondwana.Tooling.Studio.Animations.WinForms.MachineEditorFields;

namespace Gondwana.Tooling.Studio.Animations.WinForms;

internal sealed record MachineCycle(AnimationDefinition Definition, string Directory);

internal sealed class MachinePreviewDialog : Form
{
    private readonly AnimationStateMachineDefinition _machine;
    private readonly IReadOnlyDictionary<string, MachineCycle> _cycles;
    private readonly AssetPackageCatalog _packages;
    private readonly Func<AnimationFrameDefinition, FramePreview?> _fallback;
    private readonly Dictionary<ResourceAddress, TilesheetSource> _sheets = [];
    private readonly AnimationPreviewControl _preview = new() { Dock = DockStyle.Fill };
    private readonly ComboBox _states = Selector("Preview state");
    private readonly Label _status = Label("");
    private readonly Queue<string> _pending = new();
    private readonly Dictionary<string, double> _inputs = new(StringComparer.OrdinalIgnoreCase);
    private bool _transitionClip;
    private bool _stateCycleEnded;
    private readonly System.Windows.Forms.Timer _automatic = new() { Interval = 30 };
    private string _current;
    private int _generation;

    internal MachinePreviewDialog(AnimationStateMachineDefinition machine, IReadOnlyDictionary<string, MachineCycle> cycles,
        AssetPackageCatalog packages, Func<AnimationFrameDefinition, FramePreview?> fallback)
    {
        _machine = machine;
        _cycles = cycles;
        _packages = packages;
        _fallback = fallback;
        _current = machine.DefaultState;
        Text = $"Preview — {machine.Key}";
        Size = new Size(760, 480);
        StartPosition = FormStartPosition.CenterParent;
        var stateBar = Bar(Label("State"), _states, Button("Set state", () =>
        {
            if (_states.SelectedItem is string name)
                SelectState(name);
        }), _status);
        Choices(_states, machine.States.Select(state => state.Name), _current);
        Controls.Add(_preview);

        if (machine.Parameters.Count > 0)
            Controls.Add(ParameterBar());

        Controls.Add(stateBar);
        _preview.CycleCompleted += (_, _) =>
        {
            if (!IsHandleCreated || Disposing)
                return;

            int generation = _generation;
            BeginInvoke(() =>
            {
                if (IsDisposed || Disposing || generation != _generation)
                    return;

                if (_transitionClip)
                    PlayNext();
                else
                {
                    _stateCycleEnded = true;
                    Advance(onlyCompletion: true);
                }
            });
        };
        _automatic.Tick += (_, _) => Advance(onlyCompletion: false);
        Shown += (_, _) =>
        {
            PlayNext();

            if (_machine.Transitions.Any(t => t.Timing == AnimationTransitionTiming.Automatic))
                _automatic.Start();
        };
        ToolingAppearance.Apply(this);
    }

    private Control ParameterBar()
    {
        var parameter = Selector("Preview parameter");
        var numeric = new NumericUpDown { DecimalPlaces = 3, Minimum = -1000000000000000m, Maximum = 1000000000000000m, Width = 110 };
        var boolean = new CheckBox { Text = "True", AutoSize = true };
        var apply = Button("Evaluate", Evaluate);
        parameter.Items.AddRange(_machine.Parameters.Select(item => item.Name).Cast<object>().ToArray());
        parameter.SelectedIndexChanged += (_, _) =>
        {
            var selected = _machine.Parameters[parameter.SelectedIndex];
            double value = _inputs.GetValueOrDefault(selected.Name);
            numeric.Visible = selected.Kind == AnimationParameterKind.Number;
            boolean.Visible = selected.Kind == AnimationParameterKind.Boolean;
            apply.Text = selected.Kind == AnimationParameterKind.Trigger ? "Trigger and evaluate" : "Evaluate";
            numeric.Value = (decimal)value;
            boolean.Checked = value == 1;
        };
        parameter.SelectedIndex = 0;
        return Bar(Label("Parameter"), parameter, numeric, boolean, apply);

        void Evaluate()
        {
            var selected = _machine.Parameters[parameter.SelectedIndex];
            _inputs[selected.Name] = selected.Kind switch
            {
                AnimationParameterKind.Trigger => 1,
                AnimationParameterKind.Boolean => boolean.Checked ? 1 : 0,
                _ => (double)numeric.Value
            };
            Advance(onlyCompletion: false);
        }
    }

    private void Advance(bool onlyCompletion)
    {
        var edge = _machine.Transitions.Where(t => Same(t.From, _current) && !Same(t.To, _current) &&
                (t.Timing == AnimationTransitionTiming.OnCycleEnd ? _stateCycleEnded :
                    !onlyCompletion && (t.Timing == AnimationTransitionTiming.Automatic || t.Conditions.Count > 0)) &&
                t.Conditions.All(c => c.MatchesInput(_inputs.GetValueOrDefault(c.Parameter))))
            .OrderByDescending(t => t.Priority).FirstOrDefault();

        if (edge is null)
            return;

        foreach (var condition in edge.Conditions.Where(c => c.Comparison == AnimationComparison.Triggered))
            _inputs[condition.Parameter] = 0;

        SelectState(edge.To);
    }

    private static bool Same(string left, string right) => StringComparer.OrdinalIgnoreCase.Equals(left, right);

    internal void SelectState(string name)
    {
        if (Same(name, _current))
            return;

        var next = _machine.States.Single(s => Same(s.Name, name));
        var edge = _machine.Transitions.FirstOrDefault(t => Same(t.From, _current) && Same(t.To, next.Name));
        _generation++;
        _pending.Clear();
        foreach (var clip in edge?.AnimationKeys ?? [])
            _pending.Enqueue(clip);

        _stateCycleEnded = false;
        _current = next.Name;
        _states.SelectedItem = _current;
        PlayNext();
    }

    internal string? DisplayedCycle { get; private set; }

    internal void PlayNext()
    {
        _transitionClip = false;
        _preview.Pause();
        bool transition = _pending.TryDequeue(out var key);
        key ??= _machine.States.First(s => Same(s.Name, _current)).AnimationKey;
        _status.Text = key is null ? $"{_current} · no cycle" : $"{_current} · {key}";
        DisplayedCycle = key;
        if (key is null)
        {
            _preview.ShowSourceFrame(null, _status.Text);
            return;
        }
        _preview.ClearSourceFrame();

        if (!_cycles.TryGetValue(key, out var clip) || clip.Definition.Frames.Count == 0)
        {
            _status.Text = $"Missing or empty cycle '{key}'";
            return;
        }

        try
        {
            var drawable = new Dictionary<string, TilesheetSource>(StringComparer.Ordinal);
            foreach (var source in clip.Definition.TilesheetSources)
            {
                var address = new ResourceAddress(AuthoringResourceResolver.TilesheetSource(source, clip.Directory), source.Tilesheet);
                if (!_sheets.TryGetValue(address, out var sheet))
                    _sheets[address] = sheet = TilesheetSource.LoadResource(address.Resource, address.Member, _packages);
                drawable.Add(source.Tilesheet, sheet);
            }

            _preview.Configure(clip.Definition, frame =>
            {
                if (!drawable.TryGetValue(frame.Tilesheet, out var source))
                    return _fallback(frame);

                return source.Image is { } image && source.TryResolve(frame, out _, out var bounds) ? new(image, bounds) : null;
            }, _current);
            _preview.Restart();
            _transitionClip = transition;
            _preview.Play();
            if (!_preview.IsPlaying && _transitionClip)
            {
                _transitionClip = false;
                _status.Text = $"Cannot play transition cycle '{key}'. Check the frame timing.";
            }
        }
        catch (Exception ex) when (AnimationNextCyclePropertySource.IsPreviewException(ex))
        {
            _transitionClip = false;
            _status.Text = ex.Message;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _automatic.Dispose();
            _generation++;
            _transitionClip = false;
            _preview.Pause();
            foreach (var sheet in _sheets.Values)
                sheet.Dispose();
            _sheets.Clear();
        }

        base.Dispose(disposing);
    }
}
