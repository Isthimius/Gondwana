Animation in Gondwana belongs to the `Tile` model, not specifically to `Sprite`.

That distinction is intentional and useful in a tile-based engine. A walking character can animate, but so can a fixed water tile, a torch in a wall, a tree blowing in the wind, or a machine embedded directly in a tile grid. Those objects do not need to become sprites merely because their image changes over time.

Both of Gondwana's principal image-based world objects derive from `Tile`:

- `Sprite` — movable, fractional-position actors
- `SceneLayerTile` — fixed cells in a `SceneLayer` grid

Both use `Tile.TileAnimator` for frame playback. The optional state machine belongs to a sprite.

| Runtime object | How to start ordinary playback | State-driven playback |
| --- | --- | --- |
| Fixed `SceneLayerTile` | Set `EnableAnimator = true`, then call `TileAnimator.StartAnimation(key)`. | Fixed cells play individual cycles. A Simple cycle stops after its final frame. |
| `Sprite` | Call `TileAnimator.StartAnimation(key)`. Its animator exists at construction. | Call `BindStateMachine(machine)` to opt this sprite in. Each bound sprite has independent state and playback. |

---

## The short version

Animation changes a `Tile.CurrentFrame` over time:

```mermaid
flowchart LR
    TS[Tilesheet] --> F[Frame]
    F --> FS[FrameSequence]
    FS --> C[Cycle]
    C --> A[Animator]
    A --> T[Tile.CurrentFrame]
    T --> S[Sprite]
    T --> SLT[SceneLayerTile]
```

The main types are:

| Type | Responsibility |
| --- | --- |
| `Frame` | Identifies one drawable frame from a tilesheet region |
| `FrameSequence` | Holds the ordered frames and the sequence pattern |
| `Cycle` | Gives a sequence its default timing, key and hide-on-end setting |
| `Animator` | Holds playback state for one `Tile` |
| `Tile` | Owns `CurrentFrame`, which is what actually changes on screen |

A `Sprite` gets an `Animator` automatically when it is created. A fixed `SceneLayerTile` does not, because most map cells are static; enable one only when that cell needs to animate.

---

## Why animation belongs to `Tile`

A common engine design attaches animation only to movable sprite or actor objects. Gondwana instead treats frame animation as a capability of a drawable tile.

That means these are all the same basic operation:

- animate a player's walking frames
- animate an enemy
- animate water in a tile grid
- animate a tree without turning it into a sprite
- animate a wall-mounted torch
- animate a conveyor belt or machine tile

The object changes `CurrentFrame`; whether its position is movable is a separate concern.

This keeps the tile-grid model useful for environmental animation and avoids maintaining one animation system for sprites and another for map tiles.

---

## Defining an animation cycle

Animation definitions are normally created after their tilesheets are available. In a `GameHostBase` game, `LoadAnimationCycles()` runs after `LoadTilesheets()`, which makes it a natural place to define them.

```csharp
using Gondwana.Drawing;
using Gondwana.Drawing.Animation;

protected override void LoadAnimationCycles()
{
    var waterFrames = new FrameSequence(new List<Frame>
    {
        new(_worldSheet, "water", 0, 0),
        new(_worldSheet, "water", 1, 0),
        new(_worldSheet, "water", 2, 0),
        new(_worldSheet, "water", 3, 0)
    })
    {
        SequenceCycleType = CycleType.Repeating
    };

    _ = new Cycle(
        sequence: waterFrames,
        throttleTime: 0.18,
        cycleKey: "world.water");
}
```

`throttleTime` is the default duration of each frame in seconds. Override one occurrence with `waterFrames.SetDurationSeconds(1, 0.30)` before constructing the cycle. Pass `null` to restore the default.

`CycleType` controls how the sequence advances:

- `Simple` — advance through the sequence once and stop
- `Repeating` — loop back to the first frame
- `PingPong` — advance forward and then backward

### Cycle keys are definitions, not per-object state

A `Cycle` is registered by its `CycleKey`. When an animator starts a cycle by key, Gondwana retrieves a clone of that cycle.

That lets many tiles use the same definition while keeping independent playback state:

```csharp
player.TileAnimator.StartAnimation("actor.walk");
enemy.TileAnimator.StartAnimation("actor.walk");
```

