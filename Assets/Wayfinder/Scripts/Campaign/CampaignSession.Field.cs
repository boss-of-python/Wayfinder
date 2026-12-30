using System;
using System.Collections.Generic;
using System.Globalization;
using Wayfinder.Core;
using Wayfinder.Persistence;
using Wayfinder.Progression;
using Wayfinder.Simulation;

namespace Wayfinder.Campaign
{
    /// <summary>Field actions during an expedition (§2.3 Drive/Discover/Collect, §8, §12.2).</summary>
    public sealed partial class CampaignSession
    {
        // ================================================================== field actions

        /// <summary>Vehicle telemetry pushed by the presentation layer each frame (or at a fixed cadence).</summary>
        public void UpdateVehicle(Pose pose, float fuelLiters, int engine, int suspension, int tires, int body,
            float simulationDeltaSeconds)
        {
            float fuel = float.IsNaN(fuelLiters) ? FuelLiters : MathUtil.Clamp(fuelLiters, 0f, FuelCapacityLiters);
            bool changed = false;
            if (Expedition.IsActive)
            {
                if (Expedition.Pose.IsSet)
                {
                    float step = pose.Position.DistanceXZ(Expedition.Pose.Position);
                    if (step < MaxPlausibleStepMeters) Expedition.Stats.DistanceMeters += step;
                    changed |= step > 0.5f;
                }
                Expedition.Pose = pose;
                // §13.4: standing on a road is what makes it a known route. The sampler
                // itself is stride-limited, so this costs one network pass per 10 m.
                if (RouteKnowledge.Observe(EnsureRoutes(), pose.Position.X, pose.Position.Z) > 0)
                    changed = true;
                if (fuel < FuelLiters) Expedition.Stats.FuelUsedLiters += FuelLiters - fuel;
                if (simulationDeltaSeconds > 0f)
                {
                    Expedition.ElapsedSimulationSeconds += simulationDeltaSeconds;
                    Clock.Advance(simulationDeltaSeconds);
                }
            }
            changed |= Math.Abs(fuel - FuelLiters) > 0.01f;
            FuelLiters = fuel;
            changed |= SetCondition(ref Damage.EngineCondition, engine) | SetCondition(ref Damage.SuspensionCondition, suspension) |
                       SetCondition(ref Damage.TiresCondition, tires) | SetCondition(ref Damage.BodyCondition, body);
            if (changed) _autosave.MarkDirty();
        }

        static bool SetCondition(ref int field, int value)
        {
            int clamped = value < 0 ? 0 : (value > 100 ? 100 : value);
            if (clamped == field) return false;
            field = clamped;
            return true;
        }

        /// <summary>Records a validated safe reset pose (sampled by <see cref="SafePoseSampler"/>).</summary>
        public void RecordSafePose(Pose pose)
        {
            if (!Expedition.IsActive) return;
            Expedition.LastSafePose = pose;
            _autosave.MarkDirty();
        }

        public CommandResult CollectCache(string cacheId)
        {
            if (!Expedition.IsActive) return CommandResult.Fail(FailureReason.WrongState, "no active expedition");
            if (!Content.TryGetContents(cacheId, out var contents))
                return CommandResult.Fail(FailureReason.ContentMissing, $"unknown cache '{cacheId}'");
            var result = Transactions.Execute(new CollectPickup(NextTransactionId(), new ContentId(cacheId), Cargo));
            if (!result.Success) return result;
            Expedition.Stats.CachesCollected++;
            if (contents.SalvageUnits > 0) ReportMission(MissionConditionType.CollectQuestItem, ItemCatalog.SalvageBundle);
            _autosave.MarkDirty();
            return result;
        }

