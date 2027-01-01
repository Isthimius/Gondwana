## Gondwana Wiki

🔎 [Search the Gondwana Wiki](https://github.com/search?q=repo%3AIsthimius%2FGondwana&type=wikis)

### Introduction
- [[Home]]
- [[Migrating to Gondwana 2.7.0|Migrating-to-Gondwana-2.7.0]]
- [[Make Your First Game in 30 Minutes]]
- [[Engine Architecture Overview]]
- [[Architecture Diagrams]]
- [[Game Hosts and Application Startup]]
- [[Gondwana Engine Lifecycle]]
- [[Gondwana CLI Cheatsheet]]
- [[Using Gondwana with ChatGPT and Codex]]

<details>
<summary><strong>Core Concepts</strong></summary>

- [[Asset Pipeline]]
- [[Assets Files]]
- [[Reference Relocation]]
- [[Tilesheets]]
  - [[.gts Files|GTS-Files]]
- [[Scenes and SceneLayers]]
  - [[.gscn Files|GSCN-Files]]
  - [[Tiles and Tile-Based SceneLayers]]
  - [[SceneLayer Wrapping]]
  - [[Coordinate Spaces]]
  - [[Coordinate Systems]]
- [[Sprites]]
  - [[SpriteTemplate]]
  - [[.gspr Files|GSPR-Files]]
- [[Views, Cameras, and Viewports]]
  - [[Parallax and Multi-View Rendering]]
  - [[Using Views and Cameras]]
- [[DirectDrawing]]
  - [[Particles]]
  - [[ImageInstanceLayer]]
  - [[Direct Lighting and Darkness]]
- [[Game State Files]]
- [[Logging]]

</details>

<details>
<summary><strong>Systems</strong></summary>

- [[Tile Animation]]
  - [[Animations & State Machines (.gani)|GANI-Files]]
- [[Pathfinding]]
  - [[Navigation Profiles]]
- [[Movement and Controllers]]
  - [[Moving Sprites and Direct Drawings]]
- [[Input Handling]]
  - [[Understanding Gondwana Input]]
    - [[Keyboard Input Quick Start]]
    - [[Mouse Input Quick Start]]
    - [[Gamepad Input Quick Start]]
    - [[Touch Input Quick Start]]
- [[Collision Detection]]
  - [[Collision Groups and Profiles]]
- [[Audio]]
  - [[.gsnd Files|GSND-Files]]
  - [[NAudio|Audio---NAudio]]
  - [[Browser Audio|Audio---Browser-Audio]]
- [[Timers and Engine Timing]]
- [[Using the Effects System]]
- [[Engine Configuration]]
  - [[Configuration Settings]]

</details>

<details>
<summary><strong>Rendering</strong></summary>

- [[Rendering Order and Z-Order]]
- [[Backbuffers]]
  - [[Dirty Regions and Refresh Queues]]
- [[Rendering Pipeline]]
  - [[GL Rendering Path]]
  - [[WebGL Rendering Path]]
  - [[Bitmap Rendering Path]]

</details>

<details>
<summary><strong>Widgets</strong></summary>

- [[Widgets Overview]]
- [[Creating Your Own Custom Widget]]

- <strong>Controls</strong>
  - [[ButtonWidget|Widgets---ButtonWidget]]
  - [[CheckBoxWidget|Widgets---CheckBoxWidget]]
  - [[ComboBoxWidget|Widgets---ComboBoxWidget]]
  - [[HyperlinkWidget|Widgets---HyperlinkWidget]]
  - [[LabelWidget|Widgets---LabelWidget]]
  - [[ListBoxWidget|Widgets---ListBoxWidget]]
  - [[PanelWidget|Widgets---PanelWidget]]
  - [[ProgressBarWidget|Widgets---ProgressBarWidget]]
  - [[RadioButtonWidget|Widgets---RadioButtonWidget]]
  - [[TabControlWidget|Widgets---TabControlWidget]]
  - [[TextBoxWidget|Widgets---TextBoxWidget]]

- <strong>Dialogs</strong>
  - [[AboutBox|Widgets---AboutBox]]
  - [[ConversationBox|Widgets---ConversationBox]]
  - [[DialogBox|Widgets---DialogBox]] — base class for custom dialogs

- <strong>HUD</strong>
  - [[HealthBarWidget|Widgets---HealthBarWidget]]
  - [[NameTagWidget|Widgets---NameTagWidget]]
  - [[ProfilerWidget|Widgets---ProfilerWidget]]

- <strong>Layout</strong>
  - [[StackPanelWidget|Widgets---StackPanelWidget]]

- <strong>Menus</strong>
  - [[MenuBarWidget|Widgets---MenuBarWidget]]

- <strong>Overlays</strong>
  - [[PopupWidget|Widgets---PopupWidget]]
  - [[SplashScreen|Widgets---SplashScreen]]
  - [[ToastWidget|Widgets---ToastWidget]]
  - [[TooltipWidget|Widgets---TooltipWidget]]

</details>


<details>
<summary><strong>Studio & Desktop Tools</strong></summary>

- [[Studio & Desktop Tools|Studio-and-Desktop-Tools]]
- [[Gondwana Studio]]
  - [[Navigation in Studio]]
  - [[Studio Plugin Packages]]
- [[Standalone Desktop Tools]]
  - [Scene Viewer](Standalone-Desktop-Tools#scene-viewer)
- <strong>Content Editors</strong>
  - [[GAF / ZIP|Assets Files]]
  - [[GTS|GTS-Files]]
  - [[GANI — Animations & State Machines|GANI-Files]]
  - [[GSND|GSND-Files]]
  - [[GSCN|GSCN-Files]]
  - [[GSPR|GSPR-Files]]
  - [GVID — Video plugin](Gondwana-Studio#video-editor)
- [[External Asset Importing]]

</details>

<details>
<summary><strong>Advanced Topics</strong></summary>

- [[Native Content Serialization]]
- [[Understanding Skia Rendering in Gondwana]]
- [[Custom Platform Adapters and Render Surfaces]]
- [[Performance Tuning]]
- [[Debugging and Instrumentation]]
- [[Runtime Telemetry]]
- [[Adding a New Deployable Project]]
- [[How to Release Gondwana]]
- [[GitHub Automation and Workflows]]
- [[Tooling Scripts]]
- [[Gondwana MCP Service|Gondwana MCP Service — Setup, Deployment, and Maintenance Guide]]

</details>

### Reference
- [API Reference (stable)](https://isthimius.github.io/Gondwana/api/)
- [API Reference (master)](https://isthimius.github.io/Gondwana/api/latest/)
