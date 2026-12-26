// ---------------------------------------------------------------------------------------------
// Unity.RenderPipelines.Core.Runtime (STUB) — com.unity.render-pipelines.core
//
// Volume / VolumeProfile / VolumeParameter<T> live HERE in real Unity
// (namespace UnityEngine.Rendering), NOT in CoreModule and NOT in the URP
// Runtime assembly. They were stubbed inside CoreModule until cloud run
// 51942543479 (2026-12-26) failed with CS0246 VolumeProfile/Volume/
// VolumeParameter<> because Wayfinder.Presentation referenced only the URP
// Runtime assembly — and Unity asmdef references are not transitive
// (the PR #15 bug class). Keeping these types in their real assembly stub
// makes unity_type_check.py enforce the direct reference.
// ---------------------------------------------------------------------------------------------

using System;

namespace UnityEngine.Rendering
{
    public abstract class VolumeParameter<T>
    {
        protected VolumeParameter(T value) { this.value = value; }
        public T value { get; set; }
        public bool overrideState { get; set; }
    }

    public sealed class MinFloatParameter : VolumeParameter<float>
    {
        public MinFloatParameter(float value, float min, bool overrideState = false) : base(value) { this.overrideState = overrideState; }
    }

    public sealed class ClampedFloatParameter : VolumeParameter<float>
    {
        public ClampedFloatParameter(float value, float min, float max, bool overrideState = false) : base(value) { this.overrideState = overrideState; }
    }

    public sealed class BoolParameter : VolumeParameter<bool>
    {
        public BoolParameter(bool value, bool overrideState = false) : base(value) { this.overrideState = overrideState; }
    }

    public sealed class ColorParameter : VolumeParameter<UnityEngine.Color>
    {
        public ColorParameter(UnityEngine.Color value, bool overrideState = false) : base(value) { this.overrideState = overrideState; }
    }

    public abstract class VolumeComponent : ScriptableObject
    {
        public bool active { get; set; }
    }

    public class VolumeProfile : ScriptableObject
    {
        public T Add<T>(bool overrideState = true) where T : VolumeComponent => throw new NotImplementedException();
        public bool TryGet<T>(out T component) where T : VolumeComponent => throw new NotImplementedException();
    }

    public class Volume : Behaviour
    {
        public VolumeProfile profile { get; set; }
        public VolumeProfile sharedProfile { get; set; }
        public bool isGlobal { get; set; }
        public float weight { get; set; }
        public float priority { get; set; }
    }
}
