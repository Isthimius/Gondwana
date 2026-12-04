using Gondwana.Timers;

namespace Gondwana.Drawing.Direct;

public abstract partial class DirectDrawingBase
{
    /// <summary>
    /// Occurs when a fade transition initiated by <see cref="FadeTo"/>, <see cref="FadeIn"/>,
    /// or <see cref="FadeOut"/> completes.
    /// </summary>
    /// <remarks>
    /// This event is raised on the frame where the fade animation reaches its target opacity.
    /// Use this to chain animations or trigger logic after fade transitions.
    /// </remarks>
    public event EventHandler<DirectDrawingBase>? FadeToCompleted;

    // Fade/opacity state
    private float _opacity = 1f; // 0..1
    private float _fadeFrom, _fadeTo;
    private float _fadeDurationSec, _fadeElapsedSec;
    private bool _isFading;

    /// <summary>
    /// Gets or sets a value indicating whether this direct drawing should be automatically hidden
    /// when its opacity reaches zero during fade transitions.
    /// </summary>
    /// <value>
    /// <see langword="true"/> to automatically hide when fully transparent (default);
    /// <see langword="false"/> to keep the object visible even at zero opacity.
    /// </value>
    /// <remarks>
    /// When enabled, setting <see cref="Opacity"/> to 0 or completing a <see cref="FadeOut"/>
    /// will set <see cref="Visible"/> to <see langword="false"/>. Conversely, increasing opacity
    /// above zero will restore visibility.
    /// </remarks>
    public bool HideWhenFullyTransparent { get; set; } = true;

    // Reveal state
    private float _revealT = 1f; // 0 = hidden, 1 = fully shown
    private RevealDirection _revealDir = RevealDirection.LeftToRight;

    // optional tween state
    private bool _revealAnimating;
    private float _revealElapsedSec, _revealDurationSec;
    private Func<float, float>? _revealEasing;
    private float _revealStart = 1f, _revealTarget = 1f;

    /// <summary>
    /// Gets or sets the current opacity of this direct drawing.
    /// </summary>
    /// <value>
    /// A floating-point value between 0.0 (fully transparent) and 1.0 (fully opaque).
    /// Default is 1.0.
    /// </value>
    /// <remarks>
    /// <para>
    /// Setting opacity automatically marks the affected regions as dirty. Values outside the 0..1
    /// range are clamped. Very small changes (less than 0.0001) are ignored to avoid unnecessary redraws.
    /// </para>
    /// <para>
    /// If <see cref="HideWhenFullyTransparent"/> is enabled:
    /// <list type="bullet">
    /// <item><description>Setting opacity to 0 automatically sets <see cref="Visible"/> to <see langword="false"/>.</description></item>
    /// <item><description>Increasing opacity above 0 automatically sets <see cref="Visible"/> to <see langword="true"/>.</description></item>
    /// </list>
    /// </para>
    /// <para>
    /// For animated opacity transitions, use <see cref="FadeTo"/>, <see cref="FadeIn"/>, or <see cref="FadeOut"/>.
    /// </para>
    /// </remarks>
    public float Opacity
    {
        get => _opacity;
        set
        {
            var clamped = Math.Clamp(value, 0f, 1f);

            if (Math.Abs(clamped - _opacity) < 0.0001f)
                return;

            _opacity = clamped;

            if (HideWhenFullyTransparent && _opacity <= 0f)
                Visible = false;
            else if (_opacity > 0f)
                Visible = true;

            ForceRefresh();
        }
    }

    /// <summary>
    /// Instantly sets the opacity to the specified value without animation.
    /// </summary>
    /// <param name="opacity">The target opacity value (0.0 to 1.0).</param>
    /// <returns>This <see cref="DirectDrawingBase"/> instance for method chaining.</returns>
    /// <remarks>
    /// This is equivalent to setting the <see cref="Opacity"/> property directly. It is provided
    /// for fluent-style API usage and method chaining. The value is clamped to the 0..1 range.
    /// </remarks>
    public DirectDrawingBase SetOpacity(float opacity)
    {
        Opacity = opacity;
        return this;
    }

