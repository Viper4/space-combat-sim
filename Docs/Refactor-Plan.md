# Redshift refactor plan

Make it possible to start with a gameplay symptom, find the scene and owning code, identify what can change safely, and reproduce the behavior through a focused test. Start with navigation and asset moves. Change code structure where the current ownership makes a real modification difficult.

The [architecture guide](Architecture.md) reflects the implemented layout. The notes below describe the original paths and migration sequence. The folder migration and first flight assist extraction are in place. Unity compilation and test execution are pending. The assembly split remains conditional because `Vector3d` declares a FishNet global custom serializer and its discovery needs verification.

## What makes the project hard to navigate today

| Finding | Consequence |
| --- | --- |
| `Ships/Scripts` contains 22 scripts spanning movement, radar, targeting, weapons, HUD, and visual effects. | A search for ship behavior crosses several responsibilities. |
| `Miscellaneous` holds double precision math, FishNet serialization, screen geometry, and unrelated prefabs. | Foundational code and asset ownership are hard to infer from the path. |
| `Redshift.Runtime` references FishNet, input, URP, and UI. Celestial code sits outside its folder. | The assembly layout does little to show which code is safe to change independently. |
| `Ship.cs` is roughly 1,400 lines. Lobby, radar, and physics files are also substantial. | Small changes can require reading several unrelated paths through a single component. |
| Scene and prefab paths appear in tests, and startup scenes are listed by path in build settings. | A move can break tooling or startup even when asset GUIDs are preserved. |

## Proposed destination

Paths below are relative to `Assets/Runtime` unless shown otherwise. Use names that describe the owner or behavior. Keep feature prefabs alongside their feature and shared scenes in `Assets/Scenes`.

| Current | Proposed |
| --- | --- |
| `Miscellaneous/Scripts/Vector3d.cs`, `SpaceMath.cs` | `SpaceMath/`. Move the files as they are first. Assess which math can be independent of Unity when considering an assembly boundary. |
| `Miscellaneous/Scripts/Vector3dSerializer.cs` | `Multiplayer/Serialization/`. Preserve FishNet serializer discovery and round trips if the assembly layout later changes. |
| `Miscellaneous/Scripts/SpaceGeometry.cs` | `Presentation/ScreenGeometry/`. Keep screen projections separate from simulation math. |
| `ScaledSpace/` | Keep the domain name. Group frame conversion and origin, physics and collision queries, and render or audio adapters once the file map is in place. |
| `Ships/Scripts/`, `Ships/Prefabs/` | Use `Ships/Flight/`, `Ships/Targeting/`, `Ships/Hud/`, `Ships/Weapons/`, and `Ships/Defense/`. Keep `Ship.cs` and the Gunship prefab together as the ship entry point. Put authoritative weapon control under Weapons and weapon UI under Hud. |
| `Projectiles/Scripts/` and associated prefabs | Group into `Projectiles/Bullets/`, `Projectiles/Torpedoes/`, and `Projectiles/Tuning/`. Keep tuning code out of the production detonation path. |
| `Management/` and lobby/settings screens in `UI/` | `Application/Bootstrap/` and `Application/Settings/` for app lifecycle, saving, and settings. `Multiplayer/Lobby/` for lobby rules, and `Presentation/UI/Lobby/` for its screens. Place the network manager prefab with session setup after checking scene wiring. |
| `Multiplayer/Scripts/{Session,Roster,Replication}` | Preserve the existing responsibilities and remove the extra `Scripts` level. |
| `Camera/` and `RelativisticRendering/` | `Presentation/Camera/` and `Presentation/RelativisticRendering/`. |
| `Assets/CelestialBodies/` | Keep the asset root. Organize code under `Orbits/`, `Generation/`, `Terrain/`, and `Presentation/`. Keep existing prefab and settings locations during script moves. Keep custom inspectors in their current editor assembly until references are mapped. |
| Remaining `Miscellaneous/` content and global art folders | Assign ship, weapon, UI, and terrain assets after checking their consumers. Keep shared assets in place when a move would offer little benefit. |

Keep `StartScene`, `MainScene`, `TurretTesting`, and `TorpedoTuning` at their existing paths during this refactor. Keep the input actions and generated wrapper at their existing paths. Treat vendored assets, recovery data, and saved settings as outside the move batches.

