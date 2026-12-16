# KDE Oxygen icon artwork

This directory contains selected Oxygen icons for Gondwana Studio and its
standalone editors.

Oxygen icons copyright KDE and the Oxygen contributors, licensed under the GNU
Lesser General Public License version 3 or later (LGPL-3.0-or-later).
See [COPYING](COPYING), [AUTHORS](AUTHORS), [LGPL v3](LGPL-3.0-or-later.txt)
and the incorporated [GPL v3](GPL-3.0-only.txt). Gondwana's original code remains MIT.

- Upstream project: https://develop.kde.org/frameworks/oxygen-icons/
- Upstream repository: https://github.com/KDE/oxygen-icons
- Notice and contributor files copied from upstream commit [6d28389](https://github.com/KDE/oxygen-icons/tree/6d2838930cea3aa757ea811d7c2b838f206ed64c).
- GPL v3 text: [SPDX license-list-data](https://github.com/spdx/license-list-data/blob/cc4fe1ac462bd3ad3c81a07234baf7d9541ee871/text/GPL-3.0-only.txt).

## Layout and import workflow

Each resolution has a separate folder: `8x8`, `16x16`, `22x22`, `24x24`, `32x32`, `48x48`, `64x64`, `128x128`, `256x256`.
The `source/` folder is reserved for corresponding editable artwork (SVG,
layered artwork where applicable, otherwise original PNG), following Oxygen's
COPYING clarification.

When importing an icon:

1. Identify the semantic command (for example Save, Paint or Rotate Left) and
   the upstream icon path and revision. Keep original filenames where practical.
2. Put the supplied transparent PNG in its actual native resolution folder.
   Add other native sizes only when supplied or obtained from the same artwork.
   Do not silently upscale a smaller image or assume all resolutions exist.
3. Retain corresponding source and record modifications or derived files.
4. Add the entry below, and reuse the artwork for the same command across
   Studio and the standalones. Different commands may share an icon when
   their meaning is equivalent.
5. Verify contrast on Dark, Dark Blue and Light and check the supported DPI
   sizes before replacing existing button artwork.

The project keeps these assets separate from the embedded Icons8 collection.
Build and publish copy this directory as loose content, excluding empty-folder
markers. The assigned file-operation and editing commands load loose Oxygen artwork through
the shared icon resolver, preferring exact or next-larger native sizes and using
the largest smaller native size when needed. The existing vector glyphs remain
fallbacks when the Oxygen artwork is absent. Other commands retain their
existing artwork until individually migrated.

## Theme and resolution overrides

The resolution directories directly under this folder are the common artwork
for every theme. Optional overrides live under `themes/Dark/`,
`themes/DarkBlue/` or `themes/Light/`, with the same nine resolution
directories and the same logical icon filename.

For example, a Light-only variant of Save at 32 pixels belongs in
`themes/Light/32x32/document-save.png`. Only add overrides that are needed;
there is no requirement to duplicate the common icon set. A different
upstream image may be assigned to the same logical filename; record its
original path, revision, corresponding source and any modifications below.

The shared resolver searches the active theme first: exact requested device
pixels, then the next larger available native size, then the largest smaller
size. Only when that theme has no matching icon at any size does it repeat
the search in the common directories. Thus a single theme-specific 32-pixel
image overrides the common image at every requested size for that theme.
No artwork from another theme is used. The original command glyph is the
final fallback if neither set has the icon. Native files are not resampled
on disk; the resolver returns a resized, independently owned bitmap.

Theme selection uses the current process-wide appearance (restart to apply
a changed preference). The size comes from the requesting control, including
DPI-aware toolbars; this does not change existing navigation or toolbar
layout settings.

## Imported artwork inventory

| Command | Upstream path and revision | Local files | Corresponding source / modifications |
| --- | --- | --- | --- |
| File operations — New | [actions/document-new.png and scalable sources](https://github.com/KDE/oxygen-icons/tree/6d2838930cea3aa757ea811d7c2b838f206ed64c) | `16x16/`, `22x22/`, `32x32/`, `48x48/` — `document-new.png` | `source/scalable/actions/document-new.svgz` and `source/scalable/actions/small/{16x16,22x22,48x48}/document-new.svgz`; unchanged upstream bytes |
| File operations — Open | [actions/document-open.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/document-open.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/` — `document-open.png` | `source/scalable/actions/small/{16x16,22x22,32x32,48x48}/document-open.svgz`; unchanged upstream bytes |
| File operations — Save | [actions/document-save.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/document-save.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/` — `document-save.png` | `source/scalable/actions/document-save.svgz` and `source/scalable/actions/small/{16x16,22x22,48x48}/document-save.svgz`; unchanged upstream bytes |
| File operations — Save All | [actions/document-save-all.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/document-save-all.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/` — `document-save-all.png` | `source/scalable/actions/document-save-all.svgz` and `source/scalable/actions/small/{16x16,22x22,48x48}/document-save-all.svgz`; unchanged upstream bytes |
| File operations — Save As | [actions/document-save-as.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/document-save-as.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/` — `document-save-as.png` | `source/scalable/actions/document-save-as.svgz` and `source/scalable/actions/small/{16x16,22x22,48x48}/document-save-as.svgz`; unchanged upstream bytes |
| File operations — Directory | [places/folder-activities.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/places/folder-activities.png) | `8x8/`, `16x16/`, `22x22/`, `32x32/`, `48x48/`, `128x128/`, `256x256/` — `folder-activities.png` | `source/scalable/places/folder-activities.svgz` and `source/scalable/places/small/{16x16,22x22,32x32,48x48,64x64}/folder-activities.svgz`; unchanged upstream bytes |
| Editing — Add | [actions/list-add.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/list-add.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/`, `128x128/` — `list-add.png` | `source/scalable/actions/` — base; small 16, 22, 32 SVGZ variants for `list-add`; unchanged upstream bytes |
| Editing — Remove | [actions/list-remove.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/list-remove.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/`, `64x64/`, `128x128/` — `list-remove.png` | `source/scalable/actions/` — small 16, 22, 32 SVGZ variants for `list-remove`; unchanged upstream bytes |
| Editing — Delete | [actions/edit-delete.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/edit-delete.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/` — `edit-delete.png` | `source/scalable/actions/` — base; small 22 SVGZ variants for `edit-delete`; unchanged upstream bytes |
| Editing — Duplicate | [actions/edit-copy.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/edit-copy.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/` — `edit-copy.png` | `source/scalable/actions/` — base; small 16, 22, 48 SVGZ variants for `edit-copy`; unchanged upstream bytes |
| Editing — Rename | [actions/document-edit.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/document-edit.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/`, `64x64/`, `128x128/` — `document-edit.png` | `source/scalable/actions/` — base; small 16, 22, 32, 48 SVGZ variants for `document-edit`; unchanged upstream bytes |
| Editing — Replace | [actions/edit-find-replace.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/edit-find-replace.png) | `16x16/`, `22x22/`, `32x32/` — `edit-find-replace.png` | `source/scalable/actions/` — small 16, 22, 32 SVGZ variants for `edit-find-replace`; unchanged upstream bytes |
| Editing — Prune | [actions/edit-clear.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/edit-clear.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/` — `edit-clear.png` | `source/scalable/actions/` — base; small 16, 22 SVGZ variants for `edit-clear`; unchanged upstream bytes |
| Editing — Undo (GSCN sprite placement reset) | [actions/edit-undo.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/edit-undo.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/` — `edit-undo.png` | `source/scalable/actions/edit-undo.svgz` and `source/scalable/actions/small/{16x16,22x22}/edit-undo.svgz`; unchanged upstream bytes |
| Editing — Apply | [actions/dialog-ok-apply.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/dialog-ok-apply.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/`, `64x64/`, `128x128/`, `256x256/` — `dialog-ok-apply.png` | `source/scalable/actions/` — base; small 16, 22 SVGZ variants for `dialog-ok-apply`; unchanged upstream bytes |
| Editing — Cancel | [actions/dialog-cancel.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/dialog-cancel.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/`, `64x64/`, `128x128/`, `256x256/` — `dialog-cancel.png` | `source/scalable/actions/` — base; small 16, 22 SVGZ variants for `dialog-cancel`; unchanged upstream bytes |
| Level Design — Select | [actions/edit-select.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/edit-select.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/` — `edit-select.png` | `source/scalable/actions/` — small 16, 22, 32, 48 SVGZ variants for `edit-select`; unchanged upstream bytes |
| Level Design — Paint | [actions/draw-brush.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/draw-brush.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/` — `draw-brush.png` | `source/scalable/actions/` — base; small 16, 22 SVGZ variants for `draw-brush`; unchanged upstream bytes |
| Level Design — Erase | [actions/draw-eraser.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/draw-eraser.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/` — `draw-eraser.png` | `source/scalable/actions/` — base; small 16, 22 SVGZ variants for `draw-eraser`; unchanged upstream bytes |
| Level Design — Fill | [actions/fill-color.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/fill-color.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/` — `fill-color.png` | `source/scalable/actions/` — base SVGZ variants for `fill-color`; unchanged upstream bytes |
| Level Design — Grid | [actions/view-grid.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/view-grid.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/` — `view-grid.png` | `source/scalable/actions/` — small 16, 22, 32, 48 SVGZ variants for `view-grid`; unchanged upstream bytes |
| Level Design — Properties | [actions/document-properties.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/document-properties.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/` — `document-properties.png` | `source/scalable/actions/` — base; small 16, 22 SVGZ variants for `document-properties`; unchanged upstream bytes |
| Tilesheets — Image | [actions/insert-image.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/insert-image.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/` — `insert-image.png` | `source/scalable/actions/insert-image.svgz` and small 16, 22 variants; unchanged upstream bytes |
| Tilesheets — Reload image | [actions/view-refresh.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/view-refresh.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/`, `64x64/`, `128x128/`, `256x256/` — `view-refresh.png` | `source/scalable/actions/view-refresh.svgz` and small 16, 22 variants; unchanged upstream bytes |
| Animations — Up | [actions/go-up.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/go-up.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/`, `64x64/`, `128x128/` — `go-up.png` | `source/scalable/actions/go-up.svgz`, `source/scalable/actions/small/16x16/go-up.svgz`, `source/scalable/actions/small/22x22/go-up.svgz`; unchanged upstream bytes |
| Animations — Down | [actions/go-down.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/go-down.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/`, `64x64/`, `128x128/` — `go-down.png` | `source/scalable/actions/go-down.svgz`, `source/scalable/actions/small/16x16/go-down.svgz`, `source/scalable/actions/small/22x22/go-down.svgz`; unchanged upstream bytes |
| Animations — Play | [actions/media-playback-start.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/media-playback-start.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/` — `media-playback-start.png` | `source/scalable/actions/media-playback-start.svgz`; unchanged upstream bytes |
| Animations — Pause | [actions/media-playback-pause.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/media-playback-pause.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/` — `media-playback-pause.png` | `source/scalable/actions/media-playback-pause.svgz`; unchanged upstream bytes |
| Animations — Restart | [actions/media-skip-backward.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/media-skip-backward.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/` — `media-skip-backward.png` | `source/scalable/actions/media-skip-backward.svgz`; unchanged upstream bytes |
| Animations — Step | [actions/media-skip-forward.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/32x32/actions/media-skip-forward.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/` — `media-skip-forward.png` | `source/scalable/actions/media-skip-forward.svgz`; unchanged upstream bytes |
| Consolidated — Stop | [actions/media-playback-stop.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/48x48/actions/media-playback-stop.png) | `16x16/`, `48x48/` — `media-playback-stop.png` | `source/scalable/actions/media-playback-stop.svgz`; unchanged upstream bytes |
| Consolidated — RotateLeft | [actions/object-rotate-left.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/48x48/actions/object-rotate-left.png) | `16x16/`, `48x48/` — `object-rotate-left.png` | `source/scalable/actions/small/16x16/object-rotate-left.svgz`; unchanged upstream bytes |
| Consolidated — RotateRight | [actions/object-rotate-right.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/48x48/actions/object-rotate-right.png) | `16x16/`, `48x48/` — `object-rotate-right.png` | `source/scalable/actions/small/16x16/object-rotate-right.svgz`; unchanged upstream bytes |
| Consolidated — FlipHorizontal | [actions/object-flip-horizontal.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/48x48/actions/object-flip-horizontal.png) | `16x16/`, `48x48/` — `object-flip-horizontal.png` | `source/scalable/actions/object-flip-horizontal.svgz`; unchanged upstream bytes |
| Consolidated — FlipVertical | [actions/object-flip-vertical.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/48x48/actions/object-flip-vertical.png) | `16x16/`, `48x48/` — `object-flip-vertical.png` | `source/scalable/actions/object-flip-vertical.svgz`; unchanged upstream bytes |
| Consolidated — Show | [actions/layer-visible-on.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/16x16/actions/layer-visible-on.png) | `16x16/` — `layer-visible-on.png` | `source/scalable/actions/layer-visible-on.svgz`; unchanged upstream bytes |
| Consolidated — Hide | [actions/layer-visible-off.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/16x16/actions/layer-visible-off.png) | `16x16/` — `layer-visible-off.png` | `source/scalable/actions/layer-visible-off.svgz`; unchanged upstream bytes |
| Consolidated — Drag | [actions/transform-move.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/48x48/actions/transform-move.png) | `16x16/`, `48x48/` — `transform-move.png` | `source/scalable/actions/transform-move.svgz`; unchanged upstream bytes |
| Consolidated — Color | [apps/preferences-desktop-color.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/48x48/apps/preferences-desktop-color.png) | `16x16/`, `48x48/` — `preferences-desktop-color.png` | `source/scalable/apps/preferences-desktop-color.svgz`; unchanged upstream bytes |
| Consolidated — Validate | [actions/preflight-verifier.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/48x48/actions/preflight-verifier.png) | `16x16/`, `48x48/` — `preflight-verifier.png` | `source/scalable/actions/small/16x16/preflight-verifier.svgz`, `source/scalable/actions/small/22x22/preflight-verifier.svgz`, `source/scalable/actions/small/48x48/preflight-verifier.svgz`; unchanged upstream bytes |
| Consolidated — Analyze | [actions/edit-find.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/48x48/actions/edit-find.png) | `16x16/`, `48x48/` — `edit-find.png` | `source/scalable/actions/edit-find.svgz`; unchanged upstream bytes |
| Consolidated — Dependencies | [actions/view-list-tree.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/48x48/actions/view-list-tree.png) | `16x16/`, `48x48/` — `view-list-tree.png` | `source/scalable/actions/view-list-tree.svgz`; unchanged upstream bytes |
| Consolidated — Reference | [emblems/emblem-symbolic-link.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/22x22/emblems/emblem-symbolic-link.png) | `16x16/`, `22x22/` — `emblem-symbolic-link.png` | `source/scalable/emblems/emblem-symbolic-link.svgz`; unchanged upstream bytes |
| Consolidated — Warning | [status/dialog-warning.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/48x48/status/dialog-warning.png) | `16x16/`, `48x48/` — `dialog-warning.png` | `source/scalable/status/dialog-warning.svgz`; unchanged upstream bytes |
| Consolidated — Plugin | [apps/preferences-plugin.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/48x48/apps/preferences-plugin.png) | `16x16/`, `48x48/` — `preferences-plugin.png` | `source/scalable/apps/preferences-plugin.svgz`; unchanged upstream bytes |
| Consolidated — Install | [actions/archive-insert.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/48x48/actions/archive-insert.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/` — `archive-insert.png` | `source/scalable/actions/small/{16x16,22x22,32x32,48x48}/archive-insert.svgz`; unchanged upstream bytes |
| Consolidated — Uninstall | [actions/archive-remove.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/48x48/actions/archive-remove.png) | `16x16/`, `22x22/`, `32x32/`, `48x48/` — `archive-remove.png` | `source/scalable/actions/small/{16x16,22x22,32x32,48x48}/archive-remove.svgz`; unchanged upstream bytes |
| GANI state machine | [actions/system-run.png](https://github.com/KDE/oxygen-icons/blob/6d2838930cea3aa757ea811d7c2b838f206ed64c/48x48/actions/system-run.png) | `16x16/`, `48x48/` — `system-run.png` | `source/scalable/actions/system-run.svgz`, `source/scalable/actions/small/16x16/system-run.svgz`; unchanged upstream bytes |

Rectangle Erase, Rectangle Paint, Layers and Export reuse existing Icons8 artwork via the shared resolver. Import and Move use the owner-supplied Icons8 PNGs documented in the [Icons8 inventory](../icons8/README.md). No artwork decisions remain deferred.
