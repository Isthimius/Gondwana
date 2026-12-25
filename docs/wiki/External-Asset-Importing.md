# External Asset Importing

Gondwana Studio and the Gondwana CLI can import supported Godot 3.x and Godot 4.x TileSets and sprite actors, Godot 4 tile scenes, Tiled TMX/TSX
content, and Aseprite sprites into native Gondwana authoring formats.
Import is a one-time conversion, not live foreign-format runtime support.
Games load ordinary GTS, GANI, GSPR and GSCN files through existing serializers.
Godot, Tiled and Aseprite do not need to be installed.

## Workflow

The Windows release bundle includes the External Import plugin. Open the **External Asset Importer** panel in Studio from **View**. If it is missing, check **Plugins → Manage Plugins…** and restart Studio after enabling the plugin. Choose Auto-detect or
a format, a source file, and an output directory. The directory defaults to the
current Studio working directory. **Analyze** lists proposed files, their logical member identities, and diagnostics
without writing anything. **Import** is enabled only after successful analysis.
Changing inputs invalidates the analysis. Work runs in a cancellable background
task; completion is presented on Studio's UI thread.

Red errors block the whole import. Amber warnings identify omitted or defaulted source
features. Blue informational messages explain metadata and geometry differences.
After a successful import, the green summary counts the files written.
Review warnings before importing. Parsing and native validation finish before
files are staged. Output files are replaced only with explicit overwrite enabled.
Cancellation or a commit failure rolls back files already committed when possible;
if recovery fails, the error identifies the staging directory containing backups.
This is not a transaction against external applications editing the same files.

Successful import refreshes the working-directory browser, logs generated paths,
and opens the primary scene, sprite template or tilesheet document. Existing open documents retain Studio's
normal activation behavior; import does not discard unsaved editor changes.

## Command-line workflow

The CLI uses the same import providers and conversion transaction as Studio.

```sh
gondwana import formats
gondwana import analyze ./Tiled/world.tmx -o ./Assets
gondwana import convert ./Tiled/world.tmx -o ./Assets
```

Both analyze and convert require an explicit output directory. Use
`--format <id>` to select a provider listed by `import formats`, or omit it for
automatic extension detection. Use `--overwrite` to explicitly allow replacement
of generated outputs. Analysis never writes files; conversion revalidates source
data and conflicts before committing. Diagnostics include severity and code;
errors return exit code 1.

## Support matrix