        public CommandResult DiscoverLandmark(string landmarkId, float speedKph, float observedSeconds)
        {
            if (!Expedition.IsActive) return CommandResult.Fail(FailureReason.WrongState, "no active expedition");
            if (string.IsNullOrEmpty(landmarkId) || !Content.Landmarks.TryGetValue(landmarkId, out var landmark))
                return CommandResult.Fail(FailureReason.InvalidTarget, $"unknown landmark '{landmarkId}'");
            if (Discovery.IsLandmarkDiscovered(landmarkId))
                return CommandResult.Fail(FailureReason.AlreadyApplied, "already discovered");
            if (!Discovery.TryDiscoverLandmark(landmarkId, speedKph, observedSeconds, out _, NextTransactionId()))
                return CommandResult.Fail(FailureReason.WrongState, "slow below 15 km/h and observe for 2 s (§8.2)");
            Expedition.Stats.LandmarksDiscovered++;
            Notice(CampaignNoticeKind.LandmarkDiscovered,
                $"Discovered {landmark.Name} (+{DiscoveryService.LandmarkDiscoveryRewardSalvage} Salvage pending)",
                DiscoveryService.LandmarkDiscoveryRewardSalvage, landmarkId);
            ReportMission(MissionConditionType.DiscoverLandmark, landmarkId);
            bool vista = landmark.Vista;
            foreach (var sliceLandmark in Content.Slice.Landmarks)
                if (sliceLandmark.Id == landmarkId && sliceLandmark.Vista) vista = true;
            if (vista) RevealAround(landmark.Position.X, landmark.Position.Z, vista: true);
            _autosave.MarkDirty();
            return CommandResult.Ok();
        }

        /// <summary>
        /// Map reveal (§8.1): 96 m while driving, 384 m from a vista, filtered by terrain
        /// line-of-sight from <see cref="MapTerrain"/> so cells behind major ridges stay fogged.
        /// Returns newly revealed countable cells.
        /// </summary>
        public int RevealAround(float x, float z, bool vista)
        {
            if (!Expedition.IsActive) return 0;
            int escrowBefore = Economy.EscrowedSalvage;
            int newly = Discovery.RevealVisibleAround(x, z, vista, HeightSampler);
            if (newly <= 0) return 0;
            Expedition.Stats.CellsRevealed += newly;
            Missions.SetConditionProgress(MissionConditionType.RevealMapPercent, "map", (int)Discovery.MapCoveragePercent);
            int mappingGain = Economy.EscrowedSalvage - escrowBefore;
            if (mappingGain > 0)
                Notice(CampaignNoticeKind.MappingReward, $"Mapping reward +{mappingGain} Salvage pending", mappingGain);
            _autosave.MarkDirty();
            return newly;
        }

        public CommandResult InspectObject(string targetId)
        {
            if (!Expedition.IsActive) return CommandResult.Fail(FailureReason.WrongState, "no active expedition");
            bool known = Content.FindSite(Content.Slice.InspectTargets, targetId) != null ||
                         (!string.IsNullOrEmpty(targetId) && Content.Sites.TryGetValue(targetId, out var ws) && ws.Kind == "inspect");
            if (!known)
                return CommandResult.Fail(FailureReason.InvalidTarget, $"'{targetId}' is not an inspect target");
            if (ReportMission(MissionConditionType.InspectObject, targetId) == 0)
                return CommandResult.Fail(FailureReason.PrerequisiteNotMet, "no active objective for this target");
            _autosave.MarkDirty();
            return CommandResult.Ok();
        }

        /// <summary>True when an Active mission still needs <paramref name="type"/>/<paramref name="targetId"/>.</summary>
        public bool IsObjectivePending(MissionConditionType type, string targetId)
        {
            foreach (var code in Missions.CodesInState(MissionState.Active))
            {
                var def = Missions.Definitions[code];
                var counters = Missions.ObjectiveCounters(code);
                for (int i = 0; i < def.Objectives.Count && i < counters.Length; i++)
                    if (def.Objectives[i].Type == type && def.Objectives[i].TargetId.Value == targetId &&
                        counters[i] < def.Objectives[i].Count)
                        return true;
            }
            return false;
        }

        /// <summary>
        /// Capacity preview for a cache (§10.4 "show capacity before pickup"): the authored contents
        /// are trial-placed and rolled back, so the HUD can say "cargo full" before the player commits.
        /// </summary>
        public CommandResult PreviewCacheCollect(string cacheId)
        {
            if (!Content.TryGetContents(cacheId, out var contents))
                return CommandResult.Fail(FailureReason.ContentMissing, cacheId);
            if (Discovery.IsCacheCollected(cacheId)) return CommandResult.Fail(FailureReason.AlreadyCollected, cacheId);
            var checkpoint = Inventory.Checkpoint();
            var result = Inventory.AddAll(Cargo, contents.Stacks);
            Inventory.Rollback(checkpoint);
            return result;
        }

