# Gondwana Agent Guidance

This file is the repository-level entry point for coding agents and AI assistants working with Gondwana.

Gondwana is a code-first, cross-platform 2D and 2.5D game and rendering engine for C# and .NET 10. It is intentionally object-oriented rather than ECS-based, and its tooling is supplemental: Gondwana games remain ordinary .NET projects whose behavior is expressed in code.

For the AI-oriented repository map, documentation routes, and implementation workflow, start with [`docs/ai/README.md`](docs/ai/README.md).

## Before Making a Nontrivial Change

1. Read `docs/ai/README.md`.
2. Inspect the current implementation related to the request.
3. Inspect existing tests for the same subsystem or behavior.
4. Inspect the closest current demo or template when the task concerns public usage.
5. Consult the Gondwana wiki for the intended mental model and architectural explanation.
6. Prefer an existing Gondwana abstraction over introducing a parallel one.
7. Validate the result with the repository's normal build and test path.

Do not answer implementation questions from generic game-engine assumptions when the repository can establish the actual Gondwana behavior.

## Source-of-Truth Precedence

When sources disagree, use this order:

1. Current source code on the working branch
2. Current automated tests
3. Current project/build/workflow configuration
4. Repository-level documentation such as `README.md`
5. Gondwana wiki and generated API reference
6. `CHANGELOG.md`
7. `ROADMAP.md`, issues, discussions, and other forward-looking material

The wiki explains the intended model, but source and tests determine what the current branch actually does.

Do not treat a roadmap item, issue acceptance criterion, old changelog entry, or historical wiki wording as evidence that a feature currently exists.

If code and documentation materially disagree, preserve the current implementation unless the task explicitly calls for changing it, and identify the documentation drift.

## New Project Template Precedence

When creating a new Gondwana game or generating starter game code, **always begin with the current Gondwana New Project template**.

The New Project template is the canonical example of how a new Gondwana application should be initialized, structured, hosted, configured, and rendered. Unless the user explicitly requests otherwise, generated projects should follow the template's **GPU rendering path**.

Use the following precedence when determining how generated game code should be written:

1. **Current Gondwana source, public API, and tests** determine what behavior and APIs are valid.
2. **The current New Project template** determines the preferred structure, initialization pattern, host setup, rendering configuration, and baseline coding approach for newly generated games.
3. **Demo projects** may be consulted for feature-specific examples that are not demonstrated by the New Project template.
4. Demo-specific architecture, initialization, compatibility code, workarounds, experimental code, or historical patterns should **not** be copied into a newly generated project when the New Project template provides a current equivalent.

When consulting a demo, extract only the smallest feature-specific pattern needed and adapt it to the structure established by the New Project template.

Do not treat an existing demo as a better starting point merely because it is larger or implements more features.

### Rendering Default

For newly generated Gondwana projects:

* Default to the **GPU rendering path** used by the current New Project template.
* Use the bitmap/compatibility path only when the user explicitly requests it or when a required target or feature cannot use the GPU path.
* Do not infer that the bitmap path is preferred simply because an older demo uses it.

The goal is for generated code to resemble what a developer creating a new Gondwana project today would receive and write, rather than inheriting incidental patterns from demonstration projects.

### Game Asset Default

For a new game or playable demo, deliver **one Studio-editable `Shared/assets/<GameName>.gaf`** by default, even when the prompt says nothing about assets. Start with the generated shared project and its packed `Main.gscn`. Keep platform-specific startup in the host project and gameplay in `Shared/`.

