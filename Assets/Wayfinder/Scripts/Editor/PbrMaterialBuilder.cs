using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Wayfinder.Core;
using Wayfinder.Presentation;

namespace Wayfinder.Editor
{
    /// <summary>
    /// Builds the LEVEL 2 PBR assets from the engine-free generator: for every
    /// material in <see cref="PbrCatalog"/> it synthesises a real-sized
    /// heightfield (brick courses at 21 cm, paving joints at 40 cm, panel
    /// seams at 1 m…), derives colour/normal/roughness/AO from that single
    /// height source, and writes Texture2D assets + a URP Lit material under
    /// <c>Assets/Wayfinder/Generated/PbrMaterials/</c>. Albedo is sRGB-encoded
    /// on disk; normal/roughness/gloss maps stay linear. All maps use imported
    /// PNG assets so Unity can generate mipmaps and platform compression.
    ///
    /// Menu: Tools → Wayfinder → Build PBR Materials (LEVEL 2). SceneBuilder
    /// runs this before generating gameplay scenes so the runtime materials
    /// are included in the player build.
    /// Type-checked headlessly; never run in a real editor yet (KI-050).
    /// </summary>
    public static class PbrMaterialBuilder
    {
        public const string OutputDir = "Assets/Wayfinder/Generated/PbrMaterials";

        /// <summary>
        /// Which platform's budget this bake belongs to: the **active build target**, not the host operating
        /// system. A Linux CI editor building the Android APK must bake the 512 px phone set even though the
        /// editor process itself is a Linux standalone.
        /// </summary>
        public static BuildPlatformProfile BakePlatform
        {
            get
            {
                switch (EditorUserBuildSettings.activeBuildTarget)
                {
                    case BuildTarget.StandaloneWindows64:
                    case BuildTarget.StandaloneWindows:
                    case BuildTarget.StandaloneOSX:
                    case BuildTarget.StandaloneLinux64:
                        return BuildPlatformProfile.DesktopLaptop;
                    default:
                        return BuildPlatformProfile.MobilePhone;
                }
            }
        }

        /// <summary>The budget this bake is made under; the build log prints it.</summary>
        public static PlatformRealismBudget BakeBudget => PlatformRealismBudget.For(BakePlatform);

        /// <summary>
        /// Map size the next bake will use for a ground surface, for the build log and the tests: the baked
        /// target's budget at its own default LEVEL (512 px phone, 2048 px desktop).
        /// </summary>
        public static int GroundPixelsForThisBuild =>
            BakeBudget.AppliedTo(BakeBudget.DefaultVisualLevel).GroundTexturePixels;
        // Map size is per material now: PbrSetGenerator.TexturePixelsFor gives the eight ground surfaces
        // 512 px and three tileable detail octaves (Phase M5 Batch 2, Fallback C2), and everything else
        // the Phase G2 256 px field. LEVEL 0 and 1 never reach this builder at all.

        [MenuItem("Tools/Wayfinder/Build PBR Materials (LEVEL 2)")]
        public static void BuildAll() => EditorFailureLog.Run(
            "Wayfinder.Editor.PbrMaterialBuilder.BuildAll", BuildAllInternal);

        static void BuildAllInternal()
        {
            Directory.CreateDirectory(OutputDir);
            AssetDatabase.Refresh();
            int built = 0;
            foreach (var def in PbrCatalog.All)
            {
                BuildMaterial(def);
                built++;
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Wayfinder] Built " + built + " PBR materials (LEVEL 2) in " + OutputDir +
                      " for " + BakeBudget + ".");
        }

        static void BuildMaterial(PbrMaterialDefinition def)
        {
            ulong seed = StableHash.Hash64(def.Id);
            // Phase H4: the bake follows the *target's* platform budget — an Android bake gets the 512 px phone
            // set, a Windows/Standalone bake gets 1024 px (2048 px once the ladder reaches LEVEL 8). The editor's
            // active build target decides which, so one generator serves both artifacts.
            int pixels = PbrSetGenerator.TexturePixelsFor(def, BakePlatform, BakeBudget.DefaultVisualLevel);
            float[] height = BuildHeightfield(def, pixels, seed);
            float texel = PbrSetGenerator.TexelWorldMeters(def, pixels);
            var set = PbrSetGenerator.Generate(def, height, pixels, pixels, texel, seed);

            var albedo = MakeTexture(def.Id + "_albedo", set, TexelKind.Albedo, def.Metalness, pixels);
            var normal = MakeTexture(def.Id + "_normal", set, TexelKind.Normal, def.Metalness, pixels);
            var packed = MakeTexture(def.Id + "_metallicSmoothness", set, TexelKind.PackedMetallicSmoothness, def.Metalness, pixels);
            MakeTexture(def.Id + "_roughness", set, TexelKind.Roughness, def.Metalness, pixels);
            var ao = MakeTexture(def.Id + "_ao", set, TexelKind.AmbientOcclusion, def.Metalness, pixels);

            // Ground surfaces get the Wayfinder ground shader (height fog + LEVEL 8 rain
            // ripples + LEVEL 5 wetness, all neutral at LEVEL 0) where it resolves; every
            // other surface, and any build without it, stays on stock URP Lit.
            Shader shader = null;
            if (Wayfinder.Core.PbrGroundShaderRules.UseGroundShader(def.Id))
                shader = Shader.Find(Wayfinder.Core.RuntimeShaderCatalog.GroundLit);
            // A shader that exists but did not compile for this target is magenta in the player, so it is
            // treated exactly like a missing one (BUG 3).
            if (shader != null && !shader.isSupported) shader = null;
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null || !shader.isSupported)
            {
                Debug.LogWarning("[Wayfinder] URP Lit shader not found; textures for " + def.Id + " built but no material.");
                return;
            }
            var material = new Material(shader) { name = def.Id };
            material.SetTexture("_BaseMap", albedo);
            material.SetTexture("_BumpMap", normal);
            material.SetTexture("_MetallicGlossMap", packed);
            material.SetTexture("_OcclusionMap", ao);
            material.SetFloat("_Metallic", def.Metalness);
            material.SetFloat("_Smoothness", 1f - def.RoughnessDry);
            material.SetFloat("_SmoothnessTextureChannel", 0f);
            material.SetFloat("_BumpScale", 1f);
            material.SetFloat("_OcclusionStrength", 1f);
            material.EnableKeyword("_NORMALMAP");
            material.EnableKeyword("_METALLICSPECGLOSSMAP");
            material.EnableKeyword("_OCCLUSIONMAP");
            material.enableInstancing = true;
            material.SetTextureScale("_BaseMap", UnityEngine.Vector2.one);
            material.SetTextureScale("_BumpMap", UnityEngine.Vector2.one);
            material.SetTextureScale("_MetallicGlossMap", UnityEngine.Vector2.one);
            material.SetTextureScale("_OcclusionMap", UnityEngine.Vector2.one);

