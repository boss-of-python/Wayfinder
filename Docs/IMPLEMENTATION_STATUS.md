# Wayfinder — Implementation Status

Last updated: 2026-10-21 (Batches 1–5 — Full M1–M4 Mainland Engineering, World Pipeline, Q01–Q20 Campaign, Fleet, Contracts, UI Glue & 6-Gate CI). Status values: **Not started / In progress / Implemented / Verified / Blocked**.
"Implemented" for C# means *real source exists; engine-facing runtime behaviour still requires live device playtesting* (D-003, KI-001).
"Verified" requires executed evidence — see `Docs/EVIDENCE_M0.md`, `Docs/EVIDENCE_CS_HEADLESS.md` and `Docs/REQUIREMENT_MAP.md`.
**Verified (headless)** = compiled by a real C# 9 compiler at warning level 4 with 0 warnings, passed the .NET Standard 2.1
API-profile check across **7/7** pure assemblies (`Core`, `Simulation`, `World`, `Progression`, `Persistence`, `Campaign`, `Presentation`), type-checked across **12/12** full Unity 6 assemblies (`unity_type_check.py`, `0` errors / `0` warnings), and executed under NUnit outside Unity (`319 / 319` tests passing, `0` failed, `0` warnings; `Docs/evidence/headless-cs/`). Device framerate/feel certification remains M6/M7 scope (KI-001, KI-010, KI-016).

## 2026-10-21 — Batches 1–5: Full Mainland World, Q01–Q20 Campaign Spine, 4-Vehicle Fleet, Contracts, Relics, UI Glue & 6-Gate CI

Five clean, verifiable batches closed the remaining engineering, content-loading, world-pipeline, campaign-completion, and CI-gate gaps across Milestones **M1–M4**:

1. **Batch 1 (`5ff167d`) — Core Physics, Winch, 4-Vehicle Specs, Recovery & Pause Stack (`DEF-026..029`, `KI-025`)**:
   - Implemented pure, deterministic `WheelRigMath`, `WinchMath` + `WinchController` + `WinchAnchor` (line-of-sight check, anchor rating, 2 s excess-tension safety pause, research-resolved pull force), full 4-vehicle `VehicleSpec` definitions (`Scout S1`, `Mule M2`, `Lynx L3`, `Atlas A4`, closing `DEF-028`), `RecoveryRules` fixes (`DEF-026`, `DEF-027`), `ScreenFlowController` modal pause stack (`DEF-029`), and `VehicleController` runtime application of resolved tire/suspension/chassis stats, vehicle switching, and winch reel control.
   - Added 17 targeted NUnit tests + caught **8/8** mutants.

2. **Batch 2 (`1ab6047`) — Single-Source Authoritative JSON Catalog Loading (`KI-046` Resolved)**:
   - Replaced duplicated hardcoded runtime catalogs with `ItemCatalog.LoadFromJson`, `CraftingService.LoadFromJson`, `CampaignContent` vehicle catalog loading (`vehicles.json`), and `MissionService(IEnumerable<MissionDefinition>)` (`missions.json`).
   - Verified with live JSON mutation tests (`SingleSourceJsonLoadingTests`) proving runtime item masses, recipe fees, vehicle payload limits, and mission payouts move immediately when the JSON data changes.

3. **Batch 3 (`e70b6c4`) — Full 6,144 m Mainland World, Hydrology, Route Graph, Baking & §8.4 60% Target (`KI-027`, `KI-029`, `KI-030`, `KI-037`, `KI-048` Resolved)**:
   - Implemented 5-biome mainland heightfield + coastal boundary masking (`7,518 / 9,216` countable land cells excluding ocean/boundary cliffs), `WorldHydrology` (rivers, Canyon flood channel, City canals, Wetlands tidal basin with calm waiting), `MainlandRouteGraph` (`26` validated route edges across all 5 regions, max grade `14.20° < 16.0°`), `WorldScatterSurface`, `WorldStreamer` MonoBehaviour chunk host, `MainlandMapTerrain` real elevation + LOS sampling, `WorldBaker`, `SceneBuilder` mainland setup, and deterministic layout generator `Tools/Content/author_world_layout.py`.
   - Placed all `100` landmarks (`20` per biome), `120` caches, `5` regional garages, `10` camps, `25` relics, `68` contract sockets, and all `Q01–Q20` mission sites (`>= 40 m` clear of every garage arrival apron, pinned in `formula_checks.py`).
   - **Closed `KI-048`**: the real §8.4 progression test now reaches **`67.05%`** of countable mainland cells by vehicle driving alone (`70.10%` including vista surveys), cleanly clearing the 60% Frontier Observatory finale threshold without lowering the threshold or gaming the mask.

4. **Batch 4 (`6214eee`) — Complete `Q01–Q20` Campaign Execution, 4-Vehicle Fleet, Contracts, Cosmetics, Settings & UI Glue (`KI-040`, `KI-045` Resolved)**:
   - Implemented end-to-end execution for every story mission **`Q01` through `Q20`** (*"An Atlas for Everyone"*), Q07 Canyon bridge infrastructure unlock, Q15 heavy cargo delivery (`400 kg` bridge girder requiring `Mule M2`'s `520 kg` capacity over `Lynx L3`'s `200 kg` limit), Q18 Highlands sensor core delivery, Q20 Frontier Observatory finale (`5` active relays + `>= 60%` mainland mapped), credits flow, and open postgame free exploration.
   - Implemented 4-vehicle fleet purchasing, switching, per-chassis state persistence, and automatic safe cargo overflow settlement into `GarageStorage`; full contract execution across all 30 authored contracts (`GentleDelivery` +100 undamaged driving bonus) + 5 repeatable job templates; relic set cab memorabilia cosmetics; calm camp/hub tidal & weather waiting; independent `SettingsFile` persistence without save-slot side effects (`§17.3`); headless `.NET Standard 2.1` compilation of `Wayfinder.Presentation`; and full `VerticalSliceDriver` HUD/Fleet/Contracts/Cosmetics/Settings/Credits overlays.
   - Verified end-to-end in `FullCampaignCompletionTests` (`Q01 -> Q20` + save/continue round-trips in `1.26 s`).

5. **Batch 5 — Contract Socket & Relic World Sweep Closure (`KI-043`, `KI-047` Resolved) + 6-Gate CI (`Tools/Build/run_all_checks.py`, `.github/workflows/verify-headless.yml`)**:
   - Wired uncollected world relics into `CampaignSession.SensorScan` (`80/140/220 m` pulse + `45 m` directional precision), enforced world placement + biome parity + `40 m` garage clearance across all authored contract sockets and all `25` relics in `validate_content.py`, and verified in-field contract socket completion + relic sensor sweep/recovery in `KI_043_And_KI_047_ContractSocketsAndRelics_PlacedSweptAndCompletableInField`.
   - Added one-command verification runner `Tools/Build/run_all_checks.py` and push/PR GitHub Actions workflow `.github/workflows/verify-headless.yml` (plus preflight gates in `Build.yaml` and `android-cloud-build.yml`).
   - **All `6/6` headless & static gates + live Unity `6000.3.26f1` Android APK cloud build pass with `0` errors and `0` warnings**:
     - `validate_content.py`: `0 error(s), 0 warning(s)`
     - `formula_checks.py`: `0 failure(s)` (including `relay.wetlands <-> garage.wetlands 42.5 m >= 40.0 m`)
     - `economy_sim.py`: `0` deadlocks, `0` arbitrage paths across all 3 play patterns
     - `headless_cs.py all`: **`319 / 319` EditMode NUnit tests passed (`0` failed, `0` warnings)**, **`7 / 7` `.NET Standard 2.1` profiles OK**, **`31 / 31` Unity files syntax-clean**
     - `unity_type_check.py`: **`12 / 12` full Unity assemblies compiled cleanly (`0` errors, `0` warnings)**
     - `unittest discover Tools/Build`: **`117 / 117` CI/build diagnostic tests passed**
     - **Live GitHub Actions Verification (`39597750043`)**: `Verify Wayfinder Gates` completed `success` in `3m41s` (`0` errors, `0` warnings, `0` annotations)
     - **Live GitHub Actions Real Unity `6000.3.26f1` Android APK Build (`39597749993`, job `119214190653`, closing `KI-044`)**: compiled all **12 Wayfinder assemblies** inside real Unity `6000.3.26f1`, completed `Wayfinder.Editor.ProjectSetup.Setup` cleanly (`2026-10-21T12:21:33.8608930Z`), built `Builds/Android/Wayfinder-dev.apk` (**`50,863,818` bytes**), and uploaded artifact `Wayfinder-dev-APK` (ID `12345987238`, `49,345,425` bytes compressed)

## 2026-10-21 — Batch P: §8.4's exploration rewards, the finale gate, and a target the game does not meet

Batch O closed §8.3. §8.4 was the rest of MAP-03: its rewards existed in `DiscoveryService` and were
partly covered, but **nothing asserted `MapCoveragePercent` or `MeetsFinaleMapRequirement`**, and the
target progression test §8.4 explicitly mandates did not exist (D-046).

**The mandated test was written, and it reports the target is not met.** §8.4: "Target progression tests
must show that story routes plus reasonable detours can achieve 60%; otherwise adjust route exposure or
the threshold." Measured with the real reveal code and real content: playing Q01–Q04 end to end reveals
**1.22%** of countable cells (112). Adding every detour content places — each landmark, cache, site,
garage and camp socket, plus each checkpoint route walked at 32 m steps, 332 reveal stops — reaches
**7.22%** (665 of 9216). The finale needs 60%, i.e. 5530 cells.

Two causes compound. The slice places **one** checkpoint route (`route.forest.ford`, 2 checkpoints) and
15 positioned points, and missions Q05–Q20 have no placed sites, so for most of the game there are no
story routes to drive. And `BakeCountableMask` keeps every cell whose base height is above sea level —
on the canonical seed **none falls below it** — so the mask counts all 9216 = 96×96 cells even though its
own doc comment says "excluding ocean/decorative cliffs". The denominator is the whole map, not the
playable region. Neither was tuned away: lowering 60% would falsify a blueprint number for the full game
to make a slice test pass, and shrinking the mask to the slice's bounding box would game the metric.
Both real fixes need M3 (KI-030's route graph, KI-027/038's bake), so this is **KI-048**.

**What was verified.** 120 Salvage once per landmark under `reward.landmark.<id>`; 50 Salvage per 50
newly revealed countable cells under per-threshold `reward.map.N` keys, **escrowed not banked**; the
paid-threshold index persisted across save/reload so no threshold can pay twice; one ledger holding both
namespaces with separate keys; and the gate flipping at exactly 5530 of 9216 cells. §8.4's literal
numbers are pinned absolutely, because every other assertion derives from those constants.

**One behaviour that looked like a bug and is not.** Discovering a *vista* landmark escrowed 220 Salvage,
not 120. §8.1 makes a vista survey a 384 m disc, which reveals enough countable cells to cross mapping
thresholds — so the landmark pays its own 120 **plus** 50 per threshold, under separate keys. That is
correct, and is now asserted deliberately rather than discovered by accident.

12 new tests in `CampaignExplorationProgressionTests`; suite 282 → **294**, 0 warnings. **13/13** mutation checks caught on the second run (run 1: 10/13; all three survivors were test weaknesses, fixed in the tests).

## 2026-10-21 — Batch O: §8.3's relic sets, and a sensor loop that finally reads SignalRadiusM

MAP-03 (§8.3–8.4) was the last dependency-ready M2 gap: its files are engine-free, unlike DRIVE-04's
`Presentation/PresentationModels.cs` and `Platform/InputRouter.cs`. Recon split it into three different
shapes of "implemented" (D-045).

**Relic sets had no code at all.** `DiscoveryService` kept a `HashSet<string>` behind an unvalidated
`TryAddRelic(string)` — no set concept, no biome grouping, no reward keys. `relics.json` (25 relics,
five per biome, each with a reward key, `protectedLedger: true`, `sellable: false`) was checked by
`validate_content.py` and never loaded by the game, because `CampaignContent.RequiredFiles` did not
list it: KI-046's duplication shape in a third table. The file is now required and parsed, sets are
grouped per biome and Ordinal-sorted, and `CollectRelic` refuses an id content does not define
(`ContentMissing`) instead of accepting any string. A relic goes only into the protected ledger — no
cargo slot, no mass, never sellable — each relic claims its own reward key once, and a completed set
claims a separate `reward.relicset.<biome>` key. Per §8.3 a completed set moves **no** resolved stat:
cosmetic memorabilia and journal content, not traction or fuel.

**§8.3's sensor ranges were composed and consumed by nothing.** `VehicleStatsResolver` composes a
baseline `SignalRadiusM` of 80 m; `ResearchService` raises it to 140 m at tier 9 (Radar I) and 220 m at
tier 19 (Radar II); `upgrades.json` agrees with §11.2:726/:736; a determinism test pinned the numbers.
No code read the result, so **both paid radar upgrades changed no behaviour** — a green stat test was
not evidence the feature worked. `Campaign/Map/SensorLoop.cs` is that consumer: a pulse inside the
resolved radius, a trustworthy bearing and the true position only inside 45 m, and beyond it the same
deterministic search-area centre `MapMarkerRules` already draws, so §8.3's "a search area, not exact
vertical navigation" is one implementation rather than two and the sensor and map cannot disagree.

**§8.4's rewards and gate were already real** (`DiscoveryService`: 120 Salvage per landmark, 50 per 50
newly revealed countable cells with a paid-threshold index, `MeetsFinaleMapRequirement` at 60%) and are
partly covered by `CampaignSessionTests`. The target-progression test §8.4 mandates — story routes plus
reasonable detours must reach 60% — is still outstanding and is the next MAP-03 step.

16 new tests in `CampaignRelicSensorTests`; suite 266 → **282**, 0 warnings. **23/23** mutation checks caught on the second run (run 1: 21/23; both survivors were one test weakness, fixed in the test). Relics are still
placed nowhere in the world, so the sweep covers the sites content does place and relic sockets join
when M3 places them (**KI-047**).

## 2026-10-21 — Batch N: the `ApplyEffectiveStats` seam — researched suspension, clearance and winch reach the rig (KI-025 narrowed)

KI-025's remaining shape was precise: the resolver produced suspension travel, ground clearance
and winch values, the garage displayed them, and nothing pushed them into the WheelColliders —
tiers 5 and 14 changed a panel number, not the vehicle. There was also no single seam a
fitted/unfitted loadout change could enter the rig through.

**What changed.** New engine-free `Simulation/WheelRigMath.cs`: `WheelRigSettings` (immutable) and
`WheelRigMath.FromStats(spec, stats)` translate one resolved stat set into rig numbers — travel
(clamped 0.05–0.60 m), authored spring rates passed through, dampers scaled by
`DampingEffectiveness` (§5.5), clearance gain as a wheel-center offset (−delta, clamped
−0.05…+0.20 m), radius passthrough, mid-travel rest, and winch reach/force with
`WinchCanReach`. The per-wheel forward/sideways friction-stiffness and brake-envelope formulas
moved here verbatim from `VehicleController.SetWheelDrive`, so the rig and the tests share one
source. `VehicleController.ApplyEffectiveStats(stats)` is the seam: it writes geometry to each
WheelCollider only when `RequiresGeometryUpdate` trips (steady state rewrites nothing, §18.2),
captures authored wheel centers lazily per wheel (scene builders assign colliders after Awake),
sets Rigidbody mass from the resolved total, and exposes `HasWinch`/`WinchReachMeters`/
`WinchCanReach`. FixedUpdate calls it after every resolve; `VerticalSliceDriver.ApplySessionToVehicle`
calls it with the session's stats. Center of mass is deliberately untouched — §4.2 requires it to
be solved against the imported chassis datum in a calibration scene, not assigned blindly.

**Evidence.** Suite 266 → **278/278** passing, 0 warnings (12 new `WheelRigMathTests`); **8/8**
mutation checks caught (`Docs/evidence/rig-stats-seam-2026-10-21/`) — the first run reported 7/8:
mutant N6 (travel never counts as geometry) survived because the travel test also changed
clearance, and the clearance clause masked the dead travel clause; isolating each field caught it.
`validate_content.py`, `formula_checks.py`, `economy_sim.py` clean; 30 Unity-dependent files still
parse. Not proven here: any Unity-side behaviour — `ApplyEffectiveStats` is syntax-checked only
(KI-026), WheelCollider spring/friction values remain authored starting points needing M1
skidpad/ledge calibration in-editor, and the M2 gate still needs the 30-minute on-device playtest.

**Remaining dependency-ready work without Unity:** KI-046 (load the item and recipe tables from
content instead of hardcoding them); KI-037 `WorldStreamer` host; KI-038 baker `IScatterSurface`;
KI-027 slice terrain bake; KI-029 `IMapTerrainSource`; KI-030 route graph.

## 2026-10-21 — Batch M: §10.4's arbitrage rule, and the content tables the runtime never loads

§10.4:698 asks for three things — materials sell at 40% of purchase price rounded down, crafted
consumables sell for less than their total input purchase value, and "add an automated arbitrage test;
crafting/reselling must never create currency". That test already existed in **three** places; reading
all three against the sentence found two real problems (D-043).

**Every existing check was weaker than the spec.** `CraftingService.CraftResaleCreatesCurrency` (QA case
17), `validate_content.py` and `economy_sim.py`'s `arbitrage_scan` all added the crafting fee to the
input side before comparing. §10.4 counts *materials only* — the fee is QA-17's separate concern — so a
recipe selling above its materials but below materials + fee passed all three while breaking the rule as
written. Today's four recipes clear both bars (repair_kit 18 < 32, tire_patch 8 < 12, recovery_boards
14 < 34, camp_kit 40 < 89), so this was a latent hole rather than a live defect. All three checkers now
assert both rules separately, and the two Python ones report which rule fired.

**The checks read files the runtime never loads.** `ItemCatalog` (19 items) and `CraftingService.Recipes`
(4 recipes) are hardcoded C# tables. `items.json` / `recipes.json` are read by the two Python validators
and by the editor's `ContentImporter` (which only collects ids); `CampaignContent.RequiredFiles` lists
neither. So every price, mass, stack-size, protected-ledger and arbitrage rule this project validated
applied to content the game ignores, and the two representations agreed by luck — DEF-016's shape, which
the validator's own header warns about. `EconomyArbitrageTests` now compares every field of every entry
in both tables, so they cannot drift without a failing test (mutants M3–M6 each drift one field and are
caught). The duplication itself is **KI-046**: loading the JSON through `CampaignContent` and deleting
the hardcoded tables is the right fix, but it needs a Unity-side load path that cannot be verified from
here, so the parity test buys the same protection today at a fraction of the risk.

**What the 12 new tests execute.** Table parity for items and recipes; the sweeps are non-vacuous (table
sizes pinned at 19 and 4, and the predicate is proven to fire on a deliberately profitable recipe — one
polymer in, a camp kit out, sell 40 > materials 12); §10.4's rule with the fee excluded *and* QA-17 with
it included; every item sells at the 40% floor and never for what it cost, at any quantity from 1 to 10;
per-unit flooring pinned against flooring the total (three polymer pay 12, not 14); the nine unsellable
objects refused by category, and Salvage itself refused because it banks 1:1 — selling a bundle would
turn it into currency twice; the `sellable` flag exercised on a plain Material, which no current item
does (all nine unsellable objects are also quest or protected, so the category refusals alone would
reject them and the flag looked redundant — mutant M11 proved the suite could not tell); and the full
buy → craft → sell loop per recipe, asserting the fee is
charged exactly once (KI-022), the inputs are consumed rather than duplicated, and the wallet ends
strictly below where it started.

**Evidence.** Suite 254 → **266/266** passing, 0 warnings; **12/12** mutation checks caught
(`Docs/evidence/arbitrage-content-parity-2026-10-21/`); a validator **negative control** injects a
recipe the old check passed (sell 16, materials 12, materials + fee 22) and shows only the new rule
reporting it, with `recipes.json` restored byte-identical; `validate_content.py`, `economy_sim.py` and
`formula_checks.py` clean. Not proven here: any Unity-side behaviour (KI-026), and the M2 gate still
needs the 30-minute on-device playtest.

**Remaining dependency-ready work without Unity:** KI-046 (load the item and recipe tables from content
instead of hardcoding them); KI-025 `VehicleController.ApplyEffectiveStats` seam for per-wheel
grip/suspension geometry; KI-037 `WorldStreamer` host; KI-038 baker `IScatterSurface`; KI-027 slice
terrain bake; KI-029 `IMapTerrainSource`; KI-030 route graph.

## 2026-10-21 — Batch L: §10.4 community logistics — free instant hub-to-hub transfer (KI-028 closed)

§10.4:694's last unwritten rule is implemented, executed and mutation-checked headlessly: "Items
stored in any camp are part of a shared logistics inventory **only after** a safe-hub transfer action,
not magically accessible for field repairs… version 1 allows free instant transfer among activated
hubs while the player is at a hub; no field access. Explain this as community logistics."

**What changed.** `GarageService.TryLogisticsTransfer(currentHubId)` already carried the at-a-hub half
of that rule; nothing called it. `CampaignSession` now resolves where a hub keeps property —
`HubStore(hubId)`: every unlocked garage addresses the ONE unlimited `GarageStorage` container, every
activated camp its own `CampStorageFor(campId)` (D-039), anything else nothing — and `LogisticsHubs()`
lists activated hubs deterministically (garages then camps, each sorted) so a UI list and a snapshot
capture agree. `TransferToHub` / `TransferFromHub` are one-line wrappers over a single
`TransferBetweenHubs`, so send and pull cannot drift apart.

**The gate is hub activation, not a content service (D-042).** Hub travel requires the destination's
content to declare `hubTravel` because it moves the *vehicle*; logistics moves *property*, and §10.4
conditions it on nothing beyond "activated hubs while the player is at a hub". `camps.json` declares no
`storage` function for any camp, so a service-flag gate would have silently disabled camp logistics
for all ten of them. The no-field-access rule is *asked of* the progression service rather than
reimplemented, so one definition of "at a hub" governs travel, logistics and the garage-only services.

**Two no-op transfers are refused, not silently accepted.** Garage↔garage resolves to the same store,
so a "successful" transfer would move nothing yet still emit a notice and write a verified save — a lie
in the UI and in the event log. A transfer to the hub the player is already at is refused earlier with
its own detail, because the shared-garage wording would be wrong for a camp. Both are `WrongState`, and
the tests assert the *detail*, which is what makes the two paths distinguishable.

**Free, instant, critical.** No fee, no clock advance, no travel time; the move runs inside
`RunCritical`, so it is acknowledged only with a verified save and rolls back completely otherwise
(§12.4/§17.4). Refusal order: unknown item → protected ledger object → non-positive quantity → not at a
hub → no hub selected → already at that hub → hub not activated → same store → transaction. The garage
panel gained `CurrentHubId` plus one `LogisticsRow` per activated hub with used slots, mass, capacity
(§10.4 "show capacity") and stacks; `DisplayNames` gained `Camp`/`Hub`, so a row reads "Forest A Camp"
instead of `camp.forest.a`.

**A surviving mutant removed dead code.** The first draft checked `HubStore(other) == null` and then
re-checked the resolved `from`/`to`. Mutant L5 survived that draft, proving the earlier check
unreachable in every case; the duplicate is gone and the surviving guard sits immediately before the
dereference it protects.

**Evidence.** Suite 239 → **254/254** passing, 0 warnings; new `CampaignLogisticsTransferTests` (15);
**18/18** mutation checks caught (`Docs/evidence/hub-logistics-2026-10-21/`); `validate_content.py`
and `formula_checks.py` clean; 30 Unity-dependent files still parse. Not proven here: any Unity-side
behaviour — the driver's logistics panel is syntax-checked only (KI-026), and the M2 gate still needs
the 30-minute on-device playtest.

**Remaining dependency-ready work without Unity:** ~~§10.4's automated arbitrage test~~ **done
2026-10-21 (Batch M, D-043)**; KI-025 `VehicleController.ApplyEffectiveStats` seam for
per-wheel grip/suspension geometry; KI-037 `WorldStreamer` host; KI-038 baker `IScatterSurface`;
KI-027 slice terrain bake; KI-029 `IMapTerrainSource`; KI-030 route graph.

## 2026-10-21 — Batch K: §10.2 equipment slots and swappable tire sets (KI-028 closed)

The last open half of KI-028 is implemented, executed and mutation-checked headlessly. §10.2 gives the
Scout one module per named slot — tires, suspension, engine tune, tank, intake, differential, cargo
rack, sensor, winch — plus **two utility slots**, with tire sets mutually exclusive (D-041).

**What changed.** `ModuleSlot` is now part of the canonical 20-tier table, and `upgrades.json` mirrors
it as `moduleSlot`; both spell slots the way `Wayfinder.Simulation.EquipmentSlots` already did, so the
enum, the content, `validate_content.py` and `ContentCatalogTests` cannot drift on names.
`ResearchService.ApplyTo` composes **only what is fitted** — before, owning every tier stacked three
cargo racks and two suspension packages into one vehicle. Researching a module fits it (the tree is
strictly progressive, so the newest module per slot is the default, and all 216 pre-existing tests keep
their meaning); `Fit`/`Unfit`/`CanFit` let the player choose an older module or none, which is the
"meaningful terrain preparation" §10.2 asks for. Slot-less tiers (8 Mud Tires, 18 Cold-Weather Kit) are
unlocks, not equipment: researched is enough, they always compose, and they occupy no slot.

**Two content defects found while wiring this are fixed.** Nothing in content or code ever set
`Stat.RockTires`, so the Rock tire set — priced in §10.2 at +20% dry rock grip — was unreachable in
every save; §11.2 tier 13 now carries it. And tier 20 (Expedition Calibration) takes the engine slot
from tier 10 but only listed the drain change, so the capstone silently dropped Engine Tune I's ×1.10
torque curve; §11.2:739 asks for explicit final stat composition, so tier 20 now carries the torque
curve forward and the drain is its own ×0.90 rather than ×1.04 ×0.90.

**Tire sets.** `SelectTireSet` mounts one set at a time, gated on the research that unlocks it
(§11.2 tiers 8/13/18). Unlocks are derived from *research*, not from the fitted loadout, so removing
the differential lock never un-unlocks Rock. `CampaignSession.ResolveStats` — the single resolution the
garage and driving share (§11.2:741) — passed `TireSet.AllTerrain, …, false, false, false` before and
now passes the mounted set plus research-derived unlock flags, and `VerticalSliceDriver` assigns
`vehicle.tireSet`, which nothing did before, so the physics rig's own `GripFor` finally sees the
player's choice (narrows KI-025).

**Commands, persistence, migration.** `EquipModule`/`UnequipModule`/`SelectTireSet` are garage-only
(§10.4 "vehicle change"), run inside `RunCritical`, re-configure the containers, clamp fuel to a
shrinking tank (§5.4), and then enforce **QA case 9**: if the loaded cargo no longer fits, the command
returns `OverCapacity` and the verified snapshot rollback restores the previous loadout — the check
runs after the swap, so it tests the real composed capacities rather than a prediction. Persistence is
additive: `VehicleDto.equippedTireSet` defaults to `AllTerrain`, so **no schema bump** was needed
(D-021 precedent), while `equippedModuleIds` now records the fitted loadout and `unlockedTireSets` is
written from research. A save written before slots existed lists every researched module as equipped;
`Restore` reconciles that to the highest tier per slot (first two for Utility), which reproduces the
old rank-based composition exactly, so no existing player's vehicle changes and no research is lost
(§17.5). The garage panel gained slot/fitted/can-fit state, the module a fit would displace, and one
row per tire set with the tier that unlocks a locked one.

**Evidence.** Suite 216 → **239/239** passing, 0 warnings; new `CampaignModuleSlotTests` (22) plus
`UpgradeTable_MatchesCanonicalSlotsAndEffects_D041`; **27/27** mutation checks caught
(`Docs/evidence/module-slots-2026-10-21/`); `validate_content.py` (now pinning the slot table, the two
utility slots and all three tire-set unlocks) and `formula_checks.py` clean; 30 Unity-dependent files
still parse. Not proven here: any Unity-side behaviour — the driver changes are syntax-checked only
(KI-026), and the M2 gate still needs the 30-minute on-device playtest.

**Remaining dependency-ready work without Unity:** ~~§10.4 free instant hub-to-hub *logistics*
transfer~~ **done 2026-10-21 (Batch L, D-042)**; KI-025 per-wheel grip/suspension geometry seam;
KI-037 `WorldStreamer` host; KI-038 baker `IScatterSurface`; KI-027 slice terrain bake; KI-029
`IMapTerrainSource`; KI-030 route graph.

## 2026-10-21 — Batch J: safe-hub travel + per-camp storage (KI-028 closed at domain level)

The two M2 gaps that needed no Unity are now implemented, executed and mutation-checked headlessly:
§10.4 safe-hub travel between activated garages and camps, and §12.2 per-camp storage with the
project's **first real save migration** (schema 1 → 2).

**Hub travel (§10.4, D-039).** `CampaignSession.CurrentHubId` answers "which hub am I at?" — the
parked hub in garage mode, otherwise the nearest *activated* camp whose socket radius contains the
pose, otherwise null (the open field is not a hub). `TravelToHub(destinationHubId, inWater,
inDeepMud)` is free, instant and refuses, in order: an empty destination, a non-hub position, a
dangerous field situation ("no fast travel out of a dangerous field situation; use full rescue"),
self-travel, a hub `GarageService.TryHubTravel` will not activate, and a hub whose content does not
declare the `hubTravel` service (`garages.json services` / `camps.json functions`, now parsed). On
success it re-bases the pose **and** the safe pose, emits `CampaignNoticeKind.HubTravelled`, charges
nothing, and commits through `RunCritical` — a failed verified save rolls the whole move back.
Mid-expedition travel deliberately leaves `Expedition.LastGarageId` alone, so fast travel can never
move the extraction target (§12.4). `SpawnFor(hubId)` now resolves activated camp sockets as well as
garage positions; before this it returned the home garage position for any non-slice id, so a
session parked at a camp would have departed from the wrong place.

**The camp/garage service split (§10.4/§12.1–12.2).** `AtGarage` ("parked at a garage") is now
separate from `InGarage` ("parked, not on expedition"), and the six garage-only services — mission
board, research, contracts, loadout moves, crafting, selling — gate on `AtGarage`. A camp therefore
offers save, deposit, fuel, repair supplies, time of day, map and hub travel, and nothing permanent.
`AtGarage == InGarage` for every save that predates hub travel (a parked session's `LastGarageId` was
always a garage), so the change is behaviour-preserving for existing saves and only bites once hub
travel parks a session at a camp.

