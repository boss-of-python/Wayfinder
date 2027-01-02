namespace Wayfinder.Core
{
    /// <summary>
    /// Which PBR catalog surfaces are "ground", and therefore eligible for the
    /// Wayfinder ground shader (height fog, LEVEL 5 wetness, LEVEL 8 rain ripples).
    ///
    /// Engine-free on purpose: the material builder is editor code and the
    /// presentation layer is Unity code, but the decision itself is a content rule
    /// that the headless tests can pin — a new terrain surface added to the catalog
    /// without being listed here fails a test instead of silently staying on URP Lit.
    /// </summary>
    public static class PbrGroundShaderRules
    {
        /// <summary>Catalog ids that describe terrain/road surfaces.</summary>
        public static readonly string[] GroundSurfaceIds =
        {
            "asphalt_broken", "dirt_trail", "gravel", "granite_rock",
            "mud_wetland", "sand_dune", "snow_packed", "ice_surface",
        };

        /// <summary>Surfaces that must NOT take the ground shader (walls, props, paint).</summary>
        public static readonly string[] NeverGroundSurfaceIds =
        {
            "brick_wall", "concrete_paving", "painted_metal", "glass_dark", "vehicle_paint_hero", "rubber_tyre",
        };

        public static bool IsGroundSurface(string materialId) => Contains(GroundSurfaceIds, materialId);

        public static bool IsNeverGroundSurface(string materialId) => Contains(NeverGroundSurfaceIds, materialId);

        /// <summary>
        /// True when the builder should try the ground shader for this catalog id.
        /// It still falls back to URP Lit when <c>Shader.Find</c> cannot resolve it.
        /// </summary>
        public static bool UseGroundShader(string materialId) => IsGroundSurface(materialId);

        static bool Contains(string[] ids, string materialId)
        {
            if (string.IsNullOrEmpty(materialId)) return false;
            for (int i = 0; i < ids.Length; i++)
                if (ids[i] == materialId) return true;
            return false;
        }
    }
}
