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

Status — 2026-12-27 (final visual pass)
-------------------------------------
The folder now ships the eight sets: `asphalt_broken`, `dirt_trail`, `gravel`, `granite_rock`, `mud_wetland`,
`sand_dune`, `snow_packed` and `ice_surface`, each as a 1024 x 1024 CC0 1.0 albedo + OpenGL normal pair. They
are logged row by row in Docs/ASSET_MANIFEST.csv with their source URL, author, licence and SHA-256, and
`python3 Tools/Build/check_ground_textures.py` verifies the name, the 1024 px cap and the manifest row
(16 files, 0 problems).

`GroundTextureBinder` binds them at LEVEL 2+ only, on each renderer's own material instance, and applies the
physical numbers from `SurfaceTextureRules`: `_BumpScale` from the surface's authored relief, smoothness from
its dry/wet roughness pair blended by live precipitation, and metalness exactly as `PbrCatalog` snapped it. So
the same gravel is matte in dry weather and glistens in a downpour. `ForestSceneryView` draws a soft contact
disc under every pine and boulder from the same placement list, which is what stops the forest reading as
pasted-on geometry.

Anything else that needs a real map (bark, hero paint) gets a slot in `SurfaceTextureRules` and falls back to
the generated `PbrSetGenerator` maps until a CC0 set is committed here. Add one by dropping the files, adding
the manifest rows and running the two checks above — no code change.
