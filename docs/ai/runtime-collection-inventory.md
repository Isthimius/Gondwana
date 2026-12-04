# Runtime collection inventory

This inventory records the collection encapsulation review against master `291356a45`.
Runtime objects remain editable. Definition DTOs, configuration bags, collision profile
group names, image bytes and application-supplied geometry are editable data, not registries.
See the wiki pages for the public usage contract; this file records implementation routes.

## Owners and consumers

| Owner / collection | Previous exposure and mutation paths | Lifetime, ordering, synchronization and consumers | Selected boundary |
| --- | --- | --- | --- |
| `Tile.TilesAnimating` / `List<Tile>` | Public backing list; Animator start/stop and Tile disposal | Engine-thread membership, registration order; Engine, ProfilerWidget, Scene Viewer; simulation hot path | Private list, cached live read-only view; owner registration/removal and bounded advancement |
| `SpriteManager._spriteList` / `List<Sprite>` | Internal list; constructors, manager sweep, serializers and tests | Existing collection lock; registration order except intentional swap removal during sweep; movement/render queries; disposal events also detach composite children | Private list; count/contains; internal immediate removal for rollback; deferred public removal preserved |
| `Cycle._cycles` / `Dictionary<string,Cycle>` | Internal dictionary; constructor replacement, disposal, serializer rollback | Engine-thread registry, ordinal-ignore-case identities; GANI, provenance, Animator; owns canonical definitions, playback clones have independent state | Private dictionary; canonical lookup and conditional rollback inside Cycle; existing detached lists and playback lookup retained |
| `RenderSurfaceHostRegistry._all` / `List<RenderSurfaceHostBase>` | Castable `IReadOnlyList` | Registration lock; construction order; Engine, adapters; repeated simulation/render enumeration; hosts own disposal | Cached read-only snapshot published on membership changes; explicit detached array snapshot retained |
| `SceneLayer.TransformedTiles` / `HashSet<SceneLayerTile>` | Internal mutable set; transform setter and disposal | Engine-thread membership; no ordering promise; bounds, render query eligibility, GPU telemetry and RecordingBackbuffer | Private set; transform-based membership update and count; direct owner enumeration |
| `SceneLayer.SceneLayerTileArray` / 2D array | Public mutable array; getter permanently disables fixed-grid cache | Private construction is the only supported storage assignment; no setter on current master; indexers/enumeration/dimensions already exist | Remove property and obsolete exposure flag; preserve property-based eligibility invalidation |
| `Tilesheet.Regions` / `List<TilesheetRegion>` | Public backing list; AddRegion/RemoveRegion/disposal | Region insertion order, case-insensitive name lookup; region cache/resource lifetime; GTS, importer, Studio and frames | Private list, cached live read-only view; existing methods own membership |
| `ColliderRegistry` static/dynamic / `HashSet<ICollider>` | Castable `IEnumerable` | Engine-thread registration/removal; hash iteration, movement queries; tiles own collider lifetime | Cached read-only sets; query implementation retains private sets |
| `FrameSequence` frames / `List<Frame>` | Proper read-only `FrameList` wrapper, but constructor aliases caller list; Add/Remove share list across struct copies | Frame occurrence order, separate copy-on-write durations and value-type playback cursor; GANI and Animator | Copy input and use copy-on-write edits; align duration removal and cursor; cached read-only frame snapshot |
| `DirectLightLayer.Lights`, `DirectDarknessOverlay.RevealSources`, `DirectSceneLayerDarknessOverlay.RevealSources` / lists | Castable read-only interfaces | Engine-thread insertion order; existing add/remove/clear APIs and disposal; rendering | Cached live read-only wrappers; light and reveal objects remain editable |
| `TextBlock.Lines` / list | Castable read-only interface to derived layout | Layout rebuild owns text lines; rendering and measurement; engine-thread inspection | Cached live read-only wrapper; use text/font/layout APIs to change content |
| `ParticleSurface.Emitters` / list | Public backing list; demos and applications add emitters directly | Engine-thread emission order; surface updates, demos and wiki examples; emitters remain application-editable | Private list, cached live read-only wrapper; AddEmitter/RemoveEmitter/ClearEmitters; existing particle iteration and lifetime unchanged |
| `EnginePluginRegistry` snapshot / array | Castable cached array used by dispatch | Existing lock; registration order; callbacks outside lock; snapshots on registration/removal | Read-only wrapper cached with each snapshot |
| `RefreshQueue.WorldRects` / list | Internal castable live interface | Existing lock for mutation and copied snapshots; bitmap consumers already use snapshots; tests inspect live view | Cached live read-only wrapper; thread contract unchanged |
| Mouse button dictionary, gamepad nested configuration dictionaries and adapter array, touch snapshot | Read-only interfaces expose backing state or shared snapshots | Poller-thread updates; events and widgets; snapshot frequency follows existing polling/adapter refresh | Cache mouse wrapper; wrap nested gamepad dictionaries and adapter snapshots; protect touch snapshots |

