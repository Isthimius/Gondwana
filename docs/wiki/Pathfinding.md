# Pathfinding

Suppose a knight has four squares to walk to a gate. One square on the direct route is a swamp that costs eight movement points to enter. Should the knight take the shortcut?

## Try it without a window

```csharp
using System.Drawing;
using Gondwana.Navigation;

var grid = new NavigationGrid(5, 3);
var start = new Point(0, 1);
var gate = new Point(4, 1);
grid.SetTraversalCost(2, 1, 8);

var path = grid.FindPath(start, gate);

if (path.Found)
{
    Console.WriteLine(path.TotalCost);

    foreach (Point tile in path.Waypoints)
        Console.WriteLine(tile);
}
```

Each ordinary square costs one. The four-step route costs 1 + 8 + 1 + 1 = 11. Going around the swamp takes six steps and costs six. The knight takes the detour. Change the swamp cost to two and run the query again. Now the four-step route costs five and wins.

`Waypoints` includes both endpoints, so the detour has seven entries. The start costs nothing. A trip to the same open cell has one waypoint and costs zero. A blocked or out-of-range endpoint or a disconnected map produces `Found == false`, an empty list and infinite cost.

## How A* makes the decision

Think of a list of places to explore next. For each place, add **what we paid to get here** to **the least we might still have to pay**. Try the lowest total first.

For example, after walking one step east from the start, the knight is at (1, 1).

| Candidate next step | Paid so far | Estimated remaining | Estimated total |
| --- | ---: | ---: | ---: |
| East into the swamp | 9 | 2 | 11 |
| North onto dry land | 2 | 4 | 6 |
| South onto dry land | 2 | 4 | 6 |

The estimate ignores obstacles and assumes the cheapest terrain. That makes it optimistic. The algorithm can safely stop when the destination comes **off** the priority queue. Stopping when we first see the destination could accept an expensive route too early.

