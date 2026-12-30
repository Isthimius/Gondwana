A Scene is Gondwana’s top-level world container. It owns its layers, collision groups, collision profiles and navigation profiles. A render surface binds to a Scene when the engine draws a frame.

A SceneLayer is where most playable world content actually lives. Each layer has:
- its own tile grid
- its own coordinate system
- its own parallax factor
- its own dirty-region RefreshQueue
- its own collision registry and resolver
- its own visibility and z-order

This is one of Gondwana’s most important architectural foundations: the engine does not treat “the world” as a single flat canvas. Instead, it treats the world as a stack of independently managed layers.

---

## Why that matters
The bitmap renderer uses each layer’s refresh queue to redraw changed regions and the content behind them. Wrapping or view effects can require full composition. Desktop GL and browser WebGL compose complete views for each new scene frame. See [[Dirty Regions and Refresh Queues]] and [[Rendering Pipeline]].

---

## Mental model
Think of a Scene as a folder, and each SceneLayer as a transparent sheet inside it:
- some layers move slower (Parallax < 1)
- some move normally (Parallax = 1)
- some can move faster (Parallax > 1)
- each can use a different projection model
- each can be hidden, reordered, shifted, or wrapped

---

## Key details
- Scene.VisibleSceneLayers is cached and sorted by ascending ZOrder
- structural layer changes mark Scene.FullRefreshNeeded = true
- layer origin is in world pixels
- tile addressing is still layer-local
- collision groups live at scene level, but layers expose them as a convenience
- `scene.NavigationProfiles` defines [terrain rules for sprites](Navigation-Profiles) across all its layers

---

## Tile storage and inspection

Use `layer[column, row]`, `layer[point]`, `foreach` over the layer, `GridColumnCount`, and
`GridRowCount` to inspect the grid. Tile properties, including `CurrentFrame`, `Transform`,
`ZOrder` and `EnableFog`, remain editable. The former `SceneLayerTileArray` property has
been removed; there is no public backing array or array replacement setter. Construct
layers through the existing Scene APIs and replace layers through their owner.

Grid inspection no longer disables the fixed-grid snapshot optimization. Tile property
changes still maintain eligibility and render invalidation. The layer privately tracks
transformed tiles from their current transform and removes disposed tiles, preserving
bounds expansion, wrapping, rendering order checks and GPU diagnostics.

`Scene.SceneLayers` and `ViewManager.Views` remain cached live read-only views. Their
owning Scene and ViewManager APIs control membership; the contained objects stay mutable.

## Where to read next
- [[Tiles and Tile-Based SceneLayers]] — fixed grid cells, tiles, adjacency, wrapping, animation, and collision
- [[Rendering Order and Z-Order]] — how layers and their drawables are stacked
- [[Coordinate Systems]] — how layer grid coordinates project into world pixels
- [[Parallax and Multi-View Rendering]] — how layers move through views
- [`Gondwana/Scenes/Scene.cs`](https://isthimius.github.io/Gondwana/api/latest/Scene_8cs_source.html)
- [`Gondwana/Scenes/SceneLayer.cs`](https://isthimius.github.io/Gondwana/api/latest/SceneLayer_8cs_source.html)
- [`Gondwana/Rendering/RefreshQueue.cs`](https://isthimius.github.io/Gondwana/api/latest/RefreshQueue_8cs_source.html)

## Global scene membership

`Engine.Instance.Managers.Scenes` owns ordered registration, lookup, enumeration and cleanup.
Constructing a Scene registers it; disposal unregisters it. `Scene.Empty` remains excluded
and non-disposable. `Get(id)` is case-sensitive and returns the first registered match;
IDs may change after registration, including during GSCN materialization, and duplicates
remain permitted. `GetAll()` is a cached live read-only view, `GetIDs()` a detached list,
and `Count` excludes Scene.Empty. Access retains the engine-thread contract.

`Clear()` disposes registered scenes. Scene disposal releases render binding and detaches
layers; it does not dispose those detached layers. Owners must dispose retained layers to
dispose their grid tiles and unregister their animations. Independent tools use
`SceneManager.Instance`. See [[Engine Architecture Overview]] for the relationship between managers and scene-local collections.

## Drawable queries and local ownership

A Scene owns its layers, collision groups, collision profiles and navigation profiles. Each SceneLayer owns its private fixed-tile grid, collider registry, collision resolver, and refresh queue. Coordinate conversions delegate to its coordinate-system implementation.

The layer's virtual drawable-query entry points delegate selection and ordering to internal static `SceneLayerRenderQuery`. This helper combines grid tiles, sprites, and layer drawings without owning their collections. Fixed-grid snapshot eligibility and its invalidation remain on SceneLayer; bitmap dirty-region rendering and GPU full-frame recording retain their existing behavior.

See the [core class diagram](Architecture-Diagrams#core-class-relationships) and [runtime registry ownership diagram](Architecture-Diagrams#runtime-registry-ownership).

## Authored sprite placements

Each GSCN layer owns a `Sprites` collection. Every placement specifies a GSPR template key, its grid position, optional ID and nickname, and optional explicit overrides. GSPR owns the reusable sprite configuration; GSCN owns where its instances are placed. Loading a scene creates its placements after the scene's collision and navigation profiles exist. Capturing a live scene requires every sprite's exact originating template to remain registered. See [[GSCN Files]] for the placement contract.
