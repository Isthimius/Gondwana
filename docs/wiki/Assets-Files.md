Gondwana asset files provide a simple way to bundle game resources into a single container instead of distributing every image, sound, definition, and other resource as a separate loose file.

## Physical content and operations

A loose file is one physical resource. A GAF/ZIP is a typed container whose entry identity combines `AssetTypes` and the entry name. A native definition entry or loose definition file is a document containing one or more logical members: GTS `Name`, GSCN `ID`, or GANI/GSPR/GSND/GVID `Key`. Renaming a file or entry does not rename those members. A selector such as `AnimationKey` chooses a member, not a filename.

| Operation | Source retained? | Reference behavior | Persistence |
| --- | --- | --- | --- |
| Add / Import → Add | Yes | Rebase imported documents and optionally copy dependencies | Unsaved editor changes until Save |
| Add / Import or Replace → Move | No, after successful commit | Update in-scope references and rebase moved documents | Reviewed disk transaction |
| Pack | Yes | Relocate included dependencies into typed entries | Writes the output GAF |
| Unpack / Export | Yes | Rebase copies; omitted dependencies remain packed | Writes loose copies |
| Save As / Copy | Yes | Rebase copied content's outbound references only | Writes a new archive |
| Rename / Move | No, after successful commit | Update discovered inbound references and rebase outbound references | Reviewed disk transaction |
| Delete | No, after successful commit | Block surviving inbound references unless explicitly forced | Reviewed disk transaction |
| Replace → Add | Yes | Copies bytes to the selected typed entry without dependency repair | Unsaved editor changes until Save |

