Gondwana’s collision system is scene-oriented and AABB-based.

Each scene owns collision groups and profiles. Each `SceneLayer` exposes a public `ColliderRegistry`. The resolver and its overlap events are internal to the engine.

By default, Gondwana resolves collisions after movement on every layer, including invisible layers. Set `layer.CollisionResolutionEnabled = false` when the game handles contacts itself. This runtime switch stops automatic push-out and overlap events for that layer. Colliders stay registered, so explicit queries still work. Set the property back to `true` to resume automatic resolution.

On larger non-wrapping layers, local queries use a spatial index for fixed tiles. Matching still uses live masks and exact world bounds in registry order. Custom colliders and moving sprites are tested directly. Wrapped layers retain translated seam queries.

---

## Collision groups and profiles

Each Scene owns named collision groups and reusable profiles. A group identifies what an object is, while a profile specifies that group and its permitted collision targets. Sprite templates reference profile names; scene sprites and tiles select a profile; runtime colliders use the resulting masks.

See [[Collision Groups and Profiles]] for two visual diagrams, the built-in groups/profiles, their relationships, and a custom-definition example.

---

## Resolution model
The current resolver is intentionally simple and practical:
- broad-phase query against the registry
- overlap detection in world pixel space
- trigger overlaps reported without push-out
- solid-vs-solid collisions resolved by minimum-axis push-out
- blocked velocity components are canceled so motion can slide on the free axis

---

## Why this fits the engine
Gondwana is a 2.5D rendering engine with strong tile/sprite assumptions. AABB collision is a good match for that style of game logic and keeps the runtime behavior understandable.

---

## Important detail
Collision resolution runs after movement in the engine cycle. That means movers advance first, then get corrected if they overlap.

---

## Mental model
Movement produces a proposed position.

Collision resolution decides whether that position is legal.

---

## Collider inspection

To check whether a player is inside a trigger, query the player's layer on the engine thread. This example assumes the player has an enabled Actor collider and the trigger uses the Sensor profile with a trigger response.

```csharp
using Gondwana.Physics.Collisions;

var contacts = new List<ICollider>();

if (player.CollisionsEnabled && player.Collider is { } actor)
{
    player.SceneLayer.ColliderRegistry.QueryAabb(
        actor.BoundsWorldPx,
        actor.CollisionGroup,
        actor.CollidesWith,
        contacts,
        ignore: actor);

    foreach (var contact in contacts)
    {
        if (contact.ResponseType == CollisionResponseType.Trigger)
        {
            // Inspect contact.Owner to decide which trigger overlaps the player.
        }
    }
}
```

`QueryAabb` clears the results list, so you can reuse it across updates. It reports current overlaps on each query. To detect entry or exit, compare the returned identities with the previous set. Automatic solid resolution may already have separated touching objects by the time you query.

`ColliderRegistry.StaticColliders` and `DynamicColliders` are cached live read-only views.
They cannot be cast back to mutable backing sets. Use `Register` and `Unregister`, or the
owning tile/sprite collision and disposal APIs, to change membership. Enumeration retains
the registry's engine-thread contract and hash-set iteration order; the view adds no
snapshot copy to collision queries. Collision profiles and native definition DTOs remain
editable application data.

## Where to read next
- [`Gondwana/Physics/Collisions/CollisionResolver.cs`](https://isthimius.github.io/Gondwana/api/latest/CollisionResolver_8cs_source.html)
- [`Gondwana/Physics/Collisions/`](https://github.com/Isthimius/Gondwana/tree/master/Gondwana/Physics/Collisions)
- [`Gondwana/Scenes/SceneLayer.cs`](https://isthimius.github.io/Gondwana/api/latest/SceneLayer_8cs_source.html)

---

## Periodic collision instances

On wrapped layers, `ColliderRegistry.QueryInstances` returns canonical colliders with translated `BoundsWorldPx`. The resolver uses those bounds at seams and corners while events identify canonical owners. `QueryAabb` returns unique canonical identities. See [[SceneLayer Wrapping]] before using canonical bounds in custom seam collision code.
