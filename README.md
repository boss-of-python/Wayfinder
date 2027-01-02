# Wayfinder: The Quiet Frontier

A single-player, offline-first exploration-driving game for Android and iOS —
Unity 6.3 LTS · C# · URP · **no ads, no in-app purchases, no accounts, no backend**.

> “You can see a place on the horizon, work out how to reach it, and bring back something worth remembering.”

## What is in this repository

| Path | Contents |
|---|---|
| `Wayfinder_Production_Blueprint.txt` | Authoritative product specification (v1.0, 14 Oct 2026) |
| `AI_IMPLEMENTATION_HANDOFF.txt` | AI implementation protocol this repo follows |
| `Assets/Wayfinder/` | Unity project source: scripts, tests, content JSON, input actions |
| `Docs/` | Implementation status, decisions, known issues, evidence, build & run, requirement map, asset manifest |
| `Tools/` | Headless validators, economy simulator, content generator, build scripts, toolchain pin |

Read **`Docs/BUILD_AND_RUN.md`** first — it states exactly what is verified today versus what
requires a Unity editor on your machine.

For Android publication, see **[Google Play publishing & status](Docs/PLAY_STORE_PUBLISHING.md)**
(reviewed 15 Oct 2026), including the full Google Docs owner guide. **Not store-ready yet:**
runtime integration, Unity/device gates, final assets and signed AAB packaging remain unfinished.

## Current state (honest summary)

- **Visual-fidelity LEVEL ladder (26 Dec 2026, D-050):** the owner's
  "10 Prompts for a Realistic Game" adapted to Unity/URP as a cumulative,
  seeded LEVEL 0–9 system (instancing → PBR → sun/sky → AO → wet
  reflections → emissive bloom → volumetrics → weather/motion → ACES grade),
  tier-capped for phones. **LEVEL 0 (today's look) is the shipped default
  everywhere**; the pure core is headless-verified and the Unity driver,
  capture tooling and PBR builder are type-checked only until the first
  editor capture session (KI-050). See
  **[Visual-fidelity levels](Docs/VISUAL_FIDELITY_LEVELS.md)**.

- The complete release-scope **content catalog** is authored and machine-validated:
  100 landmarks · 200 caches · 20 main missions (Q01–Q20) · 30 optional contracts + 5 job
  templates · 4 vehicles · 20 research tiers (Σ 32,200 Salvage) · 10 camps · 5 garages ·
  25 relics · 11 surfaces · crafting recipes · quality tiers.
- The **game systems** are implemented in C# and composed by a per-slot campaign session: vehicle physics (WheelCollider, powertrain,
  surfaces, fuel, damage, water/mud, winch, recovery), world pipeline (deterministic hash/PRNG,
  heightfield, chunk seams, route graph, streaming state machine), progression (inventory,
  economy ledger, idempotent transactions, missions, discovery/map, research), atomic
  save/backup/migration, input (touch/joystick/tilt/controller/desktop), accessibility settings,
  UI view models, lifecycle safety, editor tooling and build scripts.
- **Audio, language and accessibility masks (Phase D, 2026-12-27):** bus-routed audio with
  telemetry-driven engine/tyre/impact/winch voices and biome/rain ambience — all synthesised at run
  time, i.e. **placeholders, not sound design** (KI-065); shipped string tables driving every HUD, map,
  title and settings string through `Loc` with the old literal as fallback — English plus **an
  unreviewed machine-authored Spanish table** so the language pipeline is proven end to end, with a
  settings row that cycles only the tables the build actually ships (KI-066); and a
  48 dp / WCAG-contrast / labelled-control accessibility layer whose labels **are not spoken yet** —
  Unity has no native TalkBack/VoiceOver bridge (KI-064). None of the three claims more than it is.
- **Verified evidence (ran in this repo):** content validation, 35 formula/invariant checks
  (including terrain seam agreement ≤ 1 mm and the §5.1 fuel example), economy simulation with
  no deadlocks and no arbitrage. See `Docs/EVIDENCE_M0.md`.
