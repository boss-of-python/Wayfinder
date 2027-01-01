using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Wayfinder.Core;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase G1: the audio slot table, the surface/biome mapping and the ownership rule that decides whether
    /// teardown may destroy a clip. A destroyed <c>Resources</c> asset would break every other view playing the
    /// same clip, so this rule is tested rather than remembered.
    /// </summary>
    public class AudioClipSlotsAndLifetimeTests
    {
        [Test]
        public void Slots_AreUniqueKnownAndNamespaceTheirAssets()
        {
            var seen = new HashSet<string>();
            foreach (string slot in AudioClipSlots.All)
            {
                Assert.IsTrue(seen.Add(slot), $"duplicate slot '{slot}'");
                Assert.IsTrue(AudioClipSlots.IsKnown(slot));
                Assert.IsFalse(slot.Contains("/"), "a slot is a bare name; the folder is added by ResourcePath");
                StringAssert.StartsWith(AudioClipSlots.ResourceFolder + "/", AudioClipSlots.ResourcePath(slot));
            }

            // 18 with the Phase H3 air horn (the count is pinned so a slot cannot appear or vanish unnoticed).
            Assert.AreEqual(18, AudioClipSlots.All.Length);
            CollectionAssert.Contains(AudioClipSlots.All, AudioClipSlots.Horn);
            Assert.IsFalse(AudioClipSlots.IsKnown("not_a_slot"));
            Assert.IsFalse(AudioClipSlots.IsKnown(""));
            Assert.IsFalse(AudioClipSlots.IsKnown(null));
            Assert.AreEqual("Audio/engine_idle", AudioClipSlots.ResourcePath(AudioClipSlots.EngineIdle));
            Assert.AreEqual("Audio", AudioClipSlots.ResourcePath(null), "a null slot still yields a folder");
        }

        [Test]
        public void Slots_MapEveryBiomeBedAndSurface()
        {
            Assert.AreEqual(AudioClipSlots.AmbientForest, AudioClipSlots.AmbientSlot(AmbientBed.Forest));
            Assert.AreEqual(AudioClipSlots.AmbientWetlands, AudioClipSlots.AmbientSlot(AmbientBed.Wetlands));
            Assert.AreEqual(AudioClipSlots.AmbientCanyon, AudioClipSlots.AmbientSlot(AmbientBed.Canyon));
            Assert.AreEqual(AudioClipSlots.AmbientCity, AudioClipSlots.AmbientSlot(AmbientBed.City));
            Assert.AreEqual(AudioClipSlots.AmbientHighlands, AudioClipSlots.AmbientSlot(AmbientBed.Highlands));
            Assert.AreEqual(AudioClipSlots.AmbientRain, AudioClipSlots.AmbientSlot(AmbientBed.Rain));
            Assert.AreEqual(string.Empty, AudioClipSlots.AmbientSlot(AmbientBed.Silence), "silence has no clip");

            foreach (SurfaceType surface in System.Enum.GetValues(typeof(SurfaceType)))
                Assert.IsTrue(AudioClipSlots.IsKnown(AudioClipSlots.TyreSlot(surface)), $"{surface} has no tyre slot");

            Assert.AreEqual(AudioClipSlots.TyreMud, AudioClipSlots.TyreSlot(SurfaceType.DeepMud));
            Assert.AreEqual(AudioClipSlots.TyreMud, AudioClipSlots.TyreSlot(SurfaceType.ShallowMud));
            Assert.AreEqual(AudioClipSlots.TyreAsphalt, AudioClipSlots.TyreSlot(SurfaceType.IntactAsphalt));
            Assert.AreEqual(AudioClipSlots.TyreGravel, AudioClipSlots.TyreSlot(SurfaceType.Gravel));
            Assert.AreEqual(AudioClipSlots.TyreGravel, AudioClipSlots.TyreSlot(SurfaceType.Grass));
        }

        [Test]
        public void Lifetime_OnlyProceduralClipsAreEverDestroyed()
        {
            Assert.IsTrue(AudioClipLifetime.IsDisposable(false), "a synthesised clip is ours to free");
            Assert.IsFalse(AudioClipLifetime.IsDisposable(true), "a Resources asset belongs to the build");

            Assert.IsTrue(AudioClipLifetime.ShouldDestroy(true, false));
            Assert.IsFalse(AudioClipLifetime.ShouldDestroy(true, true),
                "destroying a loaded asset would break every other view using it");
            Assert.IsFalse(AudioClipLifetime.ShouldDestroy(false, false), "nothing to destroy");
        }

        static string RepoRoot
        {
            get
            {
                foreach (string start in new[] { Directory.GetCurrentDirectory(), System.AppContext.BaseDirectory })
                {
                    var dir = new DirectoryInfo(start);
                    while (dir != null)
                    {
                        if (Directory.Exists(Path.Combine(dir.FullName, "Assets", "Wayfinder", "Scripts")))
                            return dir.FullName;
                        dir = dir.Parent;
                    }
                }
                throw new DirectoryNotFoundException("repository root not found");
            }
        }

        static string[] ManifestLines() =>
            File.ReadAllLines(Path.Combine(RepoRoot, "Docs", "ASSET_MANIFEST.csv"));

        /// <summary>
        /// Phase M5: every clip in Resources/Audio is a known slot, one file per slot, and carries a CC0 1.0
        /// manifest row with its exact URL and SHA-256 — the same rules the Python gate enforces, restated
        /// where a Unity run can see them.
        /// </summary>
        [Test]
        public void ShippedAudioClipsAreKnownSlotsWithACc0ManifestRow()
        {
            string folder = Path.Combine(RepoRoot, "Assets", "Wayfinder", "Resources", "Audio");
            Assert.IsTrue(Directory.Exists(folder), "Resources/Audio must exist");

            var clips = Directory.GetFiles(folder)
                .Where(path => path.EndsWith(".ogg") || path.EndsWith(".wav"))
                .OrderBy(path => path)
                .ToArray();
            Assert.GreaterOrEqual(clips.Length, 7,
                "Phase M5 ships the seven verified CC0 clips; a drop means the import was reverted");

            var manifest = ManifestLines();
            var slots = new HashSet<string>();
            long total = 0;
            foreach (string clip in clips)
            {
                string slot = Path.GetFileNameWithoutExtension(clip);
                Assert.IsTrue(AudioClipSlots.IsKnown(slot), $"'{slot}' is not a slot in AudioClipSlots");
                Assert.IsTrue(slots.Add(slot), $"two files claim slot '{slot}'");
                total += new FileInfo(clip).Length;

                string row = manifest.FirstOrDefault(line => line.StartsWith("audio." + slot + ","));
                Assert.IsNotNull(row, $"Resources/Audio/{slot} has no ASSET_MANIFEST.csv row");
                StringAssert.Contains("CC0 1.0", row, $"{slot}: only CC0 1.0 may cover shipped audio");
                StringAssert.Contains("https://", row, $"{slot}: the row needs the exact download URL");
                Assert.IsTrue(Regex.IsMatch(row, @"\b[0-9a-f]{64}\b"),
                    $"{slot}: the row must record the file SHA-256");
            }

            Assert.Less(total, 10L * 1024 * 1024, "Resources/Audio must stay well under the 10 MB APK budget");
        }

        /// <summary>The manifest cannot claim a clip the build does not ship.</summary>
        [Test]
        public void EveryAudioManifestRowHasAShippedClip()
        {
            string folder = Path.Combine(RepoRoot, "Assets", "Wayfinder", "Resources", "Audio");
            var shipped = new HashSet<string>(Directory.Exists(folder)
                ? Directory.GetFiles(folder).Select(Path.GetFileNameWithoutExtension)
                : Enumerable.Empty<string>());

            foreach (string line in ManifestLines())
            {
                // Only the imported clips carry this kind; the older audio.* rows describe placeholders.
                if (!line.Contains(",Audio Clip,")) continue;
                string slot = line.Split(',')[0].Substring("audio.".Length);
                Assert.IsTrue(AudioClipSlots.IsKnown(slot), $"manifest row 'audio.{slot}' names an unknown slot");
                Assert.IsTrue(shipped.Contains(slot), $"manifest row 'audio.{slot}' has no clip in Resources/Audio");
            }
        }
    }
}
