Wayfinder — real audio slots (Phase G1, filled by Phase M5)
==========================================================

Drop a clip here and the game uses it instead of the procedural placeholder. No code change, no
scene change: AudioClipCatalog looks up Resources/Audio/<slot> first and falls back to the synth
when the file is missing.

Expected filenames (extension .ogg or .wav; the loader tries the slot name as-is):

  engine_idle.ogg          engine load loop, pitched by RPM at runtime
  engine_load.ogg          optional on-throttle layer
  tire_gravel.ogg          tyre roll on gravel, dirt, rock, snow, ice and grass
  tire_mud.ogg             tyre roll in shallow and deep mud
  tire_asphalt.ogg         tyre roll on sealed and broken asphalt
  winch_reel.ogg           winch ratchet loop
  impact_thud.ogg          suspension bottom-out thud (one-shot)
  ui_click.ogg             generic button tap
  ui_confirm.ogg           confirmation
  relay_chime.ogg          relay restored
  contract_complete.ogg    contract turned in
  ambient_forest.ogg       biome beds (loopable, stereo)
  ambient_wetlands.ogg
  ambient_canyon.ogg
  ambient_city.ogg
  ambient_highlands.ogg
  ambient_rain.ogg         rain bed, layering on top of the biome bed

Technical requirements
----------------------
* Loops must be seamless: start and end at the same phase, no silence padding.
* SFX: 22,050-44,100 Hz, mono, short (0.05-2 s).
* Ambience: 22,050-44,100 Hz, stereo, 10-30 s loop, normalised around -18 LUFS.
* Keep every file small: the whole set should stay well under 10 MB in the APK.

License requirement (LEGAL-01)
------------------------------
ONLY "CC0 1.0 Public Domain" audio may be committed here. No CC-BY, no GPL, no "free for
non-commercial", no unknown-license packs. Every file must be logged in Docs/ASSET_MANIFEST.csv
with its exact source URL, the pack/author name, the license and its SHA-256 hash. See
Tools/Art/import_cc0_assets.py --check-manifest for the automated check.

What ships today (Phase M5, 2026-12-27)
---------------------------------------
Seven slots carry verified CC0 1.0 clips, imported by Tools/Art/import_cc0_assets.py from the
mapping file Tools/Art/cc0_import_map.json (which also records where each byte came from):

  engine_idle.ogg     Kenney · Starter Kit Racing   audio/engine.ogg           (loop)
  engine_load.ogg     Kenney · Starter Kit Racing   audio/engine-motorcycle.ogg (loop)
  tire_asphalt.ogg    Kenney · Starter Kit Racing   audio/skid.ogg             (loop)
  impact_thud.ogg     Kenney · Starter Kit Racing   audio/impact.ogg           (one-shot)
  ui_click.ogg        Kenney · Starter Kit City Builder  sounds/placement-a.ogg
  ui_confirm.ogg      Kenney · Starter Kit City Builder  sounds/placement-b.ogg
  relay_chime.ogg     Kenney · Starter Kit 3D Platformer sounds/coin.ogg

Each pack's README says, verbatim: "Assets included in this package (2D sprites, 3D models and
sound effects) are CC0 licensed", linking to https://creativecommons.org/publicdomain/zero/1.0/.
The repository *code* in those packs is MIT; the imported media is the CC0 part. Files were
copied byte-for-byte (no re-encode), so the SHA-256 in Docs/ASSET_MANIFEST.csv is the pack's own
bytes, and the map pins the exact commit each file came from.

The other ten slots (gravel/mud tyre loops, winch, contract chime, the five biome beds and rain)
still play the procedural synth: no reachable CC0 pack provided a matching loop. Adding one is
the same one-command path: stage the file, add an entry to the map's "audio" list with its URL and
pack, and run --apply.

Nothing here has been listened to yet — the loop seam on engine_idle.ogg and engine_load.ogg is
the first thing to check on a phone (Docs/DEVICE_CHECKLIST.md §4, KI-065).
