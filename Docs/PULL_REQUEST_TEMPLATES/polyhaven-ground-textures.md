## What this adds

Real 1K CC0.1 albedo and normal maps for the eight LEVEL 2+ ground surfaces — `asphalt_broken`,
`dirt_trail`, `gravel`, `granite_rock`, `mud_wetland`, `sand_dune`, `snow_packed`, `ice_surface` —
matched from the **live** Poly Haven API by keyword scoring. No hardcoded asset ids, no guessed URLs,
no guessed hashes: `Tools/Art/populate_polyhaven_1k.py` reads the catalogue, picks one asset per
surface, and pins the SHA-256 of every file it actually downloaded.

## Why it is safe to ship

- every file is 1K and `<= 1024 px` (`GroundTextureRules.MaxTexturePixels`), and the OpenGL normal map
  (`nor_gl`) is used — a DirectX (`nor_dx`) map is refused, because it would light the surface inside out;
- the licence is CC0 1.0 as Poly Haven declares it, and `fetch_cc0_textures.py` refuses anything else
  before a byte reaches `Assets/`;
- every SHA-256 is pinned in `Tools/Art/cc0_texture_sources.json` and recorded in `Docs/ASSET_MANIFEST.csv`;
- `check_ground_textures.py`, `import_cc0_assets.py --check-manifest`, `fetch_cc0_textures.py --verify`
  and `validate_content.py` all ran green in the job that opened this PR.

## What this does not change

**LEVEL 0 and LEVEL 1 are untouched.** `GroundTextureRules.ShouldBindRealTextures` keeps the baseline
untextured, so the parity captures that the mobile budget relies on are unaffected. Gameplay, physics,
the save schema and every gate are untouched.

## Not claimed

Nobody has looked at these textures in a running build yet. The look of the ground at LEVEL 2+ stays
`Open (Owner / Device Gate)` under KI-050 / KI-074 until the Moto G45 capture session happens.
