# Collision Groups and Profiles

Gondwana separates **collision classification** from **collision filtering**:

- A **Collision Group** answers *what kind of object is this?*
- A **Collision Profile** identifies one group and the groups with which it is allowed to interact.
- A **sprite template, sprite, or scene tile** selects a profile by name. The destination scene resolves that name into the runtime collider's integer masks.

For terrain access and route costs, see [[Navigation Profiles]]. A sprite can have both a collision profile and a navigation profile. Changing one leaves the other unchanged.

## Collision structure at a glance

[![Scene groups and profiles, sprite/tile assignments, and runtime colliders](diagrams/collision-structure-diagram.svg)](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/collision-structure-diagram.svg)

[View full-size diagram](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/collision-structure-diagram.svg) · [PlantUML source](https://github.com/Isthimius/Gondwana/blob/master/Solution%20Items/documentation/collision-structure-diagram.puml)

The **engine supplies the built-in defaults**, but each Scene owns its own collision-group and collision-profile registries. A SceneLayer exposes its parent scene's groups while maintaining its own collider registry and resolver.

## Built-in groups and profiles

Each new Scene starts with the following groups:

| Collision group | Typical use |
| --- | --- |
| WorldStatic | Walls and immovable geometry |
| Actors | Players and other actors |
| Projectiles | Bullets and arrows |
| Triggers | Sensors and trigger areas |

And these profiles:

| Collision profile | Group | Collides with |
| --- | --- | --- |
| World | WorldStatic | Actors, Projectiles |
| Actor | Actors | WorldStatic, Actors, Projectiles, Triggers |
| Projectile | Projectiles | WorldStatic, Actors |
| Sensor | Triggers | Actors |

The defaults are installed by the registries' constructors, **not shared global mutable settings**. A Scene may add custom groups/profiles or replace a built-in profile's rules locally.

## Entity relationships

[![Collision relationships among Scene, Collision Group, Collision Profile, Sprite Template, Sprite, Scene Tile, and Collider](diagrams/collision-relationships-diagram.svg)](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/collision-relationships-diagram.svg)

[View full-size diagram](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/collision-relationships-diagram.svg) · [PlantUML source](https://github.com/Isthimius/Gondwana/blob/master/Solution%20Items/documentation/collision-relationships-diagram.puml)

This is a **domain/relationship view**, not a database schema. Profile and group definitions belong to each Scene.

- A SpriteTemplate stores an optional **CollisionProfileName** rather than a scene-owned profile object. It is reusable across Scenes; a custom name is resolved when its Sprite is created in a particular Scene.
- A live Sprite initially receives its template's collision settings, but can override its profile independently.
- A Scene Tile can select a profile explicitly or inherit its SceneLayer's default tile profile.
- A Collider stores resolved integer **CollisionGroup** and **CollidesWith** masks, along with bounds and response properties. It does not own the profile definitions.

## Adding a custom group and profile

Define the group before using it in a profile:

~~~csharp
scene.CollisionGroups.Define("Enemies");

scene.CollisionProfiles.Define(
    name: "Enemy",
    collisionGroup: "Enemies",
    collidesWith: ["WorldStatic", "Actors"]);

// Both sides must opt in: enable Actors to interact with Enemies.
scene.CollisionProfiles.Get(CollisionProfileNames.Actor)
    .CollidesWith.Add("Enemies");
~~~

A reusable SpriteTemplate or an existing Sprite can choose the named profile:

~~~csharp
goblinTemplate.CollisionProfileName = "Enemy";
goblinTemplate.CollisionsEnabled = true;

// Or change an existing sprite's assignment:
goblinSprite.SetCollisionProfile("Enemy");
~~~

Define the masks before creating colliders. If you change the Actor profile after creating an actor, reapply it with `player.SetCollisionProfile(CollisionProfileNames.Actor)` to refresh that collider's masks. A profile can reuse a built-in group, and a custom group need not have a same-named profile. Creating a group does not automatically amend other profiles' CollidesWith lists.

## Runtime behavior

Names are mapped to bit flags in the Scene's CollisionGroupRegistry, and profiles resolve their own and allowed groups into bitmasks. **Both colliders must allow an interaction** for collision filtering to pass.

Assigning CollisionProfileName does **not** itself enable collision. Collision enablement, collision type, collision-area adjustments, and frame-derived properties remain separate.

See [[Collision Detection]] for AABB resolution, movement correction, triggers, and queries; [[SpriteTemplate]] for reusable defaults; and [[Scenes and SceneLayers]] for ownership.