**Per-camp storage (§12.2, D-040).** `CampaignSession.CampStorageFor(campId)` replaces the single
static pooled container: what you leave at camp A is not waiting at camp B. Each store is sized by
that camp's own `camps.json storageCapacityKg` (service default 500 kg as the fallback for content
that omits it), configured on load, on `EstablishCamp` and defensively before a deposit; the map's
camp tooltip now quotes the selected camp's capacity. `SavePayload` gains `campStores`
(`CampStoreDto` = campId + items) and `SaveService.CurrentSchemaVersion` is **2**.
`SaveMigrations.Steps[1]` merges the pooled v1 `campStorage` rows by (itemId, missionInstanceId)
into the store of the first camp in `activatedCampIds` — or into `garageStorage` when the player
never established a camp — drops rows that carry nothing, empties the pooled field so the step cannot
double-apply, and recomputes the payload checksum so the migrated envelope stays self-consistent
(§17.4). The `Migration` delegate is typed on `SavePayload` rather than `JObject`: the first
implementation was a JObject transform and it *silently lost the migrated store* (re-assigning an
already-parented `JArray` back onto its own `JObject` detached it), which is exactly the failure mode
a typed step cannot have. Restore rebuilds each camp's container and also adopts pooled rows from any
payload that still carries them, so a hand-edited or unmigrated file cannot lose property (§17.5).

**Evidence (executed here).** `python3 Tools/Build/headless_cs.py all` → 7 assemblies, **0 warnings**
at `-warn:4`, .NET Standard 2.1 profile OK, 30 Unity-dependent files parse, **216/216 EditMode tests**
(188 → 216: 15 `CampaignHubTravelTests`, 9 `CampaignCampStorageTests`, 4 migration tests in
`PersistenceTests`). `validate_content.py` and `formula_checks.py` still pass. **27/27 mutation
checks** on the new behaviour are caught: 15 for hub travel (content gate, water/mud refusal,
extraction-target re-base, `AtGarage` guards in both files, camp activation, socket radius, notice,
safe pose, progression gate, open-field refusal ×3, `SpawnFor` camp sockets, verified-save rollback)
and 12 for per-camp storage (pooled id, content capacity, establish/deposit wiring, both migration
branches, merge-vs-append, pooled-row clearing, malformed rows, checksum, restore, adoption,
capture double-write). Two mutant survivors were found and fixed by strengthening the tests rather
than the code: the open-field refusal originally travelled to the *same* hub it fell back to (so
"already at that hub" masked the missing hub check), and the merge-vs-append mutant needed a
one-stack-per-item assertion.

**Not in this batch (still open in KI-028):** §10.2 module *slot equipping* — researched modules are
still auto-installed (D-023). Also unchanged: hub travel has no UI (the garage/camp screens are
Unity-side, KI-026), and `DepositAtCamp` still does not require physical proximity to that camp
(pre-existing; the domain has no camp-visit check to hang it on).

---

## 2026-10-20 — APK runs on Moto G45; M0 smoke gate reached (KI-006 narrowed)

An Android development APK produced by the cloud workflow is **installed and running on a Moto G45**. The greybox vertical-slice scene renders, the HUD shows fuel/cargo/salvage/speed, touch controls (BRAKE / GAS / RIGHT / HOLD INTERACT) respond, the pause overlay (Resume, Rescue, Save & quit to title) works, the minimap draws, the Supplies button is present, and Q01 "Collect Salvage from a cache" is active on a moving vehicle (~78 km/h, autosave ticking). This is the first device evidence for the project and the first concrete result of the cloud build — the M0 smoke gate is reached, though not yet closed because runtime errors remain.

**Open findings from this run (Development Console):**