- **Verified without Unity (headless C#):** every non-Unity assembly (Core, Simulation, World,
  Progression, Persistence, Campaign, Platform glue) and every Unity-dependent assembly through a
  stub type-check compile with a real Roslyn C# 9 compiler at warning level 4, pass a .NET
  Standard 2.1 API-profile check, and **all 967 EditMode NUnit tests pass** (188 at the 15 Oct
  batches, 366 after the visual ladder, 405 after Phase D + the language pipeline, 937 after the photoreal and master-spec audit passes, 961 after the lifelike-wildlife pass, 967 after the ISS-015 pass) (`python3 Tools/Build/headless_cs.py all`; raw artifacts in
  `Docs/evidence/headless-cs/`, write-ups in `Docs/EVIDENCE_CS_HEADLESS.md` and
  `Docs/UNITY_HANDOFF.md`). `python3 Tools/Build/unity_type_check.py` type-checks all **12
  assemblies** against hand-written Unity/URP stubs. Running the tests found and fixed a
  save-checksum bug that would have blocked every save (KI-013), a water-stall re-drain (KI-014),
  an inventory stack bug (KI-015), the URP stub drift behind KI-059 and the shader-stripping bug
  KI-060.
- **Verified by real Unity cloud builds (2026-12-29):** Unity **6000.3.26f1** on a GitHub-hosted
  runner compiles **all 12 assemblies**, runs `ProjectSetup.Setup` cleanly (scenes, URP pipeline,
  renderer features, always-included shaders) and produces the development APK —
  `Builds/Android/Wayfinder-dev.apk`, **55,882,493 bytes** on run `52532730155`. That is the first
  green end-to-end build; the two fixes that got it there were the URP stub drift behind KI-059
  and the shader-stripping bug KI-060. Evidence: `Docs/evidence/cloud-build-2026-10-15/` for the
  first compile-only run, the run links below for the APK.
- **Not yet verified (state honestly):** no one has *installed and played* that APK. Device
  behaviour, touch feel, thermal performance, every frame rate, and how any visual-fidelity
  LEVEL 0–9 actually looks are unmeasured (KI-050/KI-057); the Unity-facing half of the map, HUD
  and garage UI is compiled but never seen running (KI-026/KI-031); whether the pinned shaders
  survive in the APK is unconfirmed because the build log is not retrievable here (KI-060b).
  Nothing in this repository claims a screenshot, a frame rate or a device measurement that does
  not exist.

## Ground textures in one tap (Phase H5)

The eight LEVEL 2+ ground surfaces are the one art asset this repository cannot fetch by itself: the
development sandbox has no route to `api.polyhaven.com` or `dl.polyhaven.org`, and nothing here ships a
hash that was not produced by a real download. So the fetch lives on a runner that does have the route.

`Actions → Fetch CC0 Ground Textures → Run workflow` (`.github/workflows/Fetch-CC0-Textures.yaml`, manual
only) runs `Tools/Art/populate_polyhaven_1k.py`: it matches one **CC0 1.0** Poly Haven asset per surface
from the live catalogue, takes only the 1K `Diffuse` and `nor_gl` maps (a `nor_dx` map or anything above
1024 px is refused — it would light the ground inside out), downloads, pins each **SHA-256** into
`Tools/Art/cc0_texture_sources.json`, installs into `Assets/Wayfinder/Resources/Textures/Ground/`, upserts
`Docs/ASSET_MANIFEST.csv`, re-runs four gates and opens a PR on `m5/polyhaven-1k-textures`.

The planner speaks the API's real dialect — integer `"type": 1`, `"categories"` lists, `"authors"` dicts, and
`{"1k": {"jpg": …, "png": …, "exr": …}}` blocks where `"size"` is bytes and not pixels — and it asks for
`files/<id>` only for the eight assets it matched instead of all ~880 catalogue entries. JPG wins over PNG and
EXR, and a manifest row must carry the exact https URL, the CC0 licence and the pinned hash or the gate refuses it.

`Tools/Art/cc0_texture_sources.json` is still `"entries": []`, so **no texture is claimed to exist yet**,
and **LEVEL 0–1 stay untextured by design** (`GroundTextureRules.FirstLevelThatMayBind = 2`) — the baseline
captures that the mobile budget relies on cannot move. Nobody has looked at these maps in a running build;
the look of the ground at LEVEL 2+ stays `Open (Owner / Device Gate)` under KI-050/KI-074.

## Two build artifacts: Android phone and Windows laptop (Phase H4)

