Build **Wanderer**, a small game where the arrow keys move a bubble around an 8×8 board. Choose WinForms, Avalonia or Blazor. The same C# code and the same editable scene run on all three. By the end, you can add another platform without rewriting the game.

<a id="blazor-contents"></a>
## Contents

1. [Install the CLI and templates](#step-1--install-the-gondwana-cli-and-templates)
2. [Create one game](#step-2--create-one-game)
3. [Add the sprite image to the archive](#step-3--add-your-sprite)
4. [Find the platform host](#step-4--confirm-the-generated-gpu-host)
5. [Follow the lifecycle](#step-5--understand-the-host-lifecycle)
6. [Write the shared game](#step-6--write-the-shared-game)
7. [Run it and add another platform](#step-7--run-it)

<a id="blazor-what-youll-build"></a>
## What you'll build

| Part of Wanderer | Where it lives |
|---|---|
| Which GAFs load at startup | `Shared/assets/packs.json` |
| The grid and the image of the bubble | `Shared/assets/Wanderer.gaf` |
| Loading the image and the scene | `Shared/GameContent.cs` and `Shared/GameScene.cs` |
| Sprite placement and movement | `Shared/GameObjects.cs` |
| Key presses and event subscriptions | `Shared/GameInput.cs` and `Shared/Game.cs` |
| Which key codes mean left, right, up and down | `GameHost.cs` in the host directory |

<a id="blazor-prerequisites"></a>
## Prerequisites

- The .NET 10 SDK and a text editor or IDE.
- For WinForms, use Windows. For Avalonia, use Windows, macOS or Linux. For Blazor, use a WebGL-capable browser and the .NET 10 `wasm-tools` workload.
- The two-project Gondwana templates and a matching CLI. If your template produces one `.csproj` at the top level, it predates this layout. Installing newer templates only affects newly generated games.
- Download [spot_defaults.png](images/spot_defaults.png). This tilesheet has five bubble frames stacked vertically.

<a id="blazor-step-1"></a>
## Step 1 — Install the Gondwana CLI and templates

```bash
dotnet tool install --global Gondwana.Cli
gondwana templates install
```

If you already have the CLI, use `dotnet tool update --global Gondwana.Cli` instead of the first command. Check your installed templates with `gondwana templates list`.

<a id="step-2--scaffold-a-gpu-backed-winforms-project"></a>
<a id="blazor-step-2"></a>
## Step 2 — Create one game

Run **one** command from this table. The desktop examples select the GPU backbuffer. Omit `--backbuffer gpu` for a bitmap backbuffer.

| Platform | Command |
|---|---|
| WinForms | `gondwana new winforms Wanderer --backbuffer gpu` |
| Avalonia | `gondwana new avalonia Wanderer --backbuffer gpu` |
| Blazor | `gondwana new blazor Wanderer` |
| WinForms and Blazor | `gondwana new winforms,blazor Wanderer --backbuffer gpu` |
| All three | `gondwana new all Wanderer --backbuffer gpu` |

Blazor uses WebGL. Accept the CLI's offer to install the workload if needed. For a noninteractive setup, run `dotnet workload install wasm-tools` using the same .NET 10 SDK before creating the game.

Change to the game directory and run one of the hosts you created.

```bash
cd Wanderer
```

| Platform | Run with the CLI | Run with the .NET SDK |
|---|---|---|
| WinForms | `gondwana run -p WinForms` | `dotnet run --project WinForms` |
| Avalonia | `gondwana run -p Avalonia` | `dotnet run --project Avalonia` |
| Blazor | `gondwana run blazor` | `dotnet run --project Blazor` |

You should already see a grid. Close the game or stop the development server before continuing. Open `Wanderer.sln`. It contains `Shared/Wanderer.Shared.csproj` and one host project per selected platform, for example `Avalonia/Wanderer.Avalonia.csproj`.

<a id="blazor-step-3"></a>
## Step 3 — Add your sprite

The template lists `Wanderer.gaf` in `Shared/assets/packs.json`. All three hosts use that list at startup. The board is the `Main.gscn` entry in `Shared/assets/Wanderer.gaf`. Add the bubble image to that same archive.

Place the downloaded `spot_defaults.png` beside `Wanderer.sln`. Run these commands from that directory.

```bash
gondwana assets import spot_defaults.png Shared/assets/Wanderer.gaf --commit
gondwana assets list Shared/assets/Wanderer.gaf
```

Verify that the list shows a `SceneDefinition` named `main.gscn` and an `Image` named `spot_defaults.png`. The CLI lists archive keys in lowercase. Omit `--commit` to preview an import first. The game reads the image from the archive, so the loose PNG can now be moved elsewhere.

On Windows x64 you can also [download Gondwana Studio](https://github.com/Isthimius/Gondwana/releases/latest/download/Gondwana-Studio-Setup.exe) to inspect the packed scene. In [[Gondwana Studio]], open `Shared/assets/Wanderer.gaf`, expand the scene and select **Ground**. The layer has eight columns and eight rows, with 64×64-pixel cells and grid lines enabled. You can change its dimensions, save back to the archive and rebuild. Leave the layer name intact so the code below can find it.

<a id="blazor-step-4"></a>
## Step 4 — Confirm the generated GPU host

Open `GameHost.cs` in the platform directory. Check the base class if you followed the GPU examples.

| Host folder | Base class | Startup |
|---|---|---|
| `WinForms/` | `WinFormsGpuGameHost` | `GameWindow.cs` |
| `Avalonia/` | `AvaloniaGpuGameHost` | `GameWindow.cs` |
| `Blazor/` | `BlazorGpuGameHost` | `GameRenderSurface.razor` |

Keep the generated constructor and lifecycle methods. For this tutorial, the only edit to each host is registering its arrow keys in Step 6d.

<a id="blazor-step-5"></a>
## Step 5 — Understand the host lifecycle

WinForms and Avalonia windows await `GameHost.InitializeAsync`. The Blazor component awaits `GameHost.DownloadAssetsAsync` before calling `Initialize()`. Both paths read `packs.json` and the listed archives asynchronously before engine initialization. Follow the calls into `_game` to see which shared class owns each step.

1. The platform sets up input adapters. `OnKeyboardAdapterInitialized` is the point to register keys.
2. In `GameHost.LoadAssets`, the host opens the archive and calls `_game.Content.LoadAll(LoadStartupArchive)`. Once the definitions load successfully, the host sets `IsContentLoaded` to `true`. The game can then decode extra images in `LoadTilesheets`.
3. `GameScene.CreateInitialScene` picks the loaded scene with ID `Main`. Once the scene is bound, `GameObjects.CreateSprites` can place the player on its layer.
4. `OnEngineInitialized` runs before the simulation starts. We'll connect the input and movement handlers here.
5. The host calls `UnhookEvents` during disposal. This is where we'll remove our subscriptions.

### Which methods can I override?

Read down the chart in call order. A `🔒` marks a step you can't override on the indicated hosts. **Fixed** methods are non-virtual. **Sealed** means the platform host overrides the method and prevents `GameHost` from overriding it again.

The `↪ virtual` markers show the hooks your template already overrides. The generated `GameHost` class is itself sealed, so edit those methods directly in `GameHost.cs`. Follow their calls into `Shared/` for game logic.

```text
Initialize                                🔒 fixed
  → OnInitializing                        ↪ virtual
  → ConfigureLogging                      🔒 fixed
  → ConfigurePlatform                     🔒 sealed except on Avalonia GPU
      → OnConfigurePlatform               ↪ virtual
  → ConfigureInput                        🔒 fixed
      → ConfigureKeyboard                 🔒 sealed except on Avalonia GPU
          → OnKeyboardAdapterInitialized  ↪ virtual
      → ConfigureMouse                    🔒 sealed except on Avalonia GPU
          → OnMouseAdapterInitialized     ↪ virtual
      → ConfigureGamepads                 🔒 sealed on Blazor and Avalonia bitmap
          → OnGamepadManagerInitialized   ↪ virtual (WinForms, Avalonia GPU)
          → OnConfigureGamepads           ↪ virtual (Blazor, Avalonia bitmap)
      → ConfigureTouch                    🔒 sealed on Blazor and Avalonia bitmap
          → OnTouchAdapterInitialized     ↪ virtual
      → OnInputConfigured                 🔒 sealed
  → InitializeGameContent                 🔒 fixed
      → LoadContent                       🔒 fixed
          → LoadAssets                    ↪ virtual
          → LoadTilesheets                ↪ virtual
          → LoadAnimationCycles           ↪ virtual
      → CreateSceneGraph                  🔒 fixed
          → CreateInitialScene            ↪ virtual
          → CreateInitialViews            ↪ virtual
          → OnSceneGraphCreated           ↪ virtual
      → BindScene                         🔒 sealed except on Avalonia GPU
      → OnSceneBound                      ↪ virtual
      → InitializeSceneObjects            🔒 fixed
          → CreateSprites                 ↪ virtual
          → CreateDirectDrawings          ↪ virtual
  → InitializeEngine                      🔒 fixed
      → OnEngineInitialized               ↪ virtual
  → StartEngine                           🔒 fixed
      → OnEngineStarted                   ↪ virtual
  → OnInitialized                         ↪ virtual

Dispose                                   🔒 fixed
  → OnDisposing                           ↪ virtual
  → UnhookEvents                          ↪ virtual
  → OnDisposed                            ↪ virtual (desktop), 🔒 sealed (Blazor)
      → OnBlazorDisposed                  ↪ virtual (Blazor)
```

For example, in Step 6d you'll register the arrow keys in `OnKeyboardAdapterInitialized()`. At that point the platform has already connected its keyboard adapter. Follow `_game.Input` into `Shared/GameInput.cs` to see how Wanderer handles those keys.

For more on each hook, see [[Game Hosts and Application Startup]].

<a id="step-6--fill-in-wandererhostcs"></a>
<a id="blazor-step-6"></a>
## Step 6 — Write the shared game

In the following steps, add members inside the named classes. When a method already exists, put the code inside that method and retain the generated calls. Add missing `using` directives at the top of each file.

<a id="blazor-step-6a"></a>
### Step 6a — Load the tilesheet

In `Shared/GameContent.cs`, add `using Gondwana.Drawing.Tilesheets;` to the imports. Add this property to the class.

```csharp
public Tilesheet Bubble { get; private set; } = null!;
```

Step 3 added a raw PNG with no tilesheet definition. Decode it from the open archive inside `LoadTilesheets()`. The host already loaded any packed tilesheet definitions, so skip those here.

```csharp
var archive = Archives.Single(file => Path.GetFileName(file.SourcePath) == "Wanderer.gaf");
using var image = archive.Get(AssetTypes.Image, "spot_defaults.png")
    ?? throw new InvalidOperationException("Missing Image:spot_defaults.png in Wanderer.gaf");
Bubble = Gondwana.Engine.Instance.Managers.Tilesheets.LoadFromStream("bubble", image);
Bubble.DefaultRegion.TileSize = new System.Drawing.Size(93, 96);
```

The image stream stays open until decoding finishes. Each source frame is 93×96 pixels. We'll render the first frame at 56×56 pixels to fit inside a cell.

<a id="blazor-step-6b"></a>
### Step 6b — Use the starter scene

Open `Shared/GameScene.cs` and inspect `CreateInitialScene()`. Leave the generated method in place. This line chooses the board from the scenes the host loaded.

```csharp
Current = content.Scenes["Main"];
```

`Main.gscn` is the packed file name. `Main` is the scene ID inside it. The movement code below reads the row and column counts from the layer, so it will respect later board-size edits in Studio.

<a id="blazor-step-6c"></a>
### Step 6c — Place the sprite

In `Shared/GameObjects.cs`, add the following imports if needed.

```csharp
using Gondwana;
using Gondwana.Drawing;
using Gondwana.Drawing.Sprites;
using Gondwana.Physics.Movement.Easing;
```

Add these fields to the class. The player starts at column zero, row zero.

```csharp
private Sprite _player = null!;
private int _column;
private int _row;
private bool _moving;
```

Inside `CreateSprites()`, create a sprite on the **Ground** layer.

```csharp
var board = Scene["Ground"] ?? throw new InvalidOperationException("Missing Ground layer");
var frame = new Frame(Content.Bubble, 0, 0);
_player = Engine.Instance.Managers.Sprites.CreateSprite(board, frame);
_player.SetPosition(new(_column, _row));
_player.RenderSize = new System.Drawing.Size(56, 56);
_player.VertAlign = VerticalAlignment.Middle;
_player.Visible = true;
```

Add this method to the same class. Each move takes 0.15 seconds. The guard keeps a second key press from interrupting a move in progress.

```csharp
internal void Move(int dx, int dy)
{
    if (_moving)
        return;

    var board = _player.SceneLayer;
    int column = _column + dx;
    int row = _row + dy;
    if (column < 0 || column >= board.GridColumnCount ||
        row < 0 || row >= board.GridRowCount)
        return;

    _column = column;
    _row = row;
    _moving = true;
    _player.Movement
        .MoveTo(new(column, row), 0.15f, EasingKind.SmootherStep, 0f)
        .OnComplete(() => _moving = false);
}
```

<a id="blazor-step-6d"></a>
### Step 6d — Move the sprite with arrow keys

Add these members to `Shared/GameInput.cs`. Each platform supplies four integer key codes, and the same display names reach the shared handler on every platform.

```csharp
internal event Action<int, int>? MoveRequested;

public void MonitorArrows(int left, int right, int up, int down)
{
    if (Engine.Input.KeyboardEventPoller is not { } keyboard)
        return;

    keyboard.StartMonitoringKey(left, "Left");
    keyboard.StartMonitoringKey(right, "Right");
    keyboard.StartMonitoringKey(up, "Up");
    keyboard.StartMonitoringKey(down, "Down");
    keyboard.KeyDown += OnArrowKey;
}

private void OnArrowKey(KeyDownEventArgs args)
{
    if (args.KeyAction != KeyAction.Pressed)
        return;

    switch (args.KeyConfig.Key)
    {
        case "Left":  MoveRequested?.Invoke(-1, 0); break;
        case "Right": MoveRequested?.Invoke(1, 0); break;
        case "Up":    MoveRequested?.Invoke(0, -1); break;
        case "Down":  MoveRequested?.Invoke(0, 1); break;
    }
}
```

Apply the matching example to each host you created. In `GameHost.cs`, the desktop templates use an expression-bodied override (a method with `=>`). Replace that whole method with the block below. Leave the optional key registration examples commented out.

**WinForms** uses `System.Windows.Forms.Keys`, available through the project's implicit imports.

```csharp
protected override void OnKeyboardAdapterInitialized()
{
    _game.Input.OnKeyboardAdapterInitialized();
    _game.Input.MonitorArrows((int)Keys.Left, (int)Keys.Right, (int)Keys.Up, (int)Keys.Down);
}
```

**Avalonia** uses `Avalonia.Input.Key`. Add `using Avalonia.Input;` at the top of the file.

```csharp
protected override void OnKeyboardAdapterInitialized()
{
    _game.Input.OnKeyboardAdapterInitialized();
    _game.Input.MonitorArrows((int)Key.Left, (int)Key.Right, (int)Key.Up, (int)Key.Down);
}
```

**Blazor** uses `Gondwana.Blazor.Input.Keyboard.BlazorKey`. Add this call immediately after `_game.Input.OnKeyboardAdapterInitialized();` inside the existing override. Leave its other calls intact.

```csharp
_game.Input.MonitorArrows((int)BlazorKey.ArrowLeft, (int)BlazorKey.ArrowRight,
                          (int)BlazorKey.ArrowUp, (int)BlazorKey.ArrowDown);
```

Finally, in `Shared/Game.cs` add this line inside `OnEngineInitialized()` to connect the input event to the player.

```csharp
Input.MoveRequested += Objects.Move;
```

Leave the optional `SimulationUpdating` example commented out. This game moves one cell per key press. For continuous updates, use the simulation callback's elapsed time in seconds. See [[Timers and Engine Timing]].

<a id="blazor-step-6e"></a>
### Step 6e — Unhook events

Add this code inside `UnhookEvents()` in `Shared/GameInput.cs`.

```csharp
if (Engine.Input.KeyboardEventPoller is { } keyboard)
    keyboard.KeyDown -= OnArrowKey;
```

In `Shared/Game.cs`, add the following line inside `UnhookEvents()`. Keep the existing cleanup calls.

```csharp
Input.MoveRequested -= Objects.Move;
```

<a id="blazor-step-7"></a>
## Step 7 — Run it

Repeat the run command from Step 2. You should see the first blue bubble in the upper-left corner. Press and release an arrow key to move it one cell. In a browser, click the canvas first to give it keyboard focus.

### Add another platform

If you already created all three hosts, you can run any of them using the table in Step 2. Otherwise, stop the game and run a command for a missing platform beside `Wanderer.sln`.

```bash
gondwana add winforms --backbuffer gpu
gondwana add avalonia --backbuffer gpu
gondwana add blazor
```

Follow Step 6d for the new host’s key codes and imports. Run it using the table in Step 2. The movement, sprite and scene all come from the existing Shared project. With two desktop hosts, pass `-p WinForms` or `-p Avalonia` to `gondwana run`.

For a browser release, run `gondwana publish blazor` and serve the published files with `gondwana serve`. The default web root is `Blazor/bin/Release/net10.0-browser/publish/wwwroot/`.

<a id="what-the-spot-demo-adds"></a>
<a id="blazor-spot-demo"></a>
## What Spot! adds

The [Spot! game](https://github.com/Isthimius/Gondwana/tree/master/Games/Spot) uses the same shared game and host structure. Look there for these extensions.

| Spot feature | The extra pieces it uses |
|---|---|
| Two-to-four players | `Player[]` array; `SpotGame.NewGame()` handles multi-player turn order |
| Clone / Jump moves | `MovementType` enum + distance logic in `SpotGameField.GetMovementType()` |
| Cell capture | `SpotGameField.CaptureAdjacentCells()` run after each move lands |
| AI opponent | `SpotGameField.GetBestMovesForPlayer()` + a `Gondwana.Timers.Timer` for the delay |
| Particle effects | `ParticleEmitter` / `ParticleSurface` created by `SpotGameRuntime` during post-splash/gameplay setup |
| Score HUD | `TextBlock` + `DirectRectangle` created by `SpotGameRuntime.CreateTextBlockFields()` when a new game starts |
| Background music | Assets loaded from the packed `.gaf` via `Engine.Managers.AudioResources.LoadFromStream()` and played after the splash |
| Sprite animations | `sprite.StartJiggle()`, `sprite.PulseBy()`, `sprite.ResizeTo()` |

Read `Games/Spot/WinForms/Hosts/SpotGameHost.cs` and `SpotGameHost.Content.cs` for the WinForms host and assets. Gameplay and presentation live in `Games/Spot/Shared/Host/` (`SpotGameHost.Input.cs`, `SpotGameHost.Gameplay.cs`, `SpotGameHost.Presentation.cs`, `SpotGameHost.Particles.cs`, and `SpotGameHost.Hud.cs`).

---


<a id="blazor-key-mental-model"></a>
## Key mental model

The host knows what a key code means on its platform. The input handler translates it into a direction. The player decides whether the move fits the current scene. Changing the board in Studio or adding another host leaves that rule intact.

<a id="blazor-further-reading"></a>
## Further reading

- [[Game Hosts and Application Startup]]
- [[Gondwana CLI Cheatsheet]]
- [[Gondwana Studio]]
- [Spot! browser host](https://github.com/Isthimius/Gondwana/tree/master/Games/Spot/Blazor)
- [Template guide](https://github.com/Isthimius/Gondwana/blob/master/Tooling/Gondwana.Templates/README.md)
- [Stable API reference](https://isthimius.github.io/Gondwana/api/)
