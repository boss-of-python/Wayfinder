# Visual-fidelity LEVEL ladder (0–9)

Adaptation of the owner's **"10 Prompts for a Realistic Game"** sheet
(three.js edition, `10 Prompts for a Realistic Game - adilet.fndr.pdf`) to
Wayfinder's real renderer: **Unity 6.3 LTS · URP 17.3 · mobile-first**.
The sheet itself says to change the engine name for another engine and swap
the `[bracketed]` words for your game — that is exactly what this document
records, prompt by prompt, so nothing is silently copied or silently dropped.

**The gameplay scenes now request LEVEL 9 by default.** The runtime driver
caps the request to the active quality tier: BatteryLow ≤ LEVEL 3,
Balanced ≤ LEVEL 7, High ≤ LEVEL 9. LEVEL 0 remains the unchanged baseline
for capture comparisons and explicit low-cost overrides.

**New/Continue opens `VerticalSlice`, not `WorldShell`.** The playable forest
slice now receives LEVEL 1 dressing directly: 420 seeded pine instances and
160 granite outcrops, rendered in instanced batches without colliders.
Placement clears the garage, mission/cache/landmark sites, checkpoint route,
and greybox obstacles. LEVEL 0 leaves the existing scene unchanged. The
separate Meridian avenue remains in `WorldShell` and `PhysicsTestGround`.

> **How it draws a frame today (prompt 1, in five lines).**
> 1. `SceneBuilder.NewScene` makes one directional **Light** (intensity 1.1,
>    rotation 50°/−30°, Trilight ambient) and one **Main Camera** (FOV 60°).
> 2. `ProjectSetup.ConfigureUrp` builds one URP pipeline asset + one
>    `UniversalRendererData` (Forward, MSAA 2×, 60 m shadows, SRP Batcher,
>    Linear colour space) — no post-processing Volume exists in any scene.
> 3. Per frame: drivers step the WheelCollider vehicle in `FixedUpdate`,
>    `ChaseCameraBehaviour.LateUpdate` places the camera, then URP renders
>    opaque greybox/streaming-mesh Lit materials in a single forward pass.
> 4. There is no tonemapping decision to speak of at LEVEL 0: no Volume, fog
>    off, and (before this batch) the pipeline HDR switch off.
> 5. UI canvases draw after the 3D pass; nothing in this batch moves,
>    re-times, or re-inputs any of that at LEVEL 0.

## The ladder

One number, `LEVEL`, keys **0–9** switch it live
(`VisualFidelityDriver`, digit row; shipped scenes request LEVEL 9 and keep
keyboard listening off).
Features are **cumulative**; every generator is seeded
(`VisualFidelity.CanonicalVisualSeed = 20261226`, plus the canonical world
seed where state persists), so the same moment gives the same picture.
Tier caps (`quality_tiers.json` tiers): **BatteryLow ≤ LEVEL 3,
Balanced ≤ LEVEL 7, High ≤ LEVEL 9**, with the heavy passes scaled down
(never up) on smaller tiers. Costs in the profile are deterministic
*weights*, not frame-rate claims — per-LEVEL frame rate on a device is
still unmeasured (KI-050).