The two animators can be on different frames even though they started from the same registered cycle definition.

Use descriptive, game-wide keys such as:

```text
actor.player.walk
actor.goblin.walk
world.water
world.torch
```

---

## Editing sequences and inspecting cycles

`Engine.Instance.Managers.Animations.GetCycle(key)` returns a playback clone with independent cursor and timing
state. Keys are case-insensitive. `GetCycles()` returns a **detached mutable list**
of the registered canonical objects; changing that list does not change registration.
`GetCycleKeys()` likewise returns detached keys. Constructing a cycle registers or replaces it.
`RemoveCycle(key)` removes one cycle. `ClearCycles()` clears both cycles and state machines. Disposing
an older replacement or a playback clone cannot remove a newer canonical registration.

`FrameSequence.FrameList` is a cached read-only snapshot. Use `AddFrame`, `RemoveFrame` and
`SetDurationSeconds` to edit a sequence, or construct and assign a replacement sequence.
Frame lists supplied to the constructor are copied. Frame edits use copy-on-write so they
cannot invalidate another playback copy's indices or duration metadata. Removing a frame
also removes that occurrence's duration and adjusts the current index. An empty sequence
finishes safely and can accept new frames. Runtime cycles, frames and tiles remain editable.

## Persisting cycles with GANI

The programmatic `FrameSequence` / `Cycle` API remains valid, but reusable animation definitions can also be stored as `.gani` files.

A GANI definition stores the cycle's key, timing, playback type, and ordered frame references without embedding runtime tilesheet graphs.

For example:

```json
{
  "Key": "world.water",
  "ThrottleTime": 0.18,
  "CycleType": "Repeating",
  "Frames": [
    {
      "Tilesheet": "world",
      "RegionName": "water",
      "XTile": 0,
      "YTile": 0
    },
    {
      "Tilesheet": "world",
      "RegionName": "water",
      "XTile": 1,
      "YTile": 0
    }
  ]
}
```

Load the referenced tilesheet first, then materialize the animation:

```csharp
using Gondwana.Drawing.Animation.GANI;

Cycle water =
    AnimationDefinitionSerializer.Instance.LoadCycle(
        "animations/world.water.gani");
```

The runtime cycle is registered under the GANI definition's `Key`, so ordinary animator code does not change:

```csharp
waterTile.EnableAnimator = true;
waterTile.TileAnimator.StartAnimation("world.water");
```

GANI frame references are logical references into registered tilesheets. The animation file does not embed GTS data.

See [[.gani Files|GANI-Files]] for the complete format, validation, assets-file support, and runtime materialization.

---

## Animating a sprite

Sprites always create their animator during construction, so no separate enable step is required:

```csharp
Sprite player = SpriteManager.Instance.CreateSprite(
    actorLayer,
    new Frame(_actorSheet, "player", 0, 0),
    "player");

player.Visible = true;
player.TileAnimator.StartAnimation("actor.player.walk");
```

To pause without discarding the current cycle:

```csharp
player.PauseAnimation = true;
```

Resume with:

```csharp
player.PauseAnimation = false;
```

To stop playback:

```csharp
player.TileAnimator.StopAnimation();
```

For the rest of the sprite model, see [[Sprites]].

---

## Code-first sprite state machines

This example starts with a scene layer and three in-memory frames. Constructing a `Cycle` registers its key. Construct the machine after its cycles so all keys resolve. All the animation types below live in `Gondwana.Drawing.Animation`.

```csharp
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Sprites;

var walkFrames = new FrameSequence([walkFrame1, walkFrame2])
{
    SequenceCycleType = CycleType.Repeating
};
_ = new Cycle(walkFrames, 0.12, "rooster.walk");
_ = new Cycle(new FrameSequence(riseFrame), 0.20, "rooster.rise");

var movement = new AnimationStateMachine(new AnimationStateMachineDefinition
{
    Key = "rooster.movement",
    DefaultState = "Idle",
    States = [new() { Name = "Idle" }, new() { Name = "Walk", AnimationKey = "rooster.walk" }],
    Transitions = [new() { From = "Idle", To = "Walk", AnimationKeys = ["rooster.rise"] }]
});

var animations = AnimationManager.Instance;
animations.RegisterStateMachine(movement);
var rooster = SpriteManager.Instance.CreateSprite(layer, riseFrame);
rooster.Visible = true;
rooster.BindStateMachine(animations.GetStateMachine("rooster.movement"));
rooster.SetState("Walk");
```

