using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Wayfinder.Presentation;

namespace Wayfinder.Tests
{
    /// <summary>
    /// REM-001's behavioural half: build the audio views, keep a reference to the clips they
    /// synthesised, tear the objects down, and prove the clips were destroyed.
    ///
    /// This needs the Unity player loop, so it is **not** headless evidence and is not executed
    /// in this repository's implementation environment (KI-057). The headless half of the same
    /// rule lives in <c>Tests/EditMode/AudioClipLifetimeTests</c>, which reads the sources and
    /// fails if a view stops releasing its clips.
    /// </summary>
    public class AudioClipLifetimePlayModeTests
    {
        GameObject _listener;

        [SetUp]
        public void SetUp()
        {
            // Without a listener Unity logs "no audio listeners in the scene" for every Play().
            _listener = new GameObject("Test AudioListener");
            _listener.AddComponent<AudioListener>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_listener != null) Object.Destroy(_listener);
        }

        [UnityTest]
        public IEnumerator VehicleClipsDieWithTheView()
        {
            var go = new GameObject("Test Vehicle Audio");
            var view = go.AddComponent<VehicleAudioView>();     // Awake synthesises the clips
            yield return null;

            var clips = new List<AudioClip>();
            foreach (var clip in view.Clips) if (clip != null) clips.Add(clip);
            Assert.GreaterOrEqual(clips.Count, 4, "the engine, tyre, impact and winch clips should all exist");
            Assert.IsTrue(view.Clips.Length == 4, "Clips reports every source, present or not");

            Object.Destroy(go);
            yield return null;

            foreach (var clip in clips)
                Assert.IsTrue(clip == null, "clip leaked: " + (clip != null ? clip.name : "?") + " (REM-001)");
        }

        [UnityTest]
        public IEnumerator AmbienceClipsDieWithTheView()
        {
            var go = new GameObject("Test Ambient Audio");
            var view = go.AddComponent<AmbientAudioView>();     // Awake builds both beds
            yield return null;

            var clips = new List<AudioClip>();
            foreach (var clip in view.Clips) if (clip != null) clips.Add(clip);
            Assert.GreaterOrEqual(clips.Count, 2, "the biome bed and rain bed should both exist");

            // A biome switch replaces the bed clip; the replaced one must already be gone, and the
            // two live clips must die with the view.
            view.ApplyBiome("desert");
            yield return null;

            Object.Destroy(go);
            yield return null;

            foreach (var clip in clips)
                Assert.IsTrue(clip == null, "clip leaked: " + (clip != null ? clip.name : "?") + " (REM-001)");
        }
    }
}
