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
    /// on disk; normal/roughness/gloss maps stay linear. AO has no URP Lit
    /// slot, so the AO texture is saved for inspection and its darkening is
    /// already baked into the albedo shade by the generator.
    ///
    /// Menu: Tools → Wayfinder → Build PBR Materials (LEVEL 2). SceneBuilder
    /// runs this before generating gameplay scenes so the runtime materials
    /// are included in the player build.
    /// Type-checked headlessly; never run in a real editor yet (KI-050).
    /// </summary>
    public static class PbrMaterialBuilder
    {
        public const string OutputDir = "Assets/Wayfinder/Generated/PbrMaterials";
        const int TexturePixels = 256;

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
            Debug.Log("[Wayfinder] Built " + built + " PBR materials (LEVEL 2) in " + OutputDir + ".");
        }

        static void BuildMaterial(PbrMaterialDefinition def)
        {
            ulong seed = StableHash.Hash64(def.Id);
            float[] height = BuildHeightfield(def, TexturePixels, seed);
            float texel = PbrSetGenerator.TexelWorldMeters(def, TexturePixels);
            var set = PbrSetGenerator.Generate(def, height, TexturePixels, TexturePixels, texel, seed);

            var albedo = MakeTexture(def.Id + "_albedo", set, TexelKind.Albedo, def.Metalness);
            var normal = MakeTexture(def.Id + "_normal", set, TexelKind.Normal, def.Metalness);
            var packed = MakeTexture(def.Id + "_metallicSmoothness", set, TexelKind.PackedMetallicSmoothness, def.Metalness);
            MakeTexture(def.Id + "_roughness", set, TexelKind.Roughness, def.Metalness);
            var ao = MakeTexture(def.Id + "_ao", set, TexelKind.AmbientOcclusion, def.Metalness);

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                Debug.LogWarning("[Wayfinder] URP Lit shader not found; textures for " + def.Id + " built but no material.");
                return;
            }
            var material = new Material(shader) { name = def.Id };
            material.SetTexture("_BaseMap", albedo);
            material.SetTexture("_NormalMap", normal);
            material.SetTexture("_MetallicGlossMap", packed);
            material.SetTexture("_OcclusionMap", ao);
            material.SetFloat("_Metallic", def.Metalness);
            material.SetFloat("_Smoothness", 1f - def.RoughnessDry);
            material.SetFloat("_SmoothnessTextureChannel", 3f);
            material.SetFloat("_NormalScale", 1f);
            material.EnableKeyword("_NORMALMAP");

            string materialPath = OutputDir + "/" + def.Id + ".mat";
            if (File.Exists(materialPath)) AssetDatabase.DeleteAsset(materialPath);
            AssetDatabase.CreateAsset(material, materialPath);
        }

        enum TexelKind { Albedo, Normal, PackedMetallicSmoothness, Roughness, AmbientOcclusion }

        static Texture2D MakeTexture(string assetName, PbrMapSet set, TexelKind kind, float metalness)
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
                        // URP Lit layout: metallic in R and smoothness in A.
                        c = new Color32((byte)(metalness * 255f), 0, 0,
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

            string path = OutputDir + "/" + assetName + ".asset";
            if (File.Exists(path)) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(texture, path);

            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = kind == TexelKind.Normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                importer.sRGBTexture = kind == TexelKind.Albedo;
                importer.SaveAndReimport();
            }
            return texture;
        }

        static byte LinearToSrgb(float linear)
        {
            float v = MathUtil.Clamp01(linear);
            return (byte)(Math.Pow(v, 1.0 / 2.2) * 255.0);
        }

        /// <summary>Real-sized synthetic heightfields per material family.</summary>
        public static float[] BuildHeightfield(PbrMaterialDefinition def, int pixels, ulong seed)
        {
            var height = new float[pixels * pixels];
            float texel = PbrSetGenerator.TexelWorldMeters(def, pixels);
            float relief = Math.Max(0.0005f, def.ReliefMeters);

            switch (def.Id)
            {
                case "brick_wall":
                {
                    int coursePx = Math.Max(2, (int)Math.Round(0.075f / texel)); // 65 mm brick + 10 mm mortar
                    int brickPx = Math.Max(3, (int)Math.Round(0.21f / texel));   // 21 cm bricks
                    for (int y = 0; y < pixels; y++)
                    for (int x = 0; x < pixels; x++)
                    {
                        int course = y / coursePx;
                        int offset = (course % 2 == 0) ? 0 : brickPx / 2;
                        bool mortar = (y % coursePx) == 0 || ((x + offset) % brickPx) == 0;
                        height[y * pixels + x] = mortar ? 0f : relief;
                    }
                    break;
                }
                case "concrete_paving":
                case "asphalt_broken":
                case "sand_dune":
                case "snow_packed":
                case "ice_surface":
                {
                    int jointPx = Math.Max(4, (int)Math.Round(def.FeatureSizeMeters / texel)); // ~40 cm slabs
                    for (int y = 0; y < pixels; y++)
                    for (int x = 0; x < pixels; x++)
                    {
                        bool joint = (x % jointPx) == 0 || (y % jointPx) == 0;
                        float noise = StableRandom.Hash01(seed, x, y);
                        float ripple = def.Id == "sand_dune"
                            ? 0.5f + 0.5f * (float)Math.Sin(x * 0.9f)
                            : noise;
                        height[y * pixels + x] = (joint ? relief * 0.25f : relief * (0.45f + 0.55f * ripple));
                    }
                    Blur(height, pixels, pixels, def.Id == "ice_surface" ? 2 : 1);
                    break;
                }
                case "painted_metal":
                case "vehicle_paint_hero":
                case "glass_dark":
                {
                    int panelPx = Math.Max(8, (int)Math.Round(def.FeatureSizeMeters / texel)); // 1 m panels
                    for (int y = 0; y < pixels; y++)
                    for (int x = 0; x < pixels; x++)
                    {
                        bool seam = (x % panelPx) == 0 || (y % panelPx) == 0;
                        height[y * pixels + x] = seam ? 0f : relief * 0.6f;
                    }
                    break;
                }
                case "gravel":
                {
                    for (int y = 0; y < pixels; y++)
                    for (int x = 0; x < pixels; x++)
                        height[y * pixels + x] = StableRandom.Hash01(seed, x, y) * relief;
                    break;
                }
                case "granite_rock":
                case "dirt_trail":
                case "mud_wetland":
                default:
                {
                    for (int y = 0; y < pixels; y++)
                    for (int x = 0; x < pixels; x++)
                    {
                        float coarse = PbrSetGenerator.Stain01(seed, x, y, 12);
                        float fine = PbrSetGenerator.Stain01(seed ^ 0x1234UL, x, y, 3);
                        height[y * pixels + x] = relief * (0.3f + 0.5f * coarse + 0.4f * fine);
                    }
                    break;
                }
            }
            return height;
        }

        static void Blur(float[] height, int w, int h, int passes)
        {
            var copy = new float[height.Length];
            for (int pass = 0; pass < passes; pass++)
            {
                Array.Copy(height, copy, height.Length);
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float sum = 0f;
                    int n = 0;
                    for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = Math.Max(0, Math.Min(w - 1, x + dx));
                        int ny = Math.Max(0, Math.Min(h - 1, y + dy));
                        sum += copy[ny * w + nx];
                        n++;
                    }
                    height[y * w + x] = sum / n;
                }
            }
        }
    }
}
