using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Wayfinder.Presentation;

namespace Wayfinder.Editor
{
    /// <summary>
    /// Prompt 5 / LEVEL 4: attaches URP's ScreenSpaceAmbientOcclusion renderer
    /// feature to <c>WayfinderRenderer.asset</c> and configures it for sky-light-only
    /// darkening (DepthNormals source, after-opaque resolve, direct-lighting
    /// strength 0) — KI-055.
    ///
    /// Everything is reflection plus SerializedObject because URP's SSAO settings
    /// type is not public API across 14/16/17. A URP version that renames a member
    /// therefore logs a warning and keeps going; it must never fail the cloud build
    /// (the same rule ProjectSetup already follows for PostProcessData).
    /// </summary>
    public static class UrpAmbientOcclusionSetup
    {
        const string FeatureTypeName = "UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusion";
        const string UniversalAssembly = "Unity.RenderPipelines.Universal.Runtime";
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        /// <summary>Adds the feature if it is missing and stamps the LEVEL 4 settings.</summary>
        public static bool Ensure(UniversalRendererData renderer, out string summary)
        {
            summary = "ssao: no renderer asset";
            if (renderer == null) return false;

            try
            {
                var feature = AmbientOcclusionController.FindFeature(renderer);
                if (feature == null)
                {
                    var type = Type.GetType(FeatureTypeName + ", " + UniversalAssembly)
                               ?? Type.GetType(FeatureTypeName);
                    if (type == null)
                    {
                        summary = "ssao: feature type unavailable in this URP";
                        Debug.LogWarning("[Wayfinder] " + summary + "; LEVEL 4 falls back to the contact shadow only.");
                        return false;
                    }
                    feature = ScriptableObject.CreateInstance(type);
                    feature.name = "Screen Space Ambient Occlusion (Wayfinder)";
                    if (!AddFeature(renderer, feature))
                    {
                        summary = "ssao: could not attach the renderer feature";
                        UnityEngine.Object.DestroyImmediate(feature);
                        return false;
                    }
                    AssetDatabase.AddObjectToAsset(feature, renderer);
                    EditorUtility.SetDirty(renderer);
                    AssetDatabase.SaveAssets();
                    AmbientOcclusionController.ResetCache();
                }

                // Stamp the LEVEL 4 numbers onto the feature now, so the very first
                // play session already matches what the driver will push.
                var settings = AmbientOcclusionSettings.FromProfile(VisualFidelityProfile.ForLevel(4),
                    VisualFidelityTier.High);
                int written = AmbientOcclusionController.WriteSettings(feature, settings);
                // SSAO must sample DepthNormals and resolve after opaque geometry for
                // the contact shadow to read on the terrain it sits on.
                WriteEnum(feature);
                AmbientOcclusionController.SetFeatureActive(feature, true);
                EditorUtility.SetDirty(feature);

                summary = written > 0
                    ? string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "ssao: attached, {0} setting(s) written", written)
                    : "ssao: attached (settings not writable on this URP)";
                Debug.Log("[Wayfinder] " + summary + ".");
                return true;
            }
            catch (Exception ex)
            {
                summary = "ssao: " + ex.GetType().Name + " — " + ex.Message;
                Debug.LogWarning("[Wayfinder] " + summary);
                return false;
            }
        }

        /// <summary>Appends the feature to the renderer's serialized feature list.</summary>
        static bool AddFeature(UniversalRendererData renderer, UnityEngine.Object feature)
        {
            var serialized = new SerializedObject(renderer);
            var list = serialized.FindProperty("m_RendererFeatures");
            if (list == null) return false;

            int index = list.arraySize;
            list.arraySize = index + 1;
            list.GetArrayElementAtIndex(index).objectReferenceValue = feature;

            // URP keeps a parallel map of feature -> local id; keeping it in step is
            // what makes the inspector and a reimport keep the feature.
            var map = serialized.FindProperty("m_RendererFeatureMap");
            if (map != null)
            {
                int mapIndex = map.arraySize;
                map.arraySize = mapIndex + 1;
                map.GetArrayElementAtIndex(mapIndex).longValue = feature.GetInstanceID();
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        /// <summary>Pushes SSAO's source/after-opaque settings where the fields exist.</summary>
        static void WriteEnum(UnityEngine.Object feature)
        {
            var serialized = new SerializedObject(feature);
            var path = serialized.FindProperty("m_Settings");
            if (path == null) return;
            // m_AfterOpaque is a bool in URP 17; m_Source is an enum whose value 1 is
            // DepthNormals on every shipping version. Both are best-effort.
            var afterOpaque = path.FindPropertyRelative("m_AfterOpaque");
            if (afterOpaque != null && afterOpaque.propertyType == SerializedPropertyType.Boolean)
                afterOpaque.boolValue = true;
            var normalSamples = path.FindPropertyRelative("m_NormalSamples");
            if (normalSamples != null && normalSamples.propertyType == SerializedPropertyType.Enum)
                normalSamples.enumValueIndex = 1;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