            string materialPath = OutputDir + "/" + def.Id + ".mat";
            if (File.Exists(materialPath)) AssetDatabase.DeleteAsset(materialPath);
            AssetDatabase.CreateAsset(material, materialPath);
        }

        enum TexelKind { Albedo, Normal, PackedMetallicSmoothness, Roughness, AmbientOcclusion }

        static Texture2D MakeTexture(string assetName, PbrMapSet set, TexelKind kind, float metalness, int texturePixels)
        {
            var pixels = new Color32[set.Width * set.Height];
            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 c;
                switch (kind)
                {
                    case TexelKind.Albedo:
                        c = new Color32(LinearToSrgb(set.AlbedoR[i]), LinearToSrgb(set.AlbedoG[i]), LinearToSrgb(set.AlbedoB[i]), 255);
                        break;
                    case TexelKind.Normal:
                        c = new Color32(
                            (byte)((set.NormalX[i] * 0.5f + 0.5f) * 255f),
                            (byte)((set.NormalY[i] * 0.5f + 0.5f) * 255f),
                            (byte)((set.NormalZ[i] * 0.5f + 0.5f) * 255f), 255);
                        break;
                    case TexelKind.PackedMetallicSmoothness:
                        // URP Lit layout: metallic in R and smoothness in A. The
                        // per-texel channel is already binary (0/1), so the hero
                        // body shows bare metal only where a scratch exposed it.
                        float metallic = set.Metalness != null ? set.Metalness[i] : metalness;
                        c = new Color32((byte)((metallic >= 0.5f ? 1f : 0f) * 255f), 0, 0,
                            (byte)((1f - set.Roughness[i]) * 255f));
                        break;
                    case TexelKind.Roughness:
                        byte r = (byte)(set.Roughness[i] * 255f);
                        c = new Color32(r, r, r, 255);
                        break;
                    default:
                        byte a = (byte)(set.AmbientOcclusion[i] * 255f);
                        c = new Color32(a, a, a, 255);
                        break;
                }
                pixels[i] = c;
            }

            bool linear = kind != TexelKind.Albedo;
            var texture = new Texture2D(set.Width, set.Height, TextureFormat.RGBA32, false, linear)
            {
                name = assetName,
                wrapMode = TextureWrapMode.Repeat,
                anisoLevel = 8,
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            byte[] png = texture.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(texture);

            string path = OutputDir + "/" + assetName + ".png";
            File.WriteAllBytes(path, png);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);

            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
                throw new InvalidOperationException("Unity did not create a TextureImporter for " + path);
            importer.mipmapEnabled = true;
            importer.anisoLevel = 8;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.sRGBTexture = kind == TexelKind.Albedo;
            importer.textureType = kind == TexelKind.Normal
                ? TextureImporterType.NormalMap
                : TextureImporterType.Default;
            importer.textureCompression = TextureImporterCompression.Compressed;
            SetMobileTextureSettings(importer, "Android", kind, texturePixels);
            SetMobileTextureSettings(importer, "iPhone", kind, texturePixels);
            importer.SaveAndReimport();

            var imported = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (imported == null)
                throw new InvalidOperationException("Unity failed to import generated texture " + path);
            return imported;
        }

        static void SetMobileTextureSettings(TextureImporter importer, string platform, TexelKind kind, int pixels)
        {
            var settings = importer.GetPlatformTextureSettings(platform);
            settings.name = platform;
            settings.overridden = true;
            settings.maxTextureSize = pixels;
            settings.format = kind == TexelKind.Normal
                ? TextureImporterFormat.ASTC_4x4
                : TextureImporterFormat.ASTC_6x6;
            settings.textureCompression = TextureImporterCompression.Compressed;
            importer.SetPlatformTextureSettings(settings);
        }

        static byte LinearToSrgb(float linear)
        {
            float v = MathUtil.Clamp01(linear);
            return (byte)(Math.Pow(v, 1.0 / 2.2) * 255.0);
        }

        /// <summary>
        /// Real-sized synthetic heightfields per material family. Ground surfaces get the richer
        /// LEVEL 2+ field (extra tileable octaves); walls and props keep the Phase G2 field.
        /// </summary>
        public static float[] BuildHeightfield(PbrMaterialDefinition def, int pixels, ulong seed)
            => PbrSetGenerator.BuildDetailedHeightfield(def, pixels, seed);
    }
}