| Source | Supported conversion | Explicit limitations |
| --- | --- | --- |
| Godot 3.x TileSet (`format=2`) | Text .tres resources, single tiles, atlas tiles, underlying autotile atlas geometry, multiple tile IDs/textures, region offsets, tile sizes and spacing → grouped GTS | No binary .res or .tscn scenes. Autotile bitmask/priority/fallback/icon-selection semantics are not preserved. Collision, navigation, occlusion, materials, normal maps, modulation, offsets, z-index and unfamiliar metadata are diagnosed and omitted. No GANI is generated; AnimatedTexture traversal is unsupported. |
| Godot 4 `.tres` TileSet | Text atlas sources, multiple images, margins/separation, single- and multi-cell atlas tiles, sparse atlas diagnostics, animation layout/speed/per-frame durations → grouped GTS/GANI | No `.res` or scene collections; use the `.tscn` provider for tile scenes. Multi-cell tiles become named regions containing their full atlas rectangles; animation frames have distinct regions when needed. Alternatives, TileData, terrain, polygons, navigation, proxies and custom metadata are diagnosed and omitted. Random animation starts warn. |
| Godot 3 / 4 `.tscn` sprite actor | One static `Sprite` / `Sprite2D` → GTS and GSPR. An `AnimationPlayer` adds GANI cycles. A flat `AnimationTree` also adds its state machine. | Supports whole textures, in-bounds integer texture regions, uniform frame grids, discrete and linear integer `frame` tracks, and forward loops. Crossfades, blends, expressions and synchronized transitions require baking or simplification. |
| Godot 3 / 4 `.tscn` animated sprite | One `AnimatedSprite` / `AnimatedSprite2D` with `SpriteFrames` → GTS, GANI and GSPR. | Whole images and integer atlas regions. One auxiliary `AnimationPlayer` is supported. Isolate the sprite from any `AnimationTree`. |
| Godot 4 `.tscn` tile scene | Legacy TileMap (`format = 2` cell data) and TileMapLayer (version 0 byte records), external `.tres` and embedded TileSets, multiple atlas sources, animations, negative coordinates, integer translations, visibility, layer order, H/V/transpose flags → GSCN plus one grouped GTS and GANI per atlas source | Orthogonal cells only. A plain Node root and Node2D translation/visibility/z-order ancestors are supported. Nontrivial transforms, Y sorting, proxies, alternatives, undeclared tiles, incompatible artwork dimensions, transposed rectangular tiles with mixed-parity dimensions (which require half-pixel anchoring), and unsupported tile ancestors block import. No general scene conversion or scene instancing. Scripts, cameras, physics, navigation, terrain rules and appearance overrides are diagnosed and omitted. |
| Tiled `.tsx` | Single image atlas, margin/spacing, exact RGB mask, looping tile animations with millisecond timing → GTS/GANI | No image collections or per-tile subrectangles. Embedded atlas images with base64 data (optionally zlib/gzip-compressed) are decoded and written as PNG outputs. Nonzero tile offsets still require TMX context. Wang/terrain, properties, and transformation metadata warn and are omitted. A single unrotated rectangular collision object per tile becomes GTS frame collision metadata; unsupported or ambiguous shapes warn and are omitted. |
| Tiled `.tmx` | Finite and chunked orthogonal/isometric maps normalized into finite GSCN layers, single-rectangle tileset collisions, external/embedded atlas tilesets grouped into one GTS document per map, multiple tilesets in one layer, sparse empty cells, visibility/order, integer pixel offsets, equal-axis parallax, animation references, all eight H/V/diagonal tile orientations → GSCN plus GTS/GANI | No staggered, hexagonal or oblique maps. Tiled's infinite flag affects only source layout, never Gondwana wrapping or dynamic allocation. H/V/diagonal flags become native TileTransform placements. The retained hex-only 120-degree bit is cleared with a warning on supported maps. Oversized atlas frames are mapped to GTS region overhang (top/right, with bottom-left tile-layer anchoring), subject to the current render-query culling fringe; tilesets using `tilerendersize="grid"` instead draw at map-cell size. Smaller-than-cell frames, drawing offsets requiring negative overhang and grid `preserve-aspect-fit` are unsupported. Representable drawing offsets are preserved as top/bottom/left/right OH. Object/image layers are omitted with warnings; opacity/tint/blend modes are omitted with warnings. Unequal-axis parallax warns and defaults to 1. |
| Aseprite `.ase` / `.aseprite` | RGBA, grayscale, indexed palettes/transparency, raw/zlib/linked cels, visibility, Normal blending, opacity, groups, cel z-order, tags and mixed timing → PNG/GTS/GANI | No tilemaps, non-Normal artwork blends, precise/scaled cel bounds, non-square pixel aspect ratios, external dependencies, ICC or custom gamma. Reference guide layers are omitted from the rendered PNG with warnings (including their blend mode and cels). Other metadata chunks are diagnosed and omitted. |

Standalone TSX and embedded TMX tilesets may use an atlas `<image format="png">`
with a `<data encoding="base64">` child instead of `<image source="...">`.
Supported raster formats are PNG, JPEG, BMP, GIF, and WebP; image data may be
uncompressed or use zlib/gzip. The importer decodes and normalizes embedded
images into generated `<tileset-basename>-atlas.png` files, referenced by GTS
in the output directory. Generated image files participate in normal analysis,
overwrite protection, and transactional staging; no additional source image
dependency is required. Compressed and decompressed input are limited to 64 MiB,
and decoded images to 64 million pixels. Unsupported compression and malformed
image data block import without writing files. Per-tile embedded images within
image-collection tilesets remain unsupported.

### Tiled tile collisions

Tiled tileset `<tile><objectgroup><object ... /></objectgroup></tile>` data
supports **one unrotated rectangle per tile**. The rectangle's integer
`x`, `y`, `width`, and `height` coordinates are measured from the
tile artwork's upper-left corner. The importer writes a per-frame
`CollisionAdjust` and `CollisionType.Blocking` into GTS. Negative
insets are supported when a rectangle extends outside the artwork bounds.
Frames without collision objects retain `CollisionType.None`.
This is a geometry conversion only: Tiled does not prescribe a runtime
collision response, so ordinary rectangles are imported as solid/blocking.

For TMX/GSCN imports, each placed tile that has supported collision
metadata receives an explicit collision adjustment and Blocking type,
including when the original tile is animated. The source tile's collision
box stays fixed across its animation frames; native tile transforms also
transform its collision bounds. Existing grid/collision defaults and
scene collision profiles are unchanged.

