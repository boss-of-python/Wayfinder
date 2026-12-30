using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Wayfinder.Campaign;
using Wayfinder.Core;
using Wayfinder.Persistence;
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

        static IEnumerable<string> ShippedTables()
        {
            foreach (string path in Directory.GetFiles(Path.GetDirectoryName(LocJsonPath), "loc_*.json"))
                yield return path;
        }

        [Test]
        public void EveryShippedLanguageHasTheEnglishKeySetAndTheSamePlaceholders()
        {
            var english = Table();
            var problems = new List<string>();
            int tables = 0;
            foreach (string path in ShippedTables())
            {
                string name = Path.GetFileName(path);
                string code = Loc.LanguageFromFileName(name);
                Assert.IsNotEmpty(code, "shipped table with an unparsable name: " + name);
                var table = LocalizationTable.FromJson(File.ReadAllText(path));
                tables++;
                Assert.IsTrue(table.Has("language.name"), name + " must name itself for the picker");
                if (code == Loc.FallbackLanguage) continue;
                foreach (var key in english.Keys)
                {
                    if (!table.Has(key)) { problems.Add(name + ": missing " + key); continue; }
                    table.TryGet(key, out var translated);
                    english.TryGet(key, out var source);
                    CollectionAssert.AreEquivalent(Placeholders(source), Placeholders(translated),
                        name + ": " + key + " must keep English's {n} placeholders");
                }
                foreach (var key in table.Keys)
                    if (!english.Has(key)) problems.Add(name + ": extra key " + key);
            }
            Assert.GreaterOrEqual(tables, 2, "the pipeline is only proven by a second shipped table");
            CollectionAssert.IsEmpty(problems);
        }

        static List<string> Placeholders(string text)
        {
            var found = new List<string>();
            if (string.IsNullOrEmpty(text)) return found;
            foreach (Match m in Regex.Matches(text, @"\{(\d+)"))
                if (!found.Contains(m.Groups[1].Value)) found.Add(m.Groups[1].Value);
            return found;
        }

        [Test]
        public void FormattingEveryShippedLanguageProducesNoRawBraces()
        {
            // A translation that drops {0} or renumbers it turns a HUD line into a bare brace;
            // the previous test pins the placeholder list, this one proves the line still formats.
            var args = new object[] { 12.5f, 3f, "N", 1f, 2f, "by road", string.Empty };
            var problems = new List<string>();
            int formatted = 0;
            foreach (string path in ShippedTables())
            {
                string code = Loc.LanguageFromFileName(Path.GetFileName(path));
                Assert.IsNotEmpty(code, "unparsable table name: " + path);
                var table = LocalizationTable.FromJson(File.ReadAllText(path));
                Loc.Load(File.ReadAllText(path), code);      // register + activate
                foreach (var key in table.Keys)
                {
                    table.TryGet(key, out var text);
                    int arity = Placeholders(text).Count == 0 ? 0 : MaxPlaceholder(text) + 1;
                    if (arity == 0) continue;
                    var slice = new object[arity];
                    Array.Copy(args, slice, arity);
                    string line;
                    try { line = Loc.Format(key, "fallback", slice); }
                    catch (FormatException ex) { problems.Add(code + ": " + key + " threw " + ex.Message); continue; }
                    formatted++;
                    if (line.IndexOf('{') >= 0) problems.Add(code + ": " + key + " left a brace: " + line);
                }
            }
            Assert.Greater(formatted, 5, "the scan must reach the parameterised strings");
            CollectionAssert.IsEmpty(problems);
            Loc.UseLanguage(Loc.FallbackLanguage);
        }

        static int MaxPlaceholder(string text)
        {
            int max = -1;
            foreach (Match m in Regex.Matches(text, @"\{(\d+)"))
                max = Math.Max(max, int.Parse(m.Groups[1].Value));
            return max;
        }

        [Test]
        public void LanguageSwitchingUsesTheTableAndDegradesToEnglish()
        {
            var content = Content;
            Assert.IsTrue(content.HasLanguage(Loc.FallbackLanguage));
            CollectionAssert.Contains(Loc.Languages, Loc.FallbackLanguage);
            Assert.AreEqual(Loc.FallbackLanguage, Loc.Languages[0], "English must be first so 'no choice' means English");

            Assert.IsTrue(content.ApplyLanguage("es"));
            Assert.AreEqual("es", Loc.Language);
            Assert.AreEqual("Pausa", Loc.Get("hud.pause", "Pause"), "the shipped Spanish table should be active");
            Assert.AreEqual("Español", Loc.DisplayName("es"));

            // An unknown code (a settings file from a build that shipped more languages) falls back.
            Assert.IsFalse(content.ApplyLanguage("zz"));
            Assert.AreEqual(Loc.FallbackLanguage, Loc.Language);
            Assert.AreEqual("Pause", Loc.Get("hud.pause", "Pause"));

            Assert.IsTrue(content.ApplyLanguage(Loc.FallbackLanguage));
            Assert.AreEqual("English", Loc.DisplayName(Loc.FallbackLanguage));
        }

        [Test]
        public void ASessionUsesTheSavedLanguageAndNormalisesAnUnknownOne()
        {
            // REM-010: language lives in settings.json, and the session is what applies it, so a
            // relaunch comes back in the player's language — and a code this content does not
            // ship is rewritten to English instead of leaving the file disagreeing with the screen.
            string root = NewTempRoot();
            try
            {
                var saves = new SaveService(root);
                var session = NewGame(saves);
                Assert.AreEqual(Loc.FallbackLanguage, Loc.Language);

                Assert.IsTrue(session.UpdateSettings(cfg => cfg.language = "es"), "select Spanish");
                Assert.AreEqual("es", Loc.Language);
                Assert.AreEqual("Pausa", Loc.Get("hud.pause", "Pause"));
                Assert.AreEqual("es", saves.LoadSettings().language, "the choice must persist");

                var reloaded = Reload(root);
                Assert.AreEqual("es", Loc.Language, "a reload must restore the saved language");
                Assert.AreEqual("Pausa", Loc.Get("hud.pause", "Pause"), "after reload");

                Assert.IsTrue(reloaded.UpdateSettings(cfg => cfg.language = "zz"));
                Assert.AreEqual(Loc.FallbackLanguage, Loc.Language);
                Assert.AreEqual(Loc.FallbackLanguage, reloaded.Settings.language,
                    "an unknown language is normalised, not left to fail again next launch");
                Assert.AreEqual("Pause", Loc.Get("hud.pause", "Pause"));
            }
            finally
            {
                Loc.UseLanguage(Loc.FallbackLanguage);
                DeleteRoot(root);
            }
        }

        [Test]
        public void ContentDiscoversEveryShippedTable()
        {
            var content = Content;
            Assert.IsTrue(content.Localizations.ContainsKey("en"), "English is the fallback table");
            Assert.IsTrue(content.Localizations.ContainsKey("es"), "loc_es.json must be discovered, not listed");
            Assert.AreEqual(Loc.FileName, Loc.FileNameFor(Loc.FallbackLanguage));
            Assert.AreEqual("loc_es.json", Loc.FileNameFor("es"));
            Assert.AreEqual("es", Loc.LanguageFromFileName("loc_es.json"));
            Assert.IsFalse(Loc.IsTableFileName("routes.json"));
            Assert.IsFalse(Loc.IsTableFileName("loc_.json"));
            Assert.IsFalse(Loc.IsTableFileName("Content/loc_es.json"), "a path must not pass as a table name");
            Assert.IsEmpty(Loc.LanguageFromFileName("routes.json"));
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
                    string fallback = Unescape(m.Groups[2].Value);
                    if (text != fallback) drift.Add(key + ": table \"" + text + "\" vs code \"" + fallback + "\"");
                }
            }
            Assert.Greater(compared, 20, "the scan must see the localized call sites");
            CollectionAssert.IsEmpty(drift, "table and fallback must agree");
        }

        /// <summary>The C# escape sequences a call-site fallback can legitimately contain.</summary>
        static string Unescape(string literal) =>
            literal.Replace("\\n", "\n").Replace("\\t", "\t").Replace("\\r", "\r")
                   .Replace("\\\"", "\"").Replace("\\\\", "\\");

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
