# TextBlock behavior findings from the partial-file extraction

These behaviors were reproduced on `c37a81992` before extracting `TextBlock.Layout.cs`
and `TextBlock.Reveal.cs`. PR 5 preserves them. The proposed fixes below are separate
follow-up work, not changes made by this refactor. Tests describing these defects are
characterization records; update their expectations when an intentional fix is made.

## Returning world-space text to zoom 1 reuses the previous layout

Reproduction: draw a scene-layer `TextBlock` at zoom 1, then zoom 2, then zoom 1 again,
without changing its text, font, or layout settings. `LineHeight` after the last draw
remains the zoom-2 value. Calling `SetText` with the same content before drawing restores
the zoom-1 layout. View-space text does not exhibit this scaling issue.

Cause: drawing rebuilds layout when `_layoutDirty` is true or the current zoom is not 1.
It does not invalidate the cache when returning from another zoom to 1.

Suggested fix: include effective text scale in layout-cache validity and invalidate on
scale transitions. Verify both wrapping and line height across zoom changes.

Characterization: `ZoomRebuildsWorldLayoutAndReturningToOneRetainsTheExistingCache`.

## Drawing can stop shrinking one step above the minimum font size

Reproduction: use text `W`, bounds 100 by 1, font size 20, and minimum size 10. Draw once.
The measured line height corresponds to size 11. `MeasureMaximumVerticalScrollOffsetPx`
instead reaches size 10; drawing again returns to the size-11 line height.

Cause: the draw-time loop decrements its local size to the minimum and breaks before
applying that size to the paint and rebuilding layout. The measurement loop continues
and rebuilds at the minimum.

Suggested fix: apply and lay out the minimum size before exiting the draw-time loop.
Check paint size, line metrics, and the next cached draw together.

Characterization: `AutoShrinkDrawStopsAboveMinimumWhileMeasurementReachesMinimum`.

## Replacing text during word reveal leaves stale word boundaries

Reproduction: set `one two`, start word reveal at 16 words/second, warm up, and advance
by 1/16 second to reveal `one `. Set the text to `x`, perform the new warm-up update,
then advance another 1/16 second. The update throws `IndexOutOfRangeException`.

Cause: `SetText` resets the reveal timer and character target but keeps the word indexes
built from the previous string. The next word step indexes the replacement text using
an old boundary, including when punctuation pauses are disabled.

Suggested fix: rebuild word boundaries when active word-reveal content changes, with
an explicit policy for retaining or resetting progress. Check shorter and longer
replacements, whitespace-only text, and event order.

Characterization: `ReplacingWordRevealTextRetainsOriginalBoundaries`.

## Character reveal does not account for discarded line separators

Reproduction: use `WW WW` in a width that wraps it into `WW` and `WW`, or use `WW\nWW`.
Set the manual reveal count to 3. Rendering shows `WW` on the first line and `W` on the
second, although the third raw character is the space or newline.

Cause: visible-line selection consumes lengths of the already-formatted lines. Spaces
discarded by wrapping and explicit newline characters are absent from those lengths.

Suggested fix: retain source offsets for laid-out text and translate the raw reveal
count to visible portions of each line. Keep this separate from Unicode shaping work.

Characterization: `ManualRevealCountsLaidOutCharactersAcrossLines`.