| Prompt | LEVEL | Wayfinder substitution | Status |
|---|---|---|---|
| 1 Set it up so nothing breaks | 0 setup | LEVEL 0 = baseline contract (HDR/post/fog/lights/ambient/skybox restored to captured originals); URP pipeline HDR switch on, per-camera off at LEVEL 0; dev builds listen for keys 0–9; capture commands + batchmode scene/level flags for PhysicsTestGround, VerticalSlice and WorldShell | Core **verified headless**; capture/render **Unity-unverified (KI-050)** |
| 2 Procedural instancing | 1 | `[a big city avenue]` → Meridian Ruins frontage in WorldShell and PhysicsTestGround; near bevels / round pipes and lamp posts / thin wires / far silhouettes; per-instance tint through `Wayfinder/InstancedLit`; New/Continue forest slice gets 420 pines + 160 outcrops + 240 ground-detail pieces + 96 treeline silhouettes, all terrain-fitted, in four instanced groups clear of routes and POIs; instance/draw counts surface in `StatusLine()` | Placement/count/clearance/determinism/mesh-mapping **verified headless**; shader + Unity scene rendering need on-device visual confirmation |
| 3 PBR textures | 2 | `[brick, concrete, painted metal, asphalt, glass]` kept, plus per-biome Wayfinder terrain surfaces and `[my car]` → `vehicle_paint_hero` with real shut lines, panel-to-panel tone variation, edge wear exposing **binary** metalness and lower-body dirt. Every greybox colour now resolves to a generated PBR surface (tinted, instancing on) instead of Simple Lit; brick 21 cm / paving 40 cm checked against a 2.04×0.92 m door | Generator + catalog + colour→material mapping **verified headless**; generated `.mat` inspection needs an editor run |
| 4 One light that makes sense | 3 | `[dusk, just after sunset]` **not** adopted as a time-of-day change (see deviations). Warm key sun (existing direction kept) + cool sky ambient, procedural skybox assigned and `DynamicGI.UpdateEnvironment()` called so ambient/PMREM comes from the sky, 4-cascade-capable shadows, horizon-coloured distance fog plus an exponential **height** fog term exported as `_WayfinderHeightFog*` globals (see deviations) | Profile/height-fog curve **verified headless**; skybox/fog look unverified without editor |
| 5 Ambient occlusion | 4 | Height-derived AO maps on generated PBR surfaces; GTAO radii 1 m + 15 cm, sky-light-only invariant, soft contact shadow under every rig | `AmbientOcclusionSettings` (12 samples/two radii High, 8/one radius Balanced, 0 BatteryLow) + `AmbientOcclusionController` drive URP's SSAO renderer feature with `DirectLightingStrength = 0`, attached from `ProjectSetup` by `UrpAmbientOcclusionSetup`; `VehicleGroundShadow` fades with chassis height and wheel articulation; AO-only B&W capture command exists. Rules **verified headless**; feature attach/look **Unity-unverified (KI-055/KI-057)** |
| 6 Planar reflections | 5 | `[it has just rained]` → wet-ground ladder puddle 0.05 / damp 0.4 / dry 0.9, Fresnel, wet darkening. Mobile path: realtime ReflectionProbe + wet roughness (mirrored-camera pass = KI-052) | `WetGroundApplication` publishes `_WayfinderWetness`/`_WayfinderPuddleRoughness`/`_WayfinderDampRoughness`/`_WayfinderWetDarken`, `WetGroundMaterials` re-tunes the stock URP Lit ground (smoothness up, albedo down, original restored below LEVEL 5), and the probe now follows the vehicle, re-rendering only past 12 m (High) / 20 m (Balanced). Rules + material restore **verified headless**; wet look unverified (KI-052/KI-057) |
| 7 Emissive bloom | 6 | `[signs, windows, lamps, tail lights, engines]` → lit avenue windows/signs/lamps + vehicle lights; emissives 2 / 10 / 6; nearest-30 real lights with no-pop fade; ≤3 colours (warm amber, signal red, cyan) | `DynamicLightPool` (30 High / 8 Balanced / 0 BatteryLow) is driven by the pooled `DynamicLightRig` over the avenue's lamp heads; `VehicleLightRig` adds HDR head/tail quads (6.5 / 6) plus two non-shadowing forward spots to the hero rig and the three parked fleet chassis. Selection/palette/pool **verified headless**; bloom + lamp look unverified (KI-057) |
| 8 Volumetric light | 7 | Thin mist + lamp cones. 24–32-step half-res ray march is the reference profile; shipped mobile path is soft additive cones (`Wayfinder/SoftCone`) — ray march = KI-053 | Profile/cones type-checked, look unverified |
| 9 Weather and speed | 8 | `[light rain, or dust, snow, leaves]` → rain/dust/snow streaks (3000 High / 1400 Balanced, biome-matched), wheel spray per surface, motion-blur weight rule (car + far stay sharp), camera lag + tiny high-speed shake honouring reduced-motion | `WeatherRules` picks the mode from `WorldHydrology.NearestBiome`; `WeatherStreaks.shader` wraps each streak inside the camera-centred box **in the vertex shader** (instance matrices written once, drift/fall advance per frame — no ISS-008 teleport); `WheelSprayView` recycles 48/24 motes per wheel. Rules/emission/pool **verified headless**; shader + look unverified (KI-051/KI-057), custom motion-blur reprojection still open |
| 10 Color grading | 9 | ACES, exposure −0.35 stops for the hero, teal shadows / amber highlights, saturation ×0.92, vignette, per-frame grain seed, corner chromatic aberration — one final Volume pass — plus a per-LEVEL frame-rate table | `SplitToneGrade` feeds URP's native `ShadowsMidtonesHighlights` (HDRP's `SplitToning` has no URP equivalent), so LEVEL 9 grades the three luminance bands separately; `FidelityBenchmark` + `VisualFidelityBenchmark` walk LEVEL 0-9 (120 frames, 20 warm-up discarded) and write JSON/CSV with average, 1% and 0.1% low. Rules/statistics **verified headless**; the rendered look and every FPS number are still unmeasured (KI-050/KI-057) |

## Phase H1 — the atmosphere pass (2026-12-27)

The Next-Gen Realism Suite's first phase replaced three of the ladder's weakest
approximations. All three are additive: every shader global they publish is
exactly zero below the level that owns them, so LEVEL 0 stays pixel-identical and
the tiers keep their budgets.