## Work sequence

1. **Publish the map before moving files.** Link a short architecture guide from the README. Add task routes for flight, targeting, weapon damage, lobby and spawning, and celestial generation. Give each route a scene, entry class or prefab, owner, typical test filter, and the rules that apply. Document who writes movement and damage state and where real-space values become Unity render coordinates. Keep mandatory rules in `AGENTS.md`. Document how to select Redshift in Unity MCP and use the existing test runner when the editor is closed or an isolated checkout is available.
2. **Pilot with one bounded move.** Move the math and serializer files into their proposed folders within the existing runtime assembly. Keep filenames, class names, namespaces, and serialized fields intact. Use Unity asset moves or move assets with their paired `.meta` files. Compare GUID-to-path mappings and search the old paths in code, tools, settings, and docs. Confirm Unity recompiles and run the focused scaled-space and replication-related checks before using the same pattern elsewhere.
3. **Move one feature at a time.** Start with ship targeting and HUD, then projectiles, application and lobby, and celestial internals. Update hard-coded prefab paths in `AssetWiringTests` in the same change as each move. Review scene, prefab, and settings diffs for unintended changes. Leave assembly and namespace changes for later reviews. Repeat the move and verification process for presentation and scaled space where the extra folders improve navigation.
4. **Extract behavior behind existing components.** Start with one narrow responsibility in `Ship.cs`, such as a flight assist calculation if it can be separated cleanly from state and input. Keep the prefab component and its serialized fields in place. Exercise the calculation with a focused Edit Mode test and preserve the fixed-step handoff through `ScaledRigidbody`. Apply the same approach to lobby validation or radar only after identifying a concrete seam. Preserve FishNet ownership checks, RPC validation and lifecycle, and equivalent offline behavior. Use `FormerlySerializedAs` for field renames and an explicit migration for type or assembly identity changes where required.
5. **Add assembly boundaries when the dependency graph supports them.** Start by checking source dependencies and mapping links to FishNet, Unity input, URP, editor code, and the test assemblies. A math assembly is a candidate if it can be extracted without pulling in simulation or presentation. Keep FishNet types and serializers in the existing assembly until code generation and serializer discovery are covered. Keep dependency arrows one way and preserve test access currently granted by `AssemblyInfo.cs`. Put any namespace or assembly identity migrations in separate changes with serialized asset and gameplay checks. Avoid an assembly per folder.

## Packages and tooling

| Proposal | Decision |
| --- | --- |
| Unity AI Assistant and its MCP server | Already declared in the manifest. Document a connection check and the specific editor tools needed for verification. Connectivity can vary by session. |
| Unity Test Framework and Performance Testing | The test framework is declared and Performance Testing is already resolved in the lockfile. Use the existing runner. Consider making Performance Testing a direct dependency only if Redshift starts directly using its APIs and the user approves. |
| Project analyzers | Begin with the existing `.editorconfig`. If repeated mistakes have a clear pattern, propose a narrowly scoped analyzer separately and check the editor's diagnostics before adopting it. |
| New packages | None recommended for the initial refactor. Folder ownership, assembly references, and editor verification can be improved with the current projects and tools. |

## Review and completion criteria

- A new agent can start from the README and locate the correct scene, feature owner, relevant prefab, and focused check for a flight, combat, lobby, or terrain task.
- Each asset move preserves GUIDs. Check for stale path strings, missing scripts and references, and unexpected scene or prefab diffs. Check that the startup scenes remain enabled in the correct order.
- After major code batches, confirm the open project is Redshift through Unity MCP, refresh scripts, wait for compilation, and review compiler diagnostics without clearing the Console. If the MCP is unavailable, report it and ask for a restart. Headless Unity in an isolated checkout requires explicit approval.
- Use the smallest relevant checks during implementation and both suites before integration. Focus on scaled physics handoff, fast impacts, planet approach and surface contact, damage and detonation authority, offline startup, and listen-host behavior as relevant. Add separate-client coverage if a change touches replication, disconnects, or late joins. Record gaps explicitly.
- Keep each move or extraction independently reviewable so it can be reverted without undoing unrelated work.
