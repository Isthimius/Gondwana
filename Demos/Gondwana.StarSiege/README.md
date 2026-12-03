# Star Siege

An original Galaga-inspired, vertically scrolling shoot-'em-up using Gondwana's GPU WinForms host. The game has a complete single mission: five escalating enemy waves followed by the Dreadnought boss, with victory, defeat, scoring and replay.

Run from the repository root on Windows:

    dotnet run --project Demos/Gondwana.StarSiege/Gondwana.StarSiege.csproj

## Controls

- WASD or arrows: move freely within the playfield (diagonal movement is normalized).
- Space: launch / hold to fire twin cannons.
- P: pause or resume.
- R: restart the mission.
- Escape: close the window.

## Engine features demonstrated

- A procedural SkiaSharp sprite atlas, ordinary managed Gondwana sprites, and an orthogonal scene layer.
- Fixed logical resolution, GPU-backed rendering, and simulation-delta movement.
- ParticleSurface emitters for a two-speed starfield and Burst for engine trails, hits, explosions and shield impacts.
- CompositeSprite: the Dreadnought consists of the central reactor, two gun turrets and two outer modules. The whole ship moves by CompositeSprite.Translate in grid coordinates; each part has its own hit radius and health. Destroy the four modules to disable the reactor shield, then destroy the reactor.
- Game-local circle collision checks, independent enemy/shot lifecycles, invulnerable respawns and TextBlock HUD.

Waves progress when all ships have been destroyed or have passed offscreen. Survive the mission, destroy the boss and earn the victory bonus. The game generates all graphics at runtime; no external asset downloads are required.

## Manual verification

Build and start the demo. Verify all eight movement directions, held fire, pause/resume, enemy wave progression, loss of a life and invulnerability, restart from each state, and the boss's independent module destruction and exposed-core phase. Verify that victory and defeat can both be replayed and that the window closes cleanly.
