Wayfinder — real audio slots (Phase G1)
=======================================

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

The folder currently ships this README only: the procedural synth is the shipping sound until a
verified CC0 set is imported.
