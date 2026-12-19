# Gondwana Demos

This directory contains playable games, prototypes, and interactive engine demonstrations built with the [Gondwana Game Engine](../README.md). They illustrate how ordinary C# projects can use Gondwana for rendering, scene composition, movement, collision detection, input, audio, game UI, and more.

The demos range from small, focused examples to complete playable games. Several share the same game implementation across WinForms, Avalonia, and Blazor hosts.

## Cross-Platform Games

| Demo | Description | Hosts |
| --- | --- | --- |
| [Adventure](Gondwana.Adventure.Shared/) | An Atari 2600-inspired adventure with interconnected rooms, castles, dragons, inventory, and synthesized sound. | [WinForms](Gondwana.Adventure.WinForms/) · [Avalonia](Gondwana.Adventure.Avalonia/) · [Blazor](Gondwana.Adventure.Blazor/) |
| [Asteroids](Gondwana.Asteroids.Shared/) | Vector-style arcade space combat with inertial movement, world wrapping, splitting asteroids, enemy saucers, and particle explosions. | [WinForms](Gondwana.Asteroids.WinForms/) · [Avalonia](Gondwana.Asteroids.Avalonia/) · [Blazor](Gondwana.Asteroids.Blazor/) |
| [Breakout](Gondwana.Breakout.Shared/) | A classic brick-breaker with paddle-controlled rebounds, collision substeps, scoring, and procedurally generated artwork. | [WinForms](Gondwana.Breakout.WinForms/) · [Avalonia](Gondwana.Breakout.Avalonia/) · [Blazor](Gondwana.Breakout.Blazor/) |
| [Slider](Slider.Shared/) | A sliding-picture puzzle with custom images, game widgets, high scores, and portable save files. | [WinForms](Slider.WinForms/) · [Blazor](Slider.Blazor/) |
| [Maze Chase](MazeChase.Shared/) | Eat dots, dodge four ghosts and chase wandering fruit solo or in alternating turns. Edit the packed maze, animation and sound in Studio. | [WinForms](MazeChase.WinForms/) · [Avalonia](MazeChase.Avalonia/) · [Blazor](MazeChase.Blazor/) · [Shared code](MazeChase.Shared/) |
| [Spot!](Spot.WinForms/) | A turn-based territory game for two to four human or computer-controlled players, featuring in-engine menus, dialogs, effects, and audio. [Play online](https://isthimius.itch.io/spot). | [WinForms](Spot.WinForms/) · [Avalonia](Spot.Avalonia/) · [Blazor](Spot.Blazor/) · [Shared code](Spot.Shared/) |

The `.Shared` projects contain reusable game logic and presentation code. The platform-specific hosts provide the executable entry points and platform integrations rather than maintaining independent copies of each game.

## Windows Games and Prototypes

These projects use WinForms and run on Windows.

| Demo | Description |
| --- | --- |
| [Flappy](Gondwana.Flappy/) | A Flappy Bird-style game illustrating acceleration, obstacle collisions, procedural artwork, and HUD text. |
| [Platformer](Gondwana.Platformer/) | A side-view platform game with gravity, jumping, tile collisions, enemies, collectibles, and camera following. |
| [Pong](Gondwana.Pong/) | A compact two-paddle arcade game with single-player and local two-player modes. |
| [Rage to Pro](Gondwana.RageToPro/) | A management game featuring incremental progression, upgrades, and interactive controls. |
| [Azure Strike](Gondwana.SideScroller/) | A side-scrolling shooter showcasing camera-relative composition and multi-layer parallax. |
| [Space Duel](Gondwana.SpaceDuel/) | A spaceship combat game demonstrating rotation, acceleration, world wrapping, projectiles, and sprite-following health bars. |
| [Star Siege](Gondwana.StarSiege/) | A vertical shoot-'em-up with enemy waves, particle effects, and a destructible multi-part `CompositeSprite` boss. |
| [The Great Plop](Gondwana.TheGreatPlop/) | A humorous management prototype with pressure-based production, physical delivery, upgrades, and automation. |
| [Torchlight Dungeon](Gondwana.Torchlight/) | A top-down dungeon exploration demo showcasing dynamic lighting, darkness overlays, flicker, camera follow, and zoom. |
| [The Greenward Key](Gondwana.ZeldaPrototype/) | A Zelda-inspired action-RPG prototype with combat, dialogue, inventory, a dungeon, a boss, and save/load support. |

## Engine Feature Demonstrations

These Windows projects are interactive environments for exploring and manually exercising individual engine subsystems rather than complete games.

| Demo | Focus |
| --- | --- |
| [CoordinateTest](Gondwana.CoordinateTest/) | Grid coordinate systems and tile placement. |
| [ParticleTest](Gondwana.ParticleTest/) | Particle rendering and effects. |
| [VideoTest](VideoTest/) | Video playback, GPU presentation, video widgets, and playback lifecycle checks. Requires a media source. |
| [WidgetsTest](WidgetsTest/) | In-engine UI widgets and their interaction behavior. |

## Running the Demos

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and clone the repository. Run the desired executable project from the repository root, or open `Gondwana.sln` and select the project as your startup project if it is included in the solution.

For example:

```console
dotnet run --project Demos/Gondwana.StarSiege
dotnet run --project Demos/Gondwana.Breakout.WinForms
dotnet run --project Demos/Gondwana.Breakout.Avalonia
```

For browser demos, install the WebAssembly workload using the repository's SDK version:

```console
dotnet workload install wasm-tools
dotnet run --project Demos/Gondwana.Breakout.Blazor
```

Open the local URL printed by the application. Click the game canvas to focus keyboard input where required; browser audio may also require an initial user interaction.

WinForms requires Windows; Avalonia supports Windows, macOS, and Linux; Blazor runs in a WebAssembly-capable browser. Platform-specific audio and other capabilities may vary by host.

Consult the individual demo READMEs for controls, additional prerequisites, asset requirements, and implementation details.

## Using the Demos as Examples

The demos are useful references for particular engine features and game mechanics. They include both CPU bitmap and GPU-backed rendering examples, as well as different approaches to organizing game logic and content.

When starting a new game, prefer the current Gondwana project templates rather than copying an entire demo. The templates establish the recommended initialization, hosting, and GPU rendering configuration; the demos provide feature-specific examples to build upon.

Some demos contain third-party artwork or other assets subject to separate licensing terms. Review the individual asset notices before redistributing them.

## Further Reading

- [Gondwana repository and getting started guide](../README.md)
- [Gondwana project templates](../Tooling/Gondwana.Templates/)
- [Gondwana wiki](https://github.com/Isthimius/Gondwana/wiki)
- [API reference](https://isthimius.github.io/Gondwana/api/)
