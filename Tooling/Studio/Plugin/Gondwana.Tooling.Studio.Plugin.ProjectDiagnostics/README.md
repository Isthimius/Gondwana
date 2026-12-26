# Project Diagnostics — Studio plugin reference

Project Diagnostics is an optional, read-only tool for the active Studio working
directory. It discovers `.gaf`, `.gts`, `.gani`, `.gsnd`, `.gscn`, and `.gspr`
files, shows load status and explicit references, and reports load, validation,
missing-file, malformed-path, and missing packed-entry problems.

This is cross-cutting project inspection, so it belongs in a removable plugin.
Studio's six authoring editors remain built in. Removing this plugin does not
remove any editing functionality or prevent Studio from starting.

## Build and run

On Windows, from the repository root:

```console
dotnet build Tooling/Studio/Plugin/Gondwana.Tooling.Studio.Plugin.ProjectDiagnostics -c Release
dotnet run --project Tooling/Studio/Gondwana.Tooling.Studio.WinForms -c Release --no-build
```

The plugin targets only `net10.0-windows`, matching the current WinForms contract.
Building the plugin (including through `Gondwana.sln`) builds Studio and copies
the manifest, plugin DLL, and `.deps.json` to the matching Studio output's
`plugins/ProjectDiagnostics/` directory. For the
default Release build this is:

```text
Tooling/Studio/Gondwana.Tooling.Studio.WinForms/bin/Release/net10.0-windows/plugins/ProjectDiagnostics/
  plugin.json
  Gondwana.Tooling.Studio.Plugin.ProjectDiagnostics.dll
  Gondwana.Tooling.Studio.Plugin.ProjectDiagnostics.deps.json
```

The configurations must match. A Release plugin is not discovered by a Debug
Studio because each application output has its own `plugins/` directory. For a
normal Visual Studio/F5 or default `dotnet run` session, build the Debug plugin:

```console
dotnet build Tooling/Studio/Plugin/Gondwana.Tooling.Studio.Plugin.ProjectDiagnostics -c Debug
dotnet run --project Tooling/Studio/Gondwana.Tooling.Studio.WinForms -c Debug --no-build
```

An empty **Plugins** menu means that this Studio executable discovered no menu-
contributing plugin. Confirm that its own output directory contains
`plugins/ProjectDiagnostics/Gondwana.Tooling.Studio.Plugin.ProjectDiagnostics.dll`, then restart
Studio; discovery occurs only at startup.

Studio itself has no reference to this project. Building only Studio leaves
plugin deployment unchanged; build the plugin again after editing it. Close
Studio before rebuilding a loaded DLL. Users should disable this bundled plugin
in Plugin Manager; its package is maintained by the Studio distribution/build process.

The project is intentionally not a NuGet package. For a separately published
Studio distribution, copy the complete `ProjectDiagnostics` package directory
beneath that application's `plugins/` directory.

## What is checked

| Source | Explicit references inspected |
| --- | --- |
| GANI | `TilesheetSources` and `AnimationSources` for loose GTS/GANI files or typed GAF entries |
| GSCN | `SpriteSources`, `TilesheetSources` and `AnimationSources`: GTS/GANI or packed entries |
| GSPR | GTS and GANI template sources, loose or packed |
| GTS | `Image.FilePath` or `Image.AssetsFilePath` / `AssetEntryName` |
| GSND | Loose media, GAF audio entries, and media URI syntax via the public validator |
| GAF | Archive structure and typed keys, plus offline validation for declared packs |

Paths are resolved relative to the containing definition file, matching the
authoring document models. Serialized load provenance is not treated as a
dependency. Runtime tilesheet names, animation keys, and scene IDs are not guessed into filenames. GSCN sprite sources identify exact template members in loose or packed GSPR documents.

The scanner uses the public `*DefinitionSerializer.Load` and
`*DefinitionValidator.Validate` APIs. Successful parsing and validation are
distinct: a loaded file can still have validation problems. GAF uses
`AssetsFile.ValidateStructure` to read typed keys without opening media.
An ordinary encrypted GAF needs no password for this structure-only check.
Packed references reuse a typed entry index per archive. Missing
entries and unreadable packages become problems. The scanner never prompts for
passwords.

A root `gondwana.pack.json` entry of type `Misc` opts a GAF into the shared
`AssetPackValidator` checks, including packed definitions and exact sibling
`<pack-id>.gaf` providers. Expand the pack to inspect resolved providers.
A single directory scan reuses saved providers while validating each pack
against its own declared dependencies. Rescan to pick up changes.
The Problems list distinguishes validation warnings from errors. Ordinary
GAFs keep their structure-only checks. The scanner never fetches URIs.
Both relative and absolute audio URIs are supported by the current model.
An existing loose reference is checked
for existence; its target is parsed separately if discovered under the root.

