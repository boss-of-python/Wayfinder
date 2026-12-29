// Unity.RenderPipelines.Core.Runtime (STUB) — com.unity.render-pipelines.core 17.3.0
using System;
using UnityEngine;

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

    public sealed class ColorParameter : VolumeParameter<Color>
    {
        public ColorParameter(Color value, bool overrideState = false) : base(value) { this.overrideState = overrideState; }
    }

    public sealed class Vector4Parameter : VolumeParameter<Vector4>
    {
        public Vector4Parameter(Vector4 value, bool overrideState = false) : base(value) { this.overrideState = overrideState; }
    }

    public sealed class Vector2Parameter : VolumeParameter<Vector2>
    {
        public Vector2Parameter(Vector2 value, bool overrideState = false) : base(value) { this.overrideState = overrideState; }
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