Read [Pathfinder.cs](https://github.com/Isthimius/Gondwana/blob/master/Gondwana/Navigation/Pathfinder.cs) alongside the example.

1. `frontier` holds the candidates. Ties use discovery order so the same map yields the same answer.
2. `costSoFar` records the cheapest known price of reaching each tile. Skip an old queue entry if we already found a cheaper way there.
3. `cameFrom` remembers which previous tile gave us that price. Each improvement updates the price, previous tile and direction of travel together.
4. `TracePath` follows those links from the destination back to the start, then reverses the list.

## Use a scene layer

```csharp
var navigation = new NavigationGrid(groundLayer);
navigation.SetWalkable(3, 2, false);
navigation.AllowDiagonals = true;
var route = navigation.FindPath(new Point(0, 0), new Point(4, 2));
```

Use **column and row** coordinates on the layer. Cameras, zoom and screen pixels do not enter the search. The layer supplies neighbors through `GetAdjacentTile`. A standalone grid also accepts a copy of a `bool[column, row]` map where true means open.

- Orthogonal, isometric and oblique layouts use four directions by default. Their estimate adds the column and row distances.
- With diagonals enabled, each diagonal costs √2 times the destination cell's entry cost. Both cells beside the corner must be open. The estimate pairs as many horizontal and vertical steps as possible.
- Hex layers always have six possible directions. Each step changes either coordinate by at most one, so the larger coordinate distance is a safe lower bound.
- On wrapping axes the estimate considers the shorter distance across the seam. Use canonical coordinates for endpoints. The usual [[SceneLayer Wrapping]] dimension constraints apply.

A standalone grid starts open with unit costs. Pass costs between one and `NavigationGrid.MaximumTraversalCost` (which reserves space for summing diagonal steps) and use `SetWalkable` to block a cell. Set it back to true when the door opens. Queries read the latest rules, while existing results keep their original waypoints. Use `CanStep` to check the next edge again. Make edits between searches on the simulation thread.

The grid describes which cells a unit can occupy. Movement, collision response and the size of a particular sprite are separate concerns. For a wide unit, block cells that leave insufficient clearance. See [[Coordinate Systems]], [[Movement and Controllers]] and [[Collision Detection]].

## Give different units different rules

A terrain name is a label. A profile decides how much that label costs a particular unit. These APIs use `Gondwana.Navigation` and `System.Drawing.Point`.

```csharp
var map = new NavigationGrid(5, 3);
var river = new Point(2, 1);
map.SetTerrain(river, "Water");

var infantry = new NavigationProfile().Block("Water");
var amphibian = new NavigationProfile().Allow("Water", cost: 1.5);

var onFoot = map.FindPath(new Point(0, 1), new Point(4, 1), infantry);
var swimming = map.FindPath(new Point(0, 1), new Point(4, 1), amphibian);
```

The infantry takes six steps. The amphibian crosses the water for a total of 4.5. Unlisted terrain keeps the grid price. Names ignore case. A hard block on the grid applies to all units, so use a terrain label for a restriction that only affects some of them.

Use `sprite.Movement.NavigateTo(map, goal, speed: 3f, profile: infantry)` for one trip. To make this the sprite's usual behavior, define the profile in its scene and assign the name to its template or placement. Then `sprite.Movement.NavigateTo(map, goal, speed: 3f)` uses the assigned rules, including for detours. Costs decide which route to take. Speed determines how quickly the sprite follows it. See [[Navigation Profiles]] for a worked example.

An optional `AdjustCost` function can implement one-way edges or penalties. It receives the actual travel direction, including during reverse search. Return positive infinity to forbid that step. For an allowed step return a value from one through `NavigationGrid.MaximumTraversalCost`. The grid applies the diagonal multiplier afterwards.

```csharp
var eastbound = new NavigationProfile
{
    AdjustCost = (from, to, cost) =>
        to.X < from.X ? double.PositiveInfinity : cost
};
```

This example uses an unwrapped grid. On wrapped maps compare the intended direction across the seam too. Keep callbacks free of side effects and keep the map stable for the duration of a search.

## Which search should I use?

| Question | Call | Approach |
| --- | --- | --- |
| How do I get to the gate? | `map.FindPath(start, gate, infantry)` | A* prioritizes estimated total cost. |
| Where can I move this turn? | `map.GetReachableTiles(start, budget: 6, profile: infantry)` | Dijkstra explores outward in order of cost paid. |
| How can fifty units get to the same gate? | `map.CreateDistanceField(gate, infantry)` | Reverse Dijkstra records each tile's cheapest next step. |
| Which route uses the fewest steps regardless of price? | `map.CreateStepField(gate, infantry)` | Breadth-first search counts each legal step once. |

A movement range maps each reachable coordinate to its cheapest cost. An open start costs zero and the limit is inclusive. Leave off the budget to find every reachable cell.

### Working backwards from one destination

Imagine the last step into the gate costs five. Whether you search forwards or backwards, you pay five to **enter** the gate. When building a field, stand at the gate and ask which neighbors can move into it. For each neighbor, record the gate as its next step and five as the remaining cost. Repeat for the rest of the map. Looking at the price of entering the neighbor here would charge for the wrong square.

```csharp
var field = map.CreateDistanceField(gate, infantry);
Point? next = field.GetNextStep(start);
double remaining = field.GetDistance(start);
```

Every unit with the same destination and rules can reuse the field. At the goal, the distance is zero. An unreachable tile has infinite distance. Neither has a next step. A field is a snapshot. Rebuild it after terrain, doors, wrapping, profiles or callback inputs change. For a change through the grid's own setters, `map.Version` can help decide when to rebuild.

See [NavigationGrid.Queries.cs](https://github.com/Isthimius/Gondwana/blob/master/Gondwana/Navigation/NavigationGrid.Queries.cs) for the two queue types. A priority queue visits cheaper routes first. A regular first-in, first-out queue is enough when each move counts as one step.

## Use terrain authored in Studio

Open [[Navigation in Studio]] to paint a route. A layer grid reads the current cell, frame and region settings as it searches. Assets with no navigation metadata still start open at cost one. A new runtime override only affects that grid.

```csharp
var grid = new NavigationGrid(groundLayer);
var door = new Point(3, 2);

grid.SetWalkable(door, false);  // Close it for this grid.
grid.SetSettings(door, null);   // Restore its authored rules.
```

`GetSettings` returns the combined settings. `SetSettings` replaces the runtime overrides for one cell. `SetWalkable`, `SetTraversalCost` and `SetTerrain` each change one property, so the remaining properties keep following the artwork. To change the placement itself for a scene save, edit `groundLayer[door]!.Navigation` instead.

For a one-way bridge, give its cell a west entry and an east exit. Both squares bordering a step must allow it. Travelling east requires permission to leave the origin through its east side and enter the next cell through its west side. Directions refer to the grid and remain independent of how the artwork is drawn. See [[GTS Files]] and [[GSCN Files]].

### Which way did the unit cross the map?

On a two-column map that wraps horizontally, moving east or west from column 0 leads to column 1. A one-way gate may only allow the westward step. The waypoint tells you **where** the unit arrives. Call `path.GetStepOffset(i)` to see which direction it travels. In this example the offset is (−1, 0), so draw the crossing at the map edges. Index 1 is the step from the start to the first neighbor. The final index is `path.Waypoints.Count - 1`.