| LEVEL | What changed | Where the logic lives |
|---|---|---|
| 5+ | **Sky dome.** `Skybox/Procedural` (one homogeneous medium, no cloud, no stars) is replaced by `Wayfinder/Sky` once the ladder reaches LEVEL 5: an elevation-keyed Rayleigh/Mie gradient, a four-octave cloud plane that scrolls with the weather, a star field that needs both night and a clear sky, and a horizon colour each biome leans (dust-warm canyon, cold highlands, humid wetlands). The sun is a pure function of normalized time of day, so dawn and dusk share the golden band. `AtmosphericSkyView` publishes the globals and owns the material's lifetime; at LEVEL 3–4 the stock procedural skybox still runs, and at LEVEL 0 the captured original comes back | `AtmosphericSkyRules` (engine-free: `SunElevationDeg`, `SunDirection`, `Evaluate`, `CloudCoverageFor`, `StarVisibilityFor`, `FromWeatherMode`), `AtmosphericSkyView`, `Shaders/WayfinderSky.shader` |
| 6+ | **Standing water.** LEVEL 5 keeps the static "it has just rained" wetness; LEVEL 6 adds the integral: depth rises ~10× faster than it dries when rain stops (the hysteresis that makes a shower linger), ripples exist only while rain is falling, and the ground shader refuses water on any surface whose normal is more tilted than 0.92, so cliffs and roofs never turn into mirrors | `PuddleWetnessRules` (`Step`, `PuddleMask`, `SmoothnessFor`, `WetDarkenFor`), `_WayfinderPuddleFill` / `_WayfinderRippleIntensity` consumed by `Wayfinder/GroundLit` |
| 6+ | **Floating matter.** A hard-capped 96-instance pool of pollen, fireflies, canyon grit, highland flakes and city haze, recycled by wrapping inside an 18 m box around the camera — nothing is spawned or destroyed at runtime, and the profile re-checks once a second so dusk arrives without a frame hiccup. Fireflies need a sun at or below 4°; heavy rain has no floating matter at all | `AtmosphereMoteRules` (pool, wrap box, `Hash01`, `For`, `CountFor`), `AtmosphereMotesView` |

Verified headless: 28 `NextGenAtmosphereTests` assert the elevation curve and
colour ladder, weather grading, star and cloud rules, the fill/dry hysteresis and
frame clamping, the slope gate, ripple gating, the wrap box and hash determinism,
plus the LEVEL 0 contract (nothing above zero below LEVEL 5/6) and the pinning of
both shaders. Both shaders also compile in a real Unity `6000.3.26f1` cloud build,
which built the dev APK with **0 shader errors**. **Rendered look unverified** —
same standing rule as every other visual: no claim about how it looks, or what it
costs, until a Moto G45 capture (KI-072).

## Phase H2 — vehicle weight, lamps and the camera suite (2026-12-27)

| LEVEL | What changed | Where the logic lives |
|---|---|---|
| 5+ | **Weight transfer.** The chassis mesh (never the Rigidbody) squats under throttle (≤ +5.5°), dives under braking (≤ −4.5°), rolls with real lateral load (≤ ±6.5°, zero at a standstill) and trembles at idle at 23 Hz, fading to nothing by 10 km/h. Springs, not lerps, so a step input overshoots and settles; a 2H/4H/4L change delivers a decaying kick (low range kicks hardest). Wheel meshes already sync from `WheelCollider.GetWorldPose`, so the suspension visibly travels over ruts | `VehicleVisualDynamicsRules` (engine-free), `VehicleVisualDynamicsView` |
| 4+ | **Reactive lamps.** Tail 0.25 at dusk/night, 1.0 braking; reverse 1.0 in reverse only; hazards 1.5 Hz when engine condition < 0.30 or the winch is pulling; headlights on for dusk/storm/manual. Emissive quads are tinted through a `MaterialPropertyBlock` — no material is ever mutated | `VehicleEffectsRules`, `VehicleEffectsView` |
| 4+ | **Load-driven exhaust.** A 32-puff pooled instanced plume whose rate follows throttle × revs, not a timer: a cold highland idle breathes pale vapour, a damaged engine makes dark diesel smoke that hangs longer | `VehicleEffectsRules.Exhaust`, `VehicleEffectsView` |
| 7+ | Headlights additionally light the volumetric cone (`BeamsOn`; the cones are the LEVEL 7 `Wayfinder/SoftCone` path) | `VehicleEffectsRules.BeamMinimumLevel`, `VolumetricConeView` |

**Cameras** (any level — this is feel, not a visual effect): `C` or the HUD button cycles
*Chase dynamic* (the shipped 5.8 m / 2.4 m / 60°) → *Close cinematic* (3.4 m, 1.35 m, biased down) →
*Hood/bonnet* (mounted 0.35 m forward of the origin, riding the chassis). The speed-FOV curve is now
60° → 72° and flat under reduced motion or photo mode; the spring arm only ever shortens and never
comes closer than 1.2 m; impact shake decays in ~0.3 s and is zero with reduced motion.

## Phase H3 — the living world (2026-12-27)

