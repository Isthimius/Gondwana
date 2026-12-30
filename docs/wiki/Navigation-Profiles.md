# Navigation profiles

An infantryman walks around water. A swimmer crosses it. Both use the same map. Give the water a **terrain name**, then describe what that terrain means to each unit in a **navigation profile**.

| Where to set it | What it controls |
| --- | --- |
| GTS region or frame, **Navigation → Terrain** | The surface, such as `Water`. Leave it walkable if any unit can cross. |
| GSCN, **View → Navigation Profiles** | Named rules for the scene, such as `Infantry` and `Swimmer`. |
| GSPR, **Properties → Navigation → NavigationProfileName** | The name that new sprites inherit from this template. |
| GSCN, **Sprite properties → Navigation → NavigationProfileName** | An exception for one placement. **Reset to template** restores inheritance. |
| GSCN, **View → Navigation → Profile** | Which rules to preview. Changing this selection leaves sprite assignments alone. |

See [[Navigation in Studio]] to try both routes in the editor.

## Compare two units on one map

This example uses an open five-column grid. The start and goal sit on opposite sides of a single water cell. You can run the searches without opening a window.

```csharp
using System;
using System.Drawing;
using Gondwana.Navigation;
using Gondwana.Scenes;

using var scene = new Scene();
using var layer = scene.AddLayer(5, 3);
var grid = new NavigationGrid(layer);
var start = new Point(0, 1);
var goal = new Point(4, 1);
grid.SetTerrain(new Point(2, 1), "Water");

scene.NavigationProfiles.Define("Infantry", new NavigationProfile().Block("Water"));
scene.NavigationProfiles.Define("Swimmer", new NavigationProfile().Allow("Water", cost: 1.5));

var infantry = scene.NavigationProfiles.Get("Infantry");
var swimmer = scene.NavigationProfiles.Get("Swimmer");

Console.WriteLine(grid.FindPath(start, goal, infantry).TotalCost); // 6
Console.WriteLine(grid.FindPath(start, goal, swimmer).TotalCost);  // 4.5
Console.WriteLine(grid.FindPath(start, goal).TotalCost);           // 4
```

Infantry pays for six ordinary steps around the water. The swimmer pays for three ordinary steps plus one water step at 1.5. Without a profile the grid charges one per step, including the water. Setting `Walkable = false` on that cell sends **everyone** around it.

A profile can block a terrain or replace its entry cost. A cost of two means two points to enter, even when the cell's base cost is five. Unlisted terrain keeps its base cost. The cell's entry and exit restrictions still apply. Costs influence the route, while movement speed controls the pace.

Use `grid.IsWalkable(cell, swimmer)` to check whether the unit can occupy a cell. `grid.GetTraversalCost(cell, swimmer)` gives its entry cost before diagonal or custom edge adjustments. Use `grid.CanStep(from, to, swimmer)` to check a specific move.

## Assign a name once

In a running game, use the scene that owns your sprite's layer. If you already authored the profiles in [[GSCN Files]], loading the scene supplies the rules. A [[SpriteTemplate]] can carry the name before any scene exists. Each scene that uses that name supplies its own definition.

```csharp
// Give this sprite the infantry rules for future trips.
sprite.SetNavigationProfile("Infantry");
sprite.Movement.NavigateTo(grid, goal, speed: 3f);
```

Skip `SetNavigationProfile` when the sprite already inherits `Infantry`. Read `sprite.NavigationProfileName` for the name and `sprite.NavigationProfile` for the profile resolved in its current scene. Call `sprite.SetNavigationProfile(null)` to clear the selection. To change the rules for a trip already underway, issue a new movement command.

| Command | Rules used |
| --- | --- |
| `sprite.Movement.NavigateTo(grid, goal, speed)` | The sprite's current profile, or the grid's own rules if none is assigned. |
| `sprite.Movement.NavigateTo(grid, goal, speed, swimmer)` | The supplied profile for this trip only. |
| `sprite.Movement.NavigateTo(grid, goal, speed, profile: null)` | The grid's own rules for this trip only. |
| `sprite.Movement.FollowPath(path, speed)` | The profile used to calculate the supplied path. |

A detour from `NavigateTo` keeps the profile object chosen for that trip. Defining a replacement under the same name affects future commands. Editing the existing object can affect every unit sharing it.

A direct grid query has no sprite to consult. Pass `sprite.NavigationProfile` to `FindPath`, `GetReachableTiles`, `CreateDistanceField` or `CreateStepField` to match the sprite's rules.

## Check a missing or unexpected route

- Check the destination scene's registry with `scene.NavigationProfiles.GetProfileNames()` or `scene.NavigationProfiles.TryGet(name, out var profile)`. Profile and terrain names ignore case. A missing named profile is an error.
- Check the cell's effective terrain, walkability and permitted directions. A placement can override its GTS frame. Use [[Collision Groups and Profiles]] to configure physical interaction separately.
- GSCN stores terrain rules. An `AdjustCost` callback is executable C# and stays in game code. Supply it again at runtime if a rule depends on live state.

See [[Pathfinding]] for the search algorithms, [[Movement and Controllers]] for events and detours, and [[GSPR Files]] for template storage.