One repository, one game, two tuned builds. The workflow
`.github/workflows/Build-Dual.yaml` (**Build Android APK & Windows EXE**) produces both in parallel, and
`Actions → Run workflow` lets you ask for `both`, `android` or `windows` on any dispatch.

| Artifact | Machine | Fidelity budget | What you get |
|---|---|---|---|
| **`Wayfinder-Android-APK`** | Moto G45 | `MobilePhone` | `Wayfinder-dev.apk` — LEVEL 7 entry, 512 px ground maps, 80 m shadows (2 cascades), 96 air motes, 24 birds, 32 exhaust puffs, one chunk build a frame, touch pads visible by default |
| **`Wayfinder-Windows-x64-EXE`** | Intel i5 laptop | `DesktopLaptop` (Desktop Ultra) | the whole `Builds/Windows/` folder — unzip and double-click `Wayfinder.exe`. LEVEL 9 entry, 1024 px ground maps (2048 px at LEVEL 8+), 180 m shadows (4 cascades), 256 motes, 48 birds, 64 puffs, two chunk builds a frame, scatter density ×2, clean desktop HUD (touch pads hidden, one Settings row brings them back) |

Both builds share **every** gameplay byte: physics, driving, economy, the Q01–Q20 campaign, save
format (`schemaVersion` 2), Trials, Atlas, tutorial and Photo Mode. The split lives in one file —
`Assets/Wayfinder/Scripts/Presentation/VisualFidelity/PlatformRealismProfile.cs` — and is a render
budget only: its fields are pool sizes, shadow reach, scatter density, stream budget and ground-map
size, asserted against an allowlist so a gameplay knob cannot be added to it by accident.
`PlatformRealismProfile.GameplayParityFingerprint()` is identical on both platforms and the tests
prove it.

**LEVEL 0 is untouched on both profiles.** `AppliedRealismBudget.ForLevel` returns the baseline
budget at LEVEL 0 and 1, so the parity captures are identical whichever artifact they come from —
that is the whole reason the split is gated on LEVEL rather than on the platform alone.

The desktop build is made on a Linux runner with the **Mono** scripting backend (`Mono2x`):
Mono needs no MSVC toolchain, so `ubuntu-24.04` can cross-compile a real, runnable `.exe` in the same
job budget as the APK. IL2CPP for Windows would need a Windows host and buy no gameplay difference.

**Verified by a real dual run (2026-12-27/2027-01-01, run `53169317955` on `main`):** both jobs went
green from the same commit and both artifacts were uploaded —

| Artifact | Size | Job time | Notes |
|---|---|---|---|
| `Wayfinder-Android-APK` | **59,003,529 bytes** | ~26 min | IL2CPP, ARM64, Unity 6000.3.26f1 |
| `Wayfinder-Windows-x64-EXE` | **71,936,759 bytes** (whole player folder, zipped) | **12 min 14 s** | `StandaloneWindows64`, Mono2x, `WAYFINDER_DESKTOP_ULTRA`; the job also asserts `Wayfinder.exe` and `Wayfinder_Data/` exist |

That is the first working Windows build in this project's history, and the first time one commit produced
both artifacts.

