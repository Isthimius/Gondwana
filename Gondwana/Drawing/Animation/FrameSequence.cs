using System.Collections;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using Gondwana.Drawing.Tilesheets;

namespace Gondwana.Drawing.Animation;

/// <summary>
/// Represents a sequence of animation frames that can be cycled through using different animation patterns
/// </summary>
public struct FrameSequence : IEnumerable<Frame>
{
    #region fields

    /// <summary>
    /// The type of cycle pattern used when animating through the frame sequence
    /// </summary>
    public CycleType SequenceCycleType;

    private List<Frame> frameList;
    private ReadOnlyCollection<Frame>? _readOnlyFrames;

    private List<double?>? frameDurations;

    /// <summary>Gets the optional display duration for a frame occurrence.</summary>
    /// <param name="index">The index.</param>
    /// <returns>The requested double, or <see langword="null"/> when unavailable.</returns>
    public double? GetDurationSeconds(int index) =>
        frameDurations is not null && index < frameDurations.Count ? frameDurations[index] : null;

    /// <summary>Sets a positive display duration, or null to use the cycle default.</summary>
    /// <param name="index">The index.</param>
    /// <param name="seconds">The seconds.</param>
    public void SetDurationSeconds(int index, double? seconds)
    {
        if (index < 0 || index >= FrameCount)
            throw new ArgumentOutOfRangeException(nameof(index));

        if (seconds is { } duration && (!double.IsFinite(duration) || duration <= 0))
            throw new ArgumentOutOfRangeException(nameof(seconds));

        // Copy on write: cloned cycles share images, but editing timing must not change the original.
        frameDurations = frameDurations is null ? new List<double?>() : new(frameDurations);

        while (frameDurations.Count < FrameCount)
            frameDurations.Add(null);

        frameDurations[index] = seconds;
    }

    internal void SetDurations(IEnumerable<double?> durations)
    {
        var values = durations.ToList();

        if (values.Count != FrameCount || values.Any(v => v is { } d && (!double.IsFinite(d) || d <= 0)))
            throw new ArgumentException(
                "Durations must match the sequence and be positive finite values or null.",
                nameof(durations));

        frameDurations = values.Any(v => v.HasValue) ? values : null;
    }

    private int currentFrameIdx;
    private int curFrameIncrement;
    private bool cycleFinished;

    #endregion fields

    #region constructors / finalizer

