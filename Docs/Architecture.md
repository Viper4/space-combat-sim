# Redshift architecture

Read [AGENTS.md](../AGENTS.md) for the rules on coordinate frames, authority, asset changes, and Unity verification. Scenes are in `Assets/Scenes`. The paths below start at `Assets/`.

| Task | Scene and entry point | Owning code | Focused test classes |
| --- | --- | --- | --- |
| Flight input, thrust, assists | `MainScene`, `Runtime/Ships/Gunship.prefab`, `Ship.cs` | `Runtime/Ships/Flight`, `Runtime/ScaledSpace/Physics` | Edit Mode `FlightAssistTests`, `ScaledSpaceTests`, `MovementSnapshotTests` |
| Radar, locks, and HUD | `MainScene`, Gunship prefab | `Runtime/Ships/Targeting` for contacts and locks, `Runtime/Ships/Hud` for display | Edit Mode `AssetWiringTests` covers prefab wiring. No dedicated radar behavior suite. |
| Turrets, projectile impacts, and damage | `TurretTesting` for turrets, `TorpedoTuning` for tuning, `MainScene` for integrated combat | `Runtime/Ships/Weapons`, `Runtime/Ships/Defense`, `Runtime/Projectiles/{Bullets,Torpedoes,Tuning}` | Edit Mode `AssetWiringTests`, Play Mode `CombatAuthorityTests` |
| Lobby, spawning, and replication | `StartScene` to `MainScene`, `GameManager.prefab`, `NetworkManager.prefab` | `Runtime/Application/Bootstrap`, `Runtime/Multiplayer/{Lobby,Session,Roster,Replication}`, `Runtime/Presentation/UI/Lobby` | Edit Mode `LobbyValidationTests` and `MovementSnapshotTests`, Play Mode `LobbySceneTests` |
| Orbits, seeded generation, and terrain | `MainScene`, prefabs and settings under `CelestialBodies` | `CelestialBodies/{Orbits,Generation,Terrain}` | Edit Mode `AssetWiringTests` covers scene wiring and `TerrainGenerationTests` covers received seeds and crater reproducibility. |

## Simulation and presentation

- `ScaledTransform` and `FloatingWorldOrigin` own the frame boundary under `Runtime/ScaledSpace/Coordinates`. Work in real-space doubles, subtract positions before conversion, and use the named point conversion methods at the render boundary.
- `Ship` applies flight forces through `ScaledRigidbody` on the fixed step. `Runtime/ScaledSpace/Physics` owns the Unity physics handoff and collision queries. `Runtime/Presentation/ScreenGeometry` and relativistic rendering affect the display.
- The ship owner simulates movement. `NetworkScaledObject` validates snapshots at the server. The server owns damage, expenditure, and network object lifecycle. Keep offline execution available through the corresponding local path.
- Celestial orbit state is independent of terrain visibility. Generation uses the server seed and per-body settings copies. Terrain handles bounded LOD work and main thread mesh updates.

## Editing and verification

Use the version in `ProjectSettings/ProjectVersion.txt`. Move Unity assets with their `.meta` files and search for callers that reference them by path. Keep class and assembly identity stable during a folder move. `Assets/Runtime/Redshift.Runtime.asmdef` covers runtime code, including its FishNet and rendering adapters. Celestial runtime scripts and custom inspectors retain their existing assembly membership.

### Renaming serialized fields

1. Keep the old field name in `FormerlySerializedAs` while Unity imports the new field. Start from a version-controlled snapshot with the authored values intact.
2. Identify every owning scene, prefab, variant, and ScriptableObject asset. Use `AssetDatabase.ForceReserializeAssets` with the affected paths and `ForceReserializeAssetsOptions.ReserializeAssets` to write the loaded values to disk.
3. Review the text asset diffs. The new field keys and prefab override `propertyPath` entries must preserve their original values and object references. If Unity leaves an override under the old name, migrate it for the specific target component. When both spellings exist, compare their values before resolving the duplicate.
4. After the asset migration is complete, remove the alias and verify the Inspector and affected tests after reopening or reimporting the assets. Keep the alias if older assets still need to load. If a value has already been overwritten or dropped from disk, recover it from version control or a backup before migrating it.

For a manual migration of text assets, match direct YAML fields by the component's script GUID and match prefab overrides by the component's target GUID and file ID. Edit the key or property path and leave the serialized reference intact. A field like `sourceMaterial` can belong to several unrelated components, so avoid replacing it across the project by name alone.

See Unity's [ForceReserializeAssets documentation](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/AssetDatabase.ForceReserializeAssets.html).

In Unity MCP, use a read-only project query to confirm the selected editor is Redshift before requesting a script refresh. Wait for compilation and read compiler warnings and errors without clearing the Console. If MCP tools are unavailable, restart the Unity MCP server. Use headless Unity in an isolated checkout only with explicit approval.

To run tests in the open Unity Editor, save any scene changes and exit Play Mode if it is active. Open **Window > General > Test Runner**, select **EditMode** or **PlayMode**, and click **Run All**. To run a single test or fixture, select it and click **Run Selected**. Unity enters Play Mode automatically for Play Mode tests. The lobby fixtures load Redshift's scenes and use a local loopback host.

Test fixtures appear directly under their Edit Mode or Play Mode assembly. Keep fixture names unique within each assembly and omit a namespace under `Assets/Tests` to keep Unity's test tree flat.

Each test has one action under `// Act`, expected outcomes under `// Assert`, and a `// Arrange` section when it needs setup. Separate inputs can use parameterized cases. For lifecycle tests, arrange preceding steps and wait for them to finish before performing the transition under test.

### Diagnosing projectile impacts and tracer motion

Run `ProjectilePhysicsTests` in the Unity Editor's Play Mode suite. The fixture loads the authored bullet and torpedo prefabs into a temporary scene and launches them on paths that cross within one fixed step. The near case keeps the authored collision modes. The PhysX-only case disables scaled colliders and sets the test bullet's Rigidbody to `ContinuousDynamic`. The far case uses the scaled sphere sweep. A separate miss case fires through the torpedo's starting position after it has moved away.

The fixture checks when the latest PhysX torpedo position reaches real-space consumers and whether the bullet's rendered trail stays on its launch line with a moving origin. The lateral lead test in `ScaledSpaceTests` checks the intercept calculation. For a remaining symptom that only occurs while firing in a match, reproduce it with the turret and log its target pose and the bullet spawn pose on the same fixed tick. The fixture does not run turret rotation, target selection, or multiplayer snapshot delivery.

Turrets sample the target and muzzle from the same fixed step. Visible radar centers use the same render pose as their corner bounds. The projectile fixture also checks that a centered scaled sphere does not gain spin from a swept hit and that a scaled ram transfers momentum to both bodies.

For command-line runs, close the project in Unity or pass an isolated checkout to `-ProjectPath`. Pass a class name from the table as a filter for focused work. Run both suites before integration.

```powershell
pwsh -File Tools/Test-Redshift.ps1 -Mode EditMode -Filter ScaledSpaceTests
pwsh -File Tools/Test-Redshift.ps1 -Mode PlayMode -Filter LobbySceneTests
pwsh -File Tools/Test-Redshift.ps1
```

Results and logs are under `Library/RedshiftTests`.