- Keep gameplay rules and procedural behavior in C#. Use Gondwana's public serializers and `AssetsFile` to pack the applicable native definitions for tilesheets (`.gts`), animations and state machines (`.gani`), sprite templates (`.gspr`), scenes and placements (`.gscn`), sounds (`.gsnd`) and supported video (`.gvid`). Include the media and preserve the authoring references so Studio can resolve dependencies within the archive.
- Load those definitions at runtime so an edit in Studio changes the game without editing C#. Keep Studio optional and store saves and scores separately.
- Use the same source archive in `Shared/` for every host. Copy it to desktop output under `assets/` and stage it in Blazor `wwwroot/assets/` as needed. Build, clean, publish and game startup must never regenerate, overwrite or delete the source archive.
- Preserve manual edits on follow-up requests. Change only the requested entries or members. Verify that a representative edit to a copy survives save, reopen and rebuild and reaches the running game. See [Maze Chase](Games/MazeChase/Shared/README.md#edit-the-shipped-game-in-studio) for the content workflow.

Honor explicit user preferences and preserve existing projects' asset layouts unless asked to migrate. Small instructional snippets and purely procedural examples with no authored assets need no archive.

## Architectural Guardrails

Preserve these project-level principles unless the requested work intentionally changes them:

- **Code first.** Tooling assists development but does not own game behavior or project structure.
- **Object-oriented core.** Gondwana is not a mandatory Entity Component System.
- **World space first.** Gameplay state, movement, collisions, and scene logic operate in world coordinates; views and cameras transform that state for presentation.
- **Layered scenes.** `Scene`, `SceneLayer`, `View`, `Camera`, and `Viewport` have distinct responsibilities.
- **Adapters at the edges.** Platform-neutral behavior belongs in core/runtime packages; WinForms, Avalonia, and Blazor concerns belong in their adapter or hosting packages.
- **Explicit lifecycle.** Initialization, update, rendering, dispatch, and shutdown behavior should remain inspectable rather than hidden behind implicit magic.
- **Rendering strategies may differ by backbuffer.** CPU bitmap rendering uses dirty-region behavior where appropriate; GPU-backed rendering uses its own full-viewport path. Do not force architectural symmetry when the hardware paths intentionally differ.
- **Modular packages.** Avoid unnecessary dependencies between core, hosting, widgets, adapters, audio/input/video packages, tooling, and demos.
- **Predictable composition.** Ownership, draw order, timing, and invalidation should remain explicit and debuggable.

See the wiki's **Engine Architecture Overview** and the repository `README.md` for the public architectural description.

## Change Discipline

When modifying engine code:

- Follow naming, nullability, accessibility, and formatting patterns in neighboring code.
- Preserve public API behavior unless the task explicitly requires a breaking change.
- Keep platform-specific code out of `Gondwana/` unless the existing architecture already places that concern there.
- Prefer focused changes over broad refactors unrelated to the request.
- Add or update tests for behavior changes and regressions when practical.
- Search for serialization, cloning, caching, lifecycle, disposal, and event-order implications when changing stateful engine types.
- Check both CPU and GPU implications when touching rendering or invalidation.
- Check world-space, layer-space, and screen-space assumptions when touching coordinates, cameras, views, collisions, or input.
- Do not manually edit generated documentation output merely to make it agree with code.

## C# Formatting and Code Generation

Apply the following conventions to new and modified C# code, including engine code, tooling, demos, tests, templates, and generated game examples, whether they are written inside or outside this repository. Follow the root `.editorconfig` where supported; these instructions also cover formatting that an IDE cannot fully enforce.

- Write one statement per physical line. Never combine declarations, assignments, method calls, or other statements on one line. Semicolons within a `for` header are not separate statements for this purpose.
- Put the body of every control-flow statement (`if`, `else`, `for`, `foreach`, `while`, `do`, and similar constructs) on subsequent indented lines. Never put the body on the same line as its header.
- Use the existing Allman brace style for executable blocks when braces are present. Both opening and closing braces of a nonempty executable block must start on their own lines at the appropriate indentation, including blocks nested inside lambdas and anonymous methods. Never append a closing brace to the last executable statement (for example, `removed = true; }`). A closing brace may be followed by required enclosing-expression punctuation such as `},`, `});`, or `};`. Never keep a nonempty executable block on one line, including a single-statement `try`, `catch`, or `finally` body. Unbraced single-statement bodies remain permitted where appropriate; this is a layout rule, not a requirement to add braces.
- Prefer one empty line both before and after a complete control-flow statement, whether braced or unbraced, when adjacent to another statement at the same scope. Consecutive control-flow statements share a single separating blank line. Do not separate an `if` from its associated `else if` or `else`, a `try` from its `catch` or `finally`, or a `do` body from its terminating `while`. Do not add an otherwise unnecessary empty line immediately after an opening scope brace or before a closing scope brace.
- Auto-properties and other property declarations with only bodyless `get`, `set`, or `init` accessors should remain on a single line, including accessor accessibility modifiers and initializers. These accessors are not executable statements. Properties with executable accessor blocks must follow the standard multiline conventions. Single-line expression-bodied properties are also permitted.
- Do not collapse existing multiline executable statements or blocks to save vertical space. Keep formatting changes focused on the code being added or modified rather than reformatting unrelated files.

For example, prefer:

```csharp
var x = 1;
var y = 2;

if (x == 3)
    ExecuteMethod();

foreach (var item in items)
{
    Process(item);
}

ExecuteAlternative();
```

Compact bodyless property declarations are also preferred:

```csharp
public Scene Scene { get; private set; }
internal float X { get; set; } = 0;
public string Name { get; init; }
public bool IsActive { get; }
```

The blank lines around control-flow statements are intentional. The same conventions apply within exception handlers:

```csharp
try
{
    if (settings.TypeFilter is not null)
        throw new ArgumentException("Type filters are not supported.");

    var errors = ValidateContents(settings);

    foreach (var error in errors)
        Report(error);

    if (errors.Count == 0)
        ReportSuccess();

    return errors.Count == 0 ? 0 : 1;
}
catch (Exception ex)
{
    return ProjectCommand.Fail(ex);
}
```

Do not insert a blank line between the closing brace of `try` and its `catch`. Check generated code for these conventions before returning it, including when the formatter does not enforce them.

For optional local formatting cleanup, use [`Tooling/scripts/Format-Code.ps1`](Tooling/scripts/README.md#format-codeps1) with `-Files` for the specific files being changed. Use `-All` only for an explicitly requested repository-wide cleanup. This tool is not a substitute for generating properly formatted code in the first place and is not required by CI or developer setup.

## Demos and Game Boilerplate

When creating or changing sample game code:

- Treat `Demos/` and `Tooling/Gondwana.Templates/` as the primary examples of current public usage. The games in `Games/` use published Gondwana NuGet packages. Keep their engine dependencies package-based.
- Use public Gondwana APIs instead of reaching into engine internals just to make a sample work.
- Choose the closest demo for the requested mechanic rather than combining patterns indiscriminately.
- For Windows-focused examples, inspect the current WinForms hosting path and Windows demos.
- For cross-platform desktop examples, inspect Avalonia hosting.
- For browser examples, inspect the current Blazor/WebAssembly path.
- If a demo and engine API disagree, verify the current engine API and fix or avoid stale demo usage rather than copying it.

## Validation

The `master` CI workflow uses Release builds with Windows targeting enabled. Mirror it when practical:

```console
dotnet workload restore Gondwana.sln /p:EnableWindowsTargeting=true
dotnet restore Gondwana.sln --nologo /p:Configuration=Release /p:EnableWindowsTargeting=true
dotnet build Gondwana.sln --configuration Release --no-restore --nologo /p:EnableWindowsTargeting=true
dotnet test --configuration Release --no-build --no-restore --nologo /p:EnableWindowsTargeting=true Testing/Gondwana.Tests/Gondwana.Tests.csproj
```

For a small targeted change, running the relevant test subset first is fine, but the full `Gondwana.Tests` project is the baseline regression suite.

## Documentation

Human-facing documentation lives primarily in the public Gondwana wiki:

https://github.com/Isthimius/Gondwana/wiki

Generated API reference:

https://isthimius.github.io/Gondwana/api/ (stable). Current `master`: https://isthimius.github.io/Gondwana/api/latest/. Historical releases are available through the API version selector.

Use [`docs/ai/documentation-map.md`](docs/ai/documentation-map.md) to route a topic to the appropriate wiki section before searching blindly.
