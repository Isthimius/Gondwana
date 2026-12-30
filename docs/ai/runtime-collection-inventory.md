# Runtime collection inventory

This inventory records collection encapsulation (base `291356a45`) and registry ownership
consolidation (base `df75ed157`). Current owners are listed below.
Runtime objects remain editable. Definition DTOs, configuration bags, collision profile
group names, image bytes and application-supplied geometry are editable data, not registries.
See the wiki pages for the public usage contract; this file records implementation routes.

## Owners and consumers

| Owner / collection | Previous exposure and mutation paths | Lifetime, ordering, synchronization and consumers | Selected boundary |
| --- | --- | --- | --- |
| `AnimationManager.AnimatingTiles` / `List<Tile>` | Public backing list; Animator start/stop and Tile disposal | Engine-thread membership, registration order; Engine, ProfilerWidget, Scene Viewer; simulation hot path | Private list, cached live read-only view; owner registration/removal and bounded advancement |
| `SpriteManager._spriteList` / `List<Sprite>` | Internal list; constructors, manager sweep, serializers and tests | Existing collection lock; registration order except intentional swap removal during sweep; movement/render queries; disposal events also detach composite children | Private list; count/contains; internal immediate removal for rollback; deferred public removal preserved |
| `AnimationManager._cycles` / `Dictionary<string,Cycle>` | Internal dictionary; constructor replacement, disposal, serializer rollback | Engine-thread registry, ordinal-ignore-case identities; GANI, provenance, Animator; owns canonical definitions, playback clones have independent state | Private dictionary; canonical lookup and conditional rollback inside AnimationManager; existing detached lists and playback lookup retained |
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
| `Scene` | Private scene-local layers; SceneManager owns global list/live wrapper; engine-thread access | Preserve semantics; cache repeatedly created inspection wrappers |
| `AssetsFile` | Private ZIP-entry dictionary; AssetManager owns registered archive list/live wrapper; factories and individual disposal remain | Manager caches global wrapper; detached archives and entry payloads retain their contracts |
| `TilesheetRegistry` | Private locked dictionary, detached names, immutable dictionary snapshots, disposal subscription | Keep unchanged |
| `AudioResourceManager` | Private concurrent dictionary, detached dictionary and keys; resource retention/disposal operations | Keep unchanged |
| `SvgResourceManager` | Private concurrent dictionary, detached dictionary; owner load/clear/dispose | Keep unchanged |
| `DirectDrawingManager` | Private concurrent dictionary, detached read-only/query snapshots; registration and disposal hooks | Keep unchanged |
| `FontManager` | Private dictionary, detached key array; owner replace/remove/dispose | Keep unchanged |
| `Timer` | TimerManager owns concurrent dictionary and detached ID arrays; Timer retains schedule/events | Instance-aware membership removal; clocks and pause unchanged |
| `ViewManager` | Private ordered list, real live wrapper, detached above/below ranges; owner add/clear | Cache live wrapper used in rendering |
| `CollisionGroupRegistry`, `CollisionProfileRegistry` | Private dictionaries, detached name arrays; define/lookup APIs; engine-thread access | Keep unchanged; profile `CollidesWith` is intentionally editable configuration |
| `NavigationProfileRegistry` | Scene-owned dictionary with case-insensitive names. `GetProfileNames()` returns a detached array. | Define or replace by name. Sprites resolve the profile per trip. |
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
AnimationManager now owns canonical registration and active membership, without adding synchronization.

## Registry ownership consolidation

| Previous owner | New owner / storage | Registration and unregistration | Enumeration / synchronization / lifetime |
| --- | --- | --- | --- |
| Scene | SceneManager / ordered List | Scene constructor (except Empty); Scene.Dispose | Cached live ReadOnlyCollection, detached IDs, engine-thread; Clear disposes scenes, which detach layers |
| Cycle | AnimationManager / ordinal-ignore-case Dictionary | Public Cycle constructor replaces by key; exact-instance disposal; serializer rollback restores originals | Detached canonical/key lists, playback clone lookup; engine-thread; ClearCycles disposes definitions |
| Tile | AnimationManager / ordered List and traversal cursors | Animator start/stop, Tile disposal | Cached live view; unchanged bounded traversal/reentry algorithm; engine-thread, no per-update copy |
| AssetsFile | AssetManager / ordered List | Default factories; individual disposal/failed-load cleanup | Cached live view; engine-thread; Clear disposes registered archives only; register:false stays detached |
| Timer | TimerManager / ConcurrentDictionary | Add (including replacement); ID removal and exact-instance disposal/expiration | Detached keys and dispatch snapshot; existing concurrent membership, callbacks outside locks; individual timing stays on Timer |
| Static RenderSurfaceHostRegistry | Singleton RenderSurfaceHostRegistry / locked List | Host construction/disposal | Cached read-only snapshot via Volatile; detached internal Snapshot; hosts externally owned |

EngineManagers exposes the same independent singletons at Scenes, Animations, Assets, Timers
and RenderSurfaces. Constructors, serializers, provenance and headless tools use direct singleton
access, not Engine.Instance. Existing managers are unchanged. Engine retains explicit dispatch
and cleanup order; EngineManagers is a property-only facade.

Consumer audit covers Core/provenance, configuration, host base, widgets, Scene Viewer/Studio,
Spot, tests and current wiki snippets. Other demos, adapters, CLI, MCP and importers either use
those shared paths or retained object factories/serializers and require no invocation changes.
No old global API facade remains. See [Migrating to Gondwana 2.7.0](../wiki/Migrating-to-Gondwana-2.7.0.md#migrating-global-static-apis) for the API mappings and supported factories.

Timer characterization first reproduced three failures: old-instance disposal removed a newer
registration, one-shot expiration removed a callback replacement, and a replaced repeating
instance continued catch-up. TimerManager now matches instances atomically during removal and
checks membership after callbacks. Callback-added registrations remain deferred by the existing
snapshot. Clock domains, pause realignment, duration validation and interval arithmetic remain.

Existing layer ownership is deliberate here: Scene.Dispose detaches layers without disposing
them. Retained layers still require caller disposal. Active registrations disappear through
layer/tile disposal and deferred sprite sweep, not an early global clear. Hosts and detached
archives remain outside Engine shutdown ownership.

Regression routes: RuntimeManagerOwnershipTests (cold isolated static state, facade identities,
mutable/duplicate scene IDs, archive views, engine cleanup), TimerRegistryOwnershipTests,
RuntimeCollectionAnimationTests, RuntimeCollectionEncapsulationTests, native definition suites,
AssetsFileRegistrationTests, RenderSurfaceHostSceneBindingTests and EngineInitializationTests.
Steady animation advancement and cached host snapshot reads retain zero-allocation tests;
sprite movement caching/locks are unchanged. Timer dispatch retains its dictionary snapshot and
expiration list allocations, adding membership checks but no callback locks or new copies.
