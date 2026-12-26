# Visual-fidelity evidence — 2026-12-26

Generated **headlessly by the C# code itself** (no Unity editor involved),
via `VisualFidelityTests.EvidenceSnapshots_WhenEnabled_…` with
`WAYFINDER_VISUAL_SNAPSHOT_DIR` set, converted with
`Tools/Validation/rgba_to_png.py --scale 2`. Regenerate any time with:

```bash
WAYFINDER_VISUAL_SNAPSHOT_DIR=$PWD/Docs/evidence/visual-fidelity-2026-12-26 \
  python3 Tools/Build/headless_cs.py test -- --where "class =~ VisualFidelityTests"
python3 Tools/Validation/rgba_to_png.py Docs/evidence/visual-fidelity-2026-12-26 --scale 2
```

## Files

- `brick_pbr_sheet.png` — the LEVEL 2 generator applied to a synthetic
  21 cm brick heightfield (256² source tile shown at 2×): **albedo |
  normal | roughness | AO**. All four maps come from the single
  heightfield, so mortar grooves line up in every map; large soft stains
  ( seeded ) break up repetition in the albedo only.
- `avenue_topdown.png` — top-down plot of the LEVEL 1 plan for the 800 m
  evidence avenue (anchor at centre). Dark band = road (nothing placed
  inside it), grey = pavement, coloured marks = instances by part, with
  wall panels drawn as frontage segments. Near/mid frontage is continuous
  and detailed; far ends dim to silhouette parts only (the LOD rule).
- `avenue_plan.json` — `{"instances":1971,"drawCallGroups":25,"drawBatches1023":25}`
  for that avenue: ~2k copies in 25 instanced draw batches.

## What this is not

These are **not Unity screenshots**. No editor ran this batch, so there is
no LEVEL 0 vs LEVEL 9 frame pair yet — that is the capture protocol in
`Docs/VISUAL_FIDELITY_LEVELS.md` (KI-050), and the first editor session
should archive its pair here alongside these generator outputs.
