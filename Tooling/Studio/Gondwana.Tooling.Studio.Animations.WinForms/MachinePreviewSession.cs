using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.Animations.WinForms;

internal sealed record MachineCycle(AnimationDefinition Definition, string Directory);

/// <summary>Plays states, transition clips or a referenced cycle on the editor's existing preview canvas.</summary>
internal sealed class MachinePreviewSession : IDisposable
{
    private readonly AnimationPreviewControl _preview;
    private readonly AssetPackageCatalog _packages;
    private readonly Func<string, TilesheetSource?> _fallbackSource;
    private readonly Dictionary<ResourceAddress, TilesheetSource> _sheets = [];
    private readonly Dictionary<string, TilesheetSource> _clipSheets = new(StringComparer.Ordinal);
    private readonly Queue<string> _pending = new();
    private readonly Dictionary<string, double> _inputs = new(StringComparer.OrdinalIgnoreCase);
    private (string Name, AnimationParameterKind Kind)[] _parameters = [];
    private Action? _refreshParameterControls;
    private readonly System.Windows.Forms.Timer _automatic = new() { Interval = 30 };
    private readonly ToolStripComboBox _states = new() { AccessibleName = "Preview state", DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ToolStripLabel _status = new();
    private string? _current;
    private string? _transitionFrom;
    private bool _transitionClip;
    private bool _stateCycleEnded;
    private bool _paused;
    private bool _disposed;
    private int _generation;
    private int _sheetRequest;

    internal AnimationStateMachineDefinition? Machine { get; private set; }
    internal IReadOnlyDictionary<string, MachineCycle> Cycles { get; set; }
    internal string? CurrentState => _current;
    internal int Generation => _generation;
    internal PaneToolStrip Toolbar { get; } = new("GaniMachinePreviewToolbar");
    internal string? DisplayedCycle { get; private set; }
    internal string? SelectedCycle { get; private set; }
    internal string? SelectedState { get; private set; }
    internal bool IsEvaluating => _automatic.Enabled;
    internal bool SourceLoadFailed { get; private set; }
    internal int SheetRevision { get; private set; }
    internal event Action? EvaluationChanged;
    internal event Action<AnimationDefinition>? CyclePaused;

    internal TilesheetSource? FindFrameSource(string name) =>
        DisplayedCycle is null ? null : _clipSheets.GetValueOrDefault(name) ?? _fallbackSource(name);

    internal MachinePreviewSession(AnimationPreviewControl preview, AnimationStateMachineDefinition? machine,
        IReadOnlyDictionary<string, MachineCycle> cycles, AssetPackageCatalog packages, Func<string, TilesheetSource?> fallbackSource)
    {
        _preview = preview;
        Machine = machine;
        Cycles = cycles;
        _packages = packages;
        _fallbackSource = fallbackSource;
        Toolbar.Items.Add(new ToolStripLabel("State"));
        Toolbar.Items.Add(_states);
        Toolbar.SetLogicalWidth(_states, 140);
        Toolbar.AddCommand("Set state", ToolbarGlyphs.EditingCommand.State, (_, _) =>
        {
            if (_states.SelectedItem is string state)
                SelectState(state);
        }, showText: true);
        var machineIcon = new ToolStripLabel("State machine");
        Toolbar.Items.AddRange([new ToolStripSeparator(), machineIcon, _status]);
        Toolbar.SetCommandGlyph(machineIcon, ToolbarGlyphs.EditingCommand.StateMachine);

        if (machine is not null)
            UpdateParameters(machine);

        _preview.CycleCompleted += CycleCompleted;
        _preview.VisibleChanged += PreviewVisibleChanged;
        _automatic.Tick += (_, _) => Advance(onlyCompletion: false);
    }

    internal bool MatchesMachine(AnimationStateMachineDefinition machine) =>
        ReferenceEquals(Machine, machine) &&
        _parameters.SequenceEqual(machine.Parameters.Select(parameter => (parameter.Name, parameter.Kind)));

    internal bool TryUpdateAppliedMachine(AnimationStateMachineDefinition applied)
    {
        var previous = Machine;

        if (previous is null || !Same(previous.DefaultState, applied.DefaultState) ||
            !SameMapping(_current) || !SameMapping(SelectedState))
            return false;

        if (_current is null && DisplayedCycle is { } playing &&
            !applied.ReferencedCycleKeys().Contains(playing, StringComparer.OrdinalIgnoreCase))
            return false;

        // The playing clip can still exist elsewhere after the next clip was removed.
        // Only retain this route when its entire queue still describes the applied edge.
        if (_transitionClip)
        {
            var oldEdge = previous.Transitions.FirstOrDefault(OnRoute);
            var newEdge = applied.Transitions.FirstOrDefault(OnRoute);

            if (oldEdge is null || newEdge is null || !oldEdge.AnimationKeys.SequenceEqual(newEdge.AnimationKeys))
                return false;
        }

        Machine = applied;
        UpdateParameters(applied);

        UpdateStateChoices(applied);
        UpdateEvaluation();
        return true;

        bool OnRoute(AnimationTransitionDefinition edge) => Same(edge.From, _transitionFrom) && Same(edge.To, _current);

        bool SameMapping(string? name)
        {
            if (name is null)
                return true;

            var before = previous.States.FirstOrDefault(state => state.Name == name);
            return before is not null && applied.States.Any(state => state.Name == name && state.AnimationKey == before.AnimationKey);
        }
    }

    private void UpdateParameters(AnimationStateMachineDefinition machine)
    {
        var parameters = machine.Parameters.Select(p => (p.Name, p.Kind)).ToArray();

        if (_parameters.SequenceEqual(parameters))
            return;

        foreach (var old in _parameters)
        {
            if (!parameters.Any(p => Same(p.Name, old.Name) && p.Kind == old.Kind))
                _inputs.Remove(old.Name);
        }

        _parameters = parameters;
        _refreshParameterControls ??= CreateParameterControls();
        _refreshParameterControls();
    }

    private void UpdateStateChoices(AnimationStateMachineDefinition machine)
    {
        if (_states.Items.Cast<string>().SequenceEqual(machine.States.Select(state => state.Name)))
            return;

        var selected = _states.SelectedItem;
        _states.Items.Clear();
        _states.Items.AddRange(machine.States.Select(state => state.Name).Cast<object>().ToArray());
        _states.SelectedItem = selected is string name && _states.Items.Contains(name) ? name : _current;
    }

    internal void Start(string? key, string? stateName = null)
    {
        // Tree navigation auditions the selected cycle directly, even during a queued transition.
        _generation++;
        _pending.Clear();
        _transitionClip = false;
        _stateCycleEnded = false;
        SelectedCycle = key;
        SelectedState = stateName;
        _paused = !_preview.Visible;

        if (Machine is not null)
            UpdateStateChoices(Machine);

        var defaultState = Machine?.States.FirstOrDefault(state => Same(state.Name, Machine?.DefaultState));
        var state = defaultState;

        if (stateName is not null)
            state = Machine?.States.FirstOrDefault(candidate => Same(candidate.Name, stateName));
        else if (key is not null && !Same(defaultState?.AnimationKey, key))
            state = Machine?.States.FirstOrDefault(candidate => Same(candidate.AnimationKey, key));

        _current = state?.Name;
        _states.SelectedItem = _current ?? defaultState?.Name;

        if (_current is null && key is not null)
            PlayCycle(key);
        else
            PlayNext();

        UpdateEvaluation();
    }

    private Action CreateParameterControls()
    {
        var parameter = new ToolStripComboBox { AccessibleName = "Preview parameter", DropDownStyle = ComboBoxStyle.DropDownList };
        var numeric = new NumericUpDown { DecimalPlaces = 3, Minimum = -1000000000000000m, Maximum = 1000000000000000m };
        var boolean = new CheckBox { Text = "True", AutoSize = true };
        var numberHost = new ToolStripControlHost(numeric);
        var boolHost = new ToolStripControlHost(boolean);
        var apply = new ToolStripButton("Evaluate");
        var separator = new ToolStripSeparator();
        var label = new ToolStripLabel("Parameter");
        Toolbar.Items.AddRange([separator, label, parameter, numberHost, boolHost, apply]);
        Toolbar.SetLogicalWidth(parameter, 120);
        Toolbar.SetLogicalWidth(numberHost, 95);
        void ShowSelectedParameter()
        {
            if (parameter.SelectedIndex < 0)
            {
                numberHost.Available = boolHost.Available = false;
                return;
            }

            var selected = _parameters[parameter.SelectedIndex];
            double value = _inputs.GetValueOrDefault(selected.Name);
            numberHost.Available = selected.Kind == AnimationParameterKind.Number;
            boolHost.Available = selected.Kind == AnimationParameterKind.Boolean;
            apply.Text = selected.Kind == AnimationParameterKind.Trigger ? "Trigger and evaluate" : "Evaluate";
            numeric.Value = (decimal)value;
            boolean.Checked = value == 1;
        }

        parameter.SelectedIndexChanged += (_, _) => ShowSelectedParameter();
        apply.Click += (_, _) =>
        {
            if (parameter.SelectedIndex < 0)
                return;

            var selected = _parameters[parameter.SelectedIndex];
            _inputs[selected.Name] = selected.Kind switch
            {
                AnimationParameterKind.Trigger => 1,
                AnimationParameterKind.Boolean => boolean.Checked ? 1 : 0,
                _ => (double)numeric.Value
            };
            Advance(onlyCompletion: false);
        };

        return () =>
        {
            bool available = _parameters.Length > 0;
            separator.Available = label.Available = parameter.Available = apply.Available = available;
            var selected = parameter.SelectedItem as string;
            parameter.Items.Clear();
            parameter.Items.AddRange(_parameters.Select(p => p.Name).Cast<object>().ToArray());
            int index = Array.FindIndex(_parameters, p => Same(p.Name, selected));
            parameter.SelectedIndex = available ? Math.Max(index, 0) : -1;
            ShowSelectedParameter();
        };
    }

    private void CycleCompleted(object? sender, EventArgs e)
    {
        if (Machine is null || _current is null || !_preview.IsHandleCreated)
            return;

        int generation = _generation;
        _preview.BeginInvoke(() =>
        {
            if (_disposed || generation != _generation)
                return;

            if (_transitionClip)
                PlayNext();
            else
            {
                _stateCycleEnded = true;
                Advance(onlyCompletion: true);
            }

            NotifyPausedCycle();
        });
    }

    private void Advance(bool onlyCompletion)
    {
        var edge = Machine?.Transitions.Where(t => Same(t.From, _current) && !Same(t.To, _current) &&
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

    private static bool Same(string? left, string? right) => StringComparer.OrdinalIgnoreCase.Equals(left, right);

    internal void SelectState(string name)
    {
        if (Machine is null || Same(name, _current))
            return;

        var next = Machine.States.First(s => Same(s.Name, name));
        var edge = Machine.Transitions.FirstOrDefault(t => Same(t.From, _current) && Same(t.To, next.Name));
        _generation++;
        _pending.Clear();

        foreach (var clip in edge?.AnimationKeys ?? [])
            _pending.Enqueue(clip);

        _transitionFrom = _current;
        _stateCycleEnded = false;
        _current = next.Name;
        _states.SelectedItem = _current;
        PlayNext();

        UpdateEvaluation();
    }

    private void PlayNext()
    {
        _transitionClip = _pending.TryDequeue(out var key);
        key ??= Machine?.States.FirstOrDefault(s => Same(s.Name, _current))?.AnimationKey;
        PlayCycle(key);
    }

    internal bool TryRefreshDisplayedCycle()
    {
        if (DisplayedCycle is not { } key || !Cycles.TryGetValue(key, out var clip) ||
            !ReferenceEquals(clip.Definition, _preview.DisplayedAnimation))
            return false;

        if (!_transitionClip && _current is not null &&
            !Same(Machine?.States.FirstOrDefault(state => Same(state.Name, _current))?.AnimationKey, key))
            return false;

        PlayCycle(key, preservePlayback: true);
        return true;
    }

    internal TilesheetSource? AcquireSheet(ResourceAddress address) =>
        _sheets.GetValueOrDefault(address)?.Acquire(address, _packages);

    private void PlayCycle(string? key, bool preservePlayback = false)
    {
        int request = ++_sheetRequest;
        SourceLoadFailed = false;
        DisplayedCycle = key;
        _status.Text = _current is not null ? $"{_current} · {key ?? "no cycle"}" :
            Machine is not null ? $"Transition clip · {key}" : key;

        if (key is null || !Cycles.TryGetValue(key, out var clip) || clip.Definition.Frames.Count == 0)
        {
            ShowUnavailable(key is null ? _status.Text : $"Missing, ambiguous or empty cycle '{key}'.");
            return;
        }

        var pending = new Dictionary<ResourceAddress, TilesheetSource>();

        try
        {
            var next = new Dictionary<string, TilesheetSource>(StringComparer.Ordinal);

            foreach (var source in clip.Definition.TilesheetSources.ToArray())
            {
                var address = new ResourceAddress(AuthoringResourceResolver.TilesheetSource(source, clip.Directory), source.Tilesheet);

                if (!_sheets.TryGetValue(address, out var sheet) || !sheet.IsCurrent(_packages))
                {
                    sheet = _fallbackSource(source.Tilesheet)?.Acquire(address, _packages)
                        ?? TilesheetSource.LoadResource(address.Resource, address.Member, _packages);

                    // A credential prompt can pump another selection or close the tab.
                    if (!pending.TryAdd(address, sheet))
                    {
                        sheet.Dispose();
                        throw new InvalidDataException($"Duplicate tilesheet '{source.Tilesheet}'.");
                    }

                    if (_disposed || request != _sheetRequest)
                        return;
                }

                next.Add(source.Tilesheet, sheet);
            }

            _clipSheets.Clear();

            foreach (var (name, sheet) in next)
            {
                SourceLoadFailed |= sheet.ImageLoadFailed;
                _clipSheets.Add(name, sheet);
            }

            foreach (var (address, sheet) in pending)
            {
                if (_sheets.Remove(address, out var retired))
                    retired.Dispose();

                SheetRevision++;
                _sheets.Add(address, sheet);
            }

            pending.Clear();

            // Keep a small working set for tree auditions. Never evict a sheet used
            // by the currently displayed clip, irrespective of its source count.
            if (_sheets.Count > _clipSheets.Count + 2)
            {
                foreach (var (address, sheet) in _sheets.ToArray())
                {
                    if (_clipSheets.ContainsValue(sheet))
                        continue;

                    _sheets.Remove(address);
                    sheet.Dispose();

                    if (_sheets.Count <= _clipSheets.Count + 2)
                        break;
                }
            }

            if (preservePlayback)
            {
                _preview.RefreshCycleFrames();
                return;
            }

            _preview.StartCycle(clip.Definition, frame => AnimationEditorControl.ResolveFrameArtwork(
                FindFrameSource(frame.Tilesheet), frame), _current ?? key, play: !_paused);

            if (!_paused && !_preview.IsPlaying && _transitionClip)
                ShowUnavailable($"Cannot play transition cycle '{key}'. Check the frame timing.");
            else if (_paused)
                NotifyPausedCycle();
        }
        catch (Exception ex) when (AnimationEditorControl.IsPreviewException(ex))
        {
            if (_disposed || request != _sheetRequest)
                return;

            // A denied or unreadable declaration failed before the staged
            // sheets replaced the old clip. Only the winning load may retire it.
            ClearSheetCache();
            SourceLoadFailed = true;
            ShowUnavailable(ex.Message);
        }
        finally
        {
            foreach (var sheet in pending.Values)
                sheet.Dispose();
        }
    }

    private void ShowUnavailable(string? message)
    {
        _transitionClip = false;
        DisplayedCycle = null;
        _status.Text = message;
        _preview.ShowSourceFrame(null, message ?? "No cycle");
    }

    internal void Restart()
    {
        _generation++;
        _stateCycleEnded = false;
        _paused = false;
        PlayCycle(DisplayedCycle);

        UpdateEvaluation();
    }

    internal void TogglePlay()
    {
        if (_preview.IsPlaying || _automatic.Enabled)
        {
            Pause();
            return;
        }

        _paused = false;

        if (DisplayedCycle is not null)
            _preview.Play();

        UpdateEvaluation();
    }

    internal void Step()
    {
        Pause();

        if (DisplayedCycle is not null)
            _preview.Step();
    }

    private void PreviewVisibleChanged(object? sender, EventArgs e)
    {
        if (!_preview.Visible)
            Pause();
        else if (_paused)
            NotifyPausedCycle();
    }

    private void Pause()
    {
        _paused = true;
        UpdateEvaluation();
        _preview.Pause();
        NotifyPausedCycle();
    }

    private void NotifyPausedCycle()
    {
        if (Machine is not null && _preview.Visible && !_preview.IsPlaying && !IsEvaluating &&
            _preview.DisplayedAnimation is { } cycle)
            CyclePaused?.Invoke(cycle);
    }

    private void UpdateEvaluation()
    {
        if (_disposed)
            return;

        bool enabled = !_paused && _current is not null && _preview.Visible &&
            Machine?.Transitions.Any(t => t.Timing == AnimationTransitionTiming.Automatic) == true;

        if (_automatic.Enabled == enabled)
            return;

        _automatic.Enabled = enabled;
        EvaluationChanged?.Invoke();
    }

    internal void ClearSheetCache()
    {
        _sheetRequest++;
        _clipSheets.Clear();

        foreach (var sheet in _sheets.Values)
            sheet.Dispose();

        _sheets.Clear();
    }

    public void Dispose()
    {
        _disposed = true;
        _preview.CycleCompleted -= CycleCompleted;
        _preview.VisibleChanged -= PreviewVisibleChanged;
        _automatic.Dispose();
        _preview.Pause();
        Toolbar.Dispose();

        ClearSheetCache();
    }
}
