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
3. `cameFrom` remembers which previous tile gave us that price. Each improvement updates the price and the previous tile together.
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

A grid starts open with unit costs. Pass costs between one and `NavigationGrid.MaximumTraversalCost` (which reserves space for summing diagonal steps) and use `SetWalkable` to block a cell. Set it back to true when the door opens. Queries read the latest rules, while existing results keep their original waypoints. Use `CanStep` to check the next edge again. Make edits between searches on the simulation thread.

The grid describes which cells a unit can occupy. Movement, collision response and the size of a particular sprite are separate concerns. For a wide unit, block cells that leave insufficient clearance. See [[Coordinate Systems]], [[Movement and Controllers]] and [[Collision Detection]].
