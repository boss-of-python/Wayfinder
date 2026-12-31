using System.Collections.Generic;
using UnityEngine;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Phase G2: the real-texture loader. Same shape as the audio catalog — ask <c>Resources</c>, cache the
    /// answer, and return <c>null</c> cleanly when the project ships no file yet, which is the state today.
    ///
    /// A loaded texture belongs to the build. Nothing here or downstream may <c>Destroy</c> it: the cache would
    /// hand out a destroyed texture to every other renderer that asked for the same slot.
    /// </summary>
    public static class GroundTextureCatalog
    {
        static readonly Dictionary<string, Texture2D> Cache = new Dictionary<string, Texture2D>(24);

        /// <summary>How many slots currently resolve to a real file (0 until a CC0 set is imported).</summary>
        public static int LoadedCount
        {
            get
            {
                int n = 0;
                foreach (var pair in Cache) if (pair.Value != null) n++;
                return n;
            }
        }

        /// <summary>Resource paths that were asked for and did not exist, so the status line can say so once.</summary>
        public static int MissingCount { get; private set; }

        /// <summary>
        /// Loads one map of one ground material. <paramref name="loadedFromResources"/> is the ownership flag:
        /// a loaded texture is never ours to destroy.
        /// </summary>
        public static Texture2D TryLoad(string materialId, GroundTextureMap map, out bool loadedFromResources)
        {
            loadedFromResources = false;
            if (!GroundTextureRules.IsGroundMaterial(materialId)) return null;
            string slot = GroundTextureRules.SlotName(materialId, map);
            if (Cache.TryGetValue(slot, out var cached))
            {
                loadedFromResources = cached != null;
                return cached;
            }

            var texture = Resources.Load<Texture2D>(GroundTextureRules.ResourcePath(materialId, map));
            Cache[slot] = texture;
            if (texture == null)
            {
                MissingCount++;
                return null;
            }
            loadedFromResources = true;
            return texture;
        }

        /// <summary>True when at least one map of this material is a real file — the only reason to rebind.</summary>
        public static bool HasRealTexture(string materialId)
        {
            if (!GroundTextureRules.IsGroundMaterial(materialId)) return false;
            for (int map = 0; map < 3; map++)
            {
                if (TryLoad(materialId, (GroundTextureMap)map, out _) != null) return true;
            }
            return false;
        }

        /// <summary>Drops the cache. Never destroys the textures — they belong to the build.</summary>
        public static void ClearCache()
        {
            Cache.Clear();
            MissingCount = 0;
        }
    }
}
