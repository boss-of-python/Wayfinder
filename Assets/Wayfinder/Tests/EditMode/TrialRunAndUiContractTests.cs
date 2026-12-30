using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Wayfinder.Campaign;
using Wayfinder.Core;
using Wayfinder.Persistence;
using static Wayfinder.Tests.CampaignTestKit;

namespace Wayfinder.Tests
{
    /// <summary>
    /// PR #58 hotfix: a Frontier Trial must be a driven run (not a parked double-tap), a cancelled run
    /// must never resume, and the driver must not scale its own fonts on top of the CanvasScaler.
    /// </summary>
    public class TrialRunAndUiContractTests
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
                        if (Directory.Exists(Path.Combine(dir.FullName, "Assets", "Wayfinder", "Scripts")))
                            return dir.FullName;
                        dir = dir.Parent;
                    }
                }
                throw new DirectoryNotFoundException("repository root not found");
#endif
            }
        }

        static string Script(string relative) =>
            File.ReadAllText(Path.Combine(RepoRoot, "Assets", "Wayfinder", "Scripts", relative));

        static WorldEventDefinition Trial() =>
            WorldEventDirector.Load(Content.WorldEventsJson).All.First(e => e.IsTrial);

        [Test]
        public void AParkedDoubleTapCannotFinishATrial_HOTFIX()
        {
            var trial = Trial();
            var run = new TrialRun();
            run.Start(trial, 100.0);

            // Tap immediately, twice: no distance, no time, so nothing may bank.
            Assert.IsFalse(run.CanFinish(100.0), "a double-tap at the start line must not complete the run");
            Assert.IsFalse(run.CanFinish(100.1), "0.1 s is not a run");
            Assert.Greater(run.RemainingDistanceMeters(), 0f, "the run still owes distance");

            // Time alone is not enough either.
            Assert.IsFalse(run.CanFinish(400.0), "sitting still does not finish a trial");

            // Real driving does, once the floor is met.
            run.AddDistance(TrialRun.RequiredDistanceMeters(trial));
            Assert.IsTrue(run.CanFinish(400.0));
        }

        [Test]
        public void TrialDistanceFloorScalesWithTheTrialsParTime_HOTFIX()
        {
            var trial = Trial();
            float required = TrialRun.RequiredDistanceMeters(trial);
            Assert.GreaterOrEqual(required, TrialRun.MinimumDistanceMeters, "there is always a distance floor");
            Assert.AreEqual(Math.Max(TrialRun.MinimumDistanceMeters, trial.ParSeconds * TrialRun.MetersPerParSecond),
                required, 0.001f);

            var shortRun = new TrialRun();
            shortRun.Start(trial, 0.0);
            shortRun.AddDistance(required - 10f);
            Assert.IsFalse(shortRun.CanFinish(500.0), "just under the floor is still not a run");
            Assert.AreEqual(10f, shortRun.RemainingDistanceMeters(), 0.01f);
        }

        [Test]
        public void ATrialRunCancelsCleanlyAndNeverResumes_HOTFIX()
        {
            var trial = Trial();
            var run = new TrialRun();
            run.Start(trial, 10.0);
            run.AddDistance(80f);
            run.Cancel();

            Assert.IsFalse(run.Active, "a cancelled run is over");
            Assert.AreEqual(0f, run.DistanceMeters, 0.001f, "cancelling banks nothing");
            Assert.IsFalse(run.CanFinish(1000.0), "a cancelled run can never finish");

            // Distance fed to an inactive run is ignored, so a stale reference cannot accumulate a best.
            run.AddDistance(5000f);
            Assert.AreEqual(0f, run.DistanceMeters, 0.001f);

            // Negative and non-finite deltas never subtract distance.
            run.Start(trial, 0.0);
            run.AddDistance(50f);
            run.AddDistance(-100f);
            run.AddDistance(float.NaN);
            run.AddDistance(float.PositiveInfinity);
            Assert.AreEqual(50f, run.DistanceMeters, 0.001f);
        }

        [Test]
        public void TheSessionRefusesSubSecondTrialRunsAndBanksNothing_HOTFIX()
        {
            string root = NewTempRoot();
            try
            {
                var s = NewGame(new SaveService(root));
                var trial = s.WorldEvents.All.First(e => e.IsTrial);
                int before = s.Economy.BankedSalvage;

                var tooShort = s.RecordTrialRun(trial.Id, 0.1f, out bool best);
                Assert.IsFalse(tooShort.Success, "a 0.1 s run must be refused");
                Assert.IsFalse(best);
                Assert.AreEqual(before, s.Economy.BankedSalvage, "a refused run pays nothing");
                Assert.IsNull(s.BestTrialTime(trial.Id), "a refused run must not save a personal best");
                Assert.IsFalse(s.Discovery.RewardLedger.IsClaimed(trial.RewardKey),
                    "a refused run must not consume the reward key either");

                // A genuine run still works.
                Ok(s.RecordTrialRun(trial.Id, 240f, out bool isBest), "a real run");
                Assert.IsTrue(isBest);
                Assert.AreEqual(before + trial.RewardSalvage, s.Economy.BankedSalvage);
            }
            finally
            {
                DeleteRoot(root);
            }
        }

        [Test]
        public void TheDriverDoesNotScaleFontsOnTopOfTheCanvasScaler_HOTFIX()
        {
            string driver = Script("Presentation/VerticalSliceDriver.cs");

            // BUG 6: CanvasScaler.scaleFactor already applies 100–150 %; multiplying fonts too gave 225 %.
            Assert.IsTrue(driver.Contains("CanvasScaler") && driver.Contains("scaleFactor"),
                "the canvas scaler must own UI scale");
            Assert.IsFalse(Regex.IsMatch(driver, @"baseSize\s*\*\s*(_session|scale)"),
                "UiFont must not multiply the authored size by uiScale");

            var font = Regex.Match(driver, @"int UiFont\(int baseSize\)[^;{]*(\{[^}]*\}|=>[^;]*;)");
            Assert.IsTrue(font.Success, "UiFont must stay a single, reviewable helper");
            Assert.IsFalse(font.Value.Contains("uiScale"),
                "UiFont must not read uiScale — that is double scaling");
        }

        [Test]
        public void TheDriverRelabelsTheJournalAndRefreshesTheTrialButtonOnSettingsChange_HOTFIX()
        {
            string driver = Script("Presentation/VerticalSliceDriver.cs");
            var settings = Regex.Match(driver, @"void ApplySettingsToUi\(\)[\s\S]*?^\s{8}\}", RegexOptions.Multiline);
            Assert.IsTrue(settings.Success, "ApplySettingsToUi must exist");

            Assert.IsTrue(settings.Value.Contains("_journalButton"),
                "a language switch must re-label the journal button (BUG 7)");
            Assert.IsTrue(settings.Value.Contains("RefreshTrialButton()"),
                "the trial button's own label must follow a language switch");
            Assert.IsTrue(settings.Value.Contains("hud.journal"), "the journal label goes through Loc");
        }

        [Test]
        public void TheTrialFlowCancelsOnExpeditionEndAndBiomeChange_HOTFIX()
        {
            string driver = Script("Presentation/VerticalSliceDriver.cs");
            Assert.IsTrue(driver.Contains("TickTrialRun"), "the run must be ticked, not just started");
            Assert.IsTrue(driver.Contains("_session.Expedition.IsActive"),
                "a run must not survive back to the garage or a rescue");
            Assert.IsTrue(driver.Contains("NearestBiome"), "leaving the trial's biome cancels the run");
            Assert.IsTrue(driver.Contains("CancelTrialRun"), "cancelling is one reviewed path");
            Assert.IsTrue(driver.Contains("TrialRun"), "the driver uses the tested rule object, not ad-hoc fields");
        }

        [Test]
        public void EveryLanguageTableStillMirrorsEnglishAfterTheHotfix_HOTFIX()
        {
            var tables = new Dictionary<string, HashSet<string>>();
            foreach (string file in Directory.GetFiles(
                         Path.Combine(RepoRoot, "Assets", "Wayfinder", "Content"), "loc_*.json"))
            {
                string code = Path.GetFileNameWithoutExtension(file).Substring(4);
                var keys = new HashSet<string>(StringComparer.Ordinal);
                foreach (var property in Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(file)).Properties())
                    if (!property.Name.StartsWith("_", StringComparison.Ordinal)) keys.Add(property.Name);
                tables[code] = keys;
            }

            Assert.IsTrue(tables.ContainsKey("en"), "loc_en.json must exist");
            var english = tables["en"];
            foreach (var pair in tables)
            {
                if (pair.Key == "en") continue;
                var missing = english.Except(pair.Value).ToList();
                var extra = pair.Value.Except(english).ToList();
                CollectionAssert.IsEmpty(missing,
                    $"loc_{pair.Key}.json is missing keys: {string.Join(", ", missing.Take(6))}");
                CollectionAssert.IsEmpty(extra,
                    $"loc_{pair.Key}.json has keys English lacks: {string.Join(", ", extra.Take(6))}");
            }

            Assert.IsTrue(english.Contains("hud.trial.need_distance"), "the new distance toast is localized");
            Assert.IsTrue(english.Contains("hud.trial.cancelled"), "the cancel toast is localized");
        }
    }
}
