namespace Gondwana.Drawing.Animation;

/// <summary>Why the animator stopped displaying a cycle.</summary>
public enum AnimationStopReason
{
    /// <summary>A finite cycle displayed its last frame for its full duration.</summary>
    Completed,
    /// <summary>Playback stopped explicitly or the cycle could no longer advance.</summary>
    Stopped,
    /// <summary>A state change or binding operation replaced the playing cycle.</summary>
    Interrupted
}

/// <summary>
/// Provides data for animator-related events, containing references to the tile and animator involved in the event.
/// </summary>
public class AnimatorEventArgs : EventArgs
{
    /// <summary>
    /// The tile associated with the animator event.
    /// </summary>
    public Tile Tile;

    /// <summary>
    /// The animator that raised the event.
    /// </summary>
    public Animator Animator;

    /// <summary>The reason supplied by the Stopped event. Other events leave this empty.</summary>
    public AnimationStopReason? StopReason { get; }

    internal AnimatorEventArgs(Tile tile, Animator animator, AnimationStopReason reason)
        : this(tile, animator)
    {
        StopReason = reason;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AnimatorEventArgs"/> class with the specified tile and animator.
    /// </summary>
    /// <param name="tile">The tile associated with the event.</param>
    /// <param name="animator">The animator that raised the event.</param>
    protected internal AnimatorEventArgs(Tile tile, Animator animator)
    {
        Tile = tile;
        Animator = animator;
    }
}
