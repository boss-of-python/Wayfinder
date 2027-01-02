using System;
using System.Collections.Generic;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Accessibility settings (§3.5): 100–150% UI scale, high contrast, color-independent hazard
    /// symbols, subtitle size/background, separate audio sliders, hold/toggle options, left-handed
    /// layout, haptics toggle, reduced camera motion, unlimited pause. Tilt is never required.
    /// </summary>
    [Serializable]
    public sealed class AccessibilitySettings
    {
        public float uiScale = 1.0f;                 // 1.0 – 1.5
        public bool highContrast;
        public bool colorIndependentHazardSymbols = true;
        public bool subtitles = true;
        public float subtitleScale = 1.0f;
        public bool subtitleBackground = true;
        public float masterVolume = 1f, musicVolume = 0.8f, sfxVolume = 1f;
        public bool holdToInteract = true;           // false → tap alternative
        public bool leftHandedLayout;
        public bool hapticsEnabled = true;
        public bool reducedCameraMotion;
        public bool reducedFx;

        public void Validate()
        {
            uiScale = MathUtil.Clamp(uiScale, 1.0f, 1.5f);
            subtitleScale = MathUtil.Clamp(subtitleScale, 1.0f, 1.5f);
            masterVolume = MathUtil.Clamp01(masterVolume);
            musicVolume = MathUtil.Clamp01(musicVolume);
            sfxVolume = MathUtil.Clamp01(sfxVolume);
        }
    }

    /// <summary>
    /// HUD view model (§13.2). Warning priority: imminent rollover/deep water → fuel insufficient
    /// → subsystem damage → cargo full → objective update → cosmetic. Minor notifications queue;
    /// never overlapping audio/text. Nonessential info hides after inactivity; controls never hide.
    /// </summary>
    public sealed class HudViewModel
    {
        public float FuelFraction;
        public float FuelLiters;
        public float FuelCapacityLiters;
        public bool ShowConditionWarning;
        public string ConditionWarningKey = "";
        public float SpeedKph;
        public string GearLabel = "D";
        public string ObjectiveLineKey = "";
        public string InteractionPromptKey = "";
        public bool InteractionAvailable;
        public float PayloadFraction;
        public bool PayloadWarning;
        public string FuelRangeHint = "ui.fuel_range.estimate"; // always labelled "estimate" (§5.1)

        readonly Queue<string> _notificationQueue = new Queue<string>();
        public string CurrentNotification { get; private set; } = "";
        float _notificationTimer;

        public void EnqueueNotification(string localizationKey)
        {
            if (string.IsNullOrEmpty(localizationKey)) return;
            _notificationQueue.Enqueue(localizationKey);
        }

        public void Tick(float deltaSeconds)
        {
            _notificationTimer -= deltaSeconds;
            if (_notificationTimer <= 0f)
            {
                CurrentNotification = _notificationQueue.Count > 0 ? _notificationQueue.Dequeue() : "";
                _notificationTimer = string.IsNullOrEmpty(CurrentNotification) ? 0f : 3.5f;
            }
        }

        /// <summary>Warning priority ordering (§13.2). Lower value = higher priority.</summary>
                public static int WarningPriority(WarningRaised.WarningKind kind) => kind switch
        {
            WarningRaised.WarningKind.RolloverRisk => 0,
            WarningRaised.WarningKind.DeepWaterAhead => 1,
            WarningRaised.WarningKind.IntakeLimitNear => 2,
            WarningRaised.WarningKind.EngineStalled => 3,
            WarningRaised.WarningKind.FuelReturnRangeInsufficient => 4,
            WarningRaised.WarningKind.FuelFifteenPercent => 5,
            WarningRaised.WarningKind.FuelThirtyPercent => 6,
            WarningRaised.WarningKind.SubsystemDamaged => 7,
            WarningRaised.WarningKind.CargoFull => 8,
            WarningRaised.WarningKind.CargoNearFull => 9,
            WarningRaised.WarningKind.ObjectiveUpdated => 10,
            _ => 11
        };
    }

    /// <summary>
    /// Screen hierarchy (§13.1): Title → Save Slots → Garage/Continue Expedition.
    /// Garage tabs: Overview | Vehicle | Research | Cargo/Craft | Map/Contracts | Journal | Cosmetics.
    /// All modal actions support cancel/back (Android back, controller back, visible touch).
    /// </summary>
    public sealed class ScreenFlowController
    {
        public enum Screen
        {
            Title, SaveSlots, GarageOverview, GarageVehicle, GarageResearch, GarageCargoCraft,
            GarageMapContracts, GarageJournal, GarageCosmetics,
            DrivingHud, MapOverlay, JournalOverlay, PauseMenu, RecoveryMenu, CampMenu,
            ExpeditionSummary, Settings, Credits, TapToResume,
            /// <summary>
            /// Photo mode (BUG 2). Its own screen, deliberately: the capture view pauses the simulation through the
            /// flow, but it is not the pause menu and must never open the pause sheet. Before this value existed,
            /// <c>PhotoModeController</c> pushed <see cref="PauseMenu"/> to get a pause token, which is exactly why
            /// tapping "Photo" in the tools drawer opened the pause menu instead of the camera.
            /// </summary>
            PhotoMode
        }

        readonly Stack<Screen> _stack = new Stack<Screen>();
        readonly Stack<IDisposable> _pauseTokensHeld = new Stack<IDisposable>();
        readonly PauseTokenRegistry _pauseTokens;
        int _heldPauseCount;

        public ScreenFlowController(PauseTokenRegistry pauseTokens) =>
            _pauseTokens = pauseTokens ?? throw new ArgumentNullException(nameof(pauseTokens));

        public Screen Current => _stack.Count > 0 ? _stack.Peek() : Screen.Title;

        /// <summary>Simulation pauses the flow itself holds (ISS-027 / KI-031).</summary>
        public int HeldPauseCount => _heldPauseCount;

        /// <summary>
        /// True while any screen pushed with <c>pauseSimulation</c> is still open. The
        /// driver reads this instead of setting <c>Time.timeScale</c> from a dozen call
        /// sites, so a screen that forgets to unpause can no longer freeze the game
        /// (the DEF-029 failure mode).
        /// </summary>
        public bool IsSimulationPaused => _heldPauseCount > 0;

        /// <summary>The §9 application state this screen represents.</summary>
        public AppState AppStateForCurrentScreen => AppStateOf(Current);

        public static AppState AppStateOf(Screen screen)
        {
            switch (screen)
            {
                case Screen.Title:
                case Screen.SaveSlots:
                    return AppState.Title;
                case Screen.GarageOverview:
                case Screen.GarageVehicle:
                case Screen.GarageResearch:
                case Screen.GarageCargoCraft:
                case Screen.GarageMapContracts:
                case Screen.GarageJournal:
                case Screen.GarageCosmetics:
                    return AppState.Garage;
                case Screen.DrivingHud:
                    return AppState.Driving;
                case Screen.MapOverlay:
                    return AppState.MapPaused;
                case Screen.JournalOverlay:
                case Screen.Settings:
                case Screen.PauseMenu:
                    return AppState.MapPaused;
                case Screen.CampMenu:
                    return AppState.Camp;
                case Screen.RecoveryMenu:
                    return AppState.Recovery;
                case Screen.ExpeditionSummary:
                    return AppState.ExpeditionSummary;
                case Screen.Credits:
                    return AppState.Credits;
                case Screen.PhotoMode:
                    // Paused, but not a menu: the same "simulation is frozen" state as the map, without any
                    // chrome. A screen that photos the scene cannot be a dialog over it.
                    return AppState.PhotoMode;
                case Screen.TapToResume:
                    return AppState.Suspended;
                default:
                    return AppState.Driving;
            }
        }

        /// <summary>Opening a modal overlay acquires a pause token; closing releases only its own (§2.5, DEF-029).</summary>
        public void PushModal(Screen screen, bool pauseSimulation)
        {
            _stack.Push(screen);
            if (pauseSimulation)
            {
                _pauseTokensHeld.Push(_pauseTokens.Acquire());
                _heldPauseCount++;
            }
            else _pauseTokensHeld.Push(null);
        }

        /// <summary>Android system back / controller back / visible cancel all route here.</summary>
        public bool TryCancel()
        {
            if (_stack.Count <= 1) return false; // root: no-op (title); system back must not exit app mid-game silently
            _stack.Pop();
            if (_pauseTokensHeld.Count > 0)
            {
                var token = _pauseTokensHeld.Pop();
                if (token != null)
                {
                    token.Dispose();
                    _heldPauseCount = System.Math.Max(0, _heldPauseCount - 1);
                }
            }
            return true;
        }

        public void Replace(Screen screen)
        {
            _stack.Clear();
            while (_pauseTokensHeld.Count > 0)
            {
                var token = _pauseTokensHeld.Pop();
                if (token == null) continue;
                token.Dispose();
                _heldPauseCount = System.Math.Max(0, _heldPauseCount - 1);
            }
            _stack.Push(screen);
            _pauseTokensHeld.Push(null);
        }
    }

    /// <summary>
    /// Credits + finale presentation flow (§2.3, FINISH-01). Story completion → atlas review →
    /// credits → free exploration with all remaining objectives available. "Game over" is not a state.
    /// </summary>
    public sealed class CreditsController
    {
        public bool CreditsShown;
        public event Action OnAtlasReviewRequested;
        public event Action OnCreditsFinished;

        public void BeginFinaleSequence()
        {
            OnAtlasReviewRequested?.Invoke();
            CreditsShown = true;
        }

        public void FinishCredits() => OnCreditsFinished?.Invoke();
    }

    /// <summary>Garage research screen model (§13.3): exact change per tier, one confirm, no drag purchase.</summary>
    public sealed class ResearchScreenModel
    {
        public struct Row
        {
            public int Tier;
            public string NameKey;
            public int CostSalvage;
            public string RequiredMission;
            public string ResultDescriptionKey;
            public bool Researched;
            public bool Affordable;
            public bool Locked;
        }

        public readonly List<Row> Rows = new List<Row>(20);

        public void Rebuild(Progression.ResearchService research, Progression.EconomyService economy,
            Func<string, bool> missionCompleted)
        {
            Rows.Clear();
            foreach (var tier in research.Tiers)
            {
                Rows.Add(new Row
                {
                    Tier = tier.Tier,
                    NameKey = tier.NameKey,
                    CostSalvage = tier.CostSalvage,
                    RequiredMission = tier.RequiredMissionCode,
                    ResultDescriptionKey = tier.ResultDescriptionKey,
                    Researched = research.IsResearched(tier.Id.Value),
                    Affordable = economy.BankedSalvage >= tier.CostSalvage,
                    Locked = !string.IsNullOrEmpty(tier.RequiredMissionCode) &&
                             !(missionCompleted?.Invoke(tier.RequiredMissionCode) ?? false)
                });
            }
        }
    }
}