The sprite accepts `Walk` immediately. Its animator shows `rooster.rise` for 0.20 seconds and then loops `rooster.walk`. A state with no mapped cycle holds the displayed frame. A new request during a transition starts from the last accepted state. A request for the current state leaves playback in place.

Registration lets other game code look up the same resolved machine by its case-insensitive key. Binding the object directly with `rooster.BindStateMachine(movement)` also works. Replacing a registration affects future lookups. Existing sprites keep their bound machine until explicitly rebound.

For automatic changes, declare parameters and conditions on the machine. Set inputs on each sprite through `rooster.StateMachine.SetBoolean`, `SetNumber` or `Trigger` after binding. All conditions on an edge must match. At most one transition wins per tick, using highest priority and then declaration order. Only the winner consumes its triggers.

Subscribe to `Sprite.StateChanged` to observe local state selections, direct requests and automatic transitions. The event fires when the sprite accepts a new logical state, before its transition clips play. Firing a trigger produces an event when its transition wins. A request for the current state is silent, including a case-only difference.

```csharp
rooster.StateChanged += e =>
    Console.WriteLine($"{e.Sprite.Nickname}: {e.PreviousState} → {e.CurrentState}");
```

The first selection has a null `PreviousState`. Unbinding a machine or switching to a standalone animation clears the bound state and reports a null `CurrentState`. A handler can request another state, and playback follows that newer request.

## Animating a fixed tile-grid cell

Every cell in a `SceneLayer` is already a `SceneLayerTile`. You do not create a sprite simply to animate that location.

Enable the tile's animator, assign its initial frame, and start the same kind of cycle used by a sprite:

```csharp
SceneLayerTile water = worldLayer[12, 7]!;

water.CurrentFrame = new Frame(_worldSheet, "water", 0, 0);
water.EnableAnimator = true;
water.TileAnimator.StartAnimation("world.water");
```

The tile remains fixed at grid coordinate `(12, 7)`. Only its frame changes.

That makes fixed-tile animation a good fit for environmental details that logically belong to the map itself.

### Do not enable animators on every tile by default

`SceneLayerTile.EnableAnimator` exists because most tile-grid cells do not need an `Animator`.

For static terrain, leave it disabled. Enable it only for cells that actually animate. A sprite already owns an animator and requires no equivalent opt-in.

---

## How animation advances

`Engine.Instance.Managers.Animations.AnimatingTiles` is a cached **live read-only view**, and
`Engine.Instance.Managers.Animations.ActiveAnimationCount` reports current membership. Start and stop animations through
`TileAnimator.StartAnimation`, `StopAnimation`, or `IsCycling`. Disposing an animator or its
tile removes its registration. Requesting sprite disposal prevents animation starts and further
frame callbacks immediately; membership and resource cleanup remain deferred until the sprite sweep.
Inspect this view on the engine thread; it does not make concurrent enumeration safe.

Each update visits registrations present at its start, in registration order. A callback may
remove itself, remove another tile, dispose a tile, or start another animation. Removals take
effect immediately without skipping unrelated tiles. Newly added registrations, including
ones stopped and re-registered during the update, wait until the next update. A stop, restart,
disposal or cycle reassignment ends that animator's current catch-up pass. Reentrant updates
are ignored. This traversal does not allocate or copy the active collection each update.

When an animation starts, the owning tile is added to Gondwana's active `Engine.Instance.Managers.Animations.AnimatingTiles` collection. During the engine update cycle, Gondwana advances each active tile's animator using the simulation clock.

```mermaid
flowchart TD
    E[Engine cycle] --> M[Managers.Animations.Update]
    M --> L[Active tile playback membership]
    L --> A[Animator.CycleAnimation]
    A -->|throttle elapsed| F[Advance FrameSequence]
    F --> C[Assign Tile.CurrentFrame]
    C --> R[Invalidate affected render area]
```

The important consequence is that animation timing is based on engine simulation time, not on a promise that one animation frame equals one rendered video frame.

If more than one animation interval has elapsed, the animator can advance through the required transitions to catch up with the current simulation tick.

