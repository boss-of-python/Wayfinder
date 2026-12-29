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
| 5 Ambient occlusion | 4 | Height-derived AO maps on generated PBR surfaces; GTAO radii 1 m + 15 cm, sky-light-only invariant, contact-shadow radius | Texture AO is assigned to URP Lit materials; screen-space GTAO pass remains **KI-055** (depth texture is enabled; renderer-feature wiring pending) |
| 6 Planar reflections | 5 | `[it has just rained]` → wet-ground ladder puddle 0.05 / damp 0.4 / dry 0.9, Fresnel, wet darkening. Mobile path: realtime ReflectionProbe + wet roughness (mirrored-camera pass = KI-052) | Rules **verified**; probe path type-checked, look unverified |
| 7 Emissive bloom | 6 | `[signs, windows, lamps, tail lights, engines]` → lit avenue windows/signs/lamps + vehicle lights; emissives 2 / 10 / 6; nearest-30 real lights with no-pop fade; ≤3 colours (warm amber, signal red, cyan) | Selection/palette **verified**; bloom volume wiring type-checked, look unverified |
| 8 Volumetric light | 7 | Thin mist + lamp cones. 24–32-step half-res ray march is the reference profile; shipped mobile path is soft additive cones (`Wayfinder/SoftCone`) — ray march = KI-053 | Profile/cones type-checked, look unverified |
| 9 Weather and speed | 8 | `[light rain, or dust, snow, leaves]` → rain streaks (3000 seeded instances wrapping a 44 m box around the camera, leaning with speed); motion-blur weight rule (car + far stay sharp); camera lag + tiny high-speed shake, honouring reduced-motion | Weight/shake rules **verified**; URP MotionBlur added by reflection when present, custom reprojection = KI-051 |
| 10 Color grading | 9 | ACES, exposure −0.35 stops for the hero, teal shadows / amber highlights (approximated, KI-054), saturation ×0.92, vignette, per-frame grain seed, corner chromatic aberration — one final Volume pass | Profile **verified**; look unverified without editor captures |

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
   custom GTAO → depth-texture + profile pending SSAO wiring (KI-055),
   per-pixel reprojection blur → URP MotionBlur if present (KI-051),
   split-tone grade → warm-neutral filter approximation (KI-054).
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
| `Scripts/Editor/VisualCaptureCommands.cs` | Editor capture pairs + manifests |
| `Scripts/Editor/PbrMaterialBuilder.cs` | Editor: builds LEVEL 2 textures/materials into `Generated/PbrMaterials/` before scene generation |
| `Scripts/Platform/WorldStreamer.cs` | Assigns the matching generated PBR terrain material to each biome's streamed chunks |
| `Content/visual_materials.json` | LEVEL 2 catalog (single source with the C# catalog; parity-tested) |
| `Tools/Build/compare_screenshots.py` (+ `test_visual_screenshots.py`) | Pair validation, visibility metrics, side-by-side |
| `Tools/Validation/validate_content.py` (`check_visual_materials`) | CI gate for the JSON catalog's sheet rules |

## Verification status

- **Verified headlessly (this batch):** pure assemblies compile at warning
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
