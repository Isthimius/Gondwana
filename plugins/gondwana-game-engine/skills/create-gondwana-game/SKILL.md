---
name: create-gondwana-game
description: Builds or extends 2D/2.5D games, demos, samples, and gameplay features with the Gondwana C#/.NET game engine. Use when the user explicitly requests Gondwana, or when an installed Gondwana workflow is appropriate for a code-first C#/.NET 2D/2.5D game request and the user has not specified another engine. Also use for requests to make, create, scaffold, implement, port, or add a Gondwana game or game mechanic, including requests such as "make Pong with Gondwana", "create a C# platformer", or "add particles/collisions/input to my Gondwana game".
---

# Create a Gondwana Game

Use this skill for game-facing implementation with Gondwana.

The goal is not merely to produce plausible C# game code. Produce code that matches the **current Gondwana public API and intended architecture**.

## Establish authoritative context

Before substantial implementation:

1. If the Gondwana MCP tools are available, call `get_repository_info`.
2. Read `AGENTS.md` from the current public/default Gondwana source unless the user explicitly names another ref.
3. Read `docs/ai/README.md`.
4. Identify the applicable project type and inspect its current template in `Tooling/Gondwana.Templates/`.
5. Use that template as the baseline for project structure, dependencies, startup, hosting, lifecycle hooks, and rendering configuration.
6. Only after establishing the template baseline, identify and inspect the closest current demo in `Demos/` for relevant gameplay and subsystem patterns.
7. Search/read the source for the public types the implementation will use.
8. Search/read the relevant wiki pages for the intended mental model.

Do not invent an API because a similarly named method would be conventional in another game engine.

If live Gondwana repository access is unavailable, say that exact API verification is unavailable before relying on uncertain signatures.

## Start from the applicable template

For a new game or project, choose and use the existing template that matches the requested host:

- Shared game code and starter archive for all platforms: `Tooling/Gondwana.Templates/templates/Shared/`.
- Windows/WinForms: `Tooling/Gondwana.Templates/templates/gondwana-winforms/`.
- Cross-platform Avalonia desktop: `Tooling/Gondwana.Templates/templates/gondwana-avalonia/`.
- Blazor/WebAssembly: `Tooling/Gondwana.Templates/templates/gondwana-blazor/`.

Scaffold from the applicable template when the environment permits. Otherwise, reproduce that template's current files and conventions as the starting point. Preserve its project layout, package references, host/window composition, lifecycle hooks, and backbuffer setup unless the user's request requires a deliberate change.

The template creates one solution with a shared game library and one executable host. Keep game rules, input responses, scene setup and content in `Shared/`. Add any other requested hosts from the game root with `gondwana add winforms`, `gondwana add avalonia` or `gondwana add blazor`. Choose `--backbuffer gpu` for desktop hosts by default. Use `dotnet run --project <host-folder>` to start a specific host.

After the template establishes the project shell, use demos as references for the requested mechanics and subsystems. Adapt those patterns into the template-derived structure; do not use a demo's older or specialized startup structure in place of the current template baseline.

If the user is extending an existing game, preserve its chosen host and structure. Use the matching template as the current-conventions reference, then consult demos for the requested feature.

## Default to one Studio-editable archive

For every new game or playable demo, deliver **one `Shared/assets/<GameName>.gaf`** by default. Begin with the generated archive and its `Main.gscn` scene. Honor explicit alternatives. Preserve an existing project's content layout unless the user requests a migration. Skip the archive for small instructional snippets or purely procedural examples with no authored content.

1. Keep rules, input responses and procedural behavior in C#. Put editable content in native Studio definitions where applicable. Use `.gts` for tilesheets, `.gani` for animations and state machines, `.gspr` for sprite templates, `.gscn` for scenes and placements, `.gsnd` for sounds and `.gvid` for supported video.
2. Use the public Gondwana serializers and `AssetsFile` to populate the shared archive. Pack the definitions and media together. Keep stable keys and authoring references to entries in that same archive so Studio can open and save them without loose source files.
3. Have the game load the packed definitions and their dependencies at runtime. Let edits to authored values take effect without C# changes. Keep saves and scores separate. The game must run without Studio.
4. Keep the authoritative archive alongside gameplay code in the shared project for every host. Copy it to desktop output under `assets/` and stage a copy under Blazor `wwwroot/assets/` for download as needed. Never regenerate, overwrite or delete the source archive on build, clean, publish or startup.
5. On follow-up changes, read the existing archive first and edit only the requested members. Preserve unrelated Studio edits. See `Games/MazeChase/Shared/Content/MazeContent.cs` and the Maze Chase host projects for loading and staging examples.

## Choose the closest demo path

After choosing the template baseline, prefer the nearest working Gondwana demo for feature-specific guidance:

- Windows/WinForms behavior: inspect relevant Windows demos.
- Avalonia desktop behavior: inspect relevant Avalonia demos.
- Blazor/WebAssembly behavior: inspect relevant Blazor demos.
- Platforming/collision gameplay: inspect `Demos/Gondwana.Platformer/`.
- Ship movement/rotation/combat/HUD patterns: inspect `Demos/Gondwana.SpaceDuel/`.
- Particles: inspect `Demos/Gondwana.ParticleTest/`.
- Coordinate systems/projections: inspect `Demos/Gondwana.CoordinateTest/`.
- Small game structure: inspect current compact demos such as `Demos/Gondwana.Flappy/`.
- Widgets: inspect `Gondwana.Widgets/` and `Demos/WidgetsTest/`.

Do not copy a stale demo pattern without checking the engine API it calls.

## Implementation rules

- Use public Gondwana APIs in game code.
- Keep game-specific behavior in the game project.
- Add core-engine behavior only when the requested capability genuinely belongs in Gondwana.
- Preserve the code-first model; do not introduce an editor-owned workflow.
- Respect package boundaries between core, hosting, widgets, adapters, optional packages, tooling, and demos.
- Treat world, layer/grid, and screen coordinates as distinct spaces.
- Account for the intentionally different bitmap and GPU rendering paths when rendering/invalidation is relevant.
- Prefer straightforward sample code over abstraction created only to reduce a few repeated lines.

When the request reveals a missing engine capability, separate the proposed engine change from the game/demo code so the user can evaluate the architectural addition explicitly.

## Deliverables

For implementation requests, provide the smallest useful artifact that matches the user's workflow:

- focused code snippets for small changes,
- complete files for small self-contained examples,
- an apply-ready patch when modifying an existing repository,
- a runnable project for a new game. When it uses a GAF, include the archive, identify its source path and describe a Studio edit the user can try.

If the environment cannot produce the binary archive, supply a separate, one-time creation command or utility that refuses to overwrite an existing file. Clearly identify the missing artifact and any unverified steps.

Include tests when changing reusable engine behavior. Demo-only gameplay does not need to become a core test unless it exposes a reusable regression.

## Verification

Before claiming an implementation is correct:

1. verify the exact public types/members used,
2. check relevant tests,
3. check the applicable template first, then the closest demo,
4. account for lifecycle/ownership implications,
5. build/test when the environment permits it,
6. for packed content, check that references resolve within the archive. In a temporary copy of the project, change one authored value (for example, a frame duration), save, reopen and rebuild. Verify the change reaches each requested host and the build leaves the edited source archive intact. Use Studio where available or the public serializers for a headless check. Report which checks ran.

If verification cannot be performed, state what remains unverified rather than presenting guessed API usage as current Gondwana code.
