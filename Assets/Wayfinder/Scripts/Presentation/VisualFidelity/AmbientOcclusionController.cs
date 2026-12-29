using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Prompt 5 / LEVEL 4 ambient occlusion, engine half: finds URP's
    /// ScreenSpaceAmbientOcclusion renderer feature on the active renderer asset
    /// and drives it from <see cref="AmbientOcclusionSettings"/>.
    ///
    /// Everything here is reflection, on purpose:
    ///   * the feature type lives in URP's runtime assembly but its <c>Settings</c>
    ///     class is not a stable public API across 14/16/17, and
    ///   * <c>ScriptableRendererData.rendererFeatures</c> / the URP asset's
    ///     renderer-data list are internal in several URP versions.
    /// Reflection therefore lets a missing member degrade to a clear warning
    /// (KI-055) instead of a compile break on the next package bump. The feature
    /// itself is attached at author time by
    /// <c>Assets/Wayfinder/Scripts/Editor/UrpAmbientOcclusionSetup.cs</c>.
    ///
    /// Sky-light-only rule: URP's SSAO must never darken direct sun, lamps or
    /// emissives, so <c>DirectLightingStrength</c> is pinned to 0 and the pass is
    /// fed DepthNormals (it needs normals at LEVEL 4 anyway for the terrain).
    /// </summary>
    public static class AmbientOcclusionController
    {
        /// <summary>URP's AO renderer-feature type name (matched by simple name).</summary>
        public const string FeatureTypeName = "ScreenSpaceAmbientOcclusion";
        /// <summary>SSAO only darkens the ambient/sky term (prompt 5).</summary>
        public const float DirectLightingStrength = 0f;

        static UnityEngine.Object _cachedFeature;
        static bool _warnedMissing;

        /// <summary>The renderer data asset the active URP asset uses (may be null).</summary>
        public static ScriptableRendererData ActiveRendererData()
        {
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            return asset != null ? RendererDataOf(asset) : null;
        }

        /// <summary>First renderer data of a URP asset (reflection: internal list).</summary>
        public static ScriptableRendererData RendererDataOf(UnityEngine.Object asset)
        {
            if (asset == null) return null;
            var type = asset.GetType();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            var list = type.GetField("m_RendererDataList", flags)?.GetValue(asset) as IList;
            if (list == null)
            {
                var prop = type.GetProperty("scriptableRendererData", flags);
                if (prop != null)
                {
                    var data = prop.GetValue(asset, null) as ScriptableRendererData;
                    if (data != null) return data;
                }
            }
            if (list != null && list.Count > 0) return list[0] as ScriptableRendererData;
            return null;
        }

        /// <summary>The SSAO feature instance on a renderer data asset, or null.</summary>
        public static UnityEngine.Object FindFeature(ScriptableRendererData data)
        {
            if (data == null) return null;
            if (_cachedFeature != null) return _cachedFeature;

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            object features = null;
            var property = data.GetType().GetProperty("rendererFeatures", flags);
            if (property != null) features = property.GetValue(data, null);
            if (features == null)
                features = data.GetType().GetField("m_RendererFeatures", flags)?.GetValue(data);

            if (features is IList list)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var feature = list[i] as UnityEngine.Object;
                    if (feature != null && feature.GetType().Name.Contains(FeatureTypeName))
                    {
                        _cachedFeature = feature;
                        return feature;
                    }
                }
            }
            return null;
        }

        /// <summary>Forgets the cached feature (after a renderer asset swap).</summary>
        public static void ResetCache() => _cachedFeature = null;

        /// <summary>
        /// Applies a level's AO. Returns false when the project has no SSAO
        /// feature at all — the driver then warns once and the level simply keeps
        /// its contact shadow, which is the mobile fallback.
        /// </summary>
        public static bool Apply(AmbientOcclusionSettings settings, out string note)
        {
            note = string.Empty;
            var feature = FindFeature(ActiveRendererData());
            if (feature == null)
            {
                if (!_warnedMissing)
                {
                    _warnedMissing = true;
                    Debug.LogWarning("[Wayfinder] No ScreenSpaceAmbientOcclusion renderer feature found; " +
                                     "LEVEL 4+ keeps its contact shadow but runs no SSAO (see UrpAmbientOcclusionSetup).");
                }
                note = "ssao-feature-missing";
                return false;
            }

            bool active = SetFeatureActive(feature, settings.Enabled);
            if (!settings.Enabled)
            {
                note = "ssao off";
                return active;
            }

            // Settings live in a private field on the feature and their type is not
            // a stable public API, so write them by reflection. A URP revision that
            // renames a member simply leaves that field untouched (touched < 4) —
            // the pass still runs, which is the graceful degradation KI-055 wants.
            int touched = WriteSettings(feature, settings);
            note = touched > 0
                ? string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "ssao radius {0:0.##}m x{1} samples ({2} fields)", settings.LargeRadiusMeters,
                    settings.SampleCount, touched)
                : "ssao active (settings not writable on this URP)";
            return active;
        }

        /// <summary>Enables/disables a renderer feature without referencing URP internals
        /// (property, then backing field, then SetActive(bool), in that order).</summary>
        public static bool SetFeatureActive(UnityEngine.Object feature, bool active)
        {
            if (feature == null) return false;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var type = feature.GetType();

            var property = type.GetProperty("isActive", flags);
            if (property != null && property.CanWrite)
            {
                property.SetValue(feature, active, null);
                return true;
            }
            var field = type.GetField("m_Active", flags) ?? type.GetField("isActive", flags);
            if (field != null && field.FieldType == typeof(bool))
            {
                field.SetValue(feature, active);
                return true;
            }
            var method = type.GetMethod("SetActive", flags, null, new[] { typeof(bool) }, null);
            if (method != null)
            {
                method.Invoke(feature, new object[] { active });
                return true;
            }
            return false;
        }

        /// <summary>Writes radius/intensity/direct-lighting/after-opaque into the
        /// feature's settings object. Returns how many members were found (0..4).</summary>
        public static int WriteSettings(UnityEngine.Object feature, AmbientOcclusionSettings settings)
        {
            if (feature == null) return 0;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var type = feature.GetType();
            var field = type.GetField("m_Settings", flags) ?? type.GetField("settings", flags);
            object boxed = field != null ? field.GetValue(feature) : null;
            if (boxed == null) return 0;

            int touched = 0;
            touched += SetMember(boxed, "Radius", settings.LargeRadiusMeters);
            touched += SetMember(boxed, "Intensity", settings.Intensity);
            touched += SetMember(boxed, "DirectLightingStrength", DirectLightingStrength);
            touched += SetMember(boxed, "AfterOpaque", true);

            // A struct settings value is boxed: copy the writes back to the feature.
            if (field.FieldType.IsValueType) field.SetValue(feature, boxed);
            return touched;
        }

        /// <summary>Sets a field or property whose name contains
        /// <paramref name="nameFragment"/>; 1 on success, 0 when the member is absent.</summary>
        public static int SetMember(object target, string nameFragment, object value)
        {
            if (target == null || value == null) return 0;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var type = target.GetType();

            for (var t = type; t != null; t = t.BaseType)
            {
                var fields = t.GetFields(flags);
                for (int i = 0; i < fields.Length; i++)
                {
                    var candidate = fields[i];
                    if (candidate.Name.IndexOf(nameFragment, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (!Coerce(value, candidate.FieldType, out object coerced)) continue;
                    candidate.SetValue(target, coerced);
                    return 1;
                }
                var properties = t.GetProperties(flags);
                for (int i = 0; i < properties.Length; i++)
                {
                    var candidate = properties[i];
                    if (!candidate.CanWrite) continue;
                    if (candidate.Name.IndexOf(nameFragment, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (!Coerce(value, candidate.PropertyType, out object coerced)) continue;
                    candidate.SetValue(target, coerced, null);
                    return 1;
                }
            }
            return 0;
        }

        static bool Coerce(object value, Type target, out object coerced)
        {
            coerced = value;
            if (target == typeof(float)) { coerced = Convert.ToSingle(value); return true; }
            if (target == typeof(int)) { coerced = Convert.ToInt32(value); return true; }
            if (target == typeof(bool)) { coerced = Convert.ToBoolean(value); return true; }
            return target.IsInstanceOfType(value);
        }
    }
}