Multiple collision objects, polygons, ellipses, capsules, polylines,
points, rotation, fractional coordinates, and custom object metadata are
**not** approximated. These emit a `tiled.collision.unsupported` warning
and the entire affected tile's collision geometry is omitted. Tile
collision groups with nonzero offsets are similarly omitted. When
`tilerendersize="grid"` changes the rendered size relative to the source
tile image, collision scaling is omitted with a warning. Tiled map-level
object layers remain unsupported, independent of tileset collisions.

TMX supports XML tile elements, CSV, uncompressed base64, base64+zlib and
base64+gzip, including each chunk's payload in Tiled infinite maps. Zstd is
explicitly unsupported. Chunked layers are converted to ordinary finite GSCN
grids using their authored chunk bounds, including negative coordinates;
`OriginPx` preserves original world placement. The `infinite` source flag
does not set native wrapping, so `WrapHorizontally` and `WrapVertically`
remain false. Sparse gaps are implicit empty cells. Layers can have independent
bounds, with a leading empty column added for odd-sized isometric cell geometry
when needed to preserve exact pixel anchors. Duplicate/overlapping chunks,
mixed inline and chunk payloads, invalid extents and excessively large grids
block the import. Chunk data is limited to 16 million source cells per layer,
16 million finite grid cells, and 16,384 chunks. Completely empty infinite
layers become empty 1×1 native layers. Groups flatten recursively with
inherited visibility, offsets and parallax. Isometric placement uses Gondwana's
rhombic coordinates and compensates for Tiled's map origin.
Non-default orthogonal render order and nonzero map parallax origins are errors;
these cannot be reproduced by the current scene mapping.

For example, a 32×32 Tiled atlas tile on a 32×24 TMX map cell imports
with a GTS frame size of 32×32 and `Overhang.Top = 8`. An atlas tile
of 40×40 on a 32×24 map cell imports with `Overhang.Top = 16` and
`Overhang.Right = 8`. The atlas pixels are not cropped or resampled;
Gondwana uses the expanded draw rectangle when rendering. TMX imports
derive OH from the map-cell dimensions and Tiled tileset drawing offsets.
For example, the official Tiled 64×64-on-64×32 isometric example with a
16-pixel downward tile offset imports with `Overhang.Top = 16` and
`Overhang.Bottom = 16`. The source frame remains 64×64.
Importing a TSX alone cannot determine map-relative overhang, and nonzero
tile offsets still require TMX context.

For atlas frames larger than the map cell (including `tilerendersize="grid"`), with Tiled H/V/diagonal GID flags, conversion accepts
transformations only when Gondwana's oriented draw bounds preserve Tiled's
bottom-left tile-layer placement. For example, flipping a top-only overhang
horizontally is supported; flipping it vertically would move the overhang to
the bottom and is rejected with an explicit diagnostic. Full multi-axis
flipping remains supported for ordinary tiles without OH.

Gondwana's render candidate query currently searches a bounded fringe around
visible grid cells rather than examining all offscreen tiles. TMX import rejects
overhangs beyond a conservative envelope where the runtime could miss visible
artwork. For orthogonal maps, each overhang side may extend by at most one
map-cell dimension on that axis; for rhombic isometric maps, the constraints
also account for combined horizontal and vertical displacement. For example,
a 32×128 frame on a 32×24 grid is rejected rather than imported with
potentially disappearing artwork. The limit applies only to conversion; it
does not change how the engine renders existing native GTS files.


## Names and paths

Names are normalized, lowercased and sanitized by one shared helper. Windows
reserved filenames are protected on every platform. Duplicate outputs or logical
keys produce errors; there are no automatic `(2)` suffixes. Existing files are
protected by default. Source files/dependencies cannot be overwritten as outputs.
Analysis also checks logical keys in other native files directly in the output
directory. Files that cannot be inspected produce a warning; it does not search
unrelated directories or asset archives for global name collisions.

For Godot 4, `terrain.tres` produces one `terrain.gts` document regardless of
the number of atlas sources. A single source uses the logical name `terrain`;
multiple sources become members named `terrain.source.0`, `terrain.source.2`,
etc. Godot animation keys append `.tile.X.Y` to the source's logical name,
and every generated GANI references the shared `terrain.gts` document.
For Godot 3, one tile ID produces `terrain.gts` with logical name `terrain`.
Multiple tile IDs share that document with member names `terrain.tile.0`,
`terrain.tile.3`, etc., even when they use different image textures. The
serialized tile display name does not override these deterministic names.

