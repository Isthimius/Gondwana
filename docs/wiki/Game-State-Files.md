# Game state files

Applications own their gameplay state and save-game semantics. Gondwana provides native
content serialization for assets, tilesheets, animations, scenes, sprite templates,
audio and video metadata. It does not automatically snapshot a running game.

## Separate content from progress

Native definitions describe reusable content and current representable object properties.
Use GTS, GANI, GSCN, GSPR, GSND and [GVID](Native-Content-Serialization#video-definitions-gvid) for reusable definitions. Use GAF to package typed definitions and media.

A game-owned save model describes progress: player inventory, completed objectives,
unlocked levels, random seeds, enemy health, and the identity and position of the player.
Only the application knows which values are meaningful and how to restore them.

Definitions do not preserve transient execution state such as movement-command progress,
callbacks, timers, event subscriptions, arbitrary object graphs, or live audio playback
position. Resume those activities explicitly from the game's rules after loading.

## A small application-owned model

A save can be an ordinary DTO with its own version. For example:

```csharp
public sealed class GameSave
{
    public int Version { get; set; } = 1;
    public string LevelId { get; set; } = "start";
    public float PlayerX { get; set; }
    public float PlayerY { get; set; }
    public int Health { get; set; } = 100;
    public List<string> Inventory { get; set; } = [];
}
```

Serialize and deserialize that model using the application's chosen storage policy:

```csharp
var save = new GameSave
{
    LevelId = "forest",
    PlayerX = 12.5f,
    PlayerY = 7,
    Health = 80,
    Inventory = ["brass-key"]
};

File.WriteAllText("slot1.json", JsonConvert.SerializeObject(save, Formatting.Indented));
var restored = JsonConvert.DeserializeObject<GameSave>(File.ReadAllText("slot1.json"))
    ?? throw new InvalidDataException("The save file is empty.");
```

This example uses Newtonsoft.Json. The game decides where files belong, how to validate
versions and values, how to handle failed writes, and whether backups or migrations are
needed. Gondwana does not impose a save-file extension or automatically restore the DTO.
The [ZeldaPrototype demo](https://github.com/Isthimius/Gondwana/blob/master/Demos/Gondwana.ZeldaPrototype/SaveGameService.cs) uses a game-specific save model for player progress,
inventory, pickups, and enemy health.

## Restore deliberately

1. Read and validate the application's save model.
2. Load the level's native content and required media through existing native APIs.
3. Register tilesheets, animation cycles, state machines and sprite templates before loading the scene. The GSCN loader creates the placed sprites.
4. Resolve the saved game identities and apply the game's progress values.
5. Reattach gameplay handlers and start the appropriate movement, animation, audio,
   and timers according to the game's rules.

Load linked animation groups through their document APIs when appropriate. Load required
GAF archives before their consumers. Optional authoring references do not recursively
load runtime dependencies. See [[Native Content Serialization]] for complete details.

## Runtime metadata

`Engine.Instance.ValueBag` stores typed runtime-only application metadata. Its contents
are cleared during managed engine disposal and are not automatically saved. Applications
may copy selected values into their own save DTO when needed. Other runtime metadata bags
also remain outside native content persistence.

Engine configuration controls startup and operating preferences. Keep frequently changing
gameplay progress in the game's save model instead of configuration sections.

## Related documentation

- [[Native Content Serialization]]
- [[Engine Configuration]]
- [[GTS Files]], [[GANI Files]], [[GSCN Files]], [[GSPR Files]], [[GSND Files]]
- [[Assets Files]]
