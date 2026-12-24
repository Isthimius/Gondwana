# Authoritative project metadata for both generators and releases.
# Paths are repository-relative; omitted projects generate neither output.
# A commit touching more than one group intentionally appears under each one.
$ChangelogProjects = @(
    # core projects - individual changelogs and root changelog
    [pscustomobject]@{ Path = "Gondwana"; RootName = "Gondwana"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Gondwana.Audio.Browser"; RootName = "Gondwana.Audio.Browser"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Gondwana.Audio.Midi"; RootName = "Gondwana.Audio.Midi"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Gondwana.Audio.NAudio"; RootName = "Gondwana.Audio.NAudio"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Gondwana.Avalonia"; RootName = "Gondwana.Avalonia"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Gondwana.Avalonia.Hosting"; RootName = "Gondwana.Avalonia.Hosting"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Gondwana.Blazor"; RootName = "Gondwana.Blazor"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Gondwana.Blazor.Hosting"; RootName = "Gondwana.Blazor.Hosting"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Gondwana.Hosting"; RootName = "Gondwana.Hosting"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Gondwana.Input.SDL2"; RootName = "Gondwana.Input.SDL2"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Gondwana.Video"; RootName = "Gondwana.Video"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Gondwana.Video.Widgets"; RootName = "Gondwana.Video.Widgets"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Gondwana.Widgets"; RootName = "Gondwana.Widgets"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Gondwana.WinForms"; RootName = "Gondwana.WinForms"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Gondwana.WinForms.Hosting"; RootName = "Gondwana.WinForms.Hosting"; GenerateChangelog = $true; IncludeInRootChangelog = $true },

    # demo projects - individual changelogs but not root changelog
    [pscustomobject]@{ Path = "Demos/Gondwana.Adventure.Shared"; RootName = "Demos / Gondwana.Adventure.Shared"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Demos/Gondwana.Adventure.WinForms"; RootName = "Demos / Gondwana.Adventure.WinForms"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Demos/Gondwana.Adventure.Avalonia"; RootName = "Demos / Gondwana.Adventure.Avalonia"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Demos/Gondwana.Adventure.Blazor"; RootName = "Demos / Gondwana.Adventure.Blazor"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Demos/Gondwana.Asteroids.Shared"; RootName = "Demos / Gondwana.Asteroids.Shared"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Demos/Gondwana.Asteroids.WinForms"; RootName = "Demos / Gondwana.Asteroids.WinForms"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Demos/Gondwana.Asteroids.Avalonia"; RootName = "Demos / Gondwana.Asteroids.Avalonia"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Demos/Gondwana.Asteroids.Blazor"; RootName = "Demos / Gondwana.Asteroids.Blazor"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Demos/Gondwana.Breakout.Shared"; RootName = "Demos / Gondwana.Breakout.Shared"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Demos/Gondwana.Breakout.WinForms"; RootName = "Demos / Gondwana.Breakout.WinForms"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Demos/Gondwana.Breakout.Avalonia"; RootName = "Demos / Gondwana.Breakout.Avalonia"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Demos/Gondwana.Breakout.Blazor"; RootName = "Demos / Gondwana.Breakout.Blazor"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Demos/Gondwana.CoordinateTest"; RootName = "Demos / Gondwana.CoordinateTest"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Demos/Gondwana.Flappy"; RootName = "Demos / Gondwana.Flappy"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Demos/Gondwana.ParticleTest"; RootName = "Demos / Gondwana.ParticleTest"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Demos/Gondwana.Platformer"; RootName = "Demos / Gondwana.Platformer"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Demos/Gondwana.Pong"; RootName = "Demos / Gondwana.Pong"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Demos/Gondwana.RageToPro"; RootName = "Demos / Gondwana.RageToPro"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Demos/Gondwana.SideScroller"; RootName = "Demos / Gondwana.SideScroller"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Demos/Gondwana.SpaceDuel"; RootName = "Demos / Gondwana.SpaceDuel"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Demos/Gondwana.StarSiege"; RootName = "Demos / Gondwana.StarSiege"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Demos/Gondwana.TheGreatPlop"; RootName = "Demos / Gondwana.TheGreatPlop"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Demos/Gondwana.Torchlight"; RootName = "Demos / Gondwana.Torchlight"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Demos/Gondwana.ZeldaPrototype"; RootName = "Demos / Gondwana.ZeldaPrototype"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Demos/VideoTest"; RootName = "Demos / VideoTest"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Demos/WidgetsTest"; RootName = "Demos / WidgetsTest"; GenerateChangelog = $true; IncludeInRootChangelog = $false },

    # Game projects have individual changelogs. Search both earlier layouts for commits across the moves.
    [pscustomobject]@{ Path = "Games/MazeChase/Shared"; PreviousPaths = @("Games/MazeChase.Shared", "Demos/MazeChase.Shared"); RootName = "Games / MazeChase.Shared"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Games/MazeChase/WinForms"; PreviousPaths = @("Games/MazeChase.WinForms", "Demos/MazeChase.WinForms"); RootName = "Games / MazeChase.WinForms"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Games/MazeChase/Avalonia"; PreviousPaths = @("Games/MazeChase.Avalonia", "Demos/MazeChase.Avalonia"); RootName = "Games / MazeChase.Avalonia"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Games/MazeChase/Blazor"; PreviousPaths = @("Games/MazeChase.Blazor", "Demos/MazeChase.Blazor"); RootName = "Games / MazeChase.Blazor"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Games/Slider/WinForms"; PreviousPaths = @("Games/Slider.WinForms", "Demos/Slider.WinForms"); RootName = "Games / Slider.WinForms"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Games/Slider/Blazor"; PreviousPaths = @("Games/Slider.Blazor", "Demos/Slider.Blazor"); RootName = "Games / Slider.Blazor"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Games/Slider/Shared"; PreviousPaths = @("Games/Slider.Shared", "Demos/Slider.Shared"); RootName = "Games / Slider.Shared"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Games/Spot/Avalonia"; PreviousPaths = @("Games/Spot.Avalonia", "Demos/Spot.Avalonia"); RootName = "Games / Spot.Avalonia"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Games/Spot/Blazor"; PreviousPaths = @("Games/Spot.Blazor", "Demos/Spot.Blazor"); RootName = "Games / Spot.Blazor"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Games/Spot/Shared"; PreviousPaths = @("Games/Spot.Shared", "Demos/Spot.Shared"); RootName = "Games / Spot.Shared"; GenerateChangelog = $true; IncludeInRootChangelog = $false },
    [pscustomobject]@{ Path = "Games/Spot/WinForms"; PreviousPaths = @("Games/Spot.WinForms", "Demos/Spot.WinForms"); RootName = "Games / Spot.WinForms"; GenerateChangelog = $true; IncludeInRootChangelog = $false },

    # tooling projects - individual changelogs and root changelog
    [pscustomobject]@{ Path = "Tooling/Studio/Plugin/Gondwana.Tooling.Studio.Plugin.ProjectDiagnostics"; RootName = "Tooling / Gondwana.Tooling.Studio.Plugin.ProjectDiagnostics"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Tooling/Studio/Plugin/Gondwana.Tooling.Studio.Plugin.ExternalImport"; RootName = "Tooling / Gondwana.Tooling.Studio.Plugin.ExternalImport"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Tooling/Studio/Plugin/Gondwana.Tooling.Studio.Plugin.Video"; RootName = "Tooling / Gondwana.Tooling.Studio.Plugin.Video"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Tooling/Gondwana.Tooling.Assets"; RootName = "Tooling / Gondwana.Tooling.Assets"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Tooling/Gondwana.Tooling.Importers"; RootName = "Tooling / Gondwana.Tooling.Importers"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Tooling/Gondwana.Cli"; RootName = "Tooling / Gondwana.Cli"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Tooling/Gondwana.Mcp"; RootName = "Tooling / Gondwana.Mcp"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Tooling/Gondwana.Templates"; RootName = "Tooling / Gondwana.Templates"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Tooling/Studio/Gondwana.Tooling.Studio.Assets.WinForms"; RootName = "Tooling / Gondwana.Tooling.Studio.Assets.WinForms"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Tooling/Studio/Gondwana.Tooling.Studio.Animations.WinForms"; RootName = "Tooling / Gondwana.Tooling.Studio.Animations.WinForms"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Tooling/Studio/Gondwana.Tooling.Studio.Audio.WinForms"; RootName = "Tooling / Gondwana.Tooling.Studio.Audio.WinForms"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Tooling/Studio/Gondwana.Tooling.Studio.Core"; RootName = "Tooling / Gondwana.Tooling.Studio.Core"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Tooling/Studio/Gondwana.Tooling.Studio.WinForms"; RootName = "Tooling / Gondwana.Tooling.Studio.WinForms"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Tooling/Studio/Gondwana.Tooling.Studio.Scenes.WinForms"; RootName = "Tooling / Gondwana.Tooling.Studio.Scenes.WinForms"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Tooling/Studio/Gondwana.Tooling.Studio.SceneViewer.WinForms"; RootName = "Tooling / Gondwana.Tooling.Studio.SceneViewer.WinForms"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Tooling/Studio/Gondwana.Tooling.Studio.Sprites.WinForms"; RootName = "Tooling / Gondwana.Tooling.Studio.Sprites.WinForms"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    [pscustomobject]@{ Path = "Tooling/Studio/Gondwana.Tooling.Studio.Tilesheets.WinForms"; RootName = "Tooling / Gondwana.Tooling.Studio.Tilesheets.WinForms"; GenerateChangelog = $true; IncludeInRootChangelog = $true },
    
    # Shared Studio libraries have no individual changelogs, but belong in the root.
    [pscustomobject]@{
        Path = $null
        RootName = "Tooling / Studio Shared"
        GenerateChangelog = $false
        IncludeInRootChangelog = $true
        IncludePaths = @("Tooling/Studio/Shared/**/*")
    },

    # root-only areas - no individual changelogs, but included in root changelog
    [pscustomobject]@{
        Path = $null
        RootName = "Build / Repository"
        GenerateChangelog = $false
        IncludeInRootChangelog = $true
        IncludePaths = @(
            ".github/**/*",
            "Solution Items/**/*",
            "Tooling/scripts/**/*",
            "Directory.Build.props",
            "Directory.Build.targets",
            "Directory.Packages.props",
            "version.json",
            "global.json",
            "NuGet.config",
            "cliff.toml",
            ".editorconfig",
            ".gitignore",
            "*.sln",
            "README.md"
        )
    }
)
