Use the **Navigation** pane in the Studio or standalone scene editor to try a route before running the game. Navigation reads the active layer's grid and authored terrain. It runs in the editor, so you can try a wall, undo it, and see the previous path return.

## Try a route

1. Open a GSCN document and choose a visible layer under **Scene structure**. Open **Navigation** from **View** if its tab is hidden.
2. Choose **Select** on **Scene preview**, click the starting cell, then click **Set start** in **Navigation**.
3. Click the destination cell and choose **Set goal**. The cyan route runs from S to G. The pane reports the number of steps and total cost. A move pays for the cell it enters. The starting cell is free.
4. Turn on **Show reachability** to see every cell you can get to from S. You can do this before choosing a goal. An isolated pocket may reveal a doorway you forgot to open.
5. Use **Clear route** to remove both markers. **Show navigation overlay** hides or restores the overlay without losing the endpoints. Changing layers clears the route.

Try this on a new, unwrapped layer. Put S at (1, 3) and G at (5, 3). Four steps across open ground cost four. Give the middle cell (3, 3) a cost of five. The direct route now costs eight, so the pathfinder takes six ordinary steps around it. Undo the change to see the straight route again.

## Compare two profiles

The **Navigation Profiles** pane edits the rules stored in this scene. The **Navigation** pane previews a route under the rules you choose. Both are available from **View** with a GSCN document active.

1. In the GTS editor, set a frame's **Navigation → Terrain** to `Water`. Leave **Walkable** true and set **TraversalCost** to 1. Save the GTS.
2. On a new, open, unwrapped layer at least five columns wide and three rows high, place that frame at (2, 1). Leave the other cells at their defaults.
3. Open **View → Navigation Profiles**. Use **Add profile…** to create `Infantry` and `Swimmer`. Each column is one profile. Each row is a terrain.
4. Select **Infantry**, choose **Set rule…**, enter `Water`, check **Blocked** and click **Save**. Double-click the **Swimmer** cell in the same row, enter a cost of `1.5` and save.
5. Open **View → Navigation**. Use **Select** in **Scene preview** to set the start at (0, 1) and the goal at (4, 1). Change **Profile** without moving either marker.

| Profile | Route | Total cost |
| --- | --- | ---: |
| (No profile) | Four ordinary steps through the water | 4 |
| Infantry | Six steps around the water | 6 |
| Swimmer | Three ordinary steps and one water step | 4.5 |

Enable **Show reachability** to compare which cells each unit can enter. A profile literally named `(No profile)` appears in quotes. The preview selection is temporary. To give guards the infantry rules in the game, set **NavigationProfileName** to `Infantry` in the [GSPR template](GSPR-Files#navigation-profile-default). To make one guard a swimmer, [override its placement](GSCN-Files#sprite-navigation-overrides) in the scene.

A blank cell uses the tile's base cost. **Clear rule** restores that behavior. When editing a rule, pick an existing terrain from the list or type a new name. The pane suggests names from loaded tilesheets, scene cells and existing rules.

**Rename…** updates explicit references on scene placements in the same undo step. **Remove** requires reassigning affected placements first. If a placement inherits the name from a loaded GSPR, change that template or override the placement before renaming or removing the profile. These commands leave external GSPR files untouched.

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

Painting writes overrides to the GSCN tile for all units. A profile can still block terrain on a tile marked **Allow**, or replace the cost you painted. Select **(No profile)** to inspect the base rules. You can paint cells without artwork. Assigning a different frame preserves explicit overrides, and **Erase** removes the entire tile, including those overrides.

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

The preview uses the runtime navigation grid with the selected layer's coordinate system and wrapping. It follows four directions on square grids and six on hex grids. The **Profile** dropdown applies the selected scene's terrain rules. Game code can still change the grid or supply a custom edge cost during play. The markers, preview profile, computed paths and overlay options are temporary editor state.

See [[Navigation Profiles]], [[Pathfinding]], [[GSCN Files]], [[GTS Files]] and [[Gondwana Studio]].
