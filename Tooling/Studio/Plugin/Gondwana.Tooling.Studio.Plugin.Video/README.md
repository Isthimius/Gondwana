# Video editor

Build the solution to install the Video package in Studio. Choose **File → New → Video / GVID** or open a loose .gvid. The same project also runs independently as Gondwana.Tooling.Studio.Plugin.Video.exe and accepts a document path.

* Select a definition in Videos to edit its key in Properties. Use **+ Definition** to group related clips.
* **Browse…** adds one or more loose videos. **+ Clip** adds a blank resource. Set SourceKind to PackedAsset and enter AssetsFilePath and AssetEntryName for a Video entry in an unencrypted GAF, or choose Uri and set SourceUri. Use only trusted media.
* Set Volume (0–1), PlaybackSpeed (positive) and IsLooping. Press **Play** to load the selected clip. Scrubbing, muting and preview volume are temporary. Selection changes stop playback.
* Save writes metadata only. Relative paths are resolved against the original document folder (working directory for new files) for the editing session and rebased in the saved copy. Reopen the copy to author relative to its folder.

Studio watches local media inputs. The standalone window supports open, save, save as, undo and redo. Protected archive preview and editing a GVID stored inside a GAF are outside this first version.
