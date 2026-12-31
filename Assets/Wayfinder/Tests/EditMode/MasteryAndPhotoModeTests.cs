using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Wayfinder.Campaign;
using Wayfinder.Core;
using Wayfinder.Persistence;
using Wayfinder.World;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase F4: the At-Risk haul, Frontier Trial medals, the per-biome Atlas, Photo Mode's clock invariant,
    /// and the opt-in Hardcore mode. Everything that decides something is engine-free and tested here.
    /// </summary>
    public class MasteryAndPhotoModeTests
    {
        // ------------------------------------------------------------------ F4.1 At-Risk haul

        [Test]
        public void AtRisk_SumsEscrowAndCargoAndChargesAQuarterToRescue()
        {
            var summary = ExpeditionRiskRules.Evaluate(true, 240, 100);
            Assert.AreEqual(340, summary.AtRisk);
            Assert.AreEqual(240, summary.EscrowedSalvage);
            Assert.AreEqual(100, summary.CargoValue);
            Assert.AreEqual(85, summary.RescueLoss, "25 % of 340, floored");

            Assert.AreEqual(0, ExpeditionRiskRules.Evaluate(true, 0, 0).RescueLoss);
            Assert.AreEqual(25, ExpeditionRiskRules.RescueLossFor(100));
            Assert.AreEqual(0, ExpeditionRiskRules.RescueLossFor(-50), "a negative bundle cannot invent a loss");

            var negative = ExpeditionRiskRules.Evaluate(true, -200, -10);
            Assert.AreEqual(0, negative.AtRisk, "clamped, never negative");
        }

        [Test]
        public void AtRisk_SurfacesOnlyInTheFieldWithSomethingToLose()
        {
            Assert.IsFalse(ExpeditionRiskRules.ShouldSurface(ExpeditionRiskRules.Evaluate(true, 0, 0)),
                "no risk, no line");
            Assert.IsFalse(ExpeditionRiskRules.ShouldSurface(ExpeditionRiskRules.Evaluate(false, 500, 100)),
                "at the garage nothing is at risk");
            Assert.IsTrue(ExpeditionRiskRules.ShouldSurface(ExpeditionRiskRules.Evaluate(true, 1, 0)));
        }

        // ------------------------------------------------------------------ F4.2 medals

        [Test]
        public void Medals_FollowTheParThresholds()
        {
            const float par = 120f;
            Assert.AreEqual(TrialMedal.Gold, TrialMedalRules.Evaluate(par * 0.85f, par));
            Assert.AreEqual(TrialMedal.Gold, TrialMedalRules.Evaluate(60f, par));
            Assert.AreEqual(TrialMedal.Silver, TrialMedalRules.Evaluate(par * 0.86f, par));
            Assert.AreEqual(TrialMedal.Silver, TrialMedalRules.Evaluate(par, par), "exactly par is still Silver");
            Assert.AreEqual(TrialMedal.Bronze, TrialMedalRules.Evaluate(par + 0.1f, par));
            Assert.AreEqual(TrialMedal.None, TrialMedalRules.Evaluate(null, par), "never finished, no medal");
            Assert.AreEqual(TrialMedal.None, TrialMedalRules.Evaluate(par, 0f), "no par, no medal");
            Assert.AreEqual(TrialMedal.None, TrialMedalRules.Evaluate(0f, par));

            Assert.IsTrue(TrialMedalRules.IsUpgrade(TrialMedal.Silver, TrialMedal.Gold));
            Assert.IsFalse(TrialMedalRules.IsUpgrade(TrialMedal.Gold, TrialMedal.Silver));
            Assert.IsFalse(TrialMedalRules.IsUpgrade(TrialMedal.None, TrialMedal.None));
        }

        [Test]
        public void Medals_ImproveWithThePersonalBestAndNeverPayTwice()
        {
            string root = CampaignTestKit.NewTempRoot();
            try
            {
                var s = CampaignTestKit.NewGame(new SaveService(root));
                var trial = FindTrial(s);
                float par = trial.ParSeconds;
                int before = s.Economy.BankedSalvage;

                CampaignTestKit.Ok(s.RecordTrialRun(trial.Id, par * 1.2f, out _), "slow first run");
                Assert.AreEqual(TrialMedal.Bronze, TrialMedalRules.Evaluate(s.BestTrialTime(trial.Id), par));
                Assert.AreEqual(before + trial.RewardSalvage, s.Economy.BankedSalvage, "the first completion pays once");

                CampaignTestKit.Ok(s.RecordTrialRun(trial.Id, par * 0.8f, out bool best), "gold run");
                Assert.IsTrue(best);
                Assert.AreEqual(TrialMedal.Gold, TrialMedalRules.Evaluate(s.BestTrialTime(trial.Id), par),
                    "a faster run upgrades the medal");
                Assert.AreEqual(before + trial.RewardSalvage, s.Economy.BankedSalvage,
                    "and pays nothing more — no economy arbitrage");

                s.SaveNow();
                var reloaded = CampaignTestKit.Reload(root);
                Assert.AreEqual(before + trial.RewardSalvage, reloaded.Economy.BankedSalvage);
                Assert.AreEqual(TrialMedal.Gold, TrialMedalRules.Evaluate(reloaded.BestTrialTime(trial.Id), par),
                    "medals survive a save because they are derived from the saved best");
            }
            finally
            {
                CampaignTestKit.DeleteRoot(root);
            }
        }

        // ------------------------------------------------------------------ F4.3 Atlas

        [Test]
        public void Atlas_PercentagesArePerBiomeAveragesOfTheFiveCategories()
        {
            Assert.AreEqual(0.5f, AtlasCompletionModel.Fraction(5, 10), 1e-4f);
            Assert.AreEqual(0f, AtlasCompletionModel.Fraction(5, 0) - 1f, 1e-4f, "nothing to collect counts as done");
            Assert.AreEqual(1f, AtlasCompletionModel.Fraction(40, 10), 1e-4f, "clamped");

            var counts = new AtlasCounts
            {
                LandmarksFound = 5, LandmarksTotal = 5,
                RoadsDriven = 5, RoadsTotal = 10,
                RelicsFound = 0, RelicsTotal = 4,
                RelaysRestored = 0, RelaysTotal = 2,
                TrialsCleared = 1, TrialsTotal = 4
            };
            var biome = new AtlasBiomeProgress(WorldBiome.Canyon, counts);
            // (1 + 0.5 + 0 + 0 + 0.25) / 5 = 35 %
            Assert.AreEqual(35, biome.Percent);
            Assert.IsFalse(biome.Complete);
            Assert.AreEqual(1f, biome.LandmarkFraction, 1e-4f);
            Assert.AreEqual(0.25f, biome.TrialFraction, 1e-4f);
        }

        [Test]
        public void Atlas_ComputesAllFiveBiomesAndAnOverall()
        {
            var biomes = new[]
            {
                WorldBiome.Forest, WorldBiome.Canyon, WorldBiome.City, WorldBiome.Wetlands, WorldBiome.Highlands
            };
            var full = new AtlasCounts { LandmarksFound = 3, LandmarksTotal = 3 };
            var half = new AtlasCounts { LandmarksFound = 1, LandmarksTotal = 2 };
            var empty = default(AtlasCounts);
            var progress = AtlasCompletionModel.Compute(biomes, new List<AtlasCounts> { full, full, half, empty, empty });

            Assert.AreEqual(5, progress.Count);
            Assert.AreEqual(100, progress.Biomes[0].Percent);
            // Half the landmarks and nothing else authored: 0.5 on one category, 1.0 on the four empty ones.
            Assert.AreEqual(90, progress.Biomes[2].Percent);
            Assert.AreEqual(100, progress.Biomes[3].Percent, "a biome with nothing authored is not a chore");
            Assert.AreEqual(98, progress.Percent, "(100 + 100 + 90 + 100 + 100) / 5");
            Assert.IsFalse(progress.Complete);

            var all = AtlasCompletionModel.Compute(biomes, new List<AtlasCounts> { full, full, full, full, full });
            Assert.IsTrue(all.Complete);
            Assert.AreEqual(100, all.Percent);

            var none = AtlasCompletionModel.Compute(new WorldBiome[0], new List<AtlasCounts>());
            Assert.AreEqual(0, none.Count);
            Assert.AreEqual(0, none.Percent);
        }

        // ------------------------------------------------------------------ F4.4 Photo mode

        [Test]
        public void PhotoMode_PreviewIsBoundedAndBrighterByDayThanNight()
        {
            foreach (float f in PhotoModeRules.PreviewFractions)
                Assert.Greater(PhotoModeRules.AmbientMultiplierFor(f), 0.2f);

            float noon = PhotoModeRules.AmbientMultiplierFor(0.5f);
            float midnight = PhotoModeRules.AmbientMultiplierFor(0.0f);
            Assert.Greater(noon, midnight, "midday is brighter than midnight");
            Assert.LessOrEqual(noon, 1.1f, "the preview never blows out the scene");
            Assert.GreaterOrEqual(midnight, 0.25f, "and never leaves it black");

            Assert.AreEqual(0, PhotoModeRules.NextPreset(PhotoModeRules.PreviewFractions.Length - 1),
                "cycling wraps");
            Assert.AreEqual(1, PhotoModeRules.NextPreset(0));
            Assert.IsFalse(PhotoModeRules.IsPreviewing(0.4f, 0.4f));
            Assert.IsTrue(PhotoModeRules.IsPreviewing(0.4f, 0.76f));
        }

        [Test]
        public void PhotoMode_NeverTouchesTheSimulationClock()
        {
            var clock = new SimulationTime();
            clock.Advance(1234.5f);
            double elapsed = clock.ElapsedSimulationSeconds;
            float day = clock.DayTimeSeconds;

            // Everything photo mode does is presentation: it reads a preset fraction and writes ambient light.
            for (int i = 0; i < PhotoModeRules.PreviewFractions.Length; i++)
            {
                float fraction = PhotoModeRules.FractionOf(i);
                Assert.IsTrue(fraction >= 0f && fraction < 1f);
                _ = PhotoModeRules.AmbientMultiplierFor(fraction);
            }
            Assert.AreEqual(elapsed, clock.ElapsedSimulationSeconds, "photo mode cannot advance the clock");
            Assert.AreEqual(day, clock.DayTimeSeconds, "and cannot skip a tide by previewing dawn");

            // A paused clock also refuses to move, which is what the flow token guarantees.
            clock.Paused = true;
            clock.Advance(600f);
            Assert.AreEqual(day, clock.DayTimeSeconds);
        }

        // ------------------------------------------------------------------ F4.5 Hardcore

        [Test]
        public void Hardcore_ModifiersAreOptInAndDefaultsStayUntouched()
        {
            Assert.AreEqual(1f, HardcoreModeRules.FuelMultiplierFor(false), 1e-4f);
            Assert.AreEqual(1.25f, HardcoreModeRules.FuelMultiplierFor(true), 1e-4f);
            Assert.IsTrue(HardcoreModeRules.FastTravelAllowed(false));
            Assert.IsFalse(HardcoreModeRules.FastTravelAllowed(true), "hardcore drives between hubs");
            Assert.AreEqual(1f, HardcoreModeRules.NightAmbientFor(true, false), 1e-4f, "only the night darkens");
            Assert.AreEqual(0.7f, HardcoreModeRules.NightAmbientFor(true, true), 1e-4f);
            Assert.AreEqual(1f, HardcoreModeRules.NightAmbientFor(false, true), 1e-4f);

            var payload = new SavePayload();
            Assert.IsFalse(payload.hardcoreMode, "an existing save, and every old file, is the normal game");
        }

        [Test]
        public void Hardcore_SurvivesASaveRoundTripAndBlocksFastTravel()
        {
            string root = CampaignTestKit.NewTempRoot();
            try
            {
                var saves = new SaveService(root);
                var result = CampaignSession.StartNew(saves, CampaignTestKit.Content, new SaveSlotId(0));
                Assert.IsTrue(result.Playable, result.Detail);
                var session = result.Session;
                Assert.IsFalse(session.HardcoreMode, "a new save is normal unless asked otherwise");

                session.SetHardcoreMode(true);
                session.SaveNow();
                var reloaded = CampaignTestKit.Reload(root);
                Assert.IsTrue(reloaded.HardcoreMode, "the flag is additive and round-trips");

                var gate = reloaded.TravelToHub(CampaignTestKit.Home, false, false);
                Assert.IsFalse(gate.Success, "hardcore has no fast travel");
                Assert.AreEqual(FailureReason.WrongState, gate.Reason);
            }
            finally
            {
                CampaignTestKit.DeleteRoot(root);
            }
        }

        // ------------------------------------------------------------------ localization parity

        [Test]
        public void Localization_NewF4KeysExistInBothLanguagesWithTheSamePlaceholders()
        {
            var en = LoadLoc("loc_en.json");
            var es = LoadLoc("loc_es.json");
            string[] keys =
            {
                "hud.atrisk", "hud.photo", "hud.trial.medal", "journal.atlas", "journal.atlas.biome",
                "journal.trial.medal", "journal.biome.forest", "journal.biome.canyon", "journal.biome.city",
                "journal.biome.wetlands", "journal.biome.highlands", "medal.gold", "medal.silver", "medal.bronze",
                "photo.title", "photo.time.real", "photo.time.dawn", "photo.time.day", "photo.time.dusk",
                "photo.time.night", "photo.orbit.left", "photo.orbit.right", "photo.zoom.in", "photo.zoom.out",
                "photo.exit", "title.hardcore.on", "title.hardcore.off",
                "a11y.photo.enter", "a11y.photo.enter.hint", "a11y.photo.exit", "a11y.photo.time",
                "a11y.photo.time.hint", "a11y.photo.orbit", "a11y.photo.zoom",
                "a11y.title.hardcore", "a11y.title.hardcore.hint"
            };

            foreach (string key in keys)
            {
                Assert.IsTrue(en.ContainsKey(key), $"loc_en is missing '{key}'");
                Assert.IsTrue(es.ContainsKey(key), $"loc_es is missing '{key}'");
                Assert.AreEqual(Placeholders(en[key]), Placeholders(es[key]), $"placeholders differ for '{key}'");
            }
        }

        static Dictionary<string, string> LoadLoc(string file)
        {
            string path = Path.Combine(CampaignTestKit.ContentDir, file);
            var json = JObject.Parse(File.ReadAllText(path));
            var table = new Dictionary<string, string>();
            foreach (var pair in json)
                if (!pair.Key.StartsWith("_")) table[pair.Key] = pair.Value?.ToString() ?? string.Empty;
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

        static WorldEventDefinition FindTrial(CampaignSession session)
        {
            foreach (var e in session.WorldEvents.All)
                if (e.IsTrial && e.ParSeconds > 0f && e.RewardSalvage > 0) return e;
            foreach (var e in session.WorldEvents.All)
                if (e.IsTrial) return e;
            Assert.Fail("the content ships no Frontier Trial");
            return null;
        }
    }
}
