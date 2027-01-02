# Visual reference — what "photoreal" means here, and how it is checked

The brief is "look like real life". On a 6-inch phone at 60 fps that is not a rendering-resolution problem, it
is a **consistency** problem: the eye rejects a picture long before it can name what is wrong, and what it
rejects is usually one of six things. Each of the six has a real-world reference below and a rule that a test
can check, so "it looks better" is not the acceptance criterion.

## 1. Texel density — the same grain everywhere

**Reference:** on a real forest track you can count gravel stones at your feet and see the same size of stone
four metres away. A game breaks that when one material is a 1K map over 30 m and its neighbour is a 1K map
over 40 cm.

**Rule:** `SurfaceTextureRules.TexelsPerMeter(definition, pixels)` must sit in **128–1024 texels per metre** for
every catalogued surface, with 256 as the target. The floor stops blur (a 1K map over more than 8 m), the
ceiling stops visible repetition (a 1K map over less than a metre). The number comes from `PbrCatalog`'s
authored `TileWorldSizeMeters`, so scaling a material's tile automatically rescales its density and the guard
test fails if the two drift apart.

## 2. Normal relief — bump strength from real relief, not from taste

**Reference:** wet gravel (≈12 mm of relief) reads noticeably rougher than packed snow (≈4 mm) even though both
are "white noise" underfoot.

**Rule:** `SurfaceTextureRules.NormalStrengthFor` maps authored relief against a 5 cm reference — square-rooted,
so 1 mm and 20 mm of relief land at different strengths instead of on the same clamp floor — into URP Lit's
`_BumpScale`, clamped to **0.35–1.75**. Gravel (12 mm) reads at 1.04, packed snow (4 mm) at 0.75.
`GroundTextureBinder` applies it to every renderer that receives a real normal map.

## 3. Specular response — dry is matte, wet glistens, metal is metal

**Reference:** a gravel road in rain throws a bright sheen along the crown; twenty minutes later it is dull.
Asphalt is the darkest common surface (mean linear reflectance ≈ 0.07); packed snow is one of the brightest
(≈ 0.55).

**Rule:** smoothness is `1 − lerp(roughnessDry, roughnessWet, wetness)` from the catalog, capped at **0.92** so
nothing is a mirror on a phone; metalness is snapped to exactly **0 or 1**; albedo plausibility per surface is
asserted by `SurfaceTextureRules.IsPlausibleAlbedo`. The driver feeds live precipitation into the wetness blend,
so the same gravel material responds to weather without a second material.

## 4. Contact grounding — nothing floats

**Reference:** the shade under a pine is about as wide as its lowest branches and noticeably darker than the
lit verge; a boulder sits in its own pool of shade.

**Rule:** every planned prop gets a soft, radially faded contact disc —
`ContactShadowRadiusFor` (pine 1.55 m × scale, boulder 1.25 m, litter 0.55 m) and
`ContactShadowOpacityFor` (rock darkest, foliage lightest) — drawn as **one instanced batch** in
`ForestSceneryView`, at `+0.018 m` so it cannot z-fight. The discs come from the same placement list as the
geometry, so a tree can never be grounded in the wrong spot.

## 5. Sky and sun — one light, one shadow direction

**Reference:** outdoors, every shadow points the same way and the sky is the fill light.

**Rule:** one sun (`LightShadows.Soft` at LEVEL 3+, URP cascades configured by the fidelity ladder), ambient
from the sky dome rather than a flat colour, ACES tonemapping so highlights roll off instead of clipping, and
LEVEL 6 bloom only on genuinely emissive HDR surfaces (lamp lenses above 1.0). No second directional light is
ever added, because two suns produce crossed shadows that read as fake immediately.

## 6. Vegetation density and variation — a stand, not a lawn

**Reference:** a conifer stand is dense, irregular, and darker inside than at its edge; the ground under it is
litter, not grass.

**Rule:** the spawn ring (`SpawnForestRules`, 48 trees on a phone / 96 on a desktop, 12–90 m from the spawn,
minimum 6 m spacing, 8 m road keepout) plus the grove planner's three layers (canopy, mid, ground cover) with
per-instance tints, and `SurfaceTextureRules.ClusterShadeFor` darkening the inside of a grove by up to 14 %.
All placements sit flush on the raycast ground, never at y = 0.

## How to see it

1. Build `VerticalSlice` (`Tools/Build` scene generator) and drive from the garage spawn.
2. Reference points on the Moto G45:
   * spawn: 48 pines in a ring, deer ahead-left and ahead-right, six-plus birds overhead, ground gravel/dirt
     with visible aggregate and a soft shadow pool under every trunk;
   * the gravel road: crown sheen in rain, matte when dry, normal detail visible at 2 m;
   * the treeline: darker at the base (contact discs) and bluer with distance (fog);
   * night: beams visible only after the sun drops below 4° (`ShaderPolicy.DaylightExitDegrees`), lamp lenses
     additive rather than white rectangles.
3. If a surface is magenta, the shader is not in `RuntimeShaderCatalog.Pinned` or the device could not compile
   it: `ShaderGuard.RepairScene()` logs it once and moves the renderer to URP Lit. Magenta is never an accepted
   look, on any device.

## Deliberate limits

* No HDRI: the procedural `Wayfinder/Sky` dome gives a physically-plausible gradient for 5–20 MB less than a
  4K CC0 HDR per device.
* No foliage alpha cards: the pines are solid low-poly meshes whose silhouette is authored, which keeps the
  instanced batches cheap and avoids overdraw on a mobile GPU.
* No screen-space AO: contact discs plus the sky-lit ambient produce the grounding cue at a fraction of the
  cost, and `AmbientOcclusionSettings` keeps the URP AO path available at LEVEL 3+ on desktop only.
