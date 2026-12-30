A `SpriteTemplate` is Gondwana's reusable, scene-independent configuration for creating ordinary runtime sprites. It belongs to the Core engine in the `Gondwana.Drawing.Sprites` namespace and is managed by `SpriteManager`.

Use templates when several actors share the same initial artwork, rendering properties, animation, or collision configuration, but need independent runtime identities and behavior. Typical examples include enemies, projectiles, pickups, and environmental actors.

## Template versus sprite

| Concept | SpriteTemplate | Sprite |
| --- | --- | --- |
| Purpose | Reusable initial configuration | Live scene actor |
| Identity | Unique logical template key | Runtime GUID and optional nickname |
| Scene layer and position | None | Required |
| Rendering configuration | Initial values | Independently mutable values |
| Animation | Optional cycle key and startup setting | Independent Animator and playback state |
| Movement and collision | Optional navigation profile name and initial collision settings | Own movement controller and collider |
| Rendering and simulation | Does not participate | Participates normally |

Runtime-only sprites can start from a frame. Use a registered template for any sprite that must be [saved with a scene](Sprites#saving-sprites-with-native-definitions).

```mermaid
flowchart TD
    M["SpriteManager"] --> T["Registered SpriteTemplate: Goblin"]
    M --> S1["Live Sprite: guard-01"]
    M --> S2["Live Sprite: guard-02"]
    T -->|"Copy defaults when created"| S1
    T -->|"Copy defaults when created"| S2
    S1 --> L1["Destination layer and position"]
    S2 --> L2["Destination layer and position"]
```

## Creating and using a template

Templates are created through the singleton manager, rather than directly through a public constructor.

```csharp
using System.Drawing;
using System.Numerics;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Tilesheets;

var sprites = SpriteManager.Instance;
var actors = TilesheetRegistry.Instance.LoadFromImageFile(
    "actors",
    "assets/actors.png");

actors.DefaultRegion.TileSize = new Size(32, 48);

var goblin = sprites.CreateTemplate("Goblin");
goblin.Frame = actors.GetFrame(0, 0);
goblin.RenderSize = new Size(32, 48);
goblin.Visible = true;
goblin.CollisionsEnabled = true;
```

No scene or scene layer is needed to register and configure the template. Once a destination layer is available, create as many sprites as needed:

```csharp
var guard1 = sprites.CreateSprite(
    goblin,
    actorLayer,
    new Vector2(5, 10),
    "guard-01");

var guard2 = sprites.CreateSprite(
    goblin,
    actorLayer,
    new Vector2(8, 12),
    "guard-02");
```

The position is in the destination layer's grid coordinate space, including fractional coordinates when needed. The same template can be used with different destination layers or scenes.

The optional `id` argument sets the new sprite's nickname; each sprite receives its own runtime GUID. The template key is not automatically assigned as the nickname.

## Configuration reference

| Property | Meaning | Default |
| --- | --- | --- |
| `Key` | Read-only registration key | Supplied at creation |
| `Frame` | Initial tilesheet frame | Unassigned |
| `RenderSize` | Initial world-pixel dimensions | `Size.Empty` |
| `Visible` | Initial visibility | `false` |
| `ZOrder` | Initial draw order | `1` |
| `Rotation` | Initial rotation in degrees | `0` |
| `HorizAlign` | Horizontal alignment | `Center` |
| `VertAlign` | Vertical alignment | `Bottom` |
| `NudgeX`, `NudgeY` | Initial pixel offsets | `0` |
| `EnableFog` | Initial fog setting | `false` |
| `AnimationKey` | Optional registered cycle key | `null` |
| `AnimationStateMachineKey` | Registered machine key, mutually exclusive with `AnimationKey` | `null` |
| `ValidStates` | Ordered local state names for a sprite without a machine | Empty list |
| `CurrentState` | Starting state, falling back to the machine default or first local name | `null` |
| `StartAnimation` | Start the assigned cycle or activate the machine on creation | `false` |
| `NavigationProfileName` | Named terrain rules resolved in the destination scene | `null` (grid rules) |
| `CollisionProfileName` | Profile resolved in the destination scene | Manager default |
| `AdjustCollisionArea` | Explicit collision adjustment | `null` |
| `AdjustCollisionAreaByFrame` | Follow frame collision adjustments | `false` |
| `CollisionType` | Explicit initial collision type | `null` |
| `CollisionTypeByFrame` | Follow frame collision types | `false` |
| `CollisionsEnabled` | Explicit initial collision-enabled override | `null` |

An empty render size preserves the existing `SpriteManager.SizeNewSpritesToSceneLayer` policy. With that policy enabled, the sprite begins at the destination layer's tile size; otherwise it begins at the frame's tile size.

Like ordinary sprite creation, templates default to invisible. Set `Visible = true` on the template or the created sprite when it should appear.

### Animation

An animation cycle must already be registered with `AnimationManager` before creating a sprite that references it.

```csharp
goblin.AnimationKey = "GoblinWalk";
goblin.StartAnimation = true;
```

Each subsequently created sprite receives a separate cycle instance and its own animator. If `StartAnimation` is false, the cycle is assigned without starting it. Starting a standalone cycle requires a nonblank key and a cycle containing frames.

The template's `Frame` supplies the initial artwork; animation playback may subsequently change it. For cycle registration and playback details, see [[Tile Animation]].

### Sprite states

A template can supply an optional machine binding and starting state. Each sprite gets its own current state, inputs and transition progress. Register the machine and its cycles first. The same API works entirely in C#.

```csharp
var rooster = SpriteManager.Instance.CreateTemplate("rooster");
rooster.Visible = true;
rooster.AnimationStateMachineKey = "rooster.movement";
rooster.CurrentState = "Idle";
rooster.StartAnimation = true;

var first = SpriteManager.Instance.CreateSprite(rooster, actorLayer, new Vector2(5, 10));
var second = SpriteManager.Instance.CreateSprite(rooster, actorLayer, new Vector2(8, 10));
first.SetState("Walk"); // second stays Idle
```

Omit `CurrentState` to use the machine's default. With `StartAnimation = false`, a sprite knows its initial state immediately and keeps its starting frame. Calling `TileAnimator.StartAnimation()` starts that state's cycle and enables automatic transitions. Requesting a different state also activates the machine.

A sprite can also carry local state names, for example `door.ConfigureStates(["Open", "Closed"], "Closed")`. These names can coexist with ordinary cycle playback. Changing a local state updates the logical value only. A bound machine supplies its own valid names and cycle mappings.

The base `Tile` animator continues to run individual cycles on both scene-layer tiles and sprites. Only a `Sprite` can bind a state machine.

### Navigation profile

Set `goblin.NavigationProfileName` to `"Infantry"` before creating guards to give each one the same default terrain rules. The destination scene must define `Infantry` when that name is used. For a single exception, choose another name on the GSCN placement or call `guard1.SetNavigationProfile("Swimmer")` at runtime. The other guards keep their own assignments.

See [[Navigation Profiles]] for a complete example and [[GSPR Files]] for where to edit the name.

### Collision settings

Collision profiles are resolved against the destination scene when the sprite is created. If the template does not specify a profile, the manager's default profile is used.

Nullable collision properties distinguish an explicit override from normal frame-derived behavior. For example:

```csharp
using Gondwana.Physics.Collisions;

goblin.CollisionType = TileCollisionType.Blocking;
goblin.CollisionsEnabled = true;
```

An unassigned adjustment or collision type preserves the initial frame-derived settings. The frame-following flags are then applied, followed by an explicitly supplied `CollisionsEnabled` value. Frame-following behavior can update collision settings as the sprite's frame changes.

A template contains configuration, not a collider. Every live sprite has its own collider, resolved using its destination scene's collision groups and profiles. See [[Collision Groups and Profiles]] for relationship diagrams and [[Collision Detection]] for runtime behavior.

## Managing templates

The `SpriteManager` maintains a template registry independently of its live sprite collection.

| API | Purpose |
| --- | --- |
| `CreateTemplate(key)` | Create and register a new template |
| `GetTemplate(key)` | Find a template, or return null if it does not exist |
| `AllTemplates` | Read-only snapshot of registered template membership |
| `TemplateCount` | Number of registered templates |
| `ContainsTemplate(template)` | Check whether that exact object is registered |
| `RemoveTemplate(key)` | Unregister by key |
| `RemoveTemplate(template)` | Unregister that exact object |
| `ClearTemplates()` | Unregister all templates without changing live sprites |
| `Clear()` | Clear template registrations and request normal removal of live sprites |
| `CreateSprite(template, sceneLayer, position, id)` | Create a live sprite from a registered template |

Keys are unique and case-insensitive. Blank keys are rejected, and creating a duplicate key throws an `InvalidOperationException`.

```csharp
if (sprites.GetTemplate("Goblin") is { } template)
{
    var guard = sprites.CreateSprite(
        template,
        actorLayer,
        new Vector2(12, 6));
}
```

`AllTemplates` is a read-only snapshot of membership, not a deep copy of the templates. The manager controls registration and removal; registered configurations themselves remain editable.

Removing a template does not dispose its referenced artwork or change sprites already created from it. A removed template cannot be used for future creation. Removing a stale template object does not remove a newer registration with the same key.

## Independent runtime instances

Template settings are copied into each new sprite. Editing the template changes future creations only, and changing a live sprite does not change its template or other instances.

```csharp
guard1.RenderSize = new Size(64, 96);
guard1.Rotation = 45;

// guard2 retains its own size and rotation.
goblin.Visible = false;

// Future creations are initially hidden.
// guard1 and guard2 retain their existing visibility.
```

The engine shares referenced tilesheet artwork in the usual way; a template does not deep-copy image data. Each created sprite has its own identity, position, animator, movement controller, collider, and value bag.

The manager's `SpriteCreated` event fires after the new sprite has been configured and any requested animation started. A failed creation does not intentionally leave a partially configured sprite registered.

## Templates, cloning, and native files

Use a template to create new actors from reusable defaults. Use `CloneSprite` when the existing live sprite is the source of the copy, subject to the ordinary cloning contract.

GSPR stores reusable templates. Register them using `Engine.Instance.Serializers.Sprites.LoadTemplate` or `LoadAllTemplates` before loading a GSCN that uses their keys. A live sprite retains its exact originating object through `Sprite.Template`, including after cloning or registry replacement. Runtime property values are copied on creation. GSCN capture records the template key and instance overrides, and requires the exact originating template to remain registered. A sprite created without a template, or whose original template was removed or replaced, causes capture to fail with a diagnostic identifying the sprite and layer.

The existing rendering pipeline, engine lifecycle, and direct sprite APIs are unchanged.

## Where to read next

- [[Sprites]] — live sprite creation, rendering, movement, and lifecycle.
- [[Scenes and SceneLayers]] — destination scene and layer ownership.
- [[Coordinate Spaces]] — grid, world, and screen coordinates.
- [[Tile Animation]] — registered cycles and playback.
- [[Collision Detection]] — collision profiles, frame metadata, and colliders.
- [[.gspr Files|GSPR-Files]] — the current native sprite file format.
