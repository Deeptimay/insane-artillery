# Project: 2D multiplayer artillery game (working title TBD)

Turn-based tank artillery for 2–8 players, couch and online, with crossplay.
Original game: never use names, weapons, art or text from Pocket Tanks or any other game.
The folder name `ShellShock` is temporary (it clashes with an existing game); never use it as a player-facing name.

## Engine and platforms
- Unity 6.6 (editor 6000.6.12f1; moving to 6.7 LTS when released). URP project, built as 2D.
- The project was created from Unity's "Get Started" template. The sample folders (`Tutorials/`, `Skyboxes/`,
  `Prefabs/`, `Scenes/`, `SourceFiles/`, etc.) are not part of the game: don't build on them; they will be removed.
- Developed on an Apple Silicon MacBook. Targets: macOS + Windows on Steam first, then PS5, Xbox, Switch 2.
- No console SDK code exists yet. Console code will live only in Platform implementations.

## Architecture rules (always follow)
- `Assets/_Game/Core/` is pure C# in `Game.Core.asmdef` with "No Engine References". Never use `UnityEngine` in Core.
- Core must be deterministic: integer/fixed-point maths only for simulation state (no float or double),
  fixed 60 Hz step, a seeded RNG owned by Core. Same seed + same commands = identical result on every machine.
- `Assets/_Game/Presentation/` (`Game.Unity.asmdef`) reads Core state and draws it. It never changes Core
  state directly; it sends commands.
- `Assets/_Game/Platform/` holds the interfaces `IInputSource`, `ISaveService`, `IAchievementService`,
  `IOnlineService`, `IStoreService` plus per-platform implementations. Gameplay code talks only to interfaces.
- `Assets/_Game/Online/` uses Netcode for GameObjects + Multiplayer Services sessions. Send only shot
  commands (angle, power, weapon, turn number) over the network, never simulation state.
- Input goes through Input System actions only, controller-first (DualSense). No direct keyboard or mouse
  polling in gameplay code.

## Folder layout
```
Assets/_Game/Core/          Simulation/ Rules/ Weapons/
Assets/_Game/Presentation/  Terrain/ Tanks/ VFX/ Audio/ UI/ Camera/
Assets/_Game/Platform/      Interfaces/ Desktop/ Steam/
Assets/_Game/Online/
Assets/Tests/Core.Tests/    Edit Mode tests (NUnit)
```

## Conventions
- C#: PascalCase for types and methods, `_camelCase` private fields, one public type per file, file name = type name.
- Small classes, composition over inheritance. Comment the *why*, not the *what*.
- Weapon definitions are data in Core; ScriptableObjects in Presentation only map art and sound to them.

## Unity specifics
- Never touch `Library/`, `Temp/`, `Logs/`, `UserSettings/` or `Build/`.
- Do not hand-write `.meta` files; Unity generates them on import. Commit `.meta` files with their assets.
- Do not edit `.unity` scenes or `.prefab` files unless asked. Instead, list the exact Editor steps for me
  (which GameObject, which component, which fields to set).
- After each change, tell me what to check in the Unity Console and what to test in Play Mode.

## Tests
- Every Core change needs an Edit Mode test in `Assets/Tests/Core.Tests/`, including a determinism test
  (run twice with the same seed and commands, compare results).
- Run tests from the terminal only when the Unity Editor is closed:
  `"/Applications/Unity/Hub/Editor/6000.6.12f1/Unity.app/Contents/MacOS/Unity" -batchmode -projectPath . -runTests -testPlatform EditMode -testResults ./TestResults/editmode.xml -logFile ./TestResults/log.txt`
  Update the version folder when the editor is upgraded.

## Working style
- I'm learning: explain new Unity or C# concepts briefly when you use them.
- Work in small steps that compile on their own. Propose a plan before multi-file changes.
- Suggest a short commit message after each working step.
