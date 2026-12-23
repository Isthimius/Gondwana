# Gondwana Games

Open [Gondwana.Games.sln](../Gondwana.Games.sln) to work on these games and their tests. Each game shares its rules and presentation across its hosts and uses published Gondwana NuGet packages. The full [Gondwana.sln](../Gondwana.sln) includes these same projects alongside the engine, tools and [demos](../Demos/).

| Game | Description | Hosts |
| --- | --- | --- |
| [Spot!](Spot.WinForms/) | A turn-based territory game for two to four human or computer-controlled players, featuring in-engine menus, dialogs, effects, and audio. [Play online](https://isthimius.itch.io/spot). | [WinForms](Spot.WinForms/) · [Avalonia](Spot.Avalonia/) · [Blazor](Spot.Blazor/) · [Shared code](Spot.Shared/) |
| [Slider](Slider.Shared/) | A sliding-picture puzzle with custom images, game widgets, high scores, and portable save files. | [WinForms](Slider.WinForms/) · [Blazor](Slider.Blazor/) · [Shared code](Slider.Shared/) |
| [Maze Chase](MazeChase.Shared/) | Eat dots, dodge four ghosts and chase wandering fruit solo or in alternating turns. Edit the packed maze, animation and sound in Studio. | [WinForms](MazeChase.WinForms/) · [Avalonia](MazeChase.Avalonia/) · [Blazor](MazeChase.Blazor/) · [Shared code](MazeChase.Shared/) |

## Run a game

Install the .NET 10 SDK specified in [global.json](../global.json) and run a host from the repository root. For example, to play Spot! on Windows, macOS or Linux, run the Avalonia host.

```console
dotnet run --project Games/Spot.Avalonia
```

WinForms hosts require Windows. For a browser host, install the WebAssembly workload, then open the local URL printed by the application.

```console
dotnet workload install wasm-tools
dotnet run --project Games/Slider.Blazor
```

## Build and test

The games use the namespaces `Gondwana.Games.Spot`, `Gondwana.Games.Slider` and `Gondwana.Games.MazeChase`. Each host references its game’s `.Shared` project. [GondwanaPackages.props](GondwanaPackages.props) pins the Gondwana packages for all three games. The corresponding test projects live under [Testing/](../Testing/).

```console
dotnet workload restore Gondwana.Games.sln -p:EnableWindowsTargeting=true
dotnet build Gondwana.Games.sln -c Release -p:EnableWindowsTargeting=true
dotnet test Testing/Spot.Tests -c Release
dotnet test Testing/Slider.Tests -c Release
dotnet test Testing/MazeChase.Tests -c Release
```

For an example of sharing editable content across all three hosts, see [Maze Chase in Studio](MazeChase.Shared/README.md#edit-the-shipped-game-in-studio).
