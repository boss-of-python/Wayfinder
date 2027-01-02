namespace Wayfinder.Core
{
    /// <summary>
    /// Which shader a runtime material is allowed to use, per platform.
    ///
    /// <para>
    /// BUG 3 on the Moto G45: trees, ground and props were painted <b>magenta</b> on the phone while the editor
    /// looked perfect. The editor runs every <c>Wayfinder/*</c> shader through Unity's shader compiler for the
    /// desktop graphics API; an Android player compiles its own variant per device GPU, and a custom lit shader
    /// that fails that compile (a missing <c>#pragma multi_compile_instancing</c>, an unsupported half-precision
    /// path, a Unity 6 URP keyword the shader does not declare) still reports <c>Shader.isSupported == true</c>
    /// inside the editor but draws the magenta error shader on the device.
    /// </para>
    ///
    /// <para>
    /// The rule this file encodes is deliberately blunt: <b>on an Android player every lit surface uses stock
    /// URP Lit</b> — which the device is guaranteed to run, is instanced, and is the shader the art was authored
    /// against — and the Wayfinder shaders are only used where a stock shader cannot do the job at all (the sky
    /// dome, the water surface, the weather streaks, the soft light cone), each of which already reports
    /// "unusable" and is skipped rather than drawn wrong. An editor session and every other platform keep the
    /// Wayfinder shaders, so the richer desktop look is unchanged.
    /// </para>
    ///
    /// Engine-free: platform is passed in, so the policy is proved headlessly.
    /// </summary>
    public static class ShaderPolicy
    {
        /// <summary>The stock lit shader every target can run.</summary>
        public const string StockLitShader = RuntimeShaderCatalog.UrpLit;

        /// <summary>
        /// True when lit materials must use stock URP Lit instead of the Wayfinder lit shaders. Android players
        /// only: an editor session (including a headless test run) must keep the authored look.
        /// </summary>
        public static bool PreferStockLit(bool isEditor, bool isAndroid) => isAndroid && !isEditor;

        /// <summary>The shader name a lit, GPU-instanced batch should resolve to.</summary>
        public static string InstancedLitName(bool preferStock) =>
            preferStock ? StockLitShader : RuntimeShaderCatalog.InstancedLit;

        /// <summary>The shader name the streamed ground should resolve to.</summary>
        public static string GroundLitName(bool preferStock) =>
            preferStock ? StockLitShader : RuntimeShaderCatalog.GroundLit;

        /// <summary>
        /// True when a material's shader is a Wayfinder lit shader that a stock-lit platform must not use. Used by
        /// <c>ShaderGuard</c> to decide whether a *supported* shader still has to be swapped on Android.
        /// </summary>
        public static bool IsWayfinderLitShader(string shaderName) =>
            shaderName == RuntimeShaderCatalog.InstancedLit || shaderName == RuntimeShaderCatalog.GroundLit;

        /// <summary>
        /// True when a light cone may be drawn at all on this frame. Cones are a night-time effect: with the sun
        /// more than <see cref="DaylightExitDegrees"/> above the horizon they are invisible in reality and were
        /// two opaque white blobs on the phone. On Android they are only drawn when the authored
        /// <c>Wayfinder/SoftCone</c> shader actually compiled — there is no stock-shader fallback, because a stock
        /// lit cone is exactly the white blob this rule exists to prevent.
        /// </summary>
        public static bool ConeAllowed(bool isAndroid, bool softConeUsable, float sunElevationDegrees) =>
            !IsDaylight(sunElevationDegrees) && (!isAndroid || softConeUsable);

        /// <summary>The sun elevation above which a volumetric cone is invisible anyway.</summary>
        public const float DaylightExitDegrees = 4f;

        /// <summary>
        /// True while the sun is up. Matches <c>AtmosphereMoteRules.FireflyMaxSunElevationDeg</c>: the same
        /// threshold already decides when the fireflies go to bed.
        /// </summary>
        public static bool IsDaylight(float sunElevationDegrees) => sunElevationDegrees > DaylightExitDegrees;

        /// <summary>
        /// True when the vehicle's emissive lamp quads and headlight spots should be lit. Lamps are a night-time
        /// effect too: at noon the two HDR quads were drawn as flat white/black rectangles on the bonnet.
        /// </summary>
        public static bool LampsWanted(float sunElevationDegrees) => sunElevationDegrees <= DaylightExitDegrees;
    }
}