For the engine timing model, see [[Timers and Engine Timing]].

---

## Animation and collision metadata

Changing `CurrentFrame` can also matter to collision metadata.

The first assigned frame supplies a tile's initial effective collision adjustment and collision type. After that, Gondwana keeps those values stable by default even while animation changes the visual frame.

That default is useful for characters: a walking animation normally should not make the gameplay body expand and contract with every pose.

If the collision shape is intentionally frame-dependent, opt in:

```csharp
player.AdjustCollisionAreaByFrame = true;
player.CollisionTypeByFrame = true;
```

The same rule applies to fixed `SceneLayerTile` instances because the behavior belongs to `Tile`.

Use per-frame collision changes deliberately. A waving tree probably wants a stable collision trunk; a trap whose active frame changes its dangerous area may not.

See [[Collision Detection]] and [[.gts Files|GTS-Files]] for the collision metadata model.

---

## Animator events

Each animator exposes three lifecycle events:

```csharp
player.TileAnimator.Started += args =>
{
    // Animation began.
};

player.TileAnimator.Cycled += args =>
{
    // The tile advanced to another frame.
};

player.TileAnimator.Stopped += args =>
{
    // Animation stopped.
};
```

`Cycled` is useful when gameplay or audio must react to a specific frame transition, but avoid turning ordinary frame animation into a large event-driven gameplay state machine. Animation should generally display gameplay state rather than own it.

---

## When a cycle finishes

A standalone Simple cycle holds its final frame, or hides its tile when `HideTileOnCycleEnd` is enabled. Repeating and PingPong cycles continue until stopped. For a code-driven sequence on a fixed tile, handle `Animator.Stopped` and start another cycle when the event’s `StopReason` is `AnimationStopReason.Completed`.

For a sprite, bind a state machine and declare an `OnCycleEnd` transition from a state with a Simple cycle. For example, an `attack` state can return to `idle` as soon as its last frame finishes. The same attack cycle can be reused in another machine with a different destination.

---

## Common mistakes

### Treating animation as sprite-only

If an object is a fixed part of the map, keep it in the tile grid and enable its animator. Do not promote it to a `Sprite` merely because it has multiple frames.

### Creating a separate `Cycle` for every object

Define reusable cycles by key and let each animator clone the cycle for its own playback state.

### Forgetting `EnableAnimator` on `SceneLayerTile`

Sprites create an animator automatically. Fixed scene-layer tiles do not.

### Using frame-dependent collision accidentally

Visual frames can change without changing collision bounds. Opt into `AdjustCollisionAreaByFrame` or `CollisionTypeByFrame` only when gameplay requires it.

### Confusing frame timing with render FPS

`ThrottleTime` is simulation-time spacing between frame transitions. It is not a request to display exactly one animation frame per rendered frame.

---

## Where to read next

- [[Tilesheets]] — source images, regions, tile size, overhang, and frames
- [[.gts Files|GTS-Files]] — persisted tilesheet and frame metadata
- [[.gani Files|GANI-Files]] — persisted animation definitions
- [[Tiles and Tile-Based SceneLayers]] — fixed map cells and tile-grid behavior
- [[Sprites]] — movable `Tile` objects
- [[Timers and Engine Timing]] — simulation timing and engine cycles
- [[Collision Detection]] — collision behavior and frame-dependent collision metadata

## AnimationManager ownership

`Engine.Instance.Managers.Animations` and `AnimationManager.Instance` expose the same independent
singleton. It owns separate canonical and active registries. `new Cycle(...)` registers a
canonical definition; clones do not register. Disposing a replaced cycle or playback clone
cannot remove its replacement. GANI rollback restores exact previous canonical instances.
`GetCycles()` returns a detached list of canonical references; `GetCycle(key)` returns a
playback clone or null. Cycle identities remain case-insensitive.

`ClearCycles()` clears registered machines and disposes canonical cycles. Existing bindings and active playback retain their own references. Tiles and
animators manage active membership through start, stop and disposal. Cursor/boundary traversal
preserves callback removal and reentry behavior without per-update copying; new or restarted
registrations wait until the next pass. Both registries retain engine-thread access. See
[[Engine Architecture Overview]] for how animation fits into the simulation loop.
