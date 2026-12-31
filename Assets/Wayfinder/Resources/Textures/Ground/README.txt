Wayfinder — real 1K ground textures (Phase G2)
==============================================

Drop a seamless 1K texture into this folder and LEVEL 2+ ground surfaces use it instead of the generated
256 px maps. No code change, no scene change. Below LEVEL 2 nothing is bound at all, so the LEVEL 0
parity capture stays exactly as it was even with files sitting here.

Expected filenames — `<material id>_<map>.png|.tga|.jpg`
-------------------------------------------------------
`GroundTextureRules.MaterialIds` (Assets/Wayfinder/Scripts/Core/GroundTextureRules.cs) is the whole
whitelist: the eight surfaces the ground shader covers. Any other prefix is ignored, so a texture can
never accidentally land on a wall, a wheel or the hero paint.

  surface (biome)                          albedo + normal (+ optional roughness)
  ---------------------------------------  --------------------------------------------
  asphalt_broken   (roads, city)           asphalt_broken_albedo    / _normal
  dirt_trail       (forest, highlands)     dirt_trail_albedo        / _normal
  gravel           (canyon, highlands)     gravel_albedo            / _normal
  granite_rock     (highlands, basalt)     granite_rock_albedo      / _normal
  mud_wetland      (wetlands, peat)        mud_wetland_albedo       / _normal
  sand_dune        (salt flats, canyon)     sand_dune_albedo        / _normal
  snow_packed      (highlands snow)        snow_packed_albedo       / _normal
  ice_surface      (highlands ice)         ice_surface_albedo       / _normal

Technical requirements
----------------------
* **1024 x 1024 maximum, either orientation.** The validator fails the build on anything larger
  (`python3 Tools/Build/check_ground_textures.py`).
* Seamless/tileable, no lighting baked in (no AO, no shadows in albedo).
* Albedo: sRGB, 8 bit, mean linear reflectance at or below 0.8 — asphalt sits around 0.07, packed snow
  around 0.55, matching `PbrCatalog`.
* Normal: tangent-space, OpenGL (+Y up) — Unity's convention. Roughness: linear, if you ship one.
* Tile size comes from `PbrCatalog` (`TileWorldSizeMeters`), so the file must read correctly at that
  world size, not at an arbitrary one.

License requirement (LEGAL-01)
------------------------------
ONLY "CC0 1.0 Public Domain" textures may be committed here. No CC-BY, no GPL, no "free for
non-commercial", no unknown-license downloads. Every file must be logged in Docs/ASSET_MANIFEST.csv with
its exact source URL, pack/author name, `CC0 1.0` and its SHA-256, and must pass:

    python3 Tools/Build/check_ground_textures.py
    python3 Tools/Art/import_cc0_assets.py --check-manifest

To fetch a set on a machine with internet, fill in `Tools/Art/cc0_texture_sources.json` and run
`python3 Tools/Art/fetch_cc0_textures.py --fetch`; the tool refuses any licence that is not CC0 1.0 and
refuses a file whose SHA-256 does not match the one you recorded. It never invents a URL or a hash.

This folder currently ships this README only: the generated PBR maps are still the shipping look.

Status — Phase M5 Batch 2 step 5 (2026-12-27)
---------------------------------------------
A verified CC0 1.0 seamless set for these eight surfaces was searched for on every reachable host and does not
exist here: Poly Haven / ambientCG / kenney.nl are still unreachable from the build sandbox, and the only Kenney
texture pack reachable through GitHub (`kenney_roadtextures_2`) is a 38-file road *marking* overlay at about
1 KB per tile, not eight 1024px albedo/normal sets. So this folder stays README-only and nothing is bound at
LEVEL 2+ either — the generated maps carry it, with the eight ground ids now built at 512 px and three extra
tileable detail octaves (`PbrSetGenerator.BuildGroundHeightfield`; walls and props stay at 256 px). Dropping a
legal file here still works exactly as documented above: the gate checks the name, the 1024 px cap and the CC0
provenance row, and `GroundTextureCatalog` prefers it over the generated map at LEVEL 2+ only.
