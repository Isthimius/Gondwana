Quick reference for all `gondwana` commands and their options.

---

## Installation

Install the CLI as a .NET global tool from NuGet:

```sh
dotnet tool install --global Gondwana.Cli
```

Update to the latest version:

```sh
dotnet tool update --global Gondwana.Cli
```

Uninstall:

```sh
dotnet tool uninstall --global Gondwana.Cli
```

After installation the `gondwana` command is available in any terminal.

---

## Create a game and add a platform

Install the .NET 10 SDK, the CLI and the matching two-project templates. In this example, close the desktop game before running the browser version.

```sh
gondwana templates install
gondwana new avalonia MyGame --backbuffer gpu
cd MyGame
gondwana run
gondwana add blazor
gondwana run blazor
```

`MyGame.sln` initially contains `Shared/MyGame.Shared.csproj` and `Avalonia/MyGame.Avalonia.csproj`. Adding Blazor creates `Blazor/MyGame.Blazor.csproj` in the same solution. Both hosts use your existing `Shared/` code and `Shared/assets/MyGame.gaf`. Open that archive in Studio to edit the starter scene, `Main.gscn`. Save and rebuild to see edits in either host.

If you already know which platforms you need, [create the hosts together](#create-multiple-hosts-at-once) with `gondwana new avalonia,blazor MyGame --backbuffer gpu` or use `all` to include WinForms too.

### Select a project

| From the generated solution directory | Target |
|---|---|
| `gondwana info`, `gondwana check`, `gondwana upgrade --dry-run` | Shared and the game hosts |
| `gondwana run`, `gondwana publish` | The single desktop host. With both installed, choose `-p WinForms` or `-p Avalonia`. |
| `gondwana run blazor`, `gondwana publish blazor`, `gondwana publish itch`, `gondwana serve`, `gondwana deploy` | The Blazor host |
| `gondwana add widgets -p Shared` | The Shared project only |

Commands that accept `-p` or `--project` also accept a specific project file or its directory. Use `dotnet run --project Avalonia` or `dotnet run --project Blazor` with the .NET SDK directly. Existing single-project games still work. Updating templates leaves their layout unchanged.

---

## Top-level commands

| Command | Description |
|---|---|
| [`gondwana help`](#-gondwana-help) | Show a summary of all available commands. |
| [`gondwana commands`](#-gondwana-commands) | List registered commands; use `--json` for machine-readable metadata. |
| [`gondwana doctor`](#-gondwana-doctor) | Validate the machine and Gondwana development toolchain. Pass `--fix` to auto-fix supported issues. |
| [`gondwana check`](#-gondwana-check) | Validate a Gondwana project's packages, resources, and configuration. |
| [`gondwana upgrade`](#-gondwana-upgrade) | Upgrade the Gondwana package family referenced by a project. |
| [`gondwana add <platform or feature>`](#-gondwana-add) | Add a host to a generated solution or a feature package to a project. |
| [`gondwana packs <subcommand>`](#-gondwana-packs) | Find, list, validate, install, update and remove project-local asset packs. |
| [`gondwana info`](#-gondwana-info) | Show information about the Gondwana project in the current directory. |
| [`gondwana assets <subcommand>`](#-gondwana-assets) | Pack, inspect, edit, validate and unpack bundles. Check references and generate keys. |
| [`gondwana import <subcommand>`](#-gondwana-import) | Analyze and convert external assets using shared import providers. |
| `gondwana animation <info\|validate>` | Inspect GANI documents and direct references. |
| `gondwana scene <info\|validate>` | Inspect GSCN documents and direct references. |
| `gondwana sprite <info\|validate>` | Inspect reusable GSPR template members and their GTS/GANI references. |
| `gondwana audio <info\|validate>` | Inspect GSND documents and direct references. |
| [`gondwana tilesheet <subcommand>`](#-gondwana-tilesheet) | Inspect and validate Gondwana `.gts` tilesheet definitions. |
| [`gondwana pack <source> <output>`](#-gondwana-pack) | Pack a directory into an asset bundle (shorthand for `gondwana assets pack`). |
| [`gondwana new <platforms> <name>`](#-gondwana-new) | Create one solution with a Shared library and one or more hosts. |
| [`gondwana run [<subcommand>]`](#-gondwana-run) | Run the desktop project by default, or run the Blazor/WebGL target. |
| [`gondwana publish [<subcommand>]`](#-gondwana-publish) | Publish the desktop project by default, or publish Blazor/WebGL or an itch.io package. |
| [`gondwana deploy [<subcommand>]`](#-gondwana-deploy) | Deploy Blazor/WebGL output by default, or deploy to itch.io. |
| [`gondwana serve`](#-gondwana-serve) | Serve an existing published browser build locally with the correct WASM headers. |
| [`gondwana templates <subcommand>`](#-gondwana-templates) | Manage Gondwana `dotnet new` templates. |

---

## 📜 `gondwana help`

Prints a formatted table of all available commands with short descriptions, then reminds you to run `gondwana <command> --help` for detailed usage.

*No arguments or options.*

---

## 📜 `gondwana commands`

```sh
gondwana commands
gondwana commands --json
```

Lists executable commands and emits a versioned JSON catalog on request. The JSON
includes CLI version, command groups, paths, aliases, default commands, descriptions,
examples, argument and option metadata, completion hints and conservative effect
classifications. It describes the CLI registrations and settings rather than
parsing formatted help. Use it for command discovery and autocomplete; the CLI
still owns actual argument and content validation. Sensitive defaults are omitted.

---

## 📜 `gondwana doctor`

Checks the machine and development toolchain. This is the broad environment check; use [`gondwana check`](#-gondwana-check) to inspect one project.

| Option | Description |
|---|---|
| `--fix` | Automatically fix supported issues, then rerun all checks and display the updated results. |

Checks performed:

- Git and its version
- .NET SDK and its version (.NET 10 is required for current Gondwana tooling)
- the repository-local `nbgv` tool
- the Gondwana CLI global tool
- Gondwana templates (`gondwana-winforms`, `gondwana-avalonia`, and `gondwana-blazor`)
- the `wasm-tools` workload
- `git-cliff`
- itch.io `butler`
- SkiaSharp native binaries
- SDL2 native binaries for `Gondwana.Input.SDL2`
- LibVLC for `Gondwana.Video`

A missing `wasm-tools` workload is a failure when the current directory contains a Blazor/WASM project; otherwise it is an optional warning. When the current project directly references `Gondwana.Video` or `Gondwana.Video.Widgets`, doctor explains app-local native deployment and asks you to run the application's smoke test. The CLI cannot validate a separate application's published native files. Outside a Video project, it probes system LibVLC and may report **Not checked**. Windows applications should reference `VideoLAN.LibVLC.Windows`; macOS uses a compatible `VideoLAN.LibVLC.Mac` runtime; Linux uses distribution LibVLC and codec plugins. See the [Video guide](https://github.com/Isthimius/Gondwana/blob/master/Gondwana.Video/README.md). Development setup does not install global VLC for this optional package.

Currently auto-fixable:

- **Gondwana CLI** missing → runs `dotnet tool install -g Gondwana.Cli`
- **Gondwana Templates** missing → runs `dotnet new install Gondwana.Templates`; when already installed, `--fix` runs `dotnet new update` so a newer local package is not downgraded
- **wasm-tools** missing for a Blazor/WASM project → runs `dotnet workload install wasm-tools`
- **git-cliff** on Windows → runs `winget install/upgrade --id orhun.git-cliff`
- **butler** missing → downloads the latest binary from the [itch.io broth CDN](https://itch.io/docs/butler/installing.html), trying `broth.itch.ovh` first and `broth.itch.zone` as fallback, and installs it to `%LOCALAPPDATA%\itch\butler` (Windows) or `~/.itch/butler` (Linux/macOS). Run `butler login` afterward to authenticate.

**Examples**

```sh
gondwana doctor
gondwana doctor --fix
```

---

## 📜 `gondwana check`

Validates an existing Gondwana project. At a generated game root it checks the Shared library and the platform hosts.

| Option | Short | Default | Description |
|---|---|---|---|
| `--project <path>` | `-p` | *(current directory)* | Game root, project directory or `.csproj`. |
| `--fix` | | `false` | Align older Gondwana packages to the project's explicitly declared stable `Gondwana` core version, then rerun the checks. |

The report includes:

- project name, locally declared target frameworks, and detected platform/host
- Gondwana package and project references
- package-version mismatches and mixed package/source references
- optional hosting-package status
- missing literal project, content, and resource references
- browser-specific package and configuration warnings
- asset bundles and loose `.gts` files found below the project directory
- dependencies and key collisions in the game's `Shared/assets/packs.json` startup order

Asset discovery excludes `bin`, `obj`, `.git`, `.vs`, `node_modules`, and directory links. Protected bundles found during discovery produce a warning and should be checked separately with `gondwana assets validate --password`. The generated startup loader requires unencrypted GAFs.

If the game has `Shared/AssetPacks.targets`, a missing `Shared/assets/packs.json` fails `check`. Older projects without either file retain their existing checks.

`check --fix` is deliberately conservative. It never downgrades a reference, chooses a release track, adds optional hosting, or rewrites source code. If the project has no unambiguous stable core version to use, run `gondwana upgrade --version <version>` or edit the project manually.

Failures return exit code `1`; warnings alone return `0`.

**Examples**

```sh
gondwana check
gondwana check -p ./src/MyGame
gondwana check --fix
```

---

## 📜 `gondwana upgrade`

Upgrades all referenced Gondwana packages as a coordinated family. It changes package references only; it does not run restore or build.

| Option | Short | Default | Description |
|---|---|---|---|
| `--project <path>` | `-p` | *(current directory)* | Game root, project directory or `.csproj`. |
| `--version <version>` | | *(latest common stable)* | Use an exact version, including a prerelease when explicitly requested. |
| `--dry-run` | | `false` | Print every proposed package/file change without writing files. |

Without `--version`, the command queries NuGet.org and chooses the newest stable version available for every referenced Gondwana package. It refuses an automatic downgrade or a change away from a prerelease track. Passing `--version` works offline; the next normal NuGet restore determines whether that version is available and compatible.

`check --fix` and `upgrade` preserve exact NuGet pins such as `[2.7.0]`. Plain versions stay plain. `add` uses an exact pin when the aligned references include one. Replace older floating versions such as `2.*` manually before editing packages with the CLI. See [Migrating to Gondwana 2.7.0](Migrating-to-Gondwana-2.7.0) for the framework and asset changes.

The command supports ordinary version attributes, `<Version>` children, simple shared version properties, `VersionOverride`, and straightforward central package management in the nearest `Directory.Packages.props`. A central edit can affect every project that consumes that entry, so its file path is shown in the preview.

For safety, ambiguous or nonliteral MSBuild arrangements are refused rather than guessed. These include explicit imports, conditional or duplicate Gondwana references, unresolved versions and non-singleton ranges, `Update`-only references, mixed source/package references, and shared properties also used by unrelated content.

**Examples**

```sh
gondwana upgrade --dry-run
gondwana upgrade --version 2.7.0 --dry-run
gondwana upgrade --version 2.7.0 -p ./src/MyGame
```

---

## 📜 `gondwana add`

### Add a platform host

Run the following commands from a generated game's root, choosing a platform the game does not already have.

```sh
gondwana add winforms --backbuffer gpu
gondwana add avalonia
gondwana add blazor
```

From outside the game, pass `-p <game-directory>` to select the directory containing `<name>.sln` and `Shared/<name>.Shared.csproj`. The CLI adds the host to that solution, references the existing Shared project and retains the game’s Gondwana version. It leaves your shared files and archive in place and refuses to overwrite an existing host. If the projects use different Gondwana versions, run `gondwana upgrade --dry-run` and align the versions before adding a host.

In a game using NuGet Central Package Management, a new host uses local `VersionOverride` pins so adding a platform leaves `Directory.Packages.props` unchanged. If the repository disables overrides or makes them conditional, the CLI stops before installing the host.

Desktop additions accept `-b` or `--backbuffer` with `bitmap` (default) or `gpu`. Blazor uses WebGL and requires the .NET 10 `wasm-tools` workload. Use `--skip-workload` to skip the workload check if you handle installation separately.

### Add a feature package

Choose the project that will use the package with `-p`. This adds the reference using that project’s aligned Gondwana version. Application setup stays in your code.

| Argument / Option | Short | Default | Description |
|---|---|---|---|
| `<feature>` | | | **Required.** `widgets`, `audio`, `midi`, `gamepad`, `video`, `video-widgets`, or `hosting`. |
| `--project <path>` | `-p` | *(current directory)* | Project directory, `.csproj` or generated game root with a single host. |

| Feature | Package selected on current `master` |
|---|---|
| `widgets` | `Gondwana.Widgets` |
| `audio` | `Gondwana.Audio.Browser` for Blazor; `Gondwana.Audio.NAudio` for Windows-targeted WinForms or other desktop projects; cross-platform Avalonia requires an explicitly chosen compatible backend |
| `midi` | `Gondwana.Audio.Midi` for Windows-targeted WinForms or other desktop projects; unavailable for Blazor and cross-platform desktop targets |
| `gamepad` | `Gondwana.Input.SDL2` (desktop; requires native SDL2) |
| `video` | `Gondwana.Video` (desktop; requires native LibVLC) |
| `video-widgets` | [`Gondwana.Video.Widgets`](https://github.com/Isthimius/Gondwana/blob/master/Gondwana.Video.Widgets/README.md) for interactive desktop video. Requires native LibVLC. |
| `hosting` | `Gondwana.WinForms.Hosting`, `Gondwana.Avalonia.Hosting`, or `Gondwana.Blazor.Hosting`, based on an unambiguous adapter |

The command makes no changes if the requested feature is already referenced. It also avoids making assumptions when it cannot safely determine which package or version to use.

When a matching version already exists in `Directory.Packages.props`, `add` keeps that entry intact. If the game uses exact pins and the central entry specifies only a minimum, `add` sets a project-level `VersionOverride`. If overrides are disabled, pin the central entry manually before retrying.

For a standard cross-platform Avalonia project targeting `net10.0`, `add audio` and `add midi` do not automatically add a desktop audio backend. Instead, the CLI explains that a compatible backend must be selected explicitly and leaves the project unchanged.

The CLI will not retarget an Avalonia project to Windows automatically. Windows-specific NAudio or MIDI packages are selected automatically only when all of the project's target frameworks are Windows targets.

**Examples**

```sh
gondwana add widgets -p Shared
gondwana add hosting -p Avalonia
gondwana add gamepad --project ./WinForms/MyGame.WinForms.csproj
```

---

## 📜 `gondwana packs`

Use `gondwana pack` to create a GAF. Use `gondwana packs` to manage copies
in a game. Run the commands from a generated game solution or select its
directory, solution file or project with `--project`. The `find` command
searches the supplied local directory.

```shell
gondwana packs find ../Packs
gondwana packs install ../Packs/siege.gaf
gondwana packs install ../Packs/siege.gaf --commit
gondwana packs list
gondwana packs validate
gondwana packs validate --json
gondwana packs update ../New/siege.gaf
gondwana packs remove siege.gaf
```

WinForms, Avalonia and Blazor templates generate the same startup list,
`Shared/assets/packs.json`. A new game named `MyGame` starts with one entry.

```json
{
  "packs": [
    { "fileName": "MyGame.gaf" }
  ]
}
```

The host loads exactly the listed GAFs in order. Paths are relative to
`Shared/assets/`. Use a bare filename such as `MyGame.gaf` or a path such as
`packs/siege.gaf`. List each GAF before those that use its assets.

Run `gondwana packs validate` after editing the startup list or a GAF. This
read-only check requires `packs.json` and uses exactly the listed archives,
including manual entries. An empty `packs` array is valid. The command checks
dependencies and duplicate keys without selecting a starting scene.
`--json` prints `isValid`, `loadOrder` and `diagnostics`. Errors return exit code
`1` and warnings alone return `0`. Use `gondwana assets validate <file> --pack`
to check whether a single archive can stand alone.

With the current templates and CLI, use `dotnet build -p:GondwanaValidatePacks=true`
to fail the build on startup validation errors. This check is off by default.
See [Asset Pipeline](Asset-Pipeline) for a two-archive example.

`install`, `update` and `remove` preview changes by default. Add `--commit` to
apply them. In the example above, installing `siege.gaf` does three things.

1. The CLI checks the proposed load order for duplicate keys and missing dependencies.
2. It copies the local, unencrypted GAF unchanged to `Shared/assets/packs/siege.gaf`.
3. It inserts `packs/siege.gaf` before `MyGame.gaf` in the list, or appends it if the
   game's GAF is absent. The source download and the game's archive stay untouched.

Only CLI-installed entries get a `sha256` value. The game and manually added
entries need only `fileName`. Use the same filename when updating a CLI install.
If you edit the installed copy, `packs list` flags it and the CLI blocks updates
and removals that would discard those edits. Both commands leave manual
entries and the game archive alone.

Commit the list and the listed archives together. Each build copies
`packs.json` as a loose file (Copy Always) and stages only the listed GAFs.
Restart the game to read a changed list.

---

## 📜 `gondwana info`

Run this command at the generated solution root to see Shared and each host. Run it in one project directory to inspect that project. The output includes the name, framework, host, Gondwana version, adapters, and discovered `.gaf`/`.assets` bundles.

*No arguments or options.*

---

## 📜 `gondwana assets`

| Subcommand | Description |
|---|---|
| `pack` | Pack a directory into an asset bundle. |
| `list` | List bundle entries with native asset type, stored name/path, and uncompressed byte count. |
| `inspect` | Show bundle path, entry count, bundle size, and the same entry table as `list`. |
| `validate` | Validate bundle integrity, keys, paths, and packed tilesheets. |
| `unpack` | Safely extract bundle entries to a directory. |
| `extract` | Alias for `assets unpack`. |
| `generate-keys` | Generate a C# constants class for bundle keys. |
| [`diagnostics`](#project-wide-and-targeted-content-diagnostics) | Check a project or a selected definition and its dependencies. |
| [`references`](#individual-asset-edits-and-reference-inspection) | Inspect local and external references. |
| [`import`](#individual-asset-edits-and-reference-inspection) | Preview or commit an import into an existing archive. |
| [`replace`](#individual-asset-edits-and-reference-inspection) | Preview or commit replacement of one typed entry. |
| [`move`](#reference-aware-moves) | Rename or move a file, archive or entry and update references. |
| [`delete`](#reference-aware-delete) | Check surviving references before deleting content. |

---


### Semantic packing

`gondwana assets pack` (also `gondwana pack`) automatically recognizes `.gts`, `.gani`, `.gscn`, `.gspr`, `.gsnd` and [`.gvid`](Native-Content-Serialization#video-definitions-gvid) as their corresponding definition asset types. It reads every member through the Core serializers and writes one canonical document per input file. It does not split members or change their logical identities.

Before writing, packing resolves image, audio and video resources and dependencies between native definition documents across the complete inventory. Explicit authoring sources select a physical document and logical member. When source metadata is absent, a unique matching logical member in the final inventory supplies it; ambiguous matches fail. Physical references are transformed through `DefinitionReferenceRelocator`. Audio and video URIs remain unchanged.

By default dependencies must be in the planned package. Use `--allow-external` only when deliberately retaining existing loose files or external GAF dependencies. Explicit external targets must exist, and referenced typed entries and logical members are checked. This option does not search for unspecified external dependencies or recursively package external documents. External GAFs use the supplied password. External paths are rebased relative to the final output where possible. Binary media are not decoded during preflight.

`--append` analyzes the final inventory, including existing entries. An incoming file replaces its entire matching typed entry, never appends members to an existing document. Omitted loose dependencies under the source root can resolve to matching existing typed entries. Retained documents are checked against replacements, so removing a referenced member fails. Unaffected entry contents are preserved; existing AES encryption is retained.

Packing validates before writing, builds a temporary sibling archive, and replaces the destination only after successful writing and validation. Failure or cancellation leaves an existing output intact. The output itself is excluded when inside the source directory. Without `--append`, a nonempty invocation replaces the package completely; an empty input leaves it unchanged. Input files are not modified. `assets unpack` performs the corresponding semantic export described below.

### Build and check a reusable asset pack

An asset pack is an ordinary GAF. Put the definitions and their media in a
directory. Include a `README.txt` there if you want to ship usage notes.
The default type map stores it as a regular `Misc` entry.

```sh
gondwana assets pack ./Fortifications ./Packs/siege.gaf
gondwana assets inspect ./Packs/siege.gaf
gondwana assets validate ./Packs/siege.gaf --pack --json
```

`--pack` checks whether the archive can stand on its own. For example, a
sprite named `tower` can use the tilesheet `stone` if the GAF supplies that
tilesheet and its image. Missing dependencies and duplicate resource keys
fail validation. Keys stay unchanged and require no prefix.

`--pack` also checks the navigation profile each placed sprite inherits from
its resolved GSPR template. A missing profile in the scene produces a
`pack.navigation` diagnostic. An explicit placement override, including `null`,
replaces the template default.

### `gondwana assets pack <source> <output>`

| Argument / Option | Short | Default | Description |
|---|---|---|---|
| `<source>` | | | **Required.** Source directory containing files to pack. |
| `<output>` | | | **Required.** Output bundle path, such as `game.assets` or `game.gaf`. |
| `--type <name>` | `-t` | `Misc` | Default type for files whose type cannot be inferred from the extension. |
| `--recurse` | `-r` | `true` | Recurse into subdirectories. |
| `--append` | `-a` | `false` | Retain existing entries; replace matching typed documents in full. Nonempty packing without this option replaces the output. |
| `--allow-external` | | `false` | Permit verified explicit loose/external-GAF dependencies outside the package. |
| `--type-map <file>` | `-m` | *(built-in defaults)* | Optional JSON type-map file. Resolution order: this option → CWD config → executable config → built-in defaults. |
| `--password <value>` | `-p` | *(none)* | Password-protect the bundle. Required with `--encrypt`. |
| `--encrypt` | `-e` | `false` | Encrypt the bundle with AES-256. Requires `--password`. |

**Examples**

```sh
gondwana assets pack ./Assets ./game.assets
gondwana assets pack ./Assets ./game.assets --append
gondwana assets pack ./Assets ./game.assets -m ./my-types.json
gondwana assets pack ./Assets ./game.assets --password secret
gondwana assets pack ./Assets ./game.assets --password secret --encrypt
```

---

### `gondwana assets list <file>`

Lists each entry's native asset type, stored name/path, and uncompressed byte count.

| Argument / Option | Short | Description |
|---|---|---|
| `<file>` | | **Required.** Asset bundle to list. |
| `--type <name>` | `-t` | Filter by any [asset type](#asset-type-map-json-format), including `VideoDefinition` for GVID documents or `Video` for media. |
| `--password <value>` | `-p` | Password required for a protected or encrypted bundle. |

**Examples**

```sh
gondwana assets list ./game.assets
gondwana assets list ./game.assets -t Image
gondwana assets list ./game.assets --password secret
```

---

### `gondwana assets inspect <file>`

Shows the absolute bundle path, total entry count, bundle file size, and the same entry table as `assets list`.

| Argument / Option | Short | Description |
|---|---|---|
| `<file>` | | **Required.** Asset bundle to inspect. |
| `--type <name>` | `-t` | Filter the displayed entries by asset type. Summary counts still describe the complete bundle. |
| `--password <value>` | `-p` | Password required for a protected or encrypted bundle. |

**Examples**

```sh
gondwana assets inspect ./game.assets
gondwana assets inspect ./game.assets -t Audio
```

`list` and `inspect` check archive structure and keys but skip the full integrity-data pass. Use `assets validate` for complete bundle validation.

---

### `gondwana assets validate <file>`

Checks ZIP integrity/decryption, native entry keys, duplicate keys, portable safe paths, and packed GTS definitions. Packed tilesheets use their containing bundle when resolving image references. Other binary assets are integrity-checked but are not decoded as media.

| Argument / Option | Short | Description |
|---|---|---|
| `<file>` | | **Required.** Asset bundle to validate. |
| `--password <value>` | `-p` | Password required for a protected or encrypted bundle. |
| `--pack` | | Check the GAF for missing dependencies and resource key collisions using its own contents. |
| `--credentials <file>` | | For `--pack`, a JSON map of absolute archive paths to passwords. Overrides `--password` for listed files. |
| `--json` | | Emit machine-readable results on stdout. |

With `--pack --json`, the report includes `isValid`, file paths in `loadOrder` and a list of `diagnostics`. Each diagnostic includes a code, source, message and warning flag. Warnings alone leave the pack valid.

`--type` is not supported because validation always checks the complete bundle. Invalid bundles return exit code `1`.

**Examples**

```sh
gondwana assets validate ./game.assets
gondwana assets validate ./game.assets --password secret
```

---


### Semantic unpack and selective export

`gondwana assets unpack game.gaf Extracted` exports native definition documents with references transformed for their new locations. `assets extract` is an alias for the same operation. Ordinary image, audio, and other leaf entries retain their original bytes. Every member of a native document stays in the file named by its physical entry, in the original order; logical names and keys do not become filenames.

```sh
# Export everything, converting included dependencies to relative loose paths
gondwana assets unpack game.gaf Extracted
# Export tilesheets; images remain referenced in game.gaf
gondwana assets unpack game.gaf ExportedSheets --type TilesheetDefinition
# Export one exact typed document, including all its logical members
gondwana assets extract game.gaf ExportedScene --type SceneDefinition --entry Scenes/level.gscn
# Permit replacement of existing output files
gondwana assets unpack game.gaf Extracted --overwrite --password secret
```

`--entry` matches an exact GAF entry name, case-insensitively; it does not match basenames. If the name occurs in several types, supply `--type`. No match is an error. A type filter without matches exports nothing.

When both a definition and its dependency are selected, the dependency becomes a loose reference relative to the exported document. For example, `Tilesheets/terrain.gts` can reference `../Images/terrain.png`. Dependencies not selected remain packed in the original archive, with its path rebased relative to the new document. This includes GTS images whose source archive was previously implicit. References to external loose files or other GAFs retain their original targets and are rebased. Audio and video URIs remain unchanged. Audio format hints survive export, even for extensionless files.

The archive is validated and the selected documents' immediate dependency targets and logical members are checked before writing. External archives use the supplied password. Export does not download URIs or recursively export/audit external dependency graphs. At runtime, register required tilesheets, animations and sprite templates before loading the scenes that use them. See [[Native Content Serialization]].

All destinations are checked before staging. Unsafe paths, symlink/junction ancestry, case-insensitive destination collisions, file/directory conflicts, and attempts to overwrite the source GAF are rejected. Existing output requires `--overwrite`. Prepared files are staged, and replaced files are backed up during the multi-file commit. On an ordinary failure or cancellation, completed writes are rolled back and transaction files are cleaned up. If rollback fails, the error identifies retained recovery files.

Multi-file export is **not globally atomic**: a crash, power loss, disk failure, or concurrent filesystem modification can interrupt commit or recovery. Do not modify the output tree concurrently. Archive contents are buffered during preflight, and binary media are not decoded. A complete self-contained export works without the original GAF; a partial export must retain any archives/resources still referenced. Export is a copy operation and never rewrites the source GAF or project-wide inbound references.

### `gondwana assets unpack <file> <output>`

Safely extracts a bundle. `gondwana assets extract` is an exact alias.

| Argument / Option | Short | Default | Description |
|---|---|---|---|
| `<file>` | | | **Required.** Asset bundle to unpack. |
| `<output>` | | | **Required.** Destination directory; it is created when needed. |
| `--type <name>` | `-t` | *(all)* | Extract only the specified asset type. |
| `--entry <name>` | | *(all matching entries)* | Export one exact entry; use `--type` to disambiguate identical names. |
| `--overwrite` | | `false` | Replace existing destination files. |
| `--password <value>` | `-p` | *(none)* | Password required for a protected or encrypted bundle. |

Extraction preflights every path and refuses traversal, symbolic links/junctions, ambiguous destination names, and existing files unless `--overwrite` is supplied. A failed preflight writes no files; an I/O failure during extraction can leave entries already written.

**Examples**

```sh
gondwana assets unpack ./game.assets ./Extracted
gondwana assets unpack ./game.assets ./Extracted --overwrite -t Audio
gondwana assets extract ./game.assets ./Extracted --password secret
```

---

### `gondwana assets generate-keys <file>`

Generates a C# `public static class` containing one `public const string` per asset key, suitable for compile-time use.

| Argument / Option | Short | Default | Description |
|---|---|---|---|
| `<file>` | | | **Required.** Asset bundle whose keys will be read. |
| `--output <file>` | `-o` | *(stdout)* | Destination `.cs` file. The directory is created automatically. |
| `--namespace <ns>` | `-n` | *(none)* | Namespace for the generated class. |
| `--class <name>` | `-c` | `AssetKeys` | Generated class name. |
| `--password <value>` | `-p` | *(none)* | Password required for a protected or encrypted bundle. |
| `--include-loader` | `-l` | `false` | Add a `Load(string? password = null)` method that creates an `AssetsFile`. |

**Examples**

```sh
gondwana assets generate-keys ./game.assets
gondwana assets generate-keys ./game.assets -o ./Generated/AssetKeys.cs -n MyGame -c AssetKeys
gondwana assets generate-keys ./game.assets --include-loader -o ./Generated/AssetKeys.cs -n MyGame
```

---

## Project-wide and targeted content diagnostics

```sh
gondwana assets diagnostics --scope ./Assets
gondwana assets diagnostics --scope ./Assets --json
gondwana assets diagnostics --scope ./game.gaf --credentials ./credentials.json
gondwana assets diagnostics --scope ./Assets --target ./Assets/cycles.gani
gondwana assets diagnostics --scope ./Assets --target ./Assets/game.gaf --entry cycles.gani --type AnimationDefinition
```

Inspect a recursive directory or single GAF/ZIP archive, including loose and
packed native documents, archive integrity, logical and physical dependencies,
tilesheet image geometry, frame coordinates, scene/layer selections and
animation links. The scope determines the inventoried definitions; explicit
dependencies may resolve outside it. Build directories are ignored. External
URIs are listed but not fetched. This is a read-only authoring check, not a
runtime or full media decoding test.

Use optional `--target` to check one native definition or archive inside the scope
and its reachable dependencies, rather than all unrelated definitions. Packed
entries require both `--entry` and `--type`; loose types are inferred. The full
scope is still inventoried for logical lookup, so inventory failures remain visible.

Use `--json` for machine-readable output and `--credentials` for a JSON
map of absolute archive paths to passwords. Exit code 0 indicates success;
1 indicates errors or an incomplete scan.

---

## Individual asset edits and reference inspection

```sh
gondwana assets import terrain.gts game.gaf --dependencies --commit
gondwana assets replace new.png game.gaf --type Image --entry terrain.png --commit
gondwana assets references --scope ./Assets
gondwana assets references --scope ./Assets --target ./Assets/terrain.png
```

Import and replace preview by default; use `--commit` to write to an existing
archive. Import accepts optional `--type`, `--entry` and `--dependencies`;
replacement requires exact type and entry selectors. Native replacement
requires `--raw` and does not rewrite or validate definition references.
Both accept `--password` for protected archives. Reference inspection accepts
`--credentials <json-file>` (absolute archive paths mapped to passwords);
packed targets also require `--entry` and `--type`. Incomplete scans return 1.

---

## 📜 `gondwana import`

| Subcommand | Description |
|---|---|
| `formats` | List provider IDs and supported extensions. |
| `analyze <source> -o <directory>` | Preview dependencies, outputs, logical keys and diagnostics without writing. |
| `convert <source> -o <directory>` | Revalidate and convert using the shared transactional importer. |

Both analyze and convert support `--output` (`-o`, required), `--format <id>`
(optional; automatic detection otherwise), and `--overwrite` (allow replacement of
generated outputs, never source dependencies). Errors return 1; warnings alone
do not block conversion.

```sh
gondwana import formats
gondwana import analyze ./Tiled/world.tmx -o ./Assets
gondwana import convert ./Tiled/world.tmx -o ./Assets
```

See [External Asset Importing](External-Asset-Importing) for supported formats
and limitations.

---

## Native definition inspection

```sh
gondwana animation info cycles.gani
gondwana scene validate worlds.gscn
gondwana sprite info actors.gspr
gondwana audio validate sounds.gsnd
gondwana animation validate game.gaf --entry cycles.gani --password secret
```

The `animation`, `scene`, `sprite` and `audio` commands support `info` and `validate`, checking all logical
members and direct references without materializing runtime objects. The
optional `--entry` selects an exact typed archive entry, `--password` unlocks
the input archive, and `--credentials` supplies a JSON map of absolute
dependency archive paths to passwords. By default, reads are confined to the
input directory and descendants; `--root` authorizes a wider containing
directory. Loose references require explicit sources; packed implicit
references are resolved only within the input archive. Remote URIs are not
fetched. These are structural and direct-reference checks, not recursive
dependency, media playback, frame bounds or runtime validation. Failures
return 1 and leave files unchanged.

`gondwana scene validate` checks inherited navigation profile names against
the scene after resolving the sprite templates. `gondwana sprite validate`
checks the template independently, so its profile name need only exist when
a scene uses it.

GVID participates in asset packing. The CLI has no top-level `video info` or `video validate` command. Use the [Video editor](Gondwana-Studio#video-editor) or `Engine.Instance.Serializers.Video.ValidateDocument(document)` for GVID metadata.

---

## 📜 `gondwana tilesheet`

| Subcommand | Description |
|---|---|
| `info` | Show image, region, frame, collision, overhang, mask, and alpha metadata from a `.gts` file. |
| `validate` | Validate a loose `.gts` definition and its referenced image/layout metadata. |

### `gondwana tilesheet info <file.gts>`

Prints tilesheet name and image source, image dimensions, region count, mask and premultiplied-alpha settings, and—for each region—its area, tile size, frame grid, explicit frame metadata count, collision type/insets, and overhang.

### `gondwana tilesheet validate <file.gts>`

Checks serialization, image references, layout and region bounds, tile dimensions, padding/margins, overhang, collision rectangles and types, duplicate regions/frame coordinates, and frame metadata outside the grid. Negative collision insets are valid expansion, and zero-sized collision geometry is permitted.

Both commands use the engine's GTS serializer and shared layout validator. Loose image or bundle paths must remain inside the `.gts` directory; absolute paths, parent traversal, and links are rejected. A loose definition containing only `Image.AssetEntryName` needs bundle context and should be validated through `gondwana assets validate` instead.

Failures return exit code `1`.

**Examples**

```sh
gondwana tilesheet info ./Assets/forest.gts
gondwana tilesheet validate ./Assets/forest.gts
```

---

## 📜 `gondwana pack`

Top-level shorthand for [`gondwana assets pack`](#gondwana-assets-pack-source-output). It accepts the same arguments and options.

**Examples**

```sh
gondwana pack ./Assets ./game.assets
gondwana pack ./Assets ./game.assets --append
gondwana pack ./Assets ./game.assets --password secret --encrypt
```

---

## 📜 `gondwana new`

Each command creates `<name>.sln`, `Shared/<name>.Shared.csproj`, `Shared/assets/<name>.gaf`, `Shared/assets/packs.json` and one host project per selected platform. To extend an existing generated game, use [add a platform host](#add-a-platform-host).

| Subcommand | Description |
|---|---|
| `winforms` | Create a WinForms Gondwana project. |
| `avalonia` | Create an Avalonia Gondwana project for Windows, macOS, and Linux. |
| `blazor` | Create a Blazor WebAssembly project using Gondwana's GPU-backed WebGL renderer. |
| `all` | Create WinForms, Avalonia and Blazor hosts. |
| `winforms,blazor` (example) | List the platforms in any order, using each name once with no spaces around commas. |

### Create multiple hosts at once

Choose one command. All hosts share the same game code and asset archive.

```sh
gondwana new all MyGame --backbuffer gpu
gondwana new winforms,blazor MyGame --backbuffer gpu
gondwana new avalonia,winforms MyGame -o ./projects/MyGame
```

| Option | Applies to |
|---|---|
| `-o`, `--output <dir>` | The entire solution. Defaults to `./<name>`. |
| `-b`, `--backbuffer <type>` | All selected desktop hosts. Choose `bitmap` (default) or `gpu`. Blazor uses WebGL. |
| `--skip-workload` | Selections that include Blazor. Skips the `wasm-tools` check and installation. The .NET 10 SDK is still required. |

With both desktop hosts, run `gondwana run -p WinForms` or `gondwana run -p Avalonia` from the game directory. Use `gondwana run blazor` for the browser.

### `gondwana new winforms <name>`

| Argument / Option | Short | Default | Description |
|---|---|---|---|
| `<name>` | | | **Required.** New project name. |
| `--output <dir>` | `-o` | `./<name>` | Output directory. |
| `--backbuffer <type>` | `-b` | `bitmap` | `bitmap` for the CPU/Skia path or `gpu` for OpenGL acceleration. |

**Examples**

```sh
gondwana new winforms MyGame
gondwana new winforms MyGame -o ./projects/MyGame
gondwana new winforms MyGame --backbuffer gpu
```

---

### `gondwana new avalonia <name>`

| Argument / Option | Short | Default | Description |
|---|---|---|---|
| `<name>` | | | **Required.** New project name. |
| `--output <dir>` | `-o` | `./<name>` | Output directory. |
| `--backbuffer <type>` | `-b` | `bitmap` | `bitmap` for the CPU/Skia path or `gpu` for OpenGL acceleration. |

**Examples**

```sh
gondwana new avalonia MyGame
gondwana new avalonia MyGame -o ./projects/MyGame
gondwana new avalonia MyGame --backbuffer gpu
```

---

### `gondwana new blazor <name>`

Scaffolds a `net10.0-browser` Blazor WebAssembly project using Gondwana's GPU-backed WebGL renderer. The CLI does not expose the retained CPU bitmap renderer as a normal project option.

| Argument / Option | Short | Default | Description |
|---|---|---|---|
| `<name>` | | | **Required.** New project name. |
| `--output <dir>` | `-o` | `./<name>` | Output directory. |
| `--skip-workload` | | `false` | Skip checking/installing `wasm-tools` (still requires .NET SDK 10). |

When `gondwana new` includes Blazor or you run `gondwana add blazor`, the CLI requires a stable SDK 10.0.100 or later in the 10.0 line and checks for a compatible .NET 10 `wasm-tools` workload. SDK/workload detection and installation run in the output project's `global.json` scope, including when `-o` points to a different directory. If the workload is missing or incompatible, an interactive prompt offers to install it. Declining generates the project with a readiness warning. In non-interactive shells, preinstall the workload or pass `--skip-workload`. For direct `dotnet new gondwana-blazor` use, install the workload yourself.

The `Blazor/` directory includes `Program.cs`, `App.razor`, `Pages/Index.razor`, `GameRenderSurface.razor` wrapping `BlazorGpuRenderSurfaceComponent`, a `BlazorGpuGameHost` subclass, `wwwroot/index.html`, and references to `Gondwana.Blazor`, `Gondwana.Blazor.Hosting`, and `Gondwana.Audio.Browser`.

**Examples**

```sh
gondwana new blazor MyGame
gondwana new blazor MyGame -o ./projects/MyGame
gondwana new blazor MyGame --skip-workload
cd MyGame
gondwana run blazor
```

---

## 📜 `gondwana run`

### `gondwana run` (desktop default)

Runs the desktop target of a project.

| Option | Short | Default | Description |
|---|---|---|---|
| `--project <path>` | `-p` | *(current directory)* | Game root, host directory or host `.csproj`. |
| `--configuration <name>` | `-c` | `Debug` | Build configuration. |
| `--framework <tfm>` | `-f` | *(auto)* | Desktop target framework; required when the project has multiple desktop targets. |

**Examples**

```sh
gondwana run
gondwana run -p ./src/MyGame
gondwana run -c Release
gondwana run -f net10.0
```

---

### `gondwana run blazor`

Builds and runs the Blazor WebAssembly/WebGL project, then opens its development-server URL in the browser.

| Option | Short | Default | Description |
|---|---|---|---|
| `--project <path>` | `-p` | *(current directory)* | Game root, host directory or host `.csproj`. |
| `--configuration <name>` | `-c` | `Debug` | Build configuration. |
| `--framework <tfm>` | `-f` | *(auto)* | Browser target framework; auto-detected when only one browser target exists. |
| `--skip-workload` | | `false` | Skip checking/installing the `wasm-tools` workload. |

**Examples**

```sh
gondwana run blazor
gondwana run blazor -p ./src/MyGame
gondwana run blazor -f net10.0-browser --skip-workload
```

---

## 📜 `gondwana publish`

| Subcommand | Description |
|---|---|
| *(default)* | Publish the desktop target. |
| `blazor` | Publish a Blazor WebAssembly/WebGL project for browser deployment. |
| `itch` | Package published browser output as an itch.io-ready zip. |

### `gondwana publish` (desktop default)

| Option | Short | Default | Description |
|---|---|---|---|
| `--project <path>` | `-p` | *(current directory)* | Game root, host directory or host `.csproj`. |
| `--configuration <name>` | `-c` | `Release` | Build configuration. |
| `--framework <tfm>` | `-f` | *(auto)* | Desktop target framework; required when more than one non-browser target exists. |
| `--runtime <rid>` | `-r` | *(none)* | Runtime identifier such as `win-x64`, `linux-x64`, or `osx-arm64`. |
| `--output <path>` | `-o` | *(dotnet default)* | Publish output directory. |
| `--self-contained` | | `false` | Include the .NET runtime. |
| `--publish-single-file` | | `false` | Produce a single-file executable. |

**Examples**

```sh
gondwana publish
gondwana publish -p ./src/MyGame
gondwana publish -r win-x64 --self-contained
gondwana publish -r win-x64 --self-contained --publish-single-file
```

On success, the output directory is printed as a plain line when it can be located.

---

### `gondwana publish blazor`

Checks/installs `wasm-tools`, publishes the selected browser target, optionally rewrites the published `<base href>`, and prints the resulting `publish/wwwroot` path.

| Option | Short | Default | Description |
|---|---|---|---|
| `--project <path>` | `-p` | *(current directory)* | Game root, host directory or host `.csproj`. |
| `--configuration <name>` | `-c` | `Release` | Build configuration. |
| `--framework <tfm>` | `-f` | *(auto)* | Browser target framework; auto-detected when only one browser target exists. |
| `--base-href <path>` | | *(unchanged)* | Override `<base href>` for subdirectory/static hosting, such as `/games/mygame/` or `./`. |
| `--skip-workload` | | `false` | Skip checking/installing `wasm-tools`. |

**Examples**

```sh
gondwana publish blazor
gondwana publish blazor -p ./src/MyGame
gondwana publish blazor --base-href /games/mygame/
gondwana publish blazor -f net10.0-browser --skip-workload
```

The output is under the browser project, typically `Blazor/bin/Release/net10.0-browser/publish/wwwroot/` from a generated solution root. A runtime-specific publish can add a runtime directory.

---

### `gondwana publish itch`

Publishes the browser target unless `--skip-build` is used, then creates a zip whose root contains `index.html`.

| Option | Short | Default | Description |
|---|---|---|---|
| `--project <path>` | `-p` | *(current directory)* | Game root, host directory or host `.csproj`. |
| `--configuration <name>` | `-c` | `Release` | Build configuration. |
| `--framework <tfm>` | `-f` | *(auto)* | Browser target framework. |
| `--output <path>` | `-o` | `<publish-parent>/<ProjectName>-itch.zip` | Output zip path. |
| `--base-href <path>` | | *(unchanged)* | Override the packaged `<base href>`, commonly `./` for portable static hosting. |
| `--skip-build` | | `false` | Package existing published output without running `dotnet publish`. |
| `--skip-workload` | | `false` | Skip checking/installing `wasm-tools` during publish. |

**Examples**

```sh
gondwana publish itch
gondwana publish itch -p ./src/MyGame
gondwana publish itch --base-href ./
gondwana publish itch --skip-build -o ./artifacts/MyGame-itch.zip
```

---

## 📜 `gondwana deploy`

| Subcommand | Description |
|---|---|
| *(default)* | Deploy a Blazor WebAssembly/WebGL build to a local or remote static web root. |
| `blazor` | Explicit form of the default browser deployment command. |
| `itch` | Publish/package and upload a browser build to itch.io with `butler`. |

### `gondwana deploy` / `gondwana deploy blazor` (default)

| Option | Short | Default | Description |
|---|---|---|---|
| `--project <path>` | `-p` | *(current directory)* | Game root, host directory or host `.csproj`. |
| `--configuration <name>` | `-c` | `Release` | Build configuration. |
| `--framework <tfm>` | `-f` | *(auto)* | Browser target framework. |
| `--base-href <path>` | | *(unchanged)* | Override the deployed `<base href>` for the public URL path. |
| `--web-root <path>` | | *(none)* | Local destination for the published `wwwroot` contents. |
| `--remote-host <user@host>` | | *(none)* | SSH target, used with `--remote-path`. |
| `--remote-path <path>` | | *(none)* | Remote destination, used with `--remote-host`. |
| `--skip-build` | | `false` | Deploy existing published output without publishing first. |
| `--skip-workload` | | `false` | Skip checking/installing `wasm-tools` during publish. |
| `--no-mirror` | | `false` | Copy/update without deleting stale destination files. |

Specify either `--web-root` or `--remote-host` plus `--remote-path`, not both. Local deployment mirrors the destination by default; remote deployment uses `rsync -avz --delete`. `--no-mirror` suppresses stale-file deletion.

**Examples**

```sh
gondwana deploy --web-root ./dist/MyGame
gondwana deploy -p ./src/MyGame --web-root ./dist/MyGame --base-href /games/mygame/
gondwana deploy blazor --remote-host deploy@example.com --remote-path /var/www/html/mygame
gondwana deploy --skip-build --web-root ./dist/MyGame --no-mirror
```

The default single-threaded Gondwana browser/WebGL path does **not** require COOP/COEP isolation headers. Those headers are needed only if the application explicitly enables .NET WASM multithreading. Production hosting should use HTTPS.

---

### `gondwana deploy itch`

Publishes/packages the selected browser target unless `--skip-build` is used, then uploads it through `butler`.

| Option | Short | Default | Description |
|---|---|---|---|
| `--project <path>` | `-p` | *(current directory)* | Game root, host directory or host `.csproj`. |
| `--itch-game <user/game>` | | *(required)* | Existing itch.io game slug. |
| `--itch-channel <name>` | | `html5` | itch.io channel name. |
| `--configuration <name>` | `-c` | `Release` | Build configuration. |
| `--framework <tfm>` | `-f` | *(auto)* | Browser target framework. |
| `--base-href <path>` | | *(unchanged)* | Override the packaged `<base href>`; no itch-specific value is assumed. |
| `--skip-build` | | `false` | Upload existing published output without publishing first. |
| `--skip-workload` | | `false` | Skip checking/installing `wasm-tools` during publish. |

Prerequisites: Butler installed (on `PATH` or in its standard itch.io installation location) and an existing itch.io game. Butler handles authentication: run `butler login` once for local use, or let Butler prompt if a push needs login. `gondwana deploy itch` does not invoke login separately. For CI/CD, provide `BUTLER_API_KEY` through a protected secret; do not print or commit the key. See [Butler authentication](https://itch.io/docs/butler/login.html).

If an upload fails, inspect Butler's output. For authentication failures, run `butler login` locally or verify the CI secret.

**Examples**

```sh
gondwana deploy itch --itch-game user/mygame
gondwana deploy itch -p ./src/MyGame --itch-game user/mygame
gondwana deploy itch --itch-game user/mygame --itch-channel html5-beta --base-href ./
gondwana deploy itch --skip-build --itch-game user/mygame
```

On success, the game URL is printed as a plain line.

---

## 📜 `gondwana serve`

Serves an existing published browser build locally. It never publishes automatically; use `gondwana publish blazor` first.

| Option | Short | Default | Description |
|---|---|---|---|
| `--project <path>` | `-p` | *(current directory)* | Project used to locate its published `wwwroot`. |
| `--port <number>` | | `5000` | Localhost port. |
| `--no-open` | | `false` | Do not open the browser automatically. |
| `--configuration <name>` | `-c` | `Release` | Published build configuration to locate. |
| `--framework <tfm>` | `-f` | *(auto)* | Browser framework; useful for a multi-target project. |
| `--root <path>` | | *(auto)* | Serve a custom published `wwwroot` containing `index.html`. |

The built-in .NET HTTP server listens on localhost, supports `GET` and `HEAD`, serves WASM with the correct MIME type, and sends these isolation headers:

```text
Cross-Origin-Opener-Policy:   same-origin
Cross-Origin-Embedder-Policy: require-corp
```

It supports local absolute base-href subpaths and requires no Node or Python installation. It serves uncompressed files and does not provide production compression negotiation, SPA fallback, HTTPS, or remote hosting. Files are indexed at startup; restart `serve` after publishing files with new names.

**Examples**

```sh
gondwana publish blazor
gondwana serve
gondwana serve --project ./src/MyGame --port 5001 --no-open
gondwana serve -c Release -f net10.0-browser
gondwana serve --root ./artifacts/publish/wwwroot --no-open
```

Use `gondwana run blazor` for the development server instead.

---

## 📜 `gondwana templates`

| Subcommand | Description |
|---|---|
| `install` | Install `Gondwana.Templates`, or check for updates when already installed. |
| `update` | Check installed Gondwana templates for updates without downgrading newer local versions. |
| `list` | List installed Gondwana templates. |

### `gondwana templates install`

| Option | Description |
|---|---|
| *(none)* | Install the latest stable templates if missing; otherwise run `dotnet new update` to check for updates without downgrading newer local packages. |
| `--prerelease` | Query nuget.org for the newest available template package version, including prereleases, and install it even if an earlier version is present. A newer stable version still takes precedence. |
| `--version <VERSION>` | Install the exact template version (stable or prerelease), replacing the installed version if needed. |

**Examples**

```powershell
gondwana templates install
gondwana templates install --prerelease
gondwana templates install --version <VERSION>
```

Replace `<VERSION>` with the specific published template package version you
want to install (for example, `2.6.2-beta.1`). The example number is illustrative,
not a statement about the latest or recommended release.

The two switches are mutually exclusive. Explicit selection uses
`dotnet new install Gondwana.Templates::<VERSION> --force`.
The `::` separator remains valid with the .NET 10 SDK; `@` is also supported.
The CLI resolves `--prerelease` through NuGet rather than depending on
`dotnet new install --prerelease`. Earlier SDK 8 compatibility is historical; the current CLI targets .NET 10.
For an exact prerelease version, `--version` is the reproducible choice.
The separate `gondwana templates update` command retains its current
stable-only update behavior.

### `gondwana templates update`

Runs `dotnet new update`. *No arguments or options.*

### `gondwana templates list`

Shows the locally installed `Gondwana.Templates` package version (including any prerelease suffix), then runs `dotnet new list gondwana` to display the installed templates. If the version cannot be determined, the command reports it as unavailable while still listing templates. *No arguments or options.*

---

## Asset type-map JSON format

The `--type-map` option is optional. When omitted, `assets pack` and the top-level `pack` alias resolve their type configuration in this order:

1. The path passed to `--type-map <file>`
2. `gondwana-asset-types.json` in the current working directory
3. `gondwana-asset-types.json` beside the `gondwana` executable
4. Built-in defaults

The selected configuration overlays built-in defaults: omitted extensions retain their mappings. Explicit non-native overrides are supported; `--type` applies only to unknown extensions. Native extensions are reserved for `TilesheetDefinition` (`gts`), `AnimationDefinition` (`gani`), `SceneDefinition` (`gscn`), `SpriteDefinition` (`gspr`), `AudioDefinition` (`gsnd`) and `VideoDefinition` (`gvid`). Unknown enum names, malformed values, duplicate extensions/type keys, and conflicting native mappings fail clearly.

Example `gondwana-asset-types.json`:

```json
{
  "Image":  ["png", "jpg", "jpeg", "bmp", "gif", "webp", "tiff", "ico"],
  "Audio":  ["wav", "mp3", "ogg", "flac", "aac", "wma", "mid", "midi"],
  "Video":  ["mp4", "avi", "mkv", "mov", "wmv", "webm", "m4v"],
  "Font":   ["ttf", "otf", "woff", "woff2"],
  "Svg":    ["svg"]
}
```

Valid type names match the `AssetTypes` enum: `Image`, `Audio`, `Video`, `Font`, `Svg`, `Misc`, `TilesheetDefinition`, `AnimationDefinition`, `SceneDefinition`, `SpriteDefinition`, `AudioDefinition` and `VideoDefinition`.

---

## Where to read next

- [Gondwana.CLI README](https://github.com/Isthimius/Gondwana/tree/master/Tooling/Gondwana.Cli)

## Reference-aware moves

Preview a loose rename: `gondwana assets move Content/terrain.gts Content/world.gts --scope Content`. Move a packed entry: `gondwana assets move Content/a.gaf Content/b.gaf --type TilesheetDefinition --source-entry terrain.gts --destination-entry Tiles/terrain.gts --scope Content --commit`. Move a whole archive: `gondwana assets move Content/a.gaf Content/moved/a.gaf --archive --scope Content --commit`. Omit `--commit` to preview. Use `--credentials passwords.json` for a per-archive absolute-path/password map.

See [Assets Files — reference-aware moves](https://github.com/Isthimius/Gondwana/wiki/Assets-Files#reference-aware-rename-and-move) for all storage transitions, scope boundaries, encryption, rollback and interrupted-commit recovery. Outside-scope references and arbitrary C# are not rewritten. Existing pack/unpack semantics are unchanged.

## Reference-aware delete

```console
gondwana assets delete Content/unused.png --scope Content
gondwana assets delete Content/unused.png --scope Content --commit
gondwana assets delete Content/game.gaf --source-entry Images/art.png --type Image --scope Content --commit --force
gondwana assets delete Content/game.zip --archive --scope Content --commit --credentials passwords.json
```

Preview is the default. Safe deletion refuses known surviving references; `--force --commit` deliberately leaves them dangling without cascading deletion. Force cannot bypass incomplete scans or invalid content. Exit codes: 0 success, 2 blocked, 1 error.

See [Assets Files — reference-aware deletion](https://github.com/Isthimius/Gondwana/wiki/Assets-Files#reference-aware-deletion) for scope, credentials, batching, force semantics, and recovery guarantees.

## Asset command safety options

These options authorize different operations; none is a universal validation bypass:

| Option | Commands | Meaning |
| --- | --- | --- |
| `--commit` | move, delete | Execute a plan; without it these commands only preview |
| `--force` | delete | Permit the listed surviving references to become dangling; still requires `--commit` to write |
| `--overwrite` | unpack/extract | Replace existing loose output files with rollback protection |
| `--append` | pack | Retain existing entries, replacing entire incoming typed entries after dependency validation |
| `--allow-external` | pack | Permit validated external dependencies; does not permit missing/ambiguous targets |
| `--archive` | move, delete | Select a whole GAF/ZIP rather than a typed entry |

Pack and unpack write on invocation; they do not use move/delete's preview/commit switches. Move rejects existing destinations rather than accepting an overwrite switch. Packed entry identity includes its type and full entry name; `.gaf` and `.zip` packages follow the same archive rules. Logical member names never substitute for physical entry selectors.

Move/delete use per-archive `--credentials` maps. Pack/unpack use `--password`; it is also used for external archives they inspect. Move returns 0 on success and 1 on failure. Delete additionally returns 2 when surviving references block a safe preview/commit. Force does not bypass incomplete discovery, invalid paths, missing credentials, or stale plans.

See [Reference Relocation](https://github.com/Isthimius/Gondwana/wiki/Reference-Relocation#shared-tooling-and-safety) for scope, manual crash recovery, open-document restrictions, and deliberate limitations.

## Runtime versus authoring validation

CLI definition validation, import, packaging, and relocation remain authoring-oriented:
combined validation includes optional source metadata and contextual dependency diagnostics.
The Core `ValidateRuntime` APIs and runtime convenience loaders intentionally ignore optional
GANI/GSCN/GSPR source semantics; they do not weaken CLI validation or automatically register
physical authoring dependencies. GTS images and GSND media remain required runtime inputs.
See [serialization boundaries](Native-Content-Serialization#definition-serialization-boundaries).

Scene info reports the number of sprite placements. Packing a scene includes referenced GSPR members and their art and animation dependencies. Inline frames and placement overrides may add direct GTS or GANI dependencies.
