`DirectDrawing` is Gondwana’s system for engine-managed visuals that are not tiles in a layer grid.

This includes things like:

- images
- rectangles and geometric overlays
- text
- SVG graphics
- particles
- ambient image effects
- debug visuals
- HUD and screen-space overlays
- world-space decorative elements

Direct drawings are **retained objects**, not one-off drawing commands. Once created, they participate in the engine’s update and rendering lifecycle until they are disposed.

---

## Two important modes

Every direct drawing belongs to one of two coordinate modes:

- `DirectDrawingMode.SceneLayer`
- `DirectDrawingMode.View`

### SceneLayer mode

A drawing associated with a `SceneLayer` exists in **world space**.

Its bounds are expressed in world pixels, and rendering is affected by:

- camera position
- zoom
- viewport projection
- the owning layer's parallax

This is appropriate for things that should appear to exist in the game world:

- world labels
- selection rectangles
- decorative images
- particle effects
- debugging markers

For example:

```csharp
var marker = new DirectRectangle(
    Color.Red,
    renderSurfaceHost,
    sceneLayer,
    new Rectangle(500, 300, 64, 64),
    "target-marker");
```

The rectangle is positioned at `(500, 300)` **in world pixels**.

### View mode

A drawing associated with a `View` exists in **screen space**.

Its bounds are expressed in screen pixels and are not affected by camera movement.

This is useful for:

- HUD elements
- status displays
- screen-space text
- diagnostic overlays
- viewport decorations

```csharp
var panel = new DirectRectangle(
    Color.Black,
    renderSurfaceHost,
    view,
    new Rectangle(20, 20, 240, 80),
    "status-panel");
```

That panel remains at the same screen location even while the camera moves through the world.

---

## Core type hierarchy

The DirectDrawing system is built around a small set of interfaces and base classes.

[![DirectDrawing hierarchy](diagrams/direct-drawing-class-diagram.svg)](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/direct-drawing-class-diagram.svg)

