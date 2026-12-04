# Insane Artillery

A 2D turn-based tank artillery game for 2–8 players: couch play on one screen, online play, and CPU
opponents. Pick an angle, a power and a weapon, read the wind, and lob shells over destructible terrain.

Built with **Unity 6.6** (editor `6000.6.12f1`, URP), targeting macOS and Windows on Steam first, then PS5,
Xbox and Switch 2. It is an original game: no names, weapons, art or text from other games.

> Working title. The local project folder may still be named `ShellShock` (a temporary name that clashes with an
> existing game); it must never appear anywhere players can see it.

---

## Contents

1. [Getting started](#getting-started)
2. [How the game plays](#how-the-game-plays)
3. [Controls](#controls)
4. [Architecture](#architecture)
5. [Folder layout](#folder-layout)
6. [Key systems](#key-systems)
7. [Tests](#tests)
8. [Conventions](#conventions)
9. [Status and known issues](#status-and-known-issues)
10. [Future work](#future-work)

---

## Getting started

**Requirements:** Unity Hub with Unity `6000.6.12f1`. Development happens on an Apple Silicon Mac.

1. Clone the repository and add the folder in Unity Hub (**Add → Add project from disk**).
2. Open it. The first import rebuilds the `Library/` folder and takes a few minutes.
3. Open the scene **`Assets/_Game/Scenes/Main.unity`** (File → Open Scene) and press **Play**.
   If Unity opens a different sample scene, that is leftover template content (see
   [Status](#status-and-known-issues)); the game always starts from `Main`.

`Main.unity` contains a single GameObject with the `GameBootstrap` component. Everything else (camera,
terrain, tanks, UI, audio) is built from code at runtime, so there are no prefabs or scene objects to wire up.

**Building:** File → Build Profiles. `Main.unity` is the only scene in the build. Product name
`InsaneArtillery`, bundle ID `com.insaneeagle.insaneartillery`. On macOS, build for Intel 64-bit + Apple
Silicon. Builds run borderless full screen at native resolution.

**Online play** needs Unity Gaming Services (Relay + Lobby, via the Multiplayer Services package) enabled for the
linked Unity Cloud project.

---

## How the game plays

- **Turns:** players take turns choosing angle (0–180°), power (0–100) and a weapon, then fire. Wind is rolled
  once per match and stays fixed, so the same angle and power always land in the same place: players learn from
  their last shot.
- **Terrain** is destructible: blasts carve craters, some weapons raise ground, and tanks fall into holes.
  A fall higher than 3 units hurts (credited to whoever caused it).
- **Driving:** tanks can drive and climb any terrain. Steep walls and cliffs cost extra fuel. Fuel refills by
  40 at the start of each of your turns (max 160).
- **Supply crates** parachute in from turn 2 (35% chance per turn): shoot them or drive over them for ammo or
  a repair kit.
- **Health** starts at 100. Last tank standing wins; the results screen ranks players and hands out awards.

**Modes (main menu):**

| Mode | What it is |
|---|---|
| Vs CPU | One human (any controller or keyboard) against CPU players (Easy / Normal / Hard) |
| Vs friends | All humans, each on their own controller, or sharing one |
| Custom | Any mix of humans and CPUs, set per seat |
| Practice | No turns, players can't be hurt; fire at respawning target dummies |
| Online | Host or join with a code; CPU seats are planned by the host |

**Terrain styles:** Hills, Highlands (snow), Canyon, Mesas (cliff terraces), Dunes, Ridge, Flat, or Random.
Each has its own palette, surface detail (grass, scrub, snow, sand) and weather (leaves, dust, snow).

**Weapons** (data in `Core/Weapons/WeaponCatalog.cs`; ids are part of the network format, append only):

| Id | Weapon | Behaviour | Starting ammo |
|---|---|---|---|
| 0 | Pebble | Basic shell | Unlimited |
| 1 | Thumper | Huge blast | 5 |
| 2 | Seedpod | Splits into five at the top of its arc | 4 |
| 3 | Skipper | Bounces up to three times | 5 |
| 4 | Molehill | Raises a hill instead of a crater | 4 |
| 5 | Drill | Tunnels underground and erupts under a tank | 4 |
| 6 | Echo | Explodes, then again when the next turn ends | 4 |
| 7 | Paint Bomb | Paints ground that hurts enemies ending a turn on it | 4 |
| 8 | Lodestone | Curves toward tanks it passes near | 4 |
| 9 | Blink | No damage: teleports the shooter to where it lands | 3 |
| 10 | Popcorn | Pops into four mini-shells on impact | 4 |

---

## Controls

Controller-first (DualSense names shown; other pads use the same physical buttons). Keyboard arrows and WASD
are interchangeable.

| Action | Gamepad | Keyboard |
|---|---|---|
| Angle: up raises the barrel and sweeps over the top (0–180°); down lowers it | Left stick ↑↓, D-pad ↑↓ | ↑ ↓ / W S |
| Power (matches the horizontal power bar) | Left stick ←→ | ← → / A D |
| Fine adjust | Right stick, or hold Square / L2 | Hold Shift |
| Flip aim to the other side | Triangle | F |
| Drive | D-pad ←→ | Z / C |
| Previous / next weapon | L1 / R1 | Q / E, Tab |
| Fire | Cross or R2 | Space |
| Confirm / Back / Pause | Cross / Circle / Options | Enter / Backspace / Esc |

Bindings are defined in code in `Platform/Desktop/InputSystemInputSource.cs`; on-screen prompts come from
`Presentation/UI/ButtonPrompts.cs`. Change both together.

---

## Architecture

Four assemblies with one-way dependencies. The rules below are enforced by assembly definitions and must not
be broken.

```
            ┌──────────────────────┐
            │  Game.Unity          │  Presentation: reads Core state, draws it, sends commands
            │  (Presentation/)     │
            └──┬───────┬───────┬───┘
               │       │       │
   ┌───────────▼──┐ ┌──▼───────▼──────┐
   │ Game.Online  │ │ Game.Platform   │  Interfaces + per-platform implementations
   │ (Online/)    │─▶ (Platform/)     │
   └──────┬───────┘ └──────┬──────────┘
          │                │
        ┌─▼────────────────▼─┐
        │ Game.Core (Core/)  │  Pure C#, deterministic, no UnityEngine
        └────────────────────┘
```

**Core (`Game.Core`)** is the whole game simulation in pure C# with *No Engine References*.

- Deterministic: fixed-point maths (`Fix64`, `FixVector2`, `FixTrig`) only, no `float` or `double` in
  simulation state; fixed 60 Hz step; a seeded `DeterministicRng` owned by the simulation.
- **Same seed + same commands = identical result on every machine.** This is what makes online play and
  replays possible, and it is covered by determinism tests.
- `MatchSimulation` is the entry point. Players change it only through `ShotCommand`s (shots and drives);
  it reports what happened as `SimEvent`s that Presentation drains each frame.
- `CpuPlanner` (CPU aim and weapon choice) lives in Core so the host can plan CPU turns deterministically.

**Presentation (`Game.Unity`)** draws Core state and turns input into commands. It never changes Core state
directly. Everything is generated from code: sprites (`ProceduralSprites`), terrain textures (`TerrainView`),
sounds (`SfxSynth`), UI (`UiFactory`).

**Platform (`Game.Platform`)** holds the interfaces gameplay talks to (`IInputSource`, `IPlayerInputs`,
`ISaveService`, `IAchievementService`, `IOnlineService`, `IStoreService`, `IControllerFeedback`) and their
desktop implementations. Console code will live only in new Platform implementations.

**Online (`Game.Online`)** implements `IOnlineService` with Netcode for GameObjects + Multiplayer Services
sessions (Relay). Only commands travel over the network (angle, power, weapon, drive columns, turn number), plus
match-start settings, never simulation state. The host validates and relays one shot per turn.

**Frame flow during a match:**

```
Input System actions ─▶ IInputSource ─▶ MatchController ─▶ ShotCommand ─▶ (host relay if online)
                                                                 │
                                                                 ▼
                     MatchView / MatchHud ◀── SimEvents ◀── MatchSimulation.Tick() at 60 Hz
```

---

## Folder layout

```
Assets/
  _Game/
    Core/           Game.Core.asmdef
      Rules/        ShotCommand, MatchSettings, MatchPhase, CpuPlanner, CpuDifficulty
      Simulation/   MatchSimulation, TankState, ProjectileState, SimEvent(Kind), Fix64 maths, RNG, terrain
      Weapons/      WeaponCatalog, WeaponDefinition, WeaponBehavior
    Platform/       Game.Platform.asmdef
      Interfaces/   IInputSource, ISaveService, IOnlineService, ...
      Desktop/      Input System input, file saves, local achievements, rumble
    Online/         Game.Online.asmdef: NetcodeOnlineService
    Presentation/   Game.Unity.asmdef
      App/          GameBootstrap (entry point), MatchController, MatchView, CpuBrain, seats and controllers
      Audio/        SfxPlayer, SfxSynth (procedural sound effects)
      Camera/       CameraRig, CameraDirector (follow cam), PostEffects (bloom, SMAA)
      Common/       UiFactory, ProceduralSprites, SpriteFactory, FixConvert, PlayerColors
      Tanks/        TankView
      Terrain/      TerrainView, SkyView, TerrainLook/Palette, surface and weather kinds
      UI/           Menu, lobby, join code, MatchHud, EventFeed, ResultsView, Fireworks, prompts
      VFX/          EffectsView (particles), ProjectileView, CrateView, AmbientView, weapon looks
    Scenes/         Main.unity (the only game scene)
  Tests/
    Core.Tests/     Edit Mode NUnit tests for Core
```

Everything else under `Assets/` (`Tutorials/`, `SourceFiles/`, `Scenes/`, `Materials/`, `Prefabs/`, ...) is
Unity "Get Started" template content and is not part of the game. **Exception:** the URP render pipeline assets
and the project-wide input actions currently live in `Assets/SourceFiles/`; move them before deleting it
(see [Future work](#future-work)).

---

## Key systems

| System | Where | Notes |
|---|---|---|
| Match rules, turns, wind, crates, fuel, fall damage | `Core/Simulation/MatchSimulation.cs` | All tunables are named constants at the top |
| Terrain heightmap and generation | `Core/Simulation/TerrainMap.cs`, `TerrainGenerator.cs` | Column heightmap, 640 columns of 0.25 units |
| CPU opponents | `Core/Rules/CpuPlanner.cs`, `Presentation/App/CpuBrain.cs` | Coarse-to-fine aim search; situational weapon choice |
| Match loop and input | `Presentation/App/MatchController.cs` | Aim, drive, events, HUD data, results (to be split up) |
| Terrain rendering | `Presentation/Terrain/TerrainView.cs` | 8 px per column, 512 px tiles; only changed bands are redrawn |
| HUD | `Presentation/UI/MatchHud.cs` | Top player cards and bottom aim panels share one highlight rule |
| Results screen | `Presentation/UI/ResultsView.cs`, `Fireworks.cs` | Ranked table, awards, staged animation |
| Online | `Online/NetcodeOnlineService.cs` | Host-relayed commands, join codes |

---

## Tests

Edit Mode tests (NUnit) in `Assets/Tests/Core.Tests/` cover Core. **Every Core change needs a test, including a
determinism test** (run twice with the same seed and commands and compare checksums). Currently 141 tests.

- **In the Editor:** Window → General → Test Runner → EditMode → Run All.
- **From the terminal** (Unity Editor must be closed):

  ```
  "/Applications/Unity/Hub/Editor/6000.6.12f1/Unity.app/Contents/MacOS/Unity" -batchmode -projectPath . \
    -runTests -testPlatform EditMode -testResults ./TestResults/editmode.xml -logFile ./TestResults/log.txt
  ```

Presentation has no automated tests; check changes in Play Mode.

---

## Conventions

- C#: PascalCase types and methods, `_camelCase` private fields, one public type per file, file name = type
  name, namespaces follow folders (`Game.Core.Simulation`, `Game.Presentation.UI`, ...).
- Small classes, composition over inheritance. Comment the *why*, not the *what*.
- Weapon definitions are data in Core; Presentation only maps looks and sounds to them.
- **Network-format enums are append-only:** `WeaponCatalog` ids, `TerrainStyle`, and anything sent over the wire.
- Input only through Input System actions; no direct keyboard, mouse or gamepad polling in gameplay code.
- Never commit `Library/`, `Temp/`, `Logs/`, `UserSettings/`, `Build/` or builds. Always commit `.meta` files
  with their assets, and never hand-write them.
- `CLAUDE.md` holds the same rules for AI-assisted work in this repo.

---

## Status and known issues

**Working:** all modes above, 11 weapons, 7 terrain styles with weather, driving and climbing, crates, fall
damage, CPU opponents, couch play with one controller per player, DualSense rumble and light bar, follow camera
with kill-cam, HUD, results screen with awards and fireworks, procedural art and sound, bloom and SMAA.

**Not yet verified:** online play between two separate machines.

**Known issues and gaps:**

- **No version check in online play:** players on different builds can silently desync. Add a protocol version
  to the match-start message and refuse mismatches.
- **Template leftovers:** about 250 MB of Unity template content, the Tutorials and Cinemachine packages, the
  template's project-wide input actions (enabled but unused), and the template Android bundle ID.
  `Assets/Tutorials/` is excluded from git, so a fresh clone may log tutorial-package warnings until the package
  is removed.
- `MatchController` is about 1,300 lines and does several jobs.
- Fuel refills have no on-screen effect yet (`SimEventKind.FuelRefilled` is raised but unused).
- Art and audio are runtime-generated placeholders.

---

## Future work

**Project structure (planned, in order; each step committed separately):**

1. Move the URP assets (`PC_RPAsset`, `PC_Renderer`, `Mobile_RPAsset`, `Mobile_Renderer`, `SampleSceneProfile`,
   URP global settings, `DefaultVolumeProfile`) and the input actions asset into `Assets/_Game/Settings/` with
   their `.meta` files; delete template content; remove the Tutorials and Cinemachine packages.
2. Split `Core/Simulation` into `Core/Math` (fixed-point maths, RNG) and `Core/Terrain`; one public type per
   file everywhere.
3. Split `MatchController` into focused classes (human aim input, HUD presenter, match stats and results,
   controller lights).

**Gameplay and polish:**

- Online protocol version check (see above); test online on two machines.
- Animation pass: fuel refill flash, floating damage numbers, smooth health drain, tanks dropping in at match
  start, panel transitions.
- Optional mouse aiming (click and drag: horizontal for power, vertical for angle) through Input System actions.
- Daily Challenge: date-based seed, 3 targets, fewest shots wins, best score saved via `ISaveService`.
- Modern UI pass: a proper font, frosted-glass panels, hover and press states, a weapon wheel.
- Music and final sound effects; a settings menu (volume, rebinding) and a short tutorial.
- URP 2D lights; more weapons (append to `WeaponCatalog`).

**Platforms:**

- Steam: Steamworks package, app id, achievements and cloud saves behind the existing Platform interfaces.
- Consoles (PS5, Xbox, Switch 2): new Platform implementations only, once SDK access is available.
