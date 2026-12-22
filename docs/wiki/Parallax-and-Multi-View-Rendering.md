`SceneLayer.Parallax` sets how much a camera movement shifts that layer on screen. A layer shares its parallax setting across views. Each view applies its own camera and zoom.

For example, use a slower scroll for the distant landscape behind the player.

```csharp
mountains.Parallax = 0.5f;
gameplay.Parallax = 1f;
```

When the camera moves 100 world pixels to the right, the mountains move 50 screen pixels to the left at zoom 1. The gameplay layer moves 100. At zoom 2 those distances double. A factor above 1 makes a nearby foreground scroll faster. A factor of 0 removes camera motion, but the layer still responds to zoom. For a HUD that stays the same size, use a view-bound [[DirectDrawing]].

---

## Multi-view rendering

After binding the scene, give each player a separate camera. This example replaces the existing view layout with a vertical split.

```csharp
host.ViewManager.ConfigureVerticalSplit(leftZoom: 1f, rightZoom: 2f);

var left = host.ViewManager.Views[0];
var right = host.ViewManager.Views[1];

left.Camera.FollowCentered(playerOne);
right.Camera.FollowCentered(playerTwo);
```

Use the view under the pointer and the layer being picked. For example, if a click falls inside the right viewport, `right.ScreenPxToGrid(gameplay, screenPx)` accounts for the right camera, zoom and gameplay parallax. Pass absolute logical screen coordinates. See [[Coordinate Spaces]] for raw platform input.

---

## Overlap behavior

A minimap or picture-in-picture view can overlap the main view. Give the inset a higher `ZOrder` when calling `AddView`. By default, its rectangle clips the views below it. While a view has a fade, reveal or offset applied, the renderer also draws the underlying views so they can show through. See [[Using the Effects System]].

---

## Where to read next

- [[Using Views and Cameras]] covers custom layouts, picture-in-picture and camera controls.
- [[Rendering Order and Z-Order]] explains how view order relates to layers and sprites.
- [`Gondwana/Scenes/SceneLayer.cs`](https://isthimius.github.io/Gondwana/api/latest/SceneLayer_8cs_source.html)
- [`Gondwana/Rendering/Views/View.cs`](https://isthimius.github.io/Gondwana/api/latest/View_8cs_source.html)
- [`Gondwana/Rendering/Views/ViewManager.cs`](https://isthimius.github.io/Gondwana/api/latest/ViewManager_8cs_source.html)
- [`Gondwana/Rendering/RenderSurfaceHost.cs`](https://isthimius.github.io/Gondwana/api/latest/RenderSurfaceHost_8cs_source.html)
