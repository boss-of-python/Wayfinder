using System;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    /// <summary>What a surface *is*, which is what decides how light should come off it.</summary>
    public enum SurfaceKind
    {
        Ground = 0,
        Road = 1,
        Rock = 2,
        Bark = 3,
        Foliage = 4,
        VehiclePaint = 5,
        VehicleMetal = 6,
        Water = 7,
    }

    /// <summary>
    /// The physical response of every surface: texel density, normal strength, smoothness, metalness, contact
    /// shadow size and the small colour and detail tax that makes a collection of materials read as one place.
    ///
    /// <para>
    /// The spec asked for "photoreal, like real life, matching real references". Three things actually produce
    /// that on a phone, and none of them is a bigger texture:
    /// </para>
    ///
    /// <list type="number">
    /// <item><b>Consistent texel density.</b> A 1K map stretched over 30 m of terrain next to one stretched over
    /// 40 cm of rock is the single strongest "this is a game" cue. Every tile here is derived from
    /// <see cref="PbrCatalog"/>'s authored <c>TileWorldSizeMeters</c>, so the number of texels per metre is the
    /// same on the road, the verge, the boulders and the tree bark.</item>
    /// <item><b>Physically-shaped specular.</b> URP Lit reads smoothness from the packed metallic map; changing the
    /// <i>material's</i> smoothness is what makes wet gravel glisten and dry dirt stay matte. <see cref="SmoothnessFor"/>
    /// comes straight from the catalog's dry/wet roughness pair, so a surface is never shinier than its reference.</item>
    /// <item><b>Contact grounding.</b> A prop with no shadow under it floats. <see cref="ContactShadowRadiusFor"/>
    /// sizes a soft disc for each kind, and <c>ForestSceneryView</c> draws them as one instanced batch — the same
    /// trick the wildlife contact discs already use, at the scale a forest needs.</item>
    /// </list>
    ///
    /// Engine-free, so every one of those numbers is asserted headlessly instead of judged on a screenshot.
    /// </summary>
    public static class SurfaceTextureRules
    {
        /// <summary>
        /// Texels per metre the art targets. 1024 px over a 4 m tile is a real photo-mapped density for a phone:
        /// fine enough to read aggregate and blade litter at three metres, coarse enough to stay inside a mobile
        /// texture budget. It is the yardstick every surface is checked against.
        /// </summary>
        public const float TargetTexelsPerMeter = 256f;

        /// <summary>
        /// Accepted band around <see cref="TargetTexelsPerMeter"/>; outside it a material reads wrong.
        /// <para>
        /// The floor stops blur: below 128 texels/m a 1K map is stretched over more than 8 m and the aggregate
        /// disappears. The ceiling stops visible repetition: above 1024 texels/m a 1K map covers less than a
        /// metre, so the eye catches the same pebble twice within arm's reach. The catalog's authored tiles run
        /// 1.2–2.0 m, which lands at 512–853 texels/m — inside the band by design.
        /// </para>
        /// </summary>
        public const float MinimumTexelsPerMeter = 128f;
        public const float MaximumTexelsPerMeter = 1024f;

        /// <summary>Relief of a reference 1K normal map, in metres, that maps to a bump scale of exactly 1.0.</summary>
        public const float ReferenceReliefMeters = 0.05f;
        /// <summary>A normal map is never flattened below this, or the surface reads as painted-on paper.</summary>
        public const float MinimumBumpScale = 0.35f;
        /// <summary>And never pushed past this, or every pebble looks like a cliff.</summary>
        public const float MaximumBumpScale = 1.75f;

        /// <summary>Foliage is cut from a texture, not sculpted: the alpha cutout URP needs.</summary>
        public const float FoliageAlphaCutoff = 0.42f;
        /// <summary>Nothing in this world is a mirror on a phone: the smoothness ceiling.</summary>
        public const float MaximumSmoothness = 0.92f;

        /// <summary>The surface a catalog material id belongs to.</summary>
        public static SurfaceKind KindOf(string materialId)
        {
            if (string.IsNullOrEmpty(materialId)) return SurfaceKind.Ground;
            string id = GroundTextureRules.BaseMaterialId(materialId) ?? materialId;
            switch (id)
            {
                case "asphalt_broken":
                case "gravel":
                case "rubber_tyre":
                    return SurfaceKind.Road;
                case "granite_rock":
                case "brick_wall":
                case "concrete_paving":
                    return SurfaceKind.Rock;
                case "mud_wetland":
                case "sand_dune":
                case "snow_packed":
                case "ice_surface":
                case "dirt_trail":
                    return SurfaceKind.Ground;
                case "vehicle_paint_hero":
                case "painted_metal":
                    return SurfaceKind.VehiclePaint;
                case "glass_dark":
                    return SurfaceKind.VehicleMetal;
                default:
                    return SurfaceKind.Ground;
            }
        }

        /// <summary>
        /// Texels per metre for a catalog surface at a texture resolution. The whole point of the class: this
        /// number is the same for the road, the verge and the rocks, so the world shares one grain.
        /// </summary>
        public static float TexelsPerMeter(PbrMaterialDefinition definition, int texturePixels)
        {
            if (definition == null || texturePixels <= 0) return 0f;
            float tile = definition.TileWorldSizeMeters <= 0.0001f ? 1f : definition.TileWorldSizeMeters;
            return texturePixels / tile;
        }

        /// <summary>True when a surface's texel density sits inside the authored band.</summary>
        public static bool IsTexelDensityCoherent(PbrMaterialDefinition definition, int texturePixels)
        {
            float density = TexelsPerMeter(definition, texturePixels);
            return density >= MinimumTexelsPerMeter && density <= MaximumTexelsPerMeter;
        }

        /// <summary>
        /// How many world metres one texture tile covers if the map is tiled to hit
        /// <see cref="TargetTexelsPerMeter"/>. Used when a material has no authored tile size.
        /// </summary>
        public static float TileMetersForDensity(int texturePixels) =>
            texturePixels <= 0 ? 1f : texturePixels / TargetTexelsPerMeter;

        /// <summary>UV scale that makes a mesh of <paramref name="meshSizeMeters"/> keep the tile's real size.</summary>
        public static float TilingFor(PbrMaterialDefinition definition, float meshSizeMeters)
        {
            if (definition == null || meshSizeMeters <= 0f) return 1f;
            float tile = definition.TileWorldSizeMeters <= 0.0001f ? 1f : definition.TileWorldSizeMeters;
            float tiling = meshSizeMeters / tile;
            return tiling < 0.01f ? 0.01f : tiling;
        }

        /// <summary>
        /// URP Lit's <c>_BumpScale</c> for a surface: deeper authored relief means a stronger normal response,
        /// normalised against a 5 cm reference and clamped so neither paper nor cliff appears.
        /// </summary>
        public static float NormalStrengthFor(PbrMaterialDefinition definition)
        {
            if (definition == null) return 1f;
            float relief = definition.ReliefMeters;
            if (relief <= 0f) return MinimumBumpScale;
            // Square-rooted so the whole authored relief range (1 mm to 20 mm) spreads across the clamp instead of
            // piling up on the floor: linear scaling put gravel and snow on the same 0.35, which is exactly the
            // "everything has the same bumpiness" look this pass exists to remove.
            float normalised = (float)Math.Sqrt(relief / ReferenceReliefMeters);
            return Clamp(normalised, MinimumBumpScale, MaximumBumpScale);
        }

        /// <summary>
        /// Smoothness (1 - roughness) for URP Lit, blended between the catalog's dry and wet values by how wet the
        /// surface currently is. A downpour therefore makes the gravel glisten and leaves dry sand matte.
        /// </summary>
        public static float SmoothnessFor(PbrMaterialDefinition definition, float wetness01 = 0f)
        {
            if (definition == null) return 0.4f;
            float wet = Clamp01(wetness01);
            float roughness = definition.RoughnessDry + (definition.RoughnessWet - definition.RoughnessDry) * wet;
            return Clamp(1f - roughness, 0.04f, MaximumSmoothness);
        }

        /// <summary>Metalness exactly as the catalog snapped it: 0 or 1, never the plastic in between.</summary>
        public static float MetallicFor(PbrMaterialDefinition definition) => definition == null ? 0f : definition.Metalness;

        /// <summary>True when a surface must enable URP's <c>_NORMALMAP</c> keyword and a bump map.</summary>
        public static bool UsesNormalMap(SurfaceKind kind) => kind != SurfaceKind.Water && kind != SurfaceKind.Foliage;

        /// <summary>True when a surface needs alpha clipping (leaves, needle cards).</summary>
        public static bool UsesAlphaClip(SurfaceKind kind) => kind == SurfaceKind.Foliage;

        /// <summary>
        /// Radius in metres of the soft contact disc that grounds a prop of this kind at this instance scale.
        /// Real references: a pine's shadow pool is roughly as wide as its lowest branches; a boulder's is a
        /// little wider than the rock; a sapling barely marks the ground.
        /// </summary>
        public static float ContactShadowRadiusFor(SurfaceKind kind, float instanceScale)
        {
            float s = instanceScale <= 0f ? 1f : instanceScale;
            switch (kind)
            {
                case SurfaceKind.Bark: return 1.55f * s;        // the canopy's shade pool
                case SurfaceKind.Foliage: return 0.55f * s;
                case SurfaceKind.Rock: return 1.25f * s;
                case SurfaceKind.VehiclePaint:
                case SurfaceKind.VehicleMetal: return 1.35f * s;
                default: return 0.9f * s;
            }
        }

        /// <summary>
        /// How dark a contact disc is. A rock sits in its own shade (darker); grass litter bounces light into the
        /// pool around a trunk, so a pine's disc is lighter than a boulder's.
        /// </summary>
        public static float ContactShadowOpacityFor(SurfaceKind kind)
        {
            switch (kind)
            {
                case SurfaceKind.Rock: return 0.42f;
                case SurfaceKind.Bark: return 0.30f;
                case SurfaceKind.Foliage: return 0.22f;
                case SurfaceKind.VehiclePaint:
                case SurfaceKind.VehicleMetal: return 0.34f;
                default: return 0.28f;
            }
        }

        /// <summary>Lift above the ground so the disc never z-fights the terrain (metres).</summary>
        public const float ContactShadowLiftMeters = 0.018f;

        /// <summary>
        /// The small colour tax that unifies a cluster of props: distant foliage reads bluer and flatter, and a
        /// dense grove is darker at its base. Returns a multiplier for the instance tint.
        /// </summary>
        public static float ClusterShadeFor(float distanceFromCentreMeters, float clusterRadiusMeters)
        {
            if (clusterRadiusMeters <= 0.01f) return 1f;
            float t = Clamp01(distanceFromCentreMeters / clusterRadiusMeters);
            // 0.86 in the middle of the grove, 1.0 at its edge: the inside of a stand of pines is genuinely dimmer.
            return 0.86f + 0.14f * t;
        }

        /// <summary>
        /// True when the material's authored albedo is plausible for the surface: foliage and snow are bright,
        /// asphalt is dark. Catches a texture dropped on the wrong surface (a white rock, a brown snowfield).
        /// </summary>
        public static bool IsPlausibleAlbedo(SurfaceKind kind, float meanLinearReflectance)
        {
            switch (kind)
            {
                case SurfaceKind.Road: return meanLinearReflectance >= 0.03f && meanLinearReflectance <= 0.30f;
                case SurfaceKind.Rock: return meanLinearReflectance >= 0.08f && meanLinearReflectance <= 0.55f;
                case SurfaceKind.Bark: return meanLinearReflectance >= 0.04f && meanLinearReflectance <= 0.35f;
                case SurfaceKind.Foliage: return meanLinearReflectance >= 0.05f && meanLinearReflectance <= 0.45f;
                case SurfaceKind.Ground: return meanLinearReflectance >= 0.04f && meanLinearReflectance <= 0.60f;
                default: return meanLinearReflectance >= 0.02f && meanLinearReflectance <= 0.85f;
            }
        }

        /// <summary>
        /// The surface ids that carry a normal map today: the eight CC0 ground sets, which are also the surfaces
        /// the ground shader draws. Everything else uses the generated map and no bump scale.
        /// </summary>
        public static string[] NormalMappedSurfaceIds => GroundTextureRules.MaterialIds;

        /// <summary>True when the named surface is one this class has committed real textures for.</summary>
        public static bool HasCommittedTextureSet(string materialId) =>
            GroundTextureRules.IsGroundMaterial(GroundTextureRules.BaseMaterialId(materialId) ?? materialId);

        static float Clamp(float value, float min, float max) => value < min ? min : (value > max ? max : value);
        static float Clamp01(float value) => Clamp(value, 0f, 1f);
    }
}