Standalone TSX uses its sanitized tileset name as the logical name and filename
for its single-member GTS; animated tiles share `terrain-animations.gani`, with keys
such as `terrain.tile.17`. A TMX import instead groups **all** referenced external
and embedded tilesets into one `<map-basename>.gts` document, preserving each
tileset's logical name and independent image path. GSCN sources for every tileset
refer to the same grouped GTS path but retain distinct logical selectors. GANI
tilesheet sources also refer to that grouped path; generated animation files
remain grouped per tileset (`<tileset-basename>-animations.gani`). Embedded
tilesets retain map-basename-plus-firstgid identifiers for the generated
animation filenames. Importing a TSX by itself does not change this behavior.
When re-importing a TMX into a directory containing legacy per-tileset GTS files,
manually move or remove files whose logical keys are now in the map-level GTS.
Overwrite does not bypass logical-key checks against other native files, so the
import is blocked without changing outputs until those legacy files are cleaned up.

Definition dependencies use paths relative to the output directory whenever
possible, with `/` separators. Existing atlas images remain source dependencies;
keep or copy those images when moving imported content. No staging paths are
serialized. Godot `res://` paths resolve from the nearest ancestor containing
`project.godot` when available. Standalone TileSets without a project file
resolve `res://` relative to the source `.tres` directory instead; place referenced
textures at those relative paths. Missing textures remain errors, but creating a
dummy Godot project file is not required.

## Generated documents and grouping

A physical native output file contains a `Definitions` document. Each member has its own logical identity (`Name` for GTS, `Key` for GANI/GSPR/GSND, and `ID` for GSCN). The Studio preview lists all identities beside the single output path. The shared pipeline collects typed members, validates complete documents using the core serializers, and serializes each document once before transactional staging.

Grouping is chosen by each provider's output filenames. Aseprite groups tags from a sprite into one GANI document. Tiled groups tile animations from a tileset into `<tileset-basename>-animations.gani`; TMX scene references retain each animation key while sharing that path. A TMX map's GTS definitions share one physical document while standalone TSX imports remain single-member. Godot 4 groups animations per atlas source into `<source-basename>-animations.gani`. Godot 3 and 4 group all GTS members from the same source TileSet into one physical GTS document, and TMX produces one GSCN per map. The pipeline also accepts grouped GSPR template definitions, GSND resources, and scene or tilesheet collections from providers; Godot actor imports produce one bound sprite template per actor.

The plan assigns generated-source provenance to all native members and retains each serializer's existing persistence rules (GSPR and GSND load provenance is not serialized). Cross-definition references retain logical selectors and output-relative paths. Duplicate identities within or across generated documents of the same type are errors, as are conflicts with any member of other native documents directly in the output directory.

External conversion creates complete output documents. Overwrite replaces a destination file in full; it never appends to an existing `Definitions` collection. Use an editor's **Import definition…** command to combine existing native definitions interactively. External conversion does not relocate existing referenced resources or change GAF packaging.

## Godot sprite actors

Select the actor’s own `.tscn` in **External Asset Importer** or pass it to the CLI. Keep the extracted Godot project together so the importer can resolve `res://` textures and external text resources. The GTS references the source image, and the GSPR keeps the saved sprite frame. Studio opens the GSPR after conversion.

- A static sprite, such as the sample chest, produces a tilesheet and a sprite template. A texture region becomes the tilesheet region at its original pixel coordinates.
- A standalone `AnimationPlayer`, such as the sample fox, adds a GANI with its named sprite-frame clips. Open the GANI’s **Animations** pane to play a cycle. The template lists the cycles as sources. An autoplay setting selects the starting cycle. With no autoplay, the sprite starts on its authored frame. The editor’s `RESET` clip is skipped unless explicitly selected for playback.
- A player bound to an `AnimationTree`, such as the Adventurer, adds the graph’s cycles and state machine to the GANI and binds that machine to the sprite template. Use **Set state** in Preview to test its states.

### AnimatedSprite and AnimatedSprite2D

Select the scene containing a single animated sprite. Keep its embedded or external text `SpriteFrames` resource and image dependencies together. Each image becomes a member of the same GTS document. Each distinct atlas rectangle becomes a one-cell region, so clips can reuse artwork without repacking pixels. An omitted atlas region uses the whole image. Zero width or height uses the corresponding image dimension. All frames across the actor must share one size because the sprite retains its initial render dimensions. Pad smaller frames to a common canvas before importing.