## Collections already encapsulated

| Owner | Classification, mutation/lifetime and threading | Review result |
| --- | --- | --- |
| `Scene` | Private layer/global lists; real live wrappers, cached sorted visible wrapper; owner add/remove/dispose, engine-thread enumeration | Preserve semantics; cache repeatedly created inspection wrappers |
| `AssetsFile` | Private global list and ZIP-entry dictionary; real live global wrapper and detached entry list; load/save/dispose own state | Cache global wrapper; entry payloads remain editable data |
| `TilesheetRegistry` | Private locked dictionary, detached names, immutable dictionary snapshots, disposal subscription | Keep unchanged |
| `AudioResourceManager` | Private concurrent dictionary, detached dictionary and keys; resource retention/disposal operations | Keep unchanged |
| `SvgResourceManager` | Private concurrent dictionary, detached dictionary; owner load/clear/dispose | Keep unchanged |
| `DirectDrawingManager` | Private concurrent dictionary, detached read-only/query snapshots; registration and disposal hooks | Keep unchanged |
| `FontManager` | Private dictionary, detached key array; owner replace/remove/dispose | Keep unchanged |
| `Timer` | Private concurrent dictionary, detached ID array; existing callback/lifecycle operations | Keep unchanged |
| `ViewManager` | Private ordered list, real live wrapper, detached above/below ranges; owner add/clear | Cache live wrapper used in rendering |
| `CollisionGroupRegistry`, `CollisionProfileRegistry` | Private dictionaries, detached name arrays; define/lookup APIs; engine-thread access | Keep unchanged; profile `CollidesWith` is intentionally editable configuration |
| `CompositeSprite`, `DirectComposite` | Private ordered child lists, real wrappers, owner add/remove and disposal subscriptions | Keep unchanged |
| `EffectsManager` | Private locked list and detached read-only snapshots; update/start/dispose own state | Keep unchanged |
| `RuntimeProfiler` and telemetry | Private history/source collections, detached snapshots; internal accumulator dictionaries/metric arrays belong to private processing state | No runtime membership exposure change |
| Input keyboard configurations | Private dictionary, real read-only wrapper, queued owner operations | Preserve configuration editing and poller-thread contract |
| Coordinate queries, region image queries, native serializer results | Newly materialized lists/dictionaries/arrays, detached from owning membership | Keep mutable snapshots; no violation |
| Rendering buffers, movement/collision scratch buffers, dispatcher queue, SVG cache, gesture state | Private mutable working storage (nested buffer fields belong to private types) | No public membership exposure |
| Native definitions/documents, `TypedValueBag`, `EngineConfiguration`, `CollisionProfile` | Intentionally editable application data | Keep mutable |

## Characterization and implementation notes

The original indexed animation loop re-reads Count, so removing the current tile skips its
successor and callback additions can extend the same pass indefinitely. Advancement will
visit only registrations present at entry, retaining registration order. Removal adjusts
the current cursor and pass boundary. New/restarted registrations wait for the next pass;
no collection copy or allocation is required. Reentrant advancement is ignored. Callback
restart, stop, disposal or cycle reassignment ends that animator's current catch-up pass.

Sprite disposal must detach membership under the existing lock before invoking application
callbacks outside it. Movement uses a cached membership snapshot rebuilt under the lock only after membership
changes, keeping callbacks outside the lock without copying unchanged membership each update. Public Clear and
Remove remain deferred. Immediate removal is internal production rollback functionality,
also used by tests. Tests that inject null list entries will instead verify rejection at
registration; the corrupted-list premise is no longer reachable through supported operations.

Cycle rollback must restore prior canonical references, not playback clones. Disposal of
an old/replaced cycle or a playback clone must not unregister the current canonical cycle.
The registry remains owned by Cycle, without adding synchronization or another manager.
