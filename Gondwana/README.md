# Gondwana Game Engine

**Gondwana** is a 2D and 2.5D game engine for C# / .NET 10 focused on
tile-based worlds, layered rendering, and practical engine architecture.

It provides fine-grained control over rendering, timing, and scene
composition while remaining lightweight and straightforward to integrate
into .NET applications.

## Features

-   Tile and sprite rendering
-   Frame-cycle animation for tiles and sprites, with optional code-first state machines for sprites. [Animation guide](https://github.com/Isthimius/Gondwana/wiki/Tile-Animation#code-first-sprite-state-machines)
-   Layered scenes with z-ordering
-   Parallax support
-   Camera / view system
-   [Weighted A* pathfinding](https://github.com/Isthimius/Gondwana/wiki/Pathfinding) on scene layers and standalone grids
-   [FollowPath and NavigateTo](https://github.com/Isthimius/Gondwana/wiki/Movement-and-Controllers#movement-collision-and-pathfinding) with waypoint events and replanning
-   [Navigation profiles](https://github.com/Isthimius/Gondwana/wiki/Navigation-Profiles) stored per scene and selected by sprite templates or individual placements
-   [Movement budgets and shared distance fields](https://github.com/Isthimius/Gondwana/wiki/Pathfinding#which-search-should-i-use)
-   [Studio navigation editing](https://github.com/Isthimius/Gondwana/wiki/Navigation-in-Studio) with GTS defaults, a terrain cost matrix and previews by profile
-   Collision detection
-   Particle effects
-   SkiaSharp-based rendering
-   SVG asset support (`SvgResource` + `DirectSvg`) for scalable UI/icon rendering
-   Retained geometric drawings (`DirectRectangle`, `DirectLine`, `DirectPolyline`, `DirectPolygon`, `DirectEllipse`, `DirectPath`)
-   Backend-neutral audio resource and playback contracts
-   Cross-platform architecture

## Installation

``` bash
dotnet add package Gondwana
```

## Documentation

-   **[Source Code](https://github.com/isthimius/Gondwana)**
-   **[Architecture & Guides](https://github.com/isthimius/Gondwana/wiki)**
-   **[API Reference (Doxygen)](https://isthimius.github.io/Gondwana/api/)**
-   **[Release History](https://github.com/Isthimius/Gondwana/blob/master/Gondwana/CHANGELOG.md)**

## Related Packages

-   `Gondwana.Audio.NAudio` --- Windows desktop audio playback through NAudio
-   `Gondwana.Audio.Browser` --- Browser-based audio playback support
-   `Gondwana.Audio.Midi` --- MIDI playback and sequencing support through the NAudio backend
-   `Gondwana.Avalonia` --- Avalonia rendering and input adapters
-   `Gondwana.Avalonia.Hosting` --- Avalonia-specific game host that integrates rendering and input into the Gondwana lifecycle
-   `Gondwana.Blazor` --- Web assembly rendering and input adapters
-   `Gondwana.Blazor.Hosting` --- Blazor-specific game host that integrates rendering and input into the Gondwana lifecycle
-   `Gondwana.Hosting` --- Standard platform-agnostic scaffolding for initializing and running Gondwana games
-   `Gondwana.Input.SDL2` --- SDL2-based input handling
-   `Gondwana.Video` --- Video playback support
-   `Gondwana.Video.Widgets` --- Optional interactive video Widget bridge with opt-in dragging
-   `Gondwana.Widgets` --- UI widget library for creating in-game menus, HUDs, and overlays
-   `Gondwana.WinForms` --- WinForms rendering and input adapters
-   `Gondwana.WinForms.Hosting` --- WinForms-specific game host that integrates rendering and input into the Gondwana lifecycle
-   `Gondwana.Cli` --- Command-line interface for scaffolding and managing Gondwana projects
-   `Gondwana.Templates` --- Project templates for quickly starting new Gondwana games

## License

MIT
