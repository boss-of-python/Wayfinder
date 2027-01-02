# Wayfinder — Known Issues

Severity: **Blocker** (milestone gate cannot pass) / **Major** (feature wrong or missing) / **Minor** (cosmetic or deferred) / **Info**.
Statuses: Open / Mitigated / Resolved.

**Audit 2026-12-27 (Phase G3).** Every row below was re-checked against the repository, not against its own
history. Four rows were stale and are now closed or narrowed (KI-003, KI-026, KI-034, KI-064/065/066 partly);
everything that needs a licensed editor, a Moto G45 or an owner secret is labelled **Open (Owner / Device Gate)**
and is listed a second time in `Docs/DEVICE_CHECKLIST.md`. No row claims a device result.

| ID | Severity | Summary | Detail / repro | Affected | Status |
|---|---|---|---|---|---|
| KI-001 | Blocker | No Unity editor in the implementation environment | `which unity` empty; Unity's own build pipeline, PlayMode tests and device builds cannot run **here**. **Narrowed 2026-10-15 (Batch F):** a real Unity 6000.3.26f1 (`de8167e7440c`) now runs this project on a GitHub-hosted runner through `.github/workflows/android-cloud-build.yml` — the owner's Personal-license secrets activate, every pinned package resolves and Unity compiles the six engine-free Wayfinder assemblies (`Docs/evidence/cloud-build-2026-10-15/`). So Unity is reachable; it is just not reachable *from this environment*, and every run needs an owner dispatch (KI-035) | Unity-dependent C# (Platform/Presentation/Editor/PlayMode), Android/iOS builds | **Open (Owner / Device Gate)** — this environment still has no editor, but the gap it was blocking is closed: GitHub Actions runs a real Unity `6000.3.26f1`, compiles **all 12/12 assemblies** during `Setup Project`, and builds an installable `Wayfinder-dev.apk` (latest green advisory runs on PR #67 and #68, 2026-12-31). What remains is owner work on a device and in the editor: `Docs/DEVICE_CHECKLIST.md` and KI-002/004/005/040. |
| KI-002 | Blocker | Exact `6000.3.x` patch and package versions not verifiable from this environment | **Resolved for the editor 2026-10-15 (Batch F, D-032):** run 38754979851 proves the project opens, resolves and compiles under **6000.3.26f1 (`de8167e7440c`)**, and `ProjectSettings/ProjectVersion.txt` now commits exactly that, including the changeset hash Unity itself printed — nothing fabricated. **Resolved for the manifest:** every pin in `Packages/manifest.json` resolved on the real registry except that `com.unity.inputsystem` 1.12.0 does not *compile* on 6000.3.26f1 (`BuildTarget.ReservedCFE` was removed); repinned to 1.20.1 (D-031). **Still open:** `Packages/packages-lock.json` is not committed. The workflow now uploads it in the `Unity-logs` artifact so the owner can commit the exact resolved set | `Packages/manifest.json`, `ProjectSettings/ProjectVersion.txt` | Mitigated — editor pin committed and verified; commit `packages-lock.json` from the next successful run's artifact to close it. |
| KI-003 | Major | Unity-dependent C# is **implemented but uncompiled/unverified**; pure-domain C# is now headless-verified | 2026-10-14: `Wayfinder.Core/Simulation(pure)/World/Progression/Persistence` + `Tests.EditMode` compile with Roslyn 3.9 (C# 9) at warning level 4 with 0 warnings, pass the .NET Standard 2.1 API-profile check and **49/49 EditMode tests pass** (`Docs/EVIDENCE_CS_HEADLESS.md`). The harness surfaced and fixed 5 compile errors (float cast, cross-asmdef `SurfaceType`, `_atomicReplace` delegate type, private `ResearchService` ctor, UnityEngine use in ContentCatalogTests) and 3 runtime defects (KI-013/014/015). The 12 Unity-dependent files are **parse-checked only** | `Scripts/Platform/**`, `Scripts/Presentation/**`, `Scripts/Editor/**`, `Simulation/VehicleController.cs`, `Simulation/ChaseCameraBehaviour.cs`, `Tests/PlayMode/**` | **Mitigated 2026-12-27** — `unity_type_check.py` type-checks **12/12** assemblies against the Unity 6 + URP + Input System surface with 0 errors / 0 warnings, and Unity itself compiles the project in CI on every branch push. Nothing is parse-checked only any more; what headless checks cannot prove is *runtime* engine behaviour, which is M6/M7 device scope (`Docs/DEVICE_CHECKLIST.md`). |
| KI-004 | Major | Scenes/prefabs/URP asset are not committed as serialized Unity assets | They are produced deterministically by `Tools → Wayfinder → Setup Project` (`SceneBuilder`, `ProjectSetup`) on first editor open | Bootstrap/Title/PhysicsTestGround/VerticalSlice scenes, URP pipeline asset, quality settings | Mitigated — editor setup script is committed and documented; generated assets must be committed by the owner afterwards. |
| KI-005 | Major | `.meta` GUID files not committed | Hand-authoring GUIDs risks broken references; Unity generates them on first open | Entire `Assets/` tree | Open — after first open, commit the generated `.meta` files immediately so GUIDs stay stable across machines (step in BUILD_AND_RUN.md). |
| KI-006 | Major | No installable device smoke APK produced (M0 gate) | **Narrowed 2026-10-20:** a cloud-build APK is now **installed and running on a Moto G45** — the greybox vertical-slice scene renders, the HUD shows fuel/cargo/salvage/speed, touch controls (BRAKE/GAS/RIGHT/HOLD INTERACT) respond, the pause overlay (Resume/Rescue/Save & quit) works, the minimap draws, and Q01 is active on a moving vehicle. The build pipeline now produces a usable APK. **Still open:** the Development Console reports `InvalidOperationException` for the `Steer` composite bindings (new KI-045). Until the binding order is fixed and a clean rebuild re-runs on device, the M0 smoke gate is "reached but not closed". Earlier runs 39139527909 / 39141218150 / 39141401948 (2026-10-18) each failed in *Unity 1 of 2: Setup Project*; the escape-sequence fetch fix (D-036) and the `Wayfinder.Editor` asmdef fix (PR #15) together cleared the way to the APK. | M0 exit gate | **Narrowed** — APK exists and runs; blocked on composite binding fix (KI-045) and a clean rebuild/re-test. **Status 2026-12-27 — cloud-build half Resolved.** Unity `6000.3.26f1` on `ubuntu-24.04` compiles all 12 assemblies and produces both artifacts from one commit (run `53169317955`: `Wayfinder-Android-APK` 59,003,529 bytes and `Wayfinder-Windows-x64-EXE` 71,936,759 bytes). What stays open is device play, which is KI-050/KI-057. |
| KI-007 | Minor | `Wayfinder_Content_Seed.json` referenced by the handoff is missing from the repository | Only the two spec `.txt` files and README were in the initial commit | Content authoring | Info — content authored from the blueprint (authoritative). Decision D-011. |
| KI-008 | Minor | Landmark/cache/contract world **positions** are layout anchors, not final validated coordinates | Blueprint §6.1 allows anchors to move during route validation; M3 `RouteValidator` + `WorldBaker` place/validate final sockets | Content JSON `positionHint` fields | Open — expected at M3/M5; IDs must not change when positions do. |
| KI-009 | Minor | PlayMode tests and physics handling gates (M1) cannot be demonstrated as driving behaviour here | Requires running Unity physics on device/desktop | M1 gate | Open — PhysicsTestGround scene builder + handling test scripts are implemented; evidence pending toolchain. |
| KI-010 | Info | Economy simulation is a model, not playtest proof | §11.5 says simulation cannot certify fun or playtime | Balance claims | Open — human playtests still required (M2/M6). |
| KI-011 | Info | Art/audio assets are tracked placeholders | `Docs/ASSET_MANIFEST.csv` lists provenance/placeholders | M5 content completion | Open — M5 is explicitly "replace tracked placeholders"; do not count placeholder art as final. |
| KI-012 | Minor | Localization is English-source only with keys everywhere; string tables not yet imported | §1.3 says localization-ready text and layouts | UI text | Mitigated — all UI strings use localization keys in content; actual string tables are M5/M6 work. **Status 2026-12-27 — Resolved.** `validate_content.py` proves 225 EN / 225 ES keys with identical key sets and identical `{n}` placeholders, `0 error(s), 0 warning(s)`; every HUD string added since ships in both tables. Native Spanish review stays tracked under KI-066. |
| KI-013 | Blocker (found + fixed) | `SaveService.Save()` always returned `FailedVerify` | Newtonsoft's default `ObjectCreationHandling.Auto` **appends** JSON arrays to DTO list fields that are initialised in field initialisers (`ownedVehicleIds`, inventory, ledgers), so the parse-verify step saw doubled lists → checksum mismatch → no save ever succeeded. Found by executing `PersistenceTests` headlessly (7 of 8 failed) | Persistence, every save/load, M2 banking | **Resolved** 2026-10-14 — `SaveJson` settings class (`ObjectCreationHandling.Replace`, `DateParseHandling.None`, invariant culture) used for all serialize/deserialize/verify paths (D-017); `PersistenceTests` 8/8 pass. |
| KI-014 | Major (found + fixed) | Water stall drained −10 condition **every 2 s** while submerged | §5.3 says −10 once per incident. `VehicleController.ApplyWaterStall` called `WaterCrossingModel.ClearStall()` immediately after applying the penalty, so the next physics tick re-triggered it. Found by `DamageModel_WaterStallsOnce` | Simulation water rules, condition economy | **Resolved** 2026-10-14 — `DamageModel` owns the incident latch (`ApplyWaterStall()` returns true once; `EndWaterIncident()`; `RepairFully()` clears). **M2 wiring note:** the recovery flow must call `VehicleController.RestartAfterWaterRecovery()` — it is the only method that ends the incident and restarts the engine. |
| KI-015 | Major (found + fixed) | `InventoryService.Add` could leave one stack above `MaxStack`, under-counting slots | Capacity math then disagreed with `CanAdd`, so a "full" inventory could still accept items. Found by `Research_CapacityModuleRemovalBlockedWhenOver_QA9` (expected 2 slots for 20 scrap @ MaxStack 10) | Inventory, QA case 3/9 | **Resolved** 2026-10-14 — all-or-nothing `PlacementPlan` (fill partial stacks, then open new slots, split at `MaxStack`); `ProgressionTests` 14/14 pass. |
| KI-016 | Minor | Headless harness ≠ Unity build | `headless_cs.py` uses Roslyn 3.9 + NUnit 3.13.3 + Newtonsoft 13.0.3 built from source and a .NET Standard 2.1 reference assembly; Unity 6000.3.x ships its own Roslyn, UTF embeds NUnit 3.5 and `com.unity.nuget.newtonsoft-json` 3.2.1. The common API surface is used deliberately, but Unity's own compile/test run remains the gate evidence | Evidence interpretation | Info — see `Docs/EVIDENCE_CS_HEADLESS.md` §5; Unity results, when produced, supersede headless ones. |
| KI-017 | Major | `REQUIREMENT_MAP` previously listed `World/RoadGraph.cs`, `World/ScatterPlacer.cs` and `World/WorldStreamer.cs` as implemented — **they did not exist** | Found 2026-10-14 while cross-checking the map against the headless compile report. **Engine-free part resolved 2026-10-16 (Batch G):** `World/ScatterPlacer.cs` (§7.6 rules, per-candidate seeding, border-safe spacing) and `World/ChunkStreamPlanner.cs` (§18.3 streaming state, hysteresis, pinning, budget, handle ledger) exist and are executed headlessly (164/164, 15/15 mutants). The `WorldStreamer` MonoBehaviour host, Addressables handles and real-terrain scatter are still missing (KI-037, KI-038). `RoadGraph.cs` was never created: road carve remains a hook | GEN-03, ARCH-03, PERF-01 (M3) | **Mitigated** — planner and placer verified headless; host and baked-terrain integration open (KI-037/038). |
| KI-018 | Major (found + fixed) | `MissionService.Restore` regressed missions after every load | Restore reset every state to Locked and `RefreshAvailability` then re-opened completed missions (e.g. Q01) as **Available** — they could be accepted again (§2.5 forbids regression). A replayed turn-in (reward key already claimed) completed the mission but left the successor Locked; unknown codes/short counter arrays were not guarded. Found while composing save/load in `CampaignSession` | Missions, every load, QUEST-01 | **Resolved** 2026-10-15 — completed codes restore as Completed, unknown codes ignored, counters normalised, `ReadyToTurnIn` re-derived from counters, replay path refreshes availability. Pinned by `ProgressionRegressionTests` + campaign reload tests; mutation check: 4 tests fail if reverted. |
| KI-019 | Major (found + fixed) | `InventoryService.Remove` mutated before failing | Removing more than available removed what it found, then returned "insufficient quantity"; `Transfer` therefore destroyed items on failure (its rollback re-add could also re-split stacks) | Inventory, transfers, banking, ITEM-01 | **Resolved** 2026-10-15 — quantity checked first; `Transfer`/`AddAll`/multi-step commands roll back exactly via `Checkpoint()`/`Rollback()`. |
| KI-020 | Major (found + fixed) | Cache collection ignored authored contents | `TransactionService.ExecuteCollect` always added exactly **1** `salvage_bundle` (caches.json: 60–300 Salvage + materials) and relied on the caller to mark the cache collected | Collection, economy pacing, QA 2/3 | **Resolved** 2026-10-15 — `IPickupCatalog` (`CampaignContent` loads caches.json); all stacks placed atomically or nothing; collected flag set in the same commit; unknown pickups are typed `ContentMissing`. |
| KI-021 | Major (found + fixed) | Camp establishment not atomic; camp deposit moved only scrap metal | `EstablishCamp` removed the kit and emitted an event but never activated the camp (no subscriber existed) — the QA-10 failure mode. `CampService.Deposit` transferred only `scrap_metal` and ignored the result | CAMP-01, QA 10 | **Resolved** 2026-10-15 — activation inside the same commit (unknown/already-active sockets keep the kit); shared `CargoSettlement` banks Salvage + escrow and stores every material that fits (500 kg). |
| KI-022 | Major (found + fixed) | Crafting never charged the recipe Salvage fee | `CraftingService.TryCraft` had no wallet parameter: camp kit cost 0 instead of 80 (§10.4), repair kit 0 instead of 20. The QA-17 arbitrage test inspects definitions, so it could not see this | Economy, ITEM-02 | **Resolved** 2026-10-15 — fee validated before consuming and charged in the same rollback unit. |
| KI-023 | Major (found + fixed) | Hidden static singletons prevented per-slot state | `MissionService` had a private constructor + `Global`; `TransactionService` research used `ResearchService.Global`. Three save slots (§1.4) could not hold isolated progress | ARCH-01/02, FLOW-03 | **Resolved** 2026-10-15 — public constructor; `TransactionDependencies` injection; `CampaignSession` owns one instance per slot (D-019). `Global` remains only for legacy callers. |
| KI-024 | Minor (found + fixed) | Day cycle was 20 minutes | `SimulationTime.DayLengthSeconds = 1200`; §7.7 targets 48 real minutes | Time of day, weather visuals | **Resolved** 2026-10-15 — 2880 s; `Restore()` wraps and sanitises NaN. |
| KI-025 | Major | Researched stat effects reach Unity physics only partially | **Partially resolved 2026-10-15 (D-030)** as before; **Narrowed 2026-10-21 (D-041)** as before. **Narrowed again 2026-10-21 (Batch N, D-044):** the per-wheel friction complaint was already fixed by DEF-005 (each wheel resolves `GripFor` on its own surface); the remaining gaps are now closed at the code level — engine-free `WheelRigMath.FromStats` translates resolved travel/clearance/damping/winch into rig settings, `VehicleController.ApplyEffectiveStats` writes them to the WheelColliders (change-gated), the driver calls it from `ApplySessionToVehicle`, and the friction/brake formulas moved into `WheelRigMath` verbatim. Headless evidence: 278/278, 8/8 mutants (`Docs/evidence/rig-stats-seam-2026-10-21/`). **Still open:** nothing on the Unity side has executed — `ApplyEffectiveStats` is syntax-checked only (KI-026); spring/damper/friction numbers are authored starting points, not calibrated physics; center of mass is deliberately not set (§4.2 calibration-scene solve); winch *force application* (anchor search, pull) is still unimplemented — only reach/force capability now reaches the rig | UPG-01 runtime, VEH-03, DRIVE-02 | Open — M1 calibration in-editor: skidpad/ledge tuning of the applied values, COM solve, winch pull. |
| KI-026 | Minor | Campaign Unity glue is syntax-checked only | `CampaignHost`, the slot UI in `TitleFlowHost`, `VerticalSliceDriver`, `SceneBuilder.BuildVerticalSlice`, `ProjectSetup.CopyCampaignContent`, 2 new PlayMode tests and 2 new editor tests have never been compiled or run by Unity. A scratch type-check against hand-written UnityEngine stubs passed and caught one real ambiguity (`UnityEngine.Pose`, fixed with an alias), but stubs cannot detect real API drift | M2 scene flow | **Resolved for compilation 2026-12-27 (owner gate remains for execution)** — the campaign glue lives in `Wayfinder.Presentation`/`Wayfinder.Campaign`, both of which Unity compiles in every cloud build, and the APK that build produces has been installed and run on a Moto G45 (KI-006). Driving it end to end is still an on-device PlayMode/owner task. |
| KI-027 | Minor | Slice placements are compact and the slice ground is flat | Content `positionHint`s for forest landmarks/caches cluster within ~260 m of the home garage (KI-008), so most of the 1,024 m area is empty and trips are short; the greybox scene has a flat ground plane plus one hill, a ford and a mud patch — no heightfield terrain | M2 slice feel, 30-minute target | Open — M3 route validation/WorldBaker may move positions (ids stable); terrain bake needed before slice playtests. **Status 2026-12-27 — terrain-bake half Resolved.** The mainland heightfield is generated and consumed by `WorldStreamer`/`ExplorationMap` at runtime, and `MainlandWorldTests` exercises the baked heights; ids stayed stable, which is what the row asked for. Slice playtests remain owner/device work (KI-001). |
| KI-028 | Minor | Storage/modules/hub travel simplified for the slice | **Hub travel and per-camp storage closed 2026-10-21 (Batch J, D-039/D-040).** `CampaignSession.CurrentHubId` + `TravelToHub(destinationHubId, inWater, inDeepMud)` implement §10.4: free and instant, only from an activated garage or camp, only to another activated hub whose content declares the `hubTravel` service, never out of water or deep mud (full rescue is that way out), never re-basing the extraction target mid-expedition, and committed only with a verified save (full rollback otherwise). `SpawnFor` now resolves activated camp sockets, so a session parked at a camp departs from that camp. `AtGarage` separates "parked at a garage" from "parked", so a camp offers save/deposit/fuel/repair supplies/time of day/map/hub travel but no research, mission board, contracts, loadout, crafting or selling. Camp storage is per-camp (`CampStorageFor(campId)`, capacity from that camp's `storageCapacityKg`), persisted as `campStores` at **schema 2** with the project's first migration merging the pooled v1 `campStorage` into the first activated camp (or into garage storage when none exists) — no unit lost (§17.5). **Closed 2026-10-21 (Batch K, D-041):** §10.2 module *slot equipping* is implemented — one module per named slot plus two utility slots, tire sets mutually exclusive and unlocked by research, `EquipModule` / `UnequipModule` / `SelectTireSet` as garage-only critical commands with the QA case 9 over-capacity refusal, the fitted loadout and mounted set persisted additively, and pre-slot saves reconciled to the highest tier per slot. Two content defects found while wiring it are fixed: nothing ever set `Stat.RockTires` (the Rock set was unreachable in every save) and §11.2 tier 20 dropped Engine Tune I's ×1.10 torque curve when it took the engine slot. **Closed 2026-10-21 (Batch L, D-042):** §10.4's *community logistics* half is implemented — `HubStore(hubId)` resolves where a hub keeps property (every garage shares the one unlimited store, each camp its own), `LogisticsHubs()` lists activated hubs deterministically, and `TransferToHub` / `TransferFromHub` move stacks free and instant, only while at a hub (the pre-existing `GarageService.TryLogisticsTransfer` gate is called, not reimplemented), only between *activated* hubs, never a protected ledger object, never a no-op (garage↔garage and self-transfers are refused `WrongState` with a detail that says why), and only with a verified save, rolling back completely otherwise. The garage panel gained one row per hub with used slots, mass and capacity (§10.4 "show capacity"). **Not covered:** hub travel, loadout and logistics transfers have no verified Unity UI yet (KI-026 — the slice driver exposes them, syntax-checked only), and `DepositAtCamp` did not require physical proximity to that camp — **closed 2026-12-29**: `CampProximityRules` + `CampaignSession.IsWithinDepositRange` refuse a deposit from more than the camp's socket radius + 2 m (or 12 m when unauthored) with `FailureReason.TooFarAway` and a plain-language detail, while the field prompt's own context (`ActiveCampContextId`, only set when the prompt is offered in range) is accepted. | CAMP-01, UPG-01, ITEM-01 | **Resolved 2026-10-21** — hub travel + per-camp storage + module slot equipping + hub-to-hub community logistics Verified (headless): 28 + 23 + 15 new tests, 27/27 (Batch J) + 27/27 (Batch K) + 18/18 (Batch L) mutation checks, 254/254 suite. UI verification still needs Unity (KI-026). |
| KI-029 | Minor | Map terrain comes from the slice manifest, not baked data | `SliceMapTerrain` rebuilds the greybox from `vertical_slice.json` (flat ground, 8 m hill, ford, mud, arrival pad), so the map's relief and the reveal line-of-sight are only as rich as the greybox. The map sheet covers the 1,024 m slice area; cells outside it count toward mainland % but are not drawn, and outside the area heights are unknown (NaN, never occlude). Forest/meadow colour variation is not invented. | MAP-01/MAP-04 fidelity | Open — M3: implement `IMapTerrainSource` over the baked heightfield/minimap tiles and pass `fullMainland: true` to `ExplorationMap`. **Status 2026-12-27 — Resolved.** `IMapTerrainSource` is implemented and wired: `ExplorationMap` takes `fullMainland: true` for all 96 × 96 cells and `MainlandWorldTests` drives the full-mainland path (`var fullMap = new ExplorationMap(session, terrain, fullMainland: true)`). |
| KI-030 | Minor (**pathing + driven-road knowledge closed 2026-12-29; UI unverified**) | No route graph: routes and return estimates are straight-line estimates | `RoutePlanner` (`Campaign/Map/RoutePlanner.cs`) now plans over the authored `MainlandRouteGraph`: nearest node within 400 m of each end, Dijkstra over the passable edges for the vehicle's capability band, tide depth vs the 0.55 m wading ceiling and the unlocked infrastructure flags, then the real edge geometry (authored waypoints, so a road that wanders is drawn wandering). The map draws that polyline **solid** and the return estimate uses the driven distance; when no graph, no legal path, or a road longer than 2.2 × the 1.3 × straight-line estimate exists, it keeps today's **dashed** straight line and says so in the legend — the map never draws a road the vehicle cannot drive. `VerticalSliceDriver` attaches `WorldStreamer.Routes` to the session at start-up. **Driven-road knowledge (same batch):** `RouteKnowledge` learns every authored edge the vehicle comes within 14 m of, sampling on a 10 m stride inside `UpdateVehicle`, and persists as the additive `drivenRouteEdgeIds` list (an older save simply knows no roads). The map now has three honest styles — a road already driven is **solid**, a planned road not yet driven is a **faint dotted line along the same alignment**, and no road is the **dashed** straight-line estimate — and `PruneTo` drops ids a re-baked network no longer contains. **Shipping:** `routes.json` was never copied into `Resources/Content`, so no player build had a network at all — it is now `CampaignContent.OptionalFiles[0]`, copied by `ProjectSetup.CopyCampaignContent`, loaded by `CampaignHost` when present, and parsed lazily by `CampaignSession.EnsureRoutes()`; a content directory without it still loads (tests use minimal ones). **Two more routing rules** came out of running the real network: access legs may not be more than half the route (`MaxAccessShare`, the road has to serve the trip) and trips under 600 m (`MinRoadTripMeters`) are never pinned to the network. **Still open:** none of the map drawing has been seen in Unity (KI-031) | MAP-04, §13.4 routes | **Partially resolved 2026-12-29** — planner, driven-road knowledge, shipped network + 8 new EditMode tests (road/off-road/band/detour/session/knowledge/persistence). UI unverified (KI-031). |
| KI-031 | Minor | Map/minimap Unity UI is syntax-checked only | `MapTextureBinding`, `MapGlyphs`, `MinimapView`, `MapOverlayView` and the `VerticalSliceDriver` map wiring were never compiled or run by Unity. A scratch stub type-check against the real Wayfinder assemblies passed, but it cannot detect Unity API drift. Unverified: real touch pinch and long-press feel, `RectMask2D` clipping, the 1 MB texture upload cost at ≤ 4 Hz on a phone, and rich-text legend glyphs in `LegacyRuntime.ttf`. The map pause now goes through `ScreenFlowController` (`PushModal`/`TryCancel` hold a real `PauseTokenRegistry` token) and `VerticalSliceDriver.ApplyFlowPause` is the single writer of `Time.timeScale` for overlays, with `AppStateForCurrentScreen` reporting `AppState.MapPaused`; still unverified in Unity, and only the map uses it so far. Map strings are English literals (no localization keys yet) and have no TalkBack/VoiceOver labels | MAP-04, UI-01, §19 | Open — first editor open: run `MapPlayModeTests` (2), then play: M / minimap tap → pinch, pan, long-press → place → route → close. |
| KI-032 | Major | Researched Trail Tires I grip and Engine Tune torque had no effect anywhere | `VehicleStatsResolver` recorded the `DirtGravelGrip` ×1.10 modifier but never composed it into grip, and `Powertrain` read only the base torque curve, ignoring the resolved `PeakTorqueNm`. Both upgrades were bought and displayed but changed nothing | UPG-01, §11.1 tiers 1 and 10 | **Fixed 2026-10-15** (D-030): `VehicleStatsResolver.GripFor` (all-terrain set on packed dirt/gravel only) and `Powertrain.ResearchTorqueScale`. Regression tests `TrailTiresI_…_KI032` and `EngineTune_…_KI032`; both re-introductions are caught by the mutation check. |
| KI-033 | Minor | The free cloud build route has not produced an APK | **Executed 2026-10-15 (Batch F):** five owner dispatches reached *Unity 1 of 2: Setup Project* and failed with `Build failed with exit code 1`. Run 38754979851 exposed the Unity Input System 1.12.0 `BuildTarget.ReservedCFE` error; the manifest is now repinned to 1.20.1 (D-031), but that fix remains unverified (KI-036). Run 38858427636 then stopped before Unity because preflight wrongly required `UNITY_LICENSE`; preflight now accepts account credentials or a license file. Runs 38875757162, 38880573866 and the three of 2026-10-18 (39139527909/39141218150/39141401948) all reached Setup and failed; none could be diagnosed, because the log fetcher was defeated by gh's escape-sequence guard (KI-041, fixed by D-036 — probe `--allow-escape-sequences`, sanitise the log, save a 400-line excerpt). | M0 gate (KI-006), build pipeline | Mitigated — preflight and diagnostics code corrected and now rehearsed against a faithful gh ≥ 2.63 stub; still open until a run verifies package resolution/build and produces an APK. **Status 2026-12-27 — Resolved.** The preflight suite now runs in every build job and passes there; a real dispatch reaches `ProjectSetup.Setup`, compiles all 12 assemblies, resolves the package lock and produces the APK (run `53165781198`) plus the Windows EXE (run `53169317955`). |
| KI-034 | Major (**one concrete error found 2026-10-19; the rest still uncompiled**) | The four Unity-facing Wayfinder assemblies have still never been compiled by Unity | They sat behind the failed `Unity.InputSystem` assembly, so Unity aborted before reaching them: `Wayfinder.Platform`, `Wayfinder.Presentation`, `Wayfinder.Editor` and the EditMode/PlayMode test assemblies remain **parse-checked + stub-type-checked only**. The six engine-free assemblies *are* Unity-compiled (Batch F). The 1.20.1 repin (D-031) removed the blocker that was hiding them, so **runs 39139527909 → 39141401948 are the first in which Unity reaches them** — and each dies in 5–6 min with **no `wayfinder-editor-failure.log`**, i.e. before `ProjectSetup.Setup` can throw. **Found by source review (PR #15):** `Wayfinder.Editor`'s `ContentImporter.cs` uses `Newtonsoft.Json.Linq` (`:112`, `:135`, `:162`, `:171`, `:181`, `:204`) but the asmdef did not reference `Unity.Newtonsoft.Json`; Unity requires direct references, so this is a CS0234 that aborts batchmode before `-executeMethod` — exactly the observed shape, and now fixed. The other ~22 files (touching `UnityEngine.InputSystem`, `UnityEngine.UI`, `UnityEngine.EventSystems`, URP and `UnityEditor`) remain uncompiled by Unity, and stub type-checks cannot detect real API drift | M0/M1/M2 Unity glue, KI-026/KI-031, and KI-041 | **Resolved 2026-12-27** — the four Unity-facing assemblies compile under a real editor: `Setup Project` builds the scenes and `BuildAndroidDev` produces an APK in the green `Android APK (free cloud build)` runs on 2026-12-31 (PR #67 merged into `main` at `ae41b36`, PR #68 at `21a90a3`). The Input System repin (D-031) held. |
| KI-035 | Minor | The agent cannot dispatch the cloud build | The installed GitHub token returns `HTTP 403: Resource not accessible by integration` for `POST /repos/.../actions/workflows/{id}/dispatches` (no `actions: write`), even though it can push and open PRs | Build iteration speed | Open — the owner runs **Actions → Android APK (free cloud build) → Run workflow** (a branch can be selected), or grants the integration `actions: write`. |
| KI-036 | Minor | The Input System 1.20.1 repin is reasoned, not yet executed | 1.20.1 is the newest 1.x (2026-10-05, package minimum `"unity": "6000.0"`); the `ReservedCFE` reference is gone from 1.13.1 on, verified in upstream source. **Narrowed 2026-10-19:** *resolution* is now unlikely to be the problem — runs 39139527909 → 39141401948 each ran Unity for 5–6 minutes and left four shader-compiler logs behind, which a UPM resolution failure would not reach. What is still unproven is that 1.20.1 **compiles** on 6000.3.26f1, and that is now folded into KI-034/KI-041. Fallback ladder if 1.20.1 fails: 1.16.0 (first release with an explicit Unity 6.3 fix) → 1.14.2 → 1.13.1. **Never** 1.12.0/1.13.0 | Build pipeline, D-031 | Open — narrowed; a fresh dispatch with the fixed fetcher (D-036) reports resolution *and* compile results. **Status 2026-12-27 — Resolved.** Package resolution is verified by those same green runs — Unity imports the pinned Input System / URP set, writes `Packages/packages-lock.json`, and the log is uploaded with every build. |
| KI-037 | Major (narrowed 2026-12-27) | No Unity host drives the streaming planner with real handles | `ChunkStreamPlanner` is pure C# and tested against a simulated host (`StreamHostSim`). `Platform/WorldStreamer.cs` is a real MonoBehaviour host: it calls `Step`, builds each chunk's heightfield mesh, instantiates verified props and set-pieces, and frees the chunk mesh on unload — driven by `VerticalSliceDriver`. **Resolved 2026-12-27:** chunk builds were synchronous *per activation*, so crossing a corner could build four meshes, colliders and materials in one frame. `World/ChunkBuildScheduler.cs` (engine-free) now dedupes, orders nearest-first and hands out one build per frame (`MaxChunksPerFrame`), with a single four-chunk warm-up drain so the starting 3 × 3 area still fills at once; `Activate` queues, `Deactivate`/`Cancel` drop, and props keep their own 12-per-frame `PropSpawnQueue`. The HUD side of the same issue — a 16:9-only layout that folded under a notch — is fixed by `Presentation/HudLayoutRules.cs` (`Screen.safeArea` insets, seven boxes, anchor fractions only so `CanvasScaler` remains the sole font scaler) plus the `hud.streaming.loading` badge shown while `CurrentChunkPending`. **Still open:** loads are synchronous — no Addressables, so no in-flight cancellation, no handle release and no "loading hold" scene gate (the badge is text, not a gate); and no PlayMode test has crossed chunks repeatedly against real handles. QA case 12 is verified at planner level and by arithmetic, not on a device | M3 gate, PERF-01, QA-01 case 12 | **Narrowed** — write the Addressables host when a Unity cloud run can compile it, then a PlayMode test: repeated crossings with real handles, plus a screen capture of the 20:9 HUD on the notched target. |
| KI-038 | Minor | Scatter is verified on an analytic flat surface, not on baked terrain | `ScatterPlacer` takes an `IScatterSurface` (height, slope, road-edge distance, reserved pads). The tests use one flat plane, one straight road and one reserved disc. Real density, slope limits on the baked heightfield, road-carve geometry and POI footprints are unmeasured. Caches and landmarks are not placed (they need validated sockets, §7.2 step 9) | GEN-03, §7.6 | Open — implement the baker's `IScatterSurface` in `Editor/WorldBaker.cs` and record density/slope statistics per biome. |
| KI-039 | Blocker (found + fixed) | The build diagnostics were blind: run 38875757162 produced **zero** useful diagnostic annotations | Run 38875757162 proved that game-ci logs Unity to `/dev/stdout`, while the workflow attempted to read nonexistent `Logs/Unity-Setup.log`; only worker/shader logs survived. The new diagnose job downloads the finished build job log, and the reporter identifies inspected files and missing editor logs. Follow-up run 38880573866 exposed a second gap: when only worker logs existed, the missing-log error suppressed their tail; the reporter now emits a separately labeled workspace-log tail. Its diagnose attempt still used pre-PR-#12 code and did not preserve the underlying download error. The current manual workflow also pre-creates `error_logs/apk-build-errors.log` and uploads the raw log and report in `Wayfinder-APK-error-logs`. | Every cloud-build failure since D-033 | **A third gap was found and fixed 2026-10-19 (D-036):** the fetcher itself never received a byte, because `gh api` refuses raw bodies containing terminal escape sequences (KI-041). All three layers are now covered by regression tests — 91/91 diagnostics tests, 19/19 mutations for this batch and 22/22 for Batch H, plus a six-part dress rehearsal that reproduces the refusal with the *old* fetcher, downloads over both paths with the new one, and shows with an unsanitised control why sanitising is load-bearing. Still **not verified in CI**; a dispatch is what proves it. **Status 2026-12-27 — Resolved, and the diagnostics proved themselves.** The `Explain the Unity result` job now re-emits the downloaded log's first real errors as **annotations**; that is how `CS0029` in `PlayerSettings.GetScriptingDefineSymbols` was found (KI-076) on a run whose artifacts were unreachable, in one pass instead of a guessing game. |
| KI-040 | Minor | GameCI cannot auto-detect the Android API level for this project | `dist/platforms/ubuntu/entrypoint.sh` greps `ProjectSettings/ProjectSettings.asset` for `AndroidTargetSdkVersion`; this repository does not commit that file (KI-004/005), so the SDK manager is asked for `platforms;android-` and logs `Warning: Failed to find package 'platforms;android-'` (seen in run 38754979851). The Unity image ships an Android SDK, so it is a warning, not the failure | Step 2 (APK build) | Open — harmless today. Fix by committing generated `ProjectSettings.asset` after the first editor open, or by setting the `androidTargetSdkVersion` input (the CLI then passes `platforms;android-<n>` to sdkmanager). Do not guess the level before Unity has written one. |
| KI-041 | Blocker | Why the Unity Setup Project step fails is still unknown — but the reason it stayed unknown is found and fixed | **2026-10-19:** three consecutive runs (**39139527909**, **39141218150**, **39141401948**) each failed in *Unity 1 of 2: Setup Project* after 5.3–6.5 min, and each diagnose job reported the same refusal 12 times: `the response contains terminal escape sequences; pass --allow-escape-sequences to output it anyway`. `gh api` guards raw non-JSON bodies and a Unity job log is full of ANSI colour and `\r` redraws, so **nothing was ever written** — and redirecting stdout does not bypass the guard (`bodyWriter != io.Discard` in `cli/cli`'s `pkg/cmd/api/api.go`). The "needs `actions: read`" hint in that notice was wrong: the permission was granted, the CLI refused the payload. Fixed (D-036): the fetcher probes `gh api --help` for the flag, passes it when supported, sanitises escape sequences/`\r` out of the log it saves, writes a 400-line `.excerpt` tail for the artefact and reports the byte delta it stripped. **What the run data does establish:** Unity really ran for minutes; four shader-compiler logs (`buildPlatform=13`) survived, so packages resolved and import was under way; and **no `wayfinder-editor-failure.log` exists**, so `ProjectSetup.Setup` threw no C# exception — the cause is earlier than our entry point (compile error, licence, unresolvable `-executeMethod`) or the process was killed. **Root cause identified from source (PR #15, merged mid-batch): KI-034 was right about the shape** — `ContentImporter.cs` uses `Newtonsoft.Json.Linq` at six places while `Wayfinder.Editor.asmdef` did not reference `Unity.Newtonsoft.Json`, and Unity asmdefs require *direct* references. That is a CS0234 in an Editor-only assembly, which aborts batchmode **before** `-executeMethod` and so leaves no breadcrumb — matching every observation above. The reference is now added. | M0 gate (KI-006), every cloud-build diagnosis | **Narrowed to one unverified fix.** Diagnostics: 91/91 tests, 19/19 mutations, 22/22 for Batch H, dress rehearsal green over both download paths (`Docs/evidence/cloud-build-2026-10-19/`). The asmdef fix is reasoned from source, **not compiled by Unity**, and a second error may hide behind it. One dispatch now yields either an APK or `file=…,line=…,col=…` annotations. **Status 2026-12-27 — Resolved.** The fetcher downloads the whole job log in a real run (`Explain the Unity result`: 5,630 lines / 545,313 bytes for run `53164190352`, 20,352 lines / 2,234,826 bytes for run `53165781198`), sanitises it and annotates from it. |
| KI-042 | Minor | The Unity `Library` import cache can never warm up while the build fails | `GET /repos/{owner}/{repo}/actions/caches` returns exactly **one** entry (`game-ci-cli-v0.1.72-linux-x64`, 37,856,426 B); there is no `Library` cache. `Post Reuse Unity's import cache from earlier runs` is **skipped in all four recent runs** because the pinned `actions/cache@55cc834` declares `post-if: "success()"` (verified in its `action.yml`), so the cache is saved only when the whole job succeeds. Consequence: every dispatch pays a full cold import of URP/Addressables/Localization/Cinemachine/Input System, and restore takes 0.00–0.02 min. **Not a cause of any failure** — the Unity step still runs 5–6 min. Deliberately left alone: `actions/cache/save` with `if: always()` would cache a `Library` written by a *failed* import, adding an uncontrolled variable to a diagnosis that is not finished (D-036) | Cloud-build runtime/cost, `Library` cache key in `.github/workflows/android-cloud-build.yml` | Open — revisit after the first successful Unity run, when a warm cache is both safe and useful. |
| KI-046 | Minor | The item and recipe tables exist twice: hardcoded C#, and JSON the runtime never loads | `ItemCatalog` (19 items, `Progression/InventoryService.cs:40`) and `CraftingService.Recipes` (4 recipes, `Progression/EconomyService.cs:582`) are hardcoded, while `items.json` / `recipes.json` are read only by `validate_content.py`, `Tools/Balance/economy_sim.py` and the editor's `ContentImporter` (which merely collects ids). `CampaignContent.RequiredFiles` lists neither file, so every price, mass, stack-size, protected-ledger and arbitrage rule this project validated applied to content the game ignores — DEF-016's shape, which the validator's own header warns about. The two tables do agree today. **Mitigated 2026-10-21 (Batch M, D-043):** `EconomyArbitrageTests.TheItemTableInCodeMatchesTheContentFile` and `TheRecipeTableInCodeMatchesTheContentFile` compare every field of every entry, so they cannot drift without a failing test (mutants M3–M6 each drift one field and are caught). **Not fixed:** the duplication itself. The real fix is to load both files through `CampaignContent` and delete the hardcoded tables, which needs a Unity-side load path and a check that no save references an item id absent from content. | `Progression/InventoryService.cs`, `Progression/EconomyService.cs`, `Content/items.json`, `Content/recipes.json`, `Tools/Validation/validate_content.py` | Open — mitigated by executed parity tests (12 new tests, 12/12 mutation checks, 266/266 suite). **Status 2026-12-27 — Resolved for the parity contract.** The executed parity tests live in the suite that runs on every push (`run_all_checks.py` 9/9, headless `708/708`), and the LEVEL 0 invariance they protect is now also asserted per platform by `PlatformRealismProfileTests`. |
| KI-047 | Minor (resolved 2026-12-27) | Relics exist in content but are placed nowhere in the world | `relics.json` defines 25 relics — five per biome — with ids, biomes, name keys, reward keys **and** `positionHint` coordinates; `CampaignContent` parses them into `RelicDefinition.Position`, `SensorScan` sweeps uncollected relics, `SliceFieldController` offers "Hold to recover relic" within its radius and `CollectRelic` claims the reward key. What was missing was proof, and the proof found a real defect: **two of the five wetlands relics stood in the forest** (`relic.wetlands.01` at 1103,884 and `.05` at 1126,1527 — `WorldHydrology.NearestBiome` puts both in Forest), which made the forest set seven relics deep and the wetlands three while the Atlas counted each set as five. Both are re-placed inside the wetlands band (1600,1000 and 3600,1000), and `RelicPlacementTests` now pins the whole set: five per biome, relic and set agree, every relic inside the world and above water, no two closer than 250 m, the sensor pulses at the relic and stops after collection, and a collected relic reaches the expedition certificate | `Content/relics.json`, `Campaign/CampaignContent.cs`, `Campaign/CampaignSession.Map.cs`, `Campaign/SliceFieldController.cs`, Atlas relic counts | **Resolved** — 7 new EditMode tests (621/621). Still open and now documented instead: a relic has no distinct world prop, so it is found by the sensor and the field prompt rather than seen; and the positions are anchors until the M3 world pipeline re-places them (KI-008). |
| KI-048 | **Blocker for the M4 finale gate** | §8.4's 60% finale coverage gate is unreachable from the story content that ships | §8.4 requires "target progression tests must show that story routes plus reasonable detours can achieve 60%; otherwise adjust route exposure or the threshold". The test now exists (`CampaignExplorationProgressionTests.StoryRoutesPlusEveryPlacedDetourDoNotReachTheSixtyPercentGate`) and the answer is **no**. Measured: playing Q01–Q04 end to end reveals **1.22%** of countable cells (112); adding every detour content places — each landmark, cache, site, garage and camp socket, plus each checkpoint route walked at 32 m steps, 332 reveal stops — reaches **7.22%** (665 of 9216). The gate needs 60% (5530 cells). **Two compounding causes.** (1) The slice places only **one** checkpoint route (`route.forest.ford`, 2 checkpoints) and 15 positioned points, while missions Q05–Q20 have no placed sites at all, so there are no story routes to drive for most of the game. (2) `BakeCountableMask` keeps every cell whose base height is above sea level, and on the canonical seed **none falls below it**, so the mask counts all **9216 = 96×96** cells — its own doc comment says "excluding ocean/decorative cliffs" but nothing is excluded. The denominator is therefore the whole map, not the playable region. **Not fixed, deliberately:** lowering the 60% threshold would falsify a blueprint number for the full game to make a vertical-slice test pass, and shrinking the mask to the slice's bounding box would game the metric. Both real fixes need the full route graph (KI-030) and a sea-level/bake decision (KI-027/038), which are M3. | `Progression/DiscoveryService.cs` (`BakeCountableMask`, `MapCoveragePercent`, `MeetsFinaleMapRequirement`), `Content/vertical_slice.json`, `Content/sites.json`, M4 finale gate | Open — measured and pinned by an executed test (D-046). Blocks the M4 finale gate, not M2. **Status 2026-12-27 — Resolved.** The row trailed the fix: the §8.4 target was measured and re-pinned on 2026-10-21 (`e70b6c4`, see the section below). `CampaignExplorationProgressionTests` fails the build if the shipped content cannot reach the threshold. |
| KI-056 | Major (found + fixed 2026-12-29) | Engine object created in a MonoBehaviour field initializer | `VolumetricConeView` did `readonly MaterialPropertyBlock _properties = new MaterialPropertyBlock();`. The first real Unity cloud build (run `52521005882`) threw `CreateImpl is not allowed to be called from a MonoBehaviour constructor` for the two avenue scenes and left the field null, so every LEVEL 7 cone draw would have thrown a `NullReferenceException` per frame. Nothing headless could see it: not a type or syntax error, only a Unity lifetime rule. | LEVEL 7 cones, editor/player console | **Resolved** — block created lazily on first draw; new static gate `Tools/Build/monobehaviour_lifecycle_check.py` (+ 7 tests) fails any MonoBehaviour/ScriptableObject field-level `new Material/Mesh/MaterialPropertyBlock/Texture2D/RenderTexture/ComputeBuffer/GraphicsBuffer`. |
| KI-057 | Major (new 2026-12-27) | Phase B2's Unity half is written but no editor has compiled, attached or rendered any of it | Ten new files (weather shader + view, wheel spray, dynamic-light rig, contact shadow, vehicle lamps, wet-ground materials, AO controller, split-tone rules, benchmark harness) pass `headless_cs.py all`, `unity_type_check.py` and 366 unit tests, but stub typing cannot prove that URP 17.3 accepts the reflection-written SSAO settings, that `WeatherStreaks.shader` compiles in Unity's shader compiler, or that the split-tone component resolves at runtime. | LEVEL 4-9 look, capture pairs, per-LEVEL FPS | **Open** — first Unity cloud build after this PR must show 0 shader errors and a clean `ProjectSetup.Setup`; then the KI-050 capture session produces the evidence. **Status 2026-12-27 — compilation half CLOSED; runtime half open.** Run `53169317955` compiled every shader into both artifacts (no `error CS`, no shader errors, `ProjectSetup.Setup` green). Whether each LEVEL *looks* right, and at what frame rate, is `Open (Owner / Device Gate)` and needs the KI-050 capture session. |
| KI-058 | Major (found + fixed 2026-12-27) | Benchmark "1% low FPS" reported the fastest frames instead of the worst | `FidelityBenchmark.Summarise` sorted frame times ascending and then read `samples[ceil(n*0.99)-1]` — for a 99 fast + 1 stalled capture that is index 98, i.e. a 10 ms frame, so a 100 ms stall vanished from the table and the 1% low *matched* the average. The new `Benchmark_ComputesPercentilesAndExportsTables` test caught it on its first run. | Prompt 10's per-LEVEL FPS table | **Resolved** — the tail is now counted back from the last (slowest) sample (`SlowestOfTail`); the test pins 1% low = 10 fps for that capture. |
| KI-059 | Major (found + fixed 2026-12-29) | Hand-written URP stubs declared four `ShadowsMidtonesHighlights` members with the wrong parameter type, so LEVEL 9 could not compile in real Unity | The cloud build's four `CS1503`s were all `MinFloatParameter` → `ClampedFloatParameter` conversions in `VisualFidelityDriver`. The stub had invented `ClampedFloatParameter` for `shadowsStart`/`shadowsEnd`/`highlightsStart`/`highlightsEnd`; real URP 17 uses `MinFloatParameter` (lower bound only). `unity_type_check.py` cannot catch this class of error by construction — it type-checks against the stubs. | LEVEL 9 grade, `Wayfinder.Presentation` compile | **Resolved** — stub corrected, driver writes through `SetMin(MinFloatParameter)`; gate 6 now reproduces the real signature so a future drift in the same member fails headlessly. |
| KI-060 | Major (found + fixed 2026-12-29) | Shaders resolved by name at run time are stripped from player builds unless they are always-included | `VolumetricConeView` and `WeatherStreaksView` call `Shader.Find("Wayfinder/SoftCone")` / `Shader.Find("Wayfinder/WeatherStreaks")`, but nothing referenced either shader: no material asset, no `Resources` entry, no scene. The editor always finds them; a player build strips them, so on the phone both levels would have silently taken their fallback (no cones / URP Unlit weather) while the editor looked correct. | LEVEL 7 cones and LEVEL 8 weather on device | **Resolved** — `ProjectSetup` now pins `Wayfinder/WeatherStreaks`, `Wayfinder/SoftCone` and `Wayfinder/InstancedLit` into `GraphicsSettings.m_AlwaysIncludedShaders` (SerializedObject, save-after, warn-not-fail). |
| KI-060b | Minor (open) | The always-included pin is itself unverified in the produced APK | The build log that would show the always-included list is not downloadable in this sandbox (blob storage), so the pin is verified only by the editor path compiling and running cleanly in `ProjectSetup.Setup`. | Weather/cone rendering on device | **Open** — first device run should show the LEVEL 7 cones and LEVEL 8 streaks, not the fallbacks. |
| KI-061 | Major (**found + fixed 2026-12-29**) | `WheelSprayView` fed a non-instanced material to `Graphics.DrawMeshInstanced` | `SprayMaterial()` built the mud and snow materials without `enableInstancing`, while `Draw()` batched every particle through `Graphics.DrawMeshInstanced` — an `InvalidOperationException` every frame at LEVEL 8+ once spray emits (and no spray at all if Unity rejects the batch instead of throwing). The materials now enable instancing where they are created, and `Draw()` goes through `InstancingReady(material, which)`, the same defensive guard `WeatherStreaksView` already used, recording `LastNote` instead of throwing inside a frame | LEVEL 8 wheel spray, prompt 9 | **Fixed** — `RuntimeShaderCoverageTests.EveryDrawMeshInstancedCallSiteUsesAnInstancedMaterial` fails if a new call site forgets. Unverified on device (KI-057). |
| KI-062 | Minor (**found + fixed 2026-12-29**) | Instanced scatter declared `assumeuniformscaling` while drawing stretched instances | `WayfinderInstancedLit.shader`'s forward pass carried `#pragma instancing_options assumeuniformscaling`, telling Unity to skip the inverse-transpose normal matrix. `InstancedScatterView` feeds per-instance `Vector3(p.ScaleX, p.ScaleY, p.ScaleZ)`, so tall thin lamp posts, flat wide ledges and long wires got skewed lighting normals. The pragma is removed, so normals go through the correct path at the cost of one matrix per instance | LEVEL 1 scatter batches, prompt 2/3 | **Fixed** — the shader comment names the reason so it is not "optimised" back in. Visual result unverified (KI-057). |
| KI-063 | Minor (**found + fixed 2026-12-29**) | Height fog and LEVEL 8 rain ripples never reached the ground | `WayfinderHeightFog.hlsl` was only included by `Wayfinder/InstancedLit`, so terrain chunks, trails and roads (stock URP Lit) kept the homogeneous URP fog; and `_WayfinderRippleStrength` (published by `WeatherStreaksView` at LEVEL 8) had no consumer at all, so rain never rippled a puddle. New `Wayfinder/GroundLit` shader (non-instanced, normal/metallic-smoothness/AO maps, shared height fog, procedural ripple gradient scaled by `_WayfinderRippleStrength`, wetness darkening/smoothness from `_WayfinderWetness`/`_WayfinderWetDarken`, all exactly neutral at LEVEL 0, `FallBack "Universal Render Pipeline/Lit"`). `PbrGroundShaderRules` decides which catalog ids are ground, `PbrMaterialBuilder` uses the shader only for those and only when `Shader.Find` resolves it, `WetGroundMaterials` skips its CPU retune for those materials so nothing darkens twice, and the shader is pinned (KI-060) | LEVEL 4–8 ground, prompts 4/6/9 | **Fixed** — `RuntimeShaderCoverageTests` pins the consumed globals against the shader source and the ground classification against the PBR catalog. Not compiled/seen in Unity until the next cloud build (KI-057). |
| KI-067 | Minor (**found + fixed 2026-12-29**) | Procedural clips leaked on every scene unload | `ProceduralAudio` creates its clips with `AudioClip.Create`, which makes a native object Unity does **not** collect when a scene unloads. `AmbientAudioView.ReplaceClip` freed only the bed it was replacing, and neither audio view implemented `OnDestroy`, so each Title → VerticalSlice → WorldShell round trip dropped the engine, tyre, impact, winch, bed and rain clips on the floor. Invisible on desktop (the editor process outlives the scene) and invisible to unit tests that never play. | Audio memory on a phone in a long session | **Fixed** — `ProceduralAudio.ReleaseSource` stops the source, detaches the clip and destroys it; both views call it for every source in `OnDestroy`. `AudioClipLifetimeTests` (headless source scan) and `AudioClipLifetimePlayModeTests` (editor teardown) hold the line. |
| KI-064 | Major (open 2026-12-29) | Screen-reader labels are prepared, but nothing speaks them | Phase D gives every interactive control a localized label, an optional hint and a 48 dp hit area (`AccessibleControl`, `AccessibleControls.All`), and the labels survive a language switch. Nothing in Unity reads them: TalkBack and VoiceOver only announce UI that a **native** Android/iOS accessibility bridge has registered, and Unity ships no such bridge (`AccessibilityNodeInfo` / `UIAccessibility` need a Java/Kotlin or Objective-C plugin). | Blind and low-vision players on device | **Open (Owner / Device Gate)** — 2026-12-27 (G3): the code bridge now exists. `Presentation/Accessibility/ScreenReaderBridge.cs` posts `announceForAccessibility` onto the Activity's decor view (UI thread, every call in `try/catch`), `Core/ScreenReaderRules.cs` + `AnnouncementGate` decide *when* to speak (transitions with hysteresis, 1.5 s dedupe, 0.4 s rate limit) and both are unit-tested headless. It still does **not** make controls swipe-navigable, and iOS stays deliberately silent until a native plugin exists. Nobody has heard TalkBack say a single one of these five announcements yet: that run is the gate. |
| KI-065 | Minor (open 2026-12-29) | Every sound in the game is a synthesised placeholder that has never been heard | `ProceduralAudio` builds the engine hum, tyre/wind/rain noise, the impact and winch clicks and the UI tone from deterministic math, so the mixer, buses, ducking rules and telemetry-driven pitch/volume are all exercised without shipping an audio file. Nobody has listened to them: they are compiled, unit-tested by duration/sample count, and nothing more. | Sound on device, audio quality claims | **Open (Owner / Device Gate)** — 2026-12-27 (G1/G2): the production sound is still synthesised, but the door for real audio is in and tested — `AudioClipCatalog` loads `Resources/Audio/<slot>` with a procedural fallback, and `Resources/Audio/README.txt` documents the 17 slots. Phase M5 imported eight CC0 1.0 clips (engine_idle, engine_load, tire_asphalt, impact_thud, ui_click, ui_confirm, relay_chime, contract_complete) from Kenney's GitHub starter kits and the Music Jingles pack — the pack hosts named in the brief are still unreachable, but Kenney ships the sources in Git with an explicit CC0 statement. The other nine slots stay synthesised; no reachable CC0 pack matched them, and M5 Batch 2 rewrote the synth itself (per-biome beds, gravel crunch, mud squelch, winch ratchet, warm triad, zero-crossing loop seams) so the placeholder is at least shaped like the sound it stands in for. Seven real clips nobody has heard, and three of them loop, so the first listen (and the first loop seam) is still a phone task. **Closed 2026-12-27 for `contract_complete`** (Phase H3): the slot now has a consumer — `VehicleAudioView.PlayContractComplete` resolves it through `AudioClipCatalog` (shipped CC0 jingle, synth triad as the fallback) and `VerticalSliceDriver` fires it on the `ContractCompleted` notice; the horn gained the same treatment in the new `horn` slot. Hearing either on a device is KI-074. |
| KI-066 | Minor (open 2026-12-29, narrowed) | The Spanish table is machine-authored and unreviewed, and subtitles do not exist | `Assets/Wayfinder/Content/loc_en.json` drives every HUD/map/title/settings string through `Loc`. REM-010 added the pipeline and a second table: `loc_*.json` files are discovered (copy, Resources load and settings picker all follow the file), `SettingsFile.language` selects one and falls back to English for a code the build does not ship, and `loc_es.json` ships so the path is proven end to end. What is still missing: **the Spanish table is machine-authored and has never been read by a native speaker**, and subtitle text is not implemented (the `subtitlesEnabled`/`subtitleSize` settings are carried but unused because there is no dialogue). | Localization coverage, deaf/hard-of-hearing players | **Open (Owner / Device Gate) for the language review; code side closed 2026-12-27 (G3)** — the last raw-English leaks are gone: quality tier, tide state, map region header and camp names now come from `loc_en.json`/`loc_es.json` via `Loc` (13 new keys, placeholder parity asserted), and the screen-reader announcements use the same tables. What is still open is what code cannot fix: **the Spanish table has never been read by a native speaker**, and subtitles remain unimplemented because there is no dialogue yet. |
| KI-072 | Major (narrowed 2026-12-27) | Phase H1's three new visuals have not been rendered, timed or captured | `Wayfinder/Sky` (a four-octave value-noise cloud plane, a star field, a Mie halo), the puddle slope gate in `Wayfinder/GroundLit` and the instanced mote field are proven by 28 `NextGenAtmosphereTests` (elevation curve, colour ladder, weather grading, fill/dry hysteresis, slope gate, wrap box, hash determinism). **Narrowed:** the first cloud build of this branch (run `53147091120`, Unity `6000.3.26f1`, 2027-01-01) compiled both shaders with 0 shader errors, ran `ProjectSetup.Setup` cleanly and produced a 64 161 209-byte `Wayfinder-dev.apk` — so the HLSL is valid URP 17.3, not just plausible. What remains is exactly what a build cannot prove | LEVEL 5-9 look, the H1 claim itself, per-LEVEL FPS | **Open (Owner / Device Gate)** — no frame has been rendered, no capture pair exists and `DynamicGI.UpdateEnvironment()` on its 20 s budget has never been timed on a phone. The KI-050 capture session (LEVEL 0 vs 5 vs 9) is what closes it; until then this PR claims logic and compilation only, never a look or a frame rate. |
| KI-073 | Major (new 2026-12-27) | Phase H2's chassis articulation, lamps, exhaust and cameras have never been seen or felt | `VehicleVisualDynamicsRules`/`View`, `VehicleEffectsRules`/`View` and `CameraModeRules` are proven by 21 `VehicleRealismAndCameraTests` (angle clamps, hysteresis-free spring settling, idle fade, shift kicks, every lamp state, hazard timing, plume darkness, mode cycling, FOV clamping, spring arm, shake decay, HUD safe area and EN/ES parity), and `unity_type_check` compiles them — but nothing has rendered a frame. Tuning numbers (4.5°/5.5°/6.5°, 23 Hz, 1.5 Hz, 60°→72°) are reasoned, not validated against a driver's eye | LEVEL 4-7 look and feel, camera comfort, per-LEVEL FPS | **Open (Owner / Device Gate)** — the first Unity build after this PR proves compilation; the KI-050 capture session plus a Moto G45 lap with each camera mode is what closes it. No claim about feel or frame rate is made until then. **Status 2026-12-27 — compilation half CLOSED by run `53169317955` (both artifacts green).** The runtime half stays `Open (Owner / Device Gate)`: nothing has driven the camera modes on a phone, so no claim about feel is made. |
| KI-079 | Minor (new 2026-12-27) | Substrate-aware tyre prints, 0.45 s camera moves and the shared page geometry are proved by unit tests, not by eye or thumb | `TireTrackRules` now gives mud, sand, snow and soil their own tint, opacity, width and speed threshold and `TireTrackView` draws one instanced batch per class; `CameraModeRules.TransitionSeconds` cross-fades the lens over 450 ms; `UiScreenRules` gives every page one header/body/footer geometry and the garage, journal and settings mount frosted cards from it. 25 new headless tests pin the numbers (including that the desktop hint strip never overlaps the live HUD layout, and that the Journal's certificate and close buttons no longer overlap), but nothing has been looked at on a screen | LEVEL 2+ trail look, camera comfort, page contrast and thumb reach | **Open (Owner / Device Gate)** — the first Unity cloud build after this PR proves it compiles into both artifacts; a Moto G45 lap through mud, sand and snow with two camera changes and the garage opened is what closes it. No claim about feel or legibility is made until then. |
| KI-078 | Major (new 2026-12-27) | The I5/J1 realism and UI pass is compiled and unit-tested but has never been rendered on a device | `Wayfinder/GroundLit` (macro noise, slope granite, cloud shadow), `Wayfinder/InstancedLit` (world-space wind, backlit foliage rim), `WayfinderHeightFog.hlsl` (Rayleigh aerial perspective), `Wayfinder/Water` (Schlick Fresnel, third chop train, three-ring wake), the roadside verge (`RoadsidePropRules`), the biome-thinned grove and the frosted-glass UI (`UiThemeRules`/`UiTheme`) are proven by 45 new headless tests plus `unity_type_check` against the URP 17.3 stubs — but no frame has been rendered. Contrast is measurably fine (ink 16.0:1, accent 8.7:1, sage 8.2:1, clay 5.4:1 against the composited panel), which is not the same as looking right on glass at noon | LEVEL 3+ and 5+ look, panel legibility outdoors, per-LEVEL FPS | **Open (Owner / Device Gate)** — the first Unity cloud build after this PR proves the HLSL compiles into both artifacts; the KI-050 capture session (LEVEL 0 vs 3 vs 5 vs 9) is what proves the look. No visual or frame-rate claim is made until then. |
| KI-074 | Major (new 2026-12-27) | Phase H3's water, wildlife, beacons and horn have never been seen or heard | `Wayfinder/Water`, `WaterSurfaceRules`, `WildlifeFlock`, `RelicBeaconRules` and the horn/jingle wiring are proven by 17 `LivingWorldRealismTests` (palette ordering, wake gating, foam falloff, flock caps and thermal bounds, 22 m/45 m startle radii, firefly timing, determinism, beacon visibility, slot registration and the shipped clip's licence evidence) and compile in `unity_type_check` — but no frame has been rendered and no sound played. The wake ring's speed, the bird scale and the jingle's mix are reasoned, not heard | LEVEL 5+ look and audio, KI-047/KI-065 closure claims | **Open (Owner / Device Gate)** — the first Unity build after this PR proves the shader compiles; a Moto G45 lap through a ford, past a perched bird and a contract turn-in is what closes it. No visual or audio claim is made until then. **Status 2026-12-27 — compilation half CLOSED by run `53169317955` (water, wildlife, beacon and horn code all compiled into both players).** The runtime half stays `Open (Owner / Device Gate)`: no frame has been looked at and no sound heard. |
| KI-075 | Major (new 2026-12-27) | The Windows desktop artifact has never been built, downloaded or launched | `BuildCommands.BuildWindowsDesktop`, the `windows_exe` job and the whole `PlatformRealismProfile` split are proven by `PlatformRealismProfileTests` (both budgets, the LEVEL 0/1 baseline gate, the gameplay allowlist and fingerprint, the wildlife pool scaling) plus `test_build_workflows.py` (the workflow parses and declares two independent jobs with distinct caches and artifacts) — but the Mono2x Windows player has never been produced by this repository and no laptop has run it. Whether `StandaloneWindows64` builds cleanly on `ubuntu-24.04` with the pinned GameCI image is exactly the kind of claim that only a run can settle | The `Wayfinder-Windows-x64-EXE` artifact and every Desktop Ultra visual claim | **Open (Owner / Build Gate)** — the first green `windows_exe` job is what closes the build half; launching the `.exe` on the i5 laptop and capturing LEVEL 0 vs LEVEL 9 is the second half. No desktop screenshot, frame rate or 'runs on Windows' claim is made until then. **Route taken (2026-12-27):** the old `.github/workflows/Build.yaml` was disabled manually at the repository level and the automation token cannot re-enable or dispatch a disabled workflow (HTTP 403), so the dual-target workflow moved to the new path `.github/workflows/Build-Dual.yaml`, which GitHub registers as a fresh, enabled workflow and which triggers on the next push to `main`. **Build half CLOSED 2026-12-27** — run `53169317955` on `main` built `Wayfinder-Windows-x64-EXE` (71,936,759 bytes) in 12 min 14 s on `ubuntu-24.04`, with the EXE and `Wayfinder_Data/` both verified by the job before upload. **Still open: the run half** — the folder has never been unzipped or launched on the i5 laptop, so no desktop frame, desktop HUD or Desktop Ultra comparison exists. |
| KI-076 | Blocker (found + fixed 2026-12-27) | The Phase H4 desktop build called a Unity API with the wrong signature, and every local gate said it was fine | `BuildCommands.BuildWindowsDesktop` wrote `string[] defines = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget)`, but Unity 6000.3 returns (and accepts) a single semicolon-separated `string`, so the real editor compile failed with `error CS0029: Cannot implicitly convert type 'string' to 'string[]'` and aborted batchmode — while `unity_type_check.py` stayed green, because the hand-written stub in `Tools/Build/unity_api_stubs/UnityEditor.cs` declared the wrong signature. That is the KI-059 failure mode again: a stub that is a *guess* makes a broken build look verified. The call now splits/joins on `;`, the stub matches the real API, and `test_build_workflows.py` pins both the call shape and the stub signature | Every desktop build, and any future work that trusts a stub signature | **Fixed** — run `53164190352` carried the real compiler error; the fix is in this PR and the same workflow proves it. Two lessons recorded: the EditMode gates cannot validate a Unity API's *shape*, and the log-to-annotation step added in this phase is what made the failure readable at all (the artifacts were unreachable). |
| KI-077 | Minor (found 2026-12-27) | A dual-build job can die before Unity starts: `Failed to resolve the latest game-ci CLI release: GitHub API returned 403` | Run `53173720051` (docs-only commit, same workflow content as the green `53169317955`) failed its `windows_exe` job at *Unity 1 of 2: Setup Project*, with the game-ci action's own CLI lookup refused by the GitHub API. Nothing in the repository changed between the green run and this one, and the same step had succeeded 23 minutes earlier — it is shared-runner rate limiting, not a build failure. Mitigation applied: `GITHUB_TOKEN: ${{ github.token }}` is now passed to the Unity steps, so the lookup is authenticated; a manual re-run is the fallback when it still trips. | Both artifacts, on any branch push | **Mitigated** — documented so the next 403 is recognised instantly instead of being mistaken for a compile error (the annotation it leaves is *not* a `error CS`). |
## 15 October 2026 — free cloud build route (historical introduction)

The GitHub-hosted GameCI workflow was added so a development APK no longer requires the
owner's Unity machine or the self-hosted runner. At its introduction it was unexecuted;
Batch F below records its first real Unity run. It still has not produced an APK: the
latest attempt and missing-secret requirement are tracked in KI-006/KI-033. The
self-hosted dedicated-runner route remains the trusted one for owner-controlled builds.

## 15 October 2026 source-level update (not Unity gate closure)

The setup/prototype/build batch in [UNITY_HANDOFF.md](UNITY_HANDOFF.md) partially
mitigates KI-003/004/006: input/test assembly references and known API-use errors
are corrected, setup now generates URP/quality/input/scenes, a four-wheel prototype
is wired, and Android release source explicitly requests a signed AAB. These
engine-facing changes are **syntax-checked only**. KI-001/002/005 and all actual
Unity/device gates remain open. The pure-domain suite now passes 55/55 tests;
runner unit tests pass 23/23 using mocked subprocesses, not Unity.

Source defects corrected in this batch: wrong tilt method, read-only quality-name
assignment, input-asset disposal, nonexistent WheelHit distance, static AWD method
called through an instance, missing wheel rig, touch state overwritten by Update,
engine-off/empty-tank propulsion, zero-steer phantom turn, left Ackermann swap,
no reverse propulsion and incorrect negative AWD caps. Six new pure C# regression
tests execute the steering/reverse/AWD/handbrake fixes. Added Unity editor/physics
regressions have not executed. Runtime water-depth and several hazard probes remain
placeholders; a generated obstacle is not proof of implemented hazard gameplay.

## Later same-day mobile continuation

Android callback overlap is now handled by a pure `MobileLifecycleGate` with four
executed regressions; total domain suite is 59/59. A focus gain cannot undo an
application pause. Authored water triggers now feed depth/stall checks, but full
water forces and mud depth remain incomplete. Seven PlayMode tests are written,
not executed. Mobile starts with a 30 FPS target and an optional 60 FPS target;
no Moto G45 frame-rate/thermal measurement exists.

The Unity installation/package/network blocker remains **open**. A manual
self-hosted Windows build workflow and Moto G45 instructions are prepared, not
operationally verified. The public repository needs a dedicated secured runner;
no everyday personal machine should be exposed to untrusted branch/PR code.

## 15 October 2026 — campaign composition batch (Batch C)

Composing the services into a per-slot `CampaignSession` exposed seven domain defects
(KI-018 … KI-024), all fixed with regression tests; an 8-case mutation check shows the
new tests fail when each fix or safeguard is reverted. The pure campaign layer is
**Verified (headless)**: 109/109 EditMode tests, 0 warnings, .NET Standard 2.1 profile OK.
The Unity-facing campaign glue is **syntax-checked only** (KI-026). KI-001/002/005/006 and
every Unity/device gate remain open; M2's gate is not passed.

## 15 October 2026 — exploration map batch (Batch D)

New: KI-029 (map terrain from the slice manifest), KI-030 (straight-line route/return
estimates), KI-031 (map UI syntax-checked only). Fixed in this batch: vista *surveyed* flags
ignored terrain occlusion (D-028). Before this batch the reveal had no line-of-sight filter at
all in the campaign path, and it now has one; the map-reveal cadence follows §16.2 (2 Hz).
Headless evidence: `Docs/evidence/exploration-map-2026-10-15/` (130/130 tests, 11/11 mutation
check). The M2 gate is still **not** passed.

Continuation (same batch): field supplies and selling exposed (D-029, KI-028 narrowed). Research now
reaches the rig resolver (D-030, KI-025 partially resolved). KI-032 was found and fixed: Trail Tires I
and Engine Tune had no effect. Evidence: `Docs/evidence/supplies-and-stats-2026-10-15/`.

## 15 October 2026 — Batch F: the cloud build ran for real

The first executed Unity evidence for this repository. Five owner dispatches of
`.github/workflows/android-cloud-build.yml` all failed at the same step with
`Build failed with exit code 1`; the owner-supplied log of run **38754979851**
(`Docs/evidence/cloud-build-2026-10-15/`) shows:

- a Unity **Personal license activated** from the repository secrets — the "no license"
  assumption behind KI-006 is gone;
- the `unityci/editor` image for **6000.3.26f1 (`de8167e7440c`)** + Android exists and runs;
- every `Packages/manifest.json` pin **resolved**;
- Unity **compiled all six engine-free Wayfinder assemblies** with exactly one warning
  (`ChaseCameraBehaviour._photoMode` write-only, CS0414 — fixed: photo mode now bounds the
  orbit per frame instead of permanently mutating the authored distance);
- and one fatal error, **inside Unity's Input System package**, not in Wayfinder code:
  `error CS0117: 'BuildTarget' does not contain a definition for 'ReservedCFE'`.

Fixed by repinning `com.unity.inputsystem` 1.12.0 → **1.20.1** (D-031) and committing the
verified editor pin (D-032). Because Unity's exit code says nothing, the workflow now
self-reports: `Tools/Build/report_unity_failure.sh` converts the surviving Unity log into
check-run annotations (compile errors with file/line/column, batchmode abort reason, editor
exceptions, package-resolution failures, warnings in `Assets/Wayfinder`, which Wayfinder
assemblies Unity compiled, and the APK size), and `Tools/Build/check_unity_secrets.sh` names a
missing secret in seconds without ever printing a value. 33 tests and a 9/9 mutation check
cover both (`mutation-check.log`).

**Still no APK, no scene generation, no PlayMode run and no device result.** KI-006 stays open
and the M0/M1/M2 gates are unchanged; KI-034 is the newly-visible next risk.

## 16 October 2026 — Batch G: scatter placement and streaming planner (KI-017, KI-037, KI-038)

Engine-free M3 work. Two real defects were found by the new tests and fixed: integer division in the scatter cell size
(the candidate grid did not tile the chunk) and chunk-index hysteresis that thrashed at boundaries (≈3 deactivations
per crossing). Details and bounds: `Docs/evidence/world-streaming-2026-10-16/README.md`, decision **D-034**.
Headless only: 164/164 EditMode tests, 15/15 mutants caught. KI-037 and KI-038 are the new open items.

## 16 October 2026 — Batch H: the cloud build now explains itself (KI-039, KI-041)

Run **38875757162** (the first dispatch after PR #10) failed in *Unity 1 of 2: Setup Project* and
produced exactly two annotations: GameCI's `Build failed with exit code 1` and GitHub's notice
that `ubuntu-latest` migrates to Ubuntu 26 on 2026-10-19. The diagnostics step that exists to
prevent precisely that said nothing — not even its own "no log" notice.

The cause was not Unity's: game-ci starts the editor with `-logfile /dev/stdout` before any
custom parameter, so Unity's editor log is the **job log**, and the workflow's
`customParameters: -logFile …` delivered nothing. What the reporter actually globbed were Unity's
`Logs/AssetImportWorker*.log` and shader-compiler logs, which match none of its patterns, so
"a log exists but explains nothing" looked exactly like a healthy build.

Fixed in this batch (D-035): a second job downloads the finished build job's log from the Actions
API and annotates from it; `report_unity_failure.sh` is never silent (it names every file it
inspected with sizes, flags a missing editor log, and publishes a 40-line tail when a failure
matches no pattern); `ProjectSetup.Setup` and the `BuildCommands` entry points record their
exception in `Logs/wayfinder-editor-failure.log` before rethrowing; the dead `-logFile` override
is removed and the runner is pinned to `ubuntu-24.04`. Evidence:
`Docs/evidence/cloud-build-2026-10-16/` — 86/86 Python tests, 17/17 mutations caught, headless C#
164/164 with 30 Unity files parsed.

**Still no APK and no Unity verification of any of this.** The Unity failure itself is KI-041 and
needs one owner dispatch; KI-006/KI-033/KI-034/KI-036 stay open, and the M0 gate is unchanged.

## 19 October 2026 — Batch I: the log was unreachable, and the compile error behind it (KI-041, KI-042, KI-034)

Five dispatches in a row ended the same way: *Unity 1 of 2: Setup Project* fails after five or six
minutes, GameCI prints `Build failed with exit code 1`, and the job whose whole purpose is to
explain that prints a refusal instead. On 2026-10-19 the refusal was finally read as the finding
it was. All three diagnose jobs of 2026-10-18 said, twelve times each:

```
the response contains terminal escape sequences; pass --allow-escape-sequences to output it anyway
```

`gh api` guards raw non-JSON response bodies, and a game-ci Unity job log is full of ANSI colour
and `\r` progress redraws. Confirmed in gh's own source (`pkg/cmd/api/api.go`): the guard is
`!isJSON && !opts.AllowEscapeSequences && bodyWriter != io.Discard`, so **redirecting stdout to a
file does not bypass it** — the workflow's `> error_logs/unity-job-log.txt` never received a byte.
The notice's own advice ("Needs `actions: read`") was wrong and had sent three previous
investigations after a permission that was already granted. D-035 designed the right mechanism; a
CLI safety check added later defeated it, and the tests had stubbed a permissive `gh`.

Fixed (D-036): probe `gh api --help` for the flag and pass it only when supported (on older `gh` it
is an unknown-flag hard error), sanitise CSI/OSC sequences and `\r` out of the saved log, write a
400-line `.excerpt` tail into the artefact, and report the byte delta sanitising removed. The
reporter gained two things the run data asked for: crash/OOM-kill/fatal-error detection (a killed
editor throws no C# exception, so it leaves no breadcrumb and previously looked like "nothing
matched"), and an explicit statement when the breadcrumb is *absent* — which is itself evidence.
Writing the sanitiser exposed one more bug, kept as a fixture: `[ -\/]` is not an escaped slash
inside a POSIX bracket expression, it is the range space..backslash, and it ate the text following
`ESC[K`.

What the Actions API established about the Unity failure, without a dispatch: Unity ran for minutes,
four shader-compiler logs for `buildPlatform=13` survived (so packages resolved and import was under
way — KI-036 narrows), and `Logs/wayfinder-editor-failure.log` does **not** exist, so
`ProjectSetup.Setup` threw nothing. The cause had to be earlier than our entry point, or the process
was killed. That pointed at KI-034 — and KI-034 then produced a concrete error by source review
(PR #15, merged while this batch was in flight): `ContentImporter.cs` uses `Newtonsoft.Json.Linq`
while `Wayfinder.Editor.asmdef` did not reference `Unity.Newtonsoft.Json`, and Unity asmdefs require
*direct* references. A CS0234 in an Editor-only assembly aborts batchmode before `-executeMethod`,
which is exactly the observed shape. The reference is added; it is reasoned from source, not
compiled by Unity, and another error may hide behind it.

The two halves are complementary rather than competing, which is why they were merged instead of
chosen between: PR #15's `curl`-first chain gets the bytes past gh's guard, and sanitising them is
what makes them parsable. The dress rehearsal proves the second half is load-bearing — handed the
same bytes unsanitised, the reporter still announces `Aborting batchmode due to failure: Scripts
have compiler errors.` (that line carries no escapes) while losing the `file=…,line=…,col=…`
annotation for the compile error itself. A verbatim download therefore *looks* diagnosed while the
one thing worth knowing is missing.

Also verified and deliberately not changed: the repository holds exactly one cache entry, and
`Post Reuse Unity's import cache` is skipped in every run, because `actions/cache@55cc834` declares
`post-if: "success()"`. No warm `Library` is possible until a run succeeds once (KI-042).

Evidence: `Docs/evidence/cloud-build-2026-10-19/` — 91/91 diagnostics tests, 23/23 pipeline tests,
19/19 mutations for this batch and 22/22 for Batch H, and a six-part dress rehearsal that runs the
*base-commit* fetcher against a faithful gh ≥ 2.63 stub (reproduces the refusal, writes nothing),
then the current one over **both** download paths, then an unsanitised control, then the reporter.

**Still no APK, and nothing here has run in CI.** The fetch path is proven against stubs and gh's
own source, not against a live Unity log; the asmdef fix is proven by reading the source, not by
Unity compiling it. One owner dispatch now closes KI-041 either way — an APK, or file/line/col
annotations for whatever fails next. KI-006/KI-033/KI-034 stay open and M0 is unchanged.


---

## KI-043 — Contract sockets are placed and validated in the world (**resolved 2026-10-21**)

All 68 distinct `contract_socket.*` targets across all 30 authored contracts in `Assets/Wayfinder/Content/contracts.json` are deterministically authored onto dry, countable mainland terrain in `Assets/Wayfinder/Content/sites.json` via `Tools/Content/author_world_layout.py` (with `>= 40 m` garage-apron clearance), enforced in `Tools/Validation/validate_content.py`, and executed end-to-end through `SliceFieldController` + `CampaignSession.InteractContractTarget` (verified in `FullCampaignCompletionTests.KI_043_And_KI_047_ContractSocketsAndRelics_PlacedSweptAndCompletableInField`).

## KI-045 — Input System composite binding order error on device (**resolved 2026-10-20**)

**Severity:** Minor (touch controls worked; the exception was dev-console noise; keyboard steering silently broken).

**Fixed:** inserted a `2DVector` `KeyboardMouse` composite binding at the top of the `Steer` binding list in `WayfinderControls.inputactions`, matching the working `UI/Navigate` pattern already in the same file. Verified by JSON parse + structural check: every `isPartOfComposite` binding now has a preceding `isComposite` binding. File is a data-only change — no C#, no asmdef, no package.

**Affects:** DRIVE-01, UI-01, M2 gate. Evidence: screenshot `Screenshot_20261020-192309.Wayfinder_ The Quiet Frontier.png` (Development Console panel); fix in `Assets/Wayfinder/Content/Input/WayfinderControls.inputactions`.

---

## KI-044 — Unity-facing assemblies and cloud APK compilation (**resolved 2026-10-21**, GitHub Actions run `39597749993`)

All **12/12** Wayfinder assemblies (`Wayfinder.Core`, `Wayfinder.Simulation`, `Wayfinder.World`, `Wayfinder.Progression`, `Wayfinder.Persistence`, `Wayfinder.Campaign`, `Wayfinder.Platform`, `Wayfinder.Presentation`, `Wayfinder.Editor`, `Wayfinder.Tests.EditMode`, `Wayfinder.Tests.Editor`, `Wayfinder.Tests.PlayMode`) were compiled by real **Unity `6000.3.26f1`** in GitHub Actions workflow run `39597749993` (job `119214190653` on commit `bd66a3c`): `Wayfinder.Editor.ProjectSetup.Setup` finished cleanly (`2026-10-21T12:21:33.8608930Z`) and `Wayfinder.Editor.BuildCommands.BuildAndroidDev` produced `Builds/Android/Wayfinder-dev.apk` (**`50,863,818` bytes**, artifact `Wayfinder-dev-APK` ID `12345987238`). Physical Android device playtest certification (frame timing, touch feel, audio/VFX polish) remains tracked separately under M5–M7 (`KI-001`, `KI-010`).

---

## KI-046 — Single-source JSON catalog loading (**resolved 2026-10-21**, `1ab6047`)

`ItemCatalog`, `CraftingService`, `CampaignContent` (`Vehicles`), and `MissionService` now load directly from `items.json`, `recipes.json`, `vehicles.json`, and `missions.json` (`D-047`), verified by live disk-mutation assertions in `SingleSourceJsonLoadingTests`.

---

## KI-047 — Relic world placement and sensor pulse sweep (**resolved 2026-10-21**)

All 25 relics (`5` sets × `5` biomes) have validated mainland `positionHint` coordinates in `Assets/Wayfinder/Content/relics.json` (`>= 40 m` clear of all garages), pulse through `CampaignSession.SensorScan` (`80/140/220 m` range, `45 m` directional precision) until recovered, and are collectable in the field via `SliceFieldController` (`FullCampaignCompletionTests.KI_043_And_KI_047_ContractSocketsAndRelics_PlacedSweptAndCompletableInField`).

---

## KI-048 — §8.4 60% exploration map coverage progression target (**resolved 2026-10-21**, `e70b6c4`)

With the full `6,144 m` mainland coastal hydrology (`7,518 / 9,216` countable land cells), `26` validated mainland route edges (`maxGradeDegrees = 14.20°`), and placed POIs across all 5 biomes, `CampaignExplorationProgressionTests` reaches **`67.05%`** countable coverage by vehicle driving alone (`70.10%` with vista surveys), exceeding §8.4's unmodified `60%` Frontier Observatory finale requirement (`D-048`).

---

## KI-050 — Visual-fidelity LEVEL ladder: Unity/editor/device verification pending (opened 2026-12-26)

**Severity:** Major for the ladder's claims; none for the shipped game (LEVEL 0 default, driver restores captured originals).

`VisualFidelityDriver`, `InstancedScatterView`, `VolumetricConeView` + `SoftCone.shader`, `VisualCaptureCommands`, `PbrMaterialBuilder`, and the `ProjectSetup`/`SceneBuilder` wiring in D-050 are type-checked against hand-written URP stubs and syntax-checked headlessly, and **the compile half is now real** (see below), but no capture, PlayMode run or device measurement exists yet.

**Narrowed 2026-12-29 (cloud build run `52521005882`, job `162492081283`, `main` `40c216d`):** Unity 6000.3.26f1 compiled **all 12 assemblies** including `Wayfinder.Presentation` and `Wayfinder.Editor` (so the Phase A/B1 code is no longer stub-only), `ProjectSetup.Setup` finished cleanly (`"editorVersion":"6000.3.26f1"`), and the workflow produced an installable dev APK (`Wayfinder-dev.apk`, 55,754,589 bytes) from the merged `main`. That closes the "has a real editor ever compiled this?" question and narrows KI-006/KI-035.

**Still open here:** the build also surfaced two `CreateImpl is not allowed to be called from a MonoBehaviour constructor` exceptions from `VolumetricConeView` — a real runtime defect invisible to every headless gate (fixed, see KI-056) — so no claim about *rendering* is possible yet. Unknowns that remain: real URP 17.3 Volume/API behaviour at runtime, whether the code-created renderer picks up the reflection-wired `PostProcessData` in the player, `Camera.Render()` post evaluation during captures, LEVEL 7 cone look, and every frame-rate/thermal number on device.

**Next step (first editor session):** Setup Project → Build PBR Materials → Capture LEVEL 0 vs 9 → `Tools/Build/compare_screenshots.py` → look at both → record per-LEVEL frame times on the weakest target device. Until then, do not quote LEVEL frame rates or screenshot differences this batch did not produce.

## KI-051 — LEVEL 8 weather is real; per-pixel motion blur is still the URP component only (2026-12-26)

The sheet asks for per-pixel reprojection blur (depth + previous camera matrix + moving objects, 12+ samples, hero/far sharp). `VisualFidelityProfile` carries the sample count and `WeatherMotionRules.MotionBlurWeight` encodes the mask rule (hero = 0, far = 0, speed ramp), and the driver enables URP's `MotionBlur` volume component **by reflection** when the installed URP provides it. A custom depth/history reprojection pass (with object-velocity handling) is not implemented; if the reflection misses, LEVEL 8 degrades to weather + camera lag with a console warning. Verify which path the pinned URP 17.3 actually takes during the KI-050 editor session.

**Phase B2 (2026-12-27):** the weather half is now real code rather than a plan. `Assets/Wayfinder/Shaders/WeatherStreaks.shader` wraps every streak inside a camera-centred box **in the vertex shader**, so the CPU writes the instance matrices once per (mode, count) change instead of rebuilding up to 3000 per frame — which also removes the ISS-008 teleport class, because only two accumulated scalars (drift, fall) advance per frame and the vehicle's speed only *shears* them. `WeatherStreaksView` picks the mode from `WorldHydrology.NearestBiome` through `WeatherRules` (rain/dust/snow), fades near lamp positions, and publishes `_WayfinderRippleStrength` at LEVEL 8; `WheelSprayView` recycles a fixed per-wheel pool (48 High / 24 Balanced / 0 BatteryLow) driven by `WheelSprayRules`. **Still open:** the ripple *normal* perturbation is only a global — stock URP Lit does not read it, so a wet-ground surface shader is still needed — and the depth/history reprojection motion blur is unchanged.

## KI-052 — LEVEL 5 planar reflections are a realtime-probe approximation (2026-12-26)

The mirrored-camera half-resolution planar pass (with oblique near-plane clipping and normal-bent sampling) is not implemented: blind mirrored-projection code risks flipped winding/culling artefacts that cannot be checked without an editor. LEVEL 5 instead enables a realtime `ReflectionProbe` (box-projected, refreshed via script) plus the verified wet-roughness ladder (puddle 0.05 / damp 0.4 / dry 0.9) and Fresnel/darkening rules, which is the standard mobile wet-ground look. Implement the true planar pass only with capture-pair evidence on device.

**Phase B2 (2026-12-27):** the probe half is finished. `VisualFidelityDriver.ApplyProbe` now parks the realtime probe on the vehicle (or the camera when no vehicle is wired), re-renders it only after the vehicle has moved further than `WetGroundApplication.ProbeRefreshDistanceMeters(tier)` (12 m High, 20 m Balanced, never on BatteryLow), and never re-snapshots every frame — which was the "reflections swim" failure mode. `WetGroundMaterials` re-tunes the stock URP Lit ground materials (smoothness toward the puddle ladder, albedo darkened, cooking `_Metallic` to 0) and restores every captured original below LEVEL 5. The mirrored half-resolution planar pass remains deliberately unimplemented.

## KI-053 — LEVEL 7 volumetric ray marching replaced by soft cones on the mobile path (2026-12-26)

Profile carries 24–32 steps at half resolution per the sheet, and `VolumetricConeView` draws additive soft cones for registered lamp emitters (nearest 12 from the avenue plan). The depth-aware ray-march pass (blue-noise jitter, edge-aware blur, ground-hugging mist) is not implemented — it is the single most device-expensive item on the ladder and must be introduced only with Moto-class frame-time evidence from KI-050. Cone look is also unverified until the shader compiles in a real editor.

## KI-054 — LEVEL 9 split-tone: now URP's native ShadowsMidtonesHighlights (opened 2026-12-26, narrowed 2026-12-27)

The final grade uses URP `ColorAdjustments` (exposure −0.35 for the hero, saturation ×0.92, slight contrast, warm-neutral filter) plus Vignette/FilmGrain/ChromaticAberration at the profile strengths. True per-luma split-toning needs a small custom post pass or LUT generation; the profile stores both tints (`GradeShadowTint`/`GradeHighlightTint`) so the pass can be dropped in without touching callers. Grain is URP's lookup grain; the seeded per-frame `WeatherMotionRules.GrainValue` helper exists for the custom pass/capture determinism. Judge the LEVEL 9 look only from the KI-050 capture pair.

**Phase B2 (2026-12-27), narrowed:** the "approximation" is gone. URP's native `ShadowsMidtonesHighlights` volume component *is* per-band split-toning (HDRP's `SplitToning` has no URP counterpart — that was the original mistake), so LEVEL 9 now applies the profile's own `GradeShadowTint` teal to the shadow band and `GradeHighlightTint` amber to the highlight band, with neutral midtones and the 0–0.45 / 0.55–1.0 luminance windows. The numbers are engine-free (`SplitToneGrade`, five assertions in `VisualFidelityTests`); only the rendered look is unverified until the KI-050 capture pair.

## KI-055 — LEVEL 4 ambient occlusion: wired to a URP renderer feature, editor verification pending (opened 2026-12-26, narrowed 2026-12-27)

Profile encodes the sheet's two radii (≈1 m corners, ≈15 cm gaps), sky-light-only invariant, and contact-shadow radius, and the driver enables the camera depth texture from LEVEL 4. The actual AO pass (URP SSAO renderer feature or a custom GTAO pass from depth+normals with edge-aware blur and black-and-white debug view) is not enabled by the driver: toggling renderer features blind was deliberately avoided because a wrong guess breaks editor builds (the PR #15 lesson). Wire it in the editor session (SSAO feature on `WayfinderRenderer.asset`, per-quality radius/intensity), then capture the AO-alone view the sheet asks for.

**Phase B2 (2026-12-27), implemented but editor-unverified:** `Assets/Wayfinder/Scripts/Editor/UrpAmbientOcclusionSetup.cs` attaches URP's `ScreenSpaceAmbientOcclusion` feature to `WayfinderRenderer.asset` from `ProjectSetup.ConfigureUrp` (feature instance + `m_RendererFeatures`/`m_RendererFeatureMap` entry through `SerializedObject`, all reflection-guarded so a URP rename warns instead of failing setup). `AmbientOcclusionController` toggles the feature per level from `VisualFidelityDriver` and writes radius/intensity/`DirectLightingStrength = 0`/after-opaque; `AmbientOcclusionSettings` decides 12 samples + two radii on High, 8 samples + one radius on Balanced, nothing on BatteryLow. The contact shadow is a `VehicleGroundShadow` quad under every rig (hero + the three parked fleet chassis) that fades with chassis-height and wheel articulation. `Tools → Wayfinder → Capture → LEVEL 4 ambient-occlusion only (B&W)` produces the debug frame. What is *not* verified: that URP 17.3 accepts the reflection-written enum/settings, and that the pass actually darkens what the capture shows — see KI-057.

## KI-056 — Unity lifecycle: engine objects created in a MonoBehaviour field initializer (found + fixed 2026-12-29)

**Found by the first real Unity cloud build of the visual-fidelity work** (Android APK run `52521005882`, job `162492081283` on `main` `40c216d`). The build succeeded and produced `Wayfinder-dev.apk`, and `ProjectSetup.Setup` finished cleanly, but the log carried two errors:

```
UnityException: CreateImpl is not allowed to be called from a MonoBehaviour constructor
(or instance field initializer), call it in Awake or Start instead.
Called from MonoBehaviour 'VolumetricConeView' on game object 'VisualFidelityAvenue'.
```

`VolumetricConeView` declared `readonly MaterialPropertyBlock _properties = new MaterialPropertyBlock();`. Unity runs field initializers inside the component constructor, refuses the native `CreateImpl`, logs the exception **and leaves the field null** — so once LEVEL 7 is active every cone draw would have thrown a `NullReferenceException` per frame. Two occurrences = the two scenes that build an avenue (`PhysicsTestGround`, `WorldShell`).

Nothing in the previous evidence chain could see it: it is not a C# type error, not a syntax error, and it only happens inside a real Unity object lifetime (KI-016's blind spot).

**Resolved 2026-12-29:** the property block is created lazily on first draw (`MaterialPropertyBlock Properties() => _properties ??= new MaterialPropertyBlock();`). A static gate now enforces the rule repo-wide: `Tools/Build/monobehaviour_lifecycle_check.py` (with `Tools/Build/test_monobehaviour_lifecycle.py` in the discovered unit suite) scans every class deriving from `MonoBehaviour`/`ScriptableObject` and fails on field-level `new Material/Mesh/MaterialPropertyBlock/Texture2D/Texture3D/Cubemap/RenderTexture/ComputeBuffer/GraphicsBuffer`. It allows `static` caches, method-local creation and expression-bodied members, and it is self-tested so it cannot pass vacuously. It is a line scanner: a creation hidden behind a factory call or an explicit constructor body is still undetected.

**Still to confirm on the next device run (KI-050):** that LEVEL 7 cones now draw without console errors, and that the Developer Console stays clean through LEVEL 0–9 on the Moto G45.

## KI-057 — Phase B2 Unity wiring is written but editor-unverified (new 2026-12-27)

Prompts 5-10 are implemented end to end on the headless side: `AmbientOcclusionSettings`, `AmbientOcclusionController`, `WetGroundApplication` + `WetGroundMaterials`, `DynamicLightPool` + `DynamicLightRig`, `WeatherRules`/`WheelSprayRules` + `WeatherStreaksView` + `WeatherStreaks.shader` + `WheelSprayView`, `SplitToneGrade`, `FidelityBenchmark` + `VisualFidelityBenchmark`, `VehicleGroundShadow`, `VehicleLightRig`, `UrpAmbientOcclusionSetup`, and the benchmark/AO-debug menu items. `headless_cs.py all` compiles the runtime and editor assemblies against the stubs and runs 366 tests; `unity_type_check.py` reports 0 errors/0 warnings.

What no headless gate can prove, and therefore must not be claimed yet:

1. that URP 17.3's `ScreenSpaceAmbientOcclusion` accepts the reflection-written `m_Settings` fields (radius/intensity/`DirectLightingStrength`) and that appending the feature to `m_RendererFeatures` + `m_RendererFeatureMap` survives a reimport;
2. that `WeatherStreaks.shader` compiles and looks like precipitation rather than stretched boxes;
3. that the retuned stock URP Lit ground materials read as "just rained" rather than "plastic";
4. that `ShadowsMidtonesHighlights` resolves from `VolumeProfile.Add<T>` at runtime and that LEVEL 9 reads teal/amber rather than merely darker;
5. every per-LEVEL frame rate — the harness exists, the table does not exist yet.

**First cloud-build result (Android APK run `52529420845` on `main` `899ffdf`, 2026-12-29):** the Unity editor aborted with `Scripts have compiler errors` — four `CS1503` in `VisualFidelityDriver.cs` (`cannot convert from 'UnityEngine.Rendering.MinFloatParameter' to 'UnityEngine.Rendering.ClampedFloatParameter'`), i.e. exactly the stub-drift risk above and nothing else: the other eight assemblies compiled, and no shader error, no `CreateImpl` exception and no runtime error appeared. Item 1 (SSAO reflection) and items 2-4 still need the *next* green build; see KI-059 for the stub fix.

**Second cloud-build result (run `52532730155` on branch `arena/8fdfbe24-wayfinder`, 2026-12-29): green.** All **12 assemblies** compiled (Core, Simulation, World, Progression, Persistence, Campaign, Platform, Presentation, Editor, and the three test assemblies), `ProjectSetup.Setup` finished cleanly (`completedUtc 13:49:25Z`) — which means the SSAO attach path in `UrpAmbientOcclusionSetup` ran without throwing — and the workflow produced `Builds/Android/Wayfinder-dev.apk` at **55,882,493 bytes**. So: the code compiles, setup survives, and no `CreateImpl`/script error aborted the build.

Still *not* proven by a green build: that URP applies the reflection-written SSAO settings, that `WeatherStreaks.shader`/`SoftCone.shader` actually ship and render (see KI-060 — a runtime `Shader.Find` name is only valid in a build if the shader is always-included), how any LEVEL looks, and every frame rate.

**Next step:** run `Tools → Wayfinder → Benchmark → LEVEL 0-9 frame rate` in the editor, then `Tools → Wayfinder → Capture → LEVEL 0 vs LEVEL 9` for the side-by-side pair, then the Moto G45 session.

## KI-058 — benchmark 1% low was computed from the fast end (found + fixed 2026-12-27)

`FidelityBenchmark.Summarise` sorts frame times ascending and computed the 1% low as `samples[Math.Ceiling(count * 0.99) - 1]`. Samples are sorted *ascending*, so that index points near the **fastest** frames: for a capture of 99 × 10 ms frames and one 100 ms stall the table reported a 1% low of 100 fps — identical to the average — and the stall never appeared. A 1% low that cannot see a stall is worse than no telemetry, because it would have certified every LEVEL as smoother than it is.

Found by the new `Benchmark_ComputesPercentilesAndExportsTables` test on its first run (the test pins 1% low = 10 fps for that capture), fixed by counting the tail back from the slowest sample: `SlowestOfTail(samples, fraction)` takes `samples[count - max(1, ceil(count * fraction))]`. The 0.1% low uses the same helper, and p95/max were already correct. Warm-up discard, the empty-input and non-positive-frame guards, and the JSON/CSV column order are unchanged.

## KI-059 — hand-written URP stubs had the wrong parameter type for the split-tone band limits (found + fixed 2026-12-29)

The first cloud build after Phase B2 (Android APK run `52529420845`, job `162518728387`, `main` `899ffdf`) failed before any shader or scene work with:

```
Assets/Wayfinder/Scripts/Presentation/VisualFidelity/VisualFidelityDriver.cs: error CS1503:
Argument 1: cannot convert from 'UnityEngine.Rendering.MinFloatParameter'
to 'UnityEngine.Rendering.ClampedFloatParameter'   (x4)
```

All four came from the LEVEL 9 split-tone block. `Tools/Build/unity_api_stubs/Unity.RenderPipelines.Universal.Runtime.cs` declared `ShadowsMidtonesHighlights.shadowsStart/shadowsEnd/highlightsStart/highlightsEnd` as `ClampedFloatParameter`; real URP 17 declares them as `MinFloatParameter` (a lower bound, no upper bound), which is also what the URP source shows for the band windows. The driver therefore took a `ClampedFloatParameter` in its local helper and only the *real* compiler could see the mismatch.

This is the structural blind spot KI-057 names: **gate 6 (`unity_type_check.py`) validates the game code against hand-written stubs, so a stub whose shape drifts from the package compiles perfectly headlessly and fails only in Unity.** There is no offline way to verify a stub against `com.unity.render-pipelines.universal` 17.3 without the package in the workspace; the cloud build is the only oracle.

**Resolved 2026-12-29:** the stub now declares `MinFloatParameter` for all four limits (with a comment saying why), and the driver writes them through `SetMin(MinFloatParameter)` which clamps to the 0–1 luminance window itself. `unity_type_check.py` reproduces the real signature, so future drift in those members fails headlessly instead of at build time. Lesson for the next stub hand-edit: copy the member's exact declared type from the package version the project pins, not the type that "looks equivalent".

## KI-060 — run-time `Shader.Find` shaders were being stripped from player builds (found + fixed 2026-12-29)

`VolumetricConeView` (LEVEL 7) and `WeatherStreaksView` (LEVEL 8) resolve their shaders by name at run time — `Shader.Find("Wayfinder/SoftCone")` and `Shader.Find("Wayfinder/WeatherStreaks")`. That works in the editor, where every shader is loaded, and it works in this repo's headless gates, which never build a player. **Nothing referenced either shader**: no material asset used them, they are not under a `Resources` folder, and no scene object pointed at them. Unity therefore has no reason to include them in an Android build and strips them, so on the phone both systems would have taken their documented fallback (LEVEL 7 cones skipped with a one-time warning; LEVEL 8 weather drawn with URP Unlit instead of the streak shader) while the editor showed the intended look. The APK would have "worked" — just without two of the ten prompts.

Found while auditing what the first green cloud build (run `52532730155`) actually proves: it proves scripts compile and setup runs, **not** that a name-resolved shader exists at runtime.

**Extended 2026-12-29:** the pin list now lives in `Wayfinder.Core.RuntimeShaderCatalog` and covers the
three Wayfinder shaders plus the URP/built-in names this project only ever reaches by `Shader.Find` —
`Skybox/Procedural` (LEVEL ≥ 3), `Universal Render Pipeline/Unlit` (contact shadow, lamp lenses, wheel
spray), `Simple Lit` (streamed props), `Lit` and `Sprites/Default` — with `Standard` marked optional
because a URP-only project may not have it. `RuntimeShaderCoverageTests` scans every non-editor
`Shader.Find("…")` call site so a new name cannot ship unpinned, and `ProjectSetupTests` reads the
are-always-included list back out of `GraphicsSettings`.

**Resolved 2026-12-29:** `ProjectSetup.EnsureAlwaysIncludedWayfinderShaders()` pins **every name in `RuntimeShaderCatalog.Pinned` — all nine**, i.e. the four Wayfinder shaders (`Wayfinder/WeatherStreaks`, `Wayfinder/SoftCone`, `Wayfinder/InstancedLit`, `Wayfinder/GroundLit`) and the five URP/built-in names reached only by `Shader.Find` (`Universal Render Pipeline/Unlit`, `Universal Render Pipeline/Simple Lit`, `Universal Render Pipeline/Lit`, `Skybox/Procedural`, `Sprites/Default`) — into `GraphicsSettings.m_AlwaysIncludedShaders` through `SerializedObject`, idempotently (it skips any shader already present) and with warnings instead of exceptions if the settings schema ever changes. `Standard` stays in `RuntimeShaderCatalog.Optional` because a URP-only project may not have it. The list has one source of truth: `RuntimeShaderCoverageTests` scans every non-editor `Shader.Find("…")` call site and fails if a name is missing from the catalog, and `ProjectSetupTests` reads the pinned list back out of `GraphicsSettings`. It runs from `ConfigureUrp`, so every CI build that calls `ProjectSetup.Setup` gets the pin before the player is built.

**Still open (KI-060b):** the pin is not visible in anything downloadable from here — the job log lives in blob storage this sandbox cannot reach — so device-side confirmation (cones and streaks visible, no fallback warnings in the Developer Console) is the next real evidence.

## KI-064 — accessibility labels exist, screen readers still cannot read them (open 2026-12-29)

Phase D's accessibility pass is real where it can be verified headlessly: `AccessibleControl.Apply`
names the control, records a localized label and hint on an `AccessibleLabel` component, and grows an
invisible raycast child to the 48 dp floor when the visible button is smaller, so a thumb can hit a
small glyph without the artwork moving. `AccessibleControls.All` is the single list of labelled
controls and `LocalizationAndAccessibilityTests` fails if a catalog key is missing from the table.

What is **not** real is the speech. TalkBack (Android) and VoiceOver (iOS) enumerate the native view
hierarchy — `AccessibilityNodeInfo` on Android, `UIAccessibilityElement` on iOS. Unity's uGUI renders to
a single native surface and exposes nothing to either API by itself, so "labels exist" does not mean
"labels are spoken". Closing this needs a small native plugin (an `.aar` and a `.mm`) that walks the
`AccessibleLabel` components, publishes their rects and text, and forwards accessibility actions back to
the `Button`. That is a separate, platform-specific job — deliberately not faked here.

**2026-12-27 (G3) — the announcement half is now coded.** `Core/ScreenReaderRules.cs` decides when to speak
(transition detection with hysteresis, so a tank sloshing on a climb cannot repeat "fuel is low"; a 1.5 s
dedupe on identical text and a 0.4 s floor between any two announcements), `AnnouncementGate` enforces it,
and `ScreenReaderAnnouncements`-style text comes from the same `loc_*.json` tables as everything else.
`Presentation/Accessibility/ScreenReaderBridge.cs` is the only platform-specific file: on Android it posts
`announceForAccessibility` on the Activity's decor view from the UI thread, inside `try/catch`; on iOS it is
deliberately silent because a `P/Invoke` without the `.mm` plugin fails to link. Five events fire it today —
low fuel, engine damage, contract complete, relay restored, trial complete. **What still does not exist:** the
native node bridge that would let TalkBack *navigate* the controls by swipe, and any device verification that a
single announcement is actually heard.

## KI-065 — all audio is a procedural placeholder, unheard (open 2026-12-29)

`ProceduralAudio` synthesises every clip at run time: `EngineHum()` (a firing pulse with two harmonics),
`Noise()` (seeded, filtered — tyres, wind, rain, biome beds), `Click()` (impact, winch ratchet) and
`UiTone()`. Nothing is loaded from disk, so there is no licence to clear, no import settings to get wrong
and no way for a missing asset to break a build. The cost is that the sound design is *plausible*, not
*good*: this repo has never played them. The mixing rules around them are unit-tested (bus gains,
ducking, one-shot rate limits, pitch range), the clips themselves are only tested for duration and
sample count. `Docs/ASSET_MANIFEST.csv` marks each one as a placeholder with the exact call site that
must be replaced.

## KI-066 — the second language is unreviewed, and subtitles do not exist (open 2026-12-29, narrowed)

`loc_en.json` is a flat key → string table loaded as campaign content, and every string the slice shows
goes through `Loc.Get`/`Loc.Format` with the old English literal as the fallback, so a build without a
table behaves exactly as before.

**REM-010 (2026-12-29) closed the mechanism, not the translation.** `loc_*.json` files are discovered
rather than listed — `CampaignContent.FromDirectory` globs them, `ProjectSetup` copies every match,
`CampaignHost` enumerates the Resources folder, and the settings screen cycles whatever ended up
registered — so adding a language is a content drop with no code change. `SettingsFile.language` selects
the active table at session start *and* at title-screen load, an unknown code is normalised back to
English instead of leaving a settings file that disagrees with the screen, and `Loc.DisplayName` reads a
language's own name from its table (`language.name`). A second table, `loc_es.json`, ships so the whole
path is exercised by tests rather than described.

**What that does not mean.** The Spanish text is machine-authored and has never been read by a native
speaker: it is plausible Spanish, not reviewed Spanish, and `Docs/ASSET_MANIFEST.csv` marks it exactly
that way. It must be reviewed or replaced before anything claims Spanish support. Two smaller English
leaks remain in the translated UI: the quality-tier names (`Low`/`Balanced`/`High`) and the tide state
are content/domain values interpolated into translated sentences, so a Spanish build shows
`Nivel de calidad: Balanced`.

Subtitles are still absent, and honestly so: `subtitlesEnabled`/`subtitleSize` are carried in settings but
there is no dialogue audio to caption yet. The remaining work is a native review, tier/tide names as
localized keys, and a caption renderer for the first voiced content.

## KI-067 — runtime audio clips leaked on scene unload (found + fixed 2026-12-29)

`ProceduralAudio` synthesises every clip, and `AudioClip.Create` produces a **native** object: Unity frees
it with the scene's managed objects only if it was created as an asset. Nothing in the audio views released
them. `AmbientAudioView.ReplaceClip` destroyed the clip it was swapping out (so a biome change was fine),
but the two clips still playing at teardown — the bed and the rain — had no owner after the scene unloaded,
and `VehicleAudioView` never destroyed any of its four.

The cost is invisible in the direction this project has been checking: the desktop editor process outlives
the scene, so the leak never accumulates; the headless tests never instantiate an `AudioSource` at all; and
a single launch-to-exit session on a phone would look fine. It only shows as growing native audio memory
across repeated `Title → VerticalSlice → WorldShell` transitions — exactly what a play session does.

**Resolved 2026-12-29:** `ProceduralAudio.ReleaseSource(AudioSource)` stops the source, detaches the clip
(`source.clip = null`) and destroys it; `VehicleAudioView.OnDestroy` releases all four voices,
`AmbientAudioView.OnDestroy` releases both beds, and both views null their fields so a late frame cannot
touch a destroyed object. Two tests hold it: `AudioClipLifetimeTests` (EditMode, headless) reads the view
sources and fails if any `AudioSource` field is not released in `OnDestroy` — including a new audio view
that forgets — and `AudioClipLifetimePlayModeTests` builds the real views, keeps the clips, tears the
objects down and asserts they are destroyed (editor-run; not executed in this environment, KI-057).

## KI-068 — the authoring mirror and the runtime generator were building different worlds (found + fixed 2026-12-30)

`Tools/Validation/formula_checks.py` exists so content can be authored and validated without Unity: it
re-implements `NoiseField.BaseHeight` in Python, `Tools/Content/author_world_layout.py` bakes the countable
mask from it and places all 100 landmarks, 120 caches, 25 relics, 68 contract sockets, the 5 garages and the
26 route polylines (waypoint **heights**) on the surface it produces.

It did not match the C# generator. Two independent differences:

* octave reseeding — Python called `chunk_seed(0, 0, i, 0, seed)` per octave, C# calls
  `StableHash.CandidateSeed(seed, i)` (a `seed ^ FNV64_OFFSET` mix);
* lattice hashing — Python hashed corners with a five-value `chunk_seed()`, C# with
  `StableRandom.Hash01` → `CandidateSeed(seed, x*73856093 ^ y*19349663)`.

Every noise layer differed, so every authored height was computed on terrain the game never builds. Measured
on the shipped content before the fix: the home garage was authored at **132.88 m** while the runtime surface
there is **106.86 m**; the worst road waypoint was off by **88 m**; the authored mask had **7,518** countable
cells where the runtime mask has **7,362**. In other words the "< 16° route grade", "≥ 40 m garage clearance"
and "67.05% coverage" numbers were all statements about the Python surface, not about the game. Nothing crashed
and no test failed, because both sides were internally consistent — the only witnesses were the pins nobody had
written.

**Resolved 2026-12-30** as part of Phase E2, which needed the terrain to be trustworthy before it could add
relief to it:

* `formula_checks.py` now mirrors `CandidateSeed`/`Hash01` exactly (`candidate_seed`, `hash01`, octave seeding),
  and the two models agree to **0.41 mm** worst-case across the pinned samples;
* both sides pin the same six heights (`PhaseE2TerrainTests.RuntimeHeightsMatchTheAuthoringMirrorPins_KI068`
  and the `authoring mirror matches the runtime generator pins` check), so the models cannot silently drift
  apart again;
* `author_world_layout.py` was re-run against the corrected mirror, so `routes.json` waypoint heights,
  `garages.json` hints, and every landmark/cache/site/relic position are now authored on the real surface.
  Re-measured on the corrected model: **403 waypoints**, max route grade **15.44°** (< 16°), countable mask
  **7,362**, vehicle-only coverage **68.04%** (71.71% with vistas).

**Still open:** nobody has driven the corrected terrain on a device, so whether the re-authored POIs sit
nicely on the ground, and how the new relief feels, remain bench questions (REM-003/REM-005).

## KI-069 — Phase E3 field events have no in-world props yet — **RESOLVED (code complete, device pending)**

Resolved 2026-12-27 (Phase E4). All thirteen non-trial events (5 winch obstacles, 4 hazard surges, 4 supply
drones) now author `position {x, z}` in `world_events.json`, inside their own biome, >= 40 m from every garage
apron and within 120 m of an authored, drivable site (checked by `validate_content.py` and by
`PhaseE4FieldEventsAndGripTests`, which also asserts `WorldHydrology.NearestBiome` agrees). The streamer spawns
one verified prop per placed, unresolved event anchored in the chunk (`env.forest.fallen_log_bridge` with a
`WinchAnchor`, `env.prop.solar_beacon_pod`, `env.prop.creek_gauge`), parented to the chunk so unload removes it
with no extra bookkeeping. Supply drones feed the passive `SensorLoop` and the map (exact position only inside
the 45 m bearing radius, a search area beyond it, nothing outside radar range); the HUD grows one field-event
action button that resolves the event through `CampaignSession.CompleteWorldEvent` — pay-once via the reward
ledger — and honestly says "winch required" when the rig has no winch module.
**Device pending:** nobody has driven to a prop, winched a log, or seen the button on a phone
(`Docs/DEVICE_CHECKLIST.md` §3e).

## KI-070 — `shortcut.forest.rockfall` is drawn but nothing grants it

The PR #57 hotfix registers a rockfall pile against `shortcut.forest.rockfall` so the rebuild path is wired
end to end, but no mission, site or upgrade in the content sets that infrastructure flag: the pile is
permanent scenery in play. It sits 25 m off the forest relay so it never blocks a drivable road. Either a
mission should grant the flag (a content change, so it needs the economy/balance review) or the prop should be
dropped; until then the registration is a proof of wiring, not a mechanic.

## A3 (road vs off-road grip) — **RESOLVED (code complete, device pending)**

Resolved 2026-12-27 (Phase E4). `World/RoadSurfaceResolver.cs` answers the grip per contact point: inside the
authored corridor (<= 6 m of the road edge) the biome's road surface (tarmac in Meridian Ruins, gravel tracks in
Forest/Canyon/Wetlands, ploughed snow in Frostline), outside it the biome's off-road ground (grass, sand,
broken asphalt, shallow mud, scree). `WorldStreamer.SurfaceAt` feeds it from the route graph, and
`VehicleController.SurfaceOverride` consults it only when the wheel hit no hazard volume — deep mud, water and
ice always win. With no streamer (the LEVEL 0 slice, `PhysicsTestGround`) no override is wired and behaviour is
unchanged. **Device pending:** whether the grip difference actually reads through the wheel — nobody has felt it.

## KI-071 — the whole tactile layer is unverified on a device (open 2026-12-27)

Phase F1 ships three things that only a phone can judge:
**the drivetrain switches** (4H/4L/LOCK — the 1.45× low-range torque, the 24 km/h cap, the 0.85× steering
lock under a locked diff and the +8 %/+6 % fuel costs are all modelled and unit-tested, but whether 4L *feels*
like low range on a Moto G45 is unknown), **the winch cable** (a `LineRenderer` that nobody has looked at: the
sag depth, the 3.5–6 cm width and the amber warning tint are guesses), and **the haptics** (no pulse from
`MobileHapticsAdapter` has ever reached a motor; the amplitudes are Android's 1–255 scale values chosen by
judgement, and the 12 ms floor is the platform minimum rather than a tuned value).
Also unmeasured: the per-frame cost of the three HUD pill labels and the cable's 13-point rebuild, and whether
auto-drivetrain engaging on its own in a bog is help or interference in real play.
**What is verified:** every rule, threshold and cooldown is covered by headless EditMode tests; nothing here
allocates in steady state; the Android call path is compiled out of every non-phone build and wrapped so a
refusing device cannot break a frame. See `Docs/DEVICE_CHECKLIST.md` §3f.

