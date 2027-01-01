# Asset pipeline

WinForms, Avalonia and Blazor share the same game assets. In a generated game,
`Shared/assets/packs.json` lists the GAF archives to load at startup.
**Keep the list and every listed GAF in source control.** Each GAF is editable
source content.

## Edit the starter game

For a desktop game created with `gondwana new avalonia Watch`, open
`Shared/assets/Watch.gaf` in [Gondwana Studio](Gondwana-Studio).
Edit the packed `Main.gscn`, save the archive, then run these commands from the
directory containing `Watch.sln`.

```sh
gondwana packs validate
dotnet build
gondwana run
```

The desktop host should show the edited scene. If you changed its logical ID,
update `content.Scenes["Main"]` in `Shared/GameScene.cs` too. Validation can
check dependencies between assets, but it cannot infer which scene your C# code selects.

## Package loose files

If you already edit assets inside a GAF, skip this step. For loose definitions
and media, choose how to handle the originals.

| Goal | Action |
| --- | --- |
| Add copies to an editable GAF | Use **Add / Import → Add** in Studio. Review dependencies and save the archive. |
| Move files into one or more GAFs | Use [File → Pack All](Gondwana-Studio#pack-all) and review the files Studio will remove after the move. |
| Build a separate GAF and keep loose sources | Run `gondwana assets pack ./Source ./siege.fortifications.gaf` in your pack's working directory. Use a separate output path so you preserve any hand-edited archive. |

When sharing a reusable pack, include its media and any license files.

## Load a shared template before a scene

In the [Harbor Watch sample](https://github.com/Isthimius/Gondwana/tree/master/Demos/AssetPacks/Fortifications),
`siege.fortifications.gaf` defines the sprite template `siege.fortifications.tower`.
The scenes in `Watch.gaf` place that tower.

To try this in a disposable game, follow the sample's **Build a copy** instructions.
In the temporary directory containing the new pack, create a fresh game, preview
the install and review the changes before applying them.

```sh
gondwana new avalonia Watch
cd Watch
gondwana packs install ../siege.fortifications.gaf
gondwana packs install ../siege.fortifications.gaf --commit
gondwana packs list
```

Return to the temporary directory and follow the sample's scene replacement
step to add the `Main` and `Harbor` scenes to the disposable game. Run the
remaining checks from the `Watch` directory.

The CLI copies the GAF into `Shared/assets/packs/` and records a `sha256` value
to protect local edits during updates and removals. If you copy the file manually,
the equivalent startup list needs only the filenames.

```json
{
  "packs": [
    { "fileName": "packs/siege.fortifications.gaf" },
    { "fileName": "Watch.gaf" }
  ]
}
```

Paths are relative to `Shared/assets/`. The host loads exactly the listed GAFs,
in order. It never appends `Watch.gaf` automatically. An empty `packs` array
passes validation, but the starter game would have no `Main` scene.

## Validate changes before launch

After changing a GAF or editing `packs.json` by hand, run `gondwana packs validate`.
It reads the saved files without changing them. A definition can use a dependency
in its own GAF or in an earlier one. Reversing the sample entries makes the tower
unavailable when the scenes need it. Restore the order and validate again.

| What you want to check | Command |
| --- | --- |
| Whether one GAF contains everything it needs | `gondwana assets validate Shared/assets/packs/siege.fortifications.gaf --pack` |
| Whether the game's startup GAFs work together in the listed order | `gondwana packs validate` |
| Startup dependencies along with project configuration, packages and other assets | `gondwana check` |

Checking `Watch.gaf` alone with `--pack` would report the missing tower even
when the startup order is correct. If two archives define the same template key,
reordering won't help. Remove one definition or rename it and update its references.

## Check a build

For CI, `gondwana packs validate --json` reports the load order and diagnostics.
The [CLI](Gondwana-CLI-Cheatsheet) returns exit code `1` on validation errors
and `0` on success or warnings alone.

To fail a build on those errors, install the matching CLI on the build machine
and make sure `gondwana` is on `PATH`. The current templates support this option.

```sh
dotnet build -p:GondwanaValidatePacks=true
```

The extra validation is off by default. If your game already uses `packs.json`
but predates the build option, run
`gondwana packs validate` before building or compare your
`Shared/AssetPacks.targets` with the [current template](https://github.com/Isthimius/Gondwana/blob/master/Tooling/Gondwana.Templates/templates/Shared/AssetPacks.targets).

## Publish and load

Build and publish copy `packs.json` and stage the listed GAFs. They leave the
source archives intact. Ship the published output, including `assets/` beside
the desktop executable or `wwwroot/assets/` for Blazor. Keep the `packs/`
subdirectory and filenames intact.

At [startup](Game-Hosts-and-Application-Startup#using-installed-asset-packs)
the host reads the list and archives asynchronously. On the host thread it calls
[LoadAll](Native-Content-Serialization#load-a-complete-archive) for each archive
in order. Gondwana loads tilesheets, animations and sprite templates before the
scenes that use them. The game picks its starting scene. The host keeps the
archives open until shutdown.
