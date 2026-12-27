Startup archives
----------------
All three hosts read Shared/assets/packs.json and load the listed GAFs in order.
Edit Shared/assets/Keepocaplypse.gaf in Gondwana Studio to change the Main scene.
Keep the game's GAF in the list, after any archives that supply assets it uses.

From the game directory, preview an install, then apply it with --commit.

    gondwana packs install ../Packs/Towers.gaf
    gondwana packs install ../Packs/Towers.gaf --commit

The CLI copies Towers.gaf to Shared/assets/packs/ and inserts packs/Towers.gaf
before Keepocaplypse.gaf. Only CLI installs include a SHA-256 hash to protect local
edits. For a manual entry, use just fileName, relative to Shared/assets/.

Build and restart the development server after adding archives, then reload
the page. Blazor links the shared files under the app-relative assets/ URL.
Keep those files in Shared/assets/ to avoid duplicate URLs in this folder.
Each build stages packs.json (Copy Always). Publish again to deploy changes
under wwwroot/assets/ in the published app.

Optional loose files
--------------------
Place additional browser files such as PNG images, fonts or audio in this
wwwroot/assets folder. The Blazor SDK includes them automatically.

For optional browser-only examples, edit GameHost.DownloadAssetsAsync in
GameHost.cs. Choose one of the following files outside the startup list.

- Uncomment "assets/spot_defaults.png" for the loose PNG example.
- Uncomment "assets/game.gaf" for the packed GAF example.

Use app-relative URLs, forward slashes, and exact filename case.
Do not include wwwroot in the URL or use a leading slash.

GameHost.LoadTilesheets contains the matching commented examples.
Choose one for the "bubble" tilesheet, or use distinct names for multiple sheets.
The GAF example expects an Image entry named spot_defaults.png.
Change filenames and frame dimensions for your own assets.

GameRenderSurface.razor awaits the downloads before host initialization.
Keep LoadAssets and LoadTilesheets synchronous.
Image streams and the sample GAF are disposed after synchronous image decoding.
If retaining an AssetsFile for later use, keep it alive and dispose it with the host.

Startup already displays loading/errors and cancels downloads on navigation.
The startup list downloads automatically. The examples above are optional.

For keyboard input, uncomment BlazorKey registrations in OnKeyboardAdapterInitialized.
The handler filters KeyAction.Pressed. UnhookEvents removes the subscription.
Click the game canvas if keyboard focus has moved elsewhere.

Audio may use Engine.Managers.AudioResources.LoadFromUri with "assets/theme.mp3".
Program.cs configures the browser backend. Call Play from a user gesture handler.
Browser autoplay policy and codec support still apply.
For fonts/data, download bytes and use stream decoding instead of filesystem APIs.

See https://github.com/Isthimius/Gondwana/blob/master/Gondwana.Blazor/README.md