| LEVEL | What changed | Where the logic lives |
|---|---|---|
| 5+ | **Living ecosystem.** LEVEL 5 adds land animals, fish shoals and species-distinct birds alongside the existing flock: forest deer and red foxes, highland ibex, canyon coyotes, wetland herons standing in 0.05–0.35 m of water, city stray dogs — all pooled (8 mobile / 16 desktop) and instanced, no colliders, no NavMesh, no skinned meshes. A rig inside 36 m is watched, inside 22 m is fled from, and a horn inside 48 m is obeyed even when the animal cannot see the rig; the hop arc is driven by stride phase, so a running deer bounds rather than slides. Fish (14 mobile / 28 desktop) exist only where the hydrology is at least 0.22 m deep, swim 0.10–0.28 m under the surface, and dart away and dive for 4.5 s when the vehicle's wake reaches them. Birds now differ by biome — hawks soar in canyon and highland thermals, crows and songbirds work the forest, waterfowl cross the wetlands, pigeons the city — with per-species glide bias and silhouette scale. LEVEL 0–1 field nothing at all | `WildlifeEcosystemRules` (engine-free: pools, four-state machine, spawn rules, species tables), `WildlifeEcosystemView`, `WildlifeView` (species batches), `PlatformRealismProfile.LandAnimalCap`/`FishSchoolCap` |
| 5+ | **I3.1 sculpted wildlife.** Every body is a lofted low-poly mesh built once at startup — a deer's chest-to-haunch torso with a tucked waist, arched neck and multi-tine antlers; an ibex's compact slab-sided build and swept horns; a fox's low sleek line and three-segment brush; a heron's S-curve neck on stilt legs; a trout's five-ring fusiform body and forked tail. Coat colours are **per-vertex colours** (chestnut back into a cream belly, charcoal legs, ivory antlers), so six species still cost one instanced draw call each — a soft contact disc under every body so nothing floats. A herd reacts in a ripple, not a chorus: each animal carries its own 0.05–0.45 s reaction delay and remembers a honk for 1.2 s, so the nearest whips its head up first. Fish leave an expanding, fading splash ring when they dart or breach; bird silhouettes fly their own orbital tangent and bank 12–24° into the turn instead of facing the camera, and perched birds tuck and pitch nose-up when startled. The only new HUD surface is a 2 s translucent sighting chip, at most once per species per biome visit, inside 32 m | `WildlifeEcosystemRules` (stagger, startle memory, splash rings), `WildlifeSightingRules`, `WildlifeEcosystemView`, `WildlifeView`, `VerticalSliceDriver` |
| 5+ | **Animated water.** `Wayfinder/Water` replaces the flat ford/creek/canal slabs: two procedural wave trains (analytic gradients, no textures), Fresnel sky reflection from the dome's horizon colour, biome body colour (clear teal highlands, murky olive wetlands, muddy canyon wash, slate city canals), a shallow-only shoreline foam band, and an expanding vehicle wake ring. `WaterSurfaceView` swaps each `WaterVolume`'s material and restores it below LEVEL 5 | `WaterSurfaceRules`, `WaterSurfaceView`, `WayfinderWater.shader` |
| 5+ | **Ambient wildlife.** ≤24 pooled instances, no colliders: thermal-circling birds, perched birds that lift when the rig comes inside 22 m or the horn sounds inside 45 m, and wetlands fireflies after dusk. Instanced V-wing silhouettes, flap as an instance-matrix roll, deterministic from one seed | `WildlifeFlock`, `WildlifeView` |
| 5+ | **Visible relics (KI-047).** One pooled beacon per authored relic at its verified coordinate, pulsing amber/cyan, grown as the player approaches and hidden the frame the ledger records the relic as collected | `RelicBeaconRules`, `RelicBeaconView` |
| any | **Horn.** New `horn` slot (shipped clip or dual-tone synth), `H` key and HUD button; the same call startles nearby wildlife. `contract_complete` finally has a consumer: `VehicleAudioView` plays it on the `ContractCompleted` notice (KI-065) | `ProceduralAudio.AirHorn`, `VehicleAudioView`, `VerticalSliceDriver` |

## Phase I1 — the dynamic minimalist HUD (2026-12-27)

| LEVEL | What changed | Where the logic lives |
|---|---|---|
| any | **The HUD gets out of the way.** Above 15 km/h, with the drawer shut, the objective collapsed and no alert, non-essential chrome fades to **0.55** alpha — no toast, no warning. Under 12 km/h, or on any HUD tap, an alert, an open drawer or an expanded objective, it restores to 1.0 in the same frame; the 12–15 band is hysteresis so a rig at 14 km/h cannot strobe. Context pills (Winch, Deliver, Recover, Low fuel, Condition low) sit at alpha 0 and non-raycast until their signal fires, then ease over 180 ms. One collapsible objective pill top-left, the climate badge top-right, the sighting chip **under** the pill, a translucent telemetry strip bottom-centre (speed, two colour-coded micro-bars, drivetrain chip) and one tools drawer (Camera, Horn, Cruise, Photo, Journal, Map, Settings, Pause) bottom-right | `DynamicHudRules` (engine-free: `Evaluate`, `Layout`, `BarTint`, `TouchTargetPixels`), `HudFrame`, `VerticalSliceDriver` (`BuildDynamicHud`, `TickDynamicHud`) |
| any | **The layout is a contract, not a guess.** Every box inside `Screen.safeArea`, no two boxes overlapping, every touch target at least **48 dp** at the real screen density, and `UnobstructedCentreFraction` measured at **≥ 82 %** of the centre viewport while cruising at 2400×1080 and 1600×720 (lower when the objective expands or the drawer opens, which is how the test knows the number is real) | `DynamicHudRulesTests` |

## Phase I2 — a dense forest and a rig made of materials (2026-12-27)