        /// <summary>Index of the next checkpoint an active mission expects on <paramref name="routeId"/>, or -1.</summary>
        public int NextCheckpointIndex(string routeId)
        {
            foreach (var code in Missions.CodesInState(MissionState.Active))
            {
                var def = Missions.Definitions[code];
                var counters = Missions.ObjectiveCounters(code);
                for (int i = 0; i < def.Objectives.Count && i < counters.Length; i++)
                {
                    var o = def.Objectives[i];
                    if (o.Type == MissionConditionType.TraverseCheckpoints && o.TargetId.Value == routeId && counters[i] < o.Count)
                        return counters[i];
                }
            }
            return -1;
        }

        public CommandResult PassCheckpoint(string routeId, int checkpointIndex)
        {
            if (!Expedition.IsActive) return CommandResult.Fail(FailureReason.WrongState, "no active expedition");
            int before = CountReady();
            int advanced = Missions.ReportCheckpoint(routeId, checkpointIndex);
            if (advanced == 0) return CommandResult.Fail(FailureReason.InvalidTarget, "not the next checkpoint");
            Notice(CampaignNoticeKind.ObjectiveUpdated, "Checkpoint reached", checkpointIndex + 1, routeId);
            if (CountReady() > before) AnnounceReadyMissions(null);
            _autosave.MarkDirty();
            return CommandResult.Ok();
        }

        /// <summary>One-time mission pickup (e.g. the Q04 relay fuse or mainland quest items). Only while its mission is active.</summary>
        public CommandResult CollectQuestItem(string siteId)
        {
            if (!Expedition.IsActive) return CommandResult.Fail(FailureReason.WrongState, "no active expedition");
            var site = Content.FindSite(Content.Slice.QuestItemSites, siteId);
            if (site == null && !string.IsNullOrEmpty(siteId) &&
                Content.Sites.TryGetValue(siteId, out var ws) && ws.Kind == "questItem")
                site = ws;
            if (site == null) return CommandResult.Fail(FailureReason.InvalidTarget, $"unknown quest site '{siteId}'");
            if (Missions.StateOf(site.MissionCode) != MissionState.Active)
                return CommandResult.Fail(FailureReason.MissionNotAccepted, $"{site.MissionCode} is not active");
            if (Discovery.IsCacheCollected(siteId)) return CommandResult.Fail(FailureReason.AlreadyCollected, siteId);
            return RunCritical(() =>
            {
                var add = Inventory.Add(Cargo, new ItemStack(new ContentId(site.ItemId), 1));
                if (!add.Success) return add;
                Discovery.TryMarkCacheCollected(siteId);
                Notice(CampaignNoticeKind.QuestItemCollected, $"Collected {site.ItemId.Replace('_', ' ')}", 1, site.ItemId);
                ReportMission(MissionConditionType.CollectQuestItem, site.ItemId);
                return CommandResult.Ok();
            });
        }

        /// <summary>
        /// §8.3: collect a named relic into the protected relic ledger. Relics have no weight and cannot
        /// be sold or lost, and they are NOT ordinary cargo — so nothing is added to <see cref="Cargo"/>
        /// and no slot or mass check applies. Each relic claims its own reward key once (§8.4: the
        /// ledger records separate reward keys); completing a biome's set of five claims that set's key,
        /// which unlocks cosmetic memorabilia and journal content and never traction or fuel.
        /// </summary>
        public CommandResult CollectRelic(string relicId)
        {
            if (!Expedition.IsActive) return CommandResult.Fail(FailureReason.WrongState, "no active expedition");
            if (string.IsNullOrEmpty(relicId) || !Content.Relics.TryGetValue(relicId, out var relic))
                return CommandResult.Fail(FailureReason.ContentMissing, $"unknown relic '{relicId}'");
            if (Discovery.HasRelic(relicId))
                return CommandResult.Fail(FailureReason.AlreadyCollected, relicId);
            return RunCritical(() =>
            {
                Discovery.TryAddRelic(relicId);
                Discovery.RewardLedger.TryClaim(relic.RewardKey);
                Notice(CampaignNoticeKind.RelicCollected, $"Relic recovered: {DisplayNames.Relic(relicId)}", 1, relicId);
                if (IsRelicSetComplete(relic.Biome) &&
                    Discovery.RewardLedger.TryClaim(RelicSetRewardKey(relic.Biome)))
                {
                    Notice(CampaignNoticeKind.RelicSetCompleted,
                        $"{DisplayNames.RelicSet(relic.Biome)} complete — memorabilia and journal unlocked",
                        RelicsInSet(relic.Biome), relic.Biome);
                    OnStoryRelicSetCompleted(relic.Biome);   // Phase E3: the set's journal entry
                }
                return CommandResult.Ok();
            });
        }