[View full-size SVG](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/direct-drawing-class-diagram.svg) · [PlantUML source](https://github.com/Isthimius/Gondwana/blob/master/Solution%20Items/documentation/direct-drawing-class-diagram.puml)

`IDirectDrawable` extends `IDrawable` and `IDisposable`. `DirectDrawingMovableBase` adds `IDirectCompositeChild` and a `MovementController`; `DirectComposite` implements the child and container contracts directly. The generic darkness base shares mask rendering and tracking, while its concrete overlays retain view- and scene-layer-specific projection.

`DirectComposite` is slightly different from the normal drawing classes: it participates in the DirectDrawing lifecycle but does not itself render pixels. Instead, it manages other direct drawings as a group.

---

## IDirectDrawable

`IDirectDrawable` is the basic contract for anything managed by the DirectDrawing system.

Among other things, it exposes:

- the owning `RenderSurfaceHostBase`
- the `DirectDrawingMode`
- `ScreenBounds`
- `WorldBounds`
- visibility and Z-order through `IDrawable`
- per-frame `Update()`
- disposal/lifetime notification

Most applications will not implement `IDirectDrawable` directly. The provided base classes handle the engine integration for you.

---

## DirectDrawingBase

`DirectDrawingBase` provides the shared rendering behavior for concrete direct drawings.

It handles:

- automatic registration with `DirectDrawingManager`
- visibility
- opacity
- fade transitions
- reveal animations
- Z-order
- world-space vs screen-space positioning
- projection of world bounds through a `View`
- dirty-region invalidation
- disposal and manager cleanup

Concrete classes are mainly responsible for implementing the actual Skia drawing operation through `OnDraw()`.

Conceptually, a custom direct drawing can be as simple as:

```csharp
public sealed class CrosshairDrawing : DirectDrawingBase
{
    public CrosshairDrawing(
        RenderSurfaceHostBase host,
        View view,
        Rectangle bounds)
        : base(
            host,
            DirectDrawingMode.View,
            sceneLayer: null,
            view,
            screenBounds: bounds,
            worldBounds: null,
            nickname: "crosshair")
    {
    }

    protected override void OnDraw(
        BackbufferBase backbuffer,
        RectangleF bounds)
    {
        using var paint = new SKPaint
        {
            Color = SKColors.Red,
            StrokeWidth = 2
        };

        float cx = bounds.Left + bounds.Width / 2f;
        float cy = bounds.Top + bounds.Height / 2f;

        backbuffer.Canvas.DrawLine(
            bounds.Left, cy,
            bounds.Right, cy,
            paint);

        backbuffer.Canvas.DrawLine(
            cx, bounds.Top,
            cx, bounds.Bottom,
            paint);
    }
}
```

The base class still handles where and when it is rendered.

---

## DirectDrawingMovableBase

`DirectDrawingMovableBase` extends `DirectDrawingBase` with the standard Gondwana movement system.

It implements `IDirectCompositeChild` and owns a `MovementController`.

Direct drawings always move in pixel space:

- **world pixels** for `SceneLayer` drawings
- **screen pixels** for `View` drawings

This means normal movement features can be applied to a direct drawing without the drawing implementation having to manage its own position integration.

```csharp
marker.Movement.MoveTo(
    new Vector2(800, 450),
    durationSec: 1.0f);
```

Movement updates the drawing's position, which in turn invalidates the appropriate drawing regions.

---

## Built-in direct drawings

Gondwana includes several concrete DirectDrawing types.

### `DirectRectangle`

A general-purpose rectangle primitive supporting features such as:

- fill and outline
- independent border color
- stroke width
- rounded corners
- dashed borders
- pattern fills
- blend modes
- color pulsing

Useful for panels, selection boxes, debug bounds, indicators, backgrounds, and other geometric visuals.

### Geometric primitives

- `DirectLine`: a single line, initially diagonal; use `SetEndpoints` to change its direction.
- `DirectPolyline`: an open sequence of connected points.
- `DirectPolygon`: a closed point sequence, optionally filled.
- `DirectEllipse`: an ellipse, or a circle with square bounds.
- `DirectPath`: SVG path-data geometry, including curves and multiple contours, fitted to its bounds.

These are retained, movable drawings, not one-frame canvas operations. Construct them with a host, view or scene layer, and bounds, just like a rectangle. They participate in the existing movement, visibility, opacity, ordering, clipping, composite, and disposal lifecycle. Use `SetColor` and `SetStrokeWidth` (screen pixels) to configure the outline; a zero stroke width disables it. Polygon, ellipse, and path support `SetFillColor` (null clears the fill). Geometry and strokes stay within the registered drawing bounds. Line, polyline, and polygon points use normalized local coordinates, where (0, 0) is the upper-left and (1, 1) is the lower-right. Path data is fitted to its bounds independently along each axis.

```csharp
using var polygon = new DirectPolygon(
    Color.White,
    renderSurfaceHost,
    view,
    new Rectangle(20, 20, 100, 80),
    [new PointF(0.5f, 0), new PointF(1, 1), new PointF(0, 1)])
    .SetFillColor(Color.SteelBlue)
    .SetStrokeWidth(2f);
```

Use `DirectDrawingBase.OnDraw` and the backbuffer canvas for advanced custom rendering.

### `DirectImage`

Draws an `SKImage` or `SKBitmap`.

It supports:

- stretching, fitting and filling
- centered and pixel-perfect scaling
- source rectangles
- tinting
- rotation
- configurable anchors
- blend modes
- filtering

It is useful when you need an image as an independently managed drawable rather than as part of a tilesheet/layer structure.

### `DirectSvg`

Draws an `SvgResource`.

SVG content is rasterized lazily and cached according to the destination size, allowing vector assets to participate in the same DirectDrawing system as bitmap images.

### `TextBlock`

A retained text drawing with considerably more functionality than simply calling `DrawText`.

It supports:

- multiline text
- wrapping
- horizontal and vertical alignment
- padding
- text backgrounds
- shadow and outline effects
- automatic font shrinking
- text reveal/typewriter effects
- text color pulsing

Reveal counts refer to the original text's UTF-16 characters, including spaces and line
separators that layout does not draw. For example, a CRLF line break consumes two counts.
Changing text during an active reveal retains the visible count, clamped to the new text.
Word reveal recalculates its boundaries and continues with the next not-fully-revealed
word. It preserves the reveal rate and punctuation settings, resets accumulated time,
and warms up on the next update. `SetText` itself does not raise reveal events.

### `ImageInstanceLayer`

`ImageInstanceLayer` manages a collection of lightweight `ImageInstance` objects inside one direct drawing.

Each instance can maintain its own:

- bounds
- velocity
- rotation
- tint

This is intended for effects involving a relatively small number of persistent visual objects, such as:

- drifting clouds
- fog patches
- leaves
- embers
- background debris

See [[ImageInstanceLayer]] for a cloud example with per-instance motion and recycling.

### `ParticleSurface`

`ParticleSurface` is Gondwana's built-in DirectDrawing particle system.

It maintains a pool of `Particle` instances and one or more `ParticleEmitter` configurations.

Emitters control values such as:

- emission rate
- spawn position and distribution
- lifetime
- velocity
- size
- color and tint
- gravity
- blend mode
- optional particle images

Multiple emitters can share one `ParticleSurface`. See [[Particles]] for emitter settings and examples.

### Lighting and transitions

See [[Direct Lighting and Darkness]] for torch glows, light groups, and darkness overlays. For view and layer transitions or a whole-view camera shake, see [[Using the Effects System]].

---

## DirectComposite

`DirectComposite` groups multiple movable direct drawings around a shared anchor.

For example, suppose a status display consists of:

- a background rectangle
- an icon
- a text label

Instead of moving and fading each object separately, they can be placed in a composite.

```csharp
var group = new DirectComposite(
    renderSurfaceHost,
    DirectDrawingMode.View,
    new PointF(100, 40),
    "status-display");

group.Add(
    panel,
    keepCurrentOffset: false,
    explicitLocalOffsetPx: Vector2.Zero);

group.Add(
    label,
    keepCurrentOffset: false,
    explicitLocalOffsetPx: new Vector2(12, 8));
```

Moving the composite moves its children while preserving their local offsets:

```csharp
group.SetPosition(300, 40);
```

Operations can also be applied recursively:

```csharp
group.SetOpacity(0.75f);
group.FadeOut(0.25f);
group.SetIsVisible(false);
group.SetZOrder(10_000);
```

Composites can contain other composites, making nested groups possible.

There are several deliberate constraints:

- all children must belong to the same `RenderSurfaceHostBase`
- all children must use the same `DirectDrawingMode`
- scene-layer children must belong to the same `SceneLayer`
- view children must belong to the same `View`
- a child can belong to only one composite
- cyclic composite relationships are rejected

These rules keep coordinate ownership unambiguous.

---

## Composite interfaces

Two small interfaces support composition without requiring `DirectComposite` to know about every concrete drawing class.

### `IDirectCompositeChild`

An `IDirectCompositeChild` is a drawable that can participate in a composite.

In addition to `IDirectDrawable`, it is an `IMovable` and exposes the operations a parent needs to manage it:

- position
- visibility
- Z-order
- opacity
- fading
- `SceneLayer` or `View` association

`DirectDrawingMovableBase` implements this interface, which is why the normal built-in drawing primitives can be added directly to a `DirectComposite`.

### `IDirectCompositeContainer`

`IDirectCompositeContainer` represents something that owns composite children.

Its basic contract is deliberately small:

```csharp
Children
Add(...)
Remove(...)
Clear()
```

`DirectComposite` implements both `IDirectCompositeChild` and `IDirectCompositeContainer`.

That is what allows composites to be nested recursively.

---

## DirectDrawingManager

All direct drawings are centrally tracked by `DirectDrawingManager`.

The manager:

- automatically receives newly created direct drawings
- removes them when they are disposed
- updates registered drawings during the foreground pass
- filters drawings by `SceneLayer`
- filters drawings by `View`
- provides lookup by nickname
- produces deterministic render ordering

The manager sorts each query by `ZOrder`, then by `Nickname` using ordinal comparison. This is the final order for view overlays. The layer renderer merges world drawings with tiles and sprites and uses an ID comparison when a draw-order tie involves a direct drawing. Give overlapping drawings distinct Z values when their order matters. See [[Rendering Order and Z-Order]].

Normally, application code does not need to manually register a direct drawing. Construction and disposal take care of manager membership automatically.

```csharp
using var marker = new DirectRectangle(
    Color.Yellow,
    renderSurfaceHost,
    sceneLayer,
    new Rectangle(100, 100, 32, 32),
    "spawn-point");
```

Creating `marker` registers it.

Disposing it removes it.

---

## Why DirectDrawing exists

Tiles and sprites cover many game-engine rendering needs, but not all visual content naturally belongs in a tile grid or sprite abstraction.

DirectDrawing provides an engine-native escape hatch without bypassing the engine itself.

A direct drawing still gets:

- lifecycle management
- update participation
- coordinate-space handling
- camera projection
- dirty-region integration
- Z-ordering
- movement
- opacity and animation
- composition

The drawing implementation gets freedom over **what** is rendered while Gondwana continues to manage **where, when, and in what order** it is rendered.

---

## Mental model

A useful way to think about the major drawing systems is:

- **tiles** — structured scene cells
- **sprites** — engine-managed world actors
- **direct drawings** — engine-managed custom visuals
- **direct composites** — groups of custom visuals sharing position and behavior

---

## Where to read next

Core infrastructure:

- [`Gondwana/Drawing/Direct/IDirectDrawable.cs`](https://isthimius.github.io/Gondwana/api/latest/IDirectDrawable_8cs_source.html)
- [`Gondwana/Drawing/Direct/IDirectCompositeChild.cs`](https://isthimius.github.io/Gondwana/api/latest/IDirectCompositeChild_8cs_source.html)
- [`Gondwana/Drawing/Direct/IDirectCompositeContainer.cs`](https://isthimius.github.io/Gondwana/api/latest/IDirectCompositeContainer_8cs_source.html)
- [`Gondwana/Drawing/Direct/DirectDrawingBase.cs`](https://isthimius.github.io/Gondwana/api/latest/DirectDrawingBase_8cs_source.html)
- [`Gondwana/Drawing/Direct/DirectDrawingMovableBase.cs`](https://isthimius.github.io/Gondwana/api/latest/DirectDrawingMovableBase_8cs_source.html)
- [`Gondwana/Drawing/Direct/DirectDrawingManager.cs`](https://isthimius.github.io/Gondwana/api/latest/DirectDrawingManager_8cs_source.html)
- [`Gondwana/Drawing/Direct/DirectComposite.cs`](https://isthimius.github.io/Gondwana/api/latest/DirectComposite_8cs_source.html)

Built-in drawings:

- [`Gondwana/Drawing/Direct/DirectRectangle.cs`](https://isthimius.github.io/Gondwana/api/latest/DirectRectangle_8cs_source.html)
- [`Gondwana/Drawing/Direct/DirectShapeBase.cs`](https://isthimius.github.io/Gondwana/api/latest/DirectShapeBase_8cs_source.html)
- [`Gondwana/Drawing/Direct/DirectLine.cs`](https://isthimius.github.io/Gondwana/api/latest/DirectLine_8cs_source.html)
- [`Gondwana/Drawing/Direct/DirectPolyline.cs`](https://isthimius.github.io/Gondwana/api/latest/DirectPolyline_8cs_source.html)
- [`Gondwana/Drawing/Direct/DirectPolygon.cs`](https://isthimius.github.io/Gondwana/api/latest/DirectPolygon_8cs_source.html)
- [`Gondwana/Drawing/Direct/DirectEllipse.cs`](https://isthimius.github.io/Gondwana/api/latest/DirectEllipse_8cs_source.html)
- [`Gondwana/Drawing/Direct/DirectPath.cs`](https://isthimius.github.io/Gondwana/api/latest/DirectPath_8cs_source.html)
- [`Gondwana/Drawing/Direct/DirectImage.cs`](https://isthimius.github.io/Gondwana/api/latest/DirectImage_8cs_source.html)
- [`Gondwana/Drawing/Direct/DirectSvg.cs`](https://isthimius.github.io/Gondwana/api/latest/DirectSvg_8cs_source.html)
- [`Gondwana/Drawing/Direct/TextBlock.cs`](https://isthimius.github.io/Gondwana/api/latest/TextBlock_8cs_source.html)
- [`Gondwana/Drawing/Direct/ImageLayer/*`](https://github.com/Isthimius/Gondwana/tree/master/Gondwana/Drawing/Direct/ImageLayer)
- [`Gondwana/Drawing/Direct/Particles/*`](https://github.com/Isthimius/Gondwana/tree/master/Gondwana/Drawing/Direct/Particles)

---

## Periodic layer content

SceneLayer-bound drawings repeat with their layer's world-space period vectors, including copies several periods away. View-bound drawings remain fixed. See [[SceneLayer Wrapping]] for instance selection and refresh behavior.

## Interactive video

`DirectVideo` in `Gondwana.Video` is the drawable video primitive. It supports
normal DirectComposite movement/ownership via `DirectDrawingMovableBase` and
uses the existing video decoder/frame handoff.
[`VideoWidget`](https://github.com/Isthimius/Gondwana/tree/master/Gondwana.Video.Widgets)
in the optional `Gondwana.Video.Widgets` bridge adds Widget input, focus and
opt-in dragging around that primitive. Choose the wrapper when video should
participate in `WidgetInputRouter`; use the primitive when only drawing is needed.
