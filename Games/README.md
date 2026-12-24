# Gondwana Games

Open [Gondwana.Games.sln](../Gondwana.Games.sln) to work on these games and their tests. Each game shares its rules and presentation across its hosts and uses published Gondwana NuGet packages. In Solution Explorer, expand a game and then a folder such as `Shared` to find its project. For example, `Spot/Shared` contains `Spot.Shared`. The full [Gondwana.sln](../Gondwana.sln) groups the same projects under `Games` alongside the engine, tools and [demos](../Demos/).

| Game | Description | Projects |
| --- | --- | --- |
| [Spot!](Spot/) | A turn-based territory game for two to four human or computer-controlled players, featuring in-engine menus, dialogs, effects, and audio. [Play online](https://isthimius.itch.io/spot). | [WinForms](Spot/WinForms/) · [Avalonia](Spot/Avalonia/) · [Blazor](Spot/Blazor/) · [Shared code](Spot/Shared/) · [Tests](Spot/Tests/) |
| [Slider](Slider/) | A sliding-picture puzzle with custom images, game widgets, high scores, and portable save files. | [WinForms](Slider/WinForms/) · [Blazor](Slider/Blazor/) · [Shared code](Slider/Shared/) · [Tests](Slider/Tests/) |
| [Maze Chase](MazeChase/) | Eat dots, dodge four ghosts and chase wandering fruit solo or in alternating turns. Edit the packed maze, animation and sound in Studio. | [WinForms](MazeChase/WinForms/) · [Avalonia](MazeChase/Avalonia/) · [Blazor](MazeChase/Blazor/) · [Shared code](MazeChase/Shared/) · [Tests](MazeChase/Tests/) |

## Run a game

Install the .NET 10 SDK specified in [global.json](../global.json) and run a host from the repository root. For example, to play Spot! on Windows, macOS or Linux, run the Avalonia host.

```console
dotnet run --project Games/Spot/Avalonia
```

WinForms hosts require Windows. For a browser host, install the WebAssembly workload, then open the local URL printed by the application.

```console
dotnet workload install wasm-tools
dotnet run --project Games/Slider/Blazor
```

## Build and test

The games use the namespaces `Gondwana.Games.Spot`, `Gondwana.Games.Slider` and `Gondwana.Games.MazeChase`. Each game has a `Shared/` project, a `Tests/` project and one folder per host. For example, [Spot.WinForms.csproj](Spot/WinForms/Spot.WinForms.csproj) references [Spot.Shared.csproj](Spot/Shared/Spot.Shared.csproj). [GondwanaPackages.props](GondwanaPackages.props) pins the Gondwana packages for all three games.

```console
dotnet workload restore Gondwana.Games.sln -p:EnableWindowsTargeting=true
dotnet build Gondwana.Games.sln -c Release -p:EnableWindowsTargeting=true
dotnet test Games/Spot/Tests -c Release
dotnet test Games/Slider/Tests -c Release
dotnet test Games/MazeChase/Tests -c Release
```

For an example of sharing editable content across all three hosts, see [Maze Chase in Studio](MazeChase/Shared/README.md#edit-the-shipped-game-in-studio).