| LEVEL | What changed | Where the logic lives |
|---|---|---|
| 3+ | **Lush, clustered forest.** 3.5× the authored planting inside 65 m on a phone, 6× inside 110 m on a desktop, with a smooth half-band hand-off past the radius instead of a visible ring. Canopy in the middle of each grove, saplings at the edge, shrubs and fern tufts at the roots, fallen logs and boulders around them; an **8 m** clear corridor from every route centreline, a 30° canopy slope limit, bases sunk 0.15–0.30 m into the slope, deterministic per-instance scale and **±8 %** earth-tone tint. No collider is added anywhere: this is instanced geometry | `ForestDensityRules` (engine-free), `ForestGrovePlanner.Plan`, `ForestSceneryView` (per-grove batches, `_InstanceTint`), `PlatformRealismProfile.ForestDensity`/`ForestNearRadius` |
| 3+ | **Authored vehicle surfaces.** Paint metallic 0.35–0.55 / smoothness 0.68–0.82, dulling to matte **0.18** (metallic 0.22) under mud and recovering on a rinse; tyres metallic 0, smoothness 0.12–0.20 and darker wet; cab glass 0.92 tinted; bumpers, rack and exhaust 0.75/0.45. Rain soaks the rig in ~6 s, a ford at once, and it dries over ~30 s. LEVEL 0–2 restore every captured value | `VehicleMaterialRules` (engine-free), `VehicleMaterialBinder` (property blocks only — no material is mutated) |
| 3+ | **One-tap CC0 3D nature models.** `populate_polyhaven_models.py` matches the live catalogue (`/assets?t=models`, `"type": 2`), reads `files/<id>` for the winners only, takes the lowest useful LOD (1k GLB, then `.gltf`/`.obj`), refuses non-CC0 and anything over 12k triangles, pins a SHA-256 and hands the entries to `import_cc0_assets.py`. `.github/workflows/Fetch-CC0-Models.yaml` is the runner that can reach the API; it prints the compare URL and treats a blocked `gh pr create` as a warning | `Tools/Art/populate_polyhaven_models.py`, `Tools/Build/test_polyhaven_models.py`, `Tools/Art/cc0_import_map.json`, `Docs/ASSET_MANIFEST.csv` |

## Phase I4 — the living climate (2026-12-27)

| LEVEL | What changed | Where the logic lives |
|---|---|---|
| 5+ | **Real, moving weather.** One deterministic `ClimateSnapshot` — dominant weather, cloud cover, precipitation, fog, wind speed and direction, ground wetness, sheet lightning and a per-biome temperature — drives the sky (cloud cover/speed, storm darkening, the lightning light), the rain/snow streaks (density, alpha, wind slant), the water chop, the ground's wetness and drying, the wildlife (birds thin out above 0.65 precipitation, fireflies need < 0.25 and a warm night, land animals keep to cover in a storm), the ambient bed, and the HUD badge. Ground wetness evaporates over ~90 s; thunder is low-passed and arrives 1.2–3.5 s after a flash; lightning exists only inside a storm above 0.72 precipitation. Pace: Calm ≈ 18 min, Dynamic ≈ 10 (default), Dramatic ≈ 6 per front cycle, persisted in the v2 save (a file that predates it loads as Dynamic) | `DynamicClimateRules` (engine-free: `Evaluate`, `ClimatePace`, thresholds), `DynamicClimateView`, `AtmosphericSkyView`, `WeatherStreaksView`, `WaterSurfaceView`, `WildlifeEcosystemRules`, `AmbientAudioView`, `ProceduralAudio.Thunder`, `SettingsFile.climatePace` |
| 5+ | **The climate badge and the pace row.** `16°C · Light rain` in the top-right micro-badge, and a **Climate pace** row in Settings; every label is a literal `Loc.Get` key present in both languages (`climate.weather.*`, `settings.climate.*`) | `VerticalSliceDriver` (`RefreshDynamicHud`, `WeatherLabel`, `ClimatePaceName`), `loc_en.json` / `loc_es.json` |

## Deviations from the sheet (and why)

1. **No global dusk/night.** Prompts 4/6/7/10 stack dusk → rain → night →
   rainy-night photo. Wayfinder is a calm daytime exploration driver;
   re-timing the sun would change gameplay readability in every scene.
   LEVEL 3 therefore separates warm key / cool sky at the *existing* sun
   direction, and night values exist only as emissive/probe parameters.
   "Where things stand" (prompt 1) wins over `[dusk]`.
2. **Mobile caps.** The sheet prices a desktop GPU. Half-resolution second
   renders and 28-step ray marching are *profiled* at LEVEL 5/7 but the
   driver caps/scales them by tier, and captures on the Moto G45-class
   target remain to be measured (KI-050). Nothing here promises 60 fps.
3. **Mobile equivalents where the desktop pass is unverifiable blind:**
   planar RT → realtime probe (KI-052), ray march → cones (KI-053),
   custom GTAO → URP's SSAO renderer feature, sky-light-only (KI-055),
   per-pixel reprojection blur → URP MotionBlur if present (KI-051).
   Split-toning is no longer an equivalent but the real pass: URP has no
   `SplitToning`, and its native `ShadowsMidtonesHighlights` component
   tints shadows/midtones/highlights separately (KI-054).
