# Maze Chase

Clear 240 dots and four power dots. Dodge four ghosts, turn the tables while they flash blue, and catch a wandering fruit before it disappears. Two players can trade turns on the same keyboard. Each player keeps a separate maze, level, score, life count and next award.

<img src="docs/title.png" width="48%" alt="Maze Chase title screen with one and two player selections" /> <img src="docs/game.png" width="48%" alt="The imported maze in a two-player game with separate scores" />

## Run from the repository root

Use the repository's .NET 10 SDK. The browser build also uses the WebAssembly tools workload.

| Host | Command |
| --- | --- |
| Windows | `dotnet run --project Demos/MazeChase.WinForms` |
| Avalonia desktop | `dotnet run --project Demos/MazeChase.Avalonia` |
| Blazor WebAssembly | `dotnet run --project Demos/MazeChase.Blazor` |
| Game and content tests | `dotnet test Testing/MazeChase.Tests -c Release` |

For the browser, install the workload with `dotnet workload install wasm-tools`. Open the development server URL and click the game to enable audio if your browser requires a user gesture. The GPU hosts fit a fixed 1184 × 992 playfield and scoreboard into the available space.

## Controls

| Key | Action |
| --- | --- |
| 1 or 2 | Start with one or two players |
| Up or Down, then Enter | Select and confirm a mode |
| Arrows or WASD | Turn at the next open intersection, or reverse immediately |
| H | Show local high scores from the title |
| P | Pause or resume. Losing focus also pauses play. |
| M | Mute or unmute |
| Escape | Request a return to the title. Enter confirms and Escape cancels. |
| A–Z, Backspace, Enter | Type, correct and save up to three initials. Blank positions become A. |

Desktop gamepads use the D-pad, A to confirm, B to go back and Start to pause. Enter initials on the keyboard. WinForms uses XInput and Avalonia uses SDL2.

## Rules

Each player starts with three lives. Clear the board to continue on the next level. Lose a life to pass control to the next surviving player. After both players are out, qualifying scores enter the top ten in descending order. The desktop hosts share the local application data path `Gondwana/MazeChase/scores.json` on a given machine. Blazor uses origin-local browser storage. If storage fails, scores remain available for the current session.

| Action | Points |
| --- | ---: |
| Dot | 10 |
| Power dot | 50 |
| Successive ghosts during one power-up | 200, 400, 800, 1,600 |
| Cherry, orange, berry | 300, 500, 700 |

Players earn one extra life at 10,000, 20,000, 40,000, 80,000 and every 40,000 thereafter. A single award can cross multiple thresholds. Blinky pursues, Pinky aims ahead, Inky patrols corners and Clyde wanders until close. Each level shortens the ghosts' release delay, increases pursuit pressure and makes fruit appear sooner. The time limits and speed caps are in [Rules.cs](Gameplay/Rules.cs).

## Edit the shipped game in Studio

1. Select [assets](assets/) as the Working Directory. Open [mazechase.gaf](assets/mazechase.gaf) in Gondwana Studio.
2. Open the packed **motion.gani** entry. Select **player.default** and change its first frame duration from about 0.167 seconds to 0.375 seconds. Save the packed document and any pending archive changes.
3. Close and reopen the archive. Check the new value. Restart a host after rebuilding. The first mouth frame now lasts longer. Rebuild again to check that the value persists.
4. For a maze change, open **maze.gscn**. Paint a passage or wall and keep the player, ghosts, fruit marker and pickups connected. Save, rebuild and start a game. The game reads the revised grid and sprite positions at startup.
5. For a sound change, replace an audio entry in the archive, keeping its name, or redirect its packed reference in **sound.gsnd**. Use mono or stereo PCM WAV for all hosts.

The archive in Shared is the authoritative source. Desktop builds copy it to `assets/`. Blazor stages a disposable copy under `wwwroot/assets/` for development and publish. Editing a staged copy will lose that edit on the next copy. Builds, clean and publish never author the Shared archive. Score files and browser storage are independent of game assets.

Blazor builds a row cache from the packed maze at runtime. Eating a dot refreshes just its row. Edits such as rotated tiles, tile animations or mixed tile depths automatically use the regular scene renderer. All hosts read actor masks and bounds from the archive before handing collision checks to the maze simulation.

| Entry | Editing contract |
| --- | --- |
| `arcade.gts` | Named regions in the packed PNGs. Preserve keys referenced by frames. |
| `motion.gani` | Imported cycles, directional eyes, frightened and flashing states, fruit and defeat frames. |
| `cast.gspr` | Player, four bodies, shared eyes and fruit templates, including masks and collision insets. |
| `maze.gscn` | 28 × 31 orthogonal cells at 32 px, one layer, ten named placements. The `level.tileset.0` sheet supplies walls. The first two cells of `arcade` are dots and power dots. Erased cells are passages. Opposite open left/right edges connect. |
| `sound.gsnd` | Twelve logical cues pointing to packed WAV entries. |
| Images and audio | Replace content in the GAF. Keep atlas dimensions, identifiers and media formats compatible. |

This demo intentionally uses a fixed screen layout and stable gameplay keys. Changing geometry dimensions, template identities, named states or player/ghost nicknames requires corresponding code changes. The artwork, timing, layout within the grid, audio and placements can be edited as content.

## Import notes

The source was the supplied Godot 4.5 archive described in [ASSET-CREDITS.md](ASSET-CREDITS.md). No source repository, Godot runtime or loose media is needed to build or play.

* Studio's Godot scene importer converted the supplied TileMapLayer to GTS and GSCN and the player to GTS, GANI and GSPR.
* Each original ghost has a body and child eyes. The actor importer handles one animated sprite plus an auxiliary AnimationPlayer. For import, isolate each body with its original color track and import the shared eye sprite separately. Omit Inky's hidden debugging target. Color modulation is reported as an omitted track. The archive uses tinted body sheets, state machines and four positioned eye instances.
* Godot's procedural GradientTexture2D pellets, scripted dot placement, physics polygons and ColorRect do not transfer directly. The archive stores equivalent dot frames and placements, wall and trigger profiles, and the normalized grid. The host clears the background to black.
* The four supplied recordings were converted to PCM WAV. The added cues, bitmap glyphs, fruit and defeat frames are packaged alongside them. There is no Tiled source map in this project.
* Native serializers and AssetsFile produced the archive once. All authoring references point back into the same package. No build target can regenerate it.

## Code tour and verification

[Host](Host/) connects the engine simulation event, splash, keyboard and gamepads to the shared game. [Content](Content/) loads native definitions from a buffered GAF. [Gameplay](Gameplay/) advances movement in 1/120-second steps and uses a shared shortest-path map, seeded randomness, Gondwana collision groups, profile masks and AABBs. [Presentation](Presentation/) updates the scene sprites and draws the menu and HUD in view coordinates. [Persistence](Persistence/) keeps high scores independent of the archive. Both desktop hosts use one SDL output device through Gondwana's playback interfaces. Blazor uses the engine's browser audio backend.

The [demo tests](../../Testing/MazeChase.Tests/) cover player sessions, awards, movement, fruit, power-ups, storage, native references and runtime timing after a packed edit. On Windows, run the Studio save test with the following command.

```console
dotnet test Testing/Gondwana.Tooling.Studio.WinForms.Tests -c Release --filter FullyQualifiedName~MazeChasePacked
```

The test edits a tilesheet setting, a template nudge, the player placement, a sound volume and a frame duration in a temporary copy. It saves each document using Studio and checks all five values after reloading the archive. The scheduled demo job compares the source bytes against each published archive.
