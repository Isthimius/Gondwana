# Harbor Watch

![Three watchtower damage frames and a signal flag](harbor.svg)

Build one scene-free asset pack and use its tower in **Main** and **Harbor**.
Each placement has its own position and drawing order. The 20 × 32 tower blocks
a 16 × 8 footprint at its base. The flag is registered even though neither scene
places one.

## Build a copy

From this directory, use .NET 10 and the Gondwana CLI with asset pack support.

```sh
dotnet run --file Prepare.cs
```

Change to the temporary directory printed by that command. It contains a copy
of the editable definitions, the original transparent 80 × 32 PNG extracted
from the preview, and the game's separate `ports.gscn`. Run these commands
there.

```sh
gondwana assets pack Source siege.fortifications.gaf
gondwana assets inspect siege.fortifications.gaf
gondwana assets validate siege.fortifications.gaf --pack
```

The archive contains the image, two tilesheet regions, a damage animation,
two sprite templates, the license, and a short README. Both text files are
ordinary Misc entries. You can open a copy in the GAF editor to inspect them.

## Try it in a disposable game

Create a fresh game in the temporary directory. The first install previews
the changes. The second copies the pack beside the game under `Shared/assets/packs`
and inserts it before `Watch.gaf` in `Shared/assets/packs.json`. The CLI adds a
SHA-256 hash only to the installed copy's entry, so it can detect edits.

```sh
gondwana new avalonia Watch
gondwana packs install siege.fortifications.gaf --project Watch
gondwana packs install siege.fortifications.gaf --project Watch --commit
gondwana packs list --project Watch
```

The list should show `packs/siege.fortifications.gaf` first and `Watch.gaf`
second. The host reads each entry once, so the tower is available before the
game loads its scenes.

**Only run this replacement on the new sample game.** It replaces the blank
starter scene document with both example scenes. The raw replacement keeps
their packed source paths relative to the game archive.

```sh
gondwana assets replace ports.gscn Watch/Shared/assets/Watch.gaf --entry Main.gscn --type SceneDefinition --raw --commit
```

Both scenes name `siege.fortifications.tower`. Their authoring references
point to `towers.gspr` in `packs/siege.fortifications.gaf`. When loading by hand,
keep the archives open and load the pack before the game. Only the game chooses
the active scene.

```csharp
var serializers = Engine.Instance.Serializers;
serializers.LoadAll(packArchive);
var game = serializers.LoadAll(gameArchive);
var main = game.Scenes["Main"];
var harbor = game.Scenes["Harbor"];
var flag = SpriteManager.Instance.GetTemplate("siege.fortifications.flag");
```

## Check an edit

Change `damage.gani` in **the installed copy** from 0.2 to 0.45 seconds per
frame. Save and reload. Both towers now animate more slowly. The game archive
and the published pack stay unchanged. `gondwana packs list --project Watch`
marks the installation as locally modified. Preserve that copy before trying
a replacement. For an unmodified installation, preview a new release with
`gondwana packs update siege.fortifications.gaf --project Watch` and add
`--commit` after review.

If the tower is missing, check the installed filename, the exact template key,
and the load order. From the repository root, the following test builds the
sample, removes its loose sources, installs it in two temporary projects,
then verifies both scenes and the isolation of the edited copy.

```sh
dotnet test Testing/Gondwana.Tests --filter FullyQualifiedName~HarborWatchInstalls
```

The original pixel art, definitions and example code were created for Gondwana
and are distributed under the [MIT license](Source/LICENSE.txt).