An actor can also have one `AnimationPlayer` for effects such as color flashes, movement or audio. Studio and the CLI report omitted tracks and keep the sprite’s own cycles, saved pose and autoplay. If an enabled value or Bézier track controls the sprite’s frame, animation, playback or frame library, the importer identifies the conflicting clip and path. Disable that track or bake its behavior into `SpriteFrames` first. Disabled tracks are ignored. The editor’s `RESET` clip is skipped unless set to autoplay.

Open the GANI to inspect each named cycle. Boolean loop flags and numeric one-shot, repeating and ping-pong modes map to native cycle types. Godot 3 frames last one tick each. Godot 4 frame durations count ticks. The importer divides ticks by the animation FPS and the node’s positive `speed_scale`. For example, two ticks at 6 FPS and normal speed last one third of a second.

The GSPR stores the selected animation’s saved frame. Godot 3 uses `playing` to start the selected cycle. Godot 4 can autoplay a different cycle. Without autoplay the selected cycle stays assigned with **Start animation** off. Playback starts at the beginning of a cycle. Partial frame progress is omitted.

Remove empty clips and null frames before import. Bake nonzero atlas margins or reversed playback into the artwork or frame order first. Isolate a single sprite when an actor uses separate nodes for layers such as eyes and body.

### AnimationPlayer examples

