using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Wayfinder.Campaign;
using Wayfinder.Core;
using Wayfinder.World;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase G3 / KI-064 + KI-066: the screen-reader rules (transitions, hysteresis, dedupe, cooldown), the
    /// localized text they produce, and the three string leaks that used to put raw English inside a translated
    /// sentence (quality tier, tide state, map region and camp names).
    /// </summary>
    public class ScreenReaderAnnouncementTests
    {
        // ------------------------------------------------------------------------------ the dedupe gate

        [Test]
        public void TheGateRefusesEmptyAndWhitespaceMessages()
        {
            var gate = new AnnouncementGate();
            Assert.IsFalse(gate.ShouldSpeak(null, 0.0));
            Assert.IsFalse(gate.ShouldSpeak("", 0.0));
            Assert.IsFalse(gate.ShouldSpeak("   ", 0.0));
            Assert.AreEqual(0, gate.SpokenCount);
            Assert.AreEqual(3, gate.SuppressedCount);
        }

        [Test]
        public void TheSameMessageIsSuppressedInsideOnePointFiveSeconds()
        {
            var gate = new AnnouncementGate();
            Assert.IsTrue(gate.ShouldSpeak("Fuel is low", 10.0));
            Assert.IsFalse(gate.ShouldSpeak("Fuel is low", 11.4), "1.4 s later is still inside the window");
            Assert.IsTrue(gate.ShouldSpeak("Fuel is low", 11.6), "1.6 s later is outside it");
            Assert.AreEqual(2, gate.SpokenCount);
            Assert.AreEqual(1, gate.SuppressedCount);
        }

        [Test]
        public void ADifferentMessageStillWaitsForTheRateLimit()
        {
            var gate = new AnnouncementGate();
            Assert.IsTrue(gate.ShouldSpeak("Fuel is low", 10.0));
            Assert.IsFalse(gate.ShouldSpeak("Relay restored", 10.2), "two announcements 0.2 s apart become babble");
            Assert.IsTrue(gate.ShouldSpeak("Relay restored", 10.5));
            Assert.AreEqual(2, gate.SpokenCount);
        }

        [Test]
        public void ResetClearsTheWindow()
        {
            var gate = new AnnouncementGate();
            Assert.IsTrue(gate.ShouldSpeak("Relay restored", 5.0));
            gate.Reset();
            Assert.AreEqual(0, gate.SpokenCount);
            Assert.IsTrue(gate.ShouldSpeak("Relay restored", 5.0), "a fresh session may say the same thing again");
        }

        // --------------------------------------------------------------------------- transition rules

        [Test]
        public void TheFirstSnapshotIsSilent()
        {
            // Loading a save at 8 % fuel must not shout at the player.
            var previous = new AccessibilitySnapshot(0.08f, 0.9f, 3, 2, 1);
            var pending = new List<string>();
            ScreenReaderRules.Observe(ref previous, previous, pending);
            CollectionAssert.IsEmpty(pending);
        }

        [Test]
        public void CrossingIntoLowFuelAnnouncesOnce()
        {
            var previous = new AccessibilitySnapshot(0.40f, 1f, 0, 0, 0);
            var pending = new List<string>();

            ScreenReaderRules.Observe(ref previous, new AccessibilitySnapshot(0.16f, 1f, 0, 0, 0), pending);
            CollectionAssert.IsEmpty(pending, "0.16 is still above the 0.15 trigger");

            ScreenReaderRules.Observe(ref previous, new AccessibilitySnapshot(0.15f, 1f, 0, 0, 0), pending);
            CollectionAssert.AreEqual(new[] { ScreenReaderRules.LowFuelKey }, pending);

            pending.Clear();
            ScreenReaderRules.Observe(ref previous, new AccessibilitySnapshot(0.14f, 1f, 0, 0, 0), pending);
            CollectionAssert.IsEmpty(pending, "hysteresis: it does not repeat while the tank stays low");
        }

        [Test]
        public void LowFuelReArmsOnlyAfterRecoveringAboveTheRecoveryThreshold()
        {
            var previous = new AccessibilitySnapshot(0.05f, 1f, 0, 0, 0);
            var pending = new List<string>();

            ScreenReaderRules.Observe(ref previous, new AccessibilitySnapshot(0.20f, 1f, 0, 0, 0), pending);
            CollectionAssert.IsEmpty(pending);

            ScreenReaderRules.Observe(ref previous, new AccessibilitySnapshot(0.12f, 1f, 0, 0, 0), pending);
            CollectionAssert.IsEmpty(pending, "0.12 after 0.20 is still inside the hysteresis band");

            ScreenReaderRules.Observe(ref previous, new AccessibilitySnapshot(0.30f, 1f, 0, 0, 0), pending);
            ScreenReaderRules.Observe(ref previous, new AccessibilitySnapshot(0.10f, 1f, 0, 0, 0), pending);
            CollectionAssert.AreEqual(new[] { ScreenReaderRules.LowFuelKey }, pending,
                "recovering past 0.25 re-arms the warning");
        }

        [Test]
        public void EngineDamageAnnouncesOnTheWayDownOnly()
        {
            var previous = new AccessibilitySnapshot(1f, 0.80f, 0, 0, 0);
            var pending = new List<string>();
            ScreenReaderRules.Observe(ref previous, new AccessibilitySnapshot(1f, 0.30f, 0, 0, 0), pending);
            CollectionAssert.AreEqual(new[] { ScreenReaderRules.EngineDamageKey }, pending);

            pending.Clear();
            ScreenReaderRules.Observe(ref previous, new AccessibilitySnapshot(1f, 0.10f, 0, 0, 0), pending);
            CollectionAssert.IsEmpty(pending, "already said");

            pending.Clear();
            ScreenReaderRules.Observe(ref previous, new AccessibilitySnapshot(1f, 0.60f, 0, 0, 0), pending);
            ScreenReaderRules.Observe(ref previous, new AccessibilitySnapshot(1f, 0.20f, 0, 0, 0), pending);
            CollectionAssert.AreEqual(new[] { ScreenReaderRules.EngineDamageKey }, pending,
                "a repair that lifts the engine above 0.45 re-arms the warning");
        }

        [Test]
        public void CompletedThingsAnnounceOnIncreaseAndNeverOnDecrease()
        {
            var previous = new AccessibilitySnapshot(0.5f, 1f, 1, 1, 0);
            var pending = new List<string>();

            ScreenReaderRules.Observe(ref previous, new AccessibilitySnapshot(0.5f, 1f, 2, 2, 1), pending);
            CollectionAssert.AreEquivalent(
                new[] { ScreenReaderRules.ContractCompleteKey, ScreenReaderRules.RelayRestoredKey, ScreenReaderRules.TrialCompleteKey },
                pending);

            pending.Clear();
            ScreenReaderRules.Observe(ref previous, new AccessibilitySnapshot(0.5f, 1f, 0, 0, 0), pending);
            CollectionAssert.IsEmpty(pending, "a load or a reset is not an achievement");
        }

        // ------------------------------------------------------------------------------ the localized text

        [Test]
        public void EveryAnnouncementKeyHasTextAndAConstThatMatchesIt()
        {
            var consts = new[]
            {
                ScreenReaderRules.LowFuelKey, ScreenReaderRules.EngineDamageKey,
                ScreenReaderRules.ContractCompleteKey, ScreenReaderRules.RelayRestoredKey,
                ScreenReaderRules.TrialCompleteKey,
            };
            CollectionAssert.AreEquivalent(consts, ScreenReaderRules.AllKeys);
            foreach (string key in ScreenReaderRules.AllKeys)
            {
                Assert.IsTrue(key.StartsWith("a11y.announce."), "namespace the announcement keys: " + key);
                Assert.IsNotEmpty(ScreenReaderRules.Text(key), "no text for " + key);
                Assert.AreNotEqual(key, ScreenReaderRules.Text(key), "the text fell back to the key: " + key);
            }
            Assert.AreEqual(string.Empty, ScreenReaderRules.Text("a11y.announce.not_a_key"));
        }

        [Test]
        public void TheAnnouncementKeysExistInBothLanguagesWithMatchingPlaceholders()
        {
            var en = LoadLoc("loc_en.json");
            var es = LoadLoc("loc_es.json");
            var keys = new List<string>(ScreenReaderRules.AllKeys)
            {
                "settings.quality.low", "settings.quality.balanced", "settings.quality.high",
                "settings.tide.state.low", "settings.tide.state.high",
                "map.region", "map.camp", "map.camp.generic",
            };
            foreach (string key in keys)
            {
                Assert.IsTrue(en.ContainsKey(key), "loc_en is missing '" + key + "'");
                Assert.IsTrue(es.ContainsKey(key), "loc_es is missing '" + key + "'");
                Assert.AreEqual(Placeholders(en[key]), Placeholders(es[key]), "placeholders differ for '" + key + "'");
            }
        }

        [Test]
        public void TheAnnouncementTextFollowsTheActiveLanguage()
        {
            var es = LoadLoc("loc_es.json");
            Loc.Register("es", File.ReadAllText(Path.Combine(CampaignTestKit.ContentDir, "loc_es.json")));
            bool switched = Loc.UseLanguage("es");
            try
            {
                Assert.IsTrue(switched, "the Spanish table must load");
                Assert.AreEqual(es["a11y.announce.fuel_low"], ScreenReaderRules.Text(ScreenReaderRules.LowFuelKey));
                CollectionAssert.AreEqual(
                    new[] { "Queda poca gasolina", "Repetidor restaurado" },
                    new[] { ScreenReaderRules.Text(ScreenReaderRules.LowFuelKey), ScreenReaderRules.Text(ScreenReaderRules.RelayRestoredKey) });
            }
            finally
            {
                Loc.UseLanguage("en");
            }
        }

        // ------------------------------------------------------------------------------- the string leaks

        [Test]
        public void TheMapHeaderNeverPrintsARawBiomeId()
        {
            string root = CampaignTestKit.NewTempRoot();
            try
            {
                var session = CampaignTestKit.NewGame(new Wayfinder.Persistence.SaveService(root));
                string region = MapScreenModel.RegionName(session);
                StringAssert.EndsWith("test area", region);
                string biome = region.Substring(0, region.Length - " test area".Length);
                Assert.IsTrue(char.IsUpper(biome[0]), "the biome name must read as a name, not as an id");
                CollectionAssert.Contains(new[] { "Forest", "Wetlands", "Canyon", "City", "Highlands" }, biome);
            }
            finally
            {
                CampaignTestKit.DeleteRoot(root);
            }
        }

        [Test]
        public void CampNamesAndRegionsTranslate()
        {
            var es = LoadLoc("loc_es.json");
            string root = CampaignTestKit.NewTempRoot();
            try
            {
                // The session loads the saved settings, which re-select English — so the language is chosen
                // *after* the session exists, exactly as the settings row does it at runtime.
                var session = CampaignTestKit.NewGame(new Wayfinder.Persistence.SaveService(root));
                Loc.Register("es", File.ReadAllText(Path.Combine(CampaignTestKit.ContentDir, "loc_es.json")));
                Assert.IsTrue(Loc.UseLanguage("es"));

                Assert.AreEqual("Campamento", MapMarkerRules.CampName(null));
                Assert.AreEqual("Campamento de " + es["journal.biome.forest"] + " 3",
                    MapMarkerRules.CampName("camp.forest.3"));
                StringAssert.StartsWith("Zona de pruebas:", MapScreenModel.RegionName(session));
            }
            finally
            {
                Loc.UseLanguage("en");
                CampaignTestKit.DeleteRoot(root);
            }

            Assert.AreEqual("Forest Camp 3", MapMarkerRules.CampName("camp.forest.3"),
                "English keeps the wording players already know");
        }

        [Test]
        public void QualityTiersAndTidesAreTranslatedRatherThanPrintedRaw()
        {
            var en = LoadLoc("loc_en.json");
            Assert.AreEqual("Low", en["settings.quality.low"]);
            Assert.AreEqual("High", en["settings.quality.high"]);
            Assert.AreEqual("Balanced", en["settings.quality.balanced"]);
            Assert.AreEqual("Low Water", en["settings.tide.state.low"]);
            Assert.AreEqual("High Water", en["settings.tide.state.high"]);

            // The driver must not format the raw save value or the enum name into a translated sentence.
            string driver = ReadScript("Presentation/VerticalSliceDriver.cs");
            StringAssert.Contains("QualityTierName(s.qualityTier)", driver);
            StringAssert.Contains("TideName(_session.CurrentTideState)", driver);
            StringAssert.DoesNotContain("Loc.Format(\"settings.quality\", \"Quality Tier: {0}\", s.qualityTier)", driver);
            StringAssert.DoesNotContain("\"Current Wetlands Tide: {0}\", _session.CurrentTideState", driver);
        }

        // ------------------------------------------------------------------------------------ the wiring

        [Test]
        public void TheBridgeIsGuardedAndNeverThrows()
        {
            string bridge = ReadScript("Presentation/Accessibility/ScreenReaderBridge.cs");
            StringAssert.Contains("#if UNITY_ANDROID && !UNITY_EDITOR", bridge);
            StringAssert.Contains("#elif UNITY_IOS && !UNITY_EDITOR", bridge);
            StringAssert.Contains("try", bridge);
            StringAssert.DoesNotContain("throw ", bridge, "a failing bridge must degrade to silence");
            StringAssert.Contains("runOnUiThread", bridge, "announcements must be posted on the UI thread");
            StringAssert.Contains("announceForAccessibility", bridge);
        }

        [Test]
        public void TheAnnouncerPollsSlowlyAndOnlyAnnouncesTransitions()
        {
            string announcer = ReadScript("Presentation/Accessibility/ScreenReaderAnnouncer.cs");
            StringAssert.Contains("ScreenReaderRules.Observe(ref _snapshot", announcer);
            StringAssert.Contains("_gate.ShouldSpeak", announcer);
            StringAssert.Contains("PollSeconds", announcer);
            StringAssert.Contains("Time.unscaledDeltaTime", announcer);
            StringAssert.DoesNotContain("CodesInState", announcer,
                "CodesInState allocates a list; the announcer reads CompletedCodeSet instead");

            string driver = ReadScript("Presentation/VerticalSliceDriver.cs");
            StringAssert.Contains("AddComponent<ScreenReaderAnnouncer>()", driver);
            StringAssert.Contains("_screenReader.Track(_session)", driver);
            StringAssert.Contains("_screenReader?.Detach()", driver, "teardown must drop the session");
        }

        // ------------------------------------------------------------------------------------ helpers

        static Dictionary<string, string> LoadLoc(string file)
        {
            var path = Path.Combine(CampaignTestKit.ContentDir, file);
            var table = new Dictionary<string, string>();
            foreach (var line in File.ReadAllLines(path))
            {
                var match = Regex.Match(line, "^\\s*\"([^\"]+)\"\\s*:\\s*\"(.*)\"\\s*,?\\s*$");
                if (!match.Success) continue;
                table[match.Groups[1].Value] = match.Groups[2].Value.Replace("\\\"", "\"").Replace("\\\\", "\\");
            }
            return table;
        }

        static string Placeholders(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            var found = new List<string>();
            for (int i = 0; i < text.Length - 2; i++)
                if (text[i] == '{') found.Add(text.Substring(i, 3));
            found.Sort(System.StringComparer.Ordinal);
            return string.Join(",", found);
        }

        static string ReadScript(string relative)
        {
            var dir = new DirectoryInfo(CampaignTestKit.ContentDir);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Assets", "Wayfinder", "Scripts")))
                dir = dir.Parent;
            Assert.IsNotNull(dir, "repository root not found");
            return File.ReadAllText(Path.Combine(dir.FullName, "Assets", "Wayfinder", "Scripts", relative));
        }
    }
}