Scans skip `bin`, `obj`, `.git`, `.vs`, `node_modules`, and filesystem links or
junctions. Enumeration errors become source-specific problems. No watcher,
runtime registry, game loop, editor internals, or alternate JSON parser is used.

## Plugin anatomy

Start with [ProjectDiagnosticsPlugin.cs](ProjectDiagnosticsPlugin.cs). It has a
public parameterless constructor and implements
`Gondwana.Tooling.Studio.WinForms.Extensibility.IStudioPlugin`, which extends
the framework-neutral Core interface.

- `Name` identifies the panel and plugin in Studio.
- `CreatePanel` contributes a `Control`. Studio owns its dock container,
  recursively applies the dark theme, and disposes the control at shutdown.
  `View` can restore the hidden panel. Hiding a panel does not unload a plugin.
- `CreateMenuItem` contributes a root **Project Diagnostics** item with
  **Rescan**, under Studio's existing **Plugins** menu.
- `OnProjectOpened` receives the working-directory path, cancels old work, and
  starts a fresh scan. These callbacks identify a content directory.
- `OnProjectClosed` cancels the current task, forgets the directory, and clears
  displayed results. Studio calls it before switching directories and on shutdown.

[ProjectDiagnosticsScanner.cs](ProjectDiagnosticsScanner.cs) is independent of
WinForms controls. It returns snapshots containing paths, status and diagnostics;
it retains no loaded models or archive handles. Public engine APIs suffice; this
plugin introduces no new engine API or `InternalsVisibleTo` access.

[ProjectDiagnosticsPanel.cs](ProjectDiagnosticsPanel.cs) owns presentation and a
small WinForms timer. Scanning runs through `Task.Run`. The timer observes the
current task on the UI thread, so workers never access controls, including before
the panel has a window handle. Rescan immediately clears the old result and
replaces the task reference. Completion from a cancelled, superseded scan cannot
repopulate the panel. Cancellation is checked between filesystem operations;
an in-flight synchronous serializer/archive call may finish before cancellation.
Closing never waits on that call. Panel disposal stops the timer and cancels work.

Keep lifecycle callbacks short and handle errors in worker tasks: the host only
catches synchronous lifecycle exceptions. The reference plugin reports scan
failures in its panel and observes abandoned task faults through `Trace`.

## Discovery and dependency identity

At startup the host discovers manifest-based packages.
This package has no private libraries: Studio supplies its engine and contract
dependencies. Its `plugin.json` declares schema 1, contract 2, and a package
SemVer version independent of the engine release.

See [Studio plugin packages](../../../../docs/wiki/Studio-Plugin-Packages.md) for the
manifest schema, shared/private dependency rules, duplicate precedence,
read-only discovery snapshots, failure handling and manual package deployment.
Load contexts provide dependency isolation, not a security sandbox; install only
trusted plugins. Plugin Manager supports reviewed local package operations for third-party packages; there is no hot reload.

## Minimal plugin

Create a non-packable `net10.0-windows` class library with `UseWindowsForms=true`
and a reference to the current Studio WinForms project/assembly. The current
interface signatures are:

```csharp
using System.Windows.Forms;
using Gondwana.Tooling.Studio.WinForms.Extensibility;

public sealed class ExamplePlugin : IStudioPlugin
{
    public string Name => "Example";

    public void OnProjectOpened(string projectPath) { }
    public void OnProjectClosed() { }
    public Control? CreatePanel() => null;
    public ToolStripMenuItem? CreateMenuItem() => null;
}
```

Create a package directory containing its DLL and `plugin.json` beneath Studio's
`plugins/` directory, then restart Studio.
Use this project's plugin, scanner and panel as the full working example.

## Tests and intentional limits

```console
dotnet test Testing/Gondwana.Tooling.Studio.WinForms.Tests -c Release
```

The existing Windows CI job runs scanner tests without UI automation, plus STA
integration tests for lifecycle, menu, panel, real DLL discovery, and contract
identity. Existing Studio composition tests continue to cover built-in editors
with plugin loading disabled. The solution also builds on non-Windows CI with
Windows targeting; WinForms tests execute only in the Windows job.

Future work may include incremental scanning, packed-definition traversal,
password handling, and richer navigation. Filesystem
watching, editing, runtime semantic validation, and a dependency graph visualizer
are deliberately outside this first plugin.

## Studio distribution and Plugin Manager

This is a bundled Studio plugin. Plugin Manager protects its manifest ID and
standard deployment folder from installation, updating and uninstallation. Use
**Plugins > Manage Plugins…** to inspect diagnostics or disable it for the next
startup. The Studio build/release process deploys its package; changes to the
Studio distribution must happen while all Studio instances are closed.

Third-party plugins can use the documented [local ZIP/directory package workflow](../../../../docs/wiki/Studio-Plugin-Packages.md), including reviewed updates, pending
removal and startup rollback. Activation preferences survive removal/reinstallation.
