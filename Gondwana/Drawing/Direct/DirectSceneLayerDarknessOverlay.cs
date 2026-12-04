using System.Drawing;
using Gondwana.Rendering;
using Gondwana.Rendering.Backbuffers;
using Gondwana.Scenes;

namespace Gondwana.Drawing.Direct;

/// <summary>
/// Renders a world-bounded darkness/fog overlay as a scene-layer direct drawing.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="DirectSceneLayerDarknessOverlay"/> is the SceneLayer-bound sibling of
/// <see cref="DirectDarknessOverlay"/>. Use it for darkness, mist, smoke, or fog that
/// physically belongs to a specific <see cref="SceneLayer"/> instead of to a player/view.
/// </para>
/// <para>
/// The overlay darkens only its own <see cref="DirectDrawingBase.WorldBounds"/> and only participates in
/// the render pass of its own <see cref="SceneLayer"/>. It can track <see cref="DirectRadialLight"/>
/// instances from that same layer, but it intentionally refuses lights from other layers. That keeps
/// this helper modular and avoids introducing cross-layer light spill, shadows, or bouncing.
/// </para>
/// <para>
/// This class is useful for world effects such as swamp fog, dust clouds, magical darkness regions,
/// poison haze, room-local darkness, and other atmosphere that should be visible to every view that
/// can see that part of the layer.
/// </para>
/// </remarks>
public sealed class DirectSceneLayerDarknessOverlay : DirectDarknessOverlayBase<DirectSceneLayerDarknessOverlay.RevealSource>
{
    /// <summary>
    /// Initializes a new scene-layer darkness/fog overlay.
    /// </summary>
    /// <param name="renderSurfaceHost">The render surface host that owns the drawing.</param>
    /// <param name="sceneLayer">The layer this darkness/fog belongs to.</param>
    /// <param name="worldBounds">The world-space region affected by the darkness/fog.</param>
    /// <param name="nickname">Optional friendly name for debugging and lookup.</param>
    public DirectSceneLayerDarknessOverlay(
        RenderSurfaceHostBase renderSurfaceHost,
        SceneLayer sceneLayer,
        Rectangle worldBounds,
        string? nickname = null)
        : base(
            renderSurfaceHost,
            DirectDrawingMode.SceneLayer,
            sceneLayer,
            view: null,
            screenBounds: null,
            worldBounds: worldBounds,
            nickname: nickname)
    {
        ZOrder = 20_000;
        RebuildDarknessPaint();
    }

    /// <summary>
    /// Gets or sets the world-space region affected by the darkness/fog.
    /// </summary>
    public Rectangle DarknessWorldBounds
    {
        get => WorldBounds;
        set => WorldBounds = value;
    }

    /// <summary>
    /// Fluent helper to set the darkness/fog world bounds.
    /// </summary>
    /// <param name="worldBounds">The bounds in world pixels.</param>
    /// <returns>This instance for fluent chaining.</returns>
    public DirectSceneLayerDarknessOverlay SetDarknessWorldBounds(Rectangle worldBounds)
    {
        DarknessWorldBounds = worldBounds;
        return this;
    }

    /// <summary>
    /// Fluent helper to set the darkness tint.
    /// </summary>
    /// <param name="color">The color to apply.</param>
    /// <returns>This instance for fluent chaining.</returns>
    public DirectSceneLayerDarknessOverlay SetDarknessColor(Color color)
    {
        DarknessColor = color;
        return this;
    }

    /// <summary>
    /// Fluent helper to set the darkness opacity.
    /// </summary>
    /// <param name="opacity">The opacity, from zero (transparent) to one (opaque).</param>
    /// <returns>This instance for fluent chaining.</returns>
    public DirectSceneLayerDarknessOverlay SetDarknessOpacity(byte opacity)
    {
        DarknessOpacity = opacity;
        return this;
    }

    /// <summary>
    /// Fluent helper to set the fully-revealed radius ratio.
    /// </summary>
    /// <param name="ratio">The ratio.</param>
    /// <returns>This instance for fluent chaining.</returns>
    public DirectSceneLayerDarknessOverlay SetInnerClearRadiusRatio(float ratio)
    {
        InnerClearRadiusRatio = ratio;
        return this;
    }

    /// <summary>
    /// Fluent helper to set the midpoint radius ratio.
    /// </summary>
    /// <param name="ratio">The ratio.</param>
    /// <returns>This instance for fluent chaining.</returns>
    public DirectSceneLayerDarknessOverlay SetMidpointRadiusRatio(float ratio)
    {
        MidpointRadiusRatio = ratio;
        return this;
    }

    /// <summary>
    /// Fluent helper to set the midpoint reveal strength.
    /// </summary>
    /// <param name="strength">The strength.</param>
    /// <returns>This instance for fluent chaining.</returns>
    public DirectSceneLayerDarknessOverlay SetMidpointStrength(float strength)
    {
        MidpointStrength = strength;
        return this;
    }

    /// <inheritdoc />
    protected override void OnDraw(BackbufferBase backbuffer, RectangleF destRectScreen)
    {
        if (destRectScreen.Width <= 0f || destRectScreen.Height <= 0f || WorldBounds.Width <= 0 ||
            WorldBounds.Height <= 0)
            return;

        base.OnDraw(backbuffer, destRectScreen);
    }

    private protected override RevealSource CreateRevealSource(PointF centerWorldPx, float radiusWorldPx, string? nickname) =>
        new(this, centerWorldPx, radiusWorldPx, nickname);

    private protected override bool CanTrackLayer(SceneLayer? sceneLayer) => ReferenceEquals(sceneLayer, SceneLayer);

    private protected override (PointF Center, float Radius) ProjectRevealSource(RevealSource source, RectangleF destRectScreen)
    {
        var centerScreen = WorldPointToDrawRect(source.CenterWorldPx, destRectScreen);
        float radiusScreen = WorldRadiusToDrawRadius(source.RadiusWorldPx, destRectScreen);
        return (centerScreen, radiusScreen);
    }

    private PointF WorldPointToDrawRect(PointF worldPx, RectangleF destRectScreen)
    {
        float scaleX = destRectScreen.Width / WorldBounds.Width;
        float scaleY = destRectScreen.Height / WorldBounds.Height;

        return new PointF(
            destRectScreen.Left + (worldPx.X - WorldBounds.Left) * scaleX,
            destRectScreen.Top + (worldPx.Y - WorldBounds.Top) * scaleY);
    }

    private float WorldRadiusToDrawRadius(float radiusWorldPx, RectangleF destRectScreen)
    {
        float scaleX = destRectScreen.Width / WorldBounds.Width;
        float scaleY = destRectScreen.Height / WorldBounds.Height;

        return Math.Max(Math.Abs(radiusWorldPx * scaleX), Math.Abs(radiusWorldPx * scaleY));
    }

    /// <summary>
    /// Represents a single world-space reveal source used by a <see cref="DirectSceneLayerDarknessOverlay"/>.
    /// </summary>
    public sealed class RevealSource : DirectDarknessRevealSource
    {
        internal RevealSource(
            DirectSceneLayerDarknessOverlay owner,
            PointF centerWorldPx,
            float radiusWorldPx,
            string? nickname)
            : base(owner, centerWorldPx, radiusWorldPx, nickname)
        {
        }
    }
}