    /// <summary>
    /// Initializes a new instance of the <see cref="FrameSequence"/> struct with a single frame
    /// </summary>
    /// <param name="frame">The single frame to include in the sequence</param>
    public FrameSequence(Frame frame)
    {
        frameList = new List<Frame>();
        frameList.Add(frame);
        SequenceCycleType = CycleType.Simple;
        currentFrameIdx = 0;
        curFrameIncrement = 1;
        cycleFinished = true;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="FrameSequence"/> struct with a collection of frames
    /// </summary>
    /// <param name="frames">The list of frames to include in the sequence</param>
    public FrameSequence(List<Frame> frames)
    {
        ArgumentNullException.ThrowIfNull(frames);
        frameList = new List<Frame>(frames);
        SequenceCycleType = CycleType.Simple;
        currentFrameIdx = 0;
        curFrameIncrement = 1;
        cycleFinished = true;
    }

    #endregion constructors / finalizer

    #region properties

    /// <summary>
    /// Gets a value indicating whether the animation cycle has finished playing through the sequence
    /// </summary>
    public bool CycleFinished
    {
        get { return cycleFinished; }
    }

    /// <summary>
    /// Gets the total number of frames in the sequence
    /// </summary>
    public int FrameCount
    {
        get
        {
            if (frameList == null)
                SetDefaults();

            return frameList.Count;
        }
    }

    /// <summary>
    /// Gets the frame currently active in the animation sequence
    /// </summary>
    public Frame CurrentFrame
    {
        get
        {
            if (frameList == null)
                SetDefaults();

            return frameList.Count == 0 ? default : frameList[currentFrameIdx];
        }
    }

    /// <summary>
    /// Gets the zero-based index of the current frame in the sequence
    /// </summary>
    public int CurrentFrameIdx
    {
        get { return currentFrameIdx; }
    }

    /// <summary>
    /// Gets a cached read-only frame snapshot. AddFrame and RemoveFrame edit this sequence;
    /// earlier snapshots and playback copies retain their frame order and timing.
    /// </summary>
    public IList<Frame> FrameList
    {
        get
        {
            if (frameList == null)
                SetDefaults();

            return _readOnlyFrames ??= frameList.AsReadOnly();
        }
    }

    #endregion properties

    #region public methods

    /// <summary>
    /// Creates and adds a new frame to the sequence using tilesheet coordinates
    /// </summary>
    /// <param name="bmp">The tilesheet containing the frame image</param>
    /// <param name="regionName">The name of the region within the tilesheet</param>
    /// <param name="xTile">The x-coordinate of the tile in the tilesheet</param>
    /// <param name="yTile">The y-coordinate of the tile in the tilesheet</param>
    /// <returns>The newly created and added <see cref="Frame"/></returns>
    public Frame AddFrame(
        Tilesheet bmp,
        string regionName,
        int xTile,
        int yTile)
    {
        return AddFrame(
            new Frame(
                bmp,
                regionName,
                xTile,
                yTile));
    }

    /// <summary>
    /// Creates and adds a new frame to the sequence using tilesheet coordinates
    /// </summary>
    /// <param name="bmp">The tilesheet containing the frame image</param>
    /// <param name="xTile">The x-coordinate of the tile in the tilesheet</param>
    /// <param name="yTile">The y-coordinate of the tile in the tilesheet</param>
    /// <returns>The newly created and added <see cref="Frame"/></returns>
    public Frame AddFrame(Tilesheet bmp, int xTile, int yTile)
    {
        return AddFrame(
            new Frame(
                bmp,
                TilesheetRegion.DefaultRegionName,
                xTile,
                yTile));
    }

    /// <summary>
    /// Adds an existing frame to the sequence
    /// </summary>
    /// <param name="frame">The frame to add to the sequence</param>
    /// <returns>The added <see cref="Frame"/></returns>
    public Frame AddFrame(Frame frame)
    {
        if (frameList == null)
            SetDefaults();

        // FrameSequence is a value type. Copy on edit keeps another cycle's cursor and
        // per-occurrence timing consistent with the frame list it originally received.
        frameList = new List<Frame>(frameList);
        _readOnlyFrames = null;
        frameList.Add(frame);
        return frame;
    }

    /// <summary>
    /// Removes the frame at the specified index from the sequence
    /// </summary>
    /// <param name="idx">The zero-based index of the frame to remove</param>
    public void RemoveFrame(int idx)
    {
        if (idx < 0)
            throw new ArgumentOutOfRangeException(nameof(idx));

        if (idx < FrameCount)
        {
            frameList = new List<Frame>(frameList);
            _readOnlyFrames = null;
            frameList.RemoveAt(idx);

            if (frameDurations is not null && idx < frameDurations.Count)
            {
                frameDurations = new(frameDurations);
                frameDurations.RemoveAt(idx);
            }

            if (idx < currentFrameIdx)
                currentFrameIdx--;

            currentFrameIdx = Math.Clamp(currentFrameIdx, 0, Math.Max(0, frameList.Count - 1));

            if (frameList.Count == 0)
            {
                curFrameIncrement = 1;
                cycleFinished = true;
            }
        }
    }

    /// <summary>
    /// Resets the sequence to its initial state, starting from the first frame
    /// </summary>
    public void Reset()
    {
        cycleFinished = FrameCount == 0;
        currentFrameIdx = 0;
        curFrameIncrement = 1;
    }

    #endregion public methods

    #region internal methods

    internal void StopCycle()
    {
        cycleFinished = true;
    }

    internal Frame AdvanceFrame()
    {
        if (FrameCount == 0)
        {
            cycleFinished = true;
            return default;
        }

        switch (SequenceCycleType)
        {
            case CycleType.PingPong:
                currentFrameIdx += curFrameIncrement;

                if ((currentFrameIdx <= 0) || (currentFrameIdx >= frameList.Count - 1))
                    curFrameIncrement *= -1;

                if (currentFrameIdx < 0)
                    currentFrameIdx = 0;

                if (currentFrameIdx > frameList.Count - 1)
                    currentFrameIdx = frameList.Count - 1;

                cycleFinished = false;
                break;

            case CycleType.Repeating:
                if (++currentFrameIdx >= frameList.Count)
                    currentFrameIdx = 0;

                cycleFinished = false;
                break;

            case CycleType.Simple:
                if (++currentFrameIdx > frameList.Count - 1)
                {
                    currentFrameIdx = frameList.Count - 1;
                    cycleFinished = true;
                }
                else
                    cycleFinished = false;

                break;

            default:
                throw new InvalidOperationException("Invalid CycleType: " + SequenceCycleType.ToString());
        }

        return frameList[currentFrameIdx];
    }

    #endregion internal methods

    #region private methods

    [MemberNotNull(nameof(frameList))]
    private void SetDefaults()
    {
        frameList = new List<Frame>();
        SequenceCycleType = CycleType.Simple;
        currentFrameIdx = 0;
        curFrameIncrement = 1;
        cycleFinished = true;
    }

    #endregion private methods

    #region indexers

    /// <summary>
    /// Gets the frame at the specified index in the sequence
    /// </summary>
    /// <param name="frameIdx">The zero-based index of the frame to retrieve</param>
    /// <returns>The <see cref="Frame"/> at the specified index</returns>
    public Frame this[int frameIdx]
    {
        get => FrameList[frameIdx];
    }

    #endregion indexers

    #region IEnumerable Members

    /// <summary>
    /// Returns an enumerator that iterates through the frame sequence
    /// </summary>
    /// <returns>An <see cref="IEnumerator"/> for the frame sequence</returns>
    public IEnumerator GetEnumerator()
    {
        return FrameList.GetEnumerator();
    }

    /// <summary>
    /// Returns a strongly-typed enumerator that iterates through the frame sequence
    /// </summary>
    /// <returns>An <see cref="IEnumerator{Frame}"/> for the frame sequence</returns>
    IEnumerator<Frame> IEnumerable<Frame>.GetEnumerator()
    {
        return FrameList.GetEnumerator();
    }

    #endregion IEnumerable Members
}
