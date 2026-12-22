# Input Handling

Platform adapters collect device state. Gondwana polls it during each simulation cycle and raises events that your game can handle before movement and collisions.

---

## Input systems

Use `Engine.Instance.Input` to reach the configured pollers. In a game host, its `Engine` property already refers to that instance.

| Device | Setup and examples |
| --- | --- |
| Keyboard | [[Keyboard Input Quick Start]] covers registering keys, repeat and release. |
| Mouse | [[Mouse Input Quick Start]] covers clicks, dragging, scrolling and tile picking. |
| Gamepad | [[Gamepad Input Quick Start]] covers controller discovery, buttons and analog input. |
| Touch | [[Touch Input Quick Start]] covers contacts, taps, swipes and pinch gestures. |

For games that also use menus or other controls, see [[Widgets Overview]]. The router's `UnhandledPrimaryAction` event lets the game receive clicks and taps that widgets did not claim.

---

## Engine cycle placement

Input is polled during `DoBackgroundTasks`, before rendering. That means input changes can affect movement, animation, or scene state before the next frame is drawn.

At the start of `RunSimulationCycle`, the engine checks whether gamepad connection discovery (`UpdateConnections()`, default 0.2 Hz) or state polling (`Poll()`, default 60 Hz) is due. Both run before `SimulationUpdating` and pre-cycle hooks, independently of `TargetFPS`.

Keyboard, mouse, touch and gamepad **events** follow in `DoBackgroundTasks`, after the pre-cycle timers. A handler can change movement before the engine advances sprites, resolves collisions and updates cameras in that cycle.

---

## Where to read next

[[Understanding Gondwana Input]] explains how the adapters, event pollers and game hosts work together. For implementation details, start with these files.

- `Gondwana/EngineInputSystems.cs`
- `Gondwana/Input/Keyboard/KeyboardEventPoller.cs`
- `Gondwana/Input/Mouse/MouseEventPoller.cs`
- `Gondwana/Input/Gamepad/GamepadEventPoller.cs`
- `Gondwana/Input/Touch/TouchEventPoller.cs`