    /// <summary>
    /// Initiates a smooth fade transition to the specified target opacity over the given duration.
    /// </summary>
    /// <param name="targetOpacity">The target opacity value (0.0 to 1.0).</param>
    /// <param name="durationSec">The duration of the fade in seconds. Minimum value is 0.0001 seconds.</param>
    /// <returns>This <see cref="DirectDrawingBase"/> instance for method chaining.</returns>
    /// <remarks>
    /// <para>
    /// The fade animation uses linear interpolation and is updated each frame by <see cref="Update"/>.
    /// When the fade completes, the <see cref="FadeToCompleted"/> event is raised.
    /// </para>
    /// <para>
    /// If the target opacity is greater than zero, <see cref="Visible"/> is automatically set to
    /// <see langword="true"/> to ensure the object is rendered during the fade. If
    /// <see cref="HideWhenFullyTransparent"/> is enabled and the target is zero, the object will
    /// be hidden when the fade completes.
    /// </para>
    /// <para>
    /// Starting a new fade cancels any previous fade operation. To cancel a fade without starting
    /// a new one, call <see cref="CancelFade"/>.
    /// </para>
    /// </remarks>
    public DirectDrawingBase FadeTo(float targetOpacity, float durationSec)
    {
        _fadeFrom = _opacity;
        _fadeTo = Math.Clamp(targetOpacity, 0f, 1f);
        _fadeDurationSec = Math.Max(0.0001f, durationSec);
        _fadeElapsedSec = 0f;
        _isFading = true;

        if (_fadeTo > 0f)
            Visible = true; // ensure we draw during fade-in

        ForceRefresh();

        return this;
    }

    /// <summary>
    /// Fades this direct drawing from its current opacity to fully opaque over the specified duration.
    /// </summary>
    /// <param name="durationSec">The duration of the fade-in in seconds.</param>
    /// <returns>This <see cref="DirectDrawingBase"/> instance for method chaining.</returns>
    /// <remarks>
    /// This is a convenience method equivalent to calling <c>FadeTo(1.0f, durationSec)</c>.
    /// If the current opacity is already zero or very close to zero, it is set to exactly 0
    /// before starting the fade to ensure a clean transition from invisible to visible.
    /// </remarks>
    public DirectDrawingBase FadeIn(float durationSec)
    {
        if (_opacity <= 0f)
            Opacity = 0f;

        return FadeTo(1f, durationSec);
    }

    /// <summary>
    /// Fades this direct drawing from its current opacity to fully transparent over the specified duration.
    /// </summary>
    /// <param name="durationSec">The duration of the fade-out in seconds.</param>
    /// <returns>This <see cref="DirectDrawingBase"/> instance for method chaining.</returns>
    /// <remarks>
    /// <para>
    /// This is a convenience method equivalent to calling <c>FadeTo(0.0f, durationSec)</c>.
    /// If <see cref="HideWhenFullyTransparent"/> is enabled, the object will be automatically
    /// hidden when the fade completes.
    /// </para>
    /// <para>
    /// Use this for smooth disappearance effects. Combine with the <see cref="FadeToCompleted"/>
    /// event to perform cleanup or trigger subsequent logic after the fade-out finishes.
    /// </para>
    /// </remarks>
    public DirectDrawingBase FadeOut(float durationSec)
    {
        return FadeTo(0f, durationSec);
    }

    /// <summary>
    /// Cancels any active fade transition, leaving the opacity at its current value.
    /// </summary>
    /// <returns>This <see cref="DirectDrawingBase"/> instance for method chaining.</returns>
    /// <remarks>
    /// After calling this method, the fade animation stops immediately and <see cref="Opacity"/>
    /// remains at its current value. The <see cref="FadeToCompleted"/> event will not be raised
    /// for the cancelled fade.
    /// </remarks>
    public DirectDrawingBase CancelFade()
    {
        _isFading = false;
        return this;
    }

    /// <summary>
    /// Instantly sets the reveal progress to the specified value without animation.
    /// </summary>
    /// <param name="t01">The reveal progress from 0.0 (fully hidden) to 1.0 (fully shown).</param>
    /// <returns>This <see cref="DirectDrawingBase"/> instance for method chaining.</returns>
    /// <remarks>
    /// <para>
    /// The reveal effect progressively clips the rendering based on the <see cref="SetRevealDirection"/>.
    /// At 0.0, the entire drawing is clipped; at 1.0, the full drawing is visible. Values are clamped
    /// to the 0..1 range.
    /// </para>
    /// <para>
    /// This method sets the reveal progress immediately. For animated reveal transitions, use
    /// <see cref="RevealTo"/>.
    /// </para>
    /// </remarks>
    public DirectDrawingBase SetReveal(float t01)
    {
        _revealT = Math.Clamp(t01, 0f, 1f);
        ForceRefresh();
        return this;
    }

