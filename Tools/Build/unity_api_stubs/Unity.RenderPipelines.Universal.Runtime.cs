// ---------------------------------------------------------------------------------------------
// Unity.RenderPipelines.Universal.Runtime (STUB) — com.unity.render-pipelines.universal 17.3.0
//
// `UniversalRenderPipelineAsset.Create(ScriptableRendererData)` is public in URP 17 (verified
// against Unity-Technologies/Graphics, Packages/com.unity.render-pipelines.universal, 17.6.0).
// ---------------------------------------------------------------------------------------------

using System;

namespace UnityEngine.Rendering.Universal
{
    public abstract class ScriptableRendererData : UnityEngine.ScriptableObject
    {
        protected abstract UnityEngine.Rendering.Universal.ScriptableRenderer Create();
        internal virtual UnityEngine.Rendering.Universal.ScriptableRenderer GetRenderer() => throw new NotImplementedException();
    }

    public abstract class ScriptableRenderer
    {
        public abstract void Render(UnityEngine.Rendering.ScriptableRenderContext context, UnityEngine.Camera[] cameras);
    }

    public class UniversalRendererData : ScriptableRendererData
    {
        public PostProcessData postProcessData;
        public bool postProcessEnabled { get; set; }
        public RenderingMode renderingMode { get; set; }
        public bool depthPrimingMode => throw new NotImplementedException();
        protected override ScriptableRenderer Create() => throw new NotImplementedException();
        public enum RenderingMode { Forward = 0, Deferred = 1, ForwardPlus = 2 }
    }

    public class PostProcessData : UnityEngine.ScriptableObject
    {
        public object shaders;
    }

    public class UniversalRenderPipelineAsset : UnityEngine.Rendering.RenderPipelineAsset
    {
        public string assetVersion => throw new NotImplementedException();
        public string packageVersion => throw new NotImplementedException();
        public bool supportsTerrainHoles => throw new NotImplementedException();
        public bool supportsHDR { get; set; }
        public int msaaSampleCount { get; set; }
        public float renderScale { get; set; }
        public UpscalingFilterSelection upscalingFilter { get; set; }
        public float shadowDistance { get; set; }
        public int shadowCascadeCount { get; set; }
        public float cascade2Split { get; set; }
        public UnityEngine.Vector2 cascade3Split { get; set; }
        public UnityEngine.Vector3 cascade4Split { get; set; }
        public bool useSRPBatcher { get; set; }
        public bool supportsDynamicBatching { get; set; }
        public bool supportsMainLightShadows { get; set; }
        public bool supportsAdditionalLightShadows { get; set; }
        public bool supportsSoftShadows { get; set; }
        public bool supportsMixedLighting { get; set; }
        public bool useAdaptivePerformance { get; set; }
        public bool colorGradingMode => throw new NotImplementedException();
        public int colorGradingLutSize { get; set; }
        public bool useRenderGraph { get; set; }
        public static UniversalRenderPipelineAsset Create(ScriptableRendererData rendererData = null) =>
            throw new NotImplementedException();
        public enum UpscalingFilterSelection { Auto = 0, Linear = 1, Point = 2, FSR = 3, STP = 4, TAA = 5 }
    }

    public class UniversalRenderPipeline : UnityEngine.Rendering.RenderPipeline
    {
        public static UniversalRenderPipelineAsset asset => throw new NotImplementedException();
        protected override void Render(UnityEngine.Rendering.ScriptableRenderContext context, UnityEngine.Camera[] cameras) =>
            throw new NotImplementedException();
    }
    public enum TonemappingMode { None = 0, Neutral = 1, ACES = 2 }

    public sealed class TonemappingModeParameter : UnityEngine.Rendering.VolumeParameter<TonemappingMode>
    {
        public TonemappingModeParameter(TonemappingMode value, bool overrideState = false) : base(value) { this.overrideState = overrideState; }
    }

    public sealed class Tonemapping : UnityEngine.Rendering.VolumeComponent
    {
        public TonemappingModeParameter mode;
    }

    public sealed class Bloom : UnityEngine.Rendering.VolumeComponent
    {
        public UnityEngine.Rendering.MinFloatParameter threshold;
        public UnityEngine.Rendering.MinFloatParameter intensity;
        public UnityEngine.Rendering.ClampedFloatParameter scatter;
        public UnityEngine.Rendering.ColorParameter tint;
    }

    public sealed class ColorAdjustments : UnityEngine.Rendering.VolumeComponent
    {
        public UnityEngine.Rendering.ClampedFloatParameter postExposure;
        public UnityEngine.Rendering.ClampedFloatParameter hueShift;
        public UnityEngine.Rendering.ColorParameter colorFilter;
        public UnityEngine.Rendering.ClampedFloatParameter contrast;
        public UnityEngine.Rendering.ClampedFloatParameter saturation;
    }

    /// <summary>URP's per-range colour grading component. This is the URP-native
    /// equivalent of HDRP's SplitToning: shadows/midtones/highlights are tinted
    /// separately, which is how prompt 10's teal shadows + amber highlights are
    /// applied without a custom pass.</summary>
    public sealed class ShadowsMidtonesHighlights : UnityEngine.Rendering.VolumeComponent
    {
        public UnityEngine.Rendering.Vector4Parameter shadows;
        public UnityEngine.Rendering.Vector4Parameter midtones;
        public UnityEngine.Rendering.Vector4Parameter highlights;
        // Real URP 17 declares all four limits as MinFloatParameter (verified by the
        // cloud build, KI-059); they were wrongly stubbed as ClampedFloatParameter.
        public UnityEngine.Rendering.MinFloatParameter shadowsStart;
        public UnityEngine.Rendering.MinFloatParameter shadowsEnd;
        public UnityEngine.Rendering.MinFloatParameter highlightsStart;
        public UnityEngine.Rendering.MinFloatParameter highlightsEnd;
    }

    public sealed class Vignette : UnityEngine.Rendering.VolumeComponent
    {
        public UnityEngine.Rendering.ClampedFloatParameter intensity;
        public UnityEngine.Rendering.ClampedFloatParameter smoothness;
        public UnityEngine.Rendering.BoolParameter rounded;
        public UnityEngine.Rendering.ColorParameter color;
    }

    public sealed class FilmGrain : UnityEngine.Rendering.VolumeComponent
    {
        public UnityEngine.Rendering.ClampedFloatParameter intensity;
    }

    public sealed class ChromaticAberration : UnityEngine.Rendering.VolumeComponent
    {
        public UnityEngine.Rendering.ClampedFloatParameter intensity;
    }

    public sealed class UniversalAdditionalCameraData : UnityEngine.Behaviour
    {
        public bool renderPostProcessing { get; set; }
        public bool requiresDepthTexture { get; set; }
        public bool requiresOpaqueTexture { get; set; }
    }

}
