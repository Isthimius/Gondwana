using Gondwana.Drawing.Sprites;
using Gondwana.Timers;

namespace Gondwana.Drawing.Animation;

/// <summary>
/// Manages animation playback for a <see cref="Tile"/>, controlling animation cycles, frame timing, and raising events during the animation lifecycle.
/// </summary>
public class Animator : IDisposable
{
    #region events

    /// <summary>
    /// Occurs when an animation starts playing.
    /// </summary>
    public event Action<AnimatorEventArgs>? Started;

    /// <summary>
    /// Occurs when a cycle finishes, is stopped, or is interrupted by state-driven playback.
    /// The stopped cycle is still current during the callback. A replacement started by the callback takes precedence.
    /// </summary>
    public event Action<AnimatorEventArgs>? Stopped;

    /// <summary>
    /// Occurs each time the animation advances to the next frame in the cycle.
    /// </summary>
    public event Action<AnimatorEventArgs>? Cycled;

    #endregion events

    #region private/internal fields

    private readonly Tile parent;
    private bool cycling = false;
    private bool _disposed;
    private bool _firstFramePending;
    private int _playbackVersion;
    private Cycle? _currentCycle;
    private long LastTick = EngineSimulationClock.GetCurrentTick();

    private bool IsParentDisposalRequested => parent.IsDisposed || parent is Sprite { _pendingDispose: true };

    #endregion private/internal fields

    #region constructors / finalizer

    /// <summary>
    /// Initializes a new instance of the <see cref="Animator"/> class for the specified tile.
    /// </summary>
    /// <param name="tile">The tile that owns this animator.</param>
    protected internal Animator(Tile tile)
    {
        parent = tile;
    }

    /// <summary>
    /// Finalizer that ensures proper cleanup of the animator resources.
    /// </summary>
    ~Animator()
    {
        Dispose();
    }

    #endregion constructors / finalizer

    #region properties

    /// <summary>
    /// Gets the tile that owns this animator.
    /// </summary>
    public Tile Parent
    {
        get { return parent; }
    }