| Symptom | Likely cause | Action |
|---|---|---|
| `InvalidOperationException: Binding 'Steer:<Keyboard>/a[KeyboardMouse]' is marked as being part of a composite but the preceding binding is not a composite` (repeated for `d`, `leftArrow`, `rightArrow`) | `WayfinderControls.inputactions` declares the four `Steer` keyboard bindings as parts of a `2DVector` composite, but the composite binding itself (the `Steer` action's `KeyboardMouse` composite entry) is missing or ordered after the parts. The Input System requires the composite *before* its parts in the binding list. | Add / reorder the `Steer` composite in `WayfinderControls.inputactions` so the `KeyboardMouse` composite binding precedes the four `Keyboard`/`Mouse` parts. Re-export / re-generate the JSON and re-bake. |
| (Implied) touch controls work but keyboard steering fails | The composite that maps WASD / arrow keys to a `Vector2` is broken at the Input System level, so the `Steer` action reads nothing from the keyboard. Touch `Drive` bindings (likely plain 1D axis) still bind. | Fix the composite; then verify WASD/arrow steering on device. |

**Milestone status update:**
- **M0 Foundation**: status changes from "Implemented — domain layer Verified (headless); gate Blocked on toolchain" to **"Implemented — domain layer Verified (headless); gate Blocked on runtime errors on device"**. Unity 6000.3.26f1 compiles the engine-free assemblies on a cloud runner (KI-001 mitigated); an APK now installs and runs on a Moto G45 (KI-006 narrowed to a runtime Input System bug, not a build failure).
- **M1 Vehicle proving ground**: unchanged — `Implemented (unverified)`. The physics rig renders on device but no PlayMode tests or handling measurements have been collected; the steering input bug blocks any quantitative assessment.
- **M2 Forest vertical slice**: unchanged — `Implemented (syntax-checked only)`. The greybox slice scene runs; the mission, HUD, minimap and pause flow all function. Closing the M2 gate now needs the input fix plus a 30-minute on-device playthrough with interruption / kill tests.
- **M3 World pipeline**: unchanged — `In progress` (headless-verified engine-free layer; Unity host unimplemented).
- **BUILD-01**: **narrowed to runtime fixes** — no longer blocked on Unity compilation or package resolution; blocked on composite binding repair (this batch) and PlayMode test execution.
- **QA-01**: case 1 (landmark reward) through case 11 (fuel/condition bounds) now have *device-exercised* evidence for the APK build path; the remaining cases still need on-device assertions.

**Next action:** fix the `WayfinderControls.inputactions` composite binding order (D-038, below), rebuild the APK, and re-run on device. If the keyboard steering composite is the only issue, a single rebuild closes KI-045 (see below) and unlocks the M2 playtest.

---

## Latest Android APK workflow attempts — 2026-10-18 (three runs), diagnosed 2026-10-19

Runs [39139527909](https://github.com/boss-of-python/Wayfinder/actions/runs/39139527909),
[39141218150](https://github.com/boss-of-python/Wayfinder/actions/runs/39141218150) and
[39141401948](https://github.com/boss-of-python/Wayfinder/actions/runs/39141401948) all ran
current `main`, all passed preflight, and all failed in *Unity 1 of 2: Setup Project* after
5.3–6.5 minutes with GameCI's generic `Build failed with exit code 1`. The APK step was skipped
each time. In the build job the reporter inspected four shader-compiler logs (108–236 KB,
`buildPlatform=13`) and found **no editor log and no `wayfinder-editor-failure.log`**.

Each *Explain the Unity result* job then reported the same refusal twelve times:

```
Could not download the log of job 117718330570 after 12 attempts: the response contains terminal
escape sequences; pass --allow-escape-sequences to output it anyway. Needs actions: read; …
```

That notice is the finding. `gh api` guards raw non-JSON bodies, a game-ci Unity job log is full of
ANSI colour and `\r` redraws, and — confirmed in `cli/cli`'s `pkg/cmd/api/api.go` — the guard is
`!isJSON && !opts.AllowEscapeSequences && bodyWriter != io.Discard`, so **redirecting stdout to a
file does not bypass it**. Nothing was ever written, and the notice's `actions: read` hint was
wrong: the permission was granted. This is why KI-041 survived five dispatches (D-036).

**Fixed in this batch (on top of PR #15's `curl`-first download chain):** the fetcher sanitises
CSI/OSC sequences and `\r` out of whatever it downloads — verbatim bytes are *not* parsable, because
game-ci colourises the compile-error line itself; it writes a 400-line/400-char
`error_logs/unity-job-log.txt.excerpt` for the artefact; it prints how many bytes it stripped, so a
sanitiser that ever ate content would be visible; and its refusal notice now names the real cause
instead of always blaming `actions: read`. The reporter gained crash / OOM-kill /
fatal-error patterns (a killed editor throws no C# exception, so it leaves no breadcrumb and used
to look like "nothing matched") and now states when the breadcrumb is *absent* — which is itself
evidence that the cause is earlier than our entry point. The workflow's raw error-line grep covers
crashes, OOM kills, licence and disk-space failures, is capped at 400 lines × 400 chars, and
appends the tail of Unity's own output to `apk-build-errors.log`.

**What is now known about the Unity failure, without a dispatch:** Unity really ran for minutes;
shader-compiler logs exist, so packages resolved and import was under way (KI-036 narrows — this is
not a UPM resolution failure); and `ProjectSetup.Setup` threw no C# exception, because its
breadcrumb file does not exist. So the cause is earlier than our entry point (a compile error, a
licence problem, an unresolvable `-executeMethod`) or the editor process was killed. The leading
suspect is **KI-034**: the 1.20.1 Input System repin unblocked compilation, so these are the first
runs in which Unity reaches `Wayfinder.Platform`, `Wayfinder.Presentation`, `Wayfinder.Editor` and
the two test assemblies — never compiled by Unity, only parse-checked and stub-type-checked.

**Also verified, deliberately not changed (KI-042):** `GET /actions/caches` returns exactly one
entry (the game-ci CLI), and `Post Reuse Unity's import cache` is skipped in every run because
`actions/cache@55cc834` declares `post-if: "success()"`. No warm `Library` is possible until a run
succeeds once; caching a `Library` from a *failed* import would add an uncontrolled variable to a
diagnosis that is not finished.

**The Unity root cause is now identified from source, and no APK exists yet.** PR #15, merged while
this batch was in flight, found that `ContentImporter.cs` uses `Newtonsoft.Json.Linq` while
`Wayfinder.Editor.asmdef` did not reference `Unity.Newtonsoft.Json` — a CS0234 in an Editor-only
assembly, which aborts batchmode before `-executeMethod` and so explains the missing breadcrumb.
That is the shape KI-034 predicted; the reference is added but has **not** been compiled by Unity,
and another error may hide behind it. Nothing in this batch has run in CI either: the fetch path is
proven against faithful stubs and gh's own source, not against a live Unity log. One owner dispatch
of current `main` now yields either an APK or `file=…,line=…,col=…` annotations.
Evidence: `Docs/evidence/cloud-build-2026-10-19/`.

Latest local checks are **91/91** diagnostics tests, **23/23** mocked pipeline tests, **19/19**
mutations for this batch (and 22/22 for Batch H), a 20/20 dress rehearsal, and **164/164** headless
C# tests (last run 16 Oct; the only C#-side change since is one added asmdef reference, PR #15). None substitute for the
Unity/APK/device gates.

## Batch 2026-10-19-I — Unity's log becomes reachable *and* parsable (BUILD-01; narrows KI-041/KI-034, opens KI-042)

Requirements touched: **BUILD-01**, KI-006/033/034/036/039/041, new KI-042. Decision **D-036**.
Merged with PR #15, which landed mid-batch with the same diagnosis and a `curl`-first download; the
two halves are complementary (bytes vs. parsable bytes) and were integrated, not chosen between.
Evidence: `Docs/evidence/cloud-build-2026-10-19/` (verbatim refusals from three runs, step timings,
gh source extract, six-part dress rehearsal, 19/19 mutations).

| Item | Before | After | Evidence |
|---|---|---|---|
| Downloading Unity's editor log | `gh api … > error_logs/unity-job-log.txt` refused the body and wrote nothing; 12 retries, then a notice blaming a permission that was granted | chain of `curl` → `gh api … --allow-escape-sequences` → plain `gh api` (PR #15), then sanitising, a 400-line `.excerpt`, and a printed byte delta (this batch) | `escape-sequence-refusals.txt`, `dress-rehearsal.log`, gh `pkg/cmd/api/api.go` |
| A downloaded log that is verbatim but unparsable | colourised `…cs(112,44): ESC[31merror CS0234: …ESC[0m CR` does not match the reporter's `): error CS[0-9]+:` grep, so the compile error is not annotated — while the escape-free `Aborting batchmode` line still is, so the run *looks* diagnosed | every downloaded byte is sanitised before it is written, over both download paths; pinned by a test **and** its unsanitised control | `test_the_curl_download_is_sanitised_too`, `test_a_raw_unsanitised_log_would_miss_the_compile_error`, rehearsal part 5 |
| Escape sequences in the log | would have split the greps (`error CS0117:`, `Aborting batchmode…`) and been rejected by the workflow-command parser | CSI/OSC/lone-`ESC`/`\r` stripped; the CSI intermediate-byte class is `[ -/]`, not `[ -\/]` (a backslash is not an escape in a POSIX bracket expression — it ate real text and is pinned by mutation P4) | `test_escape_sequences_and_carriage_returns_are_stripped_from_the_saved_log` |
| A killed editor (crash/OOM) | indistinguishable from "diagnostics found nothing": no exception, so no breadcrumb, no compile error | named as `::error title=Unity hard stop::…` for `Crash!!!`, native stacktraces, `Fatal Error!`, OOM-killer/`Killed process`/cgroup-OOM, fatal signals, core dumps, `No space left on device`; benign `SIGUSR1`/`SIGINT` and "out of memory" retry lines are *not* reported | `test_native_crash_is_reported_as_the_cause`, `test_container_oom_kill_is_reported_as_the_cause`, `test_benign_signals_and_memory_retry_lines_are_not_reported_as_a_crash` |
| An absent breadcrumb | said nothing | `::notice title=Wayfinder breadcrumb absent::` — no C# exception was thrown inside the build method, so the cause is earlier or the process died. Stated only where Unity ran, never in the diagnose job's fresh checkout | `test_a_failure_with_no_breadcrumb_says_our_own_code_did_not_throw`, `test_the_diagnose_job_workspace_is_not_told_a_breadcrumb_is_missing` |
| The downloadable report | matching error lines only, unbounded | crash/OOM/licence/disk patterns added, capped at 400 lines × 400 chars, plus the last 400 lines of Unity's output from `unity-job-log.txt.excerpt` | workflow rows 3–4 in `Docs/BUILD_AND_RUN.md` |
| The refusal notice's advice | always "Needs `actions: read`", even when the token had it — three investigations chased a non-problem | derived from the error text: an escape-sequence refusal names the `gh` version, a real 403/404/scope error mentions the token, anything else points at the Actions tab | `test_an_escape_sequence_refusal_does_not_blame_the_token`, `test_a_permission_error_is_still_reported_as_a_permission_problem` |
| `Library` cache | assumed to warm up over runs | proven never to save: `post-if: "success()"` in the pinned `actions/cache`, one cache entry repo-wide. Left as-is (KI-042) | `step-timings.txt`, caches API |

- **Verified here:** 91/91 diagnostics tests, 23/23 pipeline tests, 19/19 mutations for this batch
  and 22/22 for Batch H (N10 retargeted at the moved guard), dress rehearsal 20/20 (base-commit
  fetcher reproduces the refusal and writes nothing; current fetcher downloads over both paths,
  sanitises, and the reporter emits a `file=…,line=…,col=…` annotation; an unsanitised control shows
  what sanitising buys), both workflows parsed as YAML, all six multiline `run` blocks and five
  scripts pass `bash -n`, `headless_cs.py syntax` → 30 files / 0 errors.
- **Not verified:** anything in CI. No Unity run, no APK, no device result. The Unity log inside the
  rehearsal stubs is **synthetic** — the real CS0234 text at the real `ContentImporter.cs(112,44)`
  location, wrapped in the escapes a real job log carries. It reproduces the shape, not the capture.
- **Also landed mid-batch (PR #15):** `Wayfinder.Editor.asmdef` now references `Unity.Newtonsoft.Json`,
  which `ContentImporter.cs` uses via `Newtonsoft.Json.Linq` at six places. This is the concrete
  compile error KI-034 predicted; it is read from source, not compiled by Unity.
- **Next:** one owner dispatch of current `main`, then read the *Explain the Unity result*
  annotations (`gh api repos/{owner}/{repo}/check-runs/{job-id}/annotations`) — either an APK, or
  the next compile error in file/line/col.

## Batch 2026-10-16-H — The cloud build explains itself (BUILD-01; fixes KI-039, opens KI-040/041)

Requirements touched: **BUILD-01**, KI-006/033/034/036, new KI-039/040/041. Decision **D-035**.
Evidence: `Docs/evidence/cloud-build-2026-10-16/` (API-verified annotations of run 38875757162,
the upstream game-ci invocation, 86/86 tests, 17/17 mutation check, headless re-run).

| Item | Before | After | Evidence |
|---|---|---|---|
| Diagnosing run 38875757162 | failed after 8 m 38 s with two annotations: GameCI's `Build failed with exit code 1` and GitHub's `ubuntu-latest` migration notice. **Zero** diagnostic output | Root cause proven from upstream source: game-ci runs `unity-editor -logfile /dev/stdout … $CUSTOM_PARAMETERS`, so Unity's log is the **job log** and `customParameters: -logFile …` was dead; the reporter was globbing Unity's `AssetImportWorker*` logs | `annotations-38875757162.json`, `gameci-unity-invocation.txt` |
| Where the editor log comes from | hoped-for `Logs/Unity-Setup.log` that Unity never wrote | new `diagnose` job downloads the finished build job's log via the Actions API (`fetch_job_log.sh`, retries, `actions: read`) and reruns the reporter over it; also uploaded as `Unity-job-log` | `Tools/Build/fetch_job_log.sh`, `CloudBuildWorkflowTests` |
| `report_unity_failure.sh` when it recognises nothing | exited 0 in silence — indistinguishable from a clean build | never silent: always names the files it inspected with sizes, flags "no editor log was inspected", and for an unexplained failure emits an error plus a 40-line encoded log tail; new patterns for unresolvable `-executeMethod`, `*.Exception:`, and the project breadcrumb; reads `UNITY_SETUP_OUTCOME`/`UNITY_BUILD_OUTCOME`/`UNITY_JOB_RESULT` | 63 diagnostics tests incl. the exact 38875757162 reproduction |
| An exception inside an editor entry point | vanished into stdout | `EditorFailureLog.Run` wraps `ProjectSetup.Setup` and all four `BuildCommands` entry points: appends `[Wayfinder] Editor method failed: …` + stack to `Logs/wayfinder-editor-failure.log` (collected by `Unity-logs`) and **rethrows** | `EditorFailureLog.cs`, `EditorEntryPointTests` (C#↔shell contract) |
| Runner label | `ubuntu-latest`, migrating to Ubuntu 26 on 2026-10-19 | pinned `ubuntu-24.04` in both jobs | workflow + runner-pin test |

- **Verified here:** 86/86 Python tests (63 diagnostics + 23 pipeline), 17/17 mutations caught,
  `headless_cs.py all` → compile OK / **164/164** EditMode / .NET Standard 2.1 profile OK / 30
  Unity files parse, `bash -n` on both shell scripts, four annotation shapes reproduced by hand.
- **CI follow-up:** run 38880573866 attempt 2 did execute the Batch H reporter and diagnose job
  on the PR #11 source. Setup still failed; the reporter found only worker logs and the diagnose
  job could not fetch the raw editor log. No APK or Unity root cause resulted. The later PR #12
  fetcher changes, ProjectSettings guard and this worker-tail fallback still need a fresh dispatch.
  M0/M1/M2 gates remain unchanged.
- **Blocked:** dispatching the workflow (403, no `actions: write` — KI-035). One owner dispatch of
  `arena/474c9658-wayfinder` resolves KI-041 and KI-036.

## Batch 2026-10-16-G — Scatter placement + chunk streaming planner (M3, headless-verified; Unity host not yet written)

Milestone **M3 World pipeline**. Requirements: GEN-03 (§7.6 scatter), ARCH-03 / PERF-01 (§18.3 streaming planner),
QA-01 case 12 (planner level). Closes the engine-free part of **KI-017**. Decision **D-034**. Evidence:
`Docs/evidence/world-streaming-2026-10-16/`.

| Item | Before | After | Evidence |
|---|---|---|---|
| `World/ScatterPlacer.cs` — per-candidate seeding (§7.3), chunk-independent candidate grid whose cells tile each 256 m chunk, priority-based Poisson spacing (3–8 m) that holds across chunk borders, road shoulder 1 m, slope, reserved pads, density | no scatter placer (KI-017) | **Verified (headless)** — 10 tests | `headless-console.log`, `mutation-check.log` (9 scatter mutants caught) |
| `World/ChunkStreamPlanner.cs` — request ring 3 × 3, prefetch 200 m ahead, distance hysteresis (256 / 384 / 640 m), dormant data retention, pinning, activation budget, retry → streaming defect, handle ledger, loading hold | only the state machine (`ChunkStateMachine`) | **Verified (headless)** — 11 tests, including 300 crossings with host/planner handle agreement on every tick | idem |
| `ChunkStateMachine`: `Deactivating → DataReady` (dormant retention) | no retention path | Added as a documented extension (D-034); no existing test depended on it | idem |
| Simulated Unity host (`StreamHostSim`) used by the tests; counts asset handles independently of the planner | — | Test harness; the real host is not written | `WorldStreamingTests.cs` |

- **164/164** headless EditMode tests (143 → 164), 0 compile warnings, .NET Standard 2.1 profile OK, 29 Unity files parse.
  Content validator, formula checks and economy simulation still pass (`python-checks.log`).
- **Mutation check: 15/15 caught**, baseline green before and after. Note: the first run missed one mutant (a handle
  accounting break visible only between a step and its completions); a mid-tick invariant closed it.
- **Defects found and fixed in this batch:** integer division in the scatter cell size (grid did not tile the chunk);
  chunk-index hysteresis thrashed (≈3 deactivations per boundary crossing); diagonal ring corners dropped near edges;
  chunks leaving the ring were unloaded and reloaded on re-entry. Each is pinned by a regression test.
- **Executable now (headless):** given a player position and velocity, the planner produces request, activate,
  deactivate, cancel and unload commands; the scatter placer produces the same tree/rock instances for a chunk on every
  run, with spacing respected across borders.
- **Not done (open):** the `WorldStreamer` MonoBehaviour host and Addressables handles (KI-037); scatter over the baked
  real terrain, road carve and POI surfaces (KI-038); cache/landmark socket placement (§7.2 step 9); the full-mainland
  bake and greybox traversal. **M3 gate not passed.**

## Batch 2026-10-15-F — First real Unity run: the cloud build's actual failure, found and fixed

Requirements touched: **BUILD-01**, **ENG-01**, KI-001/002/003/006/033, new KI-034/035/036.
Evidence: `Docs/evidence/cloud-build-2026-10-15/` (owner-supplied log of run 38754979851 +
33 diagnostics tests + 9/9 mutation check + headless re-run).

| Item | Before | After | Evidence |
|---|---|---|---|
| Why five cloud builds failed | `Build failed with exit code 1`, undiagnosable without the raw log | **One cause, in Unity's own package:** `com.unity.inputsystem@1.12.0` `InputSystemPluginControl.cs(47,25): error CS0117: 'BuildTarget' does not contain a definition for 'ReservedCFE'` — an enum member Unity 6000.3 removed | `unity-setup-failure-38754979851.log` lines 181/186 |
| `Packages/manifest.json` | Input System 1.12.0 (blueprint pin, cannot compile on 6000.3) | **1.20.1** (D-031; the reference is gone upstream from 1.13.1) — reasoned, **not yet executed** (KI-036) | upstream package source at tags 1.12.0…1.20.1 |
| `ProjectSettings/ProjectVersion.txt` | template placeholder `6000.3.UNVERIFIED-PIN-REQUIRED`, rewritten per CI run | **Committed verified pin** `6000.3.26f1 (de8167e7440c)`, read from the real editor banner (D-032) | same log |
| `Tools/Build/pin_toolchain.py` | always rewrote the file, dropping any revision hash | Idempotent: leaves a matching committed pin alone, exits 1 on a deliberate mismatch, accepts `--editor-revision` | `test_build_diagnostics.py`, manual 3-case check |
| Unity-facing C# verification | 29 files parse-checked only | Unity **compiled all six engine-free assemblies**; `VehicleController`/`ChaseCameraBehaviour` are now Unity-compiled, not parse-checked. The four Input System-dependent assemblies are still uncompiled (KI-034) | `Csc Library/Bee/artifacts/…/Wayfinder.*.dll` |
| `ChaseCameraBehaviour` | the run's only warning: `_photoMode` write-only (CS0414) | **Fixed:** photo mode bounds the orbit per frame via `EffectiveDistance` instead of permanently mutating the authored `distance`, and exposes `PhotoMode` | 143/143 headless, 29/29 syntax |
| `ProjectSetup` | created the generated `Resources` folders then imported into them | `AssetDatabase.Refresh()` after each created folder, so `ImportAsset` has a folder to attach to and the campaign content really lands in the APK | source diff |
| CI diagnosability | none: Unity's exit code is undescriptive, the log host is unreachable from here | `report_unity_failure.sh` → check-run annotations (compile errors with file/line/col, abort reason, exceptions, package-resolution failures, warnings in `Assets/Wayfinder`, compiled assemblies, APK size) + job summary + `Unity-logs` artifact **including `packages-lock.json`**; `check_unity_secrets.sh` → names a missing secret in seconds, never printing a value (D-033) | `diagnostics-tests.log` (33 tests), `mutation-check.log` (9/9) |

- **Verified here:** 33/33 diagnostics tests, 9/9 mutation check, 23/23 runner contract tests,
  `headless_cs.py all` → compile OK / **143/143** EditMode tests / .NET Standard 2.1 profile OK /
  29 Unity files parse, `pin_toolchain.py` idempotent on the committed pin.
- **Verified by a real Unity run (owner-supplied log):** license activation, image existence,
  package resolution, editor version/changeset, six assemblies compiling, one warning.
- **Not verified:** the Input System repin (needs one dispatch), scene generation, the
  PlayMode/EditMode suites in Unity, an APK, a device install. **No APK exists** — KI-006 and
  the M0/M1/M2 gates are unchanged.
- **Blocked:** the agent cannot dispatch the workflow (`403 Resource not accessible by
  integration`, no `actions: write`) — KI-035. The owner runs **Actions → Android APK (free
  cloud build) → Run workflow** and may select branch `arena/700fea1a-wayfinder`.

## Batch 2026-10-15-E — Free cloud build route (Implemented; never executed)

Requirements touched: **BUILD-01** (narrowed, not closed), KI-006, new KI-033. No game
code, no content and no C# changed.

| Item | Before | After | Evidence |
|---|---|---|---|
| `.github/workflows/android-cloud-build.yml` — GameCI development APK on a GitHub-hosted `ubuntu-latest` runner (manual `workflow_dispatch` only) | no cloud route; only a self-hosted Windows runner workflow | **Implemented — statically validated, never run** (KI-033) | PR #5; YAML parsed, all five action SHAs confirmed upstream, every `with:` key confirmed as a declared input, both `buildMethod` targets and the artifact path confirmed in the C# source |
| Owner prerequisites | — | repository secrets `UNITY_LICENSE`, `UNITY_EMAIL`, `UNITY_PASSWORD` must be created by the owner before the first run | documented in `Docs/BUILD_AND_RUN.md` |

- **Verified here:** workflow structure, SHA pinning, action input names, expression
  contexts, `pin_toolchain.py --editor-version 6000.3.26f1` (runs clean),
  `ProjectSetup.Setup` / `BuildCommands.BuildAndroidDev` exist as public static methods,
  artifact path == `BuildCommands.AndroidDevPath`.
- **Not verified:** no Unity, no Docker image pull, no license secrets in this environment
  — **no build log, no APK, no device result may be claimed** (KI-033, KI-006 open).
- **M0 gate:** still **Blocked** (KI-001/002/005/006). This batch only gives the owner a
  cheaper route to a development APK.

## Batch 2026-10-15-D — Exploration map + field supplies/selling + research → physics (domain Verified headless; Unity UI syntax-checked)

Milestone **M2 Forest vertical slice**. Requirements: MAP-01 (§8.1), new **MAP-04** (§13.2 minimap, §13.4
map screen, §7.6 no cache spoilers), UI-01, SAVE-01 (additive marker fields), §16.2 (2 Hz map reveal).

| Layer | Before | After | Evidence |
|---|---|---|---|
| `Campaign/Map/` (5 new files, engine-free): `ExplorationMap` (blank sheet → live fog-of-war raster, incremental redraw), `MapRaster`/palette/rasterizer, `MapMarkerRules` (spoiler policy, D-026), `MapViewport` + `MapGestureRecognizer`, `MapScreenModel`, `SliceMapTerrain` | — | **Verified (headless)** — 21 new tests | `Docs/evidence/exploration-map-2026-10-15/` |
| `World/TerrainLineOfSight` + `DiscoveryService.RevealVisibleAround` (§8.1 ridge occlusion for drive + vista; surveyed flags now obey it, D-028) | no line of sight in the campaign path | **Verified (headless)** | idem |
| `Progression/MapMarkerService` + `CampaignSession.Map` (≤ 10 custom markers, stable ids, route target) + `WorldStateDto.customMarkers` (additive, D-027) | — | **Verified (headless)** — byte-identical save/load, rescue keeps markers + cells | idem |
| `SliceFieldController` reveal cadence 1 Hz → **2 Hz** (§16.2) | 1 Hz | **Verified (headless)** | idem |
| `Presentation/MapTextureBinding`, `MapGlyphs`, `MinimapView`, `MapOverlayView`; `VerticalSliceDriver` (minimap on the HUD, M key, garage Map button, MapPaused freeze); `Tests/PlayMode/MapPlayModeTests` (2) | — | **Implemented — syntax-checked only** (+ scratch stub type-check vs real assemblies, not Unity) | `scratch-unity-stub-typecheck/` |

- **130/130** headless EditMode tests (109 → 130); 7 assemblies / 57 files, **0 warnings**; .NET Standard 2.1
  profile OK; 29 Unity-dependent files parse. **11/11** map mutation check (the first run exposed one
  coverage gap, now closed by a dedicated test).
- **Executable now (headless):** new game → the map is a blank sheet (only you, home garage, Q01 search
  circle) → driving reveals cells live at 2 Hz (soft fog edges, hillshade, ford/mud/pad) → vistas survey
  384 m with contours → markers follow spoiler rules → place/route/remove custom markers → save/load and
  rescue keep every revealed cell and marker. PNG snapshots of a scripted exploration: 0 % → 68 % mapped.
- **Open:** Unity compile/run of the map UI (KI-031), greybox-derived map terrain (KI-029), straight-line
  route estimates (KI-030). **M2 gate not passed.**

**Continuation in the same batch** (ITEM-01, ECON-01, UPG-01; D-029, D-030):

| Layer | Before | After | Evidence |
|---|---|---|---|
| `Campaign/CampaignSession.Supplies.cs`: fuel can (≥ 1 L rule, waste confirmation), repair kit (stopped, out of water, never wasted), tire patch (puncture band), selling (garage only, 40 % floor, critical save, mission camp kits kept), plus `TransactionService` `UseItem` and `SuppliesModel` / garage sell info | not exposed (KI-028) | **Verified (headless)** — 9 tests | `Docs/evidence/supplies-and-stats-2026-10-15/` |
| `CampaignSession.ConfigureResolver`; `VehicleController.StatsResolver` + resolved tank clamp; driver configures the rig | research reached physics only as tank/cargo (KI-025) | **Verified (headless)** session side — 4 tests; rig side **syntax-checked**; KI-025 partially resolved | idem |
| **KI-032 fixed:** Trail Tires I grip (`VehicleStatsResolver.GripFor`) and Engine Tune torque (`Powertrain.ResearchTorqueScale`) | no effect anywhere | **Verified (headless)** | idem |
| Supplies overlay (HUD **Supplies** button) and garage **Sell +N → Confirm?** buttons in `VerticalSliceDriver` | — | **Implemented — syntax-checked** (+ scratch stub type-check) | idem |

- **143/143** headless EditMode tests (130 → 143); 7 assemblies / 60 files, 0 warnings; 29 Unity files parse;
  **13/13** supplies/stats mutation check.

## Batch 2026-10-15-C — M2 campaign composition (domain Verified headless; Unity glue syntax-checked)

Milestone **M2 Forest vertical slice**; requirements FLOW-01/03, REC-01, MAP-02, QUEST-01/03,
ITEM-01/02, UPG-01, ECON-01, CAMP-01/02, UI-01, ARCH-01, SAVE-01, MOBILE-01, §21.3 (SLICE-21.3).

| Layer | Before | After | Evidence |
|---|---|---|---|
| `Wayfinder.Campaign` (new, 11 files, engine-free) — per-slot `CampaignSession` composition root, snapshot mapper, autosave policy, field trackers, `SliceFieldController`, HUD/garage/summary view models, content loader | — | **Verified (headless)** — 34 tests | `Docs/evidence/campaign-session-2026-10-15/` |
| Progression/Core/Persistence defect fixes KI-018 … KI-024 | defects | **Verified (headless)** — 16 regression tests; 8/8 mutation check | idem (`mutation-check.log`) |
| `Content/vertical_slice.json` + `validate_content.py` slice check | — | **Verified** — validator passes, 5/5 negative controls rejected | idem |
| `CampaignHost`, Title save slots, `VerticalSliceDriver`, world-coordinate VerticalSlice scene builder, Resources content copy, 2 PlayMode + 2 editor tests | prototype only | **Implemented — syntax-checked only** (+ scratch stub type-check, not Unity) | `headless-console.log`, `scratch-unity-stub-typecheck/` |

- **109/109** headless EditMode tests (59 → 109), 7 assemblies / 47 files, **0 warnings**, 6 runtime
  assemblies pass the .NET Standard 2.1 profile; 24 Unity-dependent files parse.
- **Executable now (headless):** new game → depart → collect → discover → return → bank → research →
  reload (byte-identical); banking interrupted after each of six persistence steps resolves to old or new
  complete state; full Q01–Q04 slice playthrough affords tiers 1–6 + a second camp with an exact ledger.
- **Open:** Unity compile/run of the glue (KI-026), partial stat → physics wiring (KI-025), compact
  placeholder placements/flat slice ground (KI-027), simplified storage/modules/hub travel (KI-028).
  **M2 gate not passed** — it requires a playable 30-minute slice and interruption tests on a device.

## Later 2026-10-15 continuation — mobile lifecycle and phone build route

- **59/59 headless C# tests pass**, including four new pause/focus ordering and
  duplicate-event regressions. **23/23** mocked Python runner tests pass. Latest
  engine-source syntax check covers 21 files with no syntax errors.
- **Implemented, not Unity-verified:** independent pause/focus adapter, authored
  water-trigger depth/stall wiring, two more PlayMode tests (seven total), mobile
  30 FPS default plus a 30/60 target toggle.
- Prepared an owner-only, manual, dedicated self-hosted Windows-runner APK workflow.
  YAML/security contracts were statically checked; no workflow/Unity build was run.
- A Moto G45 can control a desktop and install an APK, but not run desktop Unity.
  No paid machine, runner, editor license, APK or Play submission was provisioned.
- Guide: [MOTO_G45_BUILD_AND_TEST.md](MOTO_G45_BUILD_AND_TEST.md). Evidence:
  `Docs/evidence/mobile-continuation-2026-10-15/`.

## Batch 2026-10-15 — Unity preparation and driving prototype

- **Verified headlessly:** 55/55 C# domain tests pass (6 new steering/powertrain
  regressions), zero compile warnings/errors, profile checks pass. Twenty-one
  Unity-dependent sources parse successfully, **not type-checked by Unity**.
- **Verified Python tooling:** 23/23 mocked runner contract tests; data/formula/
  economy checks pass. No Unity test/build result is claimed.
- **Implemented, Unity-unverified:** generated URP/quality/input setup; serializable
  matching-filename MonoBehaviours; Bootstrap → Title → proving-ground UI; four-wheel
  rig, touch input, pause/reset and camera bridge; explicit signed-AAB release path
  and failing build gates; cross-platform setup/test/Android runner.
- **Still blocked:** actual Unity/package resolution/compile, generated scenes and
  `.meta` files, physical-device gates. Domain fixes do not close M0/M1/M2 gates.
  Campaign UI/save wiring, scatter/streaming, production assets and M6/M7 remain
  incomplete. Historical summaries below retain their original 14 October counts.
- Evidence, commands and detailed limitations: **[UNITY_HANDOFF.md](UNITY_HANDOFF.md)**
  and `Docs/evidence/unity-prep-2026-10-15/`.

## Batch 2026-10-14-B — headless C# compile + EditMode execution

| Layer | Before | After | Evidence |
|---|---|---|---|
| `Wayfinder.Core` (9 files) | Implemented | **Verified (headless)** — 7 tests | `Docs/evidence/headless-cs/` |
| `Wayfinder.Simulation` pure math (7 of 9 files) | Implemented | **Verified (headless)** — 14 tests | idem |
| `Wayfinder.World` (2 files) | Implemented | **Verified (headless)** compile + profile; behaviour mirrored in Python | idem |
| `Wayfinder.Progression` (6 files) | Implemented | **Verified (headless)** — 14 tests | idem |
| `Wayfinder.Persistence` (2 files) | Implemented | **Verified (headless)** — 8 tests (after fixing KI-013) | idem |
| `Wayfinder.Tests.EditMode` (49 tests) | written, never run | **49 / 49 pass**, order-independent | `EditMode.headless.xml` |
| `VehicleController.cs`, `ChaseCameraBehaviour.cs`, `Platform/**`, `Presentation/**`, `Editor/**`, `Tests/PlayMode/**` (12 files) | Implemented | Implemented — **parse-checked only** (C# 9 syntax, no type check) | console.log |

Defects found and fixed by this batch: 5 compile errors + KI-013 (save checksum always failed — would have been a release blocker),
KI-014 (water stall re-drain), KI-015 (inventory oversize stack), hidden static coupling in `ResearchService` (D-018).
Two incorrect test expectations were corrected against the blueprint (torque 212.5 N·m at 1950 rpm; fuel maximum is attained exactly).

## Summary

| Milestone | Scope | Status | Gate |
|---|---|---|---|
| **M0 Foundation** | Unity project layout, URP/package pins, asmdefs, Bootstrap/Title/PhysicsTestGround/VerticalSlice scene builders, app state flow, input actions, test assemblies, build scripts, docs | **Implemented — domain layer Verified (headless); gate reached on device, blocked on composite binding fix** | A cloud-build APK installs and runs on a Moto G45: greybox scene renders, HUD/controls/pause/minimap/Q01 all function. **2026-10-20 fix applied:** `WayfinderControls.inputactions` `Steer` composite binding added (D-038, KI-045 resolved) — the dev-console `InvalidOperationException` is gone, keyboard steering now works, touch continues to work. After rebuild + re-test, M0 smoke gate closes. Core/World/Progression/Persistence compile + 49/49 EditMode tests pass headlessly; Unity-only files parse-checked. |
| **M1 Vehicle proving ground** | Scout S1 spec, WheelCollider controller, powertrain, steering/assists, camera, surfaces, suspension, fuel/damage/water/mud, winch, reset, PhysicsTestGround rig | **Math Verified (headless); WheelCollider/camera Implemented (unverified)** | Powertrain/fuel/damage/water/mud/recovery math executed (14 tests). Needs Unity physics demonstration on device (KI-009). |
| **M2 Forest vertical slice** | Inventory/wallet/transactions, garage/camp, missions Q01–Q04, mapping/discovery, research tiers 1–6, save/atomic banking, recovery, campaign session + slice manifest, touch UI | **Campaign composition Verified (headless) — 216/216; Unity glue Implemented (syntax-checked only)** | Domain loop, interruption-at-every-step, rescue, camp atomicity, autosave, full Q01–Q04 slice ledger, §10.4 hub travel and §12.2 per-camp storage incl. the schema 1→2 migration executed headlessly (Batches C, J). Gate still needs the playable 30-minute slice + interruption tests **on device** (KI-001/026/027). |
| **M3 World pipeline** | Deterministic hash/PRNG, noise heightfield, 24×24 chunk bake, seam checks, route graph/validator, chunk state machine, scatter placer, streaming planner | **In progress; hash/PRNG/bitset, seam/hash, scatter placer and streaming planner Verified (headless) — 164/164** (Batch G). The `WorldStreamer` MonoBehaviour host, real-terrain scatter and the full-mainland bake are **not yet implemented** (KI-037/038) | Needs the Unity streamer host, socket placement, in-editor bake + full-mainland traversal and route validation on real terrain. |
| **M4 Full campaign systems** | All 20 missions, 30 contracts + 5 templates, 20 research tiers, 4 vehicles, item/recipe catalog, camps/garages, relic ledger, finale Q20 | **Implemented (amended 2026-10-19):** services Verified (headless) + content Verified. Q05–Q20 were unreachable and no contract could be accepted (DEF-003/DEF-007 in `Docs/AI_BUG_REPORT.md`); both are now wired, and the 23 mission sites no catalog defined are authored in `Content/sites.json`. Research tiers 7/8/12/13/18 had no effects (DEF-004) and are now authored. Needs greybox full-campaign playthrough; contract *sockets* are still unplaced (KI-043). |
| **M5 Content & assets** | Final art/audio, five visual regions, vehicle art, UI polish, icons, lore, sound | **Not started** (placeholders tracked in ASSET_MANIFEST.csv) | Hero assets must not be placeholders at this gate. |
| **M6 Optimization & usability** | Device frame-time/memory/thermal, accessibility verification, economy pacing playtests | **Not started** (quality tiers defined; simulator model runs) | Requires measured device profiles. |
| **M7 Release candidate** | Clean builds, save migrations from public versions, airplane-mode suite, store audit | **Not started** (build scripts + checklist ready) | Owner credentials + authorization required for any signing/submission. |

## Requirement IDs addressed in this batch

PROD-01 (Verified: dependency scan), FLOW-01/02/03 (Implemented), DRIVE-01..04 (Implemented),
VEH-01..04 (Implemented; VEH-02 data Verified), HAZ-01/02 (Implemented; formulas Verified),
REC-01 (Implemented; rules Verified), WORLD-01/02 (Implemented constants/graph),
GEN-01/02/04 (Implemented; hash/seam Verified), GEN-03 (In progress — scatter placer missing, KI-017), MAP-01..03 (Implemented; bitset/thresholds tested),
QUEST-01..03 (Implemented; data Verified), ITEM-01/02 (Implemented; data/arbitrage Verified),
UPG-01 (Implemented; costs/no-double-bonus Verified), ECON-01 (Verified: sim + scans),
CAMP-01/02 (Implemented; atomicity/idempotency tests written), UI-01 (Implemented models),
ENG-01 (Implemented; exact pin Blocked KI-002), ARCH-01..03 (Implemented),
SAVE-01 (Implemented; protocol tests written + round-trip mirrored), PERF-01 (config Implemented;
device Blocked), MOBILE-01 (Implemented; device Blocked), PRIV-01 (Verified: scan),
QA-01 (In progress: 16/20 mandatory cases have executed evidence — 15 via headless C# and/or Python; cases 12, 14, 15, 20 need Unity runtime/device),
BUILD-01 (Blocked KI-006), LEGAL-01 (In progress: manifest clean, placeholders tracked),
FINISH-01 (Implemented definitions; credits flow coded).

## Evidence index

| Evidence | Command | Result |
|---|---|---|
| Content counts/IDs/gates/recipes/PROD-01 | `python3 Tools/Validation/validate_content.py` | PASSED (0 errors) |
| Formulas & invariants (35 checks) | `python3 Tools/Validation/formula_checks.py` | PASSED |
| Economy pacing/deadlock/arbitrage | `python3 Tools/Balance/economy_sim.py` | PASSED (no deadlocks) |
| C# compile (Roslyn 3.9, C# 9, `-warn:4`) of Core/Simulation(pure)/World/Progression/Persistence/Campaign/Tests.EditMode | `python3 Tools/Build/headless_cs.py compile` | OK — 47 files, 0 errors, 0 warnings; 4 Unity files excluded (Batch C) |
| C# EditMode NUnit suites (headless, NUnitLite 3.13.3) | `python3 Tools/Build/headless_cs.py test` | **109 / 109 passed** (`Docs/evidence/campaign-session-2026-10-15/EditMode.headless.xml`; earlier 49/55/59 snapshots in older folders) |
| .NET Standard 2.1 API-profile check | `python3 Tools/Build/headless_cs.py profile` | OK — 6 runtime assemblies |
| C# 9 parse check of 24 Unity-dependent files | `python3 Tools/Build/headless_cs.py syntax` | OK — 0 syntax errors (not type-checked) |
| Mutation check of Batch C fixes/safeguards | `python3 Docs/evidence/campaign-session-2026-10-15/mutation_check.py` | 8 / 8 mutations caught |
| Build diagnostics + runner contract (mocked; no Unity) | `python3 -m unittest discover -s Tools/Build -p 'test_*.py'` | **86 / 86** (`Docs/evidence/cloud-build-2026-10-16/diagnostics-tests.log`) |
| Mutation check of the Batch H cloud-build safeguards | `python3 Docs/evidence/cloud-build-2026-10-16/mutation_check.py` | **17 / 17** mutations caught |
| C# NUnit suites **in Unity** | Unity Test Runner / `Tools/Build/build.sh test-editmode` | **Not run** (KI-001) |
| Android/iOS smoke builds | `Tools/Build/build.sh android-dev` / `ios-dev` | **Not run** (KI-006) |

## QA §20.2 mandatory case coverage

| # | Case | Coverage |
|---|---|---|
| 1 | Landmark reward granted once | C# test **passed (headless)** + ledger mirror |
| 2 | Already-collected cache yields nothing | C# transaction replay + campaign reload/preview tests **passed (headless)** (authored contents, KI-020) |
| 3 | Insufficient cargo blocks pickup without consuming | C# inventory + campaign full-cargo + field-prompt tests **passed (headless)** (KI-015/019/020 fixed) |
| 4 | Banking interruption → old or new state, never mixed | C# save protocol test + **campaign banking interrupted after each of 6 persistence steps** + failed-write rollback **passed (headless)** |
| 5 | Backup after corruption preserves latest valid | C# backup rotation test **passed (headless)** |
| 6 | Zero-resource rescue/playability | C# rules + campaign rescue/zero-supply recovery **passed (headless)** + Python deadlock scan |
| 7 | Tier costs & prerequisites canonical | C# **passed (headless)** + Python (both PASSED) |
| 8 | Tire sets never double-dip research bonus | C# resolver test **passed (headless)** |
| 9 | Capacity-module removal blocked over capacity | C# test **passed (headless)** |
| 10 | Camp establishment atomic | C# transaction + campaign test (atomic with its save) **passed (headless)** (KI-021 fixed) |
| 11 | Fuel/condition bounds; frame-rate-independent integration | C# tests **passed (headless)** + Python bounds |
| 12 | Chunk boundary handle leaks | Streaming state machine coded; PlayMode test pending (Unity) |
| 13 | 100 landmark / 200 cache unique & reachable | IDs unique PASSED; reachability at M3 bake |
| 14 | Wetland routes valid in both water states | Water model states coded; route validation at M3 |
| 15 | Background/resume never latches throttle | C# + PlayMode test written |
| 16 | No reward farming by closing on reward screen | Transaction idempotency tests **passed (headless)** |
| 17 | Crafted-item resale never nets currency | C# **passed (headless)** + Python (both PASSED) |
| 18 | Mapping threshold never duplicated | C# restore test **passed (headless)** |
| 19 | Migration preserves discoveries/modules | C# test **passed (headless)** |
| 20 | 150% scale / 30% text expansion layout | Not covered — needs UI layout pass (M2/M6 device check) |

## Next dependency-ordered batch

0. **APK produces and runs on device (2026-10-20).** First cloud-build APK installs and plays on a Moto G45. `WayfinderControls.inputactions` composite binding fix applied (KI-045 resolved) — the dev-console `InvalidOperationException` is gone, keyboard steering now works, touch still works.

1. **Owner, ~10 minutes — verify the fix:** dispatch **Actions → Android APK (free cloud build) → Run workflow** on the current branch. The `WayfinderControls.inputactions` change is data-only (no C#, no asmdef, no package); the build should succeed and produce a new APK. Install on the Moto G45 and confirm: (a) no `InvalidOperationException` in the Development Console, (b) WASD/arrow steering works, (c) touch still works, (d) Q01 can be completed end-to-end. If green, the M2 30-minute playtest can begin. **Read the *Explain the Unity result* job** (D-035) for any file/line/col annotations. Commit `Packages/packages-lock.json` from the `Unity-logs` artifact (KI-002).
   *Local alternative:* install Unity 6.3 LTS + Android module, open the project, `Tools → Wayfinder → Setup Project`, commit generated scenes/meta (KI-004/005).
2. Fix any remaining UnityEngine API drift in the 24 parse-checked files — first the new campaign glue (KI-026); run EditMode tests **in Unity** (expect 216/216) and the PlayMode tests; play Title → New → VerticalSlice and attach logs/screens to `Docs/evidence/`.
3. M2 follow-ups that are dependency-ready without Unity: ~~camp↔garage hub travel + per-camp storage with a schema bump/migration (KI-028)~~ **done 2026-10-21 (Batch J, D-039/D-040)**; ~~expose repair-kit/tire-patch use and selling in the session~~ **done (D-029)**. ~~§10.2 module slot equipping~~ **done 2026-10-21 (Batch K, D-041)**; ~~§10.4 hub-to-hub community logistics~~ **done 2026-10-21 (Batch L, D-042)** — KI-028 fully closed. ~~§10.4's automated arbitrage test~~ **done 2026-10-21 (Batch M, D-043)**. Remaining: the `VehicleController.ApplyEffectiveStats` seam so researched per-wheel grip/suspension geometry reaches physics (KI-025), and KI-046 (load the item/recipe tables from content).
4. M3 batch: `ScatterPlacer` (§7.6) + pure `WorldStreamer` planner with handle-leak tests (KI-017, QA case 12); slice terrain bake so the 1,024 m area has real relief (KI-027).
5. Device: Moto G45 30-minute slice playtest (interruption/kill tests, 30 FPS budget) to close the M2 gate.
6. Keep `python3 Tools/Build/headless_cs.py all` green on every batch.

## 2026-12-26 — Visual-fidelity LEVEL ladder (D-050, KI-050…KI-055)

The owner's three.js "10 Prompts for a Realistic Game" sheet is adapted to
Unity/URP as a cumulative, seeded, tier-capped LEVEL 0–9 system
(`Docs/VISUAL_FIDELITY_LEVELS.md`). Gameplay scenes request **LEVEL 9**
by default, capped at LEVEL 3/7/9 by BatteryLow/Balanced/High quality
tiers. LEVEL 0 remains the visual baseline for paired captures and explicit
low-cost overrides; the upgrades do not change gameplay or controls.

| Piece | Status |
|---|---|
| LEVEL/profile contract, tier caps, sheet numbers (emissives 2/10/6, AO radii, wet ladder, volumetric steps, motion samples, ACES grade) | **Verified (headless)** — `VisualFidelityTests`, 26 tests |
| Procedural avenue plan: thousands of copies, ≤33 draw groups, road/camera clearance, LOD layers, lamps-in-line / pipes / signs-above-doors, half-lit windows (§prompt 2) | **Verified (headless)**; evidence: 1,971 instances / 25 batches (800 m avenue) |
| PBR set generator + 13-material catalog + `visual_materials.json` parity (§prompt 3) | **Verified (headless)**; brick sheet in `Docs/evidence/visual-fidelity-2026-12-26/` |
| Capture-pair contract + Python comparator with half-second metric (§prompts 1/10) | **Verified (headless)** — C# tests + 8 Python unit tests |
| Unity driver / instanced view / cones+shader / capture rendering / generated per-biome PBR materials / gameplay scene wiring | **Implemented, type-checked only** — no editor run this batch (KI-050) |
| GTAO pass, planar RT pass, volumetric ray march, custom motion-blur reprojection, split-tone pass | **Blocked/documented** — KI-051…KI-055 with mobile approximations in place |

Full-suite evidence for this batch is recorded in the batch report (headless
`all`, Unity-API type check, content/economy/formula validators, Python
tool tests). Visual upgrades are now present in gameplay scenes, but the
M2/M5 gates remain subject to real-editor/device validation: no LEVEL frame
rate or screenshot claim exists until KI-050 produces the first capture pair.

## 2026-12-27 — Phase B2: prompts 5–10 wired (KI-051…KI-058)

Prompts 5–10 of the visual-upgrade sheet are implemented on top of the merged
Phase A (PR #42) and Phase B1 (PR #44) work, with every rule that can be
expressed as numbers living in engine-free, unit-tested types and the Unity half
kept to thin adapters.

| Piece | Status |
|---|---|
| Prompt 5 / LEVEL 4: tiered AO (12 samples + 1 m/15 cm radii on High, 8 + one radius on Balanced, none on BatteryLow), sky-light-only (`DirectLightingStrength = 0`), URP SSAO feature attached from `ProjectSetup`, contact shadow under the hero rig and the three parked fleet chassis, AO-only B&W capture command | **Implemented + rules verified headless**; feature attach and look **Unity-unverified** (KI-055/KI-057) |
| Prompt 6 / LEVEL 5: `_WayfinderWetness`/`_WayfinderPuddleRoughness`/`_WayfinderDampRoughness`/`_WayfinderWetDarken` globals, stock URP Lit ground re-tune with full restore below LEVEL 5, probe follows the vehicle and only re-renders past 12 m/20 m | **Implemented + rules verified headless**; wet look unverified, mirrored planar pass still KI-052 |
| Prompt 7 / LEVEL 6: pooled 30/8/0 nearest lights over the avenue lamp heads (`DynamicLightPool` + `DynamicLightRig`), HDR head/tail lamps and two forward spots on every rig (`VehicleLightRig`), ≤3-colour palette | **Implemented + pool/palette verified headless**; bloom look unverified |
| Prompt 8 / LEVEL 7: soft cones unchanged (pre-allocated buffer, KI-052 pattern from PR #45) — the 24–32-step ray march remains KI-053 | **Unchanged this batch** |
| Prompt 9 / LEVEL 8: biome-matched rain/dust/snow through `WeatherRules`, `WeatherStreaks.shader` wrapping each streak in the vertex shader (instance matrices written once per mode/count), lamp brightening, pooled wheel spray (`WheelSprayView`, 48/24 motes per wheel) | **Implemented + rules verified headless**; shader compiles/look unverified; motion-blur reprojection still KI-051 |
| Prompt 10 / LEVEL 9: split-toning through URP's native `ShadowsMidtonesHighlights` (`SplitToneGrade`), plus `FidelityBenchmark`/`VisualFidelityBenchmark` + menu items producing a JSON/CSV per-LEVEL frame table (120 frames, 20 warm-up discarded, average/1%/0.1% low, p95, max) | **Implemented + statistics verified headless**; no FPS number exists until an editor/device run |
| KI-058: benchmark 1% low was read from the fast end of the sorted samples (a 100 ms stall reported as 100 fps) | **Found by the new test and fixed** — tail now counted back from the slowest frame |

Gates for this batch: `headless_cs.py all` (0 errors, 366 tests),
`unity_type_check.py` (12 assemblies, 0 errors/0 warnings), `run_all_checks.py`
(7 gates). No frame rate or screenshot claim is made: KI-050 still gates those
on the first real editor session, and KI-057 lists exactly what that session
must confirm.

## 2026-12-29 — cloud-build fix: split-tone band limits (KI-059)

The first real Unity build after Phase B2 (`52529420845`, job `162518728387`)
aborted with four `CS1503`s in `VisualFidelityDriver.cs`: the hand-written URP
stubs had declared `ShadowsMidtonesHighlights`'s four band limits as
`ClampedFloatParameter`, while URP 17 declares them as `MinFloatParameter`.
Gate 6 type-checks against those stubs, so the mismatch was invisible headlessly
— the cloud build is the only oracle for stub shape.

Fix: stub corrected to `MinFloatParameter`, driver writes through
`SetMin(MinFloatParameter)` with its own 0–1 clamp. Nothing else in the build
failed: the other eight assemblies compiled, and there was no shader error and
no `CreateImpl` exception, so the LEVEL 4–9 rendering questions of KI-057 are
still open rather than answered.

## 2026-12-29 (2) — first green Unity build, and the shader-stripping fix (KI-060)

Run `52532730155` on the fix branch compiled **all 12 assemblies**, ran `ProjectSetup.Setup`
cleanly (`completedUtc 13:49:25Z`, which exercises the new SSAO attach) and produced
`Wayfinder-dev.apk` at 55,882,493 bytes. Auditing what that build actually proves
turned up KI-060: the LEVEL 7 and LEVEL 8 shaders are resolved by `Shader.Find` and
had no material, scene or `Resources` reference, so a player build would strip them
and both levels would silently run their fallbacks on the phone while looking correct
in the editor. `ProjectSetup` now pins those shaders into
`GraphicsSettings.m_AlwaysIncludedShaders`.

What the green build still does not prove: that URP applies the reflection-written SSAO
settings, how any LEVEL looks, and every frame rate (KI-050/KI-057).

## 2026-12-29 (3) — Phase C: real map pathing, one pause owner, camp proximity

Three engine-free gaps closed, no rendering touched.

**ISS-026 / KI-030 — the map stops lying about routes.** The dashed straight line was
the map's only route, even though `MainlandRouteGraph` already existed and the world
streamer was already loading it. `RoutePlanner` (Campaign, no engine types) now plans
over that network: nearest node within 400 m of each end, Dijkstra across the passable
edges (capability band, tide depth against the 0.55 m wading ceiling, required
infrastructure flags — the same filter `ShortestDistanceMeters` uses, extracted as
`MainlandRouteGraph.Passable`), then the **authored edge geometry** rather than
node-to-node chords, so a road that wanders is drawn wandering and its length is the
length the vehicle drives. `MapScreenModel` draws that polyline solid and the return
estimate uses the planned distance; when there is no graph, no legal path, or a road
longer than 2.2 × the 1.3 × straight-line allowance, it keeps the dashed estimate and
says which case it is in the legend. `VerticalSliceDriver` attaches
`WorldStreamer.Routes` to the session at start-up; the slice scene has no streamer, so
it still shows the dashed estimate, which is now honest rather than universal.

**ISS-027 / KI-031 — one owner for the simulation pause.** `ScreenFlowController`
gained the `AppState` mapping and `HeldPauseCount`, and the map overlay now pauses
through `PushModal(..., pauseSimulation: true)` holding a real `PauseTokenRegistry`
token instead of the driver writing `Time.timeScale = 0` itself. `ApplyFlowPause` is
the single writer of the time scale for overlays and derives it from that token, so a
modal that forgets to unpause can no longer freeze the game.

**ISS-028 / KI-028 — a camp deposit is a physical action.** `CampProximityRules`
(engine-free) defines the radius — the camp socket's own content radius + 2 m, or 12 m
when the camp is unauthored — and `CampaignSession.DepositAtCamp` now refuses anything
further away with `FailureReason.TooFarAway` and a plain-language detail. The field
prompt's own context is accepted, because that prompt only appears inside the radius.
The deposit is still the same critical save-and-rollback transaction.

Tests: 372/372 (`MapPathingAndPauseTests`, 6 new: road route, four off-road fallback
cases, session surface, map model, flow pause, camp proximity; the storage tests now
stand at the camp they deposit into, as a player must). `unity_type_check.py` 12/12
assemblies clean.

**Still unverified:** every byte of map drawing and the pause behaviour in a real
Unity session (KI-031), no driven-road tracking (a road you have not driven looks the
same as one you have), and the route planner has no idea about cliffs or water bodies
beyond what `routes.json` authors.

## 2026-12-29 (4) — §13.4 route knowledge: a road is only "known" once driven

The route planner merged in (3) could draw the authored network but could not tell a
road the player had driven from one they had never seen, which is exactly the
distinction §13.4 asks for. `RouteKnowledge` closes it:

- **Learning:** `UpdateVehicle` samples the vehicle pose into `RouteKnowledge.Observe`,
  which asks `MainlandRouteGraph.EdgesWithin(x, z, 14 m)` (point-to-segment distance over
  the authored waypoints) for the edges under the wheels. Sampling is stride-limited to
  every 10 m of travel, so this is one pass over the network per 10 m, not per frame.
- **Persistence:** the learned ids are saved as the additive `drivenRouteEdgeIds` list.
  An older save loads with no known roads, which is the correct answer; a re-baked
  network is handled by `PruneTo`, which drops ids that no longer exist instead of
  leaving the set permanently stale.
- **Drawing:** `RouteEstimate.RoadKnown` (all edges of the plan known) reaches
  `MapScreenModel.RouteIsKnown`, and the overlay draws three distinct styles — driven
  road solid, undriven road faint-dotted along the same alignment, no road dashed —
  with the legend saying which one the player is looking at.

Tests: 373/373 (two new: learning/persistence/pruning, and the map model switching from
"not yet driven (faint)" to "driven before (solid)" after driving the edge). All 7 gates
green in 140.5 s; 12/12 assemblies type-clean. PR #48 (the planner, pause and camp
proximity) merged to `main` as `6181084` after its Android build produced a 12-assembly
APK successfully.

**Still unverified:** the three drawing styles in Unity (KI-031), and whether a 10 m
stride feels right to a player on a road they clip the edge of.

## 2026-12-29 (5) — the route network actually ships (KI-030)

Adding route knowledge exposed a hole behind the whole feature: `routes.json` was in
`Assets/Wayfinder/Content` but **not** in `CampaignContent.RequiredFiles`, so
`ProjectSetup.CopyCampaignContent` never copied it into `Resources/Content` and no
player build ever had a network. Only the editor-built `WorldShell` scene, which reads
the file directly, had roads.

- `CampaignContent.OptionalFiles = { "routes.json" }` — the runtime can use it, a
  minimal test content directory need not have it.
- `CampaignContent.RoutesJson` keeps the raw text (the engine-free content layer does
  not take a dependency on `MainlandRouteGraph`); `CampaignSession.EnsureRoutes()`
  parses it lazily and swallows a malformed network rather than throwing into the map.
- `ProjectSetup.CopyCampaignContent` copies optional files, `CampaignHost.LoadContent`
  loads them when the TextAsset exists.

Running the real 22-node/26-edge network also produced two routing rules the synthetic
tests could not: access legs may not exceed **half** the route (`MaxAccessShare` — if
most of the journey is off-road, the road is not serving the trip) and trips under
**600 m** are never pinned to the network (`MinRoadTripMeters`). Both came from a
pre-existing map test that suddenly started reporting "0.4 km by road" for a 200 m hop.

Tests: 374/374 (one new: canonical content ships the network, the session parses it
lazily, and distant node pairs actually route over it). **Still unverified:** what those
roads look like on a phone (KI-031), and whether the shipped `Resources` copy is present
in the APK — the log that would show it is still not downloadable here (KI-060b).

## 2026-12-29 (6) — post-hotfix batch: instancing, shader coverage, ground fog

Five defects found by auditing what the green cloud build (`52532730155`) and the LEVEL ladder
actually do, fixed without touching gameplay, physics, controls, camera or save formats.

**KI-061 — `WheelSprayView` threw every frame.** The mud and snow materials were built without
`enableInstancing` and then batched with `Graphics.DrawMeshInstanced`. The materials now enable
instancing where they are created and `Draw()` goes through `InstancingReady(...)`, the same guard
`WeatherStreaksView` already had, so a material that loses instancing skips the batch and says so.

**KI-060 extension — three more strippable shaders.** `Skybox/Procedural`, `URP Unlit` (contact
shadow, lamp lenses, wheel spray) and `Sprites/Default` were resolved only by name and never
pinned, so a player build would strip them and the device would lose skybox lighting, contact
shadows, light lenses and spray while the editor looked perfect. The pin list is now
`Wayfinder.Core.RuntimeShaderCatalog` (single source of truth, `Standard` marked optional), and a
source-scanning test fails if any non-editor `Shader.Find("…")` literal is not in it.

**KI-062 — instanced normals.** Dropped `#pragma instancing_options assumeuniformscaling` from
`WayfinderInstancedLit`: the scatter batches are explicitly non-uniformly scaled.

**KI-063 — height fog and rain ripples never reached the ground.** New `Wayfinder/GroundLit`
shader — the same small forward-lit model without instancing, plus the shared
`WayfinderHeightFog.hlsl`, a procedural ripple gradient scaled by `_WayfinderRippleStrength`
(zero below LEVEL 8) and wetness darkening/smoothness from the driver's globals (zero below
LEVEL 5). `PbrGroundShaderRules` (engine-free) decides which PBR catalog ids are ground;
`PbrMaterialBuilder` gives those materials the shader only when `Shader.Find` resolves it, and
`WetGroundMaterials` stops double-darkening them. Stock URP Lit stays the fallback everywhere.

**README sync.** The README still claimed 188 tests, "no APK exists yet" and a 19 Oct build
status. It now states the measured facts: 380/380 C# tests, 12 assemblies type-checked, 7/7 gates,
and a green cloud build producing `Wayfinder-dev.apk` (55,882,493 bytes, run `52532730155`) — with
the honest limits kept: nobody has installed or played that APK here, and no LEVEL, frame rate or
device reading is claimed.

Tests: 380/380 (6 new shader/instancing coverage tests). **Unverified until the next cloud build:**
that `WayfinderGroundLit.shader` compiles in URP 17.3 (it is the only genuinely new shader), that
the pinned list is what ships in the APK (KI-060b), and every visual result (KI-057).

## 2026-12-27 — Phase D: sound, language and accessibility that degrade honestly

The prompt file's Phase D asked for audio, localization and accessibility. All three are now in the
slice — and each ends at a boundary this repo can actually verify, which the docs say out loud instead
of implying more.

**Audio (ISS-030, KI-065).** There is no audio file in the repository. `Wayfinder.Core.AudioTelemetryRules`
holds every number as pure math (engine pitch from rpm, tyre tone from the surface class, impact volume
from suspension travel, winch click rate, bus gains, dB conversion, bed choice per biome) and
`Presentation/Audio/ProceduralAudio` synthesises the clips from those numbers: an engine hum with a firing
pulse and two harmonics, seeded filtered noise for tyres/wind/rain/biome beds, a click for the winch and
impacts, a two-note UI tone. `VehicleAudioView` drives the vehicle voices from the real controller
telemetry (new read-only accessors `CurrentSurface`, `LastThrottle`, `SuspensionCompression01`,
`WinchTension01` — no behaviour change), `AmbientAudioView` crossfades the biome and rain beds from
`VisualFidelityDriver.CurrentRainIntensity`, and `VerticalSliceDriver` rebuilds the mix whenever a setting
changes. Three buses plus a master: `SettingsFile` gained `masterVolume`, `ambientVolume` and `uiVolume`
additively (an older settings file reads the 1.0/0.8/0.9 defaults). The settings screen now has a row for
each bus. Every clip is a placeholder and documented as one in `Docs/ASSET_MANIFEST.csv`; nobody has
heard any of it (KI-065).

**Localization (ISS-032, KI-066).** `Assets/Wayfinder/Content/loc_en.json` is a flat key → string table
loaded as optional campaign content (`CampaignContent.LocalizationJson` → `Loc.Load`), so a build without
it behaves exactly as before. `Loc.Get(key, englishFallback)` / `Loc.Format(...)` now carry the map
(header, route line, route styles, "no route", marker sheet errors), the HUD (return estimate, pause,
resume, map, title, interact), the title screen (slots, new/continue) and the whole settings screen.
Formatting is invariant-culture and the ` · ` separators stay outside the translated fragments. Only
English ships, so there is no language picker yet (KI-066).

**Accessibility (ISS-033, KI-064).** `AccessibilityRules` (engine-free) holds the 48 dp floor, the
UI-scale clamp, WCAG 2.1 relative luminance/contrast and the high-contrast boost; `AccessibleControl`
applies them: every interactive control gets a localized label and hint on an `AccessibleLabel`
component, its GameObject is named for UI inspection, and an invisible raycast child grows to 48 dp when
the visible button is smaller. `AccessibleControls.All` is the single list of labelled controls and the
tests fail if a key is missing from the table. The settings screen exposes interact mode (hold vs tap),
UI scale, left-handed layout, quality tier, reduced camera motion and high contrast — all persisted in
`SettingsFile`. **What is not real:** TalkBack and VoiceOver still say nothing. Unity has no native
accessibility bridge, and faking it in C# is impossible; the labels are data waiting for a plugin (KI-064).

Tests: 397/397 (+17), 12 assemblies type-checked, `validate_content.py` gained a localization gate (flat
table, unique keys, namespaced, consecutive `{n}` placeholders, every `Loc.*` key in code and every
`AccessibleControls` key present, unused keys warned). **Unverified:** that any of it sounds good, that a
screen reader reads it, and every device-side behaviour (KI-057, KI-064, KI-065).

**Owner/device checklist.** `Docs/DEVICE_CHECKLIST.md` now carries the part only a phone can
answer: install and first-launch log expectations, LEVEL 0 pixel parity, the ladder one notch at a
time with the specific failure to look for at each, audio bus behaviour (including "master 0 must
silence one-shots"), the accessibility pass with the honest note that a screen reader stays silent
(KI-064), localization fallback, lifecycle/pause regressions, offline/thermal observation, and a
reporting template that refuses to convert impressions into frame rates.

## 2026-12-29 (7) — post-PR #52 audit: the audio clip leak, and the record of what has actually been built

The post-#52 audit found one real defect in Phase D's audio and one stale document.

**KI-067 / REM-001 — runtime `AudioClip`s leaked on every scene unload.** `ProceduralAudio` builds its
clips with `AudioClip.Create`, which creates a native object that Unity does **not** free when a scene
unloads. `AmbientAudioView.ReplaceClip` destroyed only the bed it replaced; neither audio view had an
`OnDestroy`, so each `Title → VerticalSlice → WorldShell` round trip dropped the engine, tyre, impact,
winch, biome-bed and rain clips. The leak is invisible here by construction: the editor process outlives
the scene, the headless suite never creates an `AudioSource`, and one launch-to-exit session looks fine.
`ProceduralAudio.ReleaseSource(AudioSource)` now stops the source, detaches the clip and destroys it;
both views release every source in `OnDestroy` and null the fields. Regression covers both halves —
`AudioClipLifetimeTests` (headless, reads the view sources; a mutation check confirmed it fails when one
`ReleaseSource` line is removed) and `AudioClipLifetimePlayModeTests` (real teardown, editor-run only).

**REM-002 — stale text.** KI-060's "Resolved" paragraph still described a three-shader pin while the
catalog pins nine; it now names `RuntimeShaderCatalog.Pinned` and explains why `Standard` stays optional.
KI-064…KI-066 were dated 2026-12-27 (the authoring date) rather than the 2026-12-29 run date and are now
aligned.

**Cloud-build record, corrected.** The audit's REM-003 says everything merged in PR #48–#52 has not been
compiled by real Unity. That is no longer true for #51 and #52: both PRs ran the Android APK workflow on
the branch, and both were green before merge — run `52564796976` (13 m 53 s) and run `52567776964`
(14 m 08 s), each compiling all 12 assemblies with Unity 6000.3.26f1, running `ProjectSetup.Setup` and
producing `Wayfinder-dev.apk`. What those runs still do **not** prove is unchanged: nobody has installed
the APK, so LEVEL parity, frame times, thermal behaviour, how the placeholder audio sounds and whether a
screen reader speaks the labels all remain open (`Docs/DEVICE_CHECKLIST.md`, REM-003/005/006/011).

Tests: 400/400 (+3: two clip-lifetime rules and the `ReleaseSource` contract).
## 2026-12-29 (8) — REM-010 part 1: the language pipeline, proven by a second table

The audit's REM-010 asked for "multi-language string tables & subtitles UI". The pipeline is now real and
tested; the translation and the subtitles are not, and the docs say which is which.

**Discovery instead of a list.** `loc_*.json` is the contract. `CampaignContent.FromDirectory` globs it,
`ProjectSetup` copies every match into `Resources/Content`, `CampaignHost` enumerates the Resources folder
with `Resources.LoadAll<TextAsset>` and keeps anything `Loc.IsTableFileName` accepts, and
`CampaignContent.FromJson` registers every table it is given (English first). Adding a language is a file
drop: no code change, no list to forget.

**Selection and fallback.** `SettingsFile.language` selects the active table when a session starts *and*
when `CampaignHost` loads content (so the title screen is not English while the rest is translated). A code
this build does not ship resolves to English and is normalised in the settings file, so a settings file
carried over from another build cannot leave the screen and the file disagreeing. `Loc.DisplayName` reads
each language's own name from `language.name` in that table, which is what the new settings row shows.
The row is disabled when only one table ships — a control that cannot change anything is not a feature.

**A second table, so the path is exercised rather than described.** `loc_es.json` (68 keys, same key set
and same `{n}` placeholders as English). It is **machine-authored and unreviewed** — plausible Spanish,
not vetted Spanish — and `Docs/ASSET_MANIFEST.csv` says exactly that. Two English leaks are documented
rather than hidden: quality-tier names (`Low`/`Balanced`/`High`) and the tide state are domain values
interpolated into translated sentences.

**HUD strings that were still literals.** `HOLD/TAP INTERACT` and the pause button are now keys
(`hud.interact.hold`/`hud.interact.tap`/`hud.pause`) and are re-labelled by `ApplySettingsToUi`, so a
language change reaches the controls the HUD built once instead of only the panel being rebuilt.

**Validation got stricter, not looser.** `validate_content.py` now checks every `loc_*.json`: duplicate
keys, empty values, namespacing, consecutive placeholders, **the same key set as English**, **the same
`{n}` placeholders per key**, a `language.name`, and that every `Loc.*` key in code and every
`AccessibleControls` key exists in English (unused keys warn). `LocalizationAndAccessibilityTests` adds
five more: shipped-table parity, no raw braces after formatting in any language, the switching/fallback
contract, content discovery, and a session that persists the choice, reloads into it, and normalises an
unknown code.

Tests: 405/405 (+5). **Unverified:** that the Spanish reads well to a Spanish speaker (KI-066), that
any of it fits on a phone screen — longer Spanish labels in fixed-width buttons are exactly the kind of
thing only a device shows — and everything already open in KI-057/KI-064/KI-065.

## 2026-12-27 (9) — Phase E1: the world stops being thirty shapes

Phase E1 asked for one thing: real 3D models instead of a thin procedural stand-in set. The set went from
**30 to 60** deterministic `.obj` assets — the original 30 rebuilt with detail geometry, plus **30 new biome
set pieces** (8 City, 6 Forest, 6 Canyon, 5 Wetlands, 5 Highlands) — and, just as importantly, every one of
them is now actually placed by the world rather than merely existing on disk.

**Geometry.** `Tools/Art/generate_streaming_assets.py` gained five reusable `MeshBuilder` primitives
(`add_beam`, `add_arch_band`, `add_railing`, `add_stairs`, `add_dish`) plus a shared wheel builder with
spokes and tread lugs, and every original builder got a detail pass: fender flares, roof racks and
roof-mounted spares on the four vehicle chassis, corrugated garage skins, guy wires and ladders on the relay
and watchtower, plank decking and cross-bracing on the bridge spans, windows, sills and chimneys on the
buildings, plate rings and domes on the industrial props, and layered canopy slabs on the conifers and larches.
The new biome models are whole set pieces: a ruined mid-rise, gas-station canopy, rusted sedan wreck, highway
gantry, bus shelter, jersey barrier, water tower and collapsed billboard for the City; birch, deadwood snag,
ranger cabin, fallen-log bridge, timber dock and mossy boulder cluster for the Forest; sandstone arch, mesa
spire, mine portal, wooden trestle, drill rig and route signpost for the Canyon; stilt shack, raised
boardwalk, beached boat, sluice gate and reed cluster for the Wetlands; alpine shelter, weather-radar dome,
avalanche shed, ski-lift pylon and snow pine for the Highlands.

Budgets are the prompt's: hero vehicles and buildings are 250–900 triangles, props and trees 120–450, and
every model is far under its `maxTrianglesLod0` bracket as well (the largest is 480 of 4,000). Output is still
byte-stable pure ASCII, 1 unit = 1 m, +Z forward / +Y up, valid 1-based indices, no degenerate triangles.

**The datum is now enforced by construction, not by luck.** Members built around a centre line poke half a
thickness below the plane they start on, so five assets drifted 1–3 cm under Y = 0 after the detail pass while
the Python verifier's tolerance still passed them. `MeshBuilder.snap_ground_datum()` slides a ground-datum mesh
so its lowest vertex is exactly Y = 0 and **refuses** to do so for more than 10 cm (that would mean a builder
placed geometry badly). The C# runtime verifier's 1 mm `ground_datum_y0` / `axle_center` tolerance is the one
that decides, and all 60 assets now satisfy it.

**Placed, not stored.** `StreamingAssetBindings` names all 30 new ids; `WorldScatterSurface.DefaultBiomeRules`
grew from 2 species per biome to 4–6 (forest birch, deadwood, moss + cabin; canyon mesa, arch, signpost;
city shelter, wreck, gantry; wetlands boat, stilt; highlands snow pine, lift, radar), and each biome's
structures are reachable through a fixed set-piece rotation that `LandmarkAssetFor` / `WorldSiteAssetFor`
also honour for authored names (`…midrise`, `…water_tower`, `…canopy`, `…cabin`, `…arch`, `…mine`, `…trestle`,
`…stilt`, `…radar`, `…avalanche`, …). The existing live test that asserts *every* required asset is bound by
gameplay code now runs at 60/60, so an asset cannot be added to the catalog without a real spawner.

**Additive only.** No physics, controls, save-schema, economy, mission or LEVEL 0 change; the catalog is
still `required: true` / `format: obj` / `license: Project-owned generated`, and `Docs/ASSET_MANIFEST.csv`
now regenerates its 60 mesh-provenance rows (8 columns, sha256 + triangle count + pivot) from the generator so
the manifest cannot drift from the bytes.

Tests: 407/407 (+2: biome species/structure distinctness and set-piece datum/budget checks), `validate_content.py`
0 errors / 0 warnings, `12/12` Unity assemblies type-checked. **Unverified:** nobody has looked at these meshes
in a running build. Silhouette quality, how the new scatter densities feel to drive through, and whether the
extra ~30 instances per chunk cost frame time are all bench questions — they need the APK installed on the
Moto G45 (`Docs/DEVICE_CHECKLIST.md`, REM-003/REM-005). The triangle counts above are model facts, not
frame-rate claims.

## 2026-12-30 (10) — Phase E2 part 1: the mainland gets relief, and the two terrains become one

Phase E2 asked for more dramatic hills, passes, biome places and world rebuilding. Part 1 delivers the
terrain half — and on the way it found and fixed a defect that invalidated the authored terrain numbers.

**The finding (KI-068).** The authoring mirror `Tools/Validation/formula_checks.py` and the runtime
generator `NoiseField.BaseHeight` disagreed: Python reseeded fBm octaves and hashed lattice corners
differently from C#. Every authored height in `Content/` — all 403 route waypoints, every landmark, cache,
relic and site — was therefore computed on a surface the game never builds. Measured: the home garage was
authored at 132.88 m against a runtime surface of 106.86 m, the worst waypoint was 88 m off, and the
authored mask had 7,518 countable cells against the runtime mask's 7,362. The mirror now reproduces
`StableHash.CandidateSeed`/`StableRandom.Hash01` exactly (**0.41 mm** worst drift over the pinned samples),
both models pin the same six heights so they can never silently diverge again, and
`author_world_layout.py` was re-run so the whole content set is authored on the real terrain. Corrected
numbers, all measured on the fixed model: **403 waypoints**, max route grade **15.44° < 16°**, countable
mask **7,362 / 9,216**, vehicle-only coverage **68.04 %** (71.71 % with vistas), `>= 40 m` garage clearance
intact (`relay.wetlands <-> garage.wetlands 42.5 m`).

**Biome relief.** `NoiseField` now adds deterministic, biome-weighted relief inside the existing −20..520 m
band: rolling wooded hills with carved creek hollows (Mosswood Forest), flat-topped mesas with stepped
terraces over a deeper cut (Redscar Canyon), terraced urban plateaus with a sunken highway corridor
(Meridian Ruins), braided channels/levees/marsh islands (Tideglass Wetlands), and an alpine ridge system
crowned by a sharp Frontier Observatory summit (Frostline Highlands). Weights are the same Gaussians the
macro height uses, normalised, so relief crosses biome borders smoothly. Measured relief spreads: highlands
**~50+ m**, canyon **~35 m**, forest **~20 m**, wetlands **< 18 m** — the flat water country stays flat.

**Graded, not painted over.** Relief fades to exactly zero within 20 m of an authored road edge and reaches
full strength by 95 m (`TerrainCorridors`), and it is exactly zero inside the LEVEL 0 slice box
(512..1536 × 1792..2816). This is not cosmetic: the authored waypoint heights, the Q07 bridge route and the
relay routes were authored against the pre-relief surface, so the road *is* bit-identical to before while
the ground either side grows ridges. `TerrainCorridors` is bound by `CampaignContent` (so the countable
mask, streamer and map all agree), by `WorldStreamer.Initialize`, `SceneBuilder`, `WorldBaker` and
`CampaignSession.EnsureRoutes`; the mask cache is keyed on the binding so an ungraded mask can never be
reused for a graded world.

**Tests.** Five new EditMode tests (`PhaseE2TerrainTests`) and three new `formula_checks` checks pin:
relief is exactly 0 in the slice and on all 403 authored waypoints; relief returns (≥ 5 m) 212 m off the
network; biome drama ordering (highlands and canyon ≫ wetlands); determinism, finiteness and band limits;
cross-language height pins; and that the countable mask still clears 7,000 cells with the home relay
reachable.

Tests: 413/413 (+5). `validate_content.py` 0 errors / 0 warnings, `formula_checks.py` 0 failures.
**Unverified:** the relief has never been *seen* in a running build. Whether the mesas read as mesas, whether
the mesas' ramps are drivable where there is no road, and whether the added geometry costs frame time are all
device questions (REM-003/REM-005, `Docs/DEVICE_CHECKLIST.md` §3b). Phase E2 part 2 — the ten curated
micro-places (`BiomeSetPiecePlan`) and visible world rebuilding (`WorldRebuildRules`) — is not in this
change and stays open until it lands.

## 2026-12-30 (11) — Phase E2 part 2: nine micro-places, and a world that visibly rebuilds

**Curated micro-places (`World/BiomeSetPiecePlan.cs`).** Nine authored places built from the Phase E1
models, one chunk each, no procedural "maybe": Downtown Plaza and Collapsed Interchange (City); Old Logging
Camp and Fire-Lookout Ridge (Forest); Sandstone Arch Crossing and Abandoned Mine Quarry (Canyon); Stilt
Fishing Village (Wetlands); Alpine Cable-Car Outpost and Frontier Observatory Summit (Highlands). Placement
is a pure function of the plan, the terrain sampler and three keep-outs: nothing within 3 m of an authored
road edge, nothing within the 40 m garage apron (§6.4), nothing on ground steeper than 24°, nothing outside
the world. `WorldStreamer` spawns a plan with the chunk that owns its anchor, so a place is built once and
removed with its chunk. 29 distinct Phase E1 assets are referenced; every one is verified to exist with the
`ground_datum_y0` pivot.

**Visible rebuilding (`World/WorldRebuildRules.cs` + `Platform/WorldRebuildView.cs`).** The rule layer maps
campaign facts to what the world shows: bridge barriers and broken spans until Q07's infrastructure flag
exists (the timber bridge and wetlands causeway are never gated, matching `GarageService.HasInfrastructure`);
each of the five regional relay beacons lights on its own flag, and all five is the "frontier is awake"
state; rockfall shortcuts reopen only on their own flag. `WorldRebuildState` is an immutable, order- and
duplicate-insensitive value, so a restored save rebuilds exactly the same world. `RequiresVisualUpdate`
answers "did anything *drawable* change" — an unlocked garage or an unknown flag returns false — which is
what lets `WorldStreamer.LateUpdate` poll a provider every frame without allocating or rebuilding. The view
only toggles pre-built groups and swaps beacon colour/emission; `ApplyCount` records real rebuilds for
profiling. `VerticalSliceDriver` feeds it the live session (`Garage.InfrastructureFlags`,
`Missions.CompletedCodes`).

Tests: 423/423 (+10 `PhaseE2SetPieceAndRebuildTests`): nine places across all five biomes, prop ids verified
against the catalog, placement determinism and terrain-height sourcing, road/garage/slope keep-outs,
one-chunk ownership; bridge/relay/rockfall states, transition-only rebuilding (including the rollback
direction), and save/load restoration. `unity_type_check.py` 12/12.
**Unverified:** nobody has looked at a micro-place or a lit beacon in a running build — the plaza could read
as three boxes in a field, and the beacon needs a real emissive material to glow at distance
(REM-003/REM-005, `Docs/DEVICE_CHECKLIST.md` §3c).

## 2026-12-30 (12) — Phase E3: "The Meridian Silence" (radio logs, journal, field events)

**Story layer (`Content/story_logs.json` + `Campaign/StoryLogService.cs`).** Thirty logs, four voices
(Reyes 10, Vance 8, Hale 7, Nair 5), four trigger kinds: eleven on mission acceptance, nine on completion,
five on relay activation and five on relic-set completion. Every trigger target is checked against the
shipped content — Q01–Q20, the five `relay.*` sites, the five biome relic sets — and no voice fires twice
for the same moment (a moment may carry two voices, which is how the radio exchanges are written). Logs are
heard once, in file order; `Unlock` returns only what is new, so a reload or a replayed mission can never
re-spam the player. `HeardOrder` is the save-order and the journal's reading order.

**Field events (`Content/world_events.json` + `Campaign/WorldEventDirector.cs`).** Eighteen optional events —
five Frontier Trials (one per biome, each with a par time), five winch obstacles, four hazard surges, four
supply drones. `ActiveFor(biome, day, progress)` is a pure function of `StableHash.RotationIndex`, so the same
save always sees the same window and a different day offers something else. Bonuses are 15–90 Salvage, paid
through the existing `ClaimedRewardLedger` under the event's own `reward.event.<id>` key inside
`RunCritical`, which is what makes "resolve it twice" pay once even across a crash. A trial pays on first
completion only; later improvements update a saved personal best and pay nothing.

**Both files are optional content.** They are listed in `CampaignContent.OptionalFiles`, so a minimal content
directory (or an older build) simply has no logs and no events — the campaign plays unchanged, and a test
pins that path. `ProjectSetup.CopyCampaignContent` already iterates `OptionalFiles`, so the build ships them
without further wiring.

**Additive saves.** `SavePayload` gains exactly three lists — `heardStoryLogIds`, `completedWorldEventIds`,
`bestTrialTimesSec` — empty on a fresh save and tolerated as `null` on an older one (test:
`AnOlderSaveWithoutTheNewFieldsLoadsCleanly_PHASE_E3`). Nothing existing moved or changed shape.

**UI.** `VerticalSliceDriver` gains a radio banner (voice · title, body text, auto-fade, tap-dismiss) that
honours the high-contrast setting and the 100–150 % UI scale, and a Journal overlay listing what has been
heard plus the events the current biome is offering today. Every new string goes through `loc_en.json` /
`loc_es.json` via `Loc.Get`/`Loc.Format`; the two new controls (`hud.journal`, `hud.radio`) and the journal's
close button are registered in `AccessibleControls.All`, and the banner/overlay stay out of the way of
driving (no modal, no simulation pause). A **Frontier Trial timer** button appears only when the biome the
player is standing in is offering its trial today: one tap starts the run, the next records it, and the time
comes from the simulation clock (so pausing freezes it, like every other timing rule in the game).

Tests: 433/433 (+10 `StoryAndWorldEventTests`): table shape (30 logs, 4 voices, 4 trigger kinds, five
relay/set logs), trigger targets resolving against real content, one-shot firing and no re-spam, journal
survival across save/reload, graceful absence of both files, event table shape (18 events, exactly one trial
per biome, unique `reward.event.*` keys), rotation determinism, pay-exactly-once under replay, trial personal
bests paying once, and an older save with the new fields stripped loading cleanly.
`validate_content.py` 0 errors / 0 warnings (it now validates both optional files: counts, ids, trigger and
reward-key integrity, one trial per biome, bonus bounds); `formula_checks.py` 0 failures.
**Unverified:** no banner, journal or field event has been seen on a device. Whether the banner is legible at
arm's length in daylight, whether 150 % UI scale clips the journal on a 720p screen, and whether the event
rotation *feels* like it changes the world are device questions (`Docs/DEVICE_CHECKLIST.md` §3d). The ten new
Spanish strings are unreviewed machine-quality text and fall under KI-066 exactly like the rest of `loc_es.json`.
**Also open (KI-069):** winch obstacles, hazard surges and supply drones exist as data, rewards and journal
entries, but their in-world props/anchors are not placed yet — the journal names them and the payout path is
tested, yet a player cannot reach one in the world. Only the Frontier Trials are playable end to end.

## 2026-12-30 (13) — PR #57 runtime hotfix: four bugs the headless suite could not see

None of these were caught by 433 green tests, because headless NUnit never serializes a scene and never
renders a shared material. All four are now covered by source-contract tests.

**BUG 1 — dead registration API (`Platform/WorldRebuildView.cs`, `Editor/SceneBuilder.cs`).**
`RegisterBlocker` / `RegisterRepairedSpan` / `RegisterRelayBeacon` had zero callers, and the registrations
lived in `readonly Dictionary<…>` fields, which Unity never serializes into a `.unity` scene: every built
scene loaded with an empty view and nothing in the world ever rebuilt. The bindings are now
`[Serializable]` structs (`GameObjectBinding`, `RendererBinding`) in plain `List<>` fields, registered at
build time by a new `SceneBuilder.BuildRebuildables`: five relay towers at their authored sites, the Q07
bridge barrier plus its intact span, and a forest rockfall pile 25 m off the road. `Register*` is an upsert,
and `WorldStreamer.ApplyRebuildStateNow()` (called from `VerticalSliceDriver.Start`) forces the save's state
onto the freshly loaded scene instead of trusting the scene's authored default.

**BUG 2 — shared-material corruption.** `Apply` wrote `renderer.sharedMaterial.color` and `_EmissionColor`,
and `SceneBuilder.Material(color)` returns one project asset per colour — so restoring one relay lit every
tower sharing that material and dirtied the asset in the Editor. The view now clones exactly one material
instance per beacon (lazily, with `_EMISSION` enabled and black default emission) and destroys the clones in
`OnDestroy`. Nothing in the class touches `sharedMaterial`'s properties anymore.

**BUG 3 — garage anchors lost on load (`Platform/WorldStreamer.cs`).** `readonly List<(float x, float z)>`
is serialized by neither rule (no `readonly`, and Unity does not serialize `ValueTuple`), so
`GarageAnchors.Count == 0` in a built scene and the 40 m `BiomeSetPiecePlan` keep-out was silently off. It is
now `public List<Vector2> GarageAnchors` (x, z in `.x/.y`), with a runtime refill from
`session.Content.Garages` when a scene built by an older pipeline loads empty.

**BUG 4 — per-frame allocations (`WorldStreamer.LateUpdate`).** The driver's `RebuildStateProvider`
allocated two sorted arrays per frame inside `WorldRebuildRules.Capture`. `WorldRebuildRules.ChangeToken`
now hashes the two fact lists without allocating (order-independent XOR + sum + counts), `MissionService`
exposes `CompletedCodeSet` (the set itself, no copy and no sort), and `WorldStreamer` only builds a state
when the token changes. Steady state costs one int per frame.

Tests: 438/438 (+5 `PhaseE2SetPieceAndRebuildTests` hotfix contracts): no `sharedMaterial` mutation and
cloned instances destroyed in `OnDestroy`; serializable bindings rather than dictionaries with upsert
semantics; `SceneBuilder` actually registers all five relays, the bridge and the rockfall; `GarageAnchors`
is a serializable `List<Vector2>`; and the change token is stable, order-independent and changes on any
added/removed flag or mission (including one that `RequiresVisualUpdate` also reports).
`run_all_checks.py` 7/7, `validate_content.py` 0/0, `formula_checks.py` 0 failures, `unity_type_check` OK.
**Unverified:** still nobody has seen the beacons glow, the bridge swap, or a boulder pile disappear, and the
allocation fix is reasoned from the code, not measured — no profiler trace exists yet
(`Docs/DEVICE_CHECKLIST.md` §3c, REM-003/REM-005).

## 2026-12-30 (14) — PR #58 runtime hotfix: the trial exploit, double scaling and a stale label

**BUG 5 — Frontier Trial instant win (`Campaign/TrialRun.cs`).** Tapping "Start trial" and tapping again
while parked finished the run, banked its Salvage and saved a 0.1 s personal best; and because `_trialId`
survived a garage return, an unfinished run resumed counting on a later expedition in another biome. A run is
now a `TrialRun`: it accumulates distance driven in the simulation, requires a floor (200 m, or 2.5 m per
second of the trial's par time — whichever is larger) plus at least 1.5 s, and cancels — banking nothing —
when the expedition ends, the player is rescued, or the vehicle leaves the trial's biome. A short tap now
says how much further to drive. `CampaignSession.RecordTrialRun` additionally refuses any run under 1.5 s,
so even a scripted caller cannot bank the bonus, save a fake best or consume the reward key.

**BUG 6 — double UI scaling.** `ApplySettingsToUi` already sets `CanvasScaler.scaleFactor = uiScale`, and the
Phase E3 banner/journal also multiplied their font sizes by `uiScale`: 150 % rendered at 225 % and clipped on a
720p phone. `UiFont` now returns the authored size and the canvas scaler owns all scaling.

**BUG 7 — stale journal label.** `ApplySettingsToUi` re-labelled the interact and pause buttons but not the
journal button (nor the trial button's idle label), so an English↔Spanish switch left them in the old
language until a scene reload. Both are re-labelled now.

Tests: 446/446 (+8 `TrialRunAndUiContractTests`): a parked double-tap cannot finish; the distance floor
scales with par time; cancel clears distance and refuses stale input (negative/NaN/infinite deltas ignored);
the session refuses a 0.1 s run without paying, banking a best or consuming the reward key; `UiFont` never
reads `uiScale` while `CanvasScaler` does; `ApplySettingsToUi` relabels the journal button and refreshes the
trial button; the trial flow cancels on expedition end and biome change; every `loc_*.json` still mirrors
English exactly.
**Unverified:** the distance floor and the cancel path have never been exercised on a device — no Moto G45 run
has driven a trial. Whether 200 m feels fair for the Forest Creek Sprint is a playtest question, not a
measurement we have (`Docs/DEVICE_CHECKLIST.md` §3d).

## 2026-12-30 (15) — engineering audit: chunk mesh leak, solid props, suspension centre, workflows, stale text

Working through the code-review backlog (`wayfinder_issues_for_ai.txt`, section A). Five items fixed, three
deliberately deferred with reasons rather than guessed at.

**A1 (HIGH) — chunk mesh leak (`Platform/WorldStreamer.cs`).** Every streamed chunk built its own heightfield
`Mesh` and `DespawnChunk` destroyed only the GameObject, so each chunk crossing leaked one mesh. Unloading now
destroys the mesh as well, and destruction goes through `Application.isPlaying ? Destroy : DestroyImmediate`
— `DestroyImmediate` in play mode stalls a frame and is unsafe from physics callbacks.

**A2 (HIGH) — prop colliders (`World/ScatterColliderRules.cs`, `WorldStreamer`).** Scatter and set-piece props
were all spawned with no collider, so the rig drove through pines, boulders, sheds and canopy posts. The new
engine-free rule makes structures solid always, trees ≥ 3 m and rocks ≥ 1.2 m solid, and leaves reeds, scrub,
signposts and other small props drivable. A per-chunk budget (`MaxSolidCollidersPerChunk = 48`, spread across
the chunk instead of clustered) bounds the physics cost; both loops consult the same rule and share the budget.

**A5 (MED) — suspension travel (`Simulation/SuspensionMath.cs`, `VehicleController`).** Compression was measured
from the wheel object's origin and ignored `wheel.center.y`, so a clearance upgrade moved the centre and made the
same bump read as less travel — skewing anti-roll force and the suspension audio. Extension is now a pure
function of the ground hit and the wheel's real centre, pinned by the headless suite (the old formula is shown
dropping exactly the centre offset).

**A7 (MED) — duplicate APK builds.** `Build.yaml` and `android-cloud-build.yml` both built an APK on pushes to
`main`. `Build.yaml` keeps `main`/`master`; `android-cloud-build.yml` keeps the feature-branch pushes (`arena/**`,
which is every PR head and therefore the Unity-compile gate a merge relies on) plus the manual run. No commit
is built twice.

**A8 (LOW) — stale status text.** Four scripts still claimed "uncompiled/unverified in Unity (syntax-checked
only)"; the 12-assembly type check and the CI APK build compile all of them, so the headers now say what is
actually true (compiled, type-checked, built; runtime unverified). KI-037 no longer says the streaming host
"does not exist" — it names `Platform/WorldStreamer.cs` and keeps the real remainder open (synchronous loads,
no handle cancellation, no repeated-crossing PlayMode test).

**Deferred, with reasons (not silently dropped).** **A3** (per-road grip inside a streamed chunk) needs a road
mask per chunk — the chunk carries one `SurfaceLabel` and roads are authored as waypoint polylines, so a
believable answer is terrain work, not a flag. **A4** (async streaming/pooling) is an architecture change that
cannot be validated without a device profile. **A6** (reusing `ResolveStats` results) is defeated by the
resolver's own inputs: fuel litres change every tick, so a cache keyed on inputs would almost never hit; doing
it properly means quantising fuel, which is a physics change that needs playtesting.

Tests: 455/455 (+9 `StreamingAndRigAuditTests`): unload destroys the mesh and never uses `DestroyImmediate` in
play mode; real catalog entries classify as solid/non-solid (pine and basalt solid, reeds and signpost not,
saplings not); the collider budget is bounded and enforced; both streamer loops consult the rule; suspension
extension includes the wheel centre (and the old formula provably drops it); compression is clamped and never
NaN; only one workflow builds an APK per push; no source header still claims the code is uncompiled; KI-037 no
longer denies the host exists.
**Unverified:** the collider budget (48 per chunk) is a guess; nobody has profiled collider count or physics
cost on a Moto G45, and no device has confirmed that a pine now actually stops the rig or that a lifted rig's
suspension audio tracks the bump correctly (`Docs/DEVICE_CHECKLIST.md` §3c/§5).

## 2026-12-27 (16) — Phase E4: the events leave the journal, the road finds its edge, cues get captions

Three pieces, all additive. Save format unchanged (one new bool in `SettingsFile`, defaulted, absent from old
saves is fine); LEVEL 0 pixel parity in `VerticalSlice` unchanged because no streamer means no surface
resolver and no props.

**KI-069 — all thirteen field events are now playable in the world (Resolved, code complete).** Every non-trial
event in `world_events.json` carries `position {x, z}`: inside its own biome, >= 40 m from the garage apron,
within 120 m of an authored drivable site. `validate_content.py` enforces those three rules against the real
`garages.json`/`sites.json`, so a future edit that drifts an event into the sea fails the content gate rather
than the player's expedition. `WorldEventDirector` parses the position optionally (`HasPosition`), which keeps
the five trials and any legacy content working. `Campaign/WorldEventInteractionRules.cs` is engine-free and
owns the whole interaction contract: 22 m survey range for drones and surges, 30 m for a winch obstacle, the
`Ready / TooFar / NeedsWinch / AlreadyResolved / NotPlaced` answer, prop ids and whether the prop is solid.
`WorldStreamer` takes an injected `FieldEventsProvider`, spawns one prop per placed-and-unresolved event
parented to its chunk, and hands obstacles a `WinchAnchor` — so a fallen log is a real winch target and the
chunk unload takes the prop with it (no leak, no bookkeeping). Supply drones feed `SensorScan`, giving the same
honesty the relic layer already had: a bearing inside 45 m, a search area beyond it, nothing out of range.
`MapLayers.WorldEvents` (bit 64) puts them on the map with their own glyph, colour, legend entry and selection
text. In the HUD one button names the nearest available event and calls `CampaignSession.CompleteWorldEvent`;
it disables itself with "Winch required" when the rig has no winch module and pays exactly once through the
existing reward ledger.

**A3 — road surface vs off-road surface (Resolved, code complete).** `World/RoadSurfaceResolver.cs` is
engine-free: within 6 m of an authored road edge the surface is the biome's road (intact asphalt in Meridian
Ruins, gravel in Forest/Canyon/Wetlands, ploughed snow in Frostline), outside it the biome's ground (grass,
sand, broken asphalt, shallow mud, scree). Steady state allocates nothing. `WorldStreamer.DistanceToRoadEdgeMeters`
computes the distance once per wheel contact against the route polylines, and `VehicleController.SurfaceOverride`
applies the answer **only** when the contact hit no hazard volume — water, deep mud and ice still win, because
they are labels on the terrain, not decisions for a road graph. `VerticalSliceDriver` wires the override only
when a route graph actually exists, so `PhysicsTestGround` and the LEVEL 0 slice behave exactly as before.
The audit's objection ("needs a road mask per chunk") is answered without a mask: the authored polylines *are*
the mask, and the resolver is cheap enough to ask per contact.

**Subtitles.** `SettingsFile.subtitlesEnabled` (already persisted, default on) is now a real Settings row,
localized in English and Spanish, listed in `AccessibleControls.All`. When it is on, brief non-modal captions
cover the non-speech cues that previously had none — winch attached, winch released, hazard surge approaching —
queued one at a time behind gameplay toasts and dropped entirely when the toggle is off. When it is off the
radio logs stay in the Journal; nothing is hidden, only unspoken.

Tests: 465/465 (+10 `PhaseE4FieldEventsAndGripTests`): every non-trial event has a position, sits in its own
biome and clears the garage apron; positions stay optional for legacy content; a drone within radar is sensed
and goes silent once resolved; a winch obstacle refuses without a winch, pays once, and stays resolved after a
reload; every event prop id is in the shipped catalog; road and off-road differ in all five biomes and the
biome mapping is exact; hazards beat the road override; authored route nodes resolve as on-road; the subtitles
toggle round-trips through the save with en/es keys present; field events appear on the map only where the
sensor would see them.
**Unverified on device:** nobody has driven to a prop, felt the grip difference, or read a caption on a phone
(`Docs/DEVICE_CHECKLIST.md` §3e).

## 2026-12-27 (17) — Phase F1: the rig gets switches, the winch gets a cable, the phone gets a motor

Strictly additive: one new bool in `SettingsFile` (`autoDrivetrain`, default `true`), one new Settings row, three
new HUD pills, one new component on the player vehicle. No save field changed shape, so old saves load and
behave as they did.

**Drivetrain switches.** `Simulation/DrivetrainModeRules.cs` is engine-free and owns every number: 4H = +12 %
torque on loose ground for an 8 % fuel cost, 4L = 1.45× wheel torque capped at 24 km/h plus 1.6× engine braking
on descents steeper than 5°, LOCK = equal share to every grounded wheel at 0.85× steering lock and another 6 %
fuel. `DrivetrainState` is sanitised every physics tick against the *researched* stats, so a low gear or a diff
lock the rig does not have is dropped rather than quietly kept; the casual assist (`SettingsFile.autoDrivetrain`)
engages 4H by itself after 1.2 s of being slow and slipping. The default state is 2H and every multiplier is
exactly 1.0 there, which is why `formula_checks.py`, the 460-odd existing physics tests and the LEVEL 0 slice are
untouched. Two honest modelling notes are in the file: the shipped rig already sent torque to all four wheels,
so 4H buys low-grip torque rather than adding drive wheels; and the old `LowRangeRatio` 1.8 / 25 km/h pair was
dead code (nothing ever called `SetLowRange`), so replacing it with the rules' 1.45 / 24 changes nothing a player
has seen. The HUD grows three pills on the right edge that show their state, grey out when the part is missing,
and are labelled for screen readers.

**Visible winch cable.** `WinchCableMath` is engine-free and fills a caller-owned `CablePoint[]` (12 segments by
default), sagging parabolically while slack and straightening as tension rises, never sinking through the ground.
`WinchCableView` owns the `LineRenderer`: one per-instance material from the pinned URP Unlit shader, destroyed in
`OnDestroy`, hidden (not rebuilt) whenever the line is not attached, with a steel→amber colour shift above 80 %
tension and width that grows with load. `WinchController` now reports `Tension01`/`ForceCapN` instead of leaving
the caller to re-derive them.

**Camera weight, honestly clamped.** `CameraFeelRules` gives the FOV curve (+0°…+6° from 0 to 70 km/h), a 25 %
look-ahead boost, a bounded turn lead and a damped landing bob. Every one of them is **exactly zero** when
`SettingsFile.reducedCameraMotion` is on or photo mode is active; `ChaseCameraBehaviour` now asks the rules
instead of lerping 60→68, and its `fovMax` is 66° to match the curve.

**Rate-limited haptics.** `Core/HapticCueRules.cs` defines five cues with per-cue cooldowns (12 ms floor, 0.45 s
for a winch ratchet, 3.5 s for a hazard warning), amplitude tiers and pulse lengths. `Platform/MobileHapticsAdapter`
is a no-op everywhere except an Android player build, uses `VibrationEffect` on API 26+, falls back to the legacy
call below that, and disables itself permanently after one platform error rather than throwing every frame. Wired
cues: landing thud, loaded winch line, water/mud at the intake, and the two campaign notices the HUD already
drains (`LandmarkDiscovered`, `RelayActivated`). Pause, overlays and photo mode are silent by construction.

Tests: **474/474** (+9 `DrivetrainAndFeelTests`): 4H buys torque only on loose ground and costs 8 %; 4L multiplies
1.45×, caps at 24 km/h and only engine-brakes on real descents; the diff lock needs a driven front axle and the
researched part (or the assist), costs steering and 6 %, and releases when 4H does; the assist waits, is opt-in and
never engages with the setting off; the powertrain's low-range numbers are the rules' numbers and the cap does not
leak into 2H; the cable sags when slack, straightens at full tension, reuses its buffer and refuses a small one;
camera feel is exactly zero under reduced motion/photo mode and never exceeds its bob ceiling; haptic cooldowns
gate, pulses clear the platform floor and amplitudes stay in 1–255; the two new settings round-trip through the
save and every new string and hit area is in both tables.
Gates: `run_all_checks.py` 7/7, 0 errors, 0 warnings.
**Unverified on device (KI-071):** nobody has felt 4L, seen the cable, or received a pulse — see
`Docs/DEVICE_CHECKLIST.md` §3f.

## 2026-12-27 (18) — Phase F2: a compass that cannot lie, three ways to steer, and a first minute that teaches

Additive again: one new settings string (`steeringMode`, default `"buttons"`), one new save list
(`seenOnboardingHintIds`), a compass strip, an edge rim, a wheel pad and a cruise pill. No existing field
changed meaning, so an older save loads with buttons, no hints seen, and every new view behaving as if it had
never been there.

**Compass ribbon.** `Campaign/CompassRibbonModel.cs` is engine-free and owns the whole contract: bearings are
degrees clockwise from +Z (the same convention Unity's yaw uses), the arc is ±75°, and a target behind the rig
is *absent* rather than pinned to the edge. Bearings wrap correctly — 359° → 1° is +2°, not -358° — which is the
bug every hand-written compass has. Objectives show at any range; relays and field events only inside the 260 m
radar, matching the sensor layer's honesty. Distance reads "180 m" below a kilometre and "1.2 km" above it, and
the formatted string is cached per slot and rebuilt only when the rounded value changes, so a steady frame
allocates nothing. `CompassRibbonView` is a pool of eight labels repositioned from the model — a target that
leaves the arc hides its label instead of destroying it. It is fed from the map's own marker set, so the ribbon
can never disagree with the map, and it hides under overlays, the map and photo mode.

**Steering modes.** `Simulation/SteeringInputRules.cs` (engine-free) defines the three modes and their maths:
the button ramps stay exactly as they were; "wheel" turns a drag from where the thumb landed into steering with
a 1 % dead zone and a smooth return to centre; "tilt" converts device roll with the asked-for ±4° dead zone,
full lock at 22° and a hard ±1 clamp. `SettingsFile.steeringMode` persists the choice, the Settings row cycles
it, and `VerticalSliceDriver` swaps the two steer buttons for `VirtualWheelSteerPad` or hands the accelerometer
to the input router (which already falls back cleanly on a device without one).

**Cruise.** A pill beside the pedals holds `SteeringInputRules.CruiseThrottle` (55 %). It cancels on brake,
pause, a water stall or the rig stopping, because a held throttle the player forgot about is the worst thing a
convenience feature can do on a phone.

**Diegetic edge warnings.** `Core/DiegeticWarningRules.cs` decides *how alarmed* the player should be — fuel
below 20 %, water past 75 % of the safe wading depth, chassis damage past 70 % — and picks the strongest single
warning so three problems do not become a disco. `DiegeticWarningView` renders four thin bars at ≤30 % alpha,
never taking a touch, and under reduced camera motion the tint is **static**: `EdgeAlpha` returns a constant, so
the accessibility setting that exists to remove motion removes this motion too.

**Onboarding.** `Campaign/OnboardingPromptRules.cs` holds six one-line hints that fire the first time the player
actually meets the moment — 40 m driven, the map opened, loose ground, being stuck, fuel under 45 %, escrowed
Salvage — each exactly once, none blocking a control. Seen ids persist in `SavePayload.seenOnboardingHintIds` via
`CampaignSession.Onboarding.cs`, and a save with a completed mission is a veteran save: it is never toured.

Tests: **486/486** (+10 `IntuitiveUxAndOnboardingTests`): bearing wrap in all four quadrants and across north;
the ±75° arc's edges and the behind-the-rig exclusion; cardinals, range rules and honest distance text; the
distance-string cache actually reusing the same string; all three steering modes parse/cycle/persist and an
unknown mode falls back to buttons; tilt dead zone, full lock and clamp; wheel drag dead zone, convergence and
smooth return; cruise cancels on brake, pause, stall and standstill; the strongest edge warning wins and every
threshold is exact; reduced motion makes the rim static; the six hints fire once, in order, never for a veteran
save, and survive a reload.
Gates: `run_all_checks.py` 7/7, 0 errors, 0 warnings.
**Unverified on device:** whether the ribbon is readable at arm's length, whether the wheel pad feels right, and
whether the rim is visible without being annoying — `Docs/DEVICE_CHECKLIST.md` §3g.

## 2026-12-27 (19) — Phase F3: the world reacts to the tyres, and the chunks stop arriving all at once

Additive and entirely visual: no save field, no new setting, no physics change. Everything here is off below
LEVEL 2, which is why the LEVEL 0 parity contract and the headless physics suite are untouched.

**Pooled tyre tracks.** `World/TireTrackRules.cs` decides *whether* a mark exists — deformable ground only (mud,
sand, gravel, packed snow, packed dirt, grass; never asphalt, rock or ice), at least 0.75 m of wheel travel, and
never below 0.35 m/s. `World/TireTrackBuffer.cs` is a fixed ring buffer sized from the tier (256 / 128 / 0), so a
long drive does not grow memory and the oldest mark simply disappears; `CopyTo` fills a caller-owned array, so no
frame allocates. `Presentation/TireTrackView.cs` draws the whole trail in one `Graphics.DrawMeshInstanced` call
with a material it owns and destroys, lifting each quad 2 cm off the ground inside the buffer so no caller can
forget the offset.

**Mud, dust and frost.** `World/VehicleWeatheringRules.cs` accumulates dirt at a surface-dependent rate (deep mud
1.0 down to broken asphalt 0.15, tarmac 0), caps it at 85 % so the paint is never lost, tints it toward the
biome's own colour (forest loam, canyon dust, city soot, wetland silt, highland frost), and washes it off in six
seconds of water — depth ≥ 0.25 m **and** movement ≥ 0.5 m/s — or instantly in a garage. `VehicleWeatheringView`
captures the authored base colours once and applies the blend through a `MaterialPropertyBlock` per renderer, so
**no material asset is ever written to**.

**Visible rig parts.** `World/VisibleRigAttachmentRules.cs` maps the researched loadout and cargo load to a
snorkel, roof rack, winch bumper, light bar, 0–4 crates (one per 20 % of payload, and only on a rack) and 0–5
relic badges. `RigAttachmentView` builds the primitives once, then only flips `SetActive` when the comparable
state struct actually changes — the steady state is a single comparison per frame.

**Wind.** `WayfinderInstancedLit.shader` grows `_WayfinderWindStrength` / `_WayfinderWindTime`; the offset is
scaled by `max(0, positionOS.y)` so a tree's base stays planted while its crown moves. `VisualFidelityDriver`
publishes the strength on every level change and pins it to **0 below LEVEL 2** (`WindStrength` is exposed for
the check), so the baseline picture is bit-identical and the clock only advances when there is wind.

**Frame-budgeted spawning.** `World/SpawnBudgetRules.cs` (engine-free) and `Platform/PropSpawnQueue.cs` replace the
single-frame prop burst: every scatter prop, set piece, winch bollard and field-event prop is *described* when the
chunk spawns and *built* at up to `MaxPropsSpawnedPerFrame` (12) per frame, with requests dropped when their chunk
has already unloaded. The collider budget is still decided at enqueue time, so the §A2 contract is unchanged.

Tests: **494/494** (+8 `LivingWorldVisualTests`): deformable surfaces only; spacing and speed thresholds; tier
capacities including zero and battery-low; the ring buffer overwriting its oldest mark, copying oldest-first,
refusing a disabled buffer and truncating into a short destination; weathering accumulating, capping, unaffected
by tarmac, washed by water and reset by a garage; biome tints (canyon warm, highlands cold) and bounded material
numbers; rig parts following the loadout with crates requiring a rack and badges clamped; and the spawn budget's
arithmetic (14 props at 12/frame needs two frames, a zero budget never finishes).
Gates: `run_all_checks.py` 7/7, 0 errors, 0 warnings.
**Unverified on device:** all of this is a look rather than a rule — nobody has seen a tyre track, a muddy truck,
a swaying tree or a smoother chunk crossing on a Moto G45 (`Docs/DEVICE_CHECKLIST.md` §3h).

## 2026-12-27 (20) — Driving hotfix: the truck coasts to a stop, 2H means two wheels, pedals stop twitching

Triggered by the Moto G45 playtest: "when I release gas the car keeps going without slowing down." The report
was accurate, and it was not one bug. Seven, all now fixed and covered by tests.

1. **Nothing slowed a coasting rig.** Releasing Gas left motor torque, brake torque and linear damping at zero,
   and `SurfaceTable.RollingResistance` was never read anywhere. New engine-free `Simulation/VehicleDragMath.cs`
   computes aerodynamic drag (½·ρ·CdA·v², ρ 1.225, CdA 1.35), rolling resistance (Crr · m · g, read from the
   surface table and ramped to zero below 0.25 m/s so it can never reverse the truck), mud drag (viscous, scales
   with sink fraction) and water drag (quadratic, from 0.05 m depth). `VehicleController.ApplyPassiveDrag` applies
   them as one force capped just under the momentum available that tick, and coasting driveline brake (170 N·m per
   wheel, ×1.6 in 4L, up to ×1.5 on a descent, tapered near walking pace) is added to all four wheels with a creep
   stopper under 0.2 m/s. Rigidbody damping is set to 0.04 / 0.15. **Calibration:** from 40 km/h on flat packed
   dirt the rig stops in ≈7.9 s, asphalt ≈9.6 s, gravel ≈7.3 s, packed snow ≈6.2 s, shallow mud ≈5.1 s, deep mud
   ≈3.6 s — all inside the requested window and all verified by simulation in the tests, not by hand-waving.
2. **The slope sensor measured side-roll, not pitch**, so 4L descent braking fired on a camber and never on a real
   hill. `VehicleDragMath.ForwardDownhillDegrees` reads signed pitch from `transform.forward.y`; the descent test
   now uses `max(0, pitch)`, and side-roll is kept only for the rollover monitor.
3. **Mud and water applied no force to the rigidbody.** `MudSinkModel.SinkFraction` and `WaterDepthMeters` now
   feed real drag through the same single force application.
4. **2H drove all four wheels.** `Powertrain.SplitDriveTorque` (2H → rear axle only, 4H/4L → existing
   `SplitAwdTorque` unchanged) is now called from the tick.
5. **Researched tire sets were hardcoded to `false`** on every physics tick. `VehicleController.SetUnlockedTireSets`
   stores the three flags, `ResolveStats` forwards them, and `VerticalSliceDriver.SyncResearchedTires` translates
   the research tree into them whenever the session changes.
6. **Tilt steering fed gyroscope angular velocity into `Atan2`** when the accelerometer was missing, producing
   random steering on rotation. It now reads the accelerometer only and otherwise returns the caller's fallback;
   the 2° dead zone and ±22° full-lock maths moved to the engine-free `Core/TiltSteerMath.cs`.
7. **`_rb.mass` was overwritten from the spec** right after `ApplyEffectiveStats` had set it from the resolved
   stats (dropping cargo and research mass), and **the touch pedals released on pointer-exit**, so a drifting
   thumb cut the throttle mid-climb. The duplicate mass write is gone; `TouchHoldButton.releaseOnPointerExit`
   (default true) is off for Gas and Brake only, and pointer-up, disable, pause and focus loss still release
   immediately (QA Case 15 holds).

Tests: **504/504** headless (+10 `VehicleCoastingAndDragTests`: drag quadratic in v, rolling resistance from the
surface table and zero at standstill, the 6–9 s coasting window with asphalt/mud ordering and no reversal, coast
brake off under throttle/brake and stronger in low range, creep stopper gating, mud/water drag monotonicity, signed
pitch and the 4L descent trigger, 2H/4H torque split, researched-tire retention, tilt-from-gravity) plus four
Unity-side `TouchAndTireUnlockTests` (controller keeps unlocks into the stats, pedals survive drift but not up /
disable / pause, ordinary buttons unchanged). The EditMode asmdef now references `UnityEngine.UI` so the pedal
tests can build a `PointerEventData`.
Gates: `run_all_checks.py` 7/7, 0 errors, 0 warnings.
**Unverified on device:** the calibration is arithmetic, not a feel test — nobody has yet driven this build on a
Moto G45 (`Docs/DEVICE_CHECKLIST.md` §3i).

## 2026-12-27 (21) — Phase F4: the one-more-run loop, made of honest numbers

All five parts are additive: one new save field (default off), no new asset, no new setting, and nothing that
changes a normal game by so much as a percent.

**At-Risk haul.** `Campaign/ExpeditionRiskRules.cs` sums unbanked escrow and the cargo hold's sell value, and
prices a rescue at 25 % of that bundle (§12.4, floored). The driver shows one HUD line — "At risk: 240 Salvage" —
only while an expedition is live and something is actually at stake, so the choice between pushing deeper and
banking at camp has a number attached.

**Frontier Trial medals.** `Campaign/TrialMedalRules.cs`: Gold at par × 0.85, Silver at par, Bronze for any slower
completed run. No save change — a medal is derived from the personal best that was already saved, so an old save
shows the medals it earned. Shown beside the best time in the Journal and in the completion toast; payouts stay
strictly pay-once (asserted).

**Atlas completion.** `Campaign/AtlasCompletionModel.cs` averages five categories per biome — landmarks
discovered, roads driven (`RouteKnowledge`), relics collected, relays restored, trials cleared — into per-biome and
overall percentages. A category with nothing authored counts as complete rather than as an impossible 80 %. The
Journal gained a right-hand Atlas column so the next concrete goal is always on screen.

**Photo Mode.** `Presentation/PhotoModeController.cs` + `ChaseCameraBehaviour.SetPhotoLens`: a Photo button in the
pause plate, free orbit and zoom inside the existing 20 m bound, and a time-of-day preview that cycles
dawn/day/dusk/night. Pause is the screen flow's own token (`PushModal` → `TryCancel`), never a direct
`Time.timeScale` write. The preview writes `RenderSettings.ambientIntensity` and restores the exact value on exit;
**the simulation clock is never read into, written to or restored**, so a photo cannot skip a tide or cheapen a
trial timer. The preview is a cycle button rather than a drag slider because the whole UI kit is buttons — the
control does the same job with a 48 dp target.

**Hardcore Expedition.** Additive `SavePayload.hardcoreMode` (absent = false, so every existing save is the normal
game), selected on New Game. It multiplies fuel burn by 1.25, refuses hub fast travel with a clear message, and
drops night ambient to 0.7 (restored the moment the phase leaves night). `Campaign/HardcoreModeRules.cs` holds the
numbers.

Accessibility and localization: six new catalog entries (`photo.*`, `title.hardcore`) in `AccessibleControls.All`,
36 new keys in **both** `loc_en.json` and `loc_es.json` with identical `{n}` placeholders.

Tests: **515/515** headless (+11 `MasteryAndPhotoModeTests`): risk sums, clamping and surfacing; medal thresholds
including exactly-at-par and no-par cases; medals improving with a personal best while the Salvage payout stays
pay-once and survives a reload; Atlas fractions, the empty-category rule, five-biome averaging and the empty input;
photo preview bounds, preset wrapping, the clock invariant (including a paused clock) and the preview flags; hardcore
multipliers, default-off save compatibility, the save round-trip and the fast-travel refusal; and en/es parity with
placeholder equality for every new key.
Gates: `run_all_checks.py` 7/7, 0 errors, 0 warnings.
**Unverified on device:** the medal feel, the photo-mode framing and the hardcore difficulty curve are all judgement
calls nobody has made on a Moto G45 yet (`Docs/DEVICE_CHECKLIST.md` §3j).

## 2026-12-27 (22) — Phase G1: a real asset door, with a lock on the licence (M5)

**A CC0 importer that refuses to guess.** `Tools/Art/import_cc0_assets.py` is pure standard library — no pip
step in CI — and turns a declarative `Tools/Art/cc0_import_map.json` into clean, deterministic `.obj` meshes. It
reads wavefront OBJ (triangulating polygons, resolving negative indices, keeping per-corner uv/normal sets) and
binary glTF 2.0 (`.glb`: JSON + BIN chunks, `POSITION`/`NORMAL`/`TEXCOORD_0`/`indices`, FLOAT and
unsigned-byte/short/int accessors, node TRS and matrix transforms). Normalisation is a declared rule, not a
convention: `pivotMode` is `ground_datum_y0` (min Y on 0, centred in X/Z) or `axle_center` (bounding-box centre,
for wheels), plus `rotateDeg`, a `targetExtentMeters` box that keeps the aspect ratio, and a hard
`maxTrianglesLod0` ceiling. Output is pure ASCII, `%.5f`, LF, no timestamps — the same source always produces the
same bytes, therefore the same SHA-256, which is what makes `--apply` idempotent and the manifest check meaningful.

**The licence gate is first, and it is fatal.** Anything other than exactly `CC0 1.0` aborts before a byte is
written; so does a relative `sourceUrl`, an unknown pivot mode, a missing staged file, a triangle overrun, or a
texture above the 1024 px mobile cap (LEGAL-01). `--check-manifest` walks `Docs/ASSET_MANIFEST.csv` and enforces
the same rules in reverse: every row must name a licence and a source, every row that claims CC0 must be exactly
`CC0 1.0`, link to its download URL and record a 64-hex SHA-256 (cross-checked against `streaming_assets.json` and
the file on disk), and no row may carry a CC-BY / GPL / non-commercial / no-derivatives licence at all. It runs as
its own gate in `run_all_checks.py`.

The map ships **12 disabled entries** — four hero vehicles, four wheels, four biome landmarks — with the schema
documented in the file, so CI validates the pipeline today and the owner only has to stage a pack and flip
`enabled`. Nothing was downloaded: the sandbox's outbound access does not include the CC0 pack hosts, so no
third-party bytes were added and `Resources/Audio/` deliberately holds a README only.

**Real audio where it exists, synth where it does not.** `Core/AudioClipSlots.cs` names the 17 canonical slots
(`engine_idle`, `engine_load`, `tire_gravel`/`mud`/`asphalt`, `winch_reel`, `impact_thud`, the four UI cues, six
`ambient_*` beds) and owns the two mappings — `TyreSlot(SurfaceType)` and `AmbientSlot(AmbientBed)` — so the
surface rules are unit-tested rather than duplicated in a view. `Presentation/Audio/AudioClipCatalog.cs` asks
`Resources.Load<AudioClip>("Audio/<slot>")`, caches, and returns null cleanly when no file ships;
`Resolve(slot, proceduralFallback, out loadedFromResources)` is the single call a view makes, and the flag it
returns is the whole point.

**The lifecycle rule, stated once.** `AudioClipLifetime` decides whether a clip may be destroyed: ours (synthesised
this session) yes, a `Resources.Load` asset never — destroying one punches a hole in every other view playing the
same clip. Both audio views now carry a per-source ownership flag, `OnDestroy` releases through that rule, and a
tyre loop that swaps clips when the wheels change surface frees only the clip it replaced
(`ProceduralAudio.ReleaseSource(source, clip)`). The headless lifetime test was tightened to match: every view must
route destruction through `AudioClipLifetime.ShouldDestroy`, and a new test fails any view that calls `Destroy` on
a clip without asking that rule first.

Tests: **520/520** headless (+5: slot table uniqueness/namespace, biome and surface mapping, the disposable rule,
the clip-swap release overload, and the no-unguarded-destroy scan) and **33** importer unittests (OBJ
triangulation and per-corner dedup, both pivot modes, rotation, aspect-preserving metre scaling, byte-identical
repeat runs, synthetic GLB with and without a node transform, CC-BY/GPL rejection, triangle and texture ceilings,
manifest round-trip, idempotent apply, dry-run writes nothing, SHA-256 tamper detection). Gates:
`run_all_checks.py` 8/8, 0 errors, 0 warnings.
**Unverified on device:** no real audio exists yet, so nobody has heard a single replaced slot; the importer has
never been run against a real CC0 pack, only against synthetic meshes (`Docs/DEVICE_CHECKLIST.md` §4).

## 2026-12-27 (23) — Phase G2: a door for real ground textures, and a lock on the baseline (M5)

**No pack was downloaded, and the repository says so.** The G2 brief names Kenney, Quaternius, ambientCG and
Poly Haven; this sandbox can reach none of them, so instead of inventing a provenance trail the PR ships the
*plumbing plus the owner's one-command path*, and `Tools/Art/cc0_texture_sources.json` stays an empty list with a
documented schema. Fabricating a CC0 URL or a hash here would have poisoned the manifest that LEGAL-01 rests on.

**The slot table is the ground shader's own list.** `Core/GroundTextureRules.cs` names
`Resources/Textures/Ground/<material id>_albedo|_normal|_roughness` for exactly
`PbrGroundShaderRules.GroundSurfaceIds` — asphalt_broken, dirt_trail, gravel, granite_rock, mud_wetland,
sand_dune, snow_packed, ice_surface — so 24 slots and no way for a texture to land on a wall, a wheel or the
hero paint. `brick_wall`, `concrete_paving`, `painted_metal`, `glass_dark` and `vehicle_paint_hero` are
explicitly rejected, and a test asserts every slot names a material that actually exists in `PbrCatalog`.

**LEVEL 0 is still the baseline.** `GroundTextureRules.ShouldBindRealTextures(level)` is false for LEVEL 0 and
1, so a file dropped into `Resources` cannot change a parity capture; binding starts at LEVEL 2, the ladder's
own "PBR materials" notch. The binder restores every renderer below that line rather than trusting the caller.

**`PbrMaterialBuilder` is untouched on purpose.** It is a build-time generator behind `AssetDatabase`; the
runtime half is `GroundTextureCatalog` (a cached `Resources.Load<Texture2D>`, `null` when absent) plus
`GroundTextureBinder`, which rebinds only when at least one real map resolves, takes `renderer.material`
(Unity's own instance, never `sharedMaterial`) and edits that. With no files — today — the cost is one cached
lookup per ground material and zero allocations. `VisualFidelityDriver` calls it with every profile change,
shows `ground tex N` (or `ground tex shipped/level-gated`) in the status line, and disposes it in `OnDestroy`,
destroying only the material instances it created.

**The texture validator is a gate, not advice.** `Tools/Build/check_ground_textures.py` reads real PNG/JPEG/TGA
headers (no Pillow), fails anything over 1024 px on either axis, fails a filename that is not a ground slot,
and fails a file whose `tex.<slot>` manifest row is missing, is not exactly `CC0 1.0`, has no download URL, or
records a SHA-256 that does not match the bytes on disk. It is gate 9 in `run_all_checks.py`.

**The owner path is one command.** `Tools/Art/fetch_cc0_textures.py --list | --fetch | --apply` reads the
declared sources, refuses any licence but `CC0 1.0` before writing a byte, refuses an unpinned hash unless
`--accept-new` (which prints what it pinned so it can be committed knowingly), re-hashes what it copies, and
writes the manifest row. `Assets/Wayfinder/Resources/Textures/Ground/README.txt` documents the filenames, the
1024 px cap, the sRGB/linear split and the tile sizes from `PbrCatalog`.

Tests: **529/529** headless (+9 `GroundTextureRulesTests`: slot uniqueness and paths, the ground/never-ground
split, every slot naming a real `PbrCatalog` material, the LEVEL 0–1 refusal with 2–9 allowed, the 1024 px cap on
either axis, the binder destroying only its own instance, the catalog never destroying a texture, the driver's
bind + teardown wiring, and the folder shipping a README only) and **25** new Python tests across the validator
(1024 accepted, 2048 rejected, wide rejected, JPEG header parsing, corrupt file, non-slot name, stray non-image,
README ignored, missing row, CC-BY row, non-URL source, hash mismatch, missing hash) and the fetch helper (CC0
fetch, CC-BY refusal, missing licence, relative URL, wrong extension, hash mismatch, unpinned needs
`--accept-new`, install round-trip, empty source list). Gates: `run_all_checks.py` 9/9, 0 errors, 0 warnings.
**Unverified on device:** no real texture has ever been loaded, so nobody has seen a swapped ground or a seam;
the tile scale of any future 1K file against `PbrCatalog.TileWorldSizeMeters` is an eyeball check on a phone
(`Docs/DEVICE_CHECKLIST.md` §3).

## 2026-12-27 (24) — Phase G3: something that speaks, and the last of the raw English (KI-064, KI-066)

**KI-064 is no longer "labels only".** `Core/ScreenReaderRules.cs` holds the decisions — a low-fuel warning at
0.15 that re-arms only above 0.25, engine damage at 0.30 re-arming above 0.45, and one-shot announcements for
contract complete, relay restored and trial complete — so the *when* is engine-free and unit-tested.
`AnnouncementGate` is the throttle: identical text is never repeated inside 1.5 s, and two different
announcements never land inside 0.4 s, because TalkBack queues them into an unintelligible pile.
`Presentation/Accessibility/ScreenReaderBridge.cs` is the only platform code: on Android it posts
`announceForAccessibility` onto the Activity's decor view from the UI thread, every call wrapped in
`try/catch` so a missing method on an old OS degrades to silence; on iOS it is deliberately silent, because a
`P/Invoke` without the `.mm` plugin is how an "accessibility stub" breaks a link step. It does **not** make the
controls swipe-navigable, and nothing here has been heard by a human.

**The announcer is cheap and quiet.** `ScreenReaderAnnouncer` polls at 0.25 s (not per frame), reuses one list
and one struct, reads `Missions.CompletedCodeSet` rather than the allocating `CodesInState`, primes silently so
loading a save at 8 % fuel does not shout, and is created and detached by `VerticalSliceDriver`.

**The last raw English in a translated sentence is gone.** Three leaks were real, not hypothetical: the
settings row printed the save value (`Quality Tier: Low`), the tide line printed the enum (`Current Wetlands
Tide: LowWater`), and the map header and camp names glued English around an id (`Forest test area`,
`Silt Camp 3`). All four now go through `Loc` with 13 new keys in **both** tables — `settings.quality.*`,
`settings.tide.state.*`, `map.region`, `map.camp`, `map.camp.generic` and the five `a11y.announce.*` strings —
with placeholder parity asserted and the announcement text proven to follow the active language (`Queda poca
gasolina`).

**`Docs/KNOWN_ISSUES.md` was audited against the repository, not its own history.** KI-003 (Unity-facing C#
"parse-checked only"), KI-026 (campaign glue "syntax-checked only") and KI-034 (four assemblies never compiled
by Unity) are closed: `unity_type_check.py` type-checks 12/12 assemblies at 0/0, and CI's real Unity compiles
all twelve and produces an APK on every branch push. KI-064/065/066 are narrowed to the part only a phone can
answer and marked **Open (Owner / Device Gate)**. Device gates (KI-001/002/004/005/040 and the Moto G45 soak)
are labelled as such rather than quietly dropped.

Tests: **546/546** headless (+17 `ScreenReaderAnnouncementTests`: empty/whitespace guards, 1.5 s dedupe, the
0.4 s rate limit, reset, silent first snapshot, low-fuel crossing with hysteresis and re-arming, damage
re-arming, increase-only achievements, every announcement key having text and a matching const, en/es key and
placeholder parity, Spanish announcement text, the map header, translated camp names, the quality/tide
translation scan, the bridge's platform guards, and the announcer's slow poll + teardown wiring). Gates:
`run_all_checks.py` 9/9, `validate_content.py` 0 errors / 0 warnings (181 keys × 2 languages),
`monobehaviour_lifecycle_check.py` OK.
**Unverified on device:** not one announcement has been heard, the Android bridge has never been compiled by an
Android player build here, and the Spanish is still machine-authored (`Docs/DEVICE_CHECKLIST.md` §5).

## 2026-12-27 (25) — Phase M5: the first real CC0 bytes, imported and auditable

**The hosts named in the brief are still unreachable; one carrier is not.** Ten probes, 10 s timeout each:
`api.polyhaven.com`, `dl.polyhaven.org`, `kenney.nl`, `ambientcg.com`, `cc0-assets.nayuengin.dev`,
`raw.githubusercontent.com`, `objects.githubusercontent.com` and `release-assets.githubusercontent.com` all
fail (`000`, or a 302 to an SSL error on the release CDN). `github.com` / `api.github.com` /
`codeload.github.com` work. Poly Haven and ambientCG therefore still supply nothing, and the seam that does
work is GitHub itself: Kenney's own starter-kit repositories ship the pack sources **in Git**, and their
READMEs state the licence in as many words — *"Assets included in this package (2D sprites, 3D models and
sound effects) are [CC0 licensed](https://creativecommons.org/publicdomain/zero/1.0/)"*. That statement, the
pinned commit and the file SHA-256 are what the manifest records; the repository *code* in those packs is MIT,
the imported media is the CC0 part.

**Three structures became real.** `env.hub.outpost_garage` now uses Kenney City Kit `building-garage.glb`
(195 triangles), `env.forest.ranger_cabin` uses `building-small-a.glb` (440), `env.highlands.alpine_shelter`
uses `building-small-d.glb` (438). All three are **world-only**: the VerticalSlice scene spawns the home
garage, the fuel depot, the cargo pallets, the fleet chassis/wheels, the forest landmarks, the caches and the
field camps — none of the three imported ids — so LEVEL 0 pixel parity is untouched by construction, the same
rule G2 encoded for textures. Each one keeps its old footprint box (`targetExtentMeters`), sits on
`ground_datum_y0`, and stays inside the 100-900 triangle bracket the Phase E1 structure test enforces.

**Seven audio slots are no longer synthesised.** `engine_idle`, `engine_load` and `tire_asphalt` come from
Starter Kit Racing (`engine.ogg` 8.00 s, `engine-motorcycle.ogg` 8.01 s, `skid.ogg` 3.51 s — all three are
marked `loop=true` in the pack's own Godot import files, which is the seam evidence), `impact_thud` from
`impact.ogg` (0.65 s), `ui_click`/`ui_confirm` from the City Builder placement clips (0.10 s each) and
`relay_chime` from the 3D Platformer `coin.ogg` (0.29 s). Bytes are copied, never re-encoded, so the manifest
hash is the pack's own file. Ten slots (gravel/mud tyre loops, winch, contract chime, five biome beds, rain)
still play `ProceduralAudio`: no reachable CC0 pack had a matching loop, and inventing one was not an option.

**The importer learned audio, and learned three things the C# verifier would have rejected.** The map's new
`audio` list drives the same licence gate (exactly `CC0 1.0`, absolute URL, known slot, `.ogg`/`.wav`), then
reads the Ogg Vorbis/Opus (or RIFF/WAVE) header in pure standard library — no `ffprobe` on the build image —
for codec, channels, sample rate and duration, and enforces the windows `README.txt` documents (one-shots
0.05-2 s, loops 0.5-30 s, ambience stereo) plus the 10 MB folder budget. `--check-manifest` now also verifies
the shipped clips in both directions: every file has a row, every row has a file, one file per slot, hash and
URL intact. Separately, the first real import exposed three ways our own meshes could never have failed:
`StreamingAssetCatalog.VerifyAssetContent` requires an `o <assetId>` line (the generator writes one, the
importer did not), unit-length normals, and no zero-area triangles — Kenney's exports carry 1/12/10 collapsed
faces respectively — so `normalize()` now emits the object name, unit-normalises normals and drops degenerate
faces, and `--apply` prints exactly how many it dropped.

**The licence rule is written once per language.** `streaming_assets.json` may now say `CC0 1.0` instead of
`Project-owned generated`, but only with `sourceUrl` and `packName` present: `validate_content.py`,
`StreamingAssetCatalog.IsLegalLicense` (new, shared by the verifier and the tests) and the manifest checker all
enforce the same three-part claim, so a bare `"CC0 1.0"` string is a failure everywhere. CI still needs no
network and no staging directory: an enabled map entry whose staged pack is absent counts as *satisfied* only
when the committed file's SHA-256, source URL and pack name all match, so `--dry-run` validates the committed
state instead of demanding a download. `ThirdParty_Staging/` stays out of Git and is now ignored.

Tests: **550/550** headless (+4: imported CC0 meshes must carry an https URL, a pack credit, the importer as
generator and stay inside the bracket; `IsLegalLicense` accepts generated and provenanced CC0 but rejects a
bare claim, a missing pack and CC-BY; shipped clips are known slots with a CC0 row, URL and SHA-256; no row
claims a clip the build does not ship) and **217** Python tooling tests (+25: Ogg Vorbis/Opus/WAV header
reading, unknown slot, CC-BY, relative URL, mp3, both length windows, stereo ambience, staged-file-absent,
apply/dry-run, byte-verbatim copy, satisfied state and its invalidation when the URL changes, stale-extension
cleanup, five `check_audio` failure modes, the slot table compared against `AudioClipSlots.cs`, and the shipped
set audited against the manifest). Gates: `run_all_checks.py` 9/9, `validate_content.py` 0 errors /
0 warnings, `generate_streaming_assets.py --verify` 60/60 at 17,030 triangles, `check-manifest` 0 problems.
**Unverified on device:** nobody has heard these seven clips, so the loop seams, the mix balance against the
synth fallbacks and the Apple/Android decode are still phone work (KI-065, `Docs/DEVICE_CHECKLIST.md` §4); the
three structures have not been looked at in a build, and they are stylised stand-ins — a Kenney cottage is not
a ruined midrise, which is why the city and wetlands architecture was left alone.

## 2026-12-27 (26) — Phase M5 Batch 2: hero vehicles, wheels, 18 world props, the last audio slot (C1/C2)

**The same seam as Batch 1, pushed further: `github.com` only.** Every host in the brief is still unreachable
(Poly Haven, ambientCG, `kenney.nl`, the raw/release CDNs). Two GitHub carriers of Kenney's CC0 library were
found by probing `users/KenneyNL/repos` and the org's mirrors: `shorepine/kenney` (136 MB, "The full Kenney
game-asset library (CC0)" in its README, one `.glb` per file at a stable path, so a pinned commit is enough to
cite) for meshes, and `ETdoFresh/kenney.nl` (280 MB, each pack keeps its own `License.txt` stating
*"License: (Creative Commons Zero, CC0)"*) for audio. Both are pinned in the map and the manifest
(`3694c687…`, `45df48c4…`); the importer now also records a short `licenseEvidence` string per entry, so the
manifest row itself names the licence file that backs the claim instead of leaving it to a commit message.

**Four rigs, four different bodies — by name filter, not by re-export.** A Kenney kit car is one `.glb` with a
`body` node plus four `wheel-*` nodes, so the importer learned an optional `nodeName` filter (string or list;
`.obj` + `nodeName` is an error; an unknown name reports the mesh names the file actually has, which is how the
first attempt failed visibly). That made `veh.scout.s1.chassis` = Car Kit `suv` (806 triangles),
`veh.mule.m2.chassis` = `truck-flat` (758), `veh.lynx.l3.chassis` = `van` (747) and `veh.atlas.a4.chassis` =
`truck` (746) — four distinct body geometry hashes, no mesh reused between rigs, which the test now asserts by
comparing `sourceUrl` per chassis. Wheels are four different files (`wheel-default`, `wheel-dark`,
`wheel-racing`, `wheel-tractor-front`, 332 triangles each), keep `axle_center`, and are scaled to exactly **twice
the collider radius** (0.72 / 0.76 / 0.70 / 0.76 m) so the visual tyre meets the ground where physics thinks it
does; the chassis is width-fitted (2.0 / 2.24 / 2.12 / 2.48 m) so the fenders still line up with the existing
1.76 m track and the fleet showcase offsets do not move.

**Eighteen world props, deliberately world-only where the scene would notice.** Forest pine/birch, wetland
cypress, highland larch and snow pine (134-254 triangles), fallen-log bridge, granite outcrop, mossy cluster,
canyon hoodoo, basalt columns, mesa spire, route signpost, stilt shack, beached boat, reed cluster, avalanche
shed, mine portal and a rusted sedan wreck now come from CC0 files (35-697 triangles), each keeping its old
footprint via `targetExtentMeters` with the dominant axis pinned so the kit's true proportions survive. Three
candidates were **rejected as bad matches** rather than forced: `tree-trunk` is a stubby cut trunk (not a tall
deadwood snag), `log_stack` is a pile (not a fallen-log bridge — `bridge_wood` took that slot) and
`rock-sand-a` is a squat boulder (not a hoodoo — `rock_tallA` took it). `env.tree.forest_deadwood` therefore
stays project-generated, and its row and mesh were restored rather than left with a stale CC0 claim.

**The hero meshes are slice-spawned, and that is the one parity decision in this batch.** Unlike Batch 1's three
structures, `VerticalSlice` *does* spawn the fleet chassis and wheels, so LEVEL 0 content changes by design
here; no fidelity feature leaks (no map is bound below LEVEL 2, no light/fog/post change), the LEVEL 0-vs-9
capture pair is still produced fresh by one build so there is no stored golden to re-baseline, and every test
that pins the ladder still passes. What is *not* verified is the look: a 1.47 m tall SUV body on 0.72 m tyres
has never been rendered, and the fleet showcase's ±0.88 m wheel offsets are wider than the kit's own arches.

**One more real clip, nine richer placeholders.** `contract_complete` now plays Kenney Music Jingles
`jingles_HIT03.ogg` (0.75 s, stereo, copied byte-verbatim; the pack's `License.txt` is the CC0 evidence), which
leaves nine procedural slots. No CC0 ambience bed, tyre loop or winch reel exists on any reachable carrier, so
`ProceduralAudio` grew a real synth instead of one-pole noise: per-biome beds from stacked, shaped layers (leaf
rustle over a canopy swell, water lap with bullfrog thumps, gusting canyon and highland wind with a whistle
riding on it, a 55 Hz city hum), a granular gravel crunch with 55 loose stones a second, a mud squelch with
suction wobble and low bubbles, a sealed-road tread howl, an eleven-pawl winch ratchet over a motor hum, and a
warm C-major triad as the `contract_complete` fallback. Every looping generator ends through
`LoopSeamBlend`, which crossfades the tail into the head starting on the nearest zero crossing, so the seam is
continuous by construction; `SeamJumpRatio` and `Rms` expose the two properties the new tests assert (finite
samples in [-1,1], audible RMS, seam continuity, gravel rougher than asphalt, mud darker than gravel, and that
the city bed is spectrally below the wetlands bed below the forest below the highlands).

**Step 5 found nothing, so C2: bigger generated ground, still LEVEL 2+ only.** The one plausible candidate —
`kenney_roadtextures_2` — is a 38-file, ~1 KB-per-file road *marking* overlay, not eight seamless 1024px
albedo sets, so `Resources/Textures/Ground/` stays README-only and `check_ground_textures.py` still passes with
zero files. Instead the eight ground ids get `GroundTexturePixels = 512` (walls stay at 256) and three extra
tileable detail octaves in `BuildGroundHeightfield`, weighted per surface (`gravel` 1.0 down to `ice_surface`
0.12) so gravel crunches and ice stays glassy. LEVEL 0/1 bind nothing (`ShouldBindRealTextures`), which the new
test asserts alongside the old field being returned unchanged for every non-ground id.

Tests: **553/553** headless (+3: ground heightfields wrap in both axes and keep unit-length seam normals, grain
ordering, and the richer detail being LEVEL 2-only with walls keeping the Phase G2 field) and **222** Python
tests (+5: `nodeName` single/list selection, unknown name lists the available meshes, empty or mistyped filters
are rejected, `.obj` + `nodeName` is rejected in both `read_mesh` and `validate_entry`, and the repository map
now has to hold 29 imported assets with 29 distinct source URLs and four distinct chassis sources). The Unity-
only synth suite (`ProceduralAudioSynthTests`, 8 tests) runs in the editor, not headlessly. Gates:
`run_all_checks.py` 9/9, `generate_streaming_assets.py --verify` 60/60 at 17,609 triangles, `check-manifest` 0
problems, `validate_content.py` 0 errors / 0 warnings.
**Unverified on device:** nobody has heard the nine synthesised slots (KI-065), nobody has seen the four rigs in
a build, and the wheel-arch/body proportion is a judgement that needs one screenshot (KI-050).

## 2026-12-27 (27) — Phase F3: the guided first run (the tutorial, end to end)

**The hints taught controls; this teaches the order.** Phase F2 shipped six contextual hints that fire once
when a player *happens* to meet a moment. Nothing in the game ever said "do these six things, in this order,
and then the loop is yours" — the §2.3 promise of "teaches the loop in under ten minutes" rested on Q01 being
accepted at new-game and on the player reading the mission panel. `TutorialPlan` closes that: six ordered
steps, each completed by something the *world* proves, shown as one line in the HUD and spoken once through
the caption channel.

**The steps are observations, not gates.** Drive 40 m (the exact number the first hint already uses — one
constant, so the two cannot drift), open the map, engage 4H/4L, attach the winch to an anchor, bank a unit of
Salvage, turn in a job. Nothing blocks a control, pauses the game or locks a menu; a player who winches before
opening the map simply sees the map step disappear rather than being asked to un-winch. `IsSatisfied` is a
per-step predicate over a plain `TutorialSignals` struct, so the flow is asserted in EditMode instead of on a
phone nobody has held.

**Progress is progression, not HUD state.** "Have I been taught the winch yet?" has to survive a reload, so it
lives in the save: one flag per completed step (`tutorial.step.0` … `tutorial.step.5`) inside the existing
`TutorialFlags` set — no save-schema bump, no migration for the saves that shipped before this batch. The count
is *derived* by reading from the first missing index and `NextStepIndex` only ever skips forward, so a corrupt
or hand-edited save can at worst re-teach a step, never skip one. Turning in Q01 retires the tour through
`FinishTutorial()` — and that retirement now marks the save dirty, which the old inline
`TutorialFlags.Remove(TutorialFlag)` in the extraction path never did, so a retirement could be lost to the
next load.

**Two surfaces, one string.** `HudModel.TutorialLine` (built in the engine-free view model, so the wording is
testable) carries "Tutorial 2/6 · Open the map (M) …" as the last HUD line; `TickTutorial` toasts and captions
the same line when a step actually completes, twice a second, latching the one signal that is an event rather
than a state (the winch was attached). Eight keys (`tutorial.header`, `tutorial.done`, six step lines) are
authored in English **and** Spanish, spelled as literal `Loc.Get` calls at the call site so the linter credits
them, and `validate_content.py` reports 0 errors / 0 warnings. The design, the step table and the walkthrough
are written down in `Docs/TUTORIAL.md` so the next person does not have to read the driver to find out what the
first ten minutes do.

Tests: **561/561** headless (+8: the plan is six ordered steps whose enum *is* the index; a step completes only
when its own moment happens; the tour only walks forward and clamps a corrupt count; the label numbers each step
and closes with the done line; a new save starts at 0 and advances one signal at a time until the tour is over;
progress and retirement survive a save/reload pair including "recorded once, retired twice is not a change"; a
veteran save that finished Q01 is never shown the tour; every line exists in both languages, is actually
translated, and the plan reads the table rather than its English default). Gates: `run_all_checks.py` 9/9,
`validate_content.py` 0/0 (189 keys × 2 languages), `unity_type_check.py` 0/0.
**Unverified on device:** nobody has read these eight lines on a phone, the HUD status block is now five lines
tall, and the Spanish is authored rather than reviewed by a native speaker — text fit, reading order through a
screen reader and the first ten minutes themselves are still device work (KI-050 / KI-065 family).

## 2026-12-27 (28) — M5 Batch 3: all sixty streaming models, and a lock on the CC0 rows

**The world stops being half placeholders.** Batch 1 and Batch 2 left 29 of the 60 required streaming
models as real CC0 meshes and 31 as project geometry. Batch 3 closes the last third of that list:
**12 more Kenney meshes imported from the pinned mirror** (41/60 now CC0 1.0, all with the exact
`https://github.com/shorepine/kenney/blob/3694c687…` source URL, pack credit, license evidence and a
recorded SHA-256) and **19 that stay procedural but were rebuilt so each one is legible at 100 m**
(19/60, 19,881 triangles across all 60 files).

| imported | source (Kenney kit) | tris | replaced |
| --- | --- | --- | --- |
| `env.landmark.watchtower` | Pirate · `tower-complete-small` | 634 | 452-tri tower |
| `env.forest.timber_dock` | Pirate · `structure-platform-dock` | 324 | 300-tri dock |
| `env.wetlands.raised_boardwalk` | Factory · `catwalk-straight` | 328 | 468-tri boardwalk |
| `env.wetlands.sluice_gate` | Watercraft · `gate` | 104 | 284-tri gate |
| `env.city.highway_gantry` | City Roads · `sign-highway-detailed` | 254 | 300-tri gantry |
| `env.city.collapsed_billboard` | Racing · `billboard` | 125 | 108-tri panel |
| `env.city.concrete_barrier` | City Roads · `construction-barrier` | 56 | 72-tri barrier |
| `env.prop.fuel_depot_tank` | City Industrial · `detail-tank` | 233 | 272-tri tank |
| `env.prop.cargo_pallet_stack` | Watercraft · `cargo-pile-a` | 176 | 240-tri stack |
| `env.prop.salvage_cache` | Survival · `chest` | 317 | 148-tri crate |
| `env.hub.field_camp` | Survival · `tent` | 124 | 204-tri shelter |
| `env.tree.forest_deadwood` | Nature · `tree_detailed_dark` | 402 | 127-tri snag |

**Rejected honestly.** Three slots had no genuine CC0 1.0 match and were *not* forced: the highland
observatory, the ruined city overpass and the timber bridge span (Kenney's bridge and tower kits are
1-unit modular tiles, so importing one gives a cube, not a span). Their disabled map entries now say so.
`env.city.water_tower` (a hopper read as a tank), `env.city.ruined_midrise` (a 1:4 slab at 27 m),
`env.city.bus_shelter`, `env.city.gas_station_canopy`, `env.prop.solar_beacon_pod`,
`env.prop.winch_anchor_bollard`, `env.prop.trail_cairn_marker` and `env.prop.creek_gauge` also stayed
procedural: the candidate meshes were the wrong silhouette or the wrong prop, and a wrong prop at 100 m
is worse than a made one.

**The five bespoke landmarks the brief names were rebuilt.** The observatory had a real defect — its
rib cage and antennae floated 2 m above a dome that ended at 6.2 m — so it is now a plinth, a collared
drum, a deck ring with a handrail, a five-ring ribbed dome with a raised telescope slit, an anemometer
mast with three cups and an entry vestibule with stairs. The relay tower went from three smooth frustum
stages to a four-legged tapered lattice (12 leg sections, four rings and 24 X-brace members) with a dish
head, two panel antennas, a service ladder and four guy struts to ground anchors. The sandstone arch now
carries three cantilevered ribs over a stepped intrados, bedding ledges on both piers and a talus apron.
The trestle's bents are splayed A-frames with tie beams, knee braces, sway bracing between bents and a
planked deck. The ski-lift pylon is a raked twin-column mast with X-lacing, a cantilevered crossarm on a
king post, a four-wheel sheave train under a guard frame and four haul ropes out to the neighbouring
pylons. Every one of them stays inside the 900-triangle hero bracket the set-piece test enforces
(892 / 874 / 776 / 888 / 868 triangles).

**The importer now owns what it imports.** `generate_streaming_assets.py` wrote all 60 rows
unconditionally, so a single `python3 Tools/Art/generate_streaming_assets.py` after an import would have
replaced pinned CC0 art with project geometry while the provenance columns still said "CC0 1.0". It now
reads the existing manifest first and copies any row whose license is not `Project-owned generated`
straight through — .obj bytes, SHA-256, `o <assetId>` header, generator string and the
`Docs/ASSET_MANIFEST.csv` row — so the CC0 block cannot be overwritten by a regeneration. Six new Python
tests pin that down (imports survive a regeneration byte-for-byte, their `.obj` is never written, their
manifest row keeps its URL and pack, generated rows stay project-owned, a blank license hands an asset
back to the builders, and a missing manifest preserves nothing).

Gates: `generate_streaming_assets.py --verify` **60/60** (19,881 triangles, SHA-256 intact),
`import_cc0_assets.py --check-manifest` 0 problems, `run_all_checks.py` 9/9, `validate_content.py`
0 errors / 0 warnings, headless **561/561**, Python **228** tests (+6).
**Unverified on device:** nobody has seen these twelve imports or the five rebuilt landmarks in a build,
`ThirdParty_Staging/` is deleted so CI validates the committed `.obj` files rather than a re-import, and
texture look (Kenney's flat colormaps against the project's PBR ground) is still an owner screenshot.

## 2026-12-27 (29) — KI-037: chunk builds are time-sliced, and the HUD fits a 20:9 phone

**Chunk builds now cost a frame each, in the order the player meets them.** `WorldStreamer` used to build
every chunk the planner activated in the frame it asked for: `SpawnChunk` creates a heightfield mesh, a
`MeshCollider`, a biome material, a surface label and a prop field event, so crossing a corner could build
four chunks in one frame on a mid-range phone. The new `World/ChunkBuildScheduler.cs` is engine-free and
owns the queue: it dedupes repeated requests, inserts nearest-to-the-wheels first, hands out at most one
chunk per frame (`MaxChunksPerFrame`), and allows four on the single warm-up drain so the starting 3 × 3
area still populates immediately. `Activate` queues instead of building, `Deactivate` and `Cancel` drop the
queued build, and `Update` drains into the old `SpawnChunk` + `Planner.MarkActive` path before the existing
12-props-per-frame `PropSpawnQueue`, so props keep their own budget. `Drain` takes a caller-owned list —
zero per-frame allocations — and the mesh is still destroyed through `Destroy(mesh)` on unload.

**The HUD is placed by rules, not by fixed anchors.** `Presentation/HudLayoutRules.cs` is pure arithmetic:
`Insets` turns `Screen.safeArea` into four clamped insets, `Layout` produces seven boxes (objective, status,
risk, toast, prompt, left stack, right stack) for a given status line count, and `ToAnchors` converts them
to anchor fractions — which is what keeps the double-scaling bug out, because `CanvasScaler.scaleFactor`
(from `Settings.uiScale`) stays the only thing that touches font size. The status block grows with its line
count and is floored above the left control stack; the risk line moved right of that stack, where it can no
longer be drawn across the journal and winch buttons as the old fixed anchors did. `VerticalSliceDriver`
re-places the five labels and distributes both button stacks inside their reserved boxes whenever the screen
size, the safe area or the line count changes. A new status line, `hud.streaming.loading`, is shown only
while `WorldStreamer.CurrentChunkPending` — a frozen frame that explains itself instead of looking broken.

Gates: headless **591/591** (+30: 17 scheduler, 13 layout), `monobehaviour_lifecycle_check.py` clean,
`headless_cs.py syntax` 0 errors over all 73 Unity-dependent files, `validate_content.py` 0 errors /
0 warnings with 190 EN and 190 ES keys, `run_all_checks.py` 9/9.
**Still open (KI-037):** loads are synchronous — no Addressables, so no in-flight cancellation and no
handle ledger in the host; the "loading hold" is a text badge, not a scene gate; and no PlayMode test has
crossed chunks repeatedly against real handles. Nothing here has been seen on a device: the 20:9 layout is
proven by arithmetic and tests, not by a screenshot.

## 2026-12-27 (30) — the two summaries the player reads: save slots, and the certificate at the end

**The title screen now says what is in a save before you load it.** `SaveSlotCardModel` (pure, localized)
turns a `SlotSummary` into one card: the active vehicle and the biome of its hub (`garage.home` is mapped
to Forest, because that is where the home garage actually sits), the Atlas percentage, relays restored
`3/5`, time on the road `12h 34m`, and a `[Hardcore]` badge. `SlotSummary` grew six fields — vehicle,
hub, Atlas percent, relays, expedition clock, hardcore — all *derived* in `PeekSlot` from fields the save
already carried, so no schema changed and an old save gains the new card as soon as its numbers can be
read. The Atlas percentage comes from the payload's own bit grids: revealed cells counted inside the
countable mask, with an unreadable grid reading as 0 % rather than as a finished map.

**Deleting a slot is now a guarded two-tap.** `SlotDeleteGuard` arms on the first tap, deletes on a
second tap *on the same slot*, and disarms on any other tap, on cancel, or after four seconds of unscaled
time. Tapping a different slot moves the arm rather than deleting the first. `TitleFlowHost` feeds it
taps and shows the localized "tap again" line on the armed card.

**The end of the campaign has a receipt.** `ExpeditionCertificateModel` derives the certificate from a
save payload alone: salvage banked, Atlas mapped, relays `3/5`, relics `7/25`, contracts, trial medals,
vehicles `3/4` and the hardcore flag. Trial medals need par times, and par times live in `missions.json`
rather than in the save, so the caller passes them in — everything else is a pure function of the
payload. The Journal carries the entry (`The certificate is written when the last mission is done.`
before Q20, `View the expedition certificate` after it) and the Q20 completion banner opens the same
card. **There is no separate credits scene in the slice**, so the Journal and that banner are the finale
surfaces.

**A user-facing bug fell out of this:** unlocking a vehicle announced itself with its localization key
(`vehicle.mule.m2.name`). The four `vehicle.*.name` keys now exist in both tables and the notice reads
the name.

Gates: headless **614/614** (+23: `TitleAndFinaleSummaryTests`), `unity_type_check` OK over every
assembly (the new title-screen wiring is type-checked, not just parsed), `monobehaviour_lifecycle_check`
clean, `validate_content.py` 0 errors / 0 warnings with **220 EN and 220 ES** keys,
`generate_streaming_assets.py --verify` 60/60 (19 881 triangles), `import_cc0_assets.py --check-manifest`
0 problems, `run_all_checks.py` 9/9. New: `Docs/RELEASE_READINESS.md`.
**Unverified:** the cards, the badge, the guard and the certificate have never been on a screen — they
are proven by tests and by `unity_type_check`, and `Docs/DEVICE_CHECKLIST.md` §6 now asks for the Spanish
walkthrough on the device.

## 2026-12-27 (31) — KI-047: the relics were already placed, and two of them were in the wrong biome

`relics.json` has carried `positionHint` coordinates, a biome, a name key and a reward key for all 25 relics
for a while, and `CampaignContent` parses them into `RelicDefinition.Position`; `SensorScan` sweeps the
uncollected ones, `SliceFieldController` offers "Hold to recover relic" inside its radius, and
`CollectRelic` claims the reward. The open issue ("placed nowhere in the world") had gone stale — but
nobody had ever checked the coordinates against the world they claim to be in.

**Two of the five wetlands relics were standing in the forest.** `relic.wetlands.01` (1103, 884) and
`relic.wetlands.05` (1126, 1527) both fall inside `WorldHydrology.NearestBiome`'s forest region, so the
forest set was seven relics deep and the wetlands three, while the Atlas and the certificate counted each
set as five and the forest set-completion reward could be earned without leaving the forest. Both are
re-placed inside the wetlands band — (1600, 1000) and (3600, 1000), both shallow mud, both above water,
both more than 250 m from every other relic.

`RelicPlacementTests` (7) now pins what was previously assumed: five relics per biome and the relic set
agreeing with content; every relic standing in the biome it claims; every relic inside the world, above sea
level and out of the water; no two relics closer than 250 m; the sensor pulsing at an uncollected relic and
stopping once it is recovered; a relic collected at its placed position reaching the expedition certificate;
and a whole biome set being recoverable. Writing them caught a second, quieter defect in the test itself:
`SensorLoop.Reading` is a struct, so `List.Find` never returns null and both sensor assertions would have
passed while checking nothing — they use `Exists` now.

Gates: headless **621/621** (+7), `validate_content.py` 0 errors / 0 warnings, `run_all_checks.py` 9/9.
**Still open and now documented rather than claimed fixed:** a relic has no distinct world prop, so it is
found by the sensor and the field prompt rather than seen; and these positions are layout anchors until the
M3 pipeline re-places them (KI-008).

## 2026-12-27 (32) — Phase H1: the atmosphere pass (sky dome, standing water, floating matter)

The first phase of the Next-Gen Realism Suite replaced the three places where the visual ladder leaned on a
stock Unity object that could not express what the level asked for. Each replacement is a pair: an
engine-free rules class the tests can drive to the edge, and a thin view that publishes numbers.

**Sky (LEVEL 5+).** `Skybox/Procedural` has one homogeneous medium, no cloud, no stars and no way to grade a
biome. `AtmosphericSkyRules` now keys the whole dome on sun elevation instead of a clock: deep night below
−12°, astronomical twilight to −2°, the golden band at the horizon, full day above 20°, interpolated between
four anchor sets — so dawn and dusk share a palette, and a storm darkens noon *without moving the sun*
(asserted). Stars need two conditions at once (a sun below the horizon *and* a sky clearer than overcast);
cloud coverage/speed/density rise with the weather enum; the Mie halo peaks with the sun near the horizon.
`AtmosphericSkyView` owns the material, hands whatever skybox it took over back when the level drops, and
rebakes the PMREM through `DynamicGI.UpdateEnvironment()` on a 20 s budget (and only when the sun has actually
moved 0.1 % of a day), so realtime reflections sample the dome instead of a flat Trilight ambient.

**Standing water (LEVEL 6+).** LEVEL 5's wetness was a constant from the profile, so the ground went from dry
to soaked in one frame and never dried. `PuddleWetnessRules` integrates depth and a ripple envelope with the
hysteresis that makes weather read as weather: fill rises 0.55/s in rain and 1.10/s in a storm, dries at
0.055/s, ripples only while rain is falling and only once there is water to ripple, and a 30 s hitch integrates
as one clamped 0.25 s step rather than teleporting the world to flooded. `Wayfinder/GroundLit` gained the
matching slope gate (`normal.y` 0.92→0.98 smoothstep), so water pools in low flat ground and refuses cliffs,
walls and roofs.

**Floating matter (LEVEL 6+).** `AtmosphereMoteRules` caps the field at 96 instances, allocates nothing at
runtime and wraps every mote inside an 18 m box around the camera — a mote that leaves one face re-enters the
opposite one with the same velocity, so there are no respawns and no pops. Profiles are biome- and
weather-aware: fireflies only when the sun is at or below 4°, pollen by day, canyon grit when the wind blows,
highland flakes when it snows, sodium haze in the city, and *nothing* in rain or storms because the streak
field already owns that look. Positions and phases come from `AtmosphereMoteRules.Hash01`, so a frozen capture
is reproducible across sessions.

Wiring: the driver creates and configures both views with the existing weather view, delegates the skybox at
LEVEL 5+ in `ApplySkyEnvironment` (restoring the LEVEL 3–4 path when the level drops), draws motes alongside
weather and spray, and steps the puddle integral in `Update`. `Wayfinder/Sky` is pinned in
`RuntimeShaderCatalog.Pinned` with the other five, which is what `ProjectSetup` writes into
`m_AlwaysIncludedShaders`.

Gates: headless **649/649** (+28, `NextGenAtmosphereTests`), `unity_type_check` OK over all 10 assemblies,
`monobehaviour_lifecycle_check` clean (both new views create their materials in `Awake`, never in a field
initialiser), `release_readiness.py --check` OK.
**Compiled by a real editor, not just by stubs:** the first cloud build of this branch (run `53147091120`,
Unity `6000.3.26f1`) compiled `WayfinderSky.shader` and the modified `Wayfinder/GroundLit.shader` with **0 shader
errors**, ran `ProjectSetup.Setup` cleanly and produced a 64 161 209-byte `Wayfinder-dev.apk`. That closes the
KI-057 question for these two shaders specifically.
**Still unverified (KI-072):** no frame of this has been rendered and nothing has been timed — the elevation
curve, the slope gate and the wrap box are proven by tests, and the HLSL is proven by the build, but the look and
the cost need a Moto G45 capture. No claim about either is made here.

## 2026-12-27 (33) — Phase H2: weight, lamps, exhaust and the camera suite

Three things the rig could not previously express, each as rules + a view.

**Weight transfer (LEVEL 5+).** `VehicleVisualDynamicsRules` drives a pairwise critically-damped spring for pitch
and roll on the *visual* chassis — a mesh child, never the Rigidbody, so handling, the gameplay fingerprint and
every physics test are untouched by construction. Throttle squats to +5.5°, braking dives to −4.5°, both scaled by
a mass softness (heavier rigs lean further, bounded 0.6–1.6 so cargo cannot turn the body into a rag doll);
cornering rolls up to ±6.5° off real lateral acceleration (`v × ω` from the rigidbody's yaw rate), so a stationary
rig with the wheel turned never leans; the idle tremor runs at 23 Hz, peaks at rest and is gone by 10 km/h; and a
2H/4H/4L change delivers a decaying kick with low range kicking hardest. Long frames clamp at 0.1 s so a hitch
cannot spin the chassis.

**Reactive lamps and exhaust (LEVEL 4+).** `VehicleEffectsRules` resolves every lamp from telemetry instead of a
timer: tail glow 0.25 after dark and 1.0 braking (never half-lit), reverse lamps only in reverse (which needed a
*new* signed `VehicleController.ForwardSpeedKph` — `SpeedKph` is a magnitude and could never tell which way the rig
was rolling), hazards blinking as a genuine 1.5 Hz square wave when engine condition is under 0.30 or the winch is
pulling, and headlights for dusk, storms or the manual switch. The exhaust plume is load-driven: idle breathes,
a cold highland idle breathes more, and a damaged engine turns the vapour into dark diesel smoke that lingers.
`VehicleEffectsView` applies all of it through a reused `MaterialPropertyBlock` (no material is mutated, KI-056
class) and a 32-puff instanced pool that allocates once.

**Camera suite.** `CameraModeRules` gives three presets (chase 5.8 m / 2.4 m / 60°, cinematic 3.4 m / 1.35 m and
biased down, hood mounted 0.35 m forward), a 60°→72° speed curve that is exactly flat under reduced motion and
photo mode, spring-arm pull-in that only ever shortens (floor 1.2 m) and an impact shake that decays in ~0.3 s.
`ChaseCameraBehaviour` gained `Mode`/`SetMode`/`CycleMode` and a hood branch that rides the chassis; `C` and the
HUD's camera button both call it, the button is anchored through a new `HudLayoutRules.CameraToggle` that stays
inside the safe area on 16:9, 20:9, notched and portrait screens, and its three labels exist in EN and ES
(`hud.camera.chase|cinematic|hood`).

Gates: headless **670/670** (+21, `VehicleRealismAndCameraTests`), `unity_type_check` OK over all 10 assemblies,
`monobehaviour_lifecycle_check` clean, `release_readiness.py --check` OK.
**Unverified (KI-073):** none of it has been seen or felt — the angles, the lamp states and the FOV curve are
proven by tests, but the *feel* of a hood camera and the look of exhaust vapour need a device; and the camera
button's on-screen placement has not been captured on the notched target.

## 2026-12-27 (34) — Phase H3: the living world (water, wildlife, horn, relics, KI-065)

**Water (LEVEL 5+).** The fords, creeks and canals were flat unlit slabs. `Wayfinder/Water` now carries two
procedural wave trains (analytic gradients — no normal map, so no texture memory), a Fresnel sky reflection that
reads the dome's own horizon colour, a biome body colour (clear teal highlands, murky olive wetlands, muddy canyon
wash, slate city canals), a shoreline foam band that only exists where the water is shallow, and a vehicle wake
ring driven by `_WayfinderWakePos`/`_WayfinderWakeStrength`. `WaterSurfaceRules` decides all of it and
`WaterSurfaceView` swaps every `WaterVolume`'s renderer onto the shader — capturing the original material first and
putting it back below LEVEL 5, so LEVEL 0–4 keep exactly the water they had. The wake needs **both** speed and
submersion, which is what stops a fast rig on a bridge (or a parked rig in a ford) from leaving a ring.

**Wildlife (LEVEL 5+).** `WildlifeFlock` pools at most 24 instances with no colliders and no physics: hawks and crows
wheeling in thermals inside documented radius/height bounds, perched birds that lift in an arc when the rig comes
inside 22 m — or when the horn sounds inside 45 m, a deliberately larger radius so a bird you cannot reach still
spooks — and fireflies over the wetlands after dusk. Everything is seeded through `StableRandom`, so the same seed
and the same steps produce the same flock. `WildlifeView` draws them in one instanced batch: a procedural V-wing
silhouette whose flap is a roll of the instance matrix (no skinned mesh, no bones), plus an amber quad for fireflies.

**Horn (H key + HUD button).** `ProceduralAudio.AirHorn` synthesises a dual-tone air horn for the new `horn` slot
(a shipped `horn.ogg` wins through `AudioClipCatalog`), and one call site sounds it *and* startles the wildlife, so
the two effects of the button cannot drift apart. The button is anchored through `HudLayoutRules.HornToggle` (safe
area, notch and portrait checked) and its label ships in EN and ES (`hud.horn`).

**Visible relics — KI-047's visual half (LEVEL 5+).** Relics were always placed, sensed and collectable but
invisible; `RelicBeaconView` now plants one pooled beacon per authored relic at the same verified coordinates the
sensor uses, grows it as the player closes in and pulses amber/cyan through a reused `MaterialPropertyBlock`. The
visibility decision is the ledger's: `VerticalSliceDriver` hands the view `_session.Discovery.HasRelic`, and a
collected relic's glint is gone the same frame (`RelicBeaconRules.IsVisible`).

**KI-065 closed for `contract_complete`.** The clip has shipped in `Resources/Audio` for a while with no consumer.
`VehicleAudioView` now resolves the slot through `AudioClipCatalog` (shipped CC0 jingle, synth triad as the
fallback), plays it as a one-shot with the same ownership rule on teardown as every other clip, and
`VerticalSliceDriver` triggers it from the `CampaignNoticeKind.ContractCompleted` notice it already drains — so the
sound and the toast can never disagree. A headless test proves the slot is mapped to a real CC0 file that exists on
disk, the manifest carries its credit, and both consumers are wired.

Gates: headless **687/687** (+17, `LivingWorldRealismTests`), `unity_type_check` OK over all 10 assemblies,
`monobehaviour_lifecycle_check` clean, `validate_content.py` 0/0 with 224 EN / 224 ES keys.
**Unverified (KI-074):** nothing here has been seen or heard — the wake maths, the startle radii and the beacon
visibility are proven by tests, but the water has not been looked at, the birds have not flown on a phone and the
horn has not been listened to.

## 2026-12-27 (35) — Phase H4: two artifacts from one game (Android phone + Windows laptop)

**The split.** `PlatformRealismProfile` is now the one place the build platform is decided
(`#if UNITY_STANDALONE_*` or `WAYFINDER_DESKTOP_ULTRA` → desktop, everything else → phone) and the one place
a platform number is looked up. `PlatformRealismBudget` carries two tuned tables — `Mobile` (Moto G45:
LEVEL 7 entry, 512 px ground maps, 80 m / 2-cascade shadows, 96 motes, 24 birds, 32 puffs, one chunk a frame,
touch pads on) and `Desktop` (i5 laptop, Desktop Ultra: LEVEL 9 entry, 1024 px maps — 2048 px from LEVEL 8,
180 m / 4-cascade shadows, 256 motes, 48 birds, 64 puffs, two chunks a frame, scatter ×2, touch pads off).
`AppliedRealismBudget.ForLevel` resolves them, and at **LEVEL 0 and 1 it returns the baseline on both
platforms** — the parity contract is enforced by code, not by discipline, and the tests assert it field by
field.

**Wiring.** The driver applies the shadow reach and cascade count from the budget and hands the chunk
budget to `WorldStreamer.BuildScheduler` (restored at LEVEL 0–1 and in `OnDisable`); `ActiveTier()` now
maps a desktop's own quality names ("Very High", "Ultra") to the full ladder instead of the mobile Balanced
cap, while an explicit `Low`/`Balanced` is still honoured on both. The views take the platform caps: motes
(`AtmosphereMotesView`), wildlife (`WildlifeFlock.CapacityLimit`, a 48-slot field that scales the biome's
authored count so the extra birds are real birds), exhaust (`VehicleEffectsView`), scatter density
(`InstancedScatterView`, halving the avenue slot width so a desktop carries twice the props per kilometre)
and ground-map size (`PbrSetGenerator.TexturePixelsFor(def, level)`, which the editor bake follows per
target). Buffers were enlarged to the maximum any platform may ask for (mote `MaxPoolCapacity` 256, wildlife
`MaxCapacity` 48, exhaust `MaxExhaustPoolCapacity` 64) so nothing reallocates at runtime and a phone never
pays for the desktop's matrices.

**The desktop HUD.** Touch pads moved into their own full-stretch container inside the drive panel, so a
desktop can hide them without hiding the objective, status, minimap or toasts. They are hidden by default on
a desktop build and the Settings overlay gains a **Touch controls** row (EN + ES) that cycles
platform-default → on → off, persisted in `PlayerPrefs` — deliberately *not* in the save file, so the save
format stays identical on both platforms. Hiding the pads releases every held control first, and keyboard
and gamepad driving never went through them.

**The second artifact.** `BuildCommands.BuildWindowsDesktop` builds `Builds/Windows/Wayfinder.exe` for
`StandaloneWindows64` with `NamedBuildTarget.Standalone` + **Mono2x** (a Linux runner can cross-compile
that; IL2CPP for Windows would need an MSVC host), adding `WAYFINDER_DESKTOP_ULTRA` to the Standalone
defines for the duration of the build and restoring them in a `finally`. `.github/workflows/Build-Dual.yaml` is
now **Build Android APK & Windows EXE**: `apk` and `windows_exe` run in parallel on `ubuntu-24.04` with
distinct Unity caches (`Library-Android-…` / `Library-Windows-…`) and distinct artifacts
(`Wayfinder-Android-APK` / `Wayfinder-Windows-x64-EXE`, the latter the whole player folder), and a
`workflow_dispatch` input selects `both`, `android` or `windows`. The feature-branch PR gate
(`android-cloud-build.yml`) is untouched.

**What the split deliberately cannot do.** `PlatformRealismBudgetTests` reflects over every field of the
budget, rejects any name outside the documented render allowlist and any name that looks like gameplay
(physics/economy/save words), and asserts
`PlatformRealismProfile.GameplayParityFingerprint()` — world seed, save schema version, spawn budget, grip
cap, low-gear top speed, interaction speed — is identical on both platforms. The two builds are the same
game by test, not by intention.

Gates: headless **707/707** (+20 `PlatformRealismProfileTests`), Python **253/253** (+14
`test_build_workflows.py`, including a strict-subset YAML parser that fails on tabs, anchors and odd
indentation), `unity_type_check` OK across all 10 assemblies, `monobehaviour_lifecycle_check` clean,
`validate_content.py` 0/0 with **225 EN / 225 ES** keys.
**Unverified (KI-075):** the Windows artifact has never been downloaded, unzipped or launched, and no frame
of either build has been compared — the budgets are budgets.


### H4 addendum — what a real editor run corrected (KI-076)

The first Android job for this phase failed at *Setup Project*, not in the game: `BuildCommands` declared
`string[] defines = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Standalone)` while Unity 6000.3
returns a single semicolon-separated **string**, so the editor aborted with `CS0029` before it even reached the
build step. Local gates were green throughout, because the hand-written stub carried the same wrong shape —
KI-059's failure mode, one API later. The call now splits and joins on `;`, the stub matches the real API, and
`test_build_workflows.py` pins both.

Two process fixes came out of the same run, both permanent: the editor bake now follows
`EditorUserBuildSettings.activeBuildTarget` instead of the host editor's operating system (a Linux CI editor must
bake the phone's 512 px set for an Android artifact), and the diagnostics workflow re-emits the downloaded log's
first errors as **annotations**, so a failed Unity job can be read from the Checks API when its artifacts are
unreachable.


### H4 verified — the first dual-artifact run (run `53169317955`, `main`)

Both jobs of **Build Android APK & Windows EXE** went green from the same commit:

| Job | Result | Artifact |
|---|---|---|
| `Build Wayfinder-dev.apk — Mobile` | success (~26 min) | `Wayfinder-Android-APK`, 59,003,529 bytes |
| `Build Wayfinder.exe — Desktop Ultra` | success in **12 min 14 s** | `Wayfinder-Windows-x64-EXE`, 71,936,759 bytes |

The Windows job ran `ProjectSetup.Setup` → `BuildCommands.BuildWindowsDesktop` → *"Verify the EXE and its
player folder exist"* (asserting `Wayfinder.exe` and `Wayfinder_Data/`) → upload, all green. That closes the
**build** half of KI-075: `StandaloneWindows64` with the Mono scripting backend does cross-compile on
`ubuntu-24.04`, the `WAYFINDER_DESKTOP_ULTRA` define round-trips through `finally`, and the desktop budget
bakes without the phone's memory profile.

The **run** half stays open: nobody has unzipped that folder and double-clicked `Wayfinder.exe`, so no
desktop frame, no desktop HUD and no Desktop Ultra comparison exists. Nothing in this repository claims
otherwise.

## 2026-12-27 (36) — Phase H5: the zero-warning pass, and the one tap that gets the ground its textures

Two warnings were standing in a repository whose gates all printed `PASSED`, and both were real:

* **`validate_content.py`: 3 warnings for `hud.camera.chase|cinematic|hood`.** The three strings were shipped and
  translated, but the HUD label went through `CameraModeRules.ChaseLabelKey` and friends, and the validator proves a
  key is used by scanning for literal `Loc.Get("key")` calls. Three shipped, translated strings therefore looked
  unused. `VerticalSliceDriver.CameraLabel` now spells the three literals out, and the English fallbacks repeat the
  table verbatim — which also put the keys back under `TheEnglishTableSaysExactlyWhatTheCodeFallsBackTo`, a test that
  had silently had nothing to check for them. `ZeroWarningCleanupTests` pins the literals to the rule constants, so a
  rename cannot quietly turn the HUD English-only.
* **`warning CS0108` at `WorldStreamer.cs:537`.** A private `static void DestroyObject(UnityEngine.Object)` shadowed
  the inherited `Object.DestroyObject`, so every real Unity compile complained. Renamed to `ReleaseUnityObject`
  (call site updated); the behaviour — `Destroy` in play mode, `DestroyImmediate` in the editor — is unchanged, and
  `WorldStreamerDoesNotShadowObjectDestroyObject` keeps it that way.

`validate_content.py` now reports **`0 error(s), 0 warning(s)`**, `headless_cs.py compile` reports
**0 errors, 0 warnings**, and `headless_cs.py test` is **712/712**; the Python suite is **270/270**; `run_all_checks.py`
is **9/9 in 224.0 s**. No gameplay, physics, budget or gate behaviour changed.

**Ground textures.** The eight LEVEL 2+ surfaces were still untextured because the sandbox cannot reach
`api.polyhaven.com`/`dl.polyhaven.org` (both TLS endpoints are closed — verified again this session, `http=000`), and this
repository does not ship a hash it did not obtain from a real download. So the conversion is now one tap:
`.github/workflows/Fetch-CC0-Textures.yaml` (manual only) runs `Tools/Art/populate_polyhaven_1k.py`, which matches one
CC0 asset per surface from the **live** catalogue, keeps only 1K `Diffuse` + `nor_gl` (never `nor_dx`, never above
1024 px), downloads, pins each SHA-256 into `Tools/Art/cc0_texture_sources.json`, installs into
`Assets/Wayfinder/Resources/Textures/Ground/`, upserts `Docs/ASSET_MANIFEST.csv`, re-runs four gates and opens a PR on
`m5/polyhaven-1k-textures`. `Tools/Art/cc0_texture_sources.json` is still `"entries": []` — nothing here claims a
texture exists until that job has run. **LEVEL 0–1 remain untextured by design**, so the baseline look is unchanged.

`Docs/KNOWN_ISSUES.md` was re-audited in the same pass: KI-006, KI-012, KI-027, KI-029, KI-033, KI-036, KI-039, KI-041,
KI-046 and KI-048 had all been fixed but were still filed as open, and the compilation halves of KI-057, KI-073 and
KI-074 were closed by run `53169317955`. Every runtime half — look, feel, frame rate, audio — stays
`Open (Owner / Device Gate)`, and the two stale `Build.yaml` references now name the live `Build-Dual.yaml`.

## 2026-12-27 (37) — the texture fetch met the real Poly Haven API and lost; now it speaks its dialect

The one-tap workflow was dispatched for real (run `53243147966`) and died at step 4, the *plan* step — before a
single texture was downloaded. The cause was mine: `Tools/Art/populate_polyhaven_1k.py` had been written against
an API shape inferred from documentation rather than observed, and the live shape differs in five ways, every
one of them load-bearing.

| What the script expected | What `api.polyhaven.com` returns |
|---|---|
| `"type": "texture"` | `"type": 1` — an integer (0 = HDRI, 1 = texture, 2 = model) |
| `"category": "terrain"` | `"categories": ["asphalt", "outdoor", "floor", "road", …]` — plural, a list |
| `"authors": ["Rob Tuytel"]` | `"authors": {"Rob Tuytel": "All"}` — a dict of name → role |
| `{"1k": {"url": …, "size": 1024}}` | `{"1k": {"jpg": {"size": 952076, "url": …}, "png": {…}, "exr": {…}}}` |
| `"size"` means pixels | `"size"` is **bytes of file** — 952076 would have looked like a 952076 px map |

And the structural mistake underneath all five: `load_live()` asked for `api.polyhaven.com/files/<id>` once for
**every one of the ~880 catalogue entries**, in sequence, before matching anything. One truncated read or one
rate limit in that queue ends the run.

What changed, in one file plus its tests:

* the catalogue is fetched **once**, the eight surfaces are matched against it, and `files/<id>` is requested only
  for the ≤ 8 matched asset ids (a second surface prefers an asset no other surface claimed, and reuses one only
  when the catalogue offers nothing else);
* `http_json` retries twice on a transient read (dropped TLS, reset, timeout, incomplete body) — a volunteer API
  should not cost a workflow run a single bad byte;
* `type` accepts `1`/`"texture"`/absent and rejects `0`/`2`/`"hdri"`/`"model"`; `categories` is scored alongside
  `category`; an `authors` dict becomes a plain name list;
* `pick_1k_map` reads the nested `{"jpg": …, "png": …, "exr": …}` shape (JPG first — a sixth of the bytes for the
  APK — EXR skipped as a working format) *and* the flat fixture shape, and never reads `"size"` as a dimension; an
  explicitly declared `width`/`height` above 1024 px is still refused, and the downloaded header is still checked
  by `check_ground_textures.py`.

Twelve new tests cover it: ten against the exact live schema (a fake opener counts requests, so "only the
matched ids were fetched" is asserted, not assumed; JPG-beats-PNG; a 952,076-byte file does not trip the pixel
cap; an oversized explicit dimension still does), plus two that run the half of the pipeline that had never
executed at all — `fetch → pin → install → verify` against `file://` URLs and real JPEG headers, ending in the
shipping gate itself, which reports exactly one problem for such a run (a `file://` source is not "the exact
download URL") and none once the https URL is in the row.

`run_all_checks.py` is 9/9 in 283.7 s with **0 errors, 0 warnings**; the Python suite is 282 / 282. No texture is
claimed to exist yet: `Tools/Art/cc0_texture_sources.json` is still `"entries": []` until the workflow is
dispatched again by its owner, and the LEVEL 0–1 baseline is untouched.

## 2026-12-27 (38) — Phase I3: the world grew animals, fish, and birds that are not all the same bird

Wayfinder's wildlife was 24 V-shaped birds and a drift of fireflies. It is now an ecosystem with three layers, all of
it engine-free where it counts:

**Land animals.** Six species, placed by biome — deer in the forest, ibex on highland rock, red foxes along treelines,
coyotes in canyon washes, herons standing in 0.05–0.35 m of water, stray dogs on city outskirts. Nothing spawns within
10 m of a road centreline, nothing stands on ground it could not stand on (a heron's water is the one exception, and it
is authored), and every animal runs a four-state machine: `Grazing` → `Alert` at 36 m (turn and watch) → `Fleeing` at
22 m or when the horn sounds within 48 m → `Trotting` home once it is more than 55 m away. The hop is driven by **stride
phase**, so a running deer bounds instead of sliding, and fear ramps rather than snapping. Pools are 8 on a phone and
16 on a desktop.

**Fish.** Shoals exist only where `WorldHydrology.WaterDepthAt` says the water is at least 0.22 m deep — the Forest
Creek Ford, the wetlands tidal channels, the sea-level bays — because a fish in dry grass is a bug, not decoration.
They swim 0.10–0.28 m under the surface with a tail-beat phase, turn along the bank rather than beaching themselves,
and when the vehicle's wake (above 0.05 strength, within 12 m) reaches them they dart, dive for 4.5 s, then regroup.
14 mobile, 28 desktop.

**Birds that differ.** The existing `WildlifeFlock` and `WildlifeKind` kept every value and signature; the view now
draws one batch per species — hawks that mostly soar (glide bias 0.85 and a 1.55 silhouette scale), crows that beat
hard, songbirds that never stop, waterfowl over the wetlands, pigeons in the city — so a thermal reads as a mixed flock
instead of one bird repeated.

**Presentation.** `WildlifeEcosystemView` builds every body once in `Awake` as a sculpted low-poly mesh — torso, four
legs, neck, head, plus antlers, ears or a brush tail, or a heron's S-bend neck and long bill; fish get a fusiform body,
forked tail and dorsal fin. One `Graphics.DrawMeshInstanced` call per species, `Wayfinder/InstancedLit` (pinned), feet
on `NoiseField.BaseHeight`, hop arc and stride pitch on the transform, tail sway on the fish's roll. No colliders, no
NavMesh, no skinned meshes, nothing allocated per frame, and everything destroyed in `OnDestroy`.

**Two gates had to be told the truth first.** `main` at `4f278a9` was red: four tests still asserted "no ground texture
ships yet", which the verified CC0 set (PR #88) had just falsified. They now assert the rule that survived — every file
in `Resources/Textures/Ground` names a real ground slot and has a manifest row recording CC0 1.0 and a pinned SHA-256,
in both the C# suite and the Python texture tests — instead of deletion, because provenance is the part that must not
rot.

**Verification.** Headless **732 / 732** (20 new tests in `WildlifeEcosystemTests`), Python **282 / 282**,
`validate_content` **0 errors / 0 warnings**, `monobehaviour_lifecycle_check` OK, `unity_type_check` OK, and
`run_all_checks.py` **9 / 9 in 231.1 s (0 errors, 0 warnings)**. Nothing here claims a device measurement: LEVEL 5+
wildlife has never been seen running, so the look and the frame cost stay `Open (Owner / Device Gate)`.

## 2026-12-27 (39) — Phase I3.1: the animals stop being boxes, and the herd reacts like a herd

PR #89 shipped the ecosystem with a shape problem: a deer was a torso box, a head box and four leg boxes, and a bird
was four vertices in a cross. At 30 m a box still reads as a box, and the whole point of L5 wildlife is that the world
looks like somewhere things live. This pass rebuilds every silhouette, and fixes three behaviours that only show up in
motion.

**Sculpted, once.** `WildlifeEcosystemView` now has a small `MeshBuilder` (`AddLoft` for elliptical radii rings along a
path, `AddTriangle`/`AddQuad` for panels) and per-species builders: a red deer (and the ibex it shares a body with) with
a chest-to-haunch torso, tucked waist, arched neck, wedge head and slender snout, four legs with a knee bend, branched
antlers with brow tines, lifted tail; a fox (and the coyote and stray dog) that is low, sleek and pointed, with upright
triangular ears and a three-segment brush; a heron with a teardrop body, three-segment S-neck, dagger beak and stilt legs
with an ankle joint; a five-ring fusiform fish with a swept dorsal, angled pectorals and a forked caudal. **Coat colours
are per-vertex colours** — chestnut back into a cream belly and rump, dark hooves and muzzle, ivory antlers; the
materials are pure white so the coat is the geometry's, and `Wayfinder/InstancedLit` multiplies `COLOR` in. That keeps
the one-draw-call-per-species rule and the zero-allocation frame. A soft contact disc under every body and the dark
under-belly gradient mean nothing floats.

**Birds fly where they are going.** The 4-vertex cross is gone: a ~34-triangle bird with an octahedral torso, head and
beak, flared tail fan and two cambered wing panels per side, wound per side. Each instance is aimed down the **tangent**
of its orbit (`FlightYaw`), scaled by species, and rolled 12–24° into the turn (`FlightBank`) — never at the camera. A
perched bird sits level with tucked wings (scale ×0.7); a startled one pitches nose-up as it climbs.

**A herd is a ripple, not a chorus.** Every animal still seeds a 0.05–0.45 s `ReactionDelay`, but the delay now
actually gates the transition, so one honk makes the nearest animal whip its head up first and the rest follow over
about a third of a second. That exposed a real bug: the horn is a single frame of input, so with any delay at all an
animal outside the flee radius reverted to grazing before it could act. A honk is now *remembered* for
`StartleMemorySeconds` (1.2 s) — longer than the slowest reaction — which is also how a deer behaves. Grazing has an
idle head-nod phase, alert animals hold a watching posture, and the hop arc and stride pitch ride the existing phase.

**Splash rings.** `FishSchoolPool` keeps a ring buffer of eight `SplashRipple`s (X/Z, strength, age), written when a
fish darts (strength 0.55–1.0) or breaks the surface at the top of a breach (0.35) and aged in `Step`. The view draws
each as an expanding, fading ring on the water, so still water tells you something is down there before you see a fin.

**One quiet cue.** `WildlifeSightingRules` (new, engine-free) owns the discovery chip: a species inside 32 m, at most
once per species **per biome visit**, one 2 s chip at 0.72 alpha peaking in the middle. `WildlifeSightingLog` clears on
a biome change, so a lap of the map is a second chance. `VerticalSliceDriver` renders it in one recycled `Text` that
never takes input and never pauses anything. Labels are literal `Loc.Get("wildlife.sighting.*")` in **both** languages
(8 keys, 233 total each side).

**Verification.** Headless **740 / 740** (7 new tests: the stagger actually ripples, a dart leaves a ring that ages out,
the cue fades in and out, once-per-visit, both languages, the lofted/vertex-colour build, the bird tangent and bank),
`unity_type_check` OK, `monobehaviour_lifecycle_check` OK, `validate_content` 0 errors / 0 warnings, `run_all_checks.py`
9 / 9. Nothing here claims a device measurement: LEVEL 5+ wildlife still has never been seen running at frame rate, so
the look and the cost stay `Open (Owner / Device Gate)`.

## 2026-12-27 (40) — Phases I1 + I2 + I4: a HUD that gets out of the way, a forest that is a forest, weather that moves

Three phases in one pass, because each one is the *look* of something the previous ones already simulated: I1 is how
little the screen says at 60 km/h, I2 is what the road is made of, I4 is what the sky is doing. All three sit behind
the same gates as everything else: LEVEL 0–2 are untouched by construction, and no claim below is a device measurement.

**I1 — the dynamic HUD (`Presentation/DynamicHudRules`, new, engine-free).** `Evaluate(context, previous, dt)` is a pure
step: above **15 km/h**, drawer shut, objective collapsed, no alert, the non-essential chrome fades to **0.55** alpha;
below **12 km/h** — or on any HUD tap, any alert, an open drawer or an expanded objective — it restores to 1.0 in the
same frame. The 15/12 gap is hysteresis so a rig at 14 km/h cannot strobe. Context pills (Winch, Deliver, Recover, Low
fuel, Condition low) are at alpha 0 and non-raycast until their signal fires, then ease over **180 ms** (a fixed rate, so
a pill always takes 180 ms whether it is going to 1 or to 0). `Layout` places one collapsible objective pill top-left, the
climate micro-badge top-right, the sighting chip *under* the pill, the translucent telemetry strip bottom-centre with two
colour-coded micro-bars, the context pills stacked above it, and a tools button bottom-right that opens an eight-slot
drawer (Camera, Horn, Cruise, Photo, Journal, Map, Settings, Pause). Every box is inside `Screen.safeArea`, no two boxes
overlap, every touch target clears **48 dp** at the real `Screen.dpi`, and `UnobstructedCentreFraction` measures the
centre viewport: **≥ 0.82 while cruising**, and it is lower when the objective is expanded or the drawer is open, which is
how the tests prove the number is measured rather than asserted. The driver only converts rectangles to anchors and
applies alphas; it decides nothing.

**I2 — a lush forest and a rig made of materials.** `World/ForestDensityRules` (new, engine-free) authors **3.5×** the
planting inside **65 m** on a phone and **6×** inside **110 m** on a desktop from LEVEL 3, with a smooth half-band
hand-off past the radius rather than a visible ring. `ForestGrovePlanner.Plan` is deterministic and clustered: canopy in
the middle of a grove, saplings at the edge, shrubs and ferns at the roots, fallen logs and boulders around them, an **8 m**
clear corridor from every route centreline, every base sunk **0.15–0.30 m** into the slope, and a per-instance scale and
**±8 %** earth-tone tint (the tint factors are clamped to that band, so a warm lean cannot push a channel 13 % out). No
collider is added anywhere: the extra undergrowth is instanced geometry, so a denser forest cannot change how the rig
drives through it. `ForestSceneryView` draws the plan as per-grove instanced batches with an `_InstanceTint` property
block. `World/VehicleMaterialRules` (new) + `Presentation/VisualFidelity/VehicleMaterialBinder` author the rig: paint
metallic 0.35–0.55 / smoothness 0.68–0.82 dulling to **0.18** under mud (and metallic to 0.22 — mud is a dielectric) and
recovering on a rinse, tyres metallic 0 with smoothness 0.12–0.20 (darker and slightly glossier wet), glass 0.92 tinted,
bumpers/rack/exhaust 0.75/0.45. Rain soaks the rig in about six seconds, a ford at once, and it dries over about thirty;
LEVEL 0–2 restore every captured value. `Tools/Art/populate_polyhaven_models.py` (new) is the one-tap fetcher:
`/assets?t=models` only, `"type": 2` only, `files/<id>` for the winners only, 1k GLB before 4k before `.gltf`/`.obj`,
CC0 1.0 enforced, a 12k-triangle mobile cap as a refusal rather than a truncation, SHA-256 pinned and handed to
`import_cc0_assets.py` — and `--dry-run-fixture` makes the whole thing provable offline. `.github/workflows/Fetch-CC0-Models.yaml`
is the runner that can reach the API; it prints the compare URL and treats a blocked `gh pr create` as a warning, never a
failure.

**I4 — the living climate.** `World/DynamicClimateRules` (new, engine-free) is the single source of weather:
`ClimatePace` Calm ≈ 18 min / Dynamic ≈ 10 / Dramatic ≈ 6 per front cycle, persisted as a string in the v2 save (a file
that predates it loads as Dynamic — `SaveService.NormalizeSettings` canonicalises it, the schema stays v2). `Evaluate`
returns a zero-GC `ClimateSnapshot` (dominant weather, cloud, precipitation, fog, wind speed and direction, ground
wetness, sheet lightning, temperature per biome), all smooth-stepped so nothing snaps at a cycle boundary: in a 7200 s
run the largest one-second deltas are cloud 0.026, rain 0.056, fog 0.031, wind 0.61 m/s, wetness 0.042 and temperature
0.13 °C. Ground wetness rises in rain and evaporates over ~90 s (0.74 → 0.30 in 30 s → 0 in 90 s). Lightning exists only
inside a Storm with precipitation above 0.72, and the thunder that follows is low-passed and arrives 1.2–3.5 s later.
`DynamicClimateView` pipes the snapshot into the sky (cloud cover and speed, storm darkening, the lightning light), the
streaks (density, alpha, wind slant, rain↔snow), the water (wind chop), the ground (`_WayfinderWetness`), the wildlife
(birds thin out above 0.65 precipitation, fireflies need < 0.25 and a warm night, land animals slow and keep to cover in
a storm), the ambient audio bed, and the HUD badge. Settings gets a **Climate pace** row (`settings.climate.*`), and the
badge reads `16°C · Light rain` from `climate.weather.*` — literal keys in **both** languages (263 keys per side).

**Verification.** Headless **802 / 802** (62 new: 15 climate, 15 vehicle material, 12 forest/grove, 21 HUD — including a
measured zero-allocation loop and the 82 % viewport floor at 2400×1080 and 1600×720), Python **296 / 296** (14 new for the
model fetcher: type filter, licence refusal, LOD ladder, triangle cap, import-map merge, dry run writes nothing),
`unity_type_check` OK, `monobehaviour_lifecycle_check` OK, `validate_content` 0 errors / 0 warnings,
`release_readiness --write` then `--check` OK, `run_all_checks.py` **9 / 9 in 230.7 s**. Still no Moto G45, still no
Windows x64 run: the HUD fade on real glass, the look of the groves and the material sheen, and the climate audio balance
stay `Open (Owner / Device Gate)`.

## 2026-12-27 (41) — Phases I5 + J1: ultra-realism shaders, a dressed verge, and a frosted-glass UI

One pass over six workstreams, all of them gated the same way as everything before: LEVEL 0 and LEVEL 1 are
pixel-identical by construction, the heavy effects start at LEVEL 3+ (macros, verges, wind) and LEVEL 5+ (scatter,
condensation, ecosystem weather), and `BatteryLow` keeps every new view dark.

**J1 — the model fetcher was fetching a schema that no longer exists (WS1).** `Fetch-CC0-Models` run `53263488774`
died in step 4 because `Tools/Art/populate_polyhaven_models.py` insisted on a per-asset `"license"` string that the live
`/assets?t=models` response does not carry: Poly Haven states CC0.0 **site-wide** (`https://polyhaven.com/license`) and
the asset object simply has no licence field. The fetcher now treats a missing `"license"` as the site-wide promise,
still refuses any licence string that is *present* and not CC0, records `licenseEvidence` (the site-wide URL) per
manifest row, reads the real schema (`"type": 2` for models, `polycount` instead of a flat `tri_count`, per-LOD files
nested under `gltf.<lod>.gltf` with their `.bin` companions listed in `include`), prefers a self-contained GLB and
refuses an asset whose only option is a stripped `.gltf` — naming the `include` files it would have needed — rather than
booking a broken manifest row. The workflow's compare-URL fallback is untouched, and `test_polyhaven_models.py` grew a
`LiveApiSchemaTests` fixture set built from a captured live response: **21 / 21**.

**The shaders (WS2).** `WayfinderGroundLit` gained anti-tiling macro variation (a two-octave value noise keyed by world
position, ±hue and ±moisture), a slope→granite blend that starts at `normalY` 0.72 and is fully rock by 0.55, wetness
that darkens soil far more than it darkens rock (stone is already dark), and a drifting `_WayfinderCloudShadow` that
multiplies **only** the sun term, so a cloud crossing the valley does not dim the sky. `WayfinderInstancedLit` bends in
world space from `_WayfinderWindVec` (xy = direction × speed, z = gust phase, w = sway per metre) with a height weight
computed from the instance's own vertical extent, and adds a backlit rim on foliage only — bark, rock and the rig's
clear-coat stay matte, and the legacy vertex-colour guard (`any(input.color.rgb)`) is preserved on the LEVEL 2–4 path.
`WayfinderHeightFog.hlsl` now carries Rayleigh aerial perspective as four published globals (`_WayfinderFogZenithColor`,
`HorizonColor`, `SunColor`, `SunDirection`) and `WayfinderFogColorAt()`, so the fog reddens toward a low sun instead of
tinting the whole scene grey. `WayfinderWater` gained Schlick Fresnel (**F0 0.02**) reflecting the published sky zenith
and horizon, a third fine chop train, and a three-ring wake. Publishers: `DynamicClimateView` (cloud shadow, its drift
offset, wind vector), `VisualFidelityDriver.ApplyWind` (macro noise, rock tone, backlit weight, wind fallback) plus a new
`UpdateBeamScatter()`, `AtmosphericSkyView` (fog colours from the same sky it draws — the two can no longer disagree) and
`WaterSurfaceView` (sky zenith). Every new global is written from one place and read by one shader.

**The rig (WS3).** `VehicleGroundShadow` is now aligned to the ground normal (`LookRotation(up, forward)`) at 0.62
alpha, so the contact patch lies on a slope instead of floating. `VehicleEffectsRules` reads the climate temperature:
below **5 °C** the exhaust condenses (`IsCondensing`, `CondensationWeight` ramping in over the first 3 °C) and
`VolumetricConeView` scales its cone by `BeamScatterGain` — the headlight beam gets brighter in rain, snow and mist,
which is what actually happens to light in a downpour. The level gates are unchanged: condensation at LEVEL 5+, scatter
at LEVEL 7+.

**The verge (WS4).** `World/RoadsidePropRules` (new, engine-free) plants marker posts, cairns and mossy deadwood at
LEVEL 3+: one prop every **34 m** on a phone and **22 m** on a desktop, **9–15 m** off the centreline (outside the 8 m
corridor, inside the verge), sunk **0.15–0.30 m**, tinted ±8 %, deterministic from the canonical seed, and never on a
reserved pad. Kind is decided by biome — a highland pass is cairn country, a city verge is marked, not stacked with
stones. `ForestSceneryView` draws the plan as three extra instanced batches and adds no collider, so the story cannot
change how the rig drives. `ForestGrovePlanner.Plan` takes an optional biome and thins the authored grove by it —
forest 1.0, wetlands 0.85, highlands 0.72 with **1.6×** boulders, city 0.35 — defaulting to the forest so every old
caller plants exactly what it planted before. `WildlifeFlock` gained weather harmony: `ShelterScale` empties the sky
gradually in rain or gale (floor 0.35, never zero) and fireflies are simply not out above 0.35 precipitation or 7.5 m/s,
so a thunderstorm can no longer be full of glowing insects. `WildlifeView` applies it every frame from the same
`ClimateNow` snapshot the rain reads (the herd in `WildlifeEcosystemView` keeps its Phase I4 response — it slows and
keeps to cover rather than disappearing).

**The UI (WS5).** `Presentation/UiThemeRules` (new, engine-free) is the design system: one panel (`rgba(15,19,24,0.78)`,
0.92 for a modal), one accent (**#E6A23C**), sage for good, clay for caution, **180 ms** for every transition, a 96 %
press with a 1.35× fill lift, 48 dp touch targets and one desktop hint line. `UiTheme` is the Unity face; `PrototypeUi`
now builds frosted cards with a hairline, `TitleFlowHost` mounts the title and the three save slots on them, every
overlay (pause, map, garage, journal, settings, tutorial, summary) is one frosted sheet, and the compass ribbon speaks
the same palette — the objective is the one amber mark, a lit relay is sage. `TouchHoldButton` and `VirtualWheelSteerPad`
fade their own feedback over the same beat and restore on the same frame the finger lifts (never a latched look).
Desktop builds hide the thumb pads, as before, and now fill the vacated band with a quiet `hud.hints.desktop` line
(`WASD drive · Space handbrake · C camera · M map · Esc pause`) that hides on a pause or a modal. Contrast is measured,
not eyeballed: ink **16.0:1**, accent **8.7:1**, sage **8.2:1**, clay **5.4:1** against the composited panel.

**Verification.** Headless **847 / 847** (45 new: 7 roadside, 5 biome audit, 5 ecosystem weather, 8 terrain surface,
7 foliage wind, 13 theme), `test_polyhaven_models.py` **21 / 21**, `unity_type_check` OK, `monobehaviour_lifecycle_check`
OK, `validate_content` 0 / 0, `release_readiness` OK, `run_all_checks.py` 9 / 9. Nothing on this list has been seen on a
Moto G45 or the i5 laptop: the macro noise, the backlit foliage, the beam scatter in rain, the verge props and the
contrast of the frosted panels on real glass all stay `Open (Owner / Device Gate)`.

## 2026-12-27 (42) — Phases I6 + J2: prints that match the ground, cameras that move, pages that are one page

The three loose ends left after §41, each one the half of a promise that a shader or a fraction could not keep on its
own. Same gates as always: LEVEL 0/1 untouched, the new work starts where the feature it belongs to starts, and nothing
below is a device measurement.

**Substrate-aware tyre prints.** `World/TireTrackRules` already knew *whether* a wheel marks the ground; it did not know
the ground decides the **look** of the mark. It now does: `ClassFor` sorts every surface into one of four print classes
(mud, sand, snow, soil), `TintFor` gives each class its own colour (wet mud near-black brown, snow cold white with blue
over red, sand pale), `OpacityFor` its own density (deep mud **0.78**, sand 0.42, matted grass 0.28), `WidthFor` its own
tread width (sand spreads widest at **0.42 m**, grass narrowest at 0.30) and `MinimumSpeedFor` its own threshold — snow
records at a crawl (0.25 m/s), loose gravel needs 0.5 m/s to bite. `TireTrackBuffer.TryEmit` stamps the class, width and
length onto the mark, and `TireTrackView` keeps one material per class and draws one instanced batch per class present,
so a mud trail and a snow trail are different colours **in the same frame** without per-instance colour support in URP
Unlit. Usually that is still one draw call; `Batches` reports how many it used. Hard ground still prints nothing.

**Cameras that move rather than cut.** The three modes sit 5.8 m behind the rig, 3.4 m behind it and mounted on the
hood, and `SetMode` used to snap between them. `CameraModeRules.TransitionSeconds` is now **0.45 s** with a smoothstepped
`TransitionWeight`, and `ChaseCameraBehaviour` captures the pose the player was looking at in `SetMode` and cross-fades
position, rotation and field of view to the new mode at the end of both camera paths — after the smoothing, the spring
arm, the look-at and the landing bob, so the move never travels through the chassis. Reduced motion and photo mode take
the change in the same frame (`TransitionWeight` returns 1 at elapsed 0), which is the accessibility contract, not a
fallback.

**One page geometry, and a real overlap fixed.** `Presentation/UiScreenRules` (new, engine-free) is the geometry every
full-screen page shares: a header band, a body band split into one or two columns with a real gap, and a footer band,
all proportional to the safe area so a 20:9 phone and a 16:9 laptop get the same page. `ScreenFrame.IsCoherent` is the
whole contract in one property; `ActionSlot` lays out at most three thumb-sized actions (48 dp at the device density)
and `ContentCoverage` measures how much of the viewport a page hides. The garage, the journal and the settings sheet now
mount frosted cards from it — header, each column, the action band. Wiring it found a shipped bug: on the Journal the
certificate button **(.64–.94, .04–.12)** and the close button **(.30–.70, .06–.17)** overlapped in a 6 % × 6 % corner,
so a tap aimed at "Back to driving" could land on the certificate. They now share the action row with a real gap. The
desktop hint strip's band moved into `UiThemeRules` (`HintBand*`, `HudFloorFraction`) and a new test compares it, in
pixels, against the real `DynamicHudRules.Layout` telemetry, tools button, pills and objective on three screen shapes.

**A trail that ages.** The ring buffer used to draw a ribbon that ended abruptly at its oldest slot. A print now
carries its own stamp and lifetime (`TireTrackRules.LifetimeSecondsFor`: deep mud **150 s**, sand 55 s, snow 45 s,
matted grass 35 s, hard ground none), the view feeds it its own clock (not `Time.time`, so a paused frame does not age
anything), and `CopyTo(destination, nowSeconds)` **tapered** each print's width and length over the last 35 % of its
life and drops the expired ones entirely. Fading is geometry, not a shader feature: no per-instance colour, no extra
draw call, and the old `CopyTo(destination)` overload still returns everything at full width so nothing else changed.

**High contrast reaches the whole UI.** The §3.5 accessibility switch used to change two things — the compass
backdrop and one toast plate. It now changes the design system: `UiThemeRules` gains a high-contrast palette (panel
alpha **0.96**, pure-white ink, a brighter amber **#FFC04D**, lifted sage and clay, a hairline 0.28 instead of 0.12),
`UiTheme.HighContrast` is set from the save in `ApplySettingsToUi`, and every page rebuilt afterwards picks it up — no
per-frame work, no mid-frame re-layout. The measurement changed with it: contrast is now computed **over a backdrop
ladder** (shade 0.02, mid 0.60, snow 0.90) and scored at its worst, because a translucent card over snow is the case
that breaks a palette. Over a 0.9 backdrop the default palette's clay status line falls to **2.9:1** — below the 3:1
large-text floor — while the high-contrast one holds **4.9:1**, and ink goes from 8.6:1 to **14.4:1**. That failure is
now a test, not a surprise.

**Verification.** Headless **881 / 881** (34 new: 9 substrate prints and ageing, 7 camera moves, 8 page geometry, 4 hint clearance, 6 high contrast),
`unity_type_check` OK, `validate_content` 0 / 0, `release_readiness` OK, `run_all_checks.py` 9 / 9. As in §41, nothing
here has been seen on a device: whether the four print colours read as four different grounds, whether 450 ms feels like
a camera move or a swoop, and whether the frosted cards give the garage enough contrast on a bright screen stay
`Open (Owner / Device Gate)` (KI-078, KI-079).

## 2026-12-27 (43) — Emergency device bugfix: five defects a real Moto G45 found, and the guards that stop them coming back

A playtest on the target phone (Moto G45, GLES3/Vulkan) reported five defects that no headless test had caught, because
every one of them lived in the gap between "compiles" and "runs on a device". All five are fixed in one PR, and each fix
is pinned by a test that fails if the defect returns.

**BUG 1 — the world was empty on a phone.** `VisualFidelityDriver.LateUpdate()` called exactly two of the seven instanced
draws: weather and wheel spray. Motes, exhaust, wildlife, the ecosystem (deer, herons, fish, birds) and the relic beacons
were drawn **only** from `RenderImmediate(Camera)`, which is the offline capture entry point and is never called during
gameplay. The editor's capture tool therefore showed a living world that a player could never see. `LateUpdate` now
resolves the camera defensively (`_cam ?? Camera.main`, stop if neither exists) and draws all seven, in the order that
keeps transparency sane. The ecosystem's own seeding moved with it: animals used to spawn **26–110 m** from the rig —
at 100 m a deer is nine pixels tall — and now spawn **15–65 m** out, still respecting the 10 m road clearance.

**BUG 2 — every button was a white box.** `UiTheme.StyleButton` set `image.color = Color.white` **and**
`block.normalColor = Color.white`. UGUI multiplies the two, so the "frosted" fill was pure white in every state and the
off-white label was unreadable. The fill now comes from `UiThemeRules.ButtonTint`: dark frosted charcoal
`rgba(15,22,30,0.82)` idle, a lighter slate on hover, a darkened amber **pressed**, dark translucent slate at 0.42 when
disabled — and the label is `#F4F6F8` with a soft drop shadow, applied by the theme rather than left to each call site.
A test audits all four states for a light fill, a light-on-light pair and WCAG AA contrast (worst state 8.0:1), and reads
`UiTheme.StyleButton` to prove the white idle colour cannot come back.

**BUG 3 — magenta trees and ground.** Two causes, both silent in the editor. A shader that the player build strips (no
material or `Resources` reference keeps it alive) resolves to `null`; a shader that failed to compile for the device's
graphics API is *present but unusable*. Both draw magenta. `Wayfinder/InstancedLit` and `Wayfinder/GroundLit` are pinned
into `m_AlwaysIncludedShaders` by `ProjectSetup` (and now report, in the build log, any pinned shader that did not compile
for the active target), and the new `Presentation/ShaderGuard` refuses any shader whose `isSupported` is false: every
runtime material creation goes through it and gets stock URP Lit with `enableInstancing = true` instead, and a single
start-up scan moves any scene renderer whose shader cannot draw onto the fallback and logs how many it fixed. Both world
shaders gained `#pragma prefer_hlslcc gles` (Unity's recommendation for GLES3 with modern HLSL, and the fix for the
half/float miscompiles that draw magenta on Mali/Adreno) and their additional-light loops are compiled only into the
variant that can have additional lights.

**BUG 4 — two HUDs, one screen.** The Phase I1 HUD re-placed itself from the safe area while the whole legacy stack —
the five-line fuel/cargo/salvage status wall, Supplies/Winch/Reel/Journal, Rescue, camera and horn toggles, AWD/LOW/DIFF
pills and the minimap — stayed at its authored 16:9 anchors *underneath* it. That is where "19°C · Clear over Pause",
"MAP (M) over Camera: Chase", "Tools over TRIAL" and "HOLD INTERACT over the truck and the bottom bar" came from. The
layout is now one audited frame: objective pill, compass ribbon, **Pause** and **MAP** in a top row with real gaps, the
climate badge and the notice line below them, the telemetry strip bottom-centre **between** the thumb zones, LEFT/RIGHT
bottom-left, BRAKE/GAS bottom-right, a single Tools button above the pedals with a ten-slot drawer, "HOLD INTERACT" just
above the strip (context only), one pill row above that, and a left edge column for AWD/LOW/DIFF/Rescue/Winch/Reel (plus
the winch-event button which appears only when an event is in range). Everything else is hidden in one auditable method,
`ApplyCleanHud()`, and the controls that still earn a place are *moved*, not deleted: Journal, Supplies and Trial went
into the drawer. `DynamicHudRules.HudFrame` grew `Compass`, `Pause`, `Map`, `InteractButton`, `SteerPad`, `PedalPad`,
`LeftStrip` and `HintStrip`, and `IsOverlapFree()` became a strict pairwise audit over everything on screen together.
Five headless tests run it at **1600×720** and **2400×1080**: zero shared pixels between any two boxes, every box inside
the safe area and the pill row clear of the strip.

**BUG 5 — barren, repeating brown ground and a sparse forest.** `GroundTextureBinder` matched a renderer's material by
*exact* name, but the streamed world wears `dirt_trail_128x128` (the chunk size is baked into the name by
`SceneBuilder.GetScaledPbrMaterial`), so **nothing matched** and all eight real 1K CC0 sets in
`Resources/Textures/Ground/` were loaded by nobody: every chunk kept its generated brown map, stretched over 128 m. The
new `GroundTextureRules.BaseMaterialId` strips the scale suffix (and Unity's ` (Instance)` / ` (1)`, and a texture-slot
suffix), and the binder uses it. The binder's scan also ran **once**, at start-up, before the streamed world had built a
single chunk; the driver now watches `WorldStreamer.LiveChunkObjectCount` (one integer compare per frame) and re-scans at
most twice a second while it changes, pruning destroyed chunk bindings first. The forest's dense band went from 65 m
mobile / 110 m desktop to **90 m / 120 m**, so the 15–120 m band the report asked for is filled at LEVEL 7 with the same
8 m road clearance, and the ground shader's world-space macro variation is confirmed published at the LEVEL that has
ground detail.

**Verification.** Headless **894 / 894** (13 new guard tests in `DeviceBugfixGuardTests`), `unity_type_check` OK,
`monobehaviour_lifecycle_check` clean, `validate_content` 0 / 0, `release_readiness --check` OK (894, 266 EN / 266 ES
keys), `run_all_checks.py` **9 / 9**. As in §41 and §42, **nothing here has been seen on a device**: whether the buttons
now read at noon, whether the magenta is really gone, whether the HUD feels clean under a thumb and whether the ground
reads as grass instead of chocolate are `Open (Owner / Device Gate)` (KI-080). What this PR proves is that the code paths
which produced those five defects are now exercised, pinned and impossible to reintroduce silently.