**Not yet verified (state honestly):** the Windows `.exe` has been *built* but never *launched* — no laptop
has unzipped it or double-clicked it, so the desktop HUD, the desktop-level pools and the Desktop Ultra look
are still unobserved (KI-075's run half). Neither artifact has had a frame captured or a frame rate
measured (KI-050, KI-074).

## Android development APK status (29 Dec 2026)

**The cloud build is green.** The latest runs on `main` compile all 12 assemblies, run
`Tools → Wayfinder → Setup Project` without warnings and upload `Wayfinder-dev.apk`
(~55.9 MB, unsigned development build, Unity 6000.3.26f1, IL2CPP, ARM64).

That is the end of a long failure chain documented in `Docs/KNOWN_ISSUES.md`
(KI-006/KI-034/KI-041/KI-044/KI-045/KI-059/KI-060): generic `Build failed with exit code 1`
for five dispatches, an editor log that `gh api` refused to print, a missing
`Unity.Newtonsoft.Json` asmdef reference, an Input System pin broken by Unity 6000.3, and
finally two errors only a real Unity compile could reveal — four URP `CS1503`s from
hand-written stubs (KI-059) and two runtime-resolved shaders that a player build would strip
(KI-060). Each is fixed and each fix is named in the issue that describes it.

What this does **not** mean: the APK has not been installed on a phone from this repository,
the Development Console has not been read on device, and no LEVEL of the visual ladder has been
compared on hardware. The next step is the owner checklist in
`Docs/IMPLEMENTATION_STATUS.md` — install, read the console, capture LEVEL 0 vs LEVEL 9.

## Android development APK status (historical: 19 Oct 2026 failure chain, resolved 29 Dec 2026)

This section is kept because it explains *why* the build stayed red for so long; the current
status is the green build described above.

The three cloud-build attempts of 19 Oct
([39139527909](https://github.com/boss-of-python/Wayfinder/actions/runs/39139527909),
[39141218150](https://github.com/boss-of-python/Wayfinder/actions/runs/39141218150),
[39141401948](https://github.com/boss-of-python/Wayfinder/actions/runs/39141401948)) all passed
preflight and failed in *Unity 1 of 2: Setup Project* after 5–6 minutes with GameCI's generic
`Build failed with exit code 1`, and each diagnose job was refused twelve times —
`the response contains terminal escape sequences` (KI-041, fixed by D-036). The fetcher now
downloads through `curl` → `gh --allow-escape-sequences` → plain `gh`, sanitises the escape
sequences, and stores a 400-line excerpt in the artifact; the reporter says explicitly when the
editor breadcrumb is absent, meaning no C# exception was thrown inside the build method.

That absence pointed at a failure *earlier* than `ProjectSetup`: a missing
`Unity.Newtonsoft.Json` asmdef reference in `Wayfinder.Editor`, which aborts batchmode before
`-executeMethod`. Behind it were three more errors that only a real Unity compile could reach —
the Input System 1.12.0 / Unity 6000.3 pin (KI-036), four URP `CS1503`s from the hand-written
stubs (KI-059) and two runtime-resolved shaders that a player build strips (KI-060). All four are
fixed and verified by the green 29 Dec runs; the evidence for each dispatch is under
`Docs/evidence/cloud-build-2026-10-19/`.

## Exploration map, field supplies and research wiring (15 Oct 2026, Batch D)

The slice now has an **exploration map that starts blank and fills in as you explore** (§8.1, §13.2,
§13.4):
- Driving reveals 64 m cells around the car twice a second; cells hidden behind major ridges stay fogged.
- Vistas survey 384 m and add contour lines.
- Every revealed cell is saved and survives rescue.
- A HUD **minimap** and a full **map screen**: region % mapped against the 60 % finale gate, legend,
  filters, tap-to-inspect, pinch/drag, up to ten long-press custom markers with a dashed route
  estimate, *Center on car*, and a fuel-aware return estimate to the nearest safe hub.
- Unopened caches are never shown.

**Verified headlessly:** 130/130 C# tests, including 21 map tests. The tests prove a new game's sheet is
fully fogged, an incremental redraw equals a full redraw byte-for-byte, and markers persist; an 11/11
mutation check confirms the tests catch regressions. PNG snapshots of a scripted exploration go from 0 %
to 68 % mapped (`Docs/evidence/exploration-map-2026-10-15/`).

**Implemented, syntax-checked only:** the Unity minimap and map screen (KI-031). Map terrain still
comes from the greybox slice (KI-029), and routes are straight-line estimates (KI-030).

Also in this batch:
- **Field supplies:** fuel can, repair kit and tire patch, with the blueprint's use conditions.
- **Selling** at 40 % in the garage.
- **Researched upgrades now reach the physics rig's stat resolver.**
- Two upgrades that previously did nothing were fixed: Trail Tires I grip and Engine Tune torque
  (KI-032).

Headless total: **143/143** C# tests; 13/13 mutation check for these rules.

## Campaign composition update (15 Oct 2026, Batch C)

The progression services are now composed into a per-save-slot **`CampaignSession`**
(new engine-free `Wayfinder.Campaign` assembly): new game → depart → collect → discover →
return → bank → research, full rescue, camp establishment/deposit, autosave and
suspend saves, all driven through atomic, idempotent transactions with verified saves.
The §21.3 forest slice is defined in `Content/vertical_slice.json` (6 landmarks, 12 caches,
Q01–Q04, 2 camp sockets, tiers 1–6). **Verified headlessly:** 109/109 C# tests (including
banking interrupted after every persistence step and a full Q01–Q04 slice playthrough with an
exact Salvage ledger); seven domain defects found while composing were fixed (KI-018…KI-024)
and an 8-case mutation check shows the tests catch them. **Implemented, syntax-checked only:**
three save slots on the Title screen, the `VerticalSliceDriver` HUD/garage/summary, and a
world-coordinate VerticalSlice greybox scene. Evidence: `Docs/evidence/campaign-session-2026-10-15/`.
The M2 gate (a playable 30-minute slice on a device) is **not** passed yet.

## Unity / Android implementation update (15 Oct 2026)

A source-level driving prototype connects Bootstrap → Title → a four-wheel proving ground,
touch input, chase camera and pause/reset UI. Setup generates URP, quality settings and runtime
input resources; Android release tooling builds an unsigned development APK and a signed AAB.
(Historically this paragraph said "syntax-checked only, not yet compiled by Unity" — that is no
longer true: since 29 Dec 2026 the cloud build compiles all 12 assemblies and produces the APK.
The campaign, saves/UI integration and streaming stay partial, as listed in
`Docs/IMPLEMENTATION_STATUS.md`.)

See **[Unity handoff and one-command smoke pipeline](Docs/UNITY_HANDOFF.md)** for
Windows/macOS/Linux instructions and the latest headless checks: 405 C# tests, 12 assemblies
type-checked and the Python build/pipeline suites green (7/7 gates via
`python3 Tools/Build/run_all_checks.py`). On a computer with an installed/licensed editor:

```bash
python3 Tools/Build/unity_pipeline.py smoke --unity "PATH_TO_INSTALLED_UNITY_EDITOR"
```

## Working from a Moto G45

Read **[Moto G45 build and test guide](Docs/MOTO_G45_BUILD_AND_TEST.md)**. The phone
can remotely control a licensed Unity desktop and install/test its APK, but cannot
run the supported desktop Unity Editor itself. A manual, dedicated-Windows-runner
APK workflow is prepared in `.github/workflows/android-phone-build.yml`; it has
not been run and requires secure owner setup, not a phone-only or free hosted build.

Latest local checks (2026-12-27): **550/550** C# tests, **217** Python tooling tests, 12/12 assemblies
type-clean under `unity_type_check.py`, and **9/9** gates in `python3 Tools/Build/run_all_checks.py`
(~240 s, 0 errors, 0 warnings), which includes the Python build/pipeline diagnostics suite and
`monobehaviour_lifecycle_check.py`. The Android cloud build is green and uploads
`Wayfinder-dev.apk`. What remains is owner/device work, not build plumbing: install the APK,
read the Development Console, and capture the visual ladder — the steps in
`Docs/IMPLEMENTATION_STATUS.md` and the step-by-step **`Docs/DEVICE_CHECKLIST.md`** (LEVEL 0
parity, one notch at a time, audio buses, accessibility, localization, thermal). The APK has not
been installed from this repository, so no device, screenshot or frame-rate result is claimed.

## Quick start (owner machine)

```bash
# 1. Install Unity 6.3 LTS (6000.3.x) via Unity Hub (+ Android Build Support module)
# 2. Pin the toolchain and open the project:
python3 Tools/Build/pin_toolchain.py --editor-version 6000.3.<patch>f1
# 3. Open this folder in Unity → menu Tools → Wayfinder → Setup Project
#    then play: Title → slot "New" → VerticalSlice (greybox campaign slice)
# 4. Run headless checks any time (no Unity needed):
python3 Tools/Build/headless_cs.py all           # real C# 9 compile + 405 EditMode NUnit tests
python3 Tools/Validation/validate_content.py
python3 Tools/Validation/formula_checks.py
python3 Tools/Balance/economy_sim.py
```

Full commands (editor tests, Android/iOS smoke builds, airplane-mode audit):
see `Docs/BUILD_AND_RUN.md`.

## Design pillars

1. Curiosity leads. 2. Terrain is the puzzle. 3. Failure is recoverable.
4. Progress increases possibilities. 5. A complete offline experience. 6. Calm, not empty.

## License / monetization statement

No advertising. No in-app purchases. No premium currency. No tracking. No required network.
(Exactly the statement §11.4 requires in Settings/About — and enforced by the dependency scan
in `Tools/Validation/validate_content.py`.)
