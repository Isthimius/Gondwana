# TextBlock behavior findings from the partial-file extraction

These behaviors were reproduced on `c37a81992` before extracting `TextBlock.Layout.cs`
and `TextBlock.Reveal.cs`. PR 5 preserved them. All four are now resolved by the subsequent
TextBlock bug-fix change. The reproductions below describe the former behavior; the tests
now assert the corrected behavior.

## Returning world-space text to zoom 1 reuses the previous layout

Reproduction: draw a scene-layer `TextBlock` at zoom 1, then zoom 2, then zoom 1 again,
without changing its text, font, or layout settings. `LineHeight` after the last draw
remains the zoom-2 value. Calling `SetText` with the same content before drawing restores
the zoom-1 layout. View-space text does not exhibit this scaling issue.

Cause: drawing rebuilds layout when `_layoutDirty` is true or the current zoom is not 1.
It does not invalidate the cache when returning from another zoom to 1.

Resolution: draw-cache validity includes scaled requested/minimum font sizes, available
width and height, line spacing, and maximum lines, alongside explicit layout invalidation.
Returning to native zoom rebuilds both wrapping and line metrics. Unchanged draws reuse
the final shrunken layout and restore its paint size without repeating the shrink pass.

Regression: `ZoomRebuildsWorldLayoutAndReturningToOneRestoresNativeMetrics`.

## Drawing can stop shrinking one step above the minimum font size

Reproduction: use text `W`, bounds 100 by 1, font size 20, and minimum size 10. Draw once.
The measured line height corresponds to size 11. `MeasureMaximumVerticalScrollOffsetPx`
instead reaches size 10; drawing again returns to the size-11 line height.

Cause: the draw-time loop decrements its local size to the minimum and breaks before
applying that size to the paint and rebuilding layout. The measurement loop continues
and rebuilds at the minimum.

Resolution: the draw-time loop applies and lays out the minimum size before exiting.
Cache validation also keeps paint size and line metrics consistent on subsequent draws.

Regression: `AutoShrinkDrawAndMeasurementBothReachMinimum`.

## Replacing text during word reveal leaves stale word boundaries

Reproduction: set `one two`, start word reveal at 16 words/second, warm up, and advance
by 1/16 second to reveal `one `. Set the text to `x`, perform the new warm-up update,
then advance another 1/16 second. The update throws `IndexOutOfRangeException`.

Cause: `SetText` resets the reveal timer and character target but keeps the word indexes
built from the previous string. The next word step indexes the replacement text using
an old boundary, including when punctuation pauses are disabled.

Resolution: text replacement rebuilds word boundaries while retaining the visible raw
character count, clamped to the new length. The next word step advances to the first
boundary beyond that count. Rate and punctuation settings are preserved, accumulated time
is reset, and the next update warms up without advancing. Replacement raises no events
itself. Empty or fully revealed replacements complete on the next progressing update.
Completion also checks that a reveal callback has not replaced or restarted the animation.

Regression: `ReplacingWordRevealTextRebuildsBoundariesAndCompletesSafely`.

## Character reveal does not account for discarded line separators

Reproduction: use `WW WW` in a width that wraps it into `WW` and `WW`, or use `WW\nWW`.
Set the manual reveal count to 3. Rendering shows `WW` on the first line and `W` on the
second, although the third raw character is the space or newline.

Cause: visible-line selection consumes lengths of the already-formatted lines. Spaces
discarded by wrapping and explicit newline characters are absent from those lengths.

Resolution: each laid-out line retains its raw-text starting offset. Visible portions
are selected using those offsets, including discarded wrap spaces and both characters
of a CRLF separator. Existing wrapping and UTF-16 character-count semantics remain intact.

Regression: `ManualRevealCountsOriginalCharactersAcrossLines`.
