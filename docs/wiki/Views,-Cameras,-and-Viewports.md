A View is Gondwana’s answer to the question: what part of the world is being shown, and where is it being shown on screen?

A view combines two things:
- a Camera — what world-space region you are looking at
- a Viewport — where that image appears on the render surface

This separation is deliberate. The camera moves through world space. The viewport does not. The viewport only defines a screen-space rectangle and zoom behavior.

---

## Camera
The Camera stores a world-space upper-left position in pixels. It can:
- snap instantly
- center on points or tiles
- smoothly follow a target at the center or a configurable normalized viewport anchor
- pan over time
- clamp itself to world bounds
- use a dead zone for less twitchy follow behavior

When the camera moves, Gondwana marks the scene for a full refresh. That is expected: changing the camera changes what every visible layer should look like.

---

## Viewport
The viewport uses absolute logical backbuffer pixels. Resizing the window changes presentation scaling. See [[Backbuffers]] for how a logical resolution change affects the viewport.

The viewport defines
- target screen rectangle
- zoom level
- optional screen offset
- derived visible world size

Viewport zoom is animated independently from camera movement. This makes “zoom toward cursor” and cinematic pan/zoom behavior possible without mixing concerns.

---

## Why View matters
Because rendering flows through views, multiple cameras are not a bolt-on feature. Split-screen, picture-in-picture, minimaps, and layered overlays are natural outcomes of the model.

---

## Mental model
- Camera = “where am I looking in the world?”
- Viewport = “where does that view appear on screen?”
- View = both, together

---

## Where to read next

- [[Using Views and Cameras]]
- [[Parallax and Multi-View Rendering]]
- [`Gondwana/Rendering/Views/View.cs`](https://isthimius.github.io/Gondwana/api/latest/View_8cs_source.html)
- [`Gondwana/Rendering/Views/Camera.cs`](https://isthimius.github.io/Gondwana/api/latest/Camera_8cs_source.html)
- [`Gondwana/Rendering/Views/Viewport.cs`](https://isthimius.github.io/Gondwana/api/latest/Viewport_8cs_source.html)
- [`Gondwana/Rendering/Views/ViewManager.cs`](https://isthimius.github.io/Gondwana/api/latest/ViewManager_8cs_source.html)

---

## Cameras in periodic worlds

Wrapped layer axes allow continuous camera movement; non-wrapped axes retain clamping. Following selects the target image nearest the current follow anchor, which is the camera center for the legacy centered-follow APIs. Movable-target follow helpers use the followed object's layer for topology; delegate-based follow and other camera uses select the first visible layer in scene insertion order. See [[SceneLayer Wrapping]] for projected-axis clamping and mixed-layer behavior.
