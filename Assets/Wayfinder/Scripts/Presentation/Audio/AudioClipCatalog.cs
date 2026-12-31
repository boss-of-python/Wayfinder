using System.Collections.Generic;
using UnityEngine;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// The real-audio loader (Phase G1). Asks <c>Resources.Load</c> for <c>Audio/&lt;slot&gt;</c> and returns
    /// <c>null</c> when the project ships no file for that slot yet — which is the current state, so every view
    /// keeps using the procedural synth with no branch in its own logic.
    ///
    /// Loaded clips belong to the build: they are cached here and are <b>never</b> destroyed by a view.
    /// <see cref="AudioClipLifetime"/> is the single place that decision is made.
    /// </summary>
    public static class AudioClipCatalog
    {
        static readonly Dictionary<string, AudioClip> Cache = new Dictionary<string, AudioClip>(16);

        /// <summary>How many slots currently resolve to a real asset (0 until real audio is imported).</summary>
        public static int LoadedCount
        {
            get
            {
                int n = 0;
                foreach (var pair in Cache) if (pair.Value != null) n++;
                return n;
            }
        }

        /// <summary>
        /// Loads a slot, caching the result. <paramref name="loadedFromResources"/> is the ownership flag the
        /// caller must keep: a loaded asset is not ours to destroy.
        /// </summary>
        public static AudioClip TryLoad(string slot, out bool loadedFromResources)
        {
            loadedFromResources = false;
            if (!AudioClipSlots.IsKnown(slot)) return null;
            if (Cache.TryGetValue(slot, out var cached))
            {
                loadedFromResources = true;
                return cached;
            }

            var clip = Resources.Load<AudioClip>(AudioClipSlots.ResourcePath(slot));
            if (clip == null) return null;
            Cache[slot] = clip;
            loadedFromResources = true;
            return clip;
        }

        /// <summary>Alias kept for the PR brief's naming: same call, same ownership flag.</summary>
        public static AudioClip TryLoadClip(string slotName, out bool isResourceAsset) =>
            TryLoad(slotName, out isResourceAsset);

        /// <summary>Drops the cache. Never destroys the assets — they belong to the build.</summary>
        public static void ClearCache() => Cache.Clear();

        /// <summary>
        /// The one call a view makes: a real clip if the project has one, otherwise the procedural fallback.
        /// </summary>
        public static AudioClip Resolve(string slot, System.Func<AudioClip> proceduralFallback, out bool loadedFromResources)
        {
            var loaded = TryLoad(slot, out loadedFromResources);
            if (loaded != null) return loaded;
            loadedFromResources = false;
            return proceduralFallback != null ? proceduralFallback() : null;
        }
    }
}
