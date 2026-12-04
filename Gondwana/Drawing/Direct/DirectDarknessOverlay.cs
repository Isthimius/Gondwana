using System.Drawing;
using Gondwana.Rendering;
using Gondwana.Rendering.Views;
using Gondwana.Scenes;

namespace Gondwana.Drawing.Direct;

/// <summary>
/// Renders a view-space darkness / fog overlay with optional world-space reveal sources.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="DirectDarknessOverlay"/> is the "other half" of a localized lighting setup.
/// It draws a semi-transparent darkness layer over an entire <see cref="View"/>, then carves
/// out soft reveal regions based on one or more world-space <see cref="RevealSource"/> instances.
/// </para>
/// <para>
/// This is intentionally implemented as a <see cref="DirectDrawingBase"/> in
/// <see cref="DirectDrawingMode.View"/> so it remains modular and take-it-or-leave-it:
/// no renderer-wide lighting system is required.
/// </para>
/// <para>
/// Reveal sources can be controlled manually, can track individual <see cref="DirectRadialLight"/>
/// instances, or can track every light in a <see cref="DirectLightLayer"/>. Tracking is optional;
/// manual reveal sources remain useful for player vision, stealth cones, magic sight, and scripted fog.
/// </para>
/// <para>
/// Dirty-rectangle behavior: because this is a full-view overlay, any visible change typically
/// refreshes the full viewport. That is expected for this style of effect and keeps the feature
/// self-contained.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var lights = new DirectLightLayer(renderSurfaceHost, dungeonLayer);
/// var torch = lights.AddTorchLight(new PointF(520, 320), 110f, nickname: "torch-01");
///
/// var darkness = new DirectDarknessOverlay(renderSurfaceHost, mainView, dungeonLayer, "dungeon-darkness")
///     .SetDarknessColor(Color.Black)
///     .SetDarknessOpacity(190);
///
/// darkness.TrackLight(torch);
///
/// // Later during gameplay:
/// torch.MoveTo(playerWorldCenterPx);
/// // The torch glow and darkness reveal now move together.
/// </code>
/// </example>
public sealed class DirectDarknessOverlay : DirectDarknessOverlayBase<DirectDarknessOverlay.RevealSource>
{
    /// <summary>
    /// Initializes a new darkness/fog overlay that covers a specific view.
    /// </summary>
    /// <param name="renderSurfaceHost">The render surface host that owns the target scene and view.</param>
    /// <param name="view">The target view whose viewport will receive the overlay.</param>
    /// <param name="projectionLayer">
    /// The scene layer used to project world-space reveal sources into screen-space.
    /// In most games this should be the main gameplay/world layer.
    /// </param>
    /// <param name="nickname">Optional friendly name for debugging and lookup.</param>
    public DirectDarknessOverlay(
        RenderSurfaceHostBase renderSurfaceHost,
        View view,
        SceneLayer projectionLayer,
        string? nickname = null)
        : base(
            renderSurfaceHost,
            DirectDrawingMode.View,
            sceneLayer: null,
            view: view,
            screenBounds: view.Viewport.TargetRectPx,
            worldBounds: null,
            nickname: nickname)
    {
        ProjectionLayer = projectionLayer ?? throw new ArgumentNullException(nameof(projectionLayer));
        ZOrder = 20_000;
        RebuildDarknessPaint();
    }

    /// <summary>
    /// Gets the scene layer used to project reveal source world positions into screen coordinates.
    /// </summary>
    public SceneLayer ProjectionLayer { get; }

    /// <summary>
    /// Fluent helper to set the darkness tint.
    /// </summary>
    /// <param name="color">The color to apply.</param>
    /// <returns>This instance for fluent chaining.</returns>
    public DirectDarknessOverlay SetDarknessColor(Color color)
    {
        DarknessColor = color;
        return this;
    }

    /// <summary>
    /// Fluent helper to set the darkness opacity.
    /// </summary>
    /// <param name="opacity">The opacity, from zero (transparent) to one (opaque).</param>
    /// <returns>This instance for fluent chaining.</returns>
    public DirectDarknessOverlay SetDarknessOpacity(byte opacity)
    {
        DarknessOpacity = opacity;
        return this;
    }

    /// <summary>
    /// Fluent helper to set the fully-revealed radius ratio.
    /// </summary>
    /// <param name="ratio">The ratio.</param>
    /// <returns>This instance for fluent chaining.</returns>
    public DirectDarknessOverlay SetInnerClearRadiusRatio(float ratio)
    {
        InnerClearRadiusRatio = ratio;
        return this;
    }

    /// <summary>
    /// Fluent helper to set the midpoint radius ratio.
    /// </summary>
    /// <param name="ratio">The ratio.</param>
    /// <returns>This instance for fluent chaining.</returns>
    public DirectDarknessOverlay SetMidpointRadiusRatio(float ratio)
    {
        MidpointRadiusRatio = ratio;
        return this;
    }

    /// <summary>
    /// Fluent helper to set the midpoint reveal strength.
    /// </summary>
    /// <param name="strength">The strength.</param>
    /// <returns>This instance for fluent chaining.</returns>
    public DirectDarknessOverlay SetMidpointStrength(float strength)
    {
        MidpointStrength = strength;
        return this;
    }

    /// <inheritdoc />
    public override void Update(long tick)
    {
        // Keep the overlay pinned to the current viewport bounds.
        var targetRect = View!.Viewport.TargetRectPx;

        if (ScreenBounds != targetRect)
            ScreenBounds = targetRect;

        base.Update(tick);
    }

    private protected override RevealSource CreateRevealSource(PointF centerWorldPx, float radiusWorldPx, string? nickname) =>
        new(this, centerWorldPx, radiusWorldPx, nickname);

    private protected override bool CanTrackLayer(SceneLayer? sceneLayer) => true;

    private protected override (PointF Center, float Radius) ProjectRevealSource(RevealSource source, RectangleF destRectScreen)
    {
        var centerScreen = View!.WorldPxToScreenPx(ProjectionLayer, source.CenterWorldPx);
        var radiusProbeWorld = new PointF(source.CenterWorldPx.X + source.RadiusWorldPx, source.CenterWorldPx.Y);
        var radiusProbeScreen = View.WorldPxToScreenPx(ProjectionLayer, radiusProbeWorld);
        float screenRadius = Math.Abs(radiusProbeScreen.X - centerScreen.X);
        return (centerScreen, screenRadius);
    }

    /// <summary>
    /// Represents a single world-space reveal source used by a <see cref="DirectDarknessOverlay"/>.
    /// </summary>
    public sealed class RevealSource : DirectDarknessRevealSource
    {
        internal RevealSource(
            DirectDarknessOverlay owner,
            PointF centerWorldPx,
            float radiusWorldPx,
            string? nickname)
            : base(owner, centerWorldPx, radiusWorldPx, nickname)
        {
        }
    }
}