    /// <summary>
    /// Gets or sets the selected cycle, or <see langword="null"/> when no cycle is selected.
    /// </summary>
    public Cycle? CurrentCycle
    {
        get => _currentCycle;
        set
        {
            if (ReferenceEquals(_currentCycle, value))
                return;

            SelectStandaloneCycle(value, start: false);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the animation is currently cycling.
    /// Setting this property to <c>true</c> starts the animation; setting it to <c>false</c> stops it.
    /// </summary>
    public bool IsCycling
    {
        get { return cycling; }
        set
        {
            if (cycling != value)
            {
                if (value == true)
                    StartAnimation();
                else
                    StopAnimation();
            }
        }
    }

    #endregion properties

    #region public methods

    /// <summary>
    /// Sets the current animation cycle using the specified cycle key.
    /// </summary>
    /// <param name="cycleKey">The key identifying the animation cycle to set as current.</param>
    /// <returns>The selected cycle, or <see langword="null"/> if the key is unregistered.</returns>
    public Cycle? SetCurrentCycle(string cycleKey)
    {
        CurrentCycle = AnimationManager.Instance.GetCycle(cycleKey);
        return CurrentCycle;
    }

    /// <summary>
    /// Starts playing the current animation cycle.
    /// If no cycle is set, this method has no effect.
    /// Raises the <see cref="Started"/> event when the animation begins.
    /// </summary>
    public void StartAnimation()
    {
        if (parent is Sprite { StateMachine: { } machine })
        {
            machine.Activated = true;
            machine.CancelTransition();
            PlayStateCycle(machine.TakeNextCycle(), EngineSimulationClock.GetCurrentTick());
        }
        else
            StartCurrentCycle(EngineSimulationClock.GetCurrentTick());
    }

    private void SelectStandaloneCycle(Cycle? cycle, bool start)
    {
        int version = _playbackVersion;

        try
        {
            if (parent is Sprite { StateMachine: { } machine } sprite)
            {
                sprite.ClearStateBinding();

                if (!cycling)
                    AnimationManager.Instance.UnregisterAnimation(parent);

                sprite.RaiseStateChanged(machine.CurrentState);
            }
        }
        finally
        {
            if (CanContinuePlayback(version))
                ApplyStandaloneCycle(cycle, start);
        }
    }

    private void ApplyStandaloneCycle(Cycle? cycle, bool start)
    {
        _firstFramePending = false;
        _currentCycle = cycle;
        _playbackVersion++;

        if (cycle is null)
        {
            cycling = false;
            AnimationManager.Instance.UnregisterAnimation(parent);
            return;
        }

        if (start)
            StartCurrentCycle(EngineSimulationClock.GetCurrentTick());
        else if (cycling && cycle.Sequence.FrameCount != 0)
            RewindCurrentCycle(cycle, EngineSimulationClock.GetCurrentTick());
    }

    private bool CanContinuePlayback(int version) => _playbackVersion == version && !IsParentDisposalRequested;

    private bool StartCurrentCycle(long tick)
    {
        if (_disposed || IsParentDisposalRequested || _currentCycle is null || _currentCycle.Sequence.FrameCount == 0)
            return false;

        cycling = true;
        int version = ++_playbackVersion;
        AnimationManager.Instance.RegisterAnimation(parent);
        RewindCurrentCycle(_currentCycle, tick);

        if (CanContinuePlayback(version))
            Started?.Invoke(new AnimatorEventArgs(parent, this));

        return CanContinuePlayback(version);
    }

    private void RewindCurrentCycle(Cycle cycle, long tick)
    {
        LastTick = tick;
        cycle.Sequence.Reset();
        _firstFramePending = parent.PauseAnimation;

        if (!_firstFramePending)
            parent.CurrentFrame = cycle.Sequence.CurrentFrame;
    }

    internal bool PlayStateChange(Sprite sprite, string? previousState, Cycle? cycle, long tick)
    {
        int version = _playbackVersion;
        bool playing = false;

        try
        {
            sprite.RaiseStateChanged(previousState);
        }
        finally
        {
            // A handler can select another state, replace playback, or dispose the sprite.
            if (CanContinuePlayback(version))
                playing = PlayStateCycle(cycle, tick);
        }

        return playing;
    }

    private bool PlayStateCycle(Cycle? cycle, long tick)
    {
        if (cycling && !NotifyStopped(AnimationStopReason.Interrupted))
            return false;

        _currentCycle = cycle is null ? null : (Cycle)cycle.Clone();
        _playbackVersion++;

        if (_currentCycle is null)
        {
            cycling = false;
            _firstFramePending = false;
            UpdateIdleRegistration();
            return false;
        }

        return StartCurrentCycle(tick);
    }

    /// <summary>
    /// Sets the current animation cycle and starts playing it.
    /// </summary>
    /// <param name="cycleKey">The key identifying the animation cycle to play.</param>
    public void StartAnimation(string cycleKey)
    {
        SelectStandaloneCycle(AnimationManager.Instance.GetCycle(cycleKey), start: true);
    }

    /// <summary>
    /// Stops the current animation cycle.
    /// Raises the <see cref="Stopped"/> event with <see cref="AnimationStopReason.Stopped"/>.
    /// </summary>
    public void StopAnimation() => EndCycle(completed: false);

    private bool EndCycle(bool completed)
    {
        if (!cycling)
            return false;

        var stoppedCycle = _currentCycle;
        var sprite = parent as Sprite;

        if (!completed)
            sprite?.StateMachine?.CancelTransition();

        if (!NotifyStopped(completed ? AnimationStopReason.Completed : AnimationStopReason.Stopped))
            return false;

        if (sprite is { StateMachine: { } machine })
        {
            if (!completed)
                return false;

            if (machine.IsTransitioning)
                return PlayStateCycle(machine.TakeNextCycle(), LastTick);

            string previousState = machine.CurrentState;
            return machine.CompleteStateCycle() && PlayStateChange(sprite, previousState, machine.TakeNextCycle(), LastTick);
        }

        if (completed && stoppedCycle?.HideTileOnCycleEnd == true)
            parent.Visible = false;

        return false;
    }

    private bool NotifyStopped(AnimationStopReason reason)
    {
        cycling = false;
        int version = ++_playbackVersion;
        _currentCycle?.Sequence.StopCycle();
        UpdateIdleRegistration();
        Stopped?.Invoke(new AnimatorEventArgs(parent, this, reason));
        return CanContinuePlayback(version);
    }

    private void UpdateIdleRegistration()
    {
        if (parent is Sprite { StateMachine.EvaluatesAutomatically: true })
            AnimationManager.Instance.RegisterAnimation(parent);
        else
            AnimationManager.Instance.UnregisterAnimation(parent);
    }

    internal void ResumeClock() => LastTick = EngineSimulationClock.GetCurrentTick();

    internal void CycleAnimation(long currentTick)
    {
        if (_disposed || IsParentDisposalRequested)
            return;

        if (parent is Sprite { StateMachine: { EvaluatesAutomatically: true } machine } sprite)
        {
            string previousState = machine.CurrentState;

            if (machine.Evaluate(currentTick))
            {
                PlayStateChange(sprite, previousState, machine.TakeNextCycle(), currentTick);
                return;
            }
        }

        if (!cycling || CurrentCycle is null)
            return;

        if (CurrentCycle.Sequence.FrameCount == 0)
        {
            StopAnimation();
            return;
        }

        int version = _playbackVersion;

        if (parent.PauseAnimation)
            return;

        if (_firstFramePending)
        {
            _firstFramePending = false;
            LastTick = currentTick;
            parent.CurrentFrame = CurrentCycle.Sequence.CurrentFrame;
            return;
        }

        var throttle = CurrentCycle.CurrentFrameThrottle;

        // if throttle is 0, stop the animation so loop doesn't hang
        if (throttle <= 0)
        {
            StopAnimation();
            return;
        }

        // Bound work and event delivery after a suspended host or a very small frame duration.
        const int maxFramesPerUpdate = 256;
        int advanced = 0;

        while (currentTick - LastTick >= throttle)
        {
            if (parent.PauseAnimation || advanced++ == maxFramesPerUpdate)
            {
                LastTick = currentTick;
                return;
            }

            LastTick += throttle;

            // cycle the frame and set the sprite image; this will add it to RefreshQueue
            parent.CurrentFrame = CurrentCycle.Sequence.AdvanceFrame();

            if (_playbackVersion != version || !cycling || IsParentDisposalRequested)
                return;

            // raise the event
            Cycled?.Invoke(new AnimatorEventArgs(parent, this));

            if (_playbackVersion != version || !cycling || IsParentDisposalRequested)
                return;

            // if terminating cycle is done, stop the animation
            if (CurrentCycle.Sequence.FrameCount == 0 || CurrentCycle.Sequence.CycleFinished)
            {
                if (!EndCycle(completed: true))
                    return;

                version = _playbackVersion;
            }

            // recalculate throttle for the new current frame
            throttle = CurrentCycle.CurrentFrameThrottle;

            if (throttle <= 0)
            {
                StopAnimation();
                return;
            }
        }
    }

    #endregion public methods

    #region IDisposable Members

    /// <summary>
    /// Releases all event handlers and suppresses finalization.
    /// *** DO NOT CALL DIRECTLY! ***
    /// </summary>
    public void Dispose()
    {
        _disposed = true;
        cycling = false;
        _playbackVersion++;
        AnimationManager.Instance.UnregisterAnimation(parent);
        Started = null;
        Stopped = null;
        Cycled = null;
        GC.SuppressFinalize(this);
    }

    #endregion IDisposable Members
}
