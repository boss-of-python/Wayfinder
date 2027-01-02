# Asset licences — what is in the build and why it is legal to ship

Wayfinder ships three kinds of art, and every one of them has to be provably shippable before it reaches a
store build: **committed CC0 textures**, **generated art** (no third-party rights at all), and **procedural
geometry** built in code. This page is the human-readable companion to
[`ASSET_MANIFEST.csv`](ASSET_MANIFEST.csv), which is the machine-checked record and the only source of truth
for provenance, licence and hash.

## 1. Committed CC0 textures — `Assets/Wayfinder/Resources/Textures/Ground/`

Eight seamless ground sets (albedo + OpenGL normal, 1024 × 1024 each) are committed. They are **CC0 1.0
Public Domain** from Poly Haven, imported from the published 1K JPG downloads and logged row by row in
`ASSET_MANIFEST.csv` with the exact source URL, author, licence string and SHA-256.

| Surface id | Reference material | Licence | Files |
| --- | --- | --- | --- |
| `asphalt_broken` | broken asphalt (roads, city) | CC0 1.0 | albedo + normal |
| `dirt_trail` | packed forest earth | CC0 1.0 | albedo + normal |
| `gravel` | gravel road | CC0 1.0 | albedo + normal |
| `granite_rock` | granite / basalt outcrop | CC0 1.0 | albedo + normal |
| `mud_wetland` | wetland mud | CC0 1.0 | albedo + normal |
| `sand_dune` | dune sand | CC0 1.0 | albedo + normal |
| `snow_packed` | packed snow | CC0 1.0 | albedo + normal |
| `ice_surface` | frozen lake ice | CC0 1.0 | albedo + normal |

Rules that keep this list trustworthy:

* **CC0 1.0 only.** No CC-BY, no GPL, no "free for non-commercial", no unknown licence. `CC-BY` requires
  attribution in the shipped UI, which this project does not have a surface for; refusing the licence is
  cheaper and safer than building one.
* **1024 px maximum.** `Tools/Build/check_ground_textures.py` fails the build on anything larger (mobile
  memory, not taste).
* **A SHA-256 per file.** The importer refuses a file whose hash does not match the manifest, so a re-download
  cannot silently swap the art.
* **A row per file.** `Tools/Art/import_cc0_assets.py --check-manifest` and the EditMode suite both fail when a
  committed texture has no CC0 row.

To add a set on a machine with internet: fill in `Tools/Art/cc0_texture_sources.json` with the download URL,
author, `CC0 1.0` and the known SHA-256, then run

```
python3 Tools/Art/fetch_cc0_textures.py --fetch
python3 Tools/Build/check_ground_textures.py
python3 Tools/Art/import_cc0_assets.py --check-manifest
```

The tools never invent a URL or a hash, and they refuse a licence that is not CC0 1.0.

> **Build sandbox note (2026-12-27):** `dl.polyhaven.org`, `ambientcg.com` and `kenney.nl` are not reachable
> from the CI sandbox (only GitHub hosts are), so the eight sets above were imported on a machine with
> internet and their hashes recorded. Foliage-bark and hero-paint sets are **not** committed: their slots exist
> in `SurfaceTextureRules` and fall back to the generated maps, so adding them later is a file drop plus a
> manifest row, never a code change.

## 2. Generated art — no third-party rights

Everything else is generated in this repository and is the project's own work:

* `Tools/Art/generate_streaming_assets.py` — the 30 required `.obj` streaming meshes (vehicles, garage,
  landmarks, pines, outcrops). Generated geometry, project-owned.
* `PbrSetGenerator` (`Assets/Wayfinder/Scripts/Presentation/VisualFidelity/PbrMaterialSet.cs`) — every
  non-committed PBR set: albedo, packed metallic-smoothness, normal and height, generated from a deterministic
  heightfield per material. Project-owned.
* `VisualMeshFactory` and the wildlife/forest mesh builders — procedural meshes, project-owned.
* `Wayfinder/Sky`, `Wayfinder/Water`, `Wayfinder/InstancedLit`, `Wayfinder/GroundLit`, `Wayfinder/SoftCone`,
  `Wayfinder/WeatherStreaks`, `HudFrame` — HLSL written for this project, project-owned.

No HDRI, skybox bitmap or third-party shader package is committed. The sky is the procedural
`Wayfinder/Sky` dome, which is why there is no CC0-HDRI row in the manifest — an HDRI would add 5–20 MB to a
mobile build for a look the dome already produces at a fraction of the cost.

## 3. Audio

The audio in `Assets/Wayfinder/Resources/Audio` is synthesised at runtime by `ProceduralAudioSynth` (project
code). No sample library is shipped, so no sample licence applies.

## 4. Third-party code and packages

Unity packages (URP, Input System, TextMeshPro, Test Framework) are used under the Unity Companion Licence via
`Packages/manifest.json`. No third-party C# or shader code is vendored into `Assets/`.

## 5. What CI enforces

| Check | Command | Fails when |
| --- | --- | --- |
| Texture names, size cap, provenance row | `python3 Tools/Build/check_ground_textures.py` | a file is >1024 px, misnamed, or has no CC0 manifest row |
| Manifest ↔ disk agreement | `python3 Tools/Art/import_cc0_assets.py --check-manifest` | a committed file is missing from the manifest (or vice versa) |
| Content + localisation | `python3 Tools/Validation/validate_content.py` | a key or schema drifts |
| Photoreal surface rules | `PhotorealVisualGuardTests` (EditMode) | a surface's texel density, normal scale or smoothness leaves its physical band |

The last row is the one that ties the art to the code: `SurfaceTextureRules` derives every material's texel
density, normal strength and smoothness from `PbrCatalog`, so a texture can never be added at a resolution or
relief that makes the world look out of scale.
