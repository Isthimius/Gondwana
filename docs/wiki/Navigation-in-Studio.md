Use the **Navigation** pane in the Studio or standalone scene editor to try a route before running the game. Navigation reads the active layer's grid and authored terrain. It runs in the editor, so you can try a wall, undo it, and see the previous path return.

## Try a route

1. Open a GSCN document and choose a visible layer under **Scene structure**. Open **Navigation** from **View** if its tab is hidden.
2. Choose **Select** on **Scene preview**, click the starting cell, then click **Set start** in **Navigation**.
3. Click the destination cell and choose **Set goal**. The cyan route runs from S to G. The pane reports the number of steps and total cost. A move pays for the cell it enters. The starting cell is free.
4. Turn on **Show reachability** to see every cell you can get to from S. You can do this before choosing a goal. An isolated pocket may reveal a doorway you forgot to open.
5. Use **Clear route** to remove both markers. **Show navigation overlay** hides or restores the overlay without losing the endpoints. Changing layers clears the route.

Try this on a new, unwrapped layer. Put S at (1, 3) and G at (5, 3). Four steps across open ground cost four. Give the middle cell (3, 3) a cost of five. The direct route now costs eight, so the pathfinder takes six ordinary steps around it. Undo the change to see the straight route again.

## Paint a rule

Choose a brush in **Navigation**, then use either of these actions.

- **Use brush** activates the **Navigation** tool in the scene toolbar. Drag over the cells to change. The whole stroke is one undo step. Press **Esc** during a stroke to cancel. Return to **Select** to pick cells without painting.
- **Apply to selection** changes the current cell or selected rectangle as a single edit.

| Brush | Result |
| --- | --- |
| Block | Prevents entry without removing cost or artwork. |
| Allow | Marks the cell walkable even when the source artwork defaults to blocked. |
| Set cost | Changes the cost of entering the cell. A blocked cell stays blocked. |
| Inherit defaults | Clears all navigation overrides on the cell. Its frame, animation, collision settings and identity stay intact. |

Painting writes overrides to the GSCN tile. You can paint cells without artwork. Assigning a different frame preserves explicit overrides, and **Erase** removes the entire tile, including those overrides.

## Read the overlay

| Mark | Meaning |
| --- | --- |
| Red cross | Blocked cell |
| Amber | Walkable cell with an entry cost above one |
| Green | Reachable ordinary cell |
| Purple | Walkable cell unreachable from the start |
| Cyan line | Chosen route. A wrapped step uses markers at the two edges to avoid drawing a line across the map. |

The pane shows the active cell's coordinates and cost or blocked state. Zoom in to see costs on the map. A blocked endpoint or an unreachable goal produces a message in the pane. The designer may want an inaccessible room, so these conditions do not prevent saving.

## What the preview uses

For each property the editor checks the scene cell, the referenced GTS frame, then the GTS region. An ordinary cell defaults to walkable with a cost of one. The preview follows the same source lookup as the canvas and uses a representative frame for animated artwork. Check **Validation** if a referenced frame cannot be resolved.

The preview uses the runtime navigation grid with the selected layer's coordinate system and wrapping. It follows four directions on square grids and six on hex grids. Game-specific profiles, moving sprites and runtime changes can alter a route during play. The markers, computed paths and overlay options are temporary editor state.

See [[Pathfinding]], [[GSCN Files]], [[GTS Files]] and [[Gondwana Studio]].
