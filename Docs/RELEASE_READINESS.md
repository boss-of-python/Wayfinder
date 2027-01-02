# Release Readiness — Wayfinder: The Quiet Frontier

**Status: code-complete and green headlessly; not yet verified on a device.**
Every number in §1 was produced by a command in this repository, and the command is named beside it.
Nothing in §1 is an estimate, and nothing in §2 has been done yet — that is the point of the list.

## 1. What is verified automatically

| Surface | State | Command that proves it |
|---|---|---|
| Headless C# (EditMode) | **894 / 894** | `python3 Tools/Build/headless_cs.py all` |
| Python tooling (importers, pipeline, CI diagnostics) | **303 / 303** | gate 9 of `python3 Tools/Build/run_all_checks.py` |
| CI gates | **9 / 9**, 0 errors, 0 warnings | `python3 Tools/Build/run_all_checks.py` |
| Streaming models (Phase E1) | **60 / 60** — 41 real CC0 1.0 imports + 19 procedural rebuilds, **19 881** triangles | `python3 Tools/Art/generate_streaming_assets.py --verify` |
| Asset provenance | **0 problems** (every row: URL + pinned commit + pack + `licenseEvidence` + SHA-256) | `python3 Tools/Art/import_cc0_assets.py --check-manifest` |
| Audio slots | **17 / 17** — 8 CC0 `.ogg` clips + 9 procedural beds; `Resources/Audio/` far under 10 MB | `--check-manifest` (both directions) |
| Localization | **268 EN / 268 ES** keys, identical keys and `{n}` placeholders | `python3 Tools/Validation/validate_content.py` |
| Visual ladder | LEVEL 0–9 implemented, tier-capped, LEVEL 0 parity untouched by construction | `Docs/VISUAL_FIDELITY_LEVELS.md`, `unity_type_check` |
| MonoBehaviour lifetime | clean (no engine object in a field initializer) | `Tools/Build/monobehaviour_lifecycle_check.py` |
| Unity-dependent C# | 73 files, 0 syntax errors, type-checked against the URP/Unity stubs | `python3 Tools/Build/headless_cs.py syntax`, `unity_type_check` |
| Android dev build | `Build Wayfinder-dev.apk` green on the last three PRs (25 min per build) | the APK job of PR #73 / #74 |
| Save compatibility | schema v2, additive-only changes, old saves load and gain new derived fields | `PersistenceTests`, `SaveMigrations` |

**What none of that proves.** No build has been run on a phone, an emulator or the editor by anyone but
CI. The 20:9 HUD is proven by arithmetic and unit tests, not by a screenshot; the shader-dependent levels
(§7–9 of the ladder) have never compiled in Unity's own shader compiler; the physics feel, the audio mix,
the haptics and TalkBack output are untested. Those are exactly §2.

## 2. Owner release checklist

1. **Install and play the dev build.** Sideload the newest `Wayfinder-dev.apk` from the `Build
   Wayfinder-dev.apk` job onto the Moto G45 and work through `Docs/DEVICE_CHECKLIST.md` end to end:
   coasting and wheel arches (§3i), the audio mix (§4), the 20:9 HUD layout and the new slot cards (§3j
   and §3k), TalkBack cues (§5), and the 20-minute thermal/RAM soak (§8). Send back the §9 answers —
   they are the only thing that closes KI-050, KI-070, KI-071 and KI-072.
2. **Optional: real ground textures.** Run `python3 Tools/Art/fetch_cc0_textures.py` inside GitHub
   Codespaces (it needs egress this sandbox does not have), review `Docs/ASSET_MANIFEST.csv`, and commit
   the results. The shipped build uses the procedural ground materials and looks correct without this;
   the fetch only replaces 1K Poly Haven CC0 albedo/normal pairs.
3. **Open the project once in Unity 6.3 LTS (`6000.3.26f1`)** and commit what Unity generates:
   `Assets/**/*.meta`, `Packages/packages-lock.json` and `ProjectSettings/ProjectSettings.asset`
   (KI-004/KI-005). This is what lets the cloud build stop re-importing from scratch and pins the
   Android SDK level (KI-040).
4. **Build the shipping artefacts.** A signed Release Android AAB and the iOS IPA (macOS + Xcode), then
   play one full campaign offline in airplane mode to prove the game never reaches for the network:
   no ads, no purchases, no telemetry, no login.

## 3. Known gaps that do not block a device pass

- **KI-037 (narrowed):** chunk loads are synchronous — no Addressables, so no in-flight cancellation and
  no handle ledger. Chunk builds are time-sliced to one per frame and the HUD says when the ground under
  the wheels is still building, but the "loading hold" is a text badge, not a scene gate.
- **KI-038:** scatter is verified against an analytic surface, not the baked heightfield.
- **KI-047 (resolved 2026-12-27):** the 25 relics carry positions, the sensor and the field prompt find them,
  and two wetlands relics that stood in the forest were re-placed. What remains is that a relic has no
  distinct world prop: you find it by the sensor and the prompt, not by sight.
- **KI-048:** the §8.4 60 % finale map-coverage gate is unreachable with the routes that ship; measured
  and pinned by a test, deliberately not gamed.
- **KI-065:** the contract-complete audio cue has no confirmed consumer.
- **KI-066 (narrowed):** English and Spanish ship; no third language.
- **KI-069/KI-070/KI-071:** field-event placement, the tactile layer and the drivetrain feel are all
  "implemented and unit-tested, never felt".

## 4. How to re-verify everything before a tag

```bash
python3 Tools/Build/headless_cs.py all                  # compile + 894 EditMode tests
python3 Tools/Build/run_all_checks.py                   # the 9 gates, ~3 minutes
python3 Tools/Validation/validate_content.py            # content + localization, 0/0
python3 Tools/Art/generate_streaming_assets.py --verify # 60/60 models, SHA-256 intact
python3 Tools/Art/import_cc0_assets.py --check-manifest # every row: URL, pack, licence, hash
python3 Tools/Build/release_readiness.py --check        # this document's numbers vs the repository
```

`Docs/RELEASE_READINESS.md` is generated: `python3 Tools/Build/release_readiness.py --write` recounts the
models, the audio clips, the localization keys, the gates and the tests from the repository itself, and
`--check` fails when the document and the repository disagree. It exists because this page shipped a
snapshot that was one commit early (614 tests written while `main` had 621, "seven CC0 clips" after an
eighth had been imported). `Tools/Build/test_release_readiness.py` pins that it only rewrites rows it
owns and that it reports drift instead of passing silently.

If any of those five lines prints anything other than what §1 claims, the release is not ready — and
the numbers in §1 are wrong, which is worth fixing first.
