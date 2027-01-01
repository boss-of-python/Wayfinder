namespace Wayfinder.Core
{
    /// <summary>
    /// Every shader name this project resolves with <c>Shader.Find(name)</c> at RUN
    /// TIME, kept in one place so the editor can pin exactly those into
    /// <c>GraphicsSettings.m_AlwaysIncludedShaders</c> (KI-060).
    ///
    /// A player build strips any shader that no material, scene or <c>Resources</c>
    /// entry references, and <c>Shader.Find</c> then returns null on the device while
    /// still working perfectly in the editor. Three of these are Wayfinder's own
    /// shaders; the rest are URP/built-in shaders this project only ever reaches
    /// through a name lookup (skybox, contact shadows, lamp lenses, wheel spray,
    /// streamed prop fallbacks).
    ///
    /// <see cref="Pinned"/> is what the build must include; <see cref="Optional"/>
    /// names may legitimately not exist (a URP-only project has no built-in
    /// <c>Standard</c>), so they are looked up but never required.
    /// </summary>
    public static class RuntimeShaderCatalog
    {
        // ---- Wayfinder's own shaders (Assets/Wayfinder/Shaders) --------------------
        public const string WeatherStreaks = "Wayfinder/WeatherStreaks";
        public const string SoftCone = "Wayfinder/SoftCone";
        public const string InstancedLit = "Wayfinder/InstancedLit";
        public const string GroundLit = "Wayfinder/GroundLit";
        /// <summary>Phase H1 procedural sky dome (AtmosphericSkyView, LEVEL 5+).</summary>
        public const string Sky = "Wayfinder/Sky";
        /// <summary>Phase H3 animated water (WaterSurfaceView, LEVEL 5+).</summary>
        public const string Water = "Wayfinder/Water";

        // ---- URP / built-in shaders reached only by name ---------------------------
        public const string UrpUnlit = "Universal Render Pipeline/Unlit";
        public const string UrpSimpleLit = "Universal Render Pipeline/Simple Lit";
        public const string UrpLit = "Universal Render Pipeline/Lit";
        public const string ProceduralSkybox = "Skybox/Procedural";
        public const string SpritesDefault = "Sprites/Default";
        public const string Standard = "Standard";

        /// <summary>Names the player build must contain (see <c>ProjectSetup</c>).</summary>
        public static readonly string[] Pinned =
        {
            WeatherStreaks,
            SoftCone,
            InstancedLit,
            GroundLit,
            Sky,
            Water,
            UrpUnlit,
            UrpSimpleLit,
            UrpLit,
            ProceduralSkybox,
            SpritesDefault,
        };

        /// <summary>Names looked up as fallbacks; a missing one is not an error.</summary>
        public static readonly string[] Optional =
        {
            Standard,
        };

        public static bool IsPinned(string shaderName)
        {
            if (string.IsNullOrEmpty(shaderName)) return false;
            for (int i = 0; i < Pinned.Length; i++)
                if (Pinned[i] == shaderName) return true;
            return false;
        }

        public static bool IsOptional(string shaderName)
        {
            if (string.IsNullOrEmpty(shaderName)) return false;
            for (int i = 0; i < Optional.Length; i++)
                if (Optional[i] == shaderName) return true;
            return false;
        }

        /// <summary>True when the name is known to the catalog at all.</summary>
        public static bool Contains(string shaderName) => IsPinned(shaderName) || IsOptional(shaderName);
    }
}
