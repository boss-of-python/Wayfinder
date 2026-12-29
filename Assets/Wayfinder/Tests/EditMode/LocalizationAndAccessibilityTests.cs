using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Wayfinder.Campaign;
using Wayfinder.Core;
using static Wayfinder.Tests.CampaignTestKit;

namespace Wayfinder.Tests
{
    /// <summary>
    /// ISS-032 / ISS-033 / KI-012 / KI-031: the English table, the key coverage of the code
    /// that reads it, and the accessibility rules the UI is held to.
    ///
    /// Coverage is asserted by reading the source for <c>Loc.Get("…")</c> and
    /// <c>Loc.Format("…")</c> literals — the same technique the shader pin test uses — so a
    /// new hardcoded string that forgets the table fails here instead of shipping.
    /// </summary>
    public class LocalizationAndAccessibilityTests
    {
        static string RepoRoot
        {
            get
            {
#if UNITY_5_3_OR_NEWER
                string content = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "Wayfinder", "Content"));
                return Path.GetFullPath(Path.Combine(content, "..", "..", ".."));
#else
                foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
                {
                    var dir = new DirectoryInfo(start);
                    while (dir != null)
                    {
                        if (Directory.Exists(Path.Combine(dir.FullName, "Assets", "Wayfinder", "Content")))
                            return dir.FullName;
                        dir = dir.Parent;
                    }
                }
                throw new DirectoryNotFoundException("repository root not found");
#endif
            }
        }

        static string LocJsonPath => Path.Combine(RepoRoot, "Assets", "Wayfinder", "Content", Loc.FileName);

        static LocalizationTable Table() => LocalizationTable.FromJson(File.ReadAllText(LocJsonPath));

        [Test]
        public void TheTableParsesAndEveryEntryHasText()
        {
            var table = Table();
            Assert.Greater(table.Count, 30, "the English table must cover the HUD, map and title");
            foreach (var key in table.Keys)
            {
                Assert.IsFalse(key.StartsWith("_"), "authoring notes must not become keys: " + key);
                Assert.IsTrue(table.TryGet(key, out var text), key);
                Assert.IsFalse(string.IsNullOrWhiteSpace(text), "empty string for " + key);
            }
            // Duplicate keys are a silent content bug; the parser keeps the last one, so the
            // raw file is checked for repeats instead.
            var raw = File.ReadAllText(LocJsonPath);
            var keys = new List<string>();
            foreach (Match m in Regex.Matches(raw, "\"([a-z0-9_.]+)\"\\s*:"))
            {
                string key = m.Groups[1].Value;
                Assert.IsFalse(keys.Contains(key), "duplicate key: " + key);
                keys.Add(key);
            }
        }

        [Test]
        public void ContentLoadsTheTableAndTheEnglishFallbackStillWorks()
        {
            // The canonical content ships loc_en.json, so loading content makes it active.
            CollectionAssert.Contains(CampaignContent.OptionalFiles, Loc.FileName,
                "the table must be an optional content file so ProjectSetup and CampaignHost copy it");
            Assert.IsTrue(Content.LocalizationJson.Length > 0, "canonical content ships " + Loc.FileName);
            var table = Loc.Load(Content.LocalizationJson);
            Assert.Greater(table.Count, 0);
            Assert.AreEqual("Route here", Loc.Get("map.button.route", "fallback-unused"));

            // A missing key returns the caller's English text, never the raw key.
            Assert.AreEqual("Some English text", Loc.Get("map.key.that.does.not.exist", "Some English text"));

            // An empty table (no content) behaves exactly like the pre-localization build.
            Loc.Use(LocalizationTable.Empty);
            Assert.AreEqual("Route here", Loc.Get("map.button.route", "Route here"));
            Loc.Load(Content.LocalizationJson);
        }

        [Test]
        public void TheEnglishTableSaysExactlyWhatTheCodeFallsBackTo()
        {
            // Every call site carries its English text as the fallback, so the shipped table
            // and a table-less build must show the same words. If they drift, the game's
            // wording silently depends on whether content finished loading — this caught
            // the title screen's "New" vs "New game".
            var table = Table();
            var pattern = new Regex("Loc\\.(?:Get|Format)\\(\\s*\"([a-z0-9_]+(?:\\.[a-z0-9_]+)+)\"\\s*,\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            var drift = new List<string>();
            int compared = 0;
            string scripts = Path.Combine(RepoRoot, "Assets", "Wayfinder", "Scripts");
            foreach (var file in Directory.GetFiles(scripts, "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains("/Tests/")) continue;
                foreach (Match m in pattern.Matches(File.ReadAllText(file)))
                {
                    string key = m.Groups[1].Value;
                    if (!table.TryGet(key, out var text)) continue;   // covered by the key test
                    compared++;
                    string fallback = m.Groups[2].Value.Replace("\\\"", "\"").Replace("\\\\", "\\");
                    if (text != fallback) drift.Add(key + ": table \"" + text + "\" vs code \"" + fallback + "\"");
                }
            }
            Assert.Greater(compared, 20, "the scan must see the localized call sites");
            CollectionAssert.IsEmpty(drift, "table and fallback must agree");
        }

        [Test]
        public void EveryLocKeyUsedInTheSourceExistsInTheTable()
        {
            var table = Table();
            // Only real keys are scanned: the XML docs in Loc/AccessibleControls use a
            // literal "…" as an example and must not be treated as a missing key.
            var pattern = new Regex("Loc\\.(?:Get|Format)\\(\\s*\"([a-z0-9_]+(?:\\.[a-z0-9_]+)+)\"");
            var missing = new List<string>();
            int found = 0;
            string scripts = Path.Combine(RepoRoot, "Assets", "Wayfinder", "Scripts");
            foreach (var file in Directory.GetFiles(scripts, "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains("/Tests/")) continue;
                foreach (Match m in pattern.Matches(File.ReadAllText(file)))
                {
                    found++;
                    string key = m.Groups[1].Value;
                    if (!table.Has(key) && !missing.Contains(key)) missing.Add(key);
                }
            }
            Assert.Greater(found, 10, "the scan must see the localized call sites");
            CollectionAssert.IsEmpty(missing, "keys used in code but absent from " + Loc.FileName +
                                              ": " + string.Join(", ", missing));
        }

        [Test]
        public void EveryAccessibilityLabelAndHintKeyExists()
        {
            var table = Table();
            var missing = table.Missing(AccessibleControls.RequiredKeys());
            CollectionAssert.IsEmpty(missing, "missing a11y keys: " + string.Join(", ", missing));

            // The catalog is usable: every control resolves to real text, not its key.
            foreach (var entry in AccessibleControls.All)
            {
                Assert.IsTrue(AccessibleControls.Has(entry.ControlId), entry.ControlId);
                Loc.Use(table);
                string label = AccessibleControls.LabelFor(entry.ControlId);
                Assert.IsFalse(label.StartsWith("a11y.", StringComparison.Ordinal),
                    entry.ControlId + " must resolve to text, not a key");
                Assert.IsFalse(string.IsNullOrWhiteSpace(label));
            }
        }

        [Test]
        public void FormatArgumentsWorkForTheParameterisedStrings()
        {
            Loc.Use(Table());
            Assert.AreEqual("Route to cache.forest.a: 12 m N",
                Loc.Format("map.route.title", "x", "cache.forest.a", "12 m", "N"));
            Assert.AreEqual("3.4 km by road, not yet driven (faint)",
                Loc.Format("map.route.road_unknown", "x", 3.4f));
            Assert.AreEqual("Slot 2", Loc.Format("title.slot", "x", 2));
        }

        [Test]
        public void TouchTargetsAndUiScaleFollowTheRules()
        {
            Assert.AreEqual(48f, AccessibilityRules.MinTouchTargetDp, 0.001f);
            Assert.IsFalse(AccessibilityRules.MeetsTouchTarget(40f, 40f));
            Assert.IsFalse(AccessibilityRules.MeetsTouchTarget(60f, 40f), "one short side is enough to fail");
            Assert.IsTrue(AccessibilityRules.MeetsTouchTarget(48f, 48f));
            Assert.AreEqual(48f, AccessibilityRules.EnforceTouchTarget(30f), 0.001f);
            Assert.AreEqual(70f, AccessibilityRules.EnforceTouchTarget(70f), 0.001f);

            Assert.AreEqual(1f, AccessibilityRules.ClampUiScale(0.2f), 0.001f);
            Assert.AreEqual(1.5f, AccessibilityRules.ClampUiScale(9f), 0.001f);
            Assert.AreEqual(1.25f, AccessibilityRules.ClampUiScale(1.25f), 0.001f);
            Assert.AreEqual(1f, AccessibilityRules.ClampUiScale(float.NaN), 0.001f);
        }

        [Test]
        public void ContrastMathsMatchesWcagReferenceValues()
        {
            // Black on white is 21:1; identical colours are 1:1.
            Assert.AreEqual(21f, AccessibilityRules.ContrastRatio(0f, 0f, 0f, 1f, 1f, 1f), 0.01f);
            Assert.AreEqual(1f, AccessibilityRules.ContrastRatio(0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f), 0.001f);
            Assert.AreEqual(0f, AccessibilityRules.RelativeLuminance(0f, 0f, 0f), 0.0001f);
            Assert.AreEqual(1f, AccessibilityRules.RelativeLuminance(1f, 1f, 1f), 0.001f);

            // The HUD's dark panel against its light text passes AA comfortably.
            Assert.IsTrue(AccessibilityRules.MeetsContrast(0.92f, 0.92f, 0.92f, 0.10f, 0.20f, 0.22f));

            // Mid grey on white does not.
            Assert.IsFalse(AccessibilityRules.MeetsContrast(0.6f, 0.6f, 0.6f, 1f, 1f, 1f));

            // High contrast only ever asks for more.
            Assert.GreaterOrEqual(AccessibilityRules.ContrastBoost(true), AccessibilityRules.ContrastBoost(false));
            Assert.AreEqual(1f, AccessibilityRules.ContrastBoost(false), 0.0001f);
        }

        [Test]
        public void LocalizationParserRejectsMalformedTables()
        {
            Assert.Throws<FormatException>(() => LocalizationTable.FromJson("{ \"a\": 1 }"));
            Assert.Throws<FormatException>(() => LocalizationTable.FromJson("{ \"a\": \"b\" "));
            Assert.Throws<FormatException>(() => LocalizationTable.FromJson("not json"));
            var escapes = LocalizationTable.FromJson("{ \"a\": \"line\\nbreak \\\"quoted\\\"\" }");
            Assert.IsTrue(escapes.TryGet("a", out var text));
            Assert.AreEqual("line\nbreak \"quoted\"", text);
            Assert.AreEqual(0, LocalizationTable.FromJson("{ }").Count);
        }
    }
}
