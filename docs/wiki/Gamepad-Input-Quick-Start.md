> A compact reference for controller buttons, analog sticks, triggers, XInput, and SDL2 in Gondwana.

---

## Contents

- [Choose a Backend](#choose-a-backend)
- [The Basic Pattern](#the-basic-pattern)
- [Show the A Button Being Pressed](#show-the-a-button-being-pressed)
- [Register Every Connected Controller](#register-every-connected-controller)
- [Read an Analog Stick](#read-an-analog-stick)
- [Read Triggers](#read-triggers)
- [Handle Held-Button Repeat](#handle-held-button-repeat)
- [Support Hot-Plugged Controllers](#support-hot-plugged-controllers)
- [Pause or Remove Bindings](#pause-or-remove-bindings)
- [Cleanup](#cleanup)
- [Cheat Sheet](#cheat-sheet)
- [Common Problems](#common-problems)
- [Further Reading](#further-reading)

---

# Choose a Backend

Gondwana currently provides two common gamepad backends.

| Backend | Best fit | Initialization |
|---|---|---|
| XInput | Xbox-compatible controllers on Windows | `Engine.InitializeXInputGamepadManager()` |
| SDL2 | Cross-platform controller support | `Engine.InitializeSdlGamepadManager()` |

WinForms hosts initialize XInput before `OnGamepadManagerInitialized()`. An Avalonia GPU host exposes that same hook but leaves manager selection to the game. Avalonia bitmap and Blazor hosts call `OnConfigureGamepads()` instead. XInput and SDL2 are desktop options. A browser game needs a browser-compatible manager.

The examples use the host's `Engine` property. Outside a host use `Engine.Instance`. The XInput and SDL2 extension methods live in `Gondwana.WinForms` and `Gondwana.Input.SDL2`, respectively.

---

# The Basic Pattern

Gamepad setup has four parts:

```text
Initialize manager
    ↓
Discover connected adapters
    ↓
Register a button for each GamepadId
    ↓
Handle ButtonDown
```

The manager owns devices. The engine schedules connection discovery and live controller-state polling independently, and the event poller owns registered button events.

By default:

- `UpdateConnections()` runs at `0.2 Hz` (once every five seconds).
- `Poll()` runs at `60 Hz`.
- both operations run in the input/simulation phase, before game callbacks and `GamepadEventPoller` consume controller state.

These cadences are controlled by `Engine.Configuration.GamepadConnectionUpdateFrequencyHz` and `Engine.Configuration.GamepadPollFrequencyHz`. They are independent of `TargetFPS`, including when rendering is uncapped.

---

# Show the A Button Being Pressed

This WinForms/XInput example registers the A button on existing controllers.

```csharp
using Gondwana.Input.Gamepad;
```

```csharp
protected override void OnGamepadManagerInitialized()
{
    var manager = Engine.Input.GamepadManager;
    var poller = Engine.Input.GamepadEventPoller;

    if (manager is null || poller is null)
        return;

    // Assigning the manager performs one initial discovery/state refresh.
    poller.ButtonDown += OnGamepadButtonDown;

    foreach (var gamepad in manager.ConnectedAdapters)
    {
        poller.StartMonitoringButton(
            gamepad.GamepadId,
            button: "A");
    }
}
```

```csharp
private void OnGamepadButtonDown(
    GamepadButtonDownEventArgs e)
{
    if (e.Config.Button == "A")
    {
        Console.WriteLine(
            $"A is down on {e.Adapter.GamepadId}.");
    }
}
```

For XInput, controller IDs look like:

```text
XInput_0
XInput_1
XInput_2
XInput_3
```

---

# Register Every Connected Controller

```csharp
private void RegisterButtons(
    IGamepadAdapter gamepad)
{
    var poller =
        Engine.Input.GamepadEventPoller!;

    poller.StartMonitoringButton(
        gamepad.GamepadId,
        "A");

    poller.StartMonitoringButton(
        gamepad.GamepadId,
        "B");

    poller.StartMonitoringButton(
        gamepad.GamepadId,
        "Start");
}
```

```csharp
foreach (var gamepad in manager.ConnectedAdapters)
{
    RegisterButtons(gamepad);
}
```

Button names come from the selected backend.

## XInput examples

```text
A
B
X
Y
Start
Back
DPadUp
DPadDown
DPadLeft
DPadRight
LeftShoulder
RightShoulder
```

## SDL2 examples

SDL2 names mirror its enum values:

```text
SDL_CONTROLLER_BUTTON_A
SDL_CONTROLLER_BUTTON_B
SDL_CONTROLLER_BUTTON_X
SDL_CONTROLLER_BUTTON_Y
```

A portable game should map backend-specific names to game actions.

---

# Read an Analog Stick

Analog sticks are continuous state. Read them from the adapter.

```csharp
private void ReadLeftStick(
    IGamepadAdapter gamepad)
{
    var stick = gamepad.LeftStick?
        .WithDeadzone(0.20f);

    if (stick is not { } value)
        return;

    if (!value.IsEngaged())
        return;

    Console.WriteLine(
        $"Stick: {value.X:0.00}, {value.Y:0.00}");
}
```

For integrated movement, set velocity on each update, including when the stick returns to center.

```csharp
var stick = gamepad.LeftStick?.WithDeadzone(0.20f);
var direction = stick is { } value
    ? new Vector2(value.X, -value.Y)
    : Vector2.Zero;

player.Movement.SetVelocity(direction * moveSpeed);
```

The Y sign may need to be inverted because many game worlds use positive Y downward while controller APIs commonly describe up as positive.

## Direction-only input

```csharp
StickDirection direction =
    value.Direction(0.20f);

if (direction.HasFlag(
        StickDirection.Left))
{
    MoveLeft();
}
```

---

# Read Triggers

```csharp
float left =
    gamepad.LeftTrigger;

float right =
    gamepad.RightTrigger;
```

Typical values are normalized:

```text
0.0 = not pressed
1.0 = fully pressed
```

Example:

```csharp
if (gamepad.RightTrigger > 0.5f)
{
    Accelerate();
}
```

For continuous trigger behavior, read the adapter state during your update path rather than relying on a button event.

---

# Handle Held-Button Repeat

`ButtonDown` may fire repeatedly while the button remains held.

Control the interval when registering:

```csharp
poller.StartMonitoringButton(
    gamepad.GamepadId,
    "A",
    timeBetweenEvents: 0.20);
```

This is useful for menu navigation.

For one jump per press, compare successive controller samples. This example uses `System.Linq` for `Contains`. Call this method once per simulation update for the selected XInput player, passing `null` on disconnect. Keep separate previous-state flags for additional players.

```csharp
private bool _jumpWasDown;

private void UpdateJump(IGamepadAdapter? gamepad)
{
    bool down = gamepad?.PressedButtons.Contains("A") == true;

    if (down && !_jumpWasDown)
        Jump();

    _jumpWasDown = down;
}
```

`ButtonDown` has no matching release event. Checking the adapter on every update lets a release reset the flag. This approach reads device state directly, so apply your game's pause and input rules here too.

---

# Support Hot-Plugged Controllers

A controller may connect after initial setup.

Track registered IDs:

```csharp
private readonly HashSet<string>
    _registeredGamepads = new();
```

```csharp
private void RegisterNewGamepads()
{
    var manager =
        Engine.Input.GamepadManager;

    if (manager is null)
        return;

    foreach (var gamepad in manager.ConnectedAdapters)
    {
        if (!_registeredGamepads.Add(
                gamepad.GamepadId))
        {
            continue;
        }

        RegisterButtons(gamepad);
    }
}
```

Call this from an appropriate game update or periodic timer. A newly attached controller becomes visible after the next configured connection-discovery pass; the default maximum delay is about five seconds.

Do not put `UpdateConnections()` or `Poll()` in an unbounded loop. The engine schedules them independently through `GamepadConnectionUpdateFrequencyHz` and `GamepadPollFrequencyHz`.

Custom `IGamepadManager<T>` implementations must provide both methods. Discover devices in `UpdateConnections()` and read the connected controllers in `Poll()`.

---

# Pause or Remove Bindings

Pause every gamepad event:

```csharp
poller.PauseAllInput = true;
```

Resume:

```csharp
poller.PauseAllInput = false;
```

Pause one configuration:

```csharp
poller
    .AllButtonConfigsByGamepadId[gamepadId]["A"]
    .IsPaused = true;
```

Stop one button:

```csharp
poller.StopMonitoringButton(
    gamepadId,
    "A");
```

Stop all buttons for one controller:

```csharp
poller.StopMonitoringAllButtons(
    gamepadId);
```

---

# Cleanup

```csharp
protected override void UnhookEvents()
{
    if (Engine.Input.GamepadEventPoller is { } poller)
        poller.ButtonDown -= OnGamepadButtonDown;
}
```

The engine also clears registrations for currently connected controllers during disposal.

---

# Cheat Sheet

## Initialize XInput

```csharp
Engine.InitializeXInputGamepadManager();
```

## Initialize SDL2

```csharp
Engine.InitializeSdlGamepadManager();
```

## Register A

```csharp
poller.StartMonitoringButton(
    gamepad.GamepadId,
    "A");
```

## Handle event

```csharp
if (e.Config.Button == "A")
{
}
```

## Read left stick

```csharp
var stick =
    gamepad.LeftStick?
        .WithDeadzone(0.20f);
```

## Read triggers

```csharp
float left = gamepad.LeftTrigger;
float right = gamepad.RightTrigger;
```

## Controller identity

```csharp
string id = gamepad.GamepadId;
```

## Polling cadences

```csharp
Engine.Configuration.GamepadConnectionUpdateFrequencyHz = 0.2; // every 5 seconds
Engine.Configuration.GamepadPollFrequencyHz = 60;              // live state
```

---

# Common Problems

## No controllers appear during initialization

Assigning a gamepad manager performs one initial connection discovery and state poll, so controllers already present during initialization should appear immediately.

For later connections, allow the next scheduled discovery pass to run. It also refreshes the event poller's adapter list, preserving existing bindings. Calling `manager.UpdateConnections()` directly updates only the manager's collection.

Ongoing automatic discovery defaults to `0.2 Hz` and state polling defaults to `60 Hz`.

## A controller appears, but A does nothing

Confirm the button name for the active backend.

XInput:

```text
A
```

SDL2:

```text
SDL_CONTROLLER_BUTTON_A
```

## One press triggers several actions

`ButtonDown` can repeat while held. Increase `timeBetweenEvents` to slow repetition. For one action per press, compare successive button samples as shown above.

## The stick drifts while untouched

Apply a deadzone:

```csharp
var filtered = gamepad.LeftStick?.WithDeadzone(0.20f);
```

Use the returned value. The adapter still exposes its original reading.

## A newly connected controller has no bindings

Register the buttons for its new `GamepadId`.

## The controller state seems stale

Gondwana refreshes controller state in the input/simulation phase before game callbacks and button-event polling. The default state cadence is `60 Hz`, independent of render FPS.

If lower latency or lower polling overhead is desired, adjust:

```csharp
Engine.Configuration.GamepadPollFrequencyHz = 120;
```

Connection discovery is a separate, much slower cadence and does not control live stick/button responsiveness for already-connected controllers.

---

# Further Reading

- [[Understanding Gondwana Input]]
- [[Keyboard Input Quick Start]]
- [[Mouse Input Quick Start]]
- [[Touch Input Quick Start]]