| Try this project | Actor scene | Runtime check |
| --- | --- | --- |
| [A Key’s Path, Godot 3](https://github.com/geegaz/A-Key-s-Path/tree/d5bf78c419a02ea3e22c44eba2fb77f2296cbd51) | `Scenes/Gameplay/Player.tscn` | Call `sprite.SetState("die")`. The one-shot returns the sprite to `idle`. |
| [Adventurer, Godot 4](https://github.com/godotrecipes/ai_behavior_demos/tree/0b2ad43703152c53104d216102ad71cadbb6b42f) | `adventurer.tscn` | Call `sprite.SetState("attack1")`. The sword swing finishes and the sprite returns to `idle`. |
| Fox from the same Godot 4 project | `pet.tscn` | Open `pet.gani` and play `pet.tail_wag`. The GSPR starts on the fox’s saved frame until a cycle is played. |

Run these commands from the corresponding extracted project roots:

```sh
gondwana import convert Scenes/Gameplay/Player.tscn -o ./native
gondwana import convert adventurer.tscn -o ./native
```

Load the GTS, then the GANI cycles and machines, then the GSPR template. Place two sprites from the template and trigger the action on one. The other keeps its current state. For a Studio-only check, open the GANI state machine preview and select the action state.

Godot 3 supplies animations through the player's `anims/` entries and the initial state through `start_node`. Godot 4 supplies animation libraries and an automatic edge from `Start`. When the tree omits `active`, Godot 3, 4.0 and 4.1 default to paused. Starting in 4.2 it defaults to playing. The importer reads the project version when needed and warns if it has to assume the newer default. Both versions can use local subresources and external text resources. Enabled direct travel maps to `SetState`. Automatic Boolean conditions become per-sprite inputs, and an automatic **At End** edge waits for the source state's one-shot cycle to finish. Godot's lower numeric priority wins. For equal priorities, the last declared matching Godot edge wins.

Actors driven by an AnimationPlayer use the `frame` of one uniform-grid sprite sheet. Clips may share artwork or be reused by several states. The importer reports omitted tracks, scripts, gameplay nodes and transforms. For state-machine actors, replicate scripted decisions with `SetState` or Boolean inputs. A scene containing only scripts or collision shapes has no artwork to import. A map containing actor instances follows the tile-scene workflow.

## Godot tile scenes

Choose **Godot 3 / 4 Actor or Godot 4 Tile Scene (.tscn)** or Auto-detect in Studio. Godot text
formats 3 and 4 are recognized; TileMapLayer data can use base64 or numeric
`PackedByteArray` values. The test fixtures were saved with official Godot 4.3
and 4.4 builds. Older Godot 3 TileMap layouts and unknown byte-data versions
are rejected rather than guessed.

In the Adventurer example project, `tile_map.tscn` enables Y sorting on both the root TileMap and its `ground` layer. To try the map with fixed layer ordering, turn off **Y Sort Enabled** in both places in a copy of the scene and analyze that copy. The characters are imported separately from their own scenes.

Each imported tile layer uses its occupied bounding rectangle. Cell coordinates
are rebased to nonnegative GSCN indices, and the layer's `OriginPx` compensates
for the original coordinates and accumulated integer Node2D translations.
This preserves world positions, including tiles left of or above the Godot
origin. Empty layers become empty 1×1 grids. A layer exceeding one million
cells in its bounding rectangle must be split before import. Visibility includes
ancestor visibility and the tile layer's enabled state. Layers are ordered by
effective Godot z-index, then source order, with unique native ZOrder values.
Native layer IDs use `<scene-name>.layer.<source-order-ordinal>` so legacy
TileMap layers cannot collide with child node paths. Diagnostics retain Godot
node/layer paths for locating the source of a problem.

For `level.tscn`, all referenced TileSets share `level.gts`. Logical identities
are scene-scoped: `level.tileset.0.source.3`, for example. TileSet ordinals follow
first reference order; repeated references to the same TileSet are reused.
A TileSet with one atlas omits the `.source.ID` suffix. Embedded and external
TileSets use the same converter as standalone `.tres` import. Each atlas's
animations share `<atlas-name>-animations.gani` (multi-source filenames use
`-source-ID`); GSCN and GANI retain logical selectors into `level.gts`.
Textures resolve relative to their owning `.tres` or `.tscn`, with `res://`
resolved from the nearest `project.godot` ancestor, or the owning file's directory
when no project file exists. Textures remain external image dependencies.

The scene mapping requires selected artwork dimensions to match logical cell
dimensions. Named multi-cell regions are usable only when their resulting frame
size matches the logical cell. Texture-origin offsets, per-tile rendering
overrides, custom alternatives, proxy remapping and nonorthogonal TileSets block
scene import. Geometry-affecting hierarchy properties such as rotation, scaling,
skew, top-level transforms and Y sorting must be removed or baked before import.
Unsupported leaf nodes are omitted with warnings; a tile node beneath an
unsupported ancestor blocks import. Plain Node is allowed only at the root;
intermediate non-CanvasItem nodes break Godot inheritance and are not flattened.
Effective z-index outside Godot's canvas range also blocks import. Scripts are not executed. Metadata such as
physics, navigation and terrain definitions may warn without blocking when it
does not affect the explicit tile placement being converted.

Runtime loading uses the existing native registries: load all GTS members, then
GANI cycles, then materialize GSCN. The scene's dependency sources remain
authoring references; they do not introduce automatic foreign-resource loading.

## Godot multi-cell regions

Godot 4 `size_in_atlas` values larger than one cell are represented as named
GTS regions (for example, `tile-0-0`). Their image rectangle includes the
texture-region cells and any inter-cell separation pixels. Animated multi-cell
tiles use per-frame regions such as `tile-0-0-frame-1`; GANI frames reference
those regions at local frame coordinate (0, 0). The default atlas grid remains
available for normal-size tiles. This preserves visual slicing geometry without
claiming to preserve Godot terrain rules or collision metadata. Unsupported or
out-of-bounds spans are diagnosed with atlas source, tile coordinate and frame.

## Aseprite layout and playback

Every rendered frame retains the full canvas size. The atlas uses deterministic
rows bounded to approximately 4096 pixels; each populated row gets a GTS region,
so an incomplete final row introduces no phantom frames. Total decoded canvas
pixels are limited to 64 million and atlas dimensions to 16384 pixels.

Tags produce sanitized animation keys in one `<sprite-basename>.gani` document. Forward and reverse loops use
Repeating; ping-pong and reverse ping-pong use PingPong with the appropriate
sequence order. Positive repeat counts expand to a finite Simple sequence (up to
100000 frame occurrences); ping-pong repeats count directional passes. Untagged
sprites get one `all` animation. Timing uses per-frame `DurationSeconds`.

See [[GANI Files|GANI-Files]] for timing and [[GTS Files|GTS-Files]] for trailing
margin compensation. Animation graphs and game-specific animation state logic
are outside this importer.

Format references: [Tiled TMX](https://doc.mapeditor.org/en/stable/reference/tmx-map-format/),
[Godot TileSetAtlasSource](https://docs.godotengine.org/en/stable/classes/class_tilesetatlassource.html),
[Aseprite binary specification](https://github.com/aseprite/aseprite/blob/main/docs/ase-file-specs.md).
