# Master Issues & Visual Upgrade Spec — audit against the code

Source: `Wayfinder Master Issues And Visual Upgrade Spec.txt` (audited commit 369840f). The spec defines
**39 items, ISS-001 … ISS-039**. (Earlier notes referred to "52"; the spec never defines ISS-040 … ISS-052.)

Status legend:
- **Done** — the behaviour the spec asks for exists in code and has a headless test or a source guard. Unity
  runtime/look is still unverified unless stated (KI-050/KI-057).
- **Partial** — part of the requirement is in code; the rest is named in the row.
- **Open** — needs the Unity editor, a physical device, an owner decision or an owner credential.

| ID | Severity | Status | Evidence in code / what remains |
|---|---|---|---|
| ISS-001 | P0 | Done | `ProjectSetup.EnsurePostProcessData` populates uber/bloom shaders from the URP package; `ProjectSetupTests` asserts non-null. |
| ISS-002 | P0 | Done | `SceneBuilder` adds `UniversalAdditionalCameraData`; driver reads and sets `renderPostProcessing`/`requiresDepthTexture`. |
| ISS-003 | P0 | Done | `enableInstancing` set in `PbrMaterialBuilder`, `SceneBuilder`, `VolumetricConeView`, `WeatherStreaksView`, `ShaderGuard`; `DrawBatches` guards and logs. |
| ISS-004 | P0 | Done | `_BumpMap`/`_BumpScale`, `_SmoothnessTextureChannel = 0`, `_METALLICSPECGLOSSMAP`, `_OCCLUSIONMAP` and `_OcclusionStrength` set in `PbrMaterialBuilder`. |
| ISS-005 | P0 | Done | PNG encode → `ImportAsset` → `TextureImporter` (mipmaps, aniso 8, NormalMap type, Android/iPhone ASTC overrides). |
| ISS-006 | P0 | Done | `float3 worldPos`; `SampleSceneDepth` soft fade; `UNITY_INSTANCING_BUFFER` per-instance props. Shader compile on all four APIs is Unity-unverified. |
| ISS-007 | P0 | Done | Driver writes `UniversalRenderPipelineAsset.shadowCascadeCount`/`shadowDistance` and restores the captured originals. |
| ISS-008 | P0 | Done | `WeatherStreaksView` uses a transparent material; `_weatherTime += Time.deltaTime`; no `lean × t` teleport remains; GPU instanced. |
| ISS-009 | P1 | Done | Capture renders to an sRGB `ARGB32` target; `RenderImmediate(cam)` hooks on scatter, forest, cones and driver. |
| ISS-010 | P1 | Done | Blur wraps toroidally; sand ripple is an exact integer cycle; texel-centre sampling. Seam guard: `IssueAuditGuardTests.EveryCataloguedHeightfieldTilesWithoutAVisibleSeam` (added this pass). |
| ISS-011 | P1 | Done | `[DefaultExecutionOrder(200)]` on the driver; `reducedCameraMotion` zeroes shake amplitude and is pushed from `VerticalSliceDriver`. |
| ISS-012 | P1 | Partial | Dev/editor digit keys on; VerticalSlice and WorldShell capture commands exist. **Open:** a real LEVEL 0 baseline PNG + JSON needs the Unity editor. |
| ISS-013 | P1 | Partial | Rounded box mesh, per-instance tint via `SetVectorArray`, instance and draw counts exposed. LOD silhouettes are not visually verified. |
| ISS-014 | P1 | Done | `ForestSceneryPlanner` takes `sampleHeightY`; near, mid and treeline layers; `GroundHeightAt` wired in the view. |
| ISS-015 | P1 | Done | Every greybox `Material(Color)` call (streamer props, winch anchor, tyres, wheels, cargo, fleet showcase) builds a URP Lit material from a catalogued PBR id. The colour→id mapping is the pure rule `Scripts/Presentation/VisualFidelity/GreyboxPbrRules.cs` (`IdForGreybox`), which `SceneBuilder.PbrIdForColor` delegates to. **Fixed in the classification pass:** (1) dark tyre/wheel grey (`.11/.12/.13`, `.10/.11/.12`) now resolves to the new catalogue entry `rubber_tyre` (metalness 0, roughness 0.80 dry / 0.60 wet) instead of `painted_metal` (metalness 1.0); (2) warm yellow `(.80,.70,.20)` now resolves to `sand_dune` because the sand rule runs before the brownish rule and requires g ≥ 0.8·r, so cargo brown `(.62,.49,.28)` stays `dirt_trail`. The catalogue row is mirrored in `Content/visual_materials.json` (checked by `VisualFidelityTests.VisualMaterialsJson_MatchesCatalogExactly`) and classed as `SurfaceKind.Road` in `SurfaceTextureRules.KindOf`, with albedo 0.034 so it sits inside the Road range. Guards: `Tests/EditMode/Iss015GreyboxPbrTests.cs` (216-colour grid, the tyre and sand cases, NaN/out-of-range inputs, `PbrCatalog.Validate`, source routing, rubber non-metallic and matte). |
| ISS-016 | P1 | Done | `Skybox/Procedural` material, `DynamicGI.UpdateEnvironment()`, exponential `HeightFog` with horizon colour (LEVEL 3+). |
| ISS-017 | P1 | Done | `UrpAmbientOcclusionSetup` attaches SSAO to `WayfinderRenderer`; `AmbientOcclusionController` sets `DirectLightingStrength = 0`; `VehicleGroundShadow` under each rig. Look is Unity-unverified (KI-057). |
| ISS-018 | P1 | Partial | `WetGroundApplication` drives `_WayfinderWetness` and probe refresh; ripple normals in `WayfinderGroundLit`. **Open:** the High-tier planar reflection pass (mirrored camera) is not implemented. |
| ISS-019 | P1 | Done | `DynamicLightRig` + `DynamicLightPool` + `DynamicLightSelection` (tier-capped); `VehicleLightRig` has real `Light` spots and emissive tail/headlight materials. **Fixed this pass:** emissive windows, lamps and tail lights are gated to LEVEL 6+ (`VisualFidelityProfile.EmissivesEnabledAt`, `InstancedScatterView.SetEmissivesEnabled`). |
| ISS-020 | P1 | Partial | Depth-softened `SoftCone` ✓; `_matrices = new Matrix4x4[64]` (no per-frame allocation) ✓. **Open:** the half-resolution 24–32 step ray-march render feature is not implemented. |
| ISS-021 | P1 | Partial | GPU rain ✓ (ISS-008); puddle ripples in `WayfinderGroundLit` ✓; wheel spray `WheelSprayView` ✓. **Open:** motion blur. `MotionBlurSamples` is computed in `VisualFidelityProfile` but nothing applies it; URP's `CameraAndObjects` mode would also blur the hero car, so the hero-mask pass is needed first. |
| ISS-022 | P1 | Partial | `ShadowsMidtonesHighlights` used as URP's split-tone equivalent (the spec's `SplitToning` is HDRP-only); `VisualFidelityBenchmark` harness exists. **Open:** measured FPS table and the real-photo loop (device). |
| ISS-023 | P1 | Open | Vehicle COM, WheelCollider curves and winch pull need PlayMode tuning in Unity PhysX. |
| ISS-024 | P1 | Open | `com.unity.addressables` is pinned, but zero C# files reference it. **Owner decision:** wire it, or record a deviation in `DECISIONS.md` and remove the package. Not changed without that decision. |
| ISS-025 | P2 | Open | VerticalSlice still flat greybox; baked terrain integration needs the editor. |
| ISS-026 | P2 | Partial | Return-fuel estimate uses the road route when one exists: `ExplorationMap.cs` sets `ReturnUsesRoad` and uses `route.Meters` (`RoutePlanner.Plan`). Tests: `MapPathingAndPauseTests.RoutePlanner_UsesTheAuthoredNetworkWhenItIsTheSensibleChoice` (road metres = driven metres) and `ExplorationMapTests.ScreenModel_ReturnEstimate_Route_Selection_S13_4` (off-road `× 1.3` branch). **Open:** no test drives the on-road branch through `MapScreenModel`, so the road-vs-fallback selection is unverified end to end. |
| ISS-027 | P2 | Open | Touch/map/modal UI requires PlayMode and Moto G45 playtest. |
| ISS-028 | P2 | Done | `CampaignSession.DepositAtCamp` checks `IsWithinDepositRange` and returns `TooFarAway`; covered by `CampaignSessionTests` and `CampaignCampStorageTests`. |
| ISS-029 | P2 | Open | Per-biome scatter statistics need a WorldBaker run in the Unity editor. |
| ISS-030 | P1 | Partial | `ProceduralAudio`, `VehicleAudioView`, `AmbientAudioView`; 8 CC0 `.ogg` clips in `Resources/Audio` with manifest rows. **Open:** on-device mixer attenuation check. |
| ISS-031 | P1 | Open | `Docs/ASSET_MANIFEST.csv` still has 18 rows that mention "placeholder". Needs final licensed art (and CC0 downloads, blocked here). |
| ISS-032 | P2 | Partial | Runtime strings go through `Loc.Get` JSON keys with English fallbacks. **Open:** Unity Localization String Tables are not created (`com.unity.localization` unused). |
| ISS-033 | P2 | Partial | `AccessibilityRules`, `ScreenReaderBridge`, `AccessibleControl.Apply` on HUD buttons; 48 dp touch rule tested. **Open:** contrast and TalkBack checks on device. |
| ISS-034 | P1 | Open | Zero `.meta` files, no `Packages/packages-lock.json`, `ProjectSettings.asset` not committed. Needs a Unity "Setup Project" run and commit. |
| ISS-035 | P1 | Open | Cloud APK rebuild and Moto G45 smoke test not yet run for the Dec 2026 visual code. |
| ISS-036 | P2 | Open | Device FPS, memory, thermal and airplane-mode soak. |
| ISS-037 | P2 | Open | Signed AAB needs owner keystore; iOS IPA needs macOS/Xcode. |
| ISS-038 | P3 | Open | Library cache warming needs a green Unity build first. |
| ISS-039 | P3 | Partial | **Fixed:** KNOWN_ISSUES KI-046 and KI-048 rows read Resolved; README EditMode count synced to the current run (977). **Open:** `Docs/IMPLEMENTATION_STATUS.md` and the remaining summary tables have not been fully re-synced. The 405/405 line in that file is a dated milestone and is left as written. |

## Totals

- **Done:** 17 (ISS-001–011, 014, 015, 016, 017, 019, 028)
- **Partial:** 11 (ISS-012, 013, 018, 020, 021, 022, 026, 030, 032, 033, 039)
- **Open:** 11 (ISS-023, 024, 025, 027, 029, 031, 034, 035, 036, 037, 038)

## Gated on a physical Moto G45 / iOS device or the Unity editor

ISS-012 (LEVEL 0 baseline capture), 013 (LOD look), 018 (planar pass, not built), 020 (ray-march, not built),
021 (motion blur, not built), 022 (FPS table, photo loop), 023 (PhysX calibration), 025, 027, 029, 033, 035,
036, 038. The "Unity-unverified" notes above apply to every Done item that compiles only against stubs.

## Gated on external CC0 downloads or owner action

- CC0 downloads (Poly Haven, ambientCG, Kenney hosts): blocked by SSL errors in the build sandbox.
- ISS-024 (Addressables decision), ISS-031 (final licensed art), ISS-034 (Unity setup and commit),
  ISS-037 (owner keystore, Apple hardware), ISS-035 (CI dispatch).
