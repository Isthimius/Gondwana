using System.Drawing;

namespace Gondwana.Drawing.Direct;

/// <summary>
/// Shared world-space state and invalidation for the concrete darkness overlays' reveal sources.
/// </summary>
/// <remarks>
/// Sources retain their overlay owner for invalidation, including after removal from its collection.
/// Create sources through the concrete overlay's AddRevealSource or TrackLight methods.
/// </remarks>
public abstract class DirectDarknessRevealSource
{
    private readonly DirectDrawingBase _owner;
    private PointF _centerWorldPx;
    private float _radiusWorldPx;
    private float _intensity = 1f;
    private bool _enabled = true;

    private protected DirectDarknessRevealSource(
        DirectDrawingBase owner,
        PointF centerWorldPx,
        float radiusWorldPx,
        string? nickname)
    {
        _owner = owner;
        _centerWorldPx = centerWorldPx;
        _radiusWorldPx = Math.Max(0f, radiusWorldPx);
        Nickname = nickname;
    }

    /// <summary>
    /// Optional human-readable name for debugging and lookup.
    /// </summary>
    public string? Nickname { get; }

    /// <summary>
    /// Gets or sets whether this reveal source is currently active.
    /// </summary>
    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (_enabled == value)
                return;

            _enabled = value;
            _owner.ForceRefresh();
        }
    }

    /// <summary>
    /// Gets or sets the reveal center in world-space pixels.
    /// </summary>
    public PointF CenterWorldPx
    {
        get => _centerWorldPx;
        set
        {
            if (_centerWorldPx == value)
                return;

            _centerWorldPx = value;
            _owner.ForceRefresh();
        }
    }

    /// <summary>
    /// Gets or sets the reveal radius in world-space pixels.
    /// </summary>
    public float RadiusWorldPx
    {
        get => _radiusWorldPx;
        set
        {
            float clamped = Math.Max(0f, value);

            if (Math.Abs(_radiusWorldPx - clamped) < 0.0001f)
                return;

            _radiusWorldPx = clamped;
            _owner.ForceRefresh();
        }
    }

    /// <summary>
    /// Gets or sets the reveal intensity from 0..1.
    /// </summary>
    /// <remarks>
    /// 1 fully removes darkness at the center; lower values create weaker vision / dimmer reveal.
    /// </remarks>
    public float Intensity
    {
        get => _intensity;
        set
        {
            float clamped = Math.Clamp(value, 0f, 1f);

            if (Math.Abs(_intensity - clamped) < 0.0001f)
                return;

            _intensity = clamped;
            _owner.ForceRefresh();
        }
    }

    /// <summary>
    /// Moves the reveal source to a new world-space position.
    /// </summary>
    /// <param name="centerWorldPx">The center in world pixels.</param>
    public void MoveTo(PointF centerWorldPx)
    {
        CenterWorldPx = centerWorldPx;
    }

    /// <summary>
    /// Sets the reveal radius in world-space pixels.
    /// </summary>
    /// <param name="radiusWorldPx">The radius in world pixels.</param>
    public void SetRadius(float radiusWorldPx)
    {
        RadiusWorldPx = radiusWorldPx;
    }

    internal void SyncFromTrackedLight(PointF centerWorldPx, float radiusWorldPx, float intensity)
    {
        bool changed =
            _centerWorldPx != centerWorldPx ||
            Math.Abs(_radiusWorldPx - radiusWorldPx) >= 0.0001f ||
            Math.Abs(_intensity - intensity) >= 0.0001f;

        if (!changed)
            return;

        _centerWorldPx = centerWorldPx;
        _radiusWorldPx = Math.Max(0f, radiusWorldPx);
        _intensity = Math.Clamp(intensity, 0f, 1f);
        _owner.ForceRefresh();
    }
}