4. **Per-instance tint / bevelled near geometry** now land in
   `Wayfinder/InstancedLit` (a small forward-lit surface with an instanced
   `_InstanceTint`) and in `VisualMeshFactory.RoundedUnitBox` /
   `UnitCylinder` / `UnitStrip`. If that shader is missing, the view falls
   back to stock URP Lit, logs once, and drops the tint instead of failing.
6. **Height fog is per-shader, not per-screen.** URP's `RenderSettings` fog
   is one homogeneous medium, so valleys cannot haze differently from ridges.
   `HeightFogParams` (engine-free, unit-tested) is exported as global shader
   properties and applied by Wayfinder's own shaders; generated PBR surfaces
   (stock URP Lit) keep the distance fog only. The full-screen height-haze
   pass ships with the LEVEL 7 volumetric renderer feature (KI-053).
7. **Panel shut lines are drawn at texel resolution.** A 2 m tile at 256
   texels is 7.8 mm per texel, so a real 4 mm panel gap becomes one texel of
   grime — honest about the mobile budget instead of fake-thin lines that
   alias.
5. **Rotation variance:** avenue parts align to the street (that is how
   real streets are built — the sheet's own rule), with a seeded ±0.4°
   per-building jitter. Free scatter (trees/rocks) already varies yaw
   fully via the existing `ScatterPlacer`.

## Evidence protocol (the sheet's closing ritual, made repeatable)

Every prompt ends with: screenshot the same moment at old and new LEVEL,
look at both yourself, strengthen if a stranger couldn't tell in half a
second, fix anything else that changed, show both. Here that is:

```bash
# 1. In Unity: Tools > Wayfinder > Setup Project, then open PhysicsTestGround.
#    Setup generates PBR maps/materials and includes them in the built scenes.
# 2. Tools > Wayfinder > Capture > LEVEL 0 vs LEVEL 9   (also 0v1 / 0v3 / 0v6)
#    -> Docs/evidence/visual-captures/physics-ground-level{0,9}.png + .json
#    Same menu has VerticalSlice and WorldShell pairs, because New/Continue
#    loads VerticalSlice — the desktop proving ground is not the game.
#    Batchmode equivalent (no -nographics; needs a graphics device):
#    Unity -batchmode -executeMethod \
#      Wayfinder.Editor.VisualCaptureCommands.CaptureComparisonBatch \
#      -wayfinderCaptureScene VerticalSlice -wayfinderCaptureLevels 0,9 \
#      -wayfinderCaptureOut Docs/evidence/visual-captures
#    (nothing is moved; the gameplay fingerprint must match before/after)
# 3. Compare + side-by-side:
python3 Tools/Build/compare_screenshots.py \
  Docs/evidence/visual-captures/physics-ground-level0.png \
  Docs/evidence/visual-captures/physics-ground-level9.png \
  --manifest-a Docs/evidence/visual-captures/physics-ground-level0.json \
  --manifest-b Docs/evidence/visual-captures/physics-ground-level9.json \
  --out-side-by-side Docs/evidence/visual-captures/side-by-side.png
# 4. Look at both. For LEVEL 9, list the five biggest differences vs a real
#    photo of the equivalent Wayfinder moment (wetland track after rain is
#    the honest reference, not a city street), fix them one at a time.
# 5. Record profiler frame time per LEVEL on the target device — the
#    profile's cost weights are not a substitute.
```

Headless evidence generated this batch (no Unity needed):
`Docs/evidence/visual-fidelity-2026-12-26/` — brick PBR sheet
(albedo | normal | roughness | AO, all derived from one heightfield by the
C# generator) and the avenue top-down (**1,971 instances in 25 draw
groups/batches** for the 800 m evidence avenue; detailed frontage near the
anchor, dim silhouettes far away). Regenerate with
`WAYFINDER_VISUAL_SNAPSHOT_DIR=… python3 Tools/Build/headless_cs.py test`
then `python3 Tools/Validation/rgba_to_png.py <dir> --scale 2`
(see `VisualFidelityTests.EvidenceSnapshots_…`).

## File map

| File | Role |
|---|---|
| `Scripts/Presentation/VisualFidelity/VisualFidelityLevel.cs` | LEVEL ladder, cumulative features, tier caps, seeded constants |
| `…/VisualFidelityProfile.cs` | Per-LEVEL parameter table (the sheet's numbers) + validation + motion/grain rules |
| `…/ProceduralInstancePlan.cs` | Prompt 2: seeded avenue plan (parts, LOD, clearance, counts/draw groups) |
| `…/PbrMaterialSet.cs` | Prompt 3: catalog + heightfield → albedo/normal/roughness/AO generator |
| `…/DynamicLightingAndWetGround.cs` | Prompts 6–7: emissive constants, nearest-30 selection, wet ladder, Fresnel |
| `…/VisualCaptureCompare.cs` | Prompts 1/10: frame-diff metrics, gameplay fingerprint, pair contract |
| `…/VisualFidelityDriver.cs` | Unity: keys 0–9, URP Volume/HDR/fog/lights/probe/weather/camera-weight application |
| `…/InstancedScatterView.cs` | Unity: plan → `DrawMeshInstanced` batches (no colliders) |
| `…/ForestSceneryPlan.cs` + `…/ForestSceneryView.cs` | LEVEL 1: deterministic dressing for the actual New/Continue slice, clear of routes and gameplay sites |
| `…/VolumetricConeView.cs` + `Assets/Wayfinder/Shaders/SoftCone.shader` | LEVEL 7 soft cones |
| `…/AmbientOcclusionSettings.cs` + `…/AmbientOcclusionController.cs` + `.../VehicleGroundShadow.cs` | Prompt 5: tiered AO numbers, URP SSAO feature toggle, contact shadow |
| `…/WetGroundApplication.cs` + `…/WetGroundMaterials.cs` | Prompt 6: wet-ground numbers, globals, stock-Lit ground re-tune with restore |
| `…/DynamicLightPool.cs` + `…/DynamicLightRig.cs` + `.../VehicleLightRig.cs` | Prompt 7: pooled nearest-30 lights, HDR vehicle lamps |
| `…/WeatherAndSprayRules.cs` + `…/WeatherStreaksView.cs` + `Assets/Wayfinder/Shaders/WeatherStreaks.shader` + `…/WheelSprayView.cs` | Prompt 9: biome weather, GPU streak field, pooled wheel spray |
| `…/SplitToneGrade.cs` + `…/FidelityBenchmark.cs` + `…/VisualFidelityBenchmark.cs` | Prompt 10: split-tone grade numbers, FPS statistics, per-LEVEL benchmark harness |
| `Scripts/Editor/UrpAmbientOcclusionSetup.cs` + `Scripts/Editor/VisualFidelityBenchmarkCommands.cs` | Prompt 5/10: attach SSAO to the renderer asset, benchmark menu items |
| `Scripts/Editor/VisualCaptureCommands.cs` | Editor capture pairs + manifests |
| `Scripts/Editor/PbrMaterialBuilder.cs` | Editor: builds LEVEL 2 textures/materials into `Generated/PbrMaterials/` before scene generation |
| `Scripts/Platform/WorldStreamer.cs` | Assigns the matching generated PBR terrain material to each biome's streamed chunks |
| `Content/visual_materials.json` | LEVEL 2 catalog (single source with the C# catalog; parity-tested) |
| `Tools/Build/compare_screenshots.py` (+ `test_visual_screenshots.py`) | Pair validation, visibility metrics, side-by-side |
| `Tools/Validation/validate_content.py` (`check_visual_materials`) | CI gate for the JSON catalog's sheet rules |

## Verification status

- **Verified headlessly (Phase B2, 2026-12-27):** every prompt 5-10 rule is
  engine-free and asserted — AO tier/sample/radius/contact-shadow falloff,
  wet-ground monotonicity (never brightens, puddles glossier than damp),
  light-pool budget and dense slot assignment, biome weather + spray
  emission/lifetime, split-tone band values, and the benchmark statistics
  (average, 1% and 0.1% low — the tail counting bug KI-058 was found by that
  test). `headless_cs.py all` = 0 errors / 366 tests; `unity_type_check.py` =
  12 assemblies, 0 errors/0 warnings. **Nothing rendered has been measured.**
- **Cloud-build fixes:** the 2026-12-29 Android build found one real compile
  error that no headless gate could (KI-059: `ShadowsMidtonesHighlights`'s band
  limits are `MinFloatParameter`, not `ClampedFloatParameter`); the stub was
  wrong, the driver now matches URP 17. Stub shape is the one thing gate 6
  cannot self-check.
- **Verified headlessly (Phase A/B1 batch):** pure assemblies compile at warning
  level 4 / C# 9 with a .NET Standard 2.1 profile check; 28 new
  `VisualFidelityTests` pass (LEVEL 0 baseline contract, profile numbers
  and tier caps, avenue determinism/counts/clearance/LOD, PBR alignment +
  ranges + seed behaviour, JSON⇄C# parity, light selection, wet ladder,
  capture contract); `validate_content.py` gates the JSON; the screenshot
  tool has 8 unit tests; the full headless suite (compile + tests +
  profile + syntax) and the 12-assembly Unity-API type check pass.
- **Phase A runtime hardening:** generated URP renderers now use the
  package's populated post-process data, gameplay cameras receive URP camera
  data, PBR maps bind to URP Lit's actual texture properties with mobile
  import overrides, and periodic brick joints wrap across both tile edges.
  Capture rendering also forces the instanced scenery/weather draw hooks
  before rendering. These changes are headless/type-checked only; they have
  not yet been exercised by a Unity Editor or device build.
- **Phase B1 (PR #43):** prompt 1's capture tooling now covers all three
  scenes and reads batchmode scene/level/output flags; prompt 2's LOD meshes,
  per-instance tint and 3-layer forest (with terrain height queries) are in;
  prompt 3 replaces every flat colour in the generated scenes with a tinted
  generated PBR material and gives the hero body real panel gaps, panel tone
  variation and binary-metalness edge wear; prompt 4 assigns a procedural
  skybox + `DynamicGI.UpdateEnvironment()` and exports the height-fog medium.
  New headless evidence: `InstanceMeshCatalog` mapping (every part/LOD/bevel
  combination), batch-key round trip, forest height-fit + layer counts, hero
  seam/wear/metalness binarity, and the height-fog curve (levels off below 3,
  monotonic in distance, valley hazier than ridge, hero-contrast clamp).
- **Implemented, syntax/type-checked only:** everything that needs the
  Unity editor — default tier-capped LEVEL 9 request, `VisualFidelityDriver`,
  gameplay city instancing, cones/shader, capture rendering, generated PBR
  terrain/vehicle materials, and `ProjectSetup`/`SceneBuilder` wiring. No
  editor run happened in this batch, so **no LEVEL screenshot, frame rate,
  or on-device visual claim exists yet** (KI-050). The first editor session
  should run the evidence protocol above and attach the pair.

## Phase I5 + J1 additions (2026-12-27) — the shader contract at LEVEL 3+ and 5+

Every global below is written from exactly one place and read by exactly one shader; none of them exists below
the LEVEL named, and all of them are skipped on `BatteryLow`.

| Global | Written by | Read by | LEVEL |
|---|---|---|---|
| `_WayfinderGroundMacro` | `VisualFidelityDriver.ApplyWind` | `Wayfinder/GroundLit` (anti-tiling macro noise) | 3+ |
| `_WayfinderRockColor` | `VisualFidelityDriver.ApplyWind` (from biome) | `Wayfinder/GroundLit` (slope→granite blend, `normalY` 0.72→0.55) | 3+ |
| `_WayfinderCloudShadow`, `_WayfinderCloudShadowOffset` | `DynamicClimateView.Publish` | `Wayfinder/GroundLit` (sun term only — never the sky) | 5+ |
| `_WayfinderWindVec` | `DynamicClimateView.Publish` / `ApplyWind` fallback | `Wayfinder/InstancedLit` (world-space sway, xy dir·speed, z gust, w sway/m) | 3+ |
| `_WayfinderFoliageBacklit`, `_WayfinderFoliageGlowColor` | `VisualFidelityDriver.ApplyWind` | `Wayfinder/InstancedLit` (foliage rim only; bark/rock/coat stay matte) | 5+ |
| `_WayfinderFogZenithColor`, `HorizonColor`, `SunColor`, `SunDirection` | `AtmosphericSkyView` | `WayfinderHeightFog.hlsl` → `WayfinderFogColorAt()` (Rayleigh aerial perspective) | 3+ |
| `_WayfinderSkyZenith` | `WaterSurfaceView` | `Wayfinder/Water` (Schlick Fresnel, F0 0.02, three-ring wake) | 5+ |
| *(fish splash rings)* | `WildlifeEcosystemView` draws them as instanced transparent quads, not shader globals | — | 5+ |

**Legacy path preserved.** The LEVEL 2–4 instanced shader path keeps its vertex-colour `any(input.color.rgb)` guard and
its object-space wind; the world-space sway and the backlit rim only compile into the LEVEL 5+ branch, so a LEVEL 0/1
frame is byte-for-byte the frame it was before this pass.

**Other gates added this pass.** Roadside props (marker posts, cairns, deadwood) start at LEVEL 3, 34 m apart on a phone
and 22 m on a desktop, 9–15 m off the centreline and never inside the 8 m corridor. Biome thinning of the grove
(wetlands 0.85, highlands 0.72 with 1.6× boulders, city 0.35) is density only, never geometry. Exhaust condensation
needs both LEVEL 5+ and a climate temperature below **5 °C**; headlight beam scatter needs LEVEL 7+ and wet or misty
air. Wildlife weather harmony is allowed to *reduce* the flock to 35 % in a storm but never to zero — only fireflies
go to zero, and only when the rain is above 0.35 or the wind above 7.5 m/s.

## Phase I6 + J2 additions (2026-12-27) — prints, cameras, pages

- **Tyre prints are per material.** `TireTrackRules.ClassFor` maps every deformable surface to one of four print
  classes; the buffer stamps class, width and length per mark; the view draws one instanced batch per class present
  (usually one, never more than four). Hard ground — asphalt, rock, ice — still prints nothing at any LEVEL, and
  LEVEL 0/1 still draw no tracks at all (capacity 0).
- **Camera changes travel for 0.45 s.** `CameraModeRules.TransitionWeight` is a smoothstep from the pose the player was
  looking at to the pose they asked for; reduced motion and photo mode switch in the same frame. Nothing else about the
  three modes changed: the same distances, FOV curves, spring-arm pull-in and impact shake.
- **Every page shares one geometry.** `UiScreenRules` gives a header band (10 %), a body band split into one or two
  columns (2.5 % gap, ≥ 30 % minimum column) and a footer band (12 %), inset 3.5 % from the safe area. Actions are laid
  out at most three at a time and never below 48 dp. The desktop hint strip is pinned below the HUD floor (0.26) and is
  proved against the live HUD layout in tests, not against remembered fractions.

- **High contrast (Settings → High contrast) is part of the theme, not a special case.** The whole UI reads the same
  palette with a high-contrast variant: panel alpha 0.96, white ink, amber #FFC04D, lifted sage/clay and a 0.28 hairline.
  Contrast is scored over a backdrop ladder (shade 0.02, mid 0.60, snow 0.90) at its worst, so a card over snow is measured
  rather than assumed. The default palette's clay line falls to 2.9:1 over snow; the high-contrast one holds 4.9:1.