    /// <summary>
    /// Sets the direction from which the reveal animation progresses.
    /// </summary>
    /// <param name="dir">The reveal direction (left-to-right, right-to-left, top-to-bottom, or bottom-to-top).</param>
    /// <returns>This <see cref="DirectDrawingBase"/> instance for method chaining.</returns>
    /// <remarks>
    /// The reveal direction determines how the clip rectangle grows as the reveal progresses from 0 to 1.
    /// For example, <see cref="RevealDirection.LeftToRight"/> reveals the drawing from the left edge first,
    /// progressively showing more to the right as the reveal value increases.
    /// </remarks>
    public DirectDrawingBase SetRevealDirection(RevealDirection dir)
    {
        _revealDir = dir;
        ForceRefresh();
        return this;
    }

    /// <summary>
    /// Initiates a smooth reveal animation to the specified target progress over the given duration,
    /// optionally using a custom easing function.
    /// </summary>
    /// <param name="t01">The target reveal progress from 0.0 (fully hidden) to 1.0 (fully shown).</param>
    /// <param name="durationSec">The duration of the reveal animation in seconds. Minimum value is 0.0001 seconds.</param>
    /// <param name="easing">
    /// An optional easing function that transforms the linear progress (0..1 input) to the desired
    /// interpolation curve (0..1 output). If <see langword="null"/>, linear interpolation is used.
    /// </param>
    /// <returns>This <see cref="DirectDrawingBase"/> instance for method chaining.</returns>
    /// <remarks>
    /// <para>
    /// The reveal animation is updated each frame by <see cref="Update"/>. The easing function,
    /// if provided, allows custom animation curves such as ease-in, ease-out, or elastic effects.
    /// </para>
    /// <para>
    /// Starting a new reveal animation cancels any previous reveal operation. The animation starts
    /// from the current reveal value and interpolates to the target.
    /// </para>
    /// </remarks>
    public DirectDrawingBase RevealTo(float t01, float durationSec, Func<float, float>? easing = null)
    {
        _revealAnimating = true;
        _revealElapsedSec = 0f;
        _revealDurationSec = Math.Max(0.0001f, durationSec);
        _revealEasing = easing;
        // target is t01; we'll lerp in Update
        _revealTarget = Math.Clamp(t01, 0f, 1f);
        _revealStart = _revealT;
        return this;
    }

    /// <summary>Stops an active reveal animation at its current progress.</summary>
    /// <returns>This drawing for fluent configuration.</returns>
    public DirectDrawingBase CancelReveal()
    {
        _revealAnimating = false;
        return this;
    }

    // Update records the shared tick only after fade callbacks and reveal advancement finish.
    private void AdvancePresentationAnimations(long tick)
    {
        // Advance fade tween
        if (_isFading)
        {
            float dt = HighResTimer.GetDuration(_lastTick, tick);

            _fadeElapsedSec += dt;
            float timeElapsed = Math.Clamp(_fadeElapsedSec / _fadeDurationSec, 0f, 1f);
            // linear; swap in easing if you like
            _opacity = _fadeFrom + (_fadeTo - _fadeFrom) * timeElapsed;

            if (HideWhenFullyTransparent)
                Visible = _opacity > 0f; // hides when hit zero

            ForceRefresh();

            if (timeElapsed >= 1f)
            {
                _isFading = false;
                FadeToCompleted?.Invoke(this, this);
            }
        }

        // Advance reveal tween
        if (_revealAnimating)
        {
            float dt = HighResTimer.GetDuration(_lastTick, tick);
            _revealElapsedSec = Math.Min(_revealElapsedSec + dt, _revealDurationSec);

            float u = _revealElapsedSec / _revealDurationSec;
            _revealT = (_revealEasing is null ? u : _revealEasing(u));
            _revealT = _revealStart + (_revealTarget - _revealStart) * _revealT;

            ForceRefresh();

            if (_revealElapsedSec >= _revealDurationSec)
                _revealAnimating = false;
        }
    }

    /// <summary>
    /// Defines the direction from which a reveal animation progressively displays the direct drawing.
    /// </summary>
    /// <remarks>
    /// The reveal effect uses clipping to progressively show portions of the drawing. The direction
    /// determines which edge starts visible and how the visible region expands as the reveal progresses
    /// from 0.0 to 1.0.
    /// </remarks>
    public enum RevealDirection
    {
        /// <summary>
        /// Reveals the drawing from the left edge toward the right edge.
        /// </summary>
        LeftToRight,

        /// <summary>
        /// Reveals the drawing from the right edge toward the left edge.
        /// </summary>
        RightToLeft,

        /// <summary>
        /// Reveals the drawing from the top edge toward the bottom edge.
        /// </summary>
        TopToBottom,

        /// <summary>
        /// Reveals the drawing from the bottom edge toward the top edge.
        /// </summary>
        BottomToTop
    }
}
