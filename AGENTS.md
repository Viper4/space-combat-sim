# Redshift contributor guide

Redshift is a Unity space game aiming for physically grounded ship combat and exploration from planetary surfaces to solar systems in a large universe. Preserve inertia, relative motion, and orbital scale while keeping piloting, targeting, and navigation readable. The current foundation is a scene-authored system with generated celestial bodies and terrain. Treat galaxy-scale streaming and persistence as future work.

## Where to work

- **Entry points.** `Assets/Scenes/StartScene.unity` is the menu and lobby. `MainScene.unity` is the main flight and exploration scene. Use `TurretTesting.unity` and `TorpedoTuning.unity` for focused combat work. `Assets/Runtime/Management` owns game settings and lobby flow. `Assets/Runtime/Multiplayer/Scripts/Session` owns scene loading and ship spawning, `Roster` owns player information and registry access, and `Replication` owns network object state and cleanup.
- **Space and flight.** `Assets/Runtime/ScaledSpace` owns the floating origin, real-to-render transforms, the Unity physics handoff, and `HGrid` collision queries. `Assets/Runtime/Miscellaneous/Scripts/Vector3d.cs` defines `Vector3d`; `Vector3dSerializer.cs` contains its FishNet serializer; `SpaceMath.cs` contains shared physics and intercept math; and `SpaceGeometry.cs` contains screen-space bounds helpers.
- **Combat.** `Assets/Runtime/Ships` holds the Gunship prefab, thrust and flight assists, radar, targeting, HUD, turrets, shields, and ship stats. `Assets/Runtime/Projectiles` holds bullets, torpedoes, and the separate torpedo tuning path.
- **World and presentation.** `Assets/CelestialBodies` owns body prefabs, gravity and orbits, seeded shape and biome generation, and cube-sphere terrain with quadtree LOD. `Assets/Runtime/RelativisticRendering`, `Assets/Shaders`, and `Assets/GlobalSettings` contain rendering code and URP configuration. Edit `Assets/Input/InputActions.inputactions` and regenerate the C# wrapper for input changes.

## Domain rules - non-negotiable

- **Keep coordinate frames explicit.** Use `Vector3d` and real-space positions and velocities for gameplay, orbit calculations, and snapshots. Subtract in double precision before converting to Unity floats. Use `ScaledTransform.TransformRenderPoint` and `TransformRealPoint` for point conversions, and keep units explicit at boundaries. Camera-relative scale, aberration, and Doppler color affect presentation only.
- **Preserve the physics handoff.** Apply simulation forces on the fixed step through `ScaledRigidbody`. Preserve the speed ceiling, owner-relative Unity velocities, collision layers, and scaled collision detection for distant or fast bodies. Reject non-finite values and invalid mass, radius, timestep, or scale before they enter simulation. Ensure a contact, damage event, or detonation is applied once across both physics paths.
- **Enforce authority at the server.** The Gunship owner simulates movement and the server validates snapshots. Keep that validation intact. Treat client RPCs as requests and validate sender, ownership, target, ranges, tick order, and rate as applicable before mutating state. Keep damage, ammo expenditure, and network spawn/despawn authoritative. Preserve equivalent offline behavior and keep observer effects free of gameplay side effects.
- **Keep world generation reproducible and bounded.** Preserve server-provided body seeds and per-body runtime copies of generation settings. Bound terrain subdivision, collider generation, and work per update. Use visibility to budget rendering and mesh detail while preserving authoritative orbit and gravity state. Keep Unity object and mesh updates on the main thread.
- **Protect project data and services.** Keep asset GUIDs and paired `.meta` files. Preserve serialized references with `FormerlySerializedAs` or an explicit migration. Validate save paths and preserve existing user data when formats change. Get explicit authorization before destructive changes, deployments, or opening a public listener. Treat lobby invite codes as connection details and enforce access rules server-side.
- **Do not modify external dependencies.** External packages or code like the `FishNet/` and `TextMesh Pro/` folders must never be modified in any way. If a change in an external dependency is absolutely necessary where no clean work around can be made without it, get explicit authorization before attemping the change.

## Code style

- Write code that reads clearly without comments. Comment only code that is genuinely complex and hard to follow by reading it or needs extra context/clarification for readers. Never write comments that justify a hack or a bad decision; fix the code instead, so later additions do not build on it.
- Group objects and entities by clear roles; keep related source easy to find.
- No unused code and no commented-out code
- Validate inputs to ensure objects created are always valid and stay valid
- Follow `.editorconfig`. Reuse existing APIs and keep changes in the feature that owns the behavior. Match event subscriptions and registrations with teardown.
- Never use obsolete or deprecated APIs, code, or packages. Use supported replacements for the project’s Unity version and fix deprecation diagnostics without suppressing them. Follow the dependency approval rule above when a replacement requires an external change.

## Repo hygiene

- Do not commit build files, IDE files, or temporary files
- Update documentation and tests when public behavior changes
- Never put API keys, tokens, passwords, or private keys in this file or the repo
- Use the Unity version in `ProjectSettings/ProjectVersion.txt`. Respect `.gitattributes` and Git LFS. Avoid incidental changes to generated files, vendored FishNet and plugins, or shared project settings.

## Verify behavior in Unity

- After final, major code changes (not at every small code change), use Unity MCP to confirm the open project is Redshift, trigger a script refresh or recompile, and wait for compilation to finish. Review the Unity Console for compiler errors and warnings from that recompile. Fix errors and warnings introduced by the change and recheck. Report relevant pre-existing diagnostics without clearing the Console.
- For delegated changes, have the orchestrator coordinate access to the shared Editor and verify the integrated result. When MCP is unavailable, notify the user to restart the MCP. Only with explicit approval may you run Unity headlessly in an isolated checkout, review the generated Editor log for compilation errors and warnings, and report which verification path was used.
- Prefer reusable, deterministic tests to desktop automation, temporary probes, and repeated manual checks. Run the smallest relevant selection during development, then run both suites before integration. Read the summary and failing cases first. Open detailed logs only to diagnose a failure.
- Tests should follow the // Arrange // Act // Assert pattern or // Act // Assert. Keep tests small and focused, split tests up if they contain multiple actions so each test clearly relates to one individual feature.
- Run `pwsh -File Tools/Test-Redshift.ps1` with Unity's project closed, or point `-ProjectPath` at an isolated checkout. Use `-Mode EditMode` or `-Mode PlayMode` and `-Filter` for focused checks. The runner writes XML results and logs under `Library/RedshiftTests`.
- Put pure math, validation, and asset wiring tests in `Assets/Tests/EditMode`. Use `Assets/Tests/PlayMode` for scene lifecycle, fixed-step physics, and loopback networking. Use bounded waits and keep fixtures local. Prefer the installed Unity Test Framework and Performance Testing package. Get approval before adding test dependencies.
- Cover both scaled-space handoffs, fast impacts, planet approach and surface contact, and offline and listen-host lifecycles where relevant. Add separate-client regression coverage when changing late join, replication, or disconnect behavior. Report coverage gaps and use targeted manual verification only when automation cannot exercise the behavior.
