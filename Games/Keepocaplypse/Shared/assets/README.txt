Startup archives
----------------
Edit Keepocaplypse.gaf in Gondwana Studio to change the starter scene.
The hosts read packs.json and load each listed GAF once, in order.
Put each provider before the GAFs that use it. GameScene selects Main.

For a GAF you manage yourself, add an entry such as
    { "fileName": "Towers.gaf" }
to the packs array. Use the exact filename here or a path like packs/Towers.gaf.
No hash is needed for the game or for a file you add by hand.

From the game directory, preview an install, then apply it
    gondwana packs install ../Packs/Towers.gaf
    gondwana packs install ../Packs/Towers.gaf --commit

The CLI copies Towers.gaf into packs/ and inserts it before Keepocaplypse.gaf.
It records sha256 for its own copies so update and remove can detect edits.
Keep packs.json and the listed files together in source control.

A normal build copies packs.json and stages the listed GAFs. To test a
desktop build directly, change the files in its output assets folder and
restart the game. A later build can overwrite output-only changes.
Republish Blazor to deploy source changes.

Loose files
-----------
For PNGs, audio, fonts and other files loaded directly by your code, see
the README.txt in the platform's assets folder (wwwroot/assets for Blazor).
Keep loose files out of packs.json.