        /// <summary>§8.3: five relic sets, one per biome, five named relics each.</summary>
        public const string RelicSetRewardPrefix = "reward.relicset.";

        public static string RelicSetRewardKey(string biome) => RelicSetRewardPrefix + (biome ?? string.Empty);

        /// <summary>How many relics this biome's set has, from content — not a hardcoded five.</summary>
        public int RelicsInSet(string biome) =>
            Content.RelicSets.TryGetValue(biome ?? string.Empty, out var set) ? set.Count : 0;

        public int RelicsFoundInSet(string biome)
        {
            if (!Content.RelicSets.TryGetValue(biome ?? string.Empty, out var set)) return 0;
            int found = 0;
            foreach (var id in set)
                if (Discovery.HasRelic(id)) found++;
            return found;
        }

        public bool IsRelicSetComplete(string biome)
        {
            int total = RelicsInSet(biome);
            return total > 0 && RelicsFoundInSet(biome) >= total;
        }

        /// <summary>Biomes whose relic set is complete, Ordinal-sorted so a capture and a UI agree.</summary>
        public List<string> CompletedRelicSets()
        {
            var done = new List<string>();
            foreach (var biome in Content.RelicSets.Keys)
                if (IsRelicSetComplete(biome)) done.Add(biome);
            done.Sort(StringComparer.Ordinal);
            return done;
        }

        /// <summary>Relay activation (Q04, Q08, Q12, Q16, Q19): consumes the protected fuse and sets the infrastructure flag.</summary>
        public CommandResult ActivateRelay(string relayId)
        {
            if (!Expedition.IsActive) return CommandResult.Fail(FailureReason.WrongState, "no active expedition");
            var site = Content.FindSite(Content.Slice.Relays, relayId);
            if (site == null && !string.IsNullOrEmpty(relayId) &&
                Content.Sites.TryGetValue(relayId, out var rs) && rs.Kind == "relay")
                site = rs;
            if (site == null) return CommandResult.Fail(FailureReason.InvalidTarget, $"unknown relay '{relayId}'");
            if (Garage.HasInfrastructure(relayId)) return CommandResult.Fail(FailureReason.AlreadyApplied, "relay already active");
            if (string.Equals(relayId, "relay.highlands", StringComparison.Ordinal) &&
                !_deliveredSites.Contains("delivery.highlands.sensor_core"))
                return CommandResult.Fail(FailureReason.PrerequisiteNotMet, "sensor_core must be installed before activating relay.highlands");
            if (!string.IsNullOrEmpty(site.ItemId) && !Inventory.ProtectedLedgerContains(site.ItemId))
                return CommandResult.Fail(FailureReason.ItemNotFound, $"{site.ItemId} required");
            return RunCritical(() =>
            {
                if (!string.IsNullOrEmpty(site.ItemId))
                {
                    var remove = Inventory.RemoveProtected(site.ItemId);
                    if (!remove.Success) return remove;
                }
                Garage.UnlockInfrastructure(relayId);
                Notice(CampaignNoticeKind.RelayActivated, "Relay restored — signal online", 0, relayId);
                OnStoryRelayActivated(relayId);   // Phase E3
                ReportMission(MissionConditionType.ActivateRelay, relayId);
                RevealAround(site.Position.X, site.Position.Z, vista: true);
                return CommandResult.Ok();
            });
        }

        /// <summary>Camp establishment (§12.2, QA case 10): kit consumed only with activation, then saved.</summary>
        public CommandResult EstablishCamp(string campId)
        {
            if (!Expedition.IsActive) return CommandResult.Fail(FailureReason.WrongState, "no active expedition");
            if (Content.FindSite(Content.Slice.CampSockets, campId) == null &&
                (string.IsNullOrEmpty(campId) || !Content.Camps.ContainsKey(campId)))
                return CommandResult.Fail(FailureReason.InvalidTarget, $"no camp socket '{campId}' in this area");
            return RunCritical(() =>
            {
                var result = Transactions.Execute(new EstablishCamp(NextTransactionId(), new ContentId(campId), Cargo));
                if (result.Success)
                {
                    ConfigureCampStore(campId);   // the new camp's own store exists immediately (§12.2)
                    ReportMission(MissionConditionType.EstablishCamp, campId);
                }
                return result;
            });
        }

