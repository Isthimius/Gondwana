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

After changing the sources, build and restart the game. Every build copies
packs.json (Copy Always) and stages the listed GAFs under assets/ beside the
executable. If you edit the output list directly and all the files are present,
restart the game to load that list. The next build replaces it.

Optional loose files
--------------------
Place your game assets (PNG sprites, audio files, fonts, etc.) in this folder.

In the host .csproj, register each file to copy to the output directory.

    <ItemGroup>
        <Content Include="assets\your-sprite.png">
            <CopyToOutputDirectory>Always</CopyToOutputDirectory>
        </Content>
    </ItemGroup>

Load the files in GameHost.cs with the appropriate manager.

    var assets = Path.Combine(AppContext.BaseDirectory, "assets");
    Engine.Managers.Tilesheets.LoadFromImageFile("name", Path.Combine(assets, "your-sprite.png"));
    Engine.Managers.Fonts.LoadFromFile("name", Path.Combine(assets, "your-font.ttf"));

Audio requires an explicitly selected compatible backend. Configure it in
GameHost.OnInitializing before loading sounds in LoadAssets.

    Engine.Managers.AudioResources.LoadFromFile("name", Path.Combine(assets, "your-audio.mp3"));

The backend must support file/byte sources. This cross-platform net10.0 template
has no default desktop audio backend. Gondwana.Audio.NAudio and Gondwana.Audio.Midi
require Windows targeting. The gondwana add audio and gondwana add midi commands
explain this limitation without changing the target or adding those packages.

See https://github.com/Isthimius/Gondwana/wiki for full documentation.