**Replace → Add** copies raw bytes. Check member identities and dependencies before using it on native documents. The [archive editor workflow](#semantic-gaf-add--import) explains how to preview replacements and choose whether to keep loose files.

This page owns the workflow overview. [Reference Relocation](Reference-Relocation) owns physical reference semantics, safety guarantees, and deferred capabilities. [CLI Cheatsheet](Gondwana-CLI-Cheatsheet) documents command syntax; [Studio](Gondwana-Studio) and [Studio & Desktop Tools](Studio-and-Desktop-Tools) describe authoring. Individual format pages own serialization and runtime loading details.

## Multi-definition documents

A typed GTS, GANI, GSCN, GSND, GSPR or GVID entry stores one definition **document**. Its `Definitions` array may contain multiple logical members. GANI also supports a `StateMachines` array, including documents with machines and no local cycles. Existing singleton entries remain readable. `AssetsFile` storage, adding, and extraction semantics are unchanged; those low-level operations do not relocate references. The CLI semantic packing workflow described below performs reference transformation before adding entries.


An `AssetsFile` is intentionally not a complicated virtual filesystem or content database.

At its core, it is a collection of **typed, named binary assets**:

```text
AssetsFile
    |
    +-- Image / player.png
    +-- Image / terrain/grass.png
    +-- Audio / music/title.mp3
    +-- Svg / ui/logo.svg
    +-- TilesheetDefinition / terrain.gts
```

The engine can then retrieve those resources as streams and hand them to the subsystem that understands their actual format.

---

## Why asset files exist

A game can work perfectly well with loose files:

```text
assets/
    images/
    audio/
    maps/
    ...
```

During development, that is often convenient.

For distribution, however, it can be useful to package those resources together:

```text
game.gaf
```

An asset file gives Gondwana:

- a single container for many resources
- consistent type-based lookup
- optional password protection and encryption
- stream-based access to packaged data
- a portable resource source that engine subsystems can consume

Asset files are therefore primarily a **packaging and resource-loading mechanism**.

They do not change what an image, sound, SVG, or tilesheet definition actually is.

---

## Asset identity

Every entry in an `AssetsFile` has two important pieces of identity:

```text
AssetType + AssetName
```

For example:

```text
Image / player.png
Audio / explosion.wav
Svg / ui/logo.svg
```

The asset type tells Gondwana what general category the resource belongs to.

The name identifies the resource within that category.

This means that these are distinct assets:

```text
Image / logo.png
Audio / logo.png
```

even though they share the same name.

Asset-name comparisons are case-insensitive.

---

## Asset types

The current `AssetTypes` categories are:

| Type | Purpose |
|---|---|
| `Image` | Raster image resources |
| `Audio` | Audio resources |
| `Video` | Native desktop playback through optional `Gondwana.Video` |
| `Font` | Font resources |
| `Misc` | General data, including the [optional asset pack manifest](#optional-asset-pack-manifest) |
| `Svg` | Scalable vector graphics |
| `TilesheetDefinition` | Gondwana `.gts` tilesheet definitions |
| `SceneDefinition` | Gondwana `.gscn` scene definitions |
| `AnimationDefinition` | Gondwana `.gani` animation definitions |
| `AudioDefinition` | Gondwana `.gsnd` sound collections |
| `SpriteDefinition` | Gondwana `.gspr` sprite templates (numeric value 11) |
| `VideoDefinition` | [GVID clip metadata](Native-Content-Serialization#video-definitions-gvid) (numeric value 12). The encoded media uses `Video`. |

Files ending in `.cur` or `.ani` are packed as `Misc` by default. To migrate an older GAF containing `Cursor_` entries, extract those files with a ZIP tool or the previous CLI and repack them as `Misc`. Preserve their entry names, choosing a new name if a `Misc` entry already uses one. Remove the `Cursor` key from any custom `gondwana-asset-types.json`.

The type is primarily classification metadata.

An `AssetsFile` itself does not decode an image or play a sound. It stores the bytes and identifies what kind of asset they represent.

### Playing a GAF video on desktop

The optional `Gondwana.Video` package connects video assets to `DirectVideo` without
extracting a permanent file:

```csharp
var video = new Gondwana.Drawing.Direct.DirectVideo(
    () => new Gondwana.Video.VlcVideoPlayer(),
    Gondwana.Video.VideoSource.FromAsset(assets, "intro.mp4"),
    renderSurfaceHost, view, new System.Drawing.Rectangle(0, 0, 960, 540))
{
    Stretch = Gondwana.Drawing.Direct.StretchMode.Uniform
};
video.Play();
```

The source obtains a fresh `AssetTypes.Video` stream when opened, and the player
owns it until replacement or disposal. Current GAF streams are backed by asset
bytes in memory; no temporary extraction is involved. Keep the archive alive until
Open/construction completes. Dispose the drawing when finished. Bounds are required;
natural video dimensions and metadata arrive asynchronously. Check the metadata
snapshot's readiness before interpreting audio presence or duration.

This backend requires native desktop LibVLC and does not support Blazor. See the
[Video deployment and smoke guide](https://github.com/Isthimius/Gondwana/blob/master/Gondwana.Video/README.md)
for Windows/macOS/Linux dependencies, ownership and engine-thread requirements.

The appropriate Gondwana subsystem handles those bytes afterward.

---

## Asset files are stream-oriented

Consumers do not need to know how an asset is physically stored inside the bundle.

They ask the `AssetsFile` for the resource:

```csharp
using var stream = assets.Get(AssetTypes.Image, "player.png");
```

and receive a readable `Stream`.

That stream can then be passed to whatever understands the resource.

Conceptually:

```text
AssetsFile
    |
    | type + name
    v
Asset bytes
    |
    v
Stream
    |
    +-> image decoder
    +-> audio system
    +-> SVG loader
    +-> GTS serializer
    +-> application code
```

This keeps the asset container independent from the individual resource implementations.

---

## Loading an asset file

Use `AssetsFile.LoadOrCreate` to open an existing bundle or create a new one:

```csharp
var assets = AssetsFile.LoadOrCreate("game.gaf");
```

If the file exists, Gondwana loads its entries.

If it does not exist, the returned `AssetsFile` begins as an empty bundle that can be populated and saved.

For example:

```csharp
var assets = AssetsFile.LoadOrCreate("game.gaf");

assets.Add(
    AssetTypes.Image,
    "Content/player.png",
    "player.png");

assets.Add(
    AssetTypes.Audio,
    "Content/explosion.wav",
    "explosion.wav");

assets.Save();
```

`AssetsFile` itself accepts other filenames. Use `.gaf` or `.zip` so the shared tooling recognizes the file as an archive.

---

## What is actually inside the file?

Gondwana asset files are ZIP-backed containers.

Internally, entries are stored using their asset type and asset name.

Conceptually:

```text
Image_player.png
Audio_explosion.wav
Svg_ui/logo.svg
```

This is an implementation detail in normal engine use. Applications should access assets through `AssetsFile` rather than depending on the physical ZIP entry naming scheme.

Using a familiar container format keeps the asset system straightforward while still allowing Gondwana to layer its own type and lookup semantics over it.

---

## In-memory behavior

When an existing asset file is loaded, Gondwana reads its entries into memory.

The loaded bytes become the `AssetsFile` instance's working source of truth.

The ZIP file itself does not remain open.

Conceptually:

```text
game.gaf
    |
    | load
    v
ZIP entries
    |
    | buffer
    v
AssetsFile in memory
```

From that point, operations such as:

- retrieving assets
- adding assets
- replacing assets
- removing assets

operate against the in-memory collection.

Calling:

```csharp
assets.Save();
```

writes the current collection back to the asset file.

This design avoids keeping persistent file handles open and makes asset retrieval independent of an active ZIP stream.

It also means that the contents of a loaded bundle occupy memory while that `AssetsFile` remains alive.

---

## Adding assets

Assets can be added from files:

```csharp
assets.Add(
    AssetTypes.Image,
    "Content/player.png",
    "player.png");
```

or directly from streams:

```csharp
using var stream = File.OpenRead("player.png");

assets.Add(
    AssetTypes.Image,
    "player.png",
    stream);
```

The supplied data is read immediately into the asset file's in-memory collection.

If another entry already exists with the same asset type and name, the new data replaces it.

---

## Retrieving assets

Assets are normally retrieved using their type and name:

```csharp
using var stream = assets.Get(
    AssetTypes.Audio,
    "explosion.wav");
```

The indexer provides the same basic lookup:

```csharp
using var stream = assets[
    AssetTypes.Audio,
    "explosion.wav"];
```

Lookup first attempts an exact asset-name match.

Gondwana can also fall back to matching by the filename without its extension.

For example:

```csharp
assets.Get(AssetTypes.Image, "player");
```

can resolve:

```text
player.png
```

when an appropriate matching image entry exists.

For predictable asset sets, using the complete stored asset name is still preferable—especially when multiple files could share the same base name.

---

## Paths can be asset names

Asset names are not limited to simple filenames.

The Gondwana CLI, for example, preserves paths relative to the directory being packed:

```text
images/player.png
images/enemies/slime.png
audio/music/title.mp3
audio/sfx/explosion.wav
```

This allows a bundle to retain useful logical organization without requiring those resources to remain loose files on disk.

The path is part of the asset's name.

It is not a physical directory that Gondwana needs to recreate in order to read the resource.

---

## AssetsFileIdentifier

Some Gondwana objects need to remember where their underlying resource came from.

`AssetsFileIdentifier` represents that relationship.

It records:

```text
AssetsFile
    +
AssetType
    +
AssetName
```

Conceptually:

```text
Tilesheet
    |
    v
AssetsFileIdentifier
    |
    +-- game.gaf
    +-- Image
    +-- terrain.png
```

The identifier can then retrieve the asset data from the associated bundle when needed.

For example, a `Tilesheet` loaded from an asset file retains an `AssetsFileIdentifier` pointing back to its image asset.

This lets serializable engine objects describe their resource source without embedding their own duplicate copy of the asset data.

---

## Asset files and resource managers

An `AssetsFile` stores resources.

Resource managers turn those stored resources into usable engine objects.

For example, the SVG resource manager can enumerate an asset file and load its `Svg` entries:

```text
AssetsFile
    |
    | Svg entries
    v
SvgResourceManager
    |
    v
SvgResource
```

Audio follows the same basic pattern:

Configure a byte-capable audio backend before loading packed audio. The Windows
`Gondwana.Audio.NAudio` and browser `Gondwana.Audio.Browser` backends both accept packed bytes.
Keep the file extension or supply a [GSND format hint](GSND-Files#packed-gaf-audio) so the backend can identify the format.
Browser audio also supports URI sources through `LoadFromUri`.

```text
AssetsFile
    |
    | Audio entries
    v
AudioResourceManager
    |
    v
AudioResource
```

Tilesheets can likewise obtain their image data directly from an asset file.

This distinction is useful:

```text
AssetsFile
    = storage

Resource manager
    = loading and lifetime management

Resource object
    = usable engine representation
```

The asset system does not attempt to replace those higher-level systems.

---

## Definition origins

A GAF can contain native definitions and media. For GTS, GANI, GSCN, GSPR and GSND, packed definition provenance records
`AssetsFilePath`, exact `AssetEntryName`, and logical member identity. The entry's typed
category must match the definition format; a definition origin is distinct from its media.

`AssetsFile.SourcePath` returns `FilePath` for file-backed archives. For streams, use
`AssetsFile.Load(stream, password: null, register: true, sourcePath: "assets/game.gaf")`
to supply a reconstructible origin. This buffers the stream immediately; the identity
does not open that path or enable saving the stream archive there. An anonymous stream
remains valid but cannot yield a durable packed reference.

Applications explicitly open their archives and manage credentials. Native serializers
can load typed definition entries; they do not package generated content automatically.
GTS runtime saving can export source-less bitmaps, and GSND runtime saving exports audio
from anonymous archives into loose media beside the definition.

## Optional asset pack manifest

A reusable pack is an ordinary GAF with a UTF-8 JSON document in the root `Misc` entry named `gondwana.pack.json`. A pack can supply tilesheets, animations, sprite templates and sounds without including a scene. Keep your own game scenes in the game archive.

Read the metadata of an open `AssetsFile` without loading any game objects.

```csharp
using Gondwana.Assets;

var pack = AssetPackManifest.Read(archive);
if (pack is not null)
    Console.WriteLine($"{pack.DisplayName} ({pack.Id} {pack.Version})");
```

`Read` returns `null` for an ordinary archive. A file named `notes/gondwana.pack.json`, an `Image` with the same name, or a file with a different extension has no effect. Matching uses the archive's case-insensitive typed names and the complete path. Duplicate root manifests cause the archive to fail to open.

### Schema 1

```json
{
  "schemaVersion": 1,
  "id": "siege.fortifications",
  "version": "1.0.0",
  "displayName": "Siege Fortifications",
  "author": "Example Studio",
  "description": "Towers, walls and damage animations",
  "license": "See LICENSE.txt",
  "licenseEntry": "LICENSE.txt",
  "thumbnailEntry": "art/preview.png",
  "minimumEngineVersion": "2.7.1",
  "dependencies": [
    { "id": "siege.stone", "version": "1.2.0" }
  ]
}
```

- Supply `schemaVersion`, `id`, `version` and `displayName`. The remaining fields are optional. Omit `dependencies` or use `[]` for a self-contained pack.
- Use lowercase ASCII letters and digits with single dots or hyphens between groups. The ID must fit a portable `<id>.gaf` filename (up to 251 ID characters, excluding Windows device names). Keep the ID stable across releases.
- Prefixing shared keys with the pack ID helps prevent collisions. For example, a pack with ID `siege.fortifications` can use `siege.fortifications.tower`. A key such as `tower` keeps its name and triggers a warning. Actual key collisions and unresolved dependencies still fail validation.
- Pack and dependency versions use three numeric components such as `1.0.0`, optionally followed by a prerelease or build label. Pin each direct dependency once, by ID and exact version. A pack cannot depend on itself. The optional minimum engine version uses three numeric components.
- `licenseEntry` selects a `Misc` entry and `thumbnailEntry` selects an `Image` entry in this archive. Use full relative entry names with forward slashes. Include both files before writing the example above.

`AssetPackManifest.Parse(json)` and `manifest.ToJson()` check the metadata alone. `Read(archive)` also checks that the referenced entries exist. Invalid fields, duplicate JSON properties, unknown properties and unsupported schemas raise `InvalidDataException`.

Shared authoring tools can call `Gondwana.Tooling.Assets.AssetPackManifestEditor.Write(archive, manifest)` or `AssetPackManifestEditor.Remove(archive)`. Both operations check the existing manifest before editing it and leave other entries intact. The caller decides when to save. Use these methods to avoid replacing malformed metadata or dropping fields from a newer schema.

Metadata inspection leaves dependency resolution, engine compatibility checks and startup to the caller. Keep provider archives open and [load their content](Native-Content-Serialization#load-a-complete-archive) before calling `Engine.Instance.Serializers.LoadAll` for the consuming game. Shared keys stay exactly as authored.

## Multiple asset files

Gondwana does not require an application to use one enormous asset bundle.

Multiple `AssetsFile` instances can exist at the same time.

For example:

```text
core.gaf
ui.gaf
level1.gaf
music.gaf
```

Each is an independent asset collection.

By default, loading an archive registers it with `AssetManager`. Inspect the registered archives with the following call.

```csharp
var archives = Engine.Instance.Managers.Assets.GetAll();
```

Disposing an asset file removes it from that collection. Pass `register: false` to the appropriate load overload for an independent archive.

This makes it possible to organize assets according to the needs of the application rather than imposing one universal package layout.

---

## Encryption and password protection

Asset files can optionally be password-protected:

```csharp
var assets = AssetsFile.LoadOrCreate(
    "game.gaf",
    password: "example-password");
```

AES-256 encryption can also be requested:

```csharp
var assets = AssetsFile.LoadOrCreate(
    "game.gaf",
    password: "example-password",
    encrypt: true);
```

When encryption is enabled, saved ZIP entries are written using AES-256 encryption.

This can be useful for packaged game resources, but it should be treated as **asset-package protection**, not as a general-purpose secrets-management system.

---

## Tooling

Gondwana includes tooling for working with asset bundles.

The CLI can package a directory into an asset file and infer asset types from file extensions.

Conceptually:

```text
Content/
    images/
    audio/
    definitions/
        |
        | gondwana assets pack
        v
     game.gaf
```

The asset tooling also supports operations such as inspecting and extracting bundle contents.

`Gondwana.Tooling.Studio.Assets.WinForms` provides a graphical development tool for creating and managing asset files.

These tools operate on the same `AssetsFile` format used by the engine at runtime.

---

## Loose files or asset files?

Asset files are optional.

Gondwana systems generally support ordinary files and streams as well.

That means a project can choose whichever workflow makes sense:

```text
Development
    |
    +-> loose files

Distribution
    |
    +-> packaged AssetsFile
```

or even mix the two.

For example, a game might keep configuration files loose while packaging graphics and audio into bundles.

The important point is that an `AssetsFile` is another **source of resource streams**, not a completely separate resource model.

---

## Mental model

The simplest way to think about Gondwana asset files is:

```text
Files
    |
    | package
    v
AssetsFile
    |
    | type + name
    v
Stream
    |
    | decode / interpret
    v
Engine resource
```

Or, more simply:

> An `AssetsFile` knows **where the bytes are** and **what category they belong to**.

The rest of Gondwana knows **what those bytes mean**.

That separation keeps asset packaging independent from rendering, audio, tilesheets, and other resource systems.

---

## Where to read next

- [`Gondwana/Assets/AssetsFile.cs`](https://isthimius.github.io/Gondwana/api/latest/AssetsFile_8cs_source.html)
- [`Gondwana/Assets/AssetsFileEntry.cs`](https://isthimius.github.io/Gondwana/api/latest/AssetsFileEntry_8cs_source.html)
- [`Gondwana/Assets/AssetsFileIdentifier.cs`](https://isthimius.github.io/Gondwana/api/latest/AssetsFileIdentifier_8cs_source.html)
- [`Gondwana/Assets/AssetTypes.cs`](https://isthimius.github.io/Gondwana/api/latest/AssetTypes_8cs_source.html)
- [`Gondwana/Audio/AudioResourceManager.cs`](https://isthimius.github.io/Gondwana/api/latest/AudioResourceManager_8cs_source.html)
- [`Gondwana/Drawing/SvgResourceManager.cs`](https://isthimius.github.io/Gondwana/api/latest/SvgResourceManager_8cs_source.html)
- [`Tooling/Gondwana.Cli/Commands/Assets/`](https://github.com/Isthimius/Gondwana/tree/master/Tooling/Gondwana.Cli/Commands/Assets)
- [`Tooling/Studio/Gondwana.Tooling.Studio.Assets.WinForms/`](https://github.com/Isthimius/Gondwana/tree/master/Tooling/Studio/Gondwana.Tooling.Studio.Assets.WinForms)

### Semantic packing

`gondwana assets pack` (also `gondwana pack`) automatically recognizes `.gts`, `.gani`, `.gscn`, `.gspr`, `.gsnd` and `.gvid` as their corresponding definition asset types. It reads every member through the Core serializers and writes one canonical document per input file. It does not split members or change their logical identities.

Before writing, packing resolves image, audio and video resources and native definition dependencies across the complete inventory. Explicit authoring sources select a physical document and logical member. When source metadata is absent, a unique matching logical member in the final inventory supplies it; ambiguous matches fail. Physical references are transformed through `DefinitionReferenceRelocator`. Audio and video URIs remain unchanged.

By default dependencies must be in the planned package. Use `--allow-external` only when deliberately retaining existing loose files or external GAF dependencies. Explicit external targets must exist, and referenced typed entries and logical members are checked. This option does not search for unspecified external dependencies or recursively package external documents. External GAFs use the supplied password. External paths are rebased relative to the final output where possible. Binary media are not decoded during preflight.

`--append` analyzes the final inventory, including existing entries. An incoming file replaces its entire matching typed entry, never appends members to an existing document. Omitted loose dependencies under the source root can resolve to matching existing typed entries. Retained documents are checked against replacements, so removing a referenced member fails. Unaffected entry contents are preserved; existing AES encryption is retained.

Packing validates before writing, builds a temporary sibling archive, and replaces the destination only after successful writing and validation. Failure or cancellation leaves an existing output intact. The output itself is excluded when inside the source directory. Without `--append`, a nonempty invocation replaces the package completely; an empty input leaves it unchanged. Input files are not modified. `assets unpack` performs the corresponding semantic export described below.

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

When both a definition and its dependency are selected, the dependency becomes a loose reference relative to the exported document. For example, `Tilesheets/terrain.gts` can reference `../Images/terrain.png`. Dependencies not selected remain packed in the original archive, with its path rebased relative to the new document. This includes GTS images whose source archive was previously implicit. References to external loose files or other GAFs retain their original targets and are rebased. Audio and video URIs remain unchanged. Export preserves audio format hints, including for extensionless files.

The archive is validated and the selected documents' immediate dependency targets and logical members are checked before writing. External archives use the supplied password. Export does not download URIs or recursively export/audit external dependency graphs. Core applications must still load required archives and register tilesheets, cycles, state machines and sprite templates before loading dependent scenes.

All destinations are checked before staging. Unsafe paths, symlink/junction ancestry, case-insensitive destination collisions, file/directory conflicts, and attempts to overwrite the source GAF are rejected. Existing output requires `--overwrite`. Prepared files are staged, and replaced files are backed up during the multi-file commit. On an ordinary failure or cancellation, completed writes are rolled back and transaction files are cleaned up. If rollback fails, the error identifies retained recovery files.

Multi-file export is **not globally atomic**: a crash, power loss, disk failure, or concurrent filesystem modification can interrupt commit or recovery. Do not modify the output tree concurrently. Archive contents are buffered during preflight, and binary media are not decoded. A complete self-contained export works without the original GAF; a partial export must retain any archives/resources still referenced. Export is a copy operation and never rewrites the source GAF or project-wide inbound references.

### Export in the Assets editor

**Export** exports one complete typed entry to the chosen loose filename. In Studio’s Assets grid, double-click a saved GTS, GANI, GSCN, GSPR or GSND entry to edit it in place. Double-clicking a GVID or any other entry opens the export workflow. In the standalone Assets editor, double-click always exports. Native definitions use the same semantic export planner as CLI unpack: all members survive, outgoing references are rebased, and dependencies not exported remain in their original archives. Leaf resources keep their bytes. Save a dirty archive before exporting native definitions so retained packed dependencies exist in the saved source. Export leaves the source archive and dirty state unchanged and does not require a subsequent Save. A partial export still needs its referenced archives.

## Semantic GAF Add / Import

Open the destination archive in Studio or the standalone Assets editor. Save edits to loose files first. Both editors read the files from disk.

1. Choose **Add / Import** for one or more files, or drag a loose file from Studio’s **Working Directory** or the standalone **Asset files** tree onto the open archive’s grid or **Preview**. You can drag directly from Studio to a separate standalone window. Windows File Explorer also supports dropping several files at once. Folders, archives, packed entries and individual definition members are excluded from file drops.
2. Check each **Asset type** and **Destination entry**. GTS, GANI, GSCN, GSPR, GSND and GVID keep their native types. You can correct inferred media types and the `Misc` fallback for unknown files. To target an existing entry directly, start with **Replace** instead. This locks the selected type and name.
3. Choose **Add…** or **Move…** to preview the changes. The editor warns when both the type and entry name match an existing entry. To keep both versions, change the destination name in **Add / Import**. If the preview lists replacements, the confirmation reads **Add and replace** or **Move and replace**. **Cancel** at either step leaves the archive and loose files unchanged.

| Choice | Loose files and dependencies | When changes take effect |
| --- | --- | --- |
| **Add…** | Keeps the originals. Check **Import dependencies with Add** to copy referenced files recursively. Leave it unchecked to keep unselected dependencies external. | Changes stay in memory until **Save**. |
| **Move…** | Updates discovered references in scope and removes only the selected loose files after all writes succeed. Clear the dependency checkbox to enable Move. | Confirmation commits to disk, refreshes the archive and clears its Undo history. |

**Before moving**, save the archive and close other authoring documents, including any open in another application. Check the scope and affected files in the preview. Studio uses its working directory. The standalone editor uses its own workspace directory, even for a drag from Studio. References outside the inspected scope and arbitrary game code can still point to the old path.

**Replace → Add…** copies the exact bytes into the selected entry without dependency processing. Check that other documents can still resolve any members they use. **Replace → Move…** uses the same reference checks and disk transaction as other moves.

### How Add / Import handles dependencies

Each native file remains one document containing all its logical members, in order. Member identities, animation assignments, scene relationships, audio URIs and video URIs are preserved. References use the current destination GAF path; externally retained paths are rebased relative to its directory. Known dependencies in subdirectories retain paths relative to the first selected file's directory. Dependencies outside that directory use `dependencies/<AssetType>/<filename>`; resources copied from another GAF use `dependencies/<archive-name>/<entry-name>`. All names are shown in the preview.

**Add** checks the current archive, including unsaved edits. Only explicitly selected files can replace matching entries. Identical prepared bytes are reused. When replacing a definition, Add checks references to its logical members in the destination archive. It does not scan other archives or loose files for incoming references. A dependency discovered during import cannot overwrite a conflicting entry. Select that file explicitly to assign a different name or review a replacement.

Exact typed packed references can reuse existing members. Logical references require a unique member among selected and existing documents. Reused native documents keep their external dependencies, which appear in the preview even when dependency copying is enabled. A matching filename alone cannot resolve a missing or ambiguous source.

The importer follows explicit file references recursively. It does not scan neighboring folders or game code to guess missing sources. Include the relevant files in the selection or author explicit sources. Referenced external archives use the destination password when opening is required; archives requiring a different password are not supported by this workflow. URI resources are not downloaded.

The shared `Gondwana.Tooling.Assets` library prepares the additions and replacements against a snapshot. If the archive changes after preview, prepare a new plan. Cancellation or an ordinary write failure rolls back attempted additions and restores replaced bytes, preserving unrelated edits. Apply the plan on the editor thread. The in-memory operation provides no concurrent-writer synchronization or crash recovery.

## Reference-aware rename and move

`Gondwana.Tooling.Assets.AssetRelocationPlan` coordinates true moves. It uses the existing typed dependency handlers for discovery and Core's `DefinitionReferenceRelocator` for all rewrites. `DefinitionReferenceDiscovery.Scan(scope, credentials)` exposes referring document, member, exact typed target, logical selector, and format-specific reference path; `FindInbound(location)` can be reused independently.

A scope is either one GAF or a directory inspected recursively. Directory scans inspect all six native definition formats and `.gaf`/`.zip` archives, excluding `bin`, `obj`, `.git`, `.vs`, and `node_modules`. Explicit source documents and source/destination archives are also inspected. Known external dependencies are validated but their inbound references are not claimed as scanned. Unreadable archives, wrong passwords, malformed documents, missing dependencies, ambiguous logical selectors, and links/junctions cause preflight failure. Each archive has its own credential; there is no shared-password assumption. Logical-only sources must have a unique candidate in the inspected inventory. No basename matching or arbitrary C# rewriting occurs. Audio and video URIs retain their original values.

Supported operations include loose-file rename/move, loose-to-GAF, GAF-to-loose, cross-GAF moves, packed entry rename/path changes, and whole-GAF moves/renames. Native documents retain every logical member, order, names/keys/IDs, and non-location metadata. One document remains one file or typed entry. Inbound references follow exact physical mappings and moved documents rebase outbound references, including references to resources that stay external. Whole-GAF moves map all entries, preserve encryption and untouched binary bytes, and rebase both internal and external references. Case-only changes and overlapping source and destination identities are rejected. CLI moves and **Rename / Move…** reject existing destinations. Only the editor’s loose-file import workflow allows **Move and replace** for explicitly selected files with matching typed entries.

### CLI preview and commit

Preview is the default. Add `--commit` only after reviewing the scope and saving/closing editors:

```console
gondwana assets move Content/terrain.gts Content/World/world.gts --scope Content
gondwana assets move Content/terrain.gts Content/game.gaf --destination-entry Tiles/terrain.gts --scope Content --commit
gondwana assets move Content/game.gaf Content/terrain.gts --type TilesheetDefinition --source-entry Tiles/terrain.gts --scope Content --commit
gondwana assets move Content/a.gaf Content/b.gaf --type TilesheetDefinition --source-entry Tiles/terrain.gts --destination-entry World/terrain.gts --scope Content --commit
gondwana assets move Content/game.gaf Content/game.gaf --type Image --source-entry Images/old.png --destination-entry Images/new.png --scope Content --commit
gondwana assets move Content/game.gaf Content/Packages/game.gaf --archive --scope Content --commit
```

Packed sources require `--type`; loose types default to standard extension inference. `--credentials passwords.json` accepts a JSON object mapping **absolute archive paths** to their individual passwords. Protect that file as a secret; the CLI never prints its contents. Newly created destination GAFs use their specified credential and enable encryption when one is provided. Whole-GAF moves preserve the original archive configuration.

### Studio and standalone editor

The shared GAF editor's **Rename / Move…** command asks for a destination file/GAF, an optional typed entry name (empty means loose), and an explicit scope. Studio suggests its working directory; standalone suggests its workspace directory. Other required archive passwords are requested separately. The preview lists moves, inbound member references, rebased documents, affected files, and source retirement. Confirming **Move** writes the transaction to disk, including when you start from **Add / Import** or **Replace**.

Save the current GAF first and close other authoring documents. Both hosts reject conflicting open models, and the shared editor checks that its current bytes match disk before moving. It refreshes its borrowed archive after a successful entry move. Studio's **File → Move / rename content…** handles closed loose files and whole GAFs, with all other authoring documents closed; its workspace and package catalog refresh afterward. Reopen relocated documents at their new paths. Other applications and CLI sessions cannot be inspected: save/close those editors yourself before committing.

**Save As / Copy is not Move.** Copies keep the original and do not rewrite its inbound references. Their own outgoing references are now rebased using the final destination path, including same-GAF references. Studio retains its path-adoption routing; standalone Save As retains save-copy behavior. Choose a new destination: copying over an existing file is rejected.

### Transactions and recovery

See [Reference Relocation — transactions and recovery](Reference-Relocation#transactions-and-recovery) for shared move/delete staging, snapshot checks, rollback, and manual Prepared/Completed recovery instructions.

Logical renaming and project-wide code rewriting remain outside this feature. Reference-aware deletion is described below.


## Reference-aware deletion

`Gondwana.Tooling.Assets.AssetDeletionPlan.Create(scope, targets, wholeArchives, credentials)` reviews a physical deletion batch without changing content. It reuses `DefinitionReferenceDiscovery` and the same typed matching as moves: all eight dependency relationships, every logical member, loose and packed sources, and GAF/ZIP packages. A native definition document is deleted as a whole file or typed entry; this does not delete individual logical members.

The plan reports `InboundReferences`, `InternalReferences`, `BlockingReferences`, `ForceRequired`, `AffectedFiles`, `RetiredFiles`, and a complete `Preview`. A reference is internal only when its owning physical document is also explicitly selected for deletion. All other discovered inbound references block safe deletion. Deleting a whole archive includes every typed entry, so references among those entries are internal, while references from surviving loose documents and other archives block deletion. Selecting a dependency never automatically selects its dependents.

`Commit()` refuses surviving references. `Commit(force: true)` explicitly authorizes leaving the reviewed relationships dangling: surviving documents retain their exact bytes, and no repair, placeholder, cascading deletion, or orphan cleanup occurs. Force cannot bypass malformed content, missing dependencies, incomplete inspection, wrong credentials, unsafe paths, or changed snapshots. Existing unrelated invalid relationships must be resolved before preparing a plan, even if force is intended. After a forced deletion, further operations in that scope may be blocked until the deliberate dangling references are resolved.

### Scope and credentials

Use an explicit recursive directory/project scope or a single archive. Target documents and complete target archives are included even when outside that scope. The preview lists inspected physical files; external dependencies may be validated without scanning their inbound references. References outside the declared/included scope and arbitrary application code are **unknown**, not guaranteed absent. Discovery uses the same exclusions, link/junction protections, exact typed identities, logical selectors, and per-archive credentials as moves. URI-backed audio has no local file to delete.

### CLI

```console
# Preview only; a blocked safe review returns exit code 2
gondwana assets delete Content/terrain.gts --scope Content
# Delete a loose unreferenced resource
gondwana assets delete Content/unused.png --scope Content --commit
# Review/delete an exact typed entry
gondwana assets delete Content/game.gaf --source-entry Images/terrain.png --type Image --scope Content --commit
# Deliberately break the listed surviving relationships
gondwana assets delete Content/game.gaf --source-entry Images/terrain.png --type Image --scope Content --commit --force
# Explicit whole-package deletion, including all member entries
gondwana assets delete Content/game.zip --archive --scope Content --commit --credentials passwords.json
```

The CLI handles one physical file, typed entry, or whole archive per invocation; the shared API supports batches. `--force` without `--commit` never mutates content. Exit codes are 0 for a successful preview/commit, 2 for a safe deletion blocked by surviving references, and 1 for invalid input, incomplete discovery, cancellation, or execution failure. Packed entries require `--type`; whole packages require `--archive`. The credential file maps absolute archive paths to individual passwords, as for moves.

### Editors and Studio

The shared GAF editor's **Delete** command asks for a search scope and displays direct references with their owning document, logical member, selector, and field. The preview shows scope and inspected files in blue, planned deletions and disk writes in amber, broken references in red, and a clean reference check in green. When surviving references exist, **Delete anyway…** requires a separate confirmation to break the listed relationships. Canceling or refusing confirmation leaves archive contents, dirty state, and notifications unchanged.

Studio's **File → Delete content…** selects one or several closed loose files and/or whole GAF/ZIP archives. Studio suggests its working directory; standalone suggests its workspace directory. Both use the same planner and executor. Save the current archive. In Studio, saved unrelated native documents can stay open, including other entries in the same GAF. Close documents from plugins first because their preview inputs may omit references. Tool panels such as External Asset Importer can stay open. The preview lists editor conflicts at the top in red and disables deletion. Save pending edits, reload stale tabs, and close open targets and affected dependents before trying again. **Delete anyway…** cannot override these checks. In the standalone editor, close other archives first. Whole-archive deletion requires closing that archive too. A successful packed deletion refreshes the same borrowed archive instance, workspace, and Studio package catalog. Like Move, deletion commits to disk immediately and leaves the editor clean. External applications cannot be inspected, so save/close those editors yourself.

### Transactions and recovery

Deletion and relocation share the same narrow file transaction implementation. All inspected bytes and scope inventory are rechecked before installation. Packed deletions stage validated replacement archives retaining every unselected entry's bytes, name, type, password, and encryption. Loose files and whole archives are backed up before retirement; multi-target operations roll back all touched resources on ordinary exceptions or cancellation, including after earlier targets have been removed. Deleting the last entry retains the empty archive unless the archive itself was explicitly selected.

For force, the original graph is fully validated and only reviewed targets are removed. Surviving bytes are unchanged and verified against the snapshot, so only the explicitly listed edges may become dangling. No unrelated definitions are reserialized.

The same `.gondwana-relocate-<id>.json` recovery manifest and sibling backups described in [Reference Relocation](Reference-Relocation#transactions-and-recovery) are used for deletion. `Completed` atomically replaces `Prepared`; a crash is not globally atomic. Stop concurrent writers before committing or performing manual recovery. Follow the existing Prepared/Completed recovery instructions; do not discard backups until restoration or successful completion is verified.


## GAF document undo and redo

**Edit → Undo** (Ctrl+Z) and **Edit → Redo** (Ctrl+Y or Ctrl+Shift+Z) target the
active archive. **Add** records new entries, copied dependencies and replacements
in one step. Undo removes additions, restores the previous bytes of replaced
entries and leaves reused entries alone. Unchanged bytes create no step. Raw
native-definition replacement does not discover logical members or rewrite
inbound references. The asset grid, type selector, and toolbar route document
shortcuts; Search keeps native text Undo. Filters, selection where possible,
scroll position, and docking layout survive replay.

Save establishes a checkpoint only after success. Undo back to it clears the
dirty marker; undo past it is dirty. New unsaved archives remain dirty. Studio
Save As adopts its new path; Undo then targets that archive, and retained native
references rebase from their capture origin. Standalone Save As creates a copy
and leaves the source path and checkpoint unchanged. Failed saves retain history.

Binary history retains only affected entry payloads, limited to **64 MiB per
document across Undo and Redo**, plus 200 operations. Oldest applied commands
are pruned first, then furthest redo. An individually oversized edit prompts
before mutation: approval performs it without Undo and clears previous history
only after success; cancellation or ordinary failure preserves earlier history.
Pruning, discarded redo, and document close release retained payload references.
The quota bounds retained history payloads, not temporary planning buffers or
the archive's own storage. There are no plaintext spill files for encrypted data.

Reviewed Rename/Move/Delete, persisted cross-file rewrites, Export, and Save are
not Undo steps. Successful committed disk transactions reset obsolete history
and establish a clean refreshed baseline. Failed/cancelled transactions retain
valid history. External callers mutating the borrowed `AssetsFile` must call
`MarkChanged()`, which invalidates history and marks the document dirty. A
packed-child save externally refreshes the clean parent GAF and clears its old
history; the child's history stays independent. Studio blocks replay during
pending coordinated archive saves and keeps its existing conflict checks.


GAF persistence and replay safeguards: normal standalone Save uses the same
version-checked, encrypted sibling staging as Studio; it never invalidates the
live archive buffer on a failed write. Retained native payloads track only their
own physical dependencies. Save As updates those targets from the copied
inventory at adoption, independently of the current Undo position; replay does
not build archive-wide relocation maps. Filesystem path comparisons follow the
platform's case sensitivity, while typed entry names remain case-insensitive.
Malformed or unsupported raw native replacements remain opaque and replay their
exact bytes after Save As; those opaque versions cannot promise reference rebasing.
A failed post-commit refresh blocks saving stale buffers, but discard/close,
shutdown, and confirmed Reload document remain available.

## Asset previews

The GAF **Preview** pane is the same in Studio and the standalone Assets editor.
Select an entry to preview raw images/icons, a GTS source image with its alpha
mask, raw audio, GSND resources, raw video, GVID clips, GANI animation, a static GSCN scene, or a
representative GSPR frame. GTS does not draw editor grids or region outlines;
GSCN uses authored visibility, projection, positioning, transforms and layer
order, with Zoom in, Zoom out and Fit. GSPR shows the selected template alone,
using its authored frame or the first animation frame; it does not load the
surrounding scene. Text previews remain bounded.

Compact dropdowns appear for multiple logical definitions and for multiple GSND
resources or GVID clips. The first member/resource is selected initially.
GANI cycles show their first frame immediately and provide Play, Pause and Stop/reset.
A state machine shows its default state and counts of states and transitions.

Audio uses the shared NAudio audition control also used by the GSND editor.
Play loads the resource and duration, Pause/Resume retains the position, Stop
releases playback, and the progress and volume sliders allow seeking and
preview-only volume changes. Formats follow the installed NAudio readers
(WAV, MP3, Ogg/Vorbis variants, MIDI, WMA and M4A by default; Windows decoder
availability still applies). Authored GSND format hints, volume, pan and speed
are honored. Selection never starts audio or enables authored looping.
URI audio is not fetched on selection; explicit Play reports that the current
NAudio backend does not support URI playback.

MIDI (`.mid`/`.midi`) uses Gondwana.Audio.Midi and its embedded General MIDI
SoundFont, including GSND format hints for extensionless entries. Rests are
preserved and playback ends at the authored duration. Seeking pauses playback
and runs in the background; forward seeks retain synthesizer state, while
backward seeks reconstruct it from the beginning and may take longer. Changing
selection or stopping during a seek keeps that player paused and releases it
when the decoder finishes, without resuming the retired preview.

Video entries use Gondwana.Video's VLC backend, with Play/Resume, Pause, Stop,
seekable progress when the codec permits it, volume and independent Mute.
Selection does not open the decoder or start playback; duration and dimensions
appear after Play. Frames fit proportionally. Raw clips play once. A GVID clip uses
its authored volume, playback speed and looping setting. Press Play after the end
to restart it. For entries in the open GAF, the preview reads the current in-memory
bytes, including unsaved replacements, without extracting media. The Windows Studio
and standalone GAF distributions bundle LibVLC 3.0.24 and its codec plugins;
keep the `libvlc` directory beside the application. No VLC installation is needed.
Unsupported or damaged media reports an inline error; codec and seek support
follow the bundled runtime. Video previews do not accept remote URI sources.

Dependencies resolve relative to the physical definition or containing archive,
using exact typed entry names. References to the open GAF read its current
in-memory entries, including unsaved replacements; loose and external GAF
sources retain their own identity. No runtime registries or GameHost are used.
For a protected external package, use **Retry / unlock dependencies** to supply
its password through the existing credential dialog. Errors stay in the pane.
Retry also refreshes a changed dependency; caches last only for the selection.

Previewing never saves authored content or marks the document dirty. Playback
stops when the pane hides, another document becomes active, the selection
changes, or the editor closes. Background results from older selections are
discarded. Decoder resources and backend-owned temporary audio files (needed
by file-based Windows decoders) are released when playback is replaced/stopped
or the preview closes; previewing does not extract authoring files.

Limits are 16 MiB per native definition, 64 MiB per encoded image, 16 million
pixels per image, 64 million decoded pixels per selection cache, 256 MiB per
audio/video resource, 16 million pixels per video frame (including native
padding), 64 KiB of text, and 100,000 projected scene cells across cached
members (maximum tile dimensions 16,384 pixels). Up to 64 member/resource
previews are cached per entry selection. Reselect the entry to clear that cache.
External GAFs are checked before and during decompression: at most 10,000 entries
per archive, 256 MiB per uncompressed entry, and 512 MiB of uncompressed entries
across external archives loaded by one selection. These bounds also apply to
unselected entries and protected packages; oversized dependencies report an
inline error. Empty scene layers are omitted from projection and rendering.
Scenes are authored static previews, without simulation or runtime execution;
animations do not follow runtime cycle-registry links. Waveforms and asset-grid
thumbnails are not included.

## Definition loading and authoring metadata

GAF is a typed asset container, not another definition DTO. The serialization/authoring
separation leaves archive structure, compression, encryption, entry addressing, and asset-type
values unchanged. Packed definitions use the same runtime/authoring policies as loose documents.
A named archive supplies actual physical provenance and relative media context; anonymous
streams do not claim a reusable physical source. Disabling optional provenance tracking on a
runtime definition loader does not disable packed media loading or remove required archive
context. Relocation and archive validation remain separate authoring operations. See
[definition serialization boundaries](Native-Content-Serialization#definition-serialization-boundaries).

## Registered and detached ownership

`Engine.Instance.Managers.Assets` (`AssetManager.Instance` in tools) owns registered archives.
`GetAll()` is a cached live read-only view in registration order, `Count` counts registrations,
and `Clear()` disposes them. Loading the same path still creates separate instances; failed
loads unregister partial instances. Membership retains the engine-thread contract.

Retained file/stream factories with `register: false` create detached, caller-owned archives.
They survive manager/engine cleanup; creating and disposing them constructs neither
AssetManager nor Engine. Named streams retain SourcePath, anonymous streams remain anonymous,
and source streams are buffered without transferring ownership. Archive entries, encryption,
passwords, ZIP handling, validation and read limits remain AssetsFile responsibilities.
GTS/GSND and provenance resolve registered archives through the independent manager, without
path deduplication or automatic dependency loading. See [[Engine Architecture Overview]].