        /// <summary>
        /// Camp deposit (§12.2/§12.4): banks Salvage + escrow and stores materials in THAT camp's own
        /// store (D-039), up to the capacity its content declares. Saved as one critical transaction.
        /// </summary>
        public CommandResult DepositAtCamp(string campId)
        {
            if (!Expedition.IsActive) return CommandResult.Fail(FailureReason.WrongState, "no active expedition");
            if (!Garage.IsCampActivated(campId)) return CommandResult.Fail(FailureReason.WrongState, "establish the camp first");
            // ISS-028 / KI-028: a camp deposit is a physical action, not a radio call.
            // Without this the UI could bank cargo from anywhere on the map; the field
            // prompt already needs proximity, so this is the session-level guarantee.
            if (!IsWithinDepositRange(campId, out float distance, out float allowed))
                return CommandResult.Fail(FailureReason.TooFarAway,
                    CampProximityRules.OutOfRangeDetail(campId, distance, allowed));
            return RunCritical(() =>
            {
                // DEF-017 (part 1): the notice is built from the wallet the transaction actually
                // produced, not from state read before it ran — a rolled-back deposit could
                // otherwise still toast "Deposited N Salvage".
                ConfigureCampStore(campId);
                int bankedBefore = Economy.BankedSalvage;
                var result = Transactions.Execute(
                    new BankCargo(NextTransactionId(), new ContentId(campId), Cargo, CampStorageFor(campId)));
                if (result.Success)
                {
                    int banked = Economy.BankedSalvage - bankedBefore;
                    Notice(CampaignNoticeKind.Banked, $"Deposited: {banked} Salvage banked", banked, campId);
                }
                return result;
            });
        }

        /// <summary>
        /// The camp whose field prompt is currently offering an action (set by
        /// <see cref="SliceFieldController"/>). Proximity was resolved to offer the
        /// prompt, so an execution from that context is in range by construction.
        /// </summary>
        public string ActiveCampContextId { get; set; } = string.Empty;

        /// <summary>
        /// True when the player may act on <paramref name="campId"/>: within the camp's
        /// radius, inside the field-prompt context, or in a menu context with no pose
        /// (garage, tests, resume before spawning). Unknown camp ids pass through so the
        /// transaction reports the real invalid-target reason instead of a distance.
        /// </summary>
        public bool IsWithinDepositRange(string campId, out float distanceMeters, out float radiusMeters)
        {
            distanceMeters = 0f;
            radiusMeters = CampProximityRules.DefaultRadiusMeters;
            if (!TryCampPosition(campId, out float cx, out float cz, out float contentRadius)) return true;
            radiusMeters = CampProximityRules.RadiusFor(contentRadius);
            if (!Expedition.IsActive || !Expedition.Pose.IsSet) return true;
            var p = Expedition.Pose.Position;
            distanceMeters = CampProximityRules.Distance(p.X, p.Z, cx, cz);
            if (CampProximityRules.IsWithin(p.X - cx, p.Z - cz, radiusMeters)) return true;
            return string.Equals(ActiveCampContextId, campId, StringComparison.Ordinal);
        }

        /// <summary>Position + authored radius of a camp, from the slice socket or the mainland catalog.</summary>
        public bool TryCampPosition(string campId, out float x, out float z, out float radiusMeters)
        {
            x = z = 0f;
            radiusMeters = 0f;
            if (string.IsNullOrEmpty(campId)) return false;
            var socket = Content.Slice.FindSite(Content.Slice.CampSockets, campId);
            if (socket != null)
            {
                x = socket.Position.X;
                z = socket.Position.Z;
                radiusMeters = socket.RadiusMeters;
                return true;
            }
            if (Content.Camps.TryGetValue(campId, out var camp))
            {
                x = camp.Position.X;
                z = camp.Position.Z;
                return true;
            }
            return false;
        }

        /// <summary>Manual save (camp/garage "save" function).</summary>
        public SaveResult SaveNow() => PersistNow();
    }
}
