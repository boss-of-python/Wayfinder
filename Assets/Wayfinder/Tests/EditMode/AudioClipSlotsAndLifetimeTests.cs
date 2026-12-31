using System.Collections.Generic;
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

            Assert.AreEqual(17, AudioClipSlots.All.Length);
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
    }
}
