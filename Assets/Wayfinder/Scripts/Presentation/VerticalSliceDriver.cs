using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Wayfinder.Campaign;
using Wayfinder.Core;
using Wayfinder.Platform;
using Wayfinder.World;
using Wayfinder.Progression;
using Wayfinder.Simulation;
// UnityEngine also defines a Pose struct; the alias makes every use below resolve to the campaign type.
using Pose = Wayfinder.Campaign.Pose;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Vertical-slice scene binding (§21.3): renders the campaign HUD/garage/summary and forwards
    /// vehicle telemetry + touch/keyboard input to the engine-free <see cref="SliceFieldController"/>.
    /// It contains no gameplay rules of its own — pickups, discovery, checkpoints, arrival,
    /// banking, rescue and saving are decided in Wayfinder.Campaign (headless-tested).
    /// Status: implemented; compiled headlessly, type-checked against the Unity API and built into the APK by
    /// CI. Nothing here has been exercised on a device yet — see Docs/DEVICE_CHECKLIST.md.
    /// </summary>
    public sealed class VerticalSliceDriver : MonoBehaviour
    {
        public VehicleController vehicle;
        public InputRouter input;
        public ChaseCameraBehaviour chaseCamera;
        public int researchRowsShown = 6;

        CampaignHost _host;
        CampaignSession _session;
        SliceFieldController _field;
        LifecycleHandler _lifecycle;
        VisualFidelityDriver _visualFidelity;
        readonly HudModel _hud = new HudModel();
        readonly Queue<string> _toasts = new Queue<string>();

        RectTransform _root, _drivePanel, _overlay;
        Text _objective, _status, _prompt, _toast;
        Button _pauseButton, _interactButton, _rescueButton, _cameraButton, _hornButton;
        bool _paused, _left, _right, _gas, _brake, _interactTouch, _rescueArmed;
        string _armedResearchId = string.Empty;
        string _armedLogisticsHub = string.Empty;
        float _nextHud, _toastTimer;
        MapPresenter _mapPresenter;
        MinimapView _minimap;
        Button _suppliesButton;
        readonly SuppliesModel _supplies = new SuppliesModel();
        string _armedSupply = string.Empty, _supplyMessage = string.Empty, _armedSellKey = string.Empty;
        MapOverlayView _mapView;
        bool _mapPausedField;
        readonly ScreenFlowController _flow = new ScreenFlowController(new PauseTokenRegistry());
        VehicleAudioView _vehicleAudio;
        AmbientAudioView _ambientAudio;
        string _lastAudioNote = string.Empty;
        int _mapClosedFrame = -1;

        // Phase E3: the radio banner ("The Meridian Silence") and the journal overlay.
        Button _journalButton;
        RectTransform _radioPanel;
        Text _radioTitle, _radioText;
        float _radioTimer;
        int _radioShown;
        Button _trialButton;
        // BUG 5: a run is a TrialRun, not a bare id + timestamp — it knows how far it has driven and
        // whether it may be finished at all.
        readonly TrialRun _trialRun = new TrialRun();
        Vector3 _lastTrialPosition;
        bool _hasTrialPosition;
        WorldBiome _trialBiome;

        // Phase E4 (KI-069 / subtitles): the field-event prompt and the caption queue.
        Button _eventButton;
        Text _eventLabel;
        string _eventLabelText = string.Empty;

        // ---- Phase F1: drivetrain pills, haptics, winch cable --------------------------------
        Button _awdButton, _lowButton, _diffButton;
        Text _awdLabel, _lowLabel, _diffLabel;
        string _awdText = string.Empty, _lowText = string.Empty, _diffText = string.Empty;
        WinchCableView _winchCable;
        float _winchCueAt = -999f;
        float _hazardCueAt = -999f;
        float _impactCueAt = -999f;
        float _landmarkCueAt = -999f;
        float _relayCueAt = -999f;
        float _lastVerticalSpeed;
        ChaseCameraBehaviour _chaseCamera;
        Rigidbody _vehicleBody;

        // ---- Phase F2: compass ribbon, steering modes, cruise, edge warnings, onboarding ---------
        CompassRibbonView _compass;
        DiegeticWarningView _edges;
        VirtualWheelSteerPad _wheelPad;
        RectTransform _wheelPadRect;
        Button _cruiseButton;
        Button _steerLeft, _steerRight, _brakeButton, _gasButton;
        /// <summary>The top-right MAP toggle (BUG 4): one tap opens the map overlay without hunting the drawer.</summary>
        Button _mapButton;
        Button _winchButton, _reelButton;
        /// <summary>The left edge column: event, winch, reel, AWD, LOW, DIFF, rescue and trial, top to bottom.</summary>
        readonly List<RectTransform> _leftStrip = new List<RectTransform>(8);
        /// <summary>The one line of context text the driver shows when no toast or prompt is up.</summary>
        string _statusNote = string.Empty;

        // ---- Phase H4: the touch drive pad
        /// <summary>PlayerPrefs key for the touch controls override (-1 = follow the platform default).</summary>
        public const string TouchDrivePrefKey = "wayfinder.touchDrive";
        RectTransform _touchPads;
        Button _touchToggle;
        Text _keyHints;
        RectTransform _keyHintsSlab;
        bool _hintsVisible;
        Text _cruiseLabel;
        string _cruiseText = string.Empty;
        bool _cruise;
        readonly OnboardingPromptRules _onboarding = new OnboardingPromptRules();
        readonly List<CompassCandidate> _compassCandidates = new List<CompassCandidate>(32);
        float _onboardingMetres;
        float _nextCompassRefresh;
        float _nextOnboardingCheck;
        bool _onboardingOpenedMap;
        // Phase F3: the guided first run. One latch, because "attached the winch once" is a fact, not a state.
        float _nextTutorialCheck;
        bool _tutorialWinched;

        // ---- KI-037: chunk streaming badge + the safe-area HUD layout ------------------------------
        WorldStreamer _streamer;
        readonly List<RectTransform> _leftStack = new List<RectTransform>(6);
        readonly List<RectTransform> _rightStack = new List<RectTransform>(6);
        static readonly Comparison<RectTransform> TopToBottom =
            (a, b) => (b != null ? b.anchorMin.y : 0f).CompareTo(a != null ? a.anchorMin.y : 0f);
        HudLayoutFrame _hudFrame;
        int _statusLines = HudLayoutRules.MinimumStatusLines;
        int _laidOutWidth = -1, _laidOutHeight = -1, _laidOutLines = -1;

        // ---- Phase F4: at-risk haul, Atlas progress, medals, photo mode, hardcore --------------------
        PhotoModeController _photo;
        Text _riskLabel;
        string _riskText = string.Empty;
        float _baseAmbientIntensity = -1f;
        bool _hardcoreAmbientApplied;

        // ---- Phase F3: tyre tracks, the mud coating, and the parts bolted to the rig --------------------
        TireTrackView _tracks;
        VehicleWeatheringView _weathering;
        RigAttachmentView _rigParts;
        readonly List<string> _moduleScratch = new List<string>(8);
        int _relicSetCount;
        static readonly ModuleSlot[] RigModuleSlots =
        {
            ModuleSlot.Suspension, ModuleSlot.Engine, ModuleSlot.Tank, ModuleSlot.Intake,
            ModuleSlot.Differential, ModuleSlot.CargoRack, ModuleSlot.Sensor, ModuleSlot.Winch,
            ModuleSlot.Utility, ModuleSlot.Tires
        };
        readonly Queue<string> _captions = new Queue<string>();
        ScreenReaderAnnouncer _screenReader;
        string _lastCaptionedEventId = string.Empty;

        void Start()
        {
            _root = PrototypeUi.CreateRoot("Slice UI");
            _host = CampaignHost.Instance;
            _session = _host.Session;
            _visualFidelity = FindFirstObjectByType<VisualFidelityDriver>();
            if (vehicle == null || input == null || _session == null)
            {
                PrototypeUi.Label(_root, _session == null
                        ? "No campaign loaded — start or continue a save slot from the title screen."
                        : "Scene references missing — rebuild scenes with Tools → Wayfinder → Build Scenes.",
                    new Vector2(.1f, .45f), new Vector2(.9f, .65f));
                PrototypeUi.Button(_root, Loc.Get("hud.title", "Title"), new Vector2(.4f, .3f), new Vector2(.6f, .4f)).onClick.AddListener(GoToTitle);
                if (vehicle != null) vehicle.ZeroInputsAndHold();
                enabled = false;
                return;
            }
            _lifecycle = gameObject.AddComponent<LifecycleHandler>();
            _lifecycle.OnSuspendRequested += OnSuspend;
            // Phase G3 (KI-064): the voice of the run. It polls at 0.25 s, announces transitions only, and stays
            // completely silent when no platform screen reader is on.
            _screenReader = gameObject.AddComponent<ScreenReaderAnnouncer>();
            _screenReader.Track(_session);
            _field = new SliceFieldController(_session) { LineOfSight = HasLineOfSight };

            // ISS-026: the map asks the session for routes, so give it the same authored
            // network the world streams. Reflection-free and optional: the slice scene has
            // no streamer, so the map keeps its honest dashed estimate there (KI-030).
            var streamer = FindFirstObjectByType<WorldStreamer>();
            _streamer = streamer;   // KI-037: the HUD asks it whether the ground under the wheels exists yet
            if (streamer != null && streamer.Routes != null) _session.Routes = streamer.Routes;
            if (streamer != null)
            {
                // Phase E2: repaired bridges, lit relay beacons and cleared rockfalls follow campaign
                // progress. The streamer polls this once a frame, compares structs, and only rebuilds
                // the world's visuals on an actual transition.
                var session = _session;
                streamer.RebuildStateProvider = () => WorldRebuildRules.Capture(
                    session.Garage.InfrastructureFlags, session.Missions.CompletedCodeSet);

                // PR #57 hotfix BUG 4: the state above sorts and copies, so poll a change token first —
                // an unchanged world then costs one allocation-free int per frame instead of two arrays.
                streamer.RebuildTokenProvider = () => WorldRebuildRules.ChangeToken(
                    session.Garage.InfrastructureFlags, session.Missions.CompletedCodeSet);

                // BUG 3: a scene built before garage anchors were serializable loads with none. Refill from
                // the save's garages so the 40 m set-piece keep-out is never silently disabled.
                if (streamer.GarageAnchors == null) streamer.GarageAnchors = new List<Vector2>();
                if (streamer.GarageAnchors.Count == 0 && session.Content != null)
                    foreach (var garage in session.Content.Garages.Values)
                        streamer.GarageAnchors.Add(new Vector2(garage.Position.X, garage.Position.Z));

                // BUG 1.3: draw the save's repaired bridge and lit relays before the first frame.
                streamer.ApplyRebuildStateNow();

                // Phase E4 (KI-069): the streamer builds one prop per placed, unresolved field event and
                // drops it again once the event is resolved (the provider only returns unresolved ones).
                streamer.FieldEventsProvider = () => session.PlacedWorldEvents();

                // Phase E4 (A3): road-vs-offroad grip, only when the world actually has an authored route
                // graph. Without a streamer the rig keeps its labelled surfaces unchanged.
                if (streamer.Routes != null && streamer.Routes.Polylines.Count > 0)
                    vehicle.SurfaceOverride = streamer.SurfaceAt;
            }
            // Phase F1: the visible winch line. SceneBuilder adds this to the player vehicle, but a
            // scene built before this change loads without one, so make sure it exists exactly once.
            _winchCable = vehicle.GetComponent<WinchCableView>();
            if (_winchCable == null) _winchCable = vehicle.gameObject.AddComponent<WinchCableView>();
            _winchCable.vehicle = vehicle;
            _chaseCamera = FindFirstObjectByType<ChaseCameraBehaviour>();

            // Phase F3: the living-world views. Each stays inert until the fidelity ladder allows it, and none
            // of them touches physics or a shared material.
            _tracks = vehicle.GetComponent<TireTrackView>();
            if (_tracks == null) _tracks = vehicle.gameObject.AddComponent<TireTrackView>();
            _tracks.driver = _visualFidelity;
            _tracks.controller = vehicle;

            _weathering = vehicle.GetComponent<VehicleWeatheringView>();
            if (_weathering == null) _weathering = vehicle.gameObject.AddComponent<VehicleWeatheringView>();
            _weathering.controller = vehicle;
            _weathering.InGarageProvider = () => _session != null && _session.InGarage;

            _rigParts = vehicle.GetComponent<RigAttachmentView>();
            if (_rigParts == null) _rigParts = vehicle.gameObject.AddComponent<RigAttachmentView>();
            _rigParts.StateProvider = BuildRigAttachmentState;
            _vehicleBody = vehicle.GetComponent<Rigidbody>();

            // Phase F4: photo mode owns its own pause token through the screen flow, so it can never
            // double-pause the simulation or leave the world darker than it found it.
            _photo = gameObject.AddComponent<PhotoModeController>();
            _photo.Configure(this, _chaseCamera, _flow);

            // BUG 3: the magenta audit, once, before the first frame is presented. Every renderer the device cannot
            // draw (a stripped shader) or must not draw (a Wayfinder lit shader on Android) is moved onto URP Lit.
            ShaderGuard.RepairScene();

            BuildDriveUi();
            BuildAudio();
            ConfigureLivingWorldViews();

            // Phase F2: the compass ribbon sits just above the road view, the edge warnings live on top of
            // everything (but never take a touch), and the onboarding rules start from whatever this save
            // has already been told.
            _compass = CompassRibbonView.Create(_drivePanel, new Vector2(.46f, .78f), new Vector2(.80f, .86f));
            _edges = DiegeticWarningView.Create(_root);
            if (_session.OnboardingHintIds.Count > 0) _onboarding.Restore(_session.OnboardingHintIds);
            _mapPresenter = new MapPresenter(_session);
            _minimap = MinimapView.Create(_drivePanel, _mapPresenter, new Vector2(.80f, .44f), new Vector2(.98f, .77f));
            // BUG 5: no permanent map in the corner. The MAP button in the top row asks for it, and tapping the
            // minimap opens the full map (the only place a route is planned).
            _minimap.gameObject.SetActive(MinimapRules.VisibleByDefault);
            _minimap.Clicked += OpenMap;
            PlaceVehicle(_session.ResumePose);
            ApplySessionToVehicle();
            ApplyDrivetrainSettings();
            if (_session.Expedition.IsActive) ShowDrive();
            else ShowGarage();
        }

        // ------------------------------------------------------------------ camera suite (Phase H2)

        /// <summary>
        /// Cycles the curated cameras and relabels the HUD button. The mode itself lives in
        /// <see cref="ChaseCameraBehaviour"/>; the rules (labels, FOV curve, spring arm) are engine-free.
        /// </summary>
        void CycleCameraMode()
        {
            var behaviour = _chaseCamera != null ? _chaseCamera : FindFirstObjectByType<ChaseCameraBehaviour>();
            if (behaviour == null) return;
            var mode = behaviour.CycleMode();
            if (_cameraButton != null)
                _cameraButton.GetComponentInChildren<Text>().text = CameraLabel(mode);
        }

        /// <summary>
        /// The camera toggle's label. The keys are written as literals on purpose: the content validator
        /// proves a localized key is used by scanning for literal <c>Loc.Get("key")</c> calls, so routing
        /// through <see cref="CameraModeRules.ChaseLabelKey"/> and friends made three shipped strings look
        /// unused. <c>CameraLabelMatchesTheRuleConstants</c> pins the literals to those constants so the two
        /// cannot drift.
        /// </summary>
        static string CameraLabel(CameraMode mode)
        {
            switch (mode)
            {
                case CameraMode.CloseCinematic: return Loc.Get("hud.camera.cinematic", "Camera: cinematic");
                case CameraMode.HoodBonnet: return Loc.Get("hud.camera.hood", "Camera: hood");
                default: return Loc.Get("hud.camera.chase", "Camera: chase");
            }
        }

        // ------------------------------------------------------------------ frame loop

        void Update()
        {
            bool pausePressed = (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) ||
                                (Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame);
            // The open map reads its own close keys (inputs are suppressed); ignore keys in the frame it closed.
            bool mapKey = input.MapPressed ||
                          (Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame) ||
                          (Gamepad.current != null && Gamepad.current.selectButton.wasPressedThisFrame);
            bool mapJustClosed = Time.frameCount == _mapClosedFrame;
            if (pausePressed && _session.Expedition.IsActive && _mapView == null && !mapJustClosed) SetPaused(!_paused);
            // Phase H2: C cycles Chase → Cinematic → Hood. Ignored while an overlay owns the input.
            bool cameraPressed = Keyboard.current != null && Keyboard.current.cKey.wasPressedThisFrame;
            // Phase H3: the horn. Ignored while an overlay or the map owns the input.
            bool hornPressed = Keyboard.current != null && Keyboard.current.hKey.wasPressedThisFrame;
            if (hornPressed && _paused == false && _overlay == null && _mapView == null) SoundHorn();
            if (cameraPressed && _paused == false && _overlay == null && _mapView == null) CycleCameraMode();
            if (mapKey && _mapView == null && !mapJustClosed && !_paused) OpenMap();

            if (_session.Expedition.IsActive && !_paused && _overlay == null && _mapView == null)
                HandleFrame(_field.Update(BuildFieldInput(Time.deltaTime)));
            _mapPresenter?.Tick(Time.unscaledDeltaTime); // 2 Hz reveals land here; budgeted redraw + upload

            if (_session.PendingNoticeCount > 0)
            {
                foreach (var notice in _session.DrainNotices())
                {
                    _toasts.Enqueue(notice.Text);
                    HapticForNotice(notice.Kind);
                    // KI-065 closure: the real contract jingle plays on every turn-in, from the notice stream the
                    // HUD already drains — no second poll, and no way for the sound and the toast to disagree.
                    if (notice.Kind == CampaignNoticeKind.ContractCompleted) _vehicleAudio?.PlayContractComplete();
                }
            }
            _toastTimer -= Time.unscaledDeltaTime;
            if (_toastTimer <= 0f && _toast != null)
            {
                _toast.text = _toasts.Count > 0 ? _toasts.Dequeue() : string.Empty;
                // BUG 5: one notice at a time, five seconds, tap to dismiss (DynamicHudRules.ToastSeconds).
                _toastTimer = _toast.text.Length > 0 ? DynamicHudRules.ToastSeconds : 0f;
            }
            TickTrialRun();
            TickCaptions();
            TickHaptics();
            TickWildlifeSighting(Time.unscaledDeltaTime);
            TickDynamicHud(Time.unscaledDeltaTime);
            TickCompass();
            TickEdgeWarnings();
            if (_session.Expedition.IsActive) TickOnboarding(Time.deltaTime);
            TickTutorial();
            TickRadioBanner(Time.unscaledDeltaTime);
            if (Time.unscaledTime >= _nextHud && _objective != null)
            {
                _nextHud = Time.unscaledTime + .1f;
                HudModel.Build(_session, _hud);
                _objective.text = _hud.ObjectiveLine;
                // KI-037 Part A: while the chunk under the wheels is still queued for its mesh, say so. A frozen
                // frame with no explanation reads as a bug; one line of text reads as streaming.
                string streamingLine = _streamer != null && _streamer.CurrentChunkPending
                    ? Loc.Get("hud.streaming.loading", "Building terrain…")
                    : string.Empty;
                // BUG 4: the saved state, the cargo line and the salvage line used to be a five-line wall over the
                // left of the screen. They live in the journal and the telemetry strip now; the one line that still
                // earns a place on screen is the running note — the tutorial's next step, or "building terrain".
                _statusNote = _hud.TutorialLine.Length > 0
                    ? streamingLine.Length > 0 ? _hud.TutorialLine + " · " + streamingLine : _hud.TutorialLine
                    : streamingLine;
                _status.text = _statusNote;
                _statusLines = HudLayoutRules.StatusLinesFor(_hud.TutorialLine.Length > 0, streamingLine.Length > 0);
                // The status block grew or shrank: re-place the HUD before it can overlap a control stack.
                ApplyHudLayout();
                RefreshTrialButton();
                RefreshEventButton();
                RefreshDrivetrainButtons();
                RefreshWinchControls();
                RefreshRiskLine();
                RefreshDynamicHud();
                ApplyHardcoreNightAmbient();
            }

            TickPhotoMode();
        }

        void LateUpdate()
        {
            if (_session == null || vehicle == null || input == null) return;
            if (_paused || _overlay != null || _mapView != null || !_session.Expedition.IsActive)
            {
                vehicle.ZeroInputsAndHold();
                return;
            }
            var command = input.Current;
            // Phase F2: the steering mode decides where the wheel angle comes from, and cruise may hold a
            // throttle the pedals are not asking for. Both are resolved here, once, before the rig sees them.
            TickCruise(command, vehicle.WaterDepthMeters > 0.05f && vehicle.SpeedMetersPerSecond < 0.4f);
            float steer = CurrentSteeringMode == SteeringMode.Wheel && _wheelPad != null
                ? _wheelPad.Steering
                : command.Steer;
            float throttle = command.Throttle;
            if (_cruise && command.Brake <= 0.05f)
                throttle = Mathf.Max(throttle, SteeringInputRules.CruiseThrottleFor(true));
            vehicle.SetDriveCommand(steer, throttle, command.Brake, command.Handbrake, command.Crawl);
            if (chaseCamera != null)
            {
                var delta = input.CameraLookDelta;
                if (delta.sqrMagnitude > .0001f) chaseCamera.SetOrbitInput(delta.x, -delta.y);
            }
        }

        FieldInput BuildFieldInput(float dt)
        {
            var t = vehicle.transform;
            var damage = vehicle.Damage;
            return new FieldInput
            {
                Pose = new Pose(t.position.x, t.position.y, t.position.z, t.eulerAngles.y),
                SpeedKph = vehicle.SpeedKph,
                DeltaSeconds = dt,
                FuelLiters = vehicle.FuelLiters,
                EngineCondition = damage.EngineCondition,
                SuspensionCondition = damage.SuspensionCondition,
                TiresCondition = damage.TiresCondition,
                BodyCondition = damage.BodyCondition,
                // Real measurements. Until 2026-10-19 Grounded was `State != Airborne` while the
                // controller never assigned Airborne (always true), RollDegrees was a ZXY euler
                // component (≈ true roll only near yaw 0/180°), and mud depth/clearance/tap were
                // constants, so deep-mud hazards, the safe-pose gate and the §3.5 tap alternative
                // were all inert (DEF-015).
                Grounded = vehicle.AnyWheelGrounded,
                RollDegrees = vehicle.CurrentBodyRollDegrees(),
                InWater = vehicle.WaterDepthMeters > .05f,
                InDeepMud = vehicle.MudDepthMeters > 0f,
                ClearanceMeters = vehicle.GroundClearanceMeters,
                InteractPressed = _interactTouch || input.InteractHeld,
                TapToInteract = input != null && input.InteractTapped
            };
        }

        void HandleFrame(FieldFrame frame)
        {
            if (frame.Prompt.Visible)
                _prompt.text = frame.Prompt.Available
                    ? frame.Prompt.Label + (frame.HoldProgress01 > 0f ? $"  {frame.HoldProgress01 * 100f:0}%" : string.Empty)
                    : frame.Prompt.BlockedReason;
            else if (frame.ObservingLandmarkId.Length > 0)
                _prompt.text = $"Observing {_session.Content.LandmarkName(frame.ObservingLandmarkId)}… " +
                               $"{Mathf.Min(frame.ObservationSeconds, 2f):0.0}/2.0 s (stay below 15 km/h)";
            else _prompt.text = string.Empty;
            _interactButton.interactable = frame.Prompt.Available;

            if (frame.InteractionCommitted && !frame.InteractionResult.Success)
                _toasts.Enqueue(frame.InteractionResult.Detail);
            if (frame.InteractionCommitted)
            {
                vehicle.SetCargoMass(_session.Inventory.TotalMassKg(CampaignSession.Cargo));
                SyncVehicleModel();
            }
            if (frame.ArrivalTriggered && frame.Extraction != null) ShowSummary(frame.Extraction);
        }

        bool HasLineOfSight(WorldPoint from, WorldPoint to)
        {
            var a = new Vector3(from.X, from.Y + 1.5f, from.Z);
            var b = new Vector3(to.X, to.Y + 2f, to.Z);
            if (!Physics.Linecast(a, b, out var hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return true;
            return hit.collider != null && hit.collider.name.StartsWith("Landmark ", StringComparison.Ordinal);
        }

        // ------------------------------------------------------------------ vehicle sync

        void PlaceVehicle(Pose pose)
        {
            var position = new Vector3(pose.Position.X, Mathf.Max(.6f, pose.Position.Y + .3f), pose.Position.Z);
            var rotation = Quaternion.Euler(0f, pose.YawDegrees, 0f);
            vehicle.transform.SetPositionAndRotation(position, rotation);
            var body = vehicle.GetComponent<Rigidbody>();
            if (body != null)
            {
                body.position = position;
                body.rotation = rotation;
                body.linearVelocity = Vector3.zero;   // restored with zero velocity (§17.4)
                body.angularVelocity = Vector3.zero;
            }
            vehicle.ZeroInputsAndHold();
        }

        /// <summary>Session → vehicle after load/extraction/chassis swap: active vehicle spec, resolver,
        /// tire set, resolved rig geometry (ApplyEffectiveStats, KI-025/D-044), fuel, condition and cargo mass.</summary>
        void ApplySessionToVehicle()
        {
            vehicle.SwitchVehicleSpec(_session.Vehicle);
            _session.ConfigureResolver(vehicle.StatsResolver);
            vehicle.tireSet = _session.SelectedTireSet;
            vehicle.SetFuel(_session.FuelLiters);
            vehicle.Damage.EngineCondition = _session.Damage.EngineCondition;
            vehicle.Damage.SuspensionCondition = _session.Damage.SuspensionCondition;
            vehicle.Damage.TiresCondition = _session.Damage.TiresCondition;
            vehicle.Damage.BodyCondition = _session.Damage.BodyCondition;
            vehicle.SetCargoMass(_session.Inventory.TotalMassKg(CampaignSession.Cargo));
            vehicle.ApplyEffectiveStats(_session.ResolveStats());
            _relicSetCount = _session.CompletedRelicSets().Count;
            SyncResearchedTires();
            vehicle.FuelBurnMultiplier = HardcoreModeRules.FuelMultiplierFor(_session.HardcoreMode);
            if (_session.Damage.EngineCondition > 0) vehicle.RestartAfterWaterRecovery();
            SyncVehicleModel();
            ApplySettingsToUi();
        }

        /// <summary>
        /// Hotfix, Bug 5: the physics tick used to resolve tire sets with mud/rock/winter hardcoded to false, so
        /// researched tires never reached the grip model. This is the only place that translation happens.
        /// </summary>
        void SyncResearchedTires()
        {
            bool mud = false, rock = false, snow = false;
            var unlocked = _session.Research.UnlockedTireSets();
            for (int i = 0; i < unlocked.Count; i++)
            {
                switch (unlocked[i])
                {
                    case TireSet.Mud: mud = true; break;
                    case TireSet.Rock: rock = true; break;
                    case TireSet.Snow: snow = true; break;
                }
            }
            vehicle.SetUnlockedTireSets(mud, rock, snow);
        }

        /// <summary>
        /// What should be bolted to the rig right now (§F3). The view is change-gated, so this runs every frame
        /// without cost: it reads cached scalars and the research slots, and allocates nothing.
        /// </summary>
        RigAttachmentState BuildRigAttachmentState()
        {
            if (_session == null || vehicle == null) return default;
            _moduleScratch.Clear();
            for (int i = 0; i < RigModuleSlots.Length; i++)
            {
                string id = _session.Research.ModuleInSlot(RigModuleSlots[i]);
                if (!string.IsNullOrEmpty(id)) _moduleScratch.Add(id);
            }
            return VisibleRigAttachmentRules.From(_moduleScratch, vehicle.CargoMassKg,
                vehicle.ResolvedStats().PayloadKg, _relicSetCount);
        }

        void SyncVehicleModel()
        {
            if (vehicle == null || _session == null) return;
            bool carryingCargo = _session.Inventory.TotalMassKg(CampaignSession.Cargo) > 0f;
            StreamingMeshRuntime.ApplyVehicleVisuals(
                vehicle,
                _session.ActiveVehicleId,
                carryingCargo,
                catalog: _session.Content?.StreamingAssets);
        }

        void ApplySettingsToUi()
        {
            if (_root == null || _session?.Settings == null) return;
            ApplyVisualSettings();
            // Phase I4: the pace the player picked is the pace the climate runs at — and it lives in the save,
            // so a v2 file that predates the field loads as Dynamic (SaveService.NormalizeSettings).
            if (_visualFidelity != null)
                _visualFidelity.SetClimatePace(DynamicClimateRules.Parse(_session.Settings.climatePace));
            var scaler = _root.GetComponentInParent<CanvasScaler>();
            if (scaler != null) scaler.scaleFactor = _session.Settings.uiScale;
            if (_interactButton != null)
            {
                var label = _interactButton.GetComponentInChildren<Text>();
                if (label != null)
                    label.text = _session.Settings.holdToInteract
                        ? Loc.Get("hud.interact.hold", "HOLD\nINTERACT")
                        : Loc.Get("hud.interact.tap", "TAP\nINTERACT");
            }
            // REM-010: a language change has to reach the controls the HUD built once, not just
            // the panel that was rebuild. Anything stored in a field is re-labelled here.
            if (_session.Settings == null || !_session.Settings.subtitlesEnabled) _captions.Clear();
            if (_journalButton != null)
            {
                var journalLabel = _journalButton.GetComponentInChildren<Text>();
                if (journalLabel != null) journalLabel.text = Loc.Get("hud.journal", "Journal");
            }
            RefreshTrialButton();
            if (_pauseButton != null)
            {
                var pauseLabel = _pauseButton.GetComponentInChildren<Text>();
                if (pauseLabel != null) pauseLabel.text = Loc.Get("hud.pause", "Pause");
            }
            ApplyAudioSettings();
            ApplyDrivetrainSettings();
            ApplySteeringMode();
            if (_cruiseLabel != null)
            {
                string cruise = Loc.Format("hud.cruise", "Cruise: {0}", OnOff(_cruise));
                _cruiseText = cruise;
                _cruiseLabel.text = cruise;
            }
        }

        // ------------------------------------------------------------------ living world (Phase H3)

        /// <summary>
        /// Hands the authored relic coordinates to the beacon view (KI-047's visible half) and points its visibility
        /// at the ledger. This is the only place the two meet: the view holds no campaign state, and the session
        /// knows nothing about beacons.
        /// </summary>
        void ConfigureLivingWorldViews()
        {
            var view = FindFirstObjectByType<RelicBeaconView>();
            if (view == null) return;
            var ids = new List<string>();
            var positions = new List<Vector3>();
            foreach (var pair in _session.Content.Relics)
            {
                var relic = pair.Value;
                if (relic == null) continue;
                ids.Add(relic.Id);
                positions.Add(new Vector3(relic.Position.X, 0f, relic.Position.Z));
            }
            view.SetRelics(ids, positions);
            view.SetCollectedSource(id => _session.Discovery.HasRelic(id));
            _relicBeaconView = view;
            if (_livingWorldNote.Length == 0)
                _livingWorldNote = "relic beacons: " + ids.Count + " authored";
        }

        RelicBeaconView _relicBeaconView;
        string _livingWorldNote = string.Empty;

        // ---- Phase I1: the dynamic minimalist HUD ------------------------------------------------
        // The chip, the pill, the telemetry strip and the tools drawer are all placed by
        // DynamicHudRules.Layout; this class only converts those rectangles to anchors and applies the
        // per-element opacity DynamicHudRules.Evaluate returns. Nothing here decides a rule.
        Button _objectiveButton;
        Image _objectivePanel;
        Button _toolsButton;
        Button _telemetryButton;
        RectTransform _toolsDrawer;
        readonly List<Button> _drawerButtons = new List<Button>(DynamicHudRules.DrawerSlots);
        readonly List<CanvasGroup> _fadingChrome = new List<CanvasGroup>(16);
        bool _dynamicLaidOutExpanded;
        bool _dynamicLaidOutDrawer;
        Text _climateBadge;
        Image _telemetryPanel;
        Text _speedLabel;
        Text _telemetryLine;
        Image _fuelBar;
        Image _conditionBar;
        Text _winchPill;
        Text _interactPill;
        Text _towPill;
        Text _fuelPill;
        Text _conditionPill;
        HudState _hudState = HudState.Full;
        HudFrame _dynamicFrame = HudFrame.Empty;
        bool _objectiveExpanded;
        bool _toolsDrawerOpen;
        float _hudTouchedAt = -10f;
        string _climateBadgeText = string.Empty;
        string _telemetryCache = string.Empty;

        // Phase I3: the sighting cue. Once per species per biome visit, within 32 m, for two seconds.
        Text _sightingChip;
        WildlifeEcosystemView _ecosystemSightingView;
        readonly WildlifeSightingLog _sightingLog = new WildlifeSightingLog();
        float _sightingCueSeconds;

        /// <summary>
        /// Fades the discovery chip and decides what (if anything) was just seen. Runs on unscaled time so a paused
        /// game does not leave the chip on screen, and never touches driving, the HUD layout or the pause state.
        /// </summary>
        void TickWildlifeSighting(float dt)
        {
            if (_sightingChip != null && _sightingCueSeconds > 0f)
            {
                _sightingCueSeconds = Mathf.Max(0f, _sightingCueSeconds - dt);
                var colour = _sightingChip.color;
                colour.a = WildlifeSightingRules.CueAlpha(WildlifeSightingRules.CueSeconds - _sightingCueSeconds);
                _sightingChip.color = colour;
                if (_sightingCueSeconds <= 0f) _sightingChip.text = string.Empty;
            }
            if (_paused || _overlay != null || _mapView != null) return;

            if (_ecosystemSightingView == null)
            {
                _ecosystemSightingView = FindFirstObjectByType<WildlifeEcosystemView>();
                if (_ecosystemSightingView == null || !_ecosystemSightingView.Active) return;
            }
            if (!_ecosystemSightingView.Active) return;

            var centre = vehicle != null ? vehicle.transform.position : transform.position;
            _sightingLog.BeginVisit(WorldHydrology.NearestBiome(centre.x, centre.z));
            var sighting = NearestSighting(centre);
            if (sighting == WildlifeSighting.None || !_sightingLog.TryRecord(sighting)) return;
            _sightingCueSeconds = WildlifeSightingRules.CueSeconds;
            if (_sightingChip != null) _sightingChip.text = SightingText(sighting);
        }

        /// <summary>The nearest species inside the sighting radius, or <see cref="WildlifeSighting.None"/>.</summary>
        WildlifeSighting NearestSighting(Vector3 centre)
        {
            float best = WildlifeSightingRules.SightingRadiusMeters;
            var found = WildlifeSighting.None;
            var land = _ecosystemSightingView.Land;
            for (int i = 0; i < WildlifeEcosystemRules.MaxLandAnimals; i++)
            {
                if (!land.TryGet(i, out var animal) || !animal.Alive) continue;
                float dx = animal.X - centre.x, dz = animal.Z - centre.z;
                float distance = Mathf.Sqrt(dx * dx + dz * dz);
                if (distance > best) continue;
                var sighting = WildlifeSightingRules.ForLandAnimal(animal.Kind, land.Biome);
                if (sighting == WildlifeSighting.None) continue;
                best = distance;
                found = sighting;
            }
            var shoal = _ecosystemSightingView.FishShoal;
            for (int i = 0; i < WildlifeEcosystemRules.MaxFish; i++)
            {
                if (!shoal.TryGet(i, out var fish) || !fish.Alive) continue;
                float dx = fish.X - centre.x, dz = fish.Z - centre.z;
                float distance = Mathf.Sqrt(dx * dx + dz * dz);
                if (distance > best) continue;
                var sighting = WildlifeSightingRules.ForFish(fish.Kind);
                if (sighting == WildlifeSighting.None) continue;
                best = distance;
                found = sighting;
            }
            return found;
        }

        /// <summary>
        /// The chip's words. The keys are literals on purpose: the content validator proves a localized string is
        /// used by scanning for literal <c>Loc.Get("key")</c> calls, and the English fallbacks repeat the table
        /// verbatim so <c>TheEnglishTableSaysExactlyWhatTheCodeFallsBackTo</c> keeps meaning something.
        /// </summary>
        static string SightingText(WildlifeSighting sighting)
        {
            switch (sighting)
            {
                case WildlifeSighting.ForestStag: return Loc.Get("wildlife.sighting.stag", "Forest stag nearby");
                case WildlifeSighting.Ibex: return Loc.Get("wildlife.sighting.ibex", "Alpine ibex on the rock");
                case WildlifeSighting.Fox: return Loc.Get("wildlife.sighting.fox", "Red fox nearby");
                case WildlifeSighting.Coyote: return Loc.Get("wildlife.sighting.coyote", "Coyote prowling");
                case WildlifeSighting.Heron: return Loc.Get("wildlife.sighting.heron", "Heron in the shallows");
                case WildlifeSighting.StrayDog: return Loc.Get("wildlife.sighting.dog", "Stray dog nearby");
                case WildlifeSighting.TroutShoal: return Loc.Get("wildlife.sighting.trout", "Trout shoal in the creek");
                case WildlifeSighting.CarpShoal: return Loc.Get("wildlife.sighting.carp", "Carp in the channel");
                default: return string.Empty;
            }
        }

        /// <summary>
        /// Phase H3: the horn. One call sounds the air horn (the <c>horn</c> slot: shipped clip or synth) and startles
        /// every perched bird within <see cref="WildlifeFlock.HornStartleMeters"/> — the two effects of the same
        /// button, wired together so a later change cannot split them.
        /// </summary>
        void SoundHorn()
        {
            _vehicleAudio?.PlayHorn();
            var wildlife = FindFirstObjectByType<WildlifeView>();
            if (wildlife != null) wildlife.StartleByHorn();
            // Phase I3: the same honk reaches the herd and the shoal. One button, one sound, every animal that
            // can hear it — wired here so a later change cannot split them.
            var ecosystem = FindFirstObjectByType<WildlifeEcosystemView>();
            if (ecosystem != null) ecosystem.StartleByHorn();
        }

        /// <summary>
        /// ISS-030: the audio views in the scene, fed from the session's own telemetry. The
        /// view objects are created in <see cref="BuildAudio"/> (never in a field
        /// initializer — KI-056) and are optional: a scene without a vehicle simply has no
        /// engine note, which is the same as before this batch.
        /// </summary>
        void BuildAudio()
        {
            if (vehicle != null && _vehicleAudio == null)
            {
                var go = new GameObject("Vehicle Audio");
                go.transform.SetParent(vehicle.transform, false);
                _vehicleAudio = go.AddComponent<VehicleAudioView>();
                _vehicleAudio.controller = vehicle;
            }
            if (_ambientAudio == null)
            {
                var go = new GameObject("Ambient Audio");
                go.transform.SetParent(transform, false);
                _ambientAudio = go.AddComponent<AmbientAudioView>();
                _ambientAudio.ApplyBiome(HomeBiome());
            }
        }

        /// <summary>
        /// The biome the slice is played from (the slice garage's home biome), so the bed
        /// matches the ground under the tyres. Falls back to forest when content is absent.
        /// </summary>
        string HomeBiome()
        {
            var content = _session != null ? _session.Content : null;
            if (content == null || content.Slice == null) return "forest";
            if (content.Garages.TryGetValue(content.Slice.GarageId, out var garage) &&
                !string.IsNullOrEmpty(garage.Biome)) return garage.Biome;
            return "forest";
        }

        void ApplyAudioSettings()
        {
            var settings = _session?.Settings;
            if (settings == null) return;
            if (_vehicleAudio != null) _vehicleAudio.ApplySettings(settings.masterVolume, settings.sfxVolume);
            if (_ambientAudio != null)
            {
                // The visual driver owns the weather; reuse its rain/wind when it exists.
                float rain = _visualFidelity != null ? _visualFidelity.CurrentRainIntensity : 0f;
                float wind = _visualFidelity != null ? _visualFidelity.CurrentWindIntensity : 0f;
                _ambientAudio.ApplySettings(settings.masterVolume, settings.ambientVolume, rain, wind);
            }
            string note = _vehicleAudio != null ? _vehicleAudio.LastNote : string.Empty;
            if (note != _lastAudioNote)
            {
                _lastAudioNote = note;
                if (!string.IsNullOrEmpty(note)) Debug.Log("[Wayfinder][audio] " + note);
            }
        }

        void ApplyVisualSettings()
        {
            if (_session?.Settings == null) return;
            var tier = VisualFidelityTierRules.ParseTier(_session.Settings.qualityTier);
            QualityTierService.Apply(tier == VisualFidelityTier.BatteryLow
                ? QualityTier.BatteryLow
                : tier == VisualFidelityTier.High ? QualityTier.High : QualityTier.Balanced);
            if (_visualFidelity == null) return;
            _visualFidelity.useTierOverride = true;
            _visualFidelity.visualTier = tier;
            _visualFidelity.reducedCameraMotion = _session.Settings.reducedCameraMotion;
            int requested = _visualFidelity.CurrentProfile == null
                ? _visualFidelity.requestedLevel
                : _visualFidelity.RequestedLevel;
            _visualFidelity.SetLevel(requested);
            if (_tracks != null) _tracks.Configure(_visualFidelity.RequestedLevel, _session.Settings.qualityTier);
        }

        // ------------------------------------------------------------------ UI: driving

        /// <summary>
        /// KI-037 Part B: places the HUD from <see cref="HudLayoutRules"/> using the device's safe area. The
        /// boxes are converted to anchor fractions, so nothing here scales a font — <c>CanvasScaler</c> owns
        /// that — and the call is skipped unless the screen size, the safe area or the status line count changed.
        /// </summary>
        void ApplyHudLayout(bool force = false)
        {
            if (_objective == null || _status == null || _drivePanel == null) return;
            if (Screen.width <= 0 || Screen.height <= 0) return;
            bool complete = _riskLabel != null && _toast != null && _prompt != null;
            if (!force && complete && _hudFrame != null && _statusLines == _laidOutLines &&
                Screen.width == _laidOutWidth && Screen.height == _laidOutHeight)
                return;

            Rect safe = Screen.safeArea;
            var insets = HudLayoutRules.Insets(
                new HudRect(safe.xMin, safe.yMin, safe.xMax, safe.yMax), Screen.width, Screen.height);
            _hudFrame = HudLayoutRules.Layout(Screen.width, Screen.height, insets, _statusLines);
            if (complete)
            {
                // Only remember a layout that placed every box; a half-built HUD re-tries on the next tick.
                _laidOutWidth = Screen.width;
                _laidOutHeight = Screen.height;
                _laidOutLines = _statusLines;
            }

            PlaceHudBox(_objective, _hudFrame.Objective);
            PlaceHudBox(_status, _hudFrame.Status);
            if (_riskLabel != null) PlaceHudBox(_riskLabel, _hudFrame.Risk);
            PlaceHudBox(_toast, _hudFrame.Toast);
            PlaceHudBox(_prompt, _hudFrame.Prompt);
            PlaceHudStack(_leftStack, _hudFrame.LeftControls);
            PlaceHudStack(_rightStack, _hudFrame.RightControls);
            // Phase I1: the dynamic layer is placed from the same safe area, so a resize or a notch moves it too.
            ApplyDynamicHudLayout();
        }

        /// <summary>Moves one label onto a layout box, expressed as anchor fractions of the safe area.</summary>
        void PlaceHudBox(Text label, HudRect box)
        {
            if (label == null) return;
            HudLayoutRules.ToAnchors(_hudFrame, box,
                out float minX, out float minY, out float maxX, out float maxY);
            var rt = label.rectTransform;
            rt.anchorMin = new Vector2(minX, minY);
            rt.anchorMax = new Vector2(maxX, maxY);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
        }

        /// <summary>
        /// Distributes a control stack down its reserved box, top to bottom, leaving a tenth of each slot as a
        /// gap. The buttons keep their authored labels and the 48 dp floor still holds at the 720p reference.
        /// </summary>
        void PlaceHudStack(List<RectTransform> stack, HudRect box)
        {
            if (stack == null || stack.Count == 0 || box.Height <= 0f) return;
            // Keep the buttons in the order they were drawn (top first); the sort is stable once placed.
            stack.Sort(TopToBottom);
            float slot = box.Height / stack.Count;
            for (int i = 0; i < stack.Count; i++)
            {
                if (stack[i] == null) continue;
                float top = box.MaxY - i * slot;
                float bottom = top - slot * 0.88f;
                HudLayoutRules.ToAnchors(_hudFrame, new HudRect(box.MinX, bottom, box.MaxX, top),
                    out float minX, out float minY, out float maxX, out float maxY);
                stack[i].anchorMin = new Vector2(minX, minY);
                stack[i].anchorMax = new Vector2(maxX, maxY);
                stack[i].offsetMin = Vector2.zero;
                stack[i].offsetMax = Vector2.zero;
            }
        }

        // ------------------------------------------------------------------ UI: the dynamic HUD (Phase I1)

        /// <summary>
        /// Builds the Phase I1 HUD: one collapsible objective pill, the climate micro-badge, the bottom-centre
        /// telemetry strip with two colour-coded micro-bars, five context pills and the tools drawer. Every
        /// position comes from <see cref="DynamicHudRules.Layout"/>; every opacity comes from
        /// <see cref="DynamicHudRules.Evaluate"/>. Nothing in this file decides either.
        /// </summary>
        void BuildDynamicHud()
        {
            if (_drivePanel == null) return;

            // The objective pill: a quiet panel behind the tracked line. Tapping it expands the full contract
            // details (and, per DynamicHudRules, restores the chrome instantly).
            _objectivePanel = PrototypeUi.Rect("ObjectivePill", _drivePanel, new Vector2(.02f, .88f),
                new Vector2(.42f, .96f)).gameObject.AddComponent<Image>();
            _objectivePanel.color = new Color(.05f, .08f, .09f, .62f);
            _objectivePanel.raycastTarget = true;
            _objectiveButton = _objectivePanel.gameObject.AddComponent<Button>();
            _objectiveButton.targetGraphic = _objectivePanel;
            _objectiveButton.navigation = new Navigation { mode = Navigation.Mode.None };
            _objectiveButton.onClick.AddListener(ToggleObjectiveExpanded);
            AccessibleControl.Apply(_objectiveButton, "hud.objective", _drivePanel.GetComponentInParent<Canvas>());
            if (_objective != null) _objective.transform.SetAsLastSibling();   // the text stays above the panel

            // Climate micro-badge: "16 °C · Light rain" at LEVEL 5+, empty below it (climate is a LEVEL 5 system).
            _climateBadge = PrototypeUi.Label(_drivePanel, string.Empty, new Vector2(.70f, .92f),
                new Vector2(.98f, .97f), 15);
            _climateBadge.alignment = TextAnchor.MiddleRight;

            // The telemetry strip: speed, a drivetrain chip and the two micro-bars, on one translucent band.
            _telemetryPanel = PrototypeUi.Rect("Telemetry", _drivePanel, new Vector2(.22f, .02f),
                new Vector2(.78f, .12f)).gameObject.AddComponent<Image>();
            _telemetryPanel.color = new Color(.05f, .08f, .09f, .58f);
            _telemetryPanel.raycastTarget = true;
            // The strip *is* the drivetrain chip: one forgiving tap on it flips 2WD ↔ AWD (LOW and DIFF keep
            // their own pills on the right edge). It sits above the thumb pads, so it never eats a pedal press.
            _telemetryButton = _telemetryPanel.gameObject.AddComponent<Button>();
            _telemetryButton.targetGraphic = _telemetryPanel;
            _telemetryButton.navigation = new Navigation { mode = Navigation.Mode.None };
            _telemetryButton.onClick.AddListener(ToggleDrivetrainChip);
            _speedLabel = PrototypeUi.Label(_telemetryPanel.transform, "0 km/h", new Vector2(.03f, .12f),
                new Vector2(.38f, .92f), UiFont(24));
            _speedLabel.alignment = TextAnchor.MiddleLeft;
            _telemetryLine = PrototypeUi.Label(_telemetryPanel.transform, string.Empty, new Vector2(.36f, .12f),
                new Vector2(.97f, .92f), UiFont(14));
            _telemetryLine.alignment = TextAnchor.MiddleRight;
            _fuelBar = TelemetryBar("FuelBar", new Vector2(.03f, .04f), new Vector2(.48f, .10f));
            _conditionBar = TelemetryBar("ConditionBar", new Vector2(.52f, .04f), new Vector2(.97f, .10f));

            // Context pills: fully hidden until relevant (alpha 0 and no raycast target), so nothing on the
            // screen is a dead button. They inform; the drawer is where the actions are.
            _winchPill = ContextPill("WinchPill", Loc.Get("hud.pill.winch", "Winch"), .52f);
            _interactPill = ContextPill("InteractPill", Loc.Get("hud.pill.interact", "Deliver"), .0f);
            _towPill = ContextPill("TowPill", Loc.Get("hud.pill.tow", "Recover"), .60f);
            _fuelPill = ContextPill("FuelPill", Loc.Get("hud.pill.fuel", "Low fuel"), .15f);
            _conditionPill = ContextPill("ConditionPill", Loc.Get("hud.pill.condition", "Condition low"), .30f);

            // The tools drawer: one thumb-reachable button at the bottom right, and eight slots above it.
            _toolsButton = PrototypeUi.Button(_drivePanel, Loc.Get("hud.tools", "Tools"),
                new Vector2(.84f, .02f), new Vector2(.98f, .12f));
            _toolsButton.navigation = new Navigation { mode = Navigation.Mode.None };
            AccessibleControl.Apply(_toolsButton, "hud.tools", _drivePanel.GetComponentInParent<Canvas>());
            _toolsButton.onClick.AddListener(ToggleToolsDrawer);

            _toolsDrawer = PrototypeUi.Rect("ToolsDrawer", _drivePanel, new Vector2(.56f, .12f),
                new Vector2(.98f, .52f));
            var drawerPanel = _toolsDrawer.gameObject.AddComponent<Image>();
            drawerPanel.color = new Color(.04f, .07f, .08f, .90f);
            DrawerSlot("camera", Loc.Get("hud.drawer.camera", "Camera"), () => CycleCameraMode());
            DrawerSlot("horn", Loc.Get("hud.drawer.horn", "Horn"), () => SoundHorn());
            DrawerSlot("cruise", Loc.Get("hud.drawer.cruise", "Cruise"), () => ToggleCruise());
            // BUG 2: this slot used to call ShowPhotoUi() directly, so the overlay appeared without photo mode ever
            // being entered — no pause token, no lens, no exit path. It must go through EnterPhotoMode().
            DrawerSlot("photo", Loc.Get("hud.drawer.photo", "Photo"), () => EnterPhotoMode());
            DrawerSlot("journal", Loc.Get("hud.drawer.journal", "Journal"), () => ShowJournal());
            DrawerSlot("map", Loc.Get("hud.drawer.map", "Map"), () => OpenMap());
            DrawerSlot("settings", Loc.Get("hud.drawer.settings", "Settings"), () => ShowSettingsOverlay());
            DrawerSlot("pause", Loc.Get("hud.drawer.pause", "Pause"), () => SetPaused(!_paused));
            // BUG 4: supplies loses its legacy button (it was a box on top of the new HUD), so it moves into the
            // drawer — reachable, and in the one menu the player already knows. The trial run keeps its own
            // always-visible "Start trial" button (hud.trial, right column), so it has no drawer slot.
            DrawerSlot("supplies", Loc.Get("hud.drawer.supplies", "Supplies"), () =>
            {
                _armedSupply = _supplyMessage = string.Empty;
                ShowSupplies();
            });
            _toolsDrawer.gameObject.SetActive(false);

            // The chrome that fades while cruising: the legacy status block and both control stacks, except the
            // two quick-access buttons (horn and camera) the phase keeps at full opacity on purpose.
            _fadingChrome.Clear();
            if (_status != null) _fadingChrome.Add(ChromeGroup(_status.gameObject));
            ChromeGroups(_leftStack);
            ChromeGroups(_rightStack);
        }

        /// <summary>A context pill label, centred in its slot and invisible until its signal is relevant.</summary>
        Text ContextPill(string name, string text, float y)
        {
            var pill = PrototypeUi.Label(_drivePanel, text,
                new Vector2(.33f, y), new Vector2(.67f, y + .06f), UiFont(15));
            pill.alignment = TextAnchor.MiddleCenter;
            pill.raycastTarget = false;
            var colour = pill.color;
            colour.a = 0f;
            pill.color = colour;
            return pill;
        }

        /// <summary>One translucent micro-bar inside the telemetry strip (filled horizontally).</summary>
        Image TelemetryBar(string name, Vector2 min, Vector2 max)
        {
            var rect = PrototypeUi.Rect(name, _telemetryPanel.transform, min, max);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0.42f, 0.78f, 0.36f, 0.95f);
            image.raycastTarget = false;
            image.type = Image.Type.Filled;
            image.fillMethod = Image.FillMethod.Horizontal;
            image.fillOrigin = 0;
            image.fillAmount = 1f;
            return image;
        }

        /// <summary>One thumb-sized slot in the tools drawer; tapping it runs the action and shuts the drawer.</summary>
        void DrawerSlot(string id, string label, Action action)
        {
            var button = PrototypeUi.Button(_toolsDrawer, label, Vector2.zero, Vector2.one);
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            AccessibleControl.Apply(button, "hud.drawer." + id, _drivePanel.GetComponentInParent<Canvas>());
            button.onClick.AddListener(() =>
            {
                _hudTouchedAt = Time.unscaledTime;
                _toolsDrawerOpen = false;
                if (_toolsDrawer != null) _toolsDrawer.gameObject.SetActive(false);
                ApplyDynamicHudLayout();
                action();
            });
            _drawerButtons.Add(button);
        }

        CanvasGroup ChromeGroup(GameObject target)
        {
            var group = target.GetComponent<CanvasGroup>();
            return group != null ? group : target.AddComponent<CanvasGroup>();
        }

        void ChromeGroups(List<RectTransform> stack)
        {
            if (stack == null) return;
            for (int i = 0; i < stack.Count; i++)
            {
                if (stack[i] == null) continue;
                if (_cameraButton != null && stack[i] == _cameraButton.transform) continue;
                if (_hornButton != null && stack[i] == _hornButton.transform) continue;
                var group = ChromeGroup(stack[i].gameObject);
                if (!_fadingChrome.Contains(group)) _fadingChrome.Add(group);
            }
        }

        /// <summary>Expands or collapses the objective pill and re-places the HUD around the new height.</summary>
        void ToggleObjectiveExpanded()
        {
            _hudTouchedAt = Time.unscaledTime;
            _objectiveExpanded = !_objectiveExpanded;
            ApplyDynamicHudLayout();
            RefreshObjectiveText();
        }

        /// <summary>One tap on the telemetry strip flips the drivetrain between 2WD and AWD (the chip is the strip).</summary>
        void ToggleDrivetrainChip()
        {
            _hudTouchedAt = Time.unscaledTime;
            if (vehicle == null) return;
            vehicle.ToggleAwd();
            RefreshDrivetrainButtons();
            RefreshDynamicHud();
        }

        /// <summary>Opens or closes the tools drawer. Opening it restores the chrome (DynamicHudRules).</summary>
        void ToggleToolsDrawer()
        {
            _hudTouchedAt = Time.unscaledTime;
            _toolsDrawerOpen = !_toolsDrawerOpen;
            if (_toolsDrawer != null) _toolsDrawer.gameObject.SetActive(_toolsDrawerOpen);
            ApplyDynamicHudLayout();
        }

        /// <summary>Places every Phase I1 element from the frame the rules computed.</summary>
        void ApplyDynamicHudLayout()
        {
            if (_drivePanel == null || _hudFrame == null) return;
            _dynamicFrame = DynamicHudRules.Layout(_hudFrame.Safe, _objectiveExpanded, _toolsDrawerOpen,
                DynamicHudRules.PixelsPerDp(Screen.dpi));
            _dynamicLaidOutExpanded = _objectiveExpanded;
            _dynamicLaidOutDrawer = _toolsDrawerOpen;

            PlaceAnchored(_objectivePanel != null ? _objectivePanel.rectTransform : null, _dynamicFrame.Objective);
            PlaceAnchored(_objective != null ? _objective.rectTransform : null, _dynamicFrame.Objective);
            PlaceAnchored(_climateBadge != null ? _climateBadge.rectTransform : null, _dynamicFrame.ClimateBadge);
            PlaceAnchored(_sightingChip != null ? _sightingChip.rectTransform : null, _dynamicFrame.SightingChip);
            // BUG 4: the "AT RISK" line shares the sighting chip's band. Both are one-line, transient notices in
            // the same place, and the driver shows at most one at a time (see TickDynamicHud).
            PlaceAnchored(_riskLabel != null ? _riskLabel.rectTransform : null, _dynamicFrame.SightingChip);
            PlaceAnchored(_telemetryPanel != null ? _telemetryPanel.rectTransform : null, _dynamicFrame.Telemetry);
            PlaceAnchored(_toolsButton != null ? (RectTransform)_toolsButton.transform : null,
                _dynamicFrame.ToolsButton);
            PlaceAnchored(_toolsDrawer, _dynamicFrame.Drawer);
            PlaceAnchored(_keyHintsSlab, _dynamicFrame.HintStrip);
            // BUG 4: the clean HUD's own controls, all placed from the frame that proves they cannot overlap.
            PlaceAnchored(_pauseButton != null ? (RectTransform)_pauseButton.transform : null, _dynamicFrame.Pause);
            PlaceAnchored(_mapButton != null ? (RectTransform)_mapButton.transform : null, _dynamicFrame.Map);
            PlaceAnchored(_interactButton != null ? (RectTransform)_interactButton.transform : null,
                _dynamicFrame.InteractButton);
            PlaceAnchored(_compass != null ? _compass.GetComponent<RectTransform>() : null, _dynamicFrame.Compass);
            // The status line, the prompt and the toast share one message band (see TickDynamicHud): one band,
            // one occupant, so a tutorial line can never sit on a toast or on the interact control.
            PlaceAnchored(_status != null ? _status.rectTransform : null, _dynamicFrame.HintStrip);
            PlaceAnchored(_prompt != null ? _prompt.rectTransform : null, _dynamicFrame.HintStrip);
            // BUG 5: the toast gets its own band under the top bar, not the hint strip — one notice, one place,
            // proven clear of the compass, the climate badge and the truck.
            PlaceAnchored(_toast != null ? _toast.rectTransform : null, ReplaceEmpty(_dynamicFrame.Toast,
                _dynamicFrame.HintStrip));
            // BUG 5: the corner minimap, when asked for, lives in the right column under the climate badge.
            if (_minimap != null)
            {
                var minimapRect = MinimapRules.Rect(_dynamicFrame, _minimapOpen);
                _minimap.gameObject.SetActive(_minimapOpen && minimapRect.Width > 0f);
                if (minimapRect.Width > 0f) PlaceAnchored(_minimap.GetComponent<RectTransform>(), minimapRect);
            }
            PlaceStripStack(_leftStrip, _dynamicFrame.LeftStrip);
            PlacePads(_dynamicFrame.SteerPad, _dynamicFrame.PedalPad);
            PlaceAnchored(_winchPill != null ? _winchPill.rectTransform : null, _dynamicFrame.WinchPill);
            PlaceAnchored(_interactPill != null ? _interactPill.rectTransform : null, _dynamicFrame.InteractPill);
            PlaceAnchored(_towPill != null ? _towPill.rectTransform : null, _dynamicFrame.TowPill);
            PlaceAnchored(_fuelPill != null ? _fuelPill.rectTransform : null, _dynamicFrame.FuelPill);
            PlaceAnchored(_conditionPill != null ? _conditionPill.rectTransform : null, _dynamicFrame.ConditionPill);

            // The drawer's slots: two columns, top row first, a few pixels of breathing room per cell.
            if (_toolsDrawer != null && _drawerButtons.Count > 0)
            {
                int rows = (_drawerButtons.Count + 1) / 2;
                float rowHeight = 1f / rows;
                for (int i = 0; i < _drawerButtons.Count; i++)
                {
                    var rt = (RectTransform)_drawerButtons[i].transform;
                    int row = i / 2, column = i % 2;
                    rt.anchorMin = new Vector2(column * 0.5f, 1f - (row + 1) * rowHeight);
                    rt.anchorMax = new Vector2((column + 1) * 0.5f, 1f - row * rowHeight);
                    rt.offsetMin = new Vector2(4f, 3f);
                    rt.offsetMax = new Vector2(-4f, -3f);
                }
            }
        }

        /// <summary>
        /// Distributes the left edge column over its frame box: one equal slot per control, top to bottom, with a
        /// small gap. A control that is not active is still placed, so an event button appearing mid-drive does not
        /// reshuffle the column underneath the player's thumb.
        /// </summary>
        void PlaceStripStack(List<RectTransform> strip, HudRect box)
        {
            if (strip == null || strip.Count == 0 || box.IsEmpty) return;
            float slot = box.Height / strip.Count;
            for (int i = 0; i < strip.Count; i++)
            {
                var rect = strip[i];
                if (rect == null) continue;
                float top = box.MaxY - i * slot;
                float bottom = top - slot * 0.86f;
                HudLayoutRules.ToAnchors(_hudFrame, new HudRect(box.MinX, bottom, box.MaxX, top),
                    out float minX, out float minY, out float maxX, out float maxY);
                rect.anchorMin = new Vector2(minX, minY);
                rect.anchorMax = new Vector2(maxX, maxY);
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
            }
        }

        /// <summary>
        /// Places the thumb controls inside the boxes the layout reserved for them: LEFT/RIGHT (or the wheel pad)
        /// on the left, BRAKE/GAS on the right. The pads are the only controls a thumb must find without looking,
        /// so their size comes from the frame rather than from the authored 16:9 anchors.
        /// </summary>
        void PlacePads(HudRect steer, HudRect pedals)
        {
            if (!steer.IsEmpty)
            {
                float mid = steer.MinX + steer.Width * 0.5f;
                PlaceAnchored(_steerLeft != null ? (RectTransform)_steerLeft.transform : null,
                    new HudRect(steer.MinX, steer.MinY, mid - 4f, steer.MaxY));
                PlaceAnchored(_steerRight != null ? (RectTransform)_steerRight.transform : null,
                    new HudRect(mid + 4f, steer.MinY, steer.MaxX, steer.MaxY));
                PlaceAnchored(_wheelPadRect, steer);
            }
            if (pedals.IsEmpty) return;
            float pedalMid = pedals.MinX + pedals.Width * 0.5f;
            PlaceAnchored(_brakeButton != null ? (RectTransform)_brakeButton.transform : null,
                new HudRect(pedals.MinX, pedals.MinY, pedalMid - 4f, pedals.MaxY));
            PlaceAnchored(_gasButton != null ? (RectTransform)_gasButton.transform : null,
                new HudRect(pedalMid + 4f, pedals.MinY, pedals.MaxX, pedals.MaxY));
        }

        /// <summary>Converts one safe-area rectangle into anchors on the drive panel (no font scaling here).</summary>
        /// <summary>Uses <paramref name="fallback"/> when the first box is empty (no band this frame).</summary>
        static HudRect ReplaceEmpty(HudRect box, HudRect fallback) => box.IsEmpty ? fallback : box;

        void PlaceAnchored(RectTransform target, HudRect box)
        {
            if (target == null || box.IsEmpty) return;
            HudLayoutRules.ToAnchors(_hudFrame, box, out float minX, out float minY, out float maxX, out float maxY);
            target.anchorMin = new Vector2(minX, minY);
            target.anchorMax = new Vector2(maxX, maxY);
            target.offsetMin = Vector2.zero;
            target.offsetMax = Vector2.zero;
        }

        /// <summary>
        /// One frame of the dynamic HUD, at the HUD's own rate: read the context, step the rules, apply the
        /// opacities. Unscaled time, so a pause cannot leave the HUD half faded, and zero allocations.
        /// </summary>
        void TickDynamicHud(float dt)
        {
            if (_drivePanel == null) return;
            float speedKph = vehicle != null ? vehicle.SpeedKph : 0f;
            bool winch = _eventButton != null && _eventButton.gameObject.activeSelf;
            bool interact = _interactButton != null && _interactButton.gameObject.activeSelf &&
                            _interactButton.interactable;
            bool tow = _riskLabel != null && _riskLabel.gameObject.activeSelf;
            bool lowFuel = _hud != null && _hud.FuelWarning;
            bool lowCondition = vehicle != null && DynamicHudRules.IsLow(vehicle.EngineCondition01);
            bool tapped = (Pointer.current != null && Pointer.current.press.wasPressedThisFrame) ||
                          Time.unscaledTime - _hudTouchedAt < 0.25f;
            bool alert = _toast != null && _toast.text.Length > 0;
            Rect safe = Screen.safeArea;
            var context = new HudContext(speedKph, winch, interact, tow, lowFuel, lowCondition, tow,
                _toolsDrawerOpen, _objectiveExpanded, alert, tapped,
                new HudRect(safe.xMin, safe.yMin, safe.xMax, safe.yMax));
            _hudState = DynamicHudRules.Evaluate(context, _hudState, dt);

            if (_objectiveExpanded != _dynamicLaidOutExpanded || _toolsDrawerOpen != _dynamicLaidOutDrawer)
                ApplyDynamicHudLayout();

            float chrome = _hudState.ChromeOpacity;
            for (int i = 0; i < _fadingChrome.Count; i++)
                if (_fadingChrome[i] != null) _fadingChrome[i].alpha = chrome;

            SetAlpha(_objectivePanel, 0.62f * chrome);
            SetAlpha(_toolsButton != null ? _toolsButton.targetGraphic as Image : null, chrome);
            SetAlpha(_telemetryPanel, 0.58f);
            SetAlpha(_speedLabel, 1f);
            SetAlpha(_telemetryLine, 1f);
            // BUG 4: the climate badge and the sighting chip yield to an open drawer (the drawer needs the depth,
            // and the layout proves the two are never on screen together).
            SetAlpha(_climateBadge, _toolsDrawerOpen ? 0f : chrome);
            // The right column is one band per line: the drawer owns it while open, and an "AT RISK" haul beats a
            // wildlife sighting for the notice line underneath the climate badge.
            bool atRisk = _riskLabel != null && _riskLabel.gameObject.activeSelf;
            if (_toolsDrawerOpen || atRisk) SetAlpha(_sightingChip, 0f);
            // BUG 5: an open minimap takes the same column (the layout proves it never takes the climate badge above).
            if (_minimapOpen) SetAlpha(_sightingChip, 0f);
            // One message band, one occupant: a toast beats a prompt, a prompt beats the running note, a note
            // beats the desktop key hints. Nothing can land on anything else because nothing shares the band.
            bool toastUp = _toast != null && _toast.text.Length > 0 && !_toolsDrawerOpen;
            // BUG 5: a tap dismisses the notice instead of waiting out the clock.
            if (toastUp && tapped && DynamicHudRules.ToastDismissedByTap)
            {
                _toast.text = string.Empty;
                _toastTimer = 0f;
                toastUp = false;
            }
            bool promptUp = _prompt != null && _prompt.text.Length > 0;
            bool noteUp = _statusNote.Length > 0;
            SetAlpha(_toast, toastUp ? 1f : 0f);
            SetAlpha(_prompt, !toastUp && promptUp ? 1f : 0f);
            SetAlpha(_status, !toastUp && !promptUp && noteUp ? 1f : 0f);
            if (_keyHintsSlab != null)
                _keyHintsSlab.gameObject.SetActive(_hintsVisible && !toastUp && !promptUp && !noteUp);
            SetAlpha(_fuelBar, 0.95f);
            SetAlpha(_conditionBar, 0.95f);
            // BUG 5: a pill is strictly inactive unless its signal is relevant, and the whole row yields while the
            // minimap is up (it owns that column and the pills must never be drawn through a map).
            float pillMask = _minimapOpen ? 0f : 1f;
            SetAlpha(_winchPill, _hudState.WinchOpacity * pillMask);
            SetAlpha(_interactPill, _hudState.InteractOpacity * pillMask);
            SetAlpha(_towPill, _hudState.TowOpacity * pillMask);
            SetAlpha(_fuelPill, _hudState.LowFuelOpacity * pillMask);
            SetAlpha(_conditionPill, _hudState.LowConditionOpacity * pillMask);
            if (_toolsDrawer != null && _toolsDrawerOpen)
                for (int i = 0; i < _drawerButtons.Count; i++)
                    if (_drawerButtons[i] != null)
                        SetAlpha(_drawerButtons[i].targetGraphic as Image, _hudState.DrawerOpacity);
        }

        /// <summary>Sets a graphic's alpha without touching its colour; null-safe and allocation-free.</summary>
        static void SetAlpha(Graphic graphic, float alpha)
        {
            if (graphic == null) return;
            var colour = graphic.color;
            if (Mathf.Abs(colour.a - alpha) < 0.002f) return;
            colour.a = alpha;
            graphic.color = colour;
        }

        /// <summary>
        /// The 10 Hz HUD refresh for the Phase I1 elements: speed, the drivetrain chip, the two micro-bars, the
        /// climate badge and the objective line (which grows when the pill is expanded).
        /// </summary>
        void RefreshDynamicHud()
        {
            if (_drivePanel == null) return;
            if (_speedLabel != null && vehicle != null)
                _speedLabel.text = vehicle.SpeedKph.ToString("0") + " km/h";
            if (_telemetryLine != null && vehicle != null)
            {
                var state = vehicle.Drivetrain;
                string drivetrain = state.Awd
                    ? Loc.Get("hud.drivetrain.awd.short", "AWD")
                    : Loc.Get("hud.drivetrain.two.short", "2WD");
                if (state.LowGear) drivetrain += " · " + Loc.Get("hud.drivetrain.low.short", "LOW");
                string text = drivetrain + " · " + Loc.Get("hud.telemetry.fuel", "Fuel") + " " +
                              Mathf.RoundToInt((_hud != null ? _hud.FuelFraction : 0f) * 100f) + "%";
                if (_telemetryCache != text)
                {
                    _telemetryCache = text;
                    _telemetryLine.text = text;
                }
            }
            if (_fuelBar != null && _hud != null)
            {
                _fuelBar.fillAmount = _hud.FuelFraction;
                DynamicHudRules.BarTint(_hud.FuelFraction, out float r, out float g, out float b);
                _fuelBar.color = new Color(r, g, b, 0.95f);
            }
            if (_conditionBar != null && vehicle != null)
            {
                float condition = vehicle.EngineCondition01;
                _conditionBar.fillAmount = condition;
                DynamicHudRules.BarTint(condition, out float r, out float g, out float b);
                _conditionBar.color = new Color(r, g, b, 0.95f);
            }
            if (_climateBadge != null)
            {
                string badge = string.Empty;
                var climate = _visualFidelity != null ? _visualFidelity.ClimateNow : null;
                if (climate.HasValue)
                    badge = Mathf.RoundToInt(climate.Value.TemperatureCelsius) + "°C · " +
                            WeatherLabel(climate.Value.DominantWeather);
                if (_climateBadgeText != badge)
                {
                    _climateBadgeText = badge;
                    _climateBadge.text = badge;
                }
            }
            RefreshObjectiveText();
        }

        /// <summary>
        /// The localized weather word for the climate badge. The keys are written as literals here rather than
        /// behind a table so the localization gate can see them (validate_content.py scans `Loc.Get("…")`).
        /// </summary>
        static string WeatherLabel(WeatherState weather)
        {
            switch (weather)
            {
                case WeatherState.Overcast: return Loc.Get("climate.weather.overcast", "Overcast");
                case WeatherState.Rain: return Loc.Get("climate.weather.rain", "Light rain");
                case WeatherState.Storm: return Loc.Get("climate.weather.storm", "Storm");
                case WeatherState.Fog: return Loc.Get("climate.weather.fog", "Fog");
                case WeatherState.Snow: return Loc.Get("climate.weather.snow", "Snow");
                case WeatherState.Wind: return Loc.Get("climate.weather.wind", "Windy");
                default: return Loc.Get("climate.weather.clear", "Clear");
            }
        }

        /// <summary>The tracked objective as one line, or the full contract detail when the pill is expanded.</summary>
        void RefreshObjectiveText()
        {
            if (_objective == null || _hud == null) return;
            string text = _objectiveExpanded
                ? _hud.ObjectiveLine + "\n" + _hud.FuelLine + "\n" + _hud.CargoLine + "\n" + _hud.SalvageLine +
                  "\n" + _hud.SaveLine
                : _hud.ObjectiveLine;
            if (_objective.text != text) _objective.text = text;
        }

        void BuildDriveUi()
        {
            _drivePanel = PrototypeUi.Rect("Drive", _root, Vector2.zero, Vector2.one);
            _objective = PrototypeUi.Label(_drivePanel, "", new Vector2(.02f, .88f), new Vector2(.70f, .99f), 20);
            _objective.alignment = TextAnchor.UpperLeft;
            _status = PrototypeUi.Label(_drivePanel, "", new Vector2(.02f, .66f), new Vector2(.45f, .88f), 16);
            _status.alignment = TextAnchor.UpperLeft;
            _toast = PrototypeUi.Label(_drivePanel, "", new Vector2(.25f, .56f), new Vector2(.75f, .66f), 20);
            // Phase I3: the wildlife sighting chip. One quiet line in the upper right for two seconds when a
            // species is seen for the first time on a visit — never a marker, never a pause, never in the way of
            // the road. Invisible (alpha 0) the rest of the time.
            _sightingChip = PrototypeUi.Label(_drivePanel, string.Empty,
                new Vector2(.52f, .615f), new Vector2(.98f, .675f), 15);
            _sightingChip.alignment = TextAnchor.MiddleRight;
            _sightingChip.color = new Color(1f, 1f, 1f, 0f);
            // Phase F4: the live "At Risk" haul. Hidden until there is something on the line.
            _riskLabel = PrototypeUi.Label(_drivePanel, "", new Vector2(.02f, .44f), new Vector2(.48f, .51f), 18);
            _riskLabel.gameObject.SetActive(false);
            _prompt = PrototypeUi.Label(_drivePanel, "", new Vector2(.25f, .27f), new Vector2(.75f, .36f), 20);
            _pauseButton = PrototypeUi.Button(_drivePanel, Loc.Get("hud.pause", "Pause"), new Vector2(.84f, .89f), new Vector2(.98f, .98f));
            _pauseButton.onClick.AddListener(() => SetPaused(!_paused));
            _rightStack.Add((RectTransform)_pauseButton.transform);
            _rescueButton = PrototypeUi.Button(_drivePanel, "Rescue", new Vector2(.84f, .79f), new Vector2(.98f, .88f));
            _rescueButton.onClick.AddListener(OnRescue);
            _rightStack.Add((RectTransform)_rescueButton.transform);

            // Phase H2: the camera toggle. Anchors come from HudLayoutRules so the button stays inside the safe
            // area on a notched phone, and the label is localized per mode (hud.camera.*).
            _cameraButton = PrototypeUi.Button(_drivePanel, CameraLabel(_chaseCamera != null ? _chaseCamera.mode : CameraMode.ChaseDynamic),
                new Vector2(HudLayoutRules.CameraToggleMinX, HudLayoutRules.CameraToggleMinY),
                new Vector2(HudLayoutRules.CameraToggleMaxX, HudLayoutRules.CameraToggleMaxY));
            _cameraButton.onClick.AddListener(CycleCameraMode);
            _rightStack.Add((RectTransform)_cameraButton.transform);

            // Phase H3: the horn button, directly under the camera toggle (HudLayoutRules places both in the safe area).
            _hornButton = PrototypeUi.Button(_drivePanel, Loc.Get("hud.horn", "Horn"),
                new Vector2(HudLayoutRules.HornToggleMinX, HudLayoutRules.HornToggleMinY),
                new Vector2(HudLayoutRules.HornToggleMaxX, HudLayoutRules.HornToggleMaxY));
            _hornButton.onClick.AddListener(SoundHorn);
            _rightStack.Add((RectTransform)_hornButton.transform);
            _suppliesButton = PrototypeUi.Button(_drivePanel, "Supplies", new Vector2(.02f, .56f), new Vector2(.16f, .64f));
            _leftStack.Add((RectTransform)_suppliesButton.transform);
            _suppliesButton.onClick.AddListener(() =>
            {
                _armedSupply = _supplyMessage = string.Empty;
                ShowSupplies();
            });

            // Phase E3: the journal button and the radio banner. Both are labelled through the
            // accessibility catalog, and the banner never blocks driving (it is a tap target only).
            _journalButton = PrototypeUi.Button(_drivePanel, Loc.Get("hud.journal", "Journal"),
                new Vector2(.02f, .29f), new Vector2(.16f, .37f));
            AccessibleControl.Apply(_journalButton, "hud.journal", _drivePanel.GetComponentInParent<Canvas>());
            _journalButton.onClick.AddListener(ShowJournal);
            _leftStack.Add((RectTransform)_journalButton.transform);

            _eventButton = PrototypeUi.Button(_drivePanel, Loc.Get("hud.event.winch", "Winch obstacle"),
                new Vector2(.02f, .20f), new Vector2(.16f, .28f));
            AccessibleControl.Apply(_eventButton, "hud.event", _drivePanel.GetComponentInParent<Canvas>());
            _eventButton.onClick.AddListener(OnEventButton);
            _leftStack.Add((RectTransform)_eventButton.transform);
            _eventLabel = _eventButton.GetComponentInChildren<Text>(true);
            _eventButton.gameObject.SetActive(false);

            _trialButton = PrototypeUi.Button(_drivePanel, Loc.Get("hud.trial", "Start trial"),
                new Vector2(.80f, .29f), new Vector2(.98f, .43f));
            AccessibleControl.Apply(_trialButton, "hud.trial", _drivePanel.GetComponentInParent<Canvas>());
            _trialButton.onClick.AddListener(OnTrialButton);
            _rightStack.Add((RectTransform)_trialButton.transform);
            _trialButton.gameObject.SetActive(false);

            _radioPanel = PrototypeUi.Rect("Radio", _drivePanel, new Vector2(.18f, .40f), new Vector2(.82f, .52f));
            var radioBackground = _radioPanel.gameObject.AddComponent<Image>();
            radioBackground.color = BannerColor();
            var radioDismiss = _radioPanel.gameObject.AddComponent<Button>();
            radioDismiss.targetGraphic = radioBackground;
            radioDismiss.onClick.AddListener(HideRadioBanner);
            AccessibleControl.Apply(radioDismiss, "hud.radio", _drivePanel.GetComponentInParent<Canvas>());
            _radioTitle = PrototypeUi.Label(_radioPanel, string.Empty, new Vector2(.03f, .56f), new Vector2(.97f, .98f), UiFont(18));
            _radioText = PrototypeUi.Label(_radioPanel, string.Empty, new Vector2(.03f, .04f), new Vector2(.97f, .56f), UiFont(16));
            _radioPanel.gameObject.SetActive(false);

            _winchButton = PrototypeUi.Button(_drivePanel, "Winch", new Vector2(.02f, .47f), new Vector2(.16f, .55f));
            var winchButton = _winchButton;
            _leftStack.Add((RectTransform)winchButton.transform);
            AccessibleControl.Apply(winchButton, "hud.interact", _drivePanel.GetComponentInParent<Canvas>());
            winchButton.onClick.AddListener(() =>
            {
                if (vehicle.Winch == null) return;
                if (vehicle.Winch.State == WinchState.Attached || vehicle.Winch.State == WinchState.OverloadPaused)
                {
                    vehicle.DetachWinch();
                    Caption(Loc.Get("caption.winch.detached", "Winch released"));
                }
                else if (!vehicle.EngageWinchAim(out var aimReason) || !vehicle.AttachSelectedWinchAnchor(out aimReason))
                {
                    _toasts.Enqueue($"Winch unavailable: {aimReason}");
                }
                else
                {
                    Caption(Loc.Get("caption.winch.attached", "Winch attached"));
                }
            });
            _reelButton = PrototypeUi.Button(_drivePanel, "Reel", new Vector2(.02f, .38f), new Vector2(.16f, .46f));
            var reelButton = _reelButton;
            _leftStack.Add((RectTransform)reelButton.transform);
            reelButton.navigation = new Navigation { mode = Navigation.Mode.None };
            var reelHold = reelButton.gameObject.AddComponent<TouchHoldButton>();
            reelHold.Changed += value => vehicle.SetWinchReelHeld(!_paused && value);

            _interactButton = PrototypeUi.Button(_drivePanel, Loc.Get("hud.interact.hold", "HOLD\nINTERACT"),
                new Vector2(.42f, .14f), new Vector2(.58f, .26f));
            _interactButton.navigation = new Navigation { mode = Navigation.Mode.None };
            // ISS-033: every interactive control carries a localized label and the 48 dp floor.
            AccessibleControl.Apply(_interactButton, "hud.interact", _drivePanel.GetComponentInParent<Canvas>());
            var interactHold = _interactButton.gameObject.AddComponent<TouchHoldButton>();
            interactHold.Changed += value => _interactTouch = value && !_paused;

            // Phase F1: the three drivetrain switches, one tap each, with the 48 dp floor, on the right
            // edge where the thumb already is when the rig is stuck. The label carries the state.
            _awdButton = DrivetrainPill("awd", .84f, .68f, .98f, .76f, vehicle.ToggleAwd);
            _awdLabel = _awdButton.GetComponentInChildren<Text>(true);
            _rightStack.Add((RectTransform)_awdButton.transform);
            _lowButton = DrivetrainPill("low", .84f, .60f, .98f, .68f, vehicle.ToggleLowGear);
            _lowLabel = _lowButton.GetComponentInChildren<Text>(true);
            _rightStack.Add((RectTransform)_lowButton.transform);
            _diffButton = DrivetrainPill("diff", .84f, .52f, .98f, .60f, vehicle.ToggleDiffLock);
            _diffLabel = _diffButton.GetComponentInChildren<Text>(true);
            _rightStack.Add((RectTransform)_diffButton.transform);

            // Phase H4: the touch drive controls live in their own full-stretch container, so a desktop build
            // can hide the thumb pads without hiding the objective, status, minimap or toasts that share the
            // same panel.
            _touchPads = PrototypeUi.Rect("TouchPads", _drivePanel, Vector2.zero, Vector2.one);

            ApplyTouchDriveVisibility();

            _steerLeft = Hold("LEFT", new Vector2(.02f, .04f), new Vector2(.18f, .24f), value => _left = value);
            _steerRight = Hold("RIGHT", new Vector2(.20f, .04f), new Vector2(.36f, .24f), value => _right = value);

            // Phase I1: the dynamic HUD — the collapsible objective pill, the climate micro-badge, the
            // bottom-centre telemetry strip, the context pills and the thumb-reachable tools drawer. Built after
            // the legacy controls so it sits above them, and placed by the same safe-area rules.
            BuildDynamicHud();

            // KI-037 Part B: the HUD was authored against 16:9 with fixed anchors. Place every text box and both
            // control stacks from the safe-area rules instead, so a 20:9 phone with a notch cannot fold the status
            // block over the journal buttons. Text keeps its authored size: only CanvasScaler scales it.
            ApplyHudLayout(force: true);

            // Phase F2: the virtual-wheel pad occupies the same thumb zone as the two buttons and is only
            // shown when the player picked that mode.
            var padRect = PrototypeUi.Rect("SteerWheel", TouchPads, new Vector2(.02f, .04f), new Vector2(.36f, .24f));
            _wheelPadRect = padRect;
            var padImage = padRect.gameObject.AddComponent<Image>();
            padImage.color = new Color(UiThemeRules.InkR, UiThemeRules.InkG, UiThemeRules.InkB, .10f);
            padImage.raycastTarget = true;
            var fillRect = PrototypeUi.Rect("Fill", padRect, new Vector2(.5f, 0f), new Vector2(.5f, 1f));
            var fillImage = fillRect.gameObject.AddComponent<Image>();
            fillImage.color = new Color(1f, 1f, 1f, .22f);
            fillImage.raycastTarget = false;
            _wheelPad = padRect.gameObject.AddComponent<VirtualWheelSteerPad>();
            _wheelPad.zone = padRect;
            _wheelPad.fill = fillImage;
            _wheelPad.backdrop = padImage;
            padRect.gameObject.SetActive(false);

            // Cruise sits between the steering thumb and the brake, and is the only control that holds a
            // throttle the player is not touching — so it announces its own state.
            _cruiseButton = PrototypeUi.Button(TouchPads, Loc.Format("hud.cruise", "Cruise: {0}", OnOff(false)),
                new Vector2(.38f, .04f), new Vector2(.62f, .12f));
            AccessibleControl.Apply(_cruiseButton, "hud.cruise", _drivePanel.GetComponentInParent<Canvas>());
            _cruiseButton.onClick.AddListener(ToggleCruise);
            _cruiseLabel = _cruiseButton.GetComponentInChildren<Text>(true);
            if (_cruiseLabel != null) _cruiseText = _cruiseLabel.text;
            // Hotfix, Bug 7: the pedals no longer cut out when a thumb drifts a centimetre off the rectangle.
            // Pointer-up, disable, pause and focus loss still release them immediately (QA Case 15).
            _brakeButton = Hold("BRAKE", new Vector2(.64f, .04f), new Vector2(.80f, .24f),
                value => _brake = value, releaseOnPointerExit: false);
            _gasButton = Hold("GAS", new Vector2(.82f, .04f), new Vector2(.98f, .24f),
                value => _gas = value, releaseOnPointerExit: false);

            // BUG 4: one clean HUD. Every legacy widget that duplicated or collided with the Phase I1 layer is
            // hidden here — in one place, so the next control cannot quietly reappear on top of another one.
            ApplyCleanHud();
        }

        /// <summary>
        /// BUG 4: hide the legacy widget stack the phone playtest caught drawing *underneath* the clean HUD.
        ///
        /// The reported collisions were "19°C · Clear" over "Pause", "MAP (M)" over "Camera: Chase", "Tools" over
        /// "TRIAL" and "HOLD INTERACT" over the truck and the bottom bar. Every one of them came from this stack:
        /// the status text wall, the supplies/journal/rescue/camera/horn/trial buttons, the AWD/LOW/DIFF pills, the
        /// minimap and the winch/reel pair — all still mounted at their authored 16:9 anchors under a HUD that
        /// re-placed itself from the safe area. Controls that still earn their place are *moved*, not deleted:
        /// AWD, LOW, DIFF, Rescue, Winch, Reel and the two context buttons (winch event, trial) become the left edge
        /// column, the compass ribbon gets the top-centre band, and Camera/Horn/Cruise/Photo/Journal/Map/Settings/
        /// Pause/Supplies live in the tools drawer.
        /// The signal sources the HUD reads (the winch event, the at-risk line) keep their objects alive but draw
        /// nothing, so their logic is untouched.
        /// </summary>
        void ApplyCleanHud()
        {
            // Gone entirely: controls that the clean HUD reproduces better.
            HideChrome(_cameraButton);      // drawer: Camera
            HideChrome(_hornButton);        // drawer: Horn
            HideChrome(_cruiseButton);      // drawer: Cruise
            HideChrome(_journalButton);     // drawer: Journal
            HideChrome(_suppliesButton);    // drawer: Supplies
            if (_minimap != null) _minimap.gameObject.SetActive(false);   // MAP opens the full overlay

            // The left edge column, top to bottom. The event and trial buttons keep their own SetActive logic (they
            // appear only when the world offers one); the reel control is context-only while a winch is attached.
            AddToStrip(_eventButton);
            AddToStrip(_winchButton);
            AddToStrip(_reelButton);
            AddToStrip(_awdButton);
            AddToStrip(_lowButton);
            AddToStrip(_diffButton);
            AddToStrip(_rescueButton);
            // The trial button keeps its own context logic (it appears only while a trial is in range), so it is
            // placed in the column rather than hidden: a timed run you cannot start is a lost activity.
            AddToStrip(_trialButton);

            // Top-right MAP: the overlay's own button, with a clear gap to Pause.
            _mapButton = PrototypeUi.Button(_drivePanel, Loc.Get("hud.map.short", "MAP"),
                new Vector2(.865f, .895f), new Vector2(.985f, .975f));
            _mapButton.navigation = new Navigation { mode = Navigation.Mode.None };
            AccessibleControl.Apply(_mapButton, "hud.map", _drivePanel.GetComponentInParent<Canvas>());
            _mapButton.onClick.AddListener(ToggleMinimap);

            // The running note is a single centred line now, not a five-line block against the left edge.
            if (_status != null) _status.alignment = TextAnchor.MiddleCenter;

            // The legacy stacks are placed by HudLayoutRules; nothing in the clean HUD uses them, and leaving
            // members in them would let the old placement rules move a live control back under the new HUD.
            _leftStack.Clear();
            _rightStack.Clear();
            _fadingChrome.Clear();
        }

        /// <summary>
        /// BUG 4: the reel control is context-only. A "Reel" button that does nothing (because no winch is
        /// attached) is one more box on the screen for no reason, so it is on screen exactly while the winch is
        /// paying out. The attach control itself stays: it is the only way to hook an anchor.
        /// </summary>
        void RefreshWinchControls()
        {
            if (_reelButton == null || vehicle == null || vehicle.Winch == null) return;
            var state = vehicle.Winch.State;
            bool attached = state == WinchState.Attached || state == WinchState.OverloadPaused;
            if (_reelButton.gameObject.activeSelf != attached) _reelButton.gameObject.SetActive(attached);
        }

        /// <summary>Hides a widget's GameObject without touching the logic that drives it.</summary>
        static void HideChrome(Component target)
        {
            if (target != null) target.gameObject.SetActive(false);
        }

        /// <summary>Adds one legacy control to the left edge column (BUG 4).</summary>
        void AddToStrip(Component control)
        {
            if (control == null) return;
            var rect = control.transform as RectTransform;
            if (rect == null) return;
            if (!_leftStrip.Contains(rect)) _leftStrip.Add(rect);
        }

        /// <summary>
        /// Phase H4: is the player forcing the touch pads on/off? -1 (the default) means "follow the build":
        /// on for a phone, off for a desktop. Stored in PlayerPrefs, not the save file, so the save format is
        /// identical on both platforms.
        /// </summary>
        public int TouchDriveOverride => PlayerPrefs.GetInt(TouchDrivePrefKey, -1);

        bool TouchDriveWanted => PlatformRealismProfile.TouchControlsVisible(
            TouchDriveOverride < 0 ? (bool?)null : TouchDriveOverride != 0);

        /// <summary>
        /// Shows or hides the thumb pads. Hiding releases every held pad first: a hidden button cannot receive
        /// the pointer-up that would otherwise leave the throttle latched. Keyboard and gamepad input never go
        /// through these controls, so a desktop keeps driving with WASD/gamepad while the pads are hidden.
        /// </summary>
        public void ApplyTouchDriveVisibility()
        {
            bool show = TouchDriveWanted;
            if (!show && _touchPads != null)
            {
                foreach (var hold in _touchPads.GetComponentsInChildren<TouchHoldButton>(true)) hold.Release();
                _left = _right = _gas = _brake = false;
                input.SetTouchSteer(0f);
                input.SetTouchPedal(0f, 0f);
            }
            if (_touchPads != null) _touchPads.gameObject.SetActive(show);
            if (_touchToggle != null)
                _touchToggle.GetComponentInChildren<Text>(true).text = TouchDriveLabel();
            RefreshKeyHints(show);
        }

        /// <summary>
        /// Phase I5: with the thumb pads hidden, a desktop gets a single quiet line above the context pills, in
        /// secondary ink so it never competes with the road. Its box comes from
        /// <see cref="DynamicHudRules.Layout"/> like every other HUD element — the fixed fractions it used before
        /// put it underneath the telemetry strip on a phone-shaped window (BUG 4). Built lazily, so a phone that
        /// never hides the pads never pays for it.
        /// </summary>
        void RefreshKeyHints(bool touchVisible)
        {
            bool wanted = !touchVisible && UiThemeRules.HintVisible(_paused, _overlay != null);
            if (_keyHints == null)
            {
                if (!wanted) return;
                var slab = PrototypeUi.Panel(_drivePanel, "Key Hints",
                    new Vector2(UiThemeRules.HintBandMinX, UiThemeRules.HintBandMinY),
                    new Vector2(UiThemeRules.HintBandMaxX, UiThemeRules.HintBandMaxY));
                _keyHintsSlab = slab;
                _keyHints = PrototypeUi.Label(slab, string.Empty, new Vector2(.03f, 0f), new Vector2(.97f, 1f), 16,
                    UiTone.Muted);
                _keyHints.alignment = TextAnchor.MiddleCenter;
                _keyHints.text = Loc.Get("hud.hints.desktop",
                    "WASD drive · Space handbrake · C camera · M map · Esc pause");
                _hintsVisible = true;
                // Placed from the frame the moment it exists, or it would sit at its authored fractions until the
                // next resize — the exact failure BUG 4 is about.
                ApplyDynamicHudLayout();
                return;
            }
            if (_keyHints.text.Length == 0)
                _keyHints.text = Loc.Get("hud.hints.desktop",
                    "WASD drive · Space handbrake · C camera · M map · Esc pause");
            if (_hintsVisible == wanted) return;
            _hintsVisible = wanted;
            _keyHints.transform.parent.gameObject.SetActive(wanted);
        }

        string TouchDriveLabel() =>
            Loc.Format("settings.touch", "Touch controls: {0}", OnOff(TouchDriveWanted));

        /// <summary>Cycles the override: platform default → forced on → forced off → platform default.</summary>
        void CycleTouchDrive()
        {
            int now = TouchDriveOverride;
            int next = now < 0 ? 1 : (now != 0 ? 0 : -1);
            PlayerPrefs.SetInt(TouchDrivePrefKey, next);
            PlayerPrefs.Save();
            ApplyTouchDriveVisibility();
        }

        /// <summary>
        /// The touch drive container, created lazily so <see cref="Hold"/> can be used before the HUD build
        /// assigns it (the pads and the wheel both live here).
        /// </summary>
        RectTransform TouchPads
        {
            get
            {
                if (_touchPads == null && _drivePanel != null)
                    _touchPads = PrototypeUi.Rect("TouchPads", _drivePanel, Vector2.zero, Vector2.one);
                return _touchPads != null ? _touchPads : _drivePanel;
            }
        }

        Button Hold(string label, Vector2 min, Vector2 max, Action<bool> assign,
            bool releaseOnPointerExit = true)
        {
            var button = PrototypeUi.Button(TouchPads, label, min, max);
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            var hold = button.gameObject.AddComponent<TouchHoldButton>();
            hold.releaseOnPointerExit = releaseOnPointerExit;
            // Phase I5: the pad itself is the feedback — it shrinks to 96 % and lifts while the thumb holds it.
            hold.pressGraphic = button.targetGraphic;
            hold.Changed += value =>
            {
                assign(!_paused && value);
                input.SetTouchSteer((_right ? 1f : 0f) - (_left ? 1f : 0f));
                input.SetTouchPedal(_gas ? 1f : 0f, _brake ? 1f : 0f);
            };
            return button;
        }

        Button DrivetrainPill(string id, float x0, float y0, float x1, float y1, Action onClick)
        {
            var pill = PrototypeUi.Button(_drivePanel, Loc.Get("hud.drivetrain." + id, id.ToUpperInvariant()),
                new Vector2(x0, y0), new Vector2(x1, y1));
            AccessibleControl.Apply(pill, "hud.drivetrain." + id, _drivePanel.GetComponentInParent<Canvas>());
            pill.onClick.AddListener(() =>
            {
                onClick();
                RefreshDrivetrainButtons();
            });
            return pill;
        }

        /// <summary>
        /// Relabels the three switches and greys out the ones the rig cannot engage yet (a low gear and a
        /// locked diff are researched parts, §11.2). Cheap enough to call at the HUD rate: three string
        /// compares, and no allocation at all when nothing moved.
        /// </summary>
        void RefreshDrivetrainButtons()
        {
            if (_awdButton == null || vehicle == null) return;
            var state = vehicle.Drivetrain;
            SetPill(_awdLabel, ref _awdText, Loc.Format("hud.drivetrain.awd", "4H: {0}", OnOff(state.Awd)));
            SetPill(_lowLabel, ref _lowText, Loc.Format("hud.drivetrain.low", "4L: {0}", OnOff(state.LowGear)));
            SetPill(_diffLabel, ref _diffText, Loc.Format("hud.drivetrain.diff", "DIFF: {0}", OnOff(state.DiffLock)));

            var stats = vehicle.ResolvedStats();
            bool lowPossible = DrivetrainModeRules.CanEngageLowGear(stats);
            bool diffPossible = DrivetrainModeRules.CanEngageDiffLock(stats, vehicle.AutoDrivetrainAssist);
            if (_lowButton.interactable != lowPossible) _lowButton.interactable = lowPossible;
            bool diffEnabled = diffPossible && (state.Awd || state.LowGear);
            if (_diffButton.interactable != diffEnabled) _diffButton.interactable = diffEnabled;
        }

        static void SetPill(Text label, ref string cache, string text)
        {
            if (label == null || cache == text) return;
            cache = text;
            label.text = text;
        }

        /// <summary>Pushes the persisted drivetrain preferences into the rig and the camera (§F1).</summary>
        void ApplyDrivetrainSettings()
        {
            if (_session?.Settings == null || vehicle == null) return;
            vehicle.AutoDrivetrainAssist = _session.Settings.autoDrivetrain;
            if (_chaseCamera != null) _chaseCamera.reducedCameraMotion = _session.Settings.reducedCameraMotion;
            RefreshDrivetrainButtons();
        }

        /// <summary>
        /// Rate-limited haptics (§F1). Only cues the game can actually justify are wired: a landing thud,
        /// a loaded winch line, water or mud climbing toward the intake, and the two campaign milestones
        /// the notice stream reports. All of it is gated on the player's setting, and none of it fires
        /// while paused, in an overlay or in photo mode.
        /// </summary>
        void TickHaptics()
        {
            if (_session?.Settings == null || !_session.Settings.hapticsEnabled || vehicle == null) return;
            if (_paused || _overlay != null || _mapView != null || (_chaseCamera != null && _chaseCamera.PhotoMode)) return;

            float now = Time.unscaledTime;

            // Landing: the frame the chassis stops falling.
            var body = _vehicleBody;
            if (body != null)
            {
                float vertical = body.linearVelocity.y;
                float drop = _lastVerticalSpeed - vertical;
                if (drop > 1.5f && _lastVerticalSpeed < -1.0f &&
                    HapticCueRules.TryFire(HapticCue.SuspensionImpact, now, ref _impactCueAt))
                {
                    MobileHapticsAdapter.Pulse(HapticCue.SuspensionImpact,
                        HapticCueRules.Amplitude(HapticCue.SuspensionImpact),
                        HapticCueRules.PulseMilliseconds(HapticCue.SuspensionImpact));
                }
                _lastVerticalSpeed = vertical;
            }

            // Winch: a ratchet tick while the line is actually loaded.
            if (vehicle.WinchTension01 > 0.05f &&
                HapticCueRules.TryFire(HapticCue.WinchTick, now, ref _winchCueAt))
            {
                MobileHapticsAdapter.Pulse(HapticCue.WinchTick,
                    HapticCueRules.Amplitude(HapticCue.WinchTick),
                    HapticCueRules.PulseMilliseconds(HapticCue.WinchTick));
            }

            // Hazard: water or mud climbing toward the intake (§5.5).
            float wading = vehicle.SafeWadingDepthM;
            bool hazard = (wading > 0f && vehicle.WaterDepthMeters > 0.75f * wading) ||
                          vehicle.MudDepthMeters > 0.45f;
            if (hazard && HapticCueRules.TryFire(HapticCue.HazardWarning, now, ref _hazardCueAt))
            {
                MobileHapticsAdapter.Pulse(HapticCue.HazardWarning,
                    HapticCueRules.Amplitude(HapticCue.HazardWarning),
                    HapticCueRules.PulseMilliseconds(HapticCue.HazardWarning));
            }
        }

        /// <summary>Discovery cues ride the notice stream the HUD already drains, so no second poll exists.</summary>
        void HapticForNotice(CampaignNoticeKind kind)
        {
            if (_session?.Settings == null || !_session.Settings.hapticsEnabled) return;
            HapticCue cue;
            if (kind == CampaignNoticeKind.LandmarkDiscovered) cue = HapticCue.LandmarkDiscovered;
            else if (kind == CampaignNoticeKind.RelayActivated) cue = HapticCue.RelayActivated;
            else return;
            if (cue == HapticCue.LandmarkDiscovered)
            {
                if (!HapticCueRules.TryFire(cue, Time.unscaledTime, ref _landmarkCueAt)) return;
            }
            else if (!HapticCueRules.TryFire(cue, Time.unscaledTime, ref _relayCueAt)) return;
            MobileHapticsAdapter.Pulse(cue, HapticCueRules.Amplitude(cue), HapticCueRules.PulseMilliseconds(cue));
        }

        // ------------------------------------------------------------------ UX: steering, cruise, hints

        SteeringMode CurrentSteeringMode =>
            SteeringInputRules.TryParse(_session?.Settings?.steeringMode, out var mode) ? mode : SteeringMode.Buttons;

        /// <summary>
        /// Applies the persisted steering mode (Phase F2). Buttons keep the original held HUD controls; the
        /// wheel swaps them for a drag pad; tilt hands the accelerometer to the input router, which already
        /// falls back to buttons on a device without one.
        /// </summary>
        void ApplySteeringMode()
        {
            if (input == null) return;
            var mode = CurrentSteeringMode;
            input.tiltSteeringEnabled = mode == SteeringMode.Tilt;
            if (_wheelPad != null) _wheelPad.SetVisible(mode == SteeringMode.Wheel);
            if (_steerLeft != null) _steerLeft.gameObject.SetActive(mode == SteeringMode.Buttons);
            if (_steerRight != null) _steerRight.gameObject.SetActive(mode == SteeringMode.Buttons);
            if (mode != SteeringMode.Wheel && _wheelPad != null) _wheelPad.ResetPad();
        }

        /// <summary>
        /// Cruise (§F2): holds a partial throttle so a long climb does not need a thumb clamped on the gas.
        /// It cancels the moment the player disagrees — brake, pause, a water stall, or the rig stopping.
        /// </summary>
        void TickCruise(in InputRouter.DriveCommand command, bool waterStall)
        {
            if (_cruise && SteeringInputRules.CruiseShouldCancel(
                    command.Brake > 0.05f, _paused || _overlay != null || _mapView != null, waterStall,
                    vehicle.SpeedMetersPerSecond))
            {
                SetCruise(false);
            }
        }

        void SetCruise(bool engaged)
        {
            if (_cruise == engaged) return;
            _cruise = engaged;
            string text = Loc.Format("hud.cruise", "Cruise: {0}", OnOff(engaged));
            if (_cruiseLabel != null && _cruiseText != text)
            {
                _cruiseText = text;
                _cruiseLabel.text = text;
            }
        }

        void ToggleCruise()
        {
            SetCruise(!_cruise);
        }

        /// <summary>
        /// The onboarding flow, ticked twice a second: one line, once, the first time the player meets the
        /// moment. Nothing here pauses the game or blocks a control.
        /// </summary>
        void TickOnboarding(float deltaSeconds)
        {
            if (_session?.Settings == null || vehicle == null) return;
            _onboardingMetres += vehicle.SpeedMetersPerSecond * deltaSeconds;
            if (Time.unscaledTime < _nextOnboardingCheck) return;
            _nextOnboardingCheck = Time.unscaledTime + 0.5f;

            var signals = new OnboardingSignals
            {
                MetresDriven = _onboardingMetres,
                HasRevealedMap = _onboardingOpenedMap,
                HasMetLooseGround = vehicle.MudDepthMeters > 0.1f ||
                                    DrivetrainModeRules.IsLooseGround(vehicle.CurrentSurface),
                HasBeenStuck = vehicle.BoggedSeconds >= DrivetrainModeRules.AutoEngageSeconds,
                FuelFraction = _hud != null ? _hud.FuelFraction : 1f,
                EscrowedSalvage = _session.Economy.EscrowedSalvage,
                IsVeteranSave = _session.IsVeteranSave
            };
            if (!_onboarding.TryAdvance(signals, out var hint)) return;
            _session.MarkOnboardingHintSeen(hint);
            string text = HintText(hint);
            _toasts.Enqueue(text);
            // A hint is speech, so it rides the same caption channel a subtitles reader uses.
            Caption(text);
        }

        /// <summary>
        /// Phase F3: the guided first run, ticked twice a second like the hints. The hints teach a control at
        /// the moment a player meets it; this teaches the order — drive, map, drivetrain, winch, bank, turn
        /// in — and shows the current step in the HUD until all six are behind them.
        ///
        /// Nothing is gated: a step completes because the world proves it happened, so a player who winches
        /// before touching the map simply sees the map step disappear.
        /// </summary>
        void TickTutorial()
        {
            if (_session == null || vehicle == null) return;
            if (!_session.TutorialInProgress) return;
            if (Time.unscaledTime < _nextTutorialCheck) return;
            _nextTutorialCheck = Time.unscaledTime + 0.5f;

            // The winch is the one signal that is not a state: attaching and releasing it is the lesson, so
            // it is latched rather than read live.
            if (vehicle.Winch != null && vehicle.Winch.State == WinchState.Attached) _tutorialWinched = true;

            var signals = new TutorialSignals
            {
                MetresDriven = _onboardingMetres,
                OpenedMap = _onboardingOpenedMap,
                EngagedAllWheelOrLowRange = vehicle.Drivetrain.Awd || vehicle.Drivetrain.LowGear,
                AttachedWinch = _tutorialWinched,
                BankedSalvage = _session.Economy.BankedSalvage,
                CompletedMissions = _session.Missions.CompletedCodeSet.Count,
                TutorialActive = _session.TutorialActive
            };

            int before = _session.TutorialStepsCompleted;
            int after = _session.AdvanceTutorial(signals);
            if (after <= before) return;
            string line = TutorialPlan.ProgressLabel(after);
            _toasts.Enqueue(line);
            // The step is instruction, so it rides the caption channel an accessibility reader listens to.
            Caption(line);
        }

        /// <summary>
        /// One line per hint. The keys are spelled out literally here on purpose: the localization linter
        /// only credits a key it can see at the call site, and a hint that silently falls back to English is
        /// exactly the kind of bug that never shows up in testing.
        /// </summary>
        static string HintText(OnboardingHint hint)
        {
            switch (hint)
            {
                case OnboardingHint.FirstDrive:
                    return Loc.Get("hint.first_drive", "Drive toward the ridge marker to start mapping.");
                case OnboardingHint.MapReveal:
                    return Loc.Get("hint.map_reveal", "New ground is appearing on your map — open it any time.");
                case OnboardingHint.Drivetrain:
                    return Loc.Get("hint.drivetrain", "Loose ground: try 4H, or 4L on a climb.");
                case OnboardingHint.Winch:
                    return Loc.Get("hint.winch", "Stuck? A winch anchor within reach will pull you out.");
                case OnboardingHint.FuelCamp:
                    return Loc.Get("hint.fuel_camp", "Fuel is low — a camp or garage can top you up.");
                default:
                    return Loc.Get("hint.bank_salvage", "Loose Salvage is at risk until you bank it.");
            }
        }

        /// <summary>
        /// Rebuilds the compass from the map's own marker set, so the ribbon can never disagree with the map
        /// about where anything is (§13.2). Six times a second is plenty for a bearing strip.
        /// </summary>
        void TickCompass()
        {
            if (_compass == null || _mapPresenter == null || vehicle == null) return;
            if (Time.unscaledTime < _nextCompassRefresh) return;
            _nextCompassRefresh = Time.unscaledTime + CompassRibbonView.RefreshIntervalSeconds;

            _compassCandidates.Clear();
            var markers = _mapPresenter.Map.Markers;
            for (int i = 0; i < markers.Count; i++)
            {
                var marker = markers[i];
                CompassTargetKind kind;
                switch (marker.Kind)
                {
                    case MapMarkerKind.Objective:
                    case MapMarkerKind.ObjectiveArea:
                        kind = CompassTargetKind.Objective;
                        break;
                    case MapMarkerKind.Waypoint:
                        kind = CompassTargetKind.Waypoint;
                        break;
                    case MapMarkerKind.Relay:
                        kind = CompassTargetKind.Relay;
                        break;
                    case MapMarkerKind.FieldEvent:
                        kind = CompassTargetKind.FieldEvent;
                        break;
                    default:
                        continue;
                }
                _compassCandidates.Add(new CompassCandidate(kind, marker.Label, marker.X, marker.Z));
            }

            var t = vehicle.transform;
            // Unity yaw is clockwise from +Z, which is exactly the compass convention used here.
            _compass.Refresh(t.eulerAngles.y, t.position.x, t.position.z, _compassCandidates);
            bool show = !_paused && _overlay == null && _mapView == null && _session.Expedition.IsActive;
            _compass.SetVisible(show);
            _compass.SetHighContrast(_session.Settings.highContrast);
            // Phase I6: the accessibility switch reaches the frosted UI too. Pages are rebuilt on every change, so
            // setting it here is enough; nothing is re-laid-out mid-frame.
            UiTheme.HighContrast = _session.Settings.highContrast;
        }

        /// <summary>Edge warnings for fuel, water and chassis damage (§F2).</summary>
        void TickEdgeWarnings()
        {
            if (_edges == null || vehicle == null) return;
            float fuel = _hud != null ? _hud.FuelFraction : 1f;
            float condition = Mathf.Min(vehicle.Damage.EngineCondition, vehicle.Damage.BodyCondition);
            var kind = DiegeticWarningRules.Strongest(fuel, vehicle.WaterDepthMeters, vehicle.SafeWadingDepthM, condition);
            float severity = DiegeticWarningRules.Severity(kind, fuel, vehicle.WaterDepthMeters,
                vehicle.SafeWadingDepthM, condition);
            bool suppressed = _paused || _overlay != null || _mapView != null ||
                              (_chaseCamera != null && _chaseCamera.PhotoMode);
            _edges.Apply(suppressed ? EdgeWarning.None : kind, severity, Time.unscaledTime,
                _session.Settings.reducedCameraMotion);
        }

        void ShowDrive()
        {
            CloseOverlay();
            _drivePanel.gameObject.SetActive(true);
            _field.ResetForExpedition();
        }

        void OnRescue()
        {
            if (!_session.Expedition.IsActive) return;
            if (!_rescueArmed)
            {
                _rescueArmed = true;
                _rescueButton.GetComponentInChildren<Text>().text = _session.RescueLossApplies ? "Confirm\n(−25% loose)" : "Confirm\n(free)";
                return;
            }
            _rescueArmed = false;
            _rescueButton.GetComponentInChildren<Text>().text = "Rescue";
            var summary = _session.FullRescue();
            if (summary.Success) ShowSummary(summary);
            else _toasts.Enqueue(SummaryText.Describe(summary, _session));
        }

        void OnSuspend()
        {
            if (_mapView != null) _mapView.Close();
            SetPaused(true);
        }

        // ------------------------------------------------------------------ field supplies (§5.5, §5.6, §10.3)

        /// <summary>
        /// Supplies overlay. While it is open the field controller is not ticked and LateUpdate holds
        /// the vehicle, so "use while stopped" is reached by simply opening it. Rules and text come
        /// from <see cref="CampaignSession"/> / <see cref="SuppliesModel"/>.
        /// </summary>
        void ShowSupplies()
        {
            if (!_session.Expedition.IsActive || _paused || _mapView != null) return;
            float speed = vehicle.SpeedKph;
            bool inWater = vehicle.WaterDepthMeters > .05f;
            SuppliesModel.Build(_session, speed, inWater, _supplies);
            var overlay = OpenOverlay("Supplies");
            PrototypeUi.Label(overlay, speed > CampaignSession.SupplyMaxSpeedKph ? "Field supplies — stopping the vehicle… (Refresh)"
                : "Field supplies", new Vector2(.1f, .85f), new Vector2(.9f, .95f), 24);

            SupplyLine(overlay, _supplies.FuelCanLine, .72f);
            var fuel = PrototypeUi.Button(overlay, _armedSupply == CampaignSession.FuelCanId ? "Confirm (some wasted)" : "Use fuel can",
                new Vector2(.68f, .72f), new Vector2(.9f, .8f));
            fuel.interactable = _supplies.FuelCanUsable;
            fuel.onClick.AddListener(() =>
            {
                if (_supplies.FuelCanNeedsConfirmation && _armedSupply != CampaignSession.FuelCanId)
                {
                    _armedSupply = CampaignSession.FuelCanId; // §10.3: confirm before wasting part of a can
                    ShowSupplies();
                    return;
                }
                _armedSupply = string.Empty;
                UseSupply(_session.UseFuelCan(acceptWaste: true));
            });

            SupplyLine(overlay, _supplies.RepairLine, .60f);
            float x = .1f;
            foreach (var row in _supplies.Subsystems)
            {
                var zone = row.Zone;
                var repair = PrototypeUi.Button(overlay, $"{row.Name} {row.Condition}", new Vector2(x, .50f), new Vector2(x + .19f, .58f));
                repair.interactable = row.CanRepair;
                repair.onClick.AddListener(() => UseSupply(_session.UseRepairKit(zone, vehicle.SpeedKph, vehicle.WaterDepthMeters > .05f)));
                x += .2f;
            }

            SupplyLine(overlay, _supplies.TirePatchLine, .38f);
            var patch = PrototypeUi.Button(overlay, "Patch tire", new Vector2(.68f, .38f), new Vector2(.9f, .46f));
            patch.interactable = _supplies.TirePatchUsable;
            patch.onClick.AddListener(() => UseSupply(_session.UseTirePatch(vehicle.SpeedKph)));

            PrototypeUi.Label(overlay, _supplyMessage, new Vector2(.1f, .30f), new Vector2(.9f, .37f), 16);
            PrototypeUi.Button(overlay, "Refresh", new Vector2(.1f, .18f), new Vector2(.35f, .28f)).onClick.AddListener(ShowSupplies);
            PrototypeUi.Button(overlay, "Back to driving", new Vector2(.65f, .18f), new Vector2(.9f, .28f)).onClick.AddListener(CloseOverlay);
        }

        static void SupplyLine(RectTransform overlay, string text, float y)
        {
            var label = PrototypeUi.Label(overlay, text, new Vector2(.1f, y), new Vector2(.66f, y + .08f), 18);
            label.alignment = TextAnchor.MiddleLeft;
        }

        void UseSupply(CommandResult result)
        {
            _supplyMessage = result.Success ? "Done." : (string.IsNullOrEmpty(result.Detail) ? result.Reason.ToString() : result.Detail);
            if (result.Success)
            {
                ApplySessionToVehicle(); // the session is authoritative: push fuel/conditions back to the rig
                foreach (var notice in _session.DrainNotices()) _supplyMessage = notice.Text;
            }
            ShowSupplies();
        }

        // ------------------------------------------------------------------ map (§13.2 minimap, §13.4 map screen)

        /// <summary>Opens the full map. During an expedition it freezes the simulation (AppState MapPaused, §9).</summary>
        /// <summary>True while the player has asked for the corner minimap (BUG 5: off by default).</summary>
        bool _minimapOpen = MinimapRules.VisibleByDefault;

        /// <summary>
        /// The top row's MAP button: shows or hides the minimap. Opening it closes the tools drawer, because the two
        /// share the right-hand column and the layout proves they are never on screen together.
        /// </summary>
        void ToggleMinimap()
        {
            _minimapOpen = !_minimapOpen;
            if (_minimapOpen && _toolsDrawerOpen)
            {
                _toolsDrawerOpen = false;
                if (_toolsDrawer != null) _toolsDrawer.gameObject.SetActive(false);
            }
            if (_minimap != null) _minimap.gameObject.SetActive(_minimapOpen);
            ApplyDynamicHudLayout();
        }

        void OpenMap()
        {
            _onboardingOpenedMap = true;
            if (_mapView != null || _paused || _mapPresenter == null) return;
            _mapPausedField = _session.Expedition.IsActive && _overlay == null;
            if (_mapPausedField)
            {
                // ISS-027 / KI-031: the map's pause is the flow controller's, not an
                // ad-hoc timeScale write. Every other modal that pauses goes through the
                // same token, so nothing can leave the simulation frozen.
                _flow.PushModal(ScreenFlowController.Screen.MapOverlay, pauseSimulation: true);
                _left = _right = _gas = _brake = _interactTouch = false;
                foreach (var hold in _root.GetComponentsInChildren<TouchHoldButton>(true)) hold.Release();
                ApplyFlowPause();
            }
            _mapPresenter.RebuildMarkersNow();
            _mapView = MapOverlayView.Create(_root, _mapPresenter, _session, OnMapClosed, message => _toasts.Enqueue(message));
        }

        void OnMapClosed()
        {
            _mapView = null;
            _mapClosedFrame = Time.frameCount;
            if (!_mapPausedField) return;
            _mapPausedField = false;
            _flow.TryCancel();
            ApplyFlowPause();
        }

        /// <summary>
        /// Applies the central pause state (§2.5, ISS-027): the simulation is frozen
        /// while any screen holds a pause token, or while the player opened the pause
        /// menu. This is the only place that writes <c>Time.timeScale</c> for overlays.
        /// </summary>
        void ApplyFlowPause()
        {
            bool paused = _flow.IsSimulationPaused || _paused;
            input.SuppressInputs(paused);
            vehicle.ZeroInputsAndHold();
            Time.timeScale = paused ? 0f : 1f;
        }

        /// <summary>The §9 application state the screen flow is currently in.</summary>
        public AppState FlowAppState => _paused ? AppState.MapPaused : _flow.AppStateForCurrentScreen;

        /// <summary>True while the map overlay is holding the simulation paused.</summary>
        public bool MapPausedByFlow => _flow.IsSimulationPaused;

        public void SetPaused(bool paused)
        {
            if (!paused && _lifecycle != null && _lifecycle.IsSuspended) return; // explicit tap-to-resume only
            _paused = paused;
            RefreshKeyHints(TouchDriveWanted);
            _left = _right = _gas = _brake = _interactTouch = false;
            foreach (var hold in _root.GetComponentsInChildren<TouchHoldButton>(true)) hold.Release();
            input.SuppressInputs(paused);
            vehicle.ZeroInputsAndHold();
            Time.timeScale = paused ? 0f : 1f;
            _pauseButton.GetComponentInChildren<Text>().text = paused ? "Resume" : "Pause";
            if (paused)
            {
                _drivePanel.gameObject.SetActive(false);
                var overlay = OpenOverlay("Paused");
                PrototypeUi.Label(overlay, "Paused — the simulation is frozen; autosave continues.", new Vector2(.1f, .6f), new Vector2(.9f, .8f));
                PrototypeUi.Button(overlay, Loc.Get("hud.resume", "Resume"), new Vector2(.35f, .42f), new Vector2(.65f, .54f)).onClick.AddListener(() => SetPaused(false));
                // Phase F4: photo mode from the pause menu (it takes its own pause token and releases it).
                var photo = PrototypeUi.Button(overlay, Loc.Get("hud.photo", "Photo"), new Vector2(.35f, .30f), new Vector2(.65f, .41f));
                AccessibleControl.Apply(photo, "photo.enter", _drivePanel.GetComponentInParent<Canvas>());
                photo.onClick.AddListener(EnterPhotoMode);
                PrototypeUi.Button(overlay, "Save & quit to title", new Vector2(.35f, .17f), new Vector2(.65f, .28f)).onClick.AddListener(GoToTitle);
            }
            else
            {
                CloseOverlay();
                _drivePanel.gameObject.SetActive(true);
            }
        }

        // ------------------------------------------------------------------ UI: field events (Phase E4)

        /// <summary>
        /// Shows the field-event action button only when the rig is close enough to act — and says "winch
        /// required" instead of offering an action this rig cannot perform (KI-069).
        /// </summary>
        void RefreshEventButton()
        {
            if (_eventButton == null || _session == null) return;
            var position = vehicle.transform.position;
            var def = _session.NearestFieldEvent(position.x, position.z, out var availability);
            bool show = def != null &&
                        (availability == FieldEventAvailability.Ready || availability == FieldEventAvailability.NeedsWinch) &&
                        _session.Expedition.IsActive;
            if (_eventButton.gameObject.activeSelf != show) _eventButton.gameObject.SetActive(show);
            if (!show) return;

            string text = EventActionLabel(def, availability);
            if (_eventLabel != null && _eventLabelText != text)
            {
                _eventLabelText = text;
                _eventLabel.text = text;
            }
            _eventButton.interactable = availability == FieldEventAvailability.Ready;

            // A hazard surge is an audio warning first; a subtitles reader gets it as a caption too.
            if (availability == FieldEventAvailability.Ready && def.Type == WorldEventType.HazardSurge &&
                _lastCaptionedEventId != def.Id)
            {
                _lastCaptionedEventId = def.Id;
                Caption(Loc.Get("caption.hazard.surge", "Hazard surge warning: water is rising"));
            }
        }

        static string EventActionLabel(WorldEventDefinition def, FieldEventAvailability availability)
        {
            if (availability == FieldEventAvailability.NeedsWinch)
                return Loc.Get("hud.event.needs_winch", "Winch required");
            switch (def.Type)
            {
                case WorldEventType.WinchObstacle: return Loc.Get("hud.event.winch", "Winch obstacle");
                case WorldEventType.SupplyDrone: return Loc.Get("hud.event.drone", "Recover drone");
                case WorldEventType.HazardSurge: return Loc.Get("hud.event.surge", "Read gauge");
                default: return def.Title;
            }
        }

        /// <summary>Resolves the field event the rig is standing next to (pay-once through the ledger).</summary>
        void OnEventButton()
        {
            if (_session == null || _eventButton == null) return;
            var position = vehicle.transform.position;
            var def = _session.NearestFieldEvent(position.x, position.z, out var availability);
            if (def == null) return;
            if (availability != FieldEventAvailability.Ready)
            {
                RefreshEventButton();
                return;
            }

            var result = _session.CompleteWorldEvent(def.Id);
            if (!result.Success) _toasts.Enqueue(result.Detail);
            else _toasts.Enqueue(Loc.Format("hud.event.resolved", "{0} resolved", def.Title));
            RefreshEventButton();
        }

        /// <summary>
        /// A caption for an audio cue (Phase E4, KI-066). Off by default: a hearing player does not need the
        /// screen narrating itself, and the journal keeps every radio log either way.
        /// </summary>
        void Caption(string text)
        {
            if (_session?.Settings == null || !_session.Settings.subtitlesEnabled) return;
            if (!string.IsNullOrEmpty(text)) _captions.Enqueue(text);
        }

        /// <summary>Drains queued captions into the toast line, one at a time.</summary>
        void TickCaptions()
        {
            if (_session?.Settings == null) return;
            if (!_session.Settings.subtitlesEnabled)
            {
                _captions.Clear();
                return;
            }
            if (_captions.Count == 0 || _toasts.Count > 2) return;   // never stack on gameplay messages
            _toasts.Enqueue(_captions.Dequeue());
        }

        // ------------------------------------------------------------------ UI: Frontier Trials (Phase E3)

        /// <summary>The Frontier Trial this biome is offering today, or null when it offers none.</summary>
        WorldEventDefinition ActiveTrial()
        {
            if (_session == null) return null;
            var biome = WorldHydrology.NearestBiome(vehicle.transform.position.x, vehicle.transform.position.z);
            var active = _session.ActiveWorldEvents(biome);
            for (int i = 0; i < active.Count; i++) if (active[i].IsTrial) return active[i];
            return null;
        }

        /// <summary>
        /// Shows the trial button only when the current biome offers a trial; while a run is timed it
        /// counts the simulation clock (so pausing freezes the clock, like every other timing rule).
        /// </summary>
        void RefreshTrialButton()
        {
            if (_trialButton == null || _session == null) return;
            var trial = _trialRun.Active ? _session.WorldEvents.Find(_trialRun.EventId) : ActiveTrial();
            bool show = trial != null && _session.Expedition.IsActive;
            if (_trialButton.gameObject.activeSelf != show) _trialButton.gameObject.SetActive(show);
            if (!show) return;

            var label = _trialButton.GetComponentInChildren<Text>();
            if (label == null) return;
            if (!_trialRun.Active)
            {
                label.text = Loc.Get("hud.trial", "Start trial");
                return;
            }
            label.text = Loc.Format("hud.trial.running", "TRIAL {0}",
                TimeText(_trialRun.ElapsedSeconds(_session.Clock.ElapsedSimulationSeconds)));
        }

        /// <summary>
        /// Accumulates driven distance and cancels a run that stopped being a run: the expedition ended
        /// (garage return or rescue) or the vehicle left the trial's biome. A cancelled run banks nothing
        /// and never resumes on the next trip (BUG 5).
        /// </summary>
        void TickTrialRun()
        {
            if (!_trialRun.Active || _session == null) return;

            if (!_session.Expedition.IsActive)
            {
                CancelTrialRun(Loc.Get("hud.trial.cancelled", "Trial cancelled"));
                return;
            }

            var position = vehicle.transform.position;
            var biome = WorldHydrology.NearestBiome(position.x, position.z);
            if (biome != _trialBiome)
            {
                CancelTrialRun(Loc.Get("hud.trial.cancelled", "Trial cancelled"));
                return;
            }

            if (_hasTrialPosition)
            {
                float step = Vector3.Distance(new Vector3(position.x, 0f, position.z),
                    new Vector3(_lastTrialPosition.x, 0f, _lastTrialPosition.z));
                // A teleport (rescue, garage respawn, scene reload) is not driving.
                if (step < 50f) _trialRun.AddDistance(step);
            }
            _lastTrialPosition = position;
            _hasTrialPosition = true;
        }

        void CancelTrialRun(string reason)
        {
            _trialRun.Cancel();
            _hasTrialPosition = false;
            if (!string.IsNullOrEmpty(reason)) _toasts.Enqueue(reason);
            RefreshTrialButton();
        }

        static string TimeText(double seconds)
        {
            int total = Mathf.FloorToInt((float)seconds);
            return $"{total / 60:00}:{total % 60:00}.{Mathf.FloorToInt((float)(seconds - total) * 10f)}";
        }

        /// <summary>Starts a timed run, or finishes one and records the personal best.</summary>
        void OnTrialButton()
        {
            if (_session == null || _trialButton == null) return;
            double now = _session.Clock.ElapsedSimulationSeconds;

            if (!_trialRun.Active)
            {
                var trial = ActiveTrial();
                if (trial == null) return;
                _trialRun.Start(trial, now);
                _trialBiome = WorldHydrology.NearestBiome(vehicle.transform.position.x, vehicle.transform.position.z);
                _lastTrialPosition = vehicle.transform.position;
                _hasTrialPosition = true;
                _toasts.Enqueue(Loc.Format("hud.trial.started", "Trial started: {0}", trial.Title));
                RefreshTrialButton();
                return;
            }

            // BUG 5: parked double-taps bank nothing. A run must actually be driven.
            if (!_trialRun.CanFinish(now))
            {
                int remaining = Mathf.CeilToInt(_trialRun.RemainingDistanceMeters());
                if (remaining > 0)
                    _toasts.Enqueue(Loc.Format("hud.trial.need_distance",
                        "Drive {0} m more to finish the trial", remaining));
                return;
            }

            string finished = _trialRun.EventId;
            double elapsed = _trialRun.ElapsedSeconds(now);
            _trialRun.Cancel();
            _hasTrialPosition = false;
            var result = _session.RecordTrialRun(finished, (float)elapsed, out bool newBest);
            if (!result.Success) _toasts.Enqueue(result.Detail);
            else if (newBest)
            {
                string toast = Loc.Format("hud.trial.best", "New best: {0}", TimeText(elapsed));
                var def = _session.WorldEvents.Find(finished);
                var medal = TrialMedalRules.Evaluate(_session.BestTrialTime(finished), def != null ? def.ParSeconds : 0f);
                if (medal != TrialMedal.None)
                    toast += " · " + Loc.Format("hud.trial.medal", "{0} medal", MedalLabel(medal));
                _toasts.Enqueue(toast);
            }
            RefreshTrialButton();
        }

        // ------------------------------------------------------------------ UI: story & events (Phase E3)

        /// <summary>
        /// Authored text size at 100 % UI scale. BUG 6: do NOT multiply by <c>Settings.uiScale</c> here —
        /// <see cref="ApplySettingsToUi"/> already sets <c>CanvasScaler.scaleFactor</c>, which scales the
        /// whole canvas (HUD, banner and journal) uniformly. Doing both made 150 % render at 225 % and clip.
        /// </summary>
        static int UiFont(int baseSize) => baseSize;

        /// <summary>High contrast asks for an opaque plate behind the transmission (§3.6).</summary>
        Color BannerColor()
        {
            bool highContrast = _session != null && _session.Settings != null && _session.Settings.highContrast;
            return highContrast ? new Color(0f, 0f, 0f, .96f) : new Color(.04f, .09f, .10f, .88f);
        }

        static string VoiceLabel(StoryLogDefinition log)
        {
            switch (log.Voice)
            {
                case StoryVoice.Reyes: return Loc.Get("story.voice.reyes", "Reyes");
                case StoryVoice.Vance: return Loc.Get("story.voice.vance", "Vance");
                case StoryVoice.Hale: return Loc.Get("story.voice.hale", "Hale");
                case StoryVoice.Nair: return Loc.Get("story.voice.nair", "Nair");
                default: return log.SpeakerId;
            }
        }

        /// <summary>
        /// Shows queued story logs one at a time, auto-fading and staying readable while paused.
        /// The queue is acknowledged only once the last log has been shown, so nothing is swallowed.
        /// </summary>
        void TickRadioBanner(float deltaSeconds)
        {
            if (_radioPanel == null || _session == null) return;
            if (_radioTimer > 0f)
            {
                _radioTimer -= deltaSeconds;
                if (_radioTimer <= 0f) HideRadioBanner();
            }
            if (_radioPanel.gameObject.activeSelf) return;
            var pending = _session.PendingStoryLogs;
            if (pending.Count == 0) { _radioShown = 0; return; }

            int index = Mathf.Clamp(_radioShown, 0, pending.Count - 1);
            ShowRadioBanner(pending[index]);
            _radioShown++;
            if (_radioShown >= pending.Count)
            {
                _session.AcknowledgePendingStoryLogs();
                _radioShown = 0;
            }
        }

        void ShowRadioBanner(StoryLogDefinition log)
        {
            if (_radioPanel == null || log == null) return;
            var background = _radioPanel.GetComponent<Image>();
            if (background != null) background.color = BannerColor();
            if (_radioTitle != null) _radioTitle.text = $"{VoiceLabel(log)} · {log.Title}";
            if (_radioText != null) _radioText.text = log.Text;
            _radioPanel.gameObject.SetActive(true);
            // Long transmissions stay up longer, but never trap the player in a modal.
            _radioTimer = log.Text != null && log.Text.Length > 120 ? 9f : 6f;
        }

        void HideRadioBanner()
        {
            _radioTimer = 0f;
            if (_radioPanel != null) _radioPanel.gameObject.SetActive(false);
        }

        /// <summary>The journal: every transmission heard so far, plus today's field events.</summary>
        void ShowJournal()
        {
            if (_session == null || !_session.Expedition.IsActive || _paused || _mapView != null) return;
            HideRadioBanner();
            var overlay = OpenOverlay("Journal");
            // Header band, the transmission log, the two lower cards (field events beside the Atlas), and the
            // action row at the bottom.
            ScreenCard(overlay, "Journal Header", .015f, .895f, .985f, .99f);
            ScreenCard(overlay, "Journal Transmissions", .045f, .455f, .955f, .89f);
            ScreenCard(overlay, "Journal Events", .045f, .195f, .615f, .45f);
            ScreenCard(overlay, "Journal Atlas", .625f, .195f, .955f, .45f);
            ScreenCard(overlay, "Journal Actions", .285f, .04f, .955f, .17f);
            int heading = UiFont(24);
            PrototypeUi.Label(overlay, Loc.Get("journal.title", "Journal & field events"),
                new Vector2(.06f, .90f), new Vector2(.94f, .98f), heading);

            var heard = new System.Text.StringBuilder();
            var logs = _session.Story.Heard();
            if (logs.Count == 0)
            {
                heard.AppendLine(Loc.Get("journal.empty",
                    "No transmissions logged yet. Restore relays and finish missions to hear more."));
            }
            else
            {
                // Newest first, capped so the plate stays readable on a 720p phone.
                int first = Mathf.Max(0, logs.Count - 6);
                for (int i = logs.Count - 1; i >= first; i--)
                {
                    var log = logs[i];
                    string text = log.Text != null && log.Text.Length > 130 ? log.Text.Substring(0, 127) + "…" : log.Text;
                    heard.AppendLine($"{VoiceLabel(log)} · {log.Title}");
                    heard.AppendLine(text);
                    heard.AppendLine();
                }
            }
            var heardLabel = PrototypeUi.Label(overlay, heard.ToString(), new Vector2(.06f, .46f), new Vector2(.94f, .89f), UiFont(16));
            heardLabel.alignment = TextAnchor.UpperLeft;

            var events = new System.Text.StringBuilder();
            events.AppendLine(Loc.Get("journal.events", "Field events in range"));
            var biome = WorldHydrology.NearestBiome(vehicle.transform.position.x, vehicle.transform.position.z);
            var active = _session.ActiveWorldEvents(biome);
            if (active.Count == 0)
            {
                events.AppendLine(Loc.Get("journal.events.empty", "Nothing broadcasting here right now."));
            }
            else
            {
                foreach (var e in active)
                {
                    if (e.IsTrial)
                    {
                        string par = $"{Mathf.FloorToInt(e.ParSeconds / 60f)}:{Mathf.FloorToInt(e.ParSeconds % 60f):00}";
                        string line = Loc.Format("journal.trial", "Trial: {0} (par {1})", e.Title, par);
                        var bestTime = _session.BestTrialTime(e.Id);
                        if (bestTime.HasValue)
                        {
                            line += " · " + Loc.Format("journal.trial.best", "best {0}",
                                $"{Mathf.FloorToInt(bestTime.Value / 60f)}:" +
                                $"{Mathf.FloorToInt(bestTime.Value % 60f):00}");
                            // Phase F4.2: the medal is derived from the saved best and the trial's par, so an
                            // old save shows the medals it already earned without a migration.
                            var medal = TrialMedalRules.Evaluate(bestTime, e.ParSeconds);
                            if (medal != TrialMedal.None)
                                line += " · " + Loc.Format("journal.trial.medal", "{0} medal", MedalLabel(medal));
                        }
                        events.AppendLine(line);
                    }
                    else
                    {
                        events.AppendLine($"{e.Title} · +{e.RewardSalvage} Salvage" +
                                          (_session.WorldEvents.IsCompleted(e.Id) ? " ✓" : string.Empty));
                    }
                }
            }
            var eventsLabel = PrototypeUi.Label(overlay, events.ToString(), new Vector2(.06f, .20f), new Vector2(.62f, .45f), UiFont(16));
            eventsLabel.alignment = TextAnchor.UpperLeft;

            // Phase F4.3: concrete next goals, per biome, beside the field events.
            var atlasLabel = PrototypeUi.Label(overlay, AtlasText(), new Vector2(.64f, .20f), new Vector2(.94f, .45f), UiFont(16));
            // Part B: once the frontier is finished the Journal keeps the certificate re-viewable; before that it
            // says what the certificate needs, so the entry is never a mystery.
            var certificateButton = PrototypeUi.Button(overlay,
                ExpeditionCertificateModel.JournalLine(_session.CampaignCompleted),
                new Vector2(.645f, .065f), new Vector2(.945f, .145f));
            certificateButton.interactable = _session.CampaignCompleted;
            if (_session.CampaignCompleted) certificateButton.onClick.AddListener(ShowCertificate);
            atlasLabel.alignment = TextAnchor.UpperLeft;

            // The certificate and the close button share the action row: the certificate on the right, the way out
            // in the middle, with a real gap between them (they used to overlap by 6 % of the screen).
            var close = PrototypeUi.Button(overlay, Loc.Get("journal.close", "Back to driving"),
                new Vector2(.30f, .065f), new Vector2(.625f, .145f));
            AccessibleControl.Apply(close, "journal.close", _drivePanel.GetComponentInParent<Canvas>());
            close.onClick.AddListener(CloseOverlay);
        }

        /// <summary>
        /// Part B: the post-Q20 certificate, derived on demand from the live save (no schema change, no stored
        /// copy that could go stale). Trial par times come from the event director because they live in
        /// content, not in the save.
        /// </summary>
        ExpeditionCertificate BuildCertificate()
        {
            var pars = new Dictionary<string, float>();
            if (_session?.WorldEvents != null)
            {
                foreach (var definition in _session.WorldEvents.All)
                {
                    if (definition != null && definition.IsTrial && definition.ParSeconds > 0f)
                        pars[definition.Id] = definition.ParSeconds;
                }
            }
            return ExpeditionCertificateModel.Derive(_session?.CaptureSnapshot(), pars);
        }

        void ShowCertificate()
        {
            var overlay = OpenOverlay("Certificate");
            var certificate = BuildCertificate();
            PrototypeUi.Label(overlay, certificate.Title, new Vector2(.06f, .90f), new Vector2(.94f, .98f), UiFont(24));
            var body = new System.Text.StringBuilder();
            body.AppendLine(certificate.Subtitle).AppendLine();
            for (int i = 0; i < certificate.Lines.Length; i++) body.AppendLine(certificate.Lines[i]);
            body.AppendLine().Append(certificate.Footer);
            var label = PrototypeUi.Label(overlay, body.ToString(), new Vector2(.08f, .20f), new Vector2(.92f, .88f), UiFont(18));
            label.alignment = TextAnchor.UpperLeft;
            var close = PrototypeUi.Button(overlay, Loc.Get("journal.close", "Back to driving"),
                new Vector2(.30f, .08f), new Vector2(.70f, .16f));
            close.onClick.AddListener(() => { CloseOverlay(); ShowFleetAndContracts(); });
        }

        // ------------------------------------------------------------------ Phase F4: mastery, atlas, photo

        static readonly WorldBiome[] AtlasBiomes =
        {
            WorldBiome.Forest, WorldBiome.Canyon, WorldBiome.City, WorldBiome.Wetlands, WorldBiome.Highlands
        };

        /// <summary>Sell value of everything in the cargo hold — what a rescue would take with it.</summary>
        int CargoSellValue()
        {
            int total = 0;
            var stacks = _session.Inventory.Stacks(CampaignSession.Cargo);
            for (int i = 0; i < stacks.Count; i++)
            {
                var stack = stacks[i];
                int unit = ItemCatalog.SellPrice(stack.ItemId.Value);
                if (unit > 0) total += unit * stack.Quantity;
            }
            return total;
        }

        /// <summary>
        /// The live "At Risk" line (§F4.1). Refreshed at 10 Hz with the rest of the HUD, hidden whenever the
        /// number would be zero or a modal is in the way.
        /// </summary>
        void RefreshRiskLine()
        {
            if (_riskLabel == null || _session == null) return;
            var summary = ExpeditionRiskRules.Evaluate(_session.Expedition.IsActive,
                _session.Economy.EscrowedSalvage, CargoSellValue());
            bool show = ExpeditionRiskRules.ShouldSurface(summary) &&
                        !_paused && _overlay == null && _mapView == null &&
                        !(_photo != null && _photo.Active);
            if (_riskLabel.gameObject.activeSelf != show) _riskLabel.gameObject.SetActive(show);
            if (!show)
            {
                _riskText = string.Empty;
                return;
            }
            string text = Loc.Format("hud.atrisk", "At risk: {0} Salvage", summary.AtRisk);
            if (text == _riskText) return;
            _riskText = text;
            _riskLabel.text = text;
        }

        static string BiomeKey(WorldBiome biome) => biome switch
        {
            WorldBiome.Forest => "forest",
            WorldBiome.Canyon => "canyon",
            WorldBiome.City => "city",
            WorldBiome.Wetlands => "wetlands",
            _ => "highlands"
        };

        /// <summary>Biome names for the Atlas, through the localization table (literal keys for the linter).</summary>
        static string BiomeLabel(WorldBiome biome) => biome switch
        {
            WorldBiome.Forest => Loc.Get("journal.biome.forest", "Forest"),
            WorldBiome.Canyon => Loc.Get("journal.biome.canyon", "Canyon"),
            WorldBiome.City => Loc.Get("journal.biome.city", "City"),
            WorldBiome.Wetlands => Loc.Get("journal.biome.wetlands", "Wetlands"),
            _ => Loc.Get("journal.biome.highlands", "Highlands")
        };

        /// <summary>Medal names, again with literal keys so the localization linter can see them.</summary>
        static string MedalLabel(TrialMedal medal) => medal switch
        {
            TrialMedal.Gold => Loc.Get("medal.gold", "Gold"),
            TrialMedal.Silver => Loc.Get("medal.silver", "Silver"),
            TrialMedal.Bronze => Loc.Get("medal.bronze", "Bronze"),
            _ => string.Empty
        };

        /// <summary>
        /// The five counts for one biome (§F4.3). Called only when the Journal opens, so the enumeration of
        /// content definitions is never on a frame path.
        /// </summary>
        AtlasCounts AtlasCountsFor(WorldBiome biome)
        {
            string key = BiomeKey(biome);
            var counts = default(AtlasCounts);

            foreach (var landmark in _session.Content.Landmarks.Values)
            {
                if (landmark == null || !string.Equals(landmark.Biome, key, StringComparison.OrdinalIgnoreCase)) continue;
                counts.LandmarksTotal++;
                if (_session.Discovery.IsLandmarkDiscovered(landmark.Id)) counts.LandmarksFound++;
            }

            if (_session.Content.RelicSets.TryGetValue(key, out var relics) && relics != null)
            {
                counts.RelicsTotal = relics.Count;
                counts.RelicsFound = Mathf.Min(relics.Count, _session.RelicsFoundInSet(key));
            }

            foreach (var relay in _session.Content.Slice.Relays)
            {
                if (relay == null || !string.Equals(relay.Biome, key, StringComparison.OrdinalIgnoreCase)) continue;
                counts.RelaysTotal++;
                if (_session.Garage.HasInfrastructure(relay.Id)) counts.RelaysRestored++;
            }
            if (counts.RelaysTotal == 0)
            {
                foreach (var site in _session.Content.Sites.Values)
                {
                    if (site == null || site.Kind != "relay" ||
                        !string.Equals(site.Biome, key, StringComparison.OrdinalIgnoreCase)) continue;
                    counts.RelaysTotal++;
                    if (_session.Garage.HasInfrastructure(site.Id)) counts.RelaysRestored++;
                }
            }

            var events = _session.WorldEvents.All;
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                if (e == null || e.Biome != biome || !e.IsTrial) continue;
                counts.TrialsTotal++;
                if (_session.WorldEvents.IsCompleted(e.Id)) counts.TrialsCleared++;
            }

            var routes = _session.Routes;
            if (routes != null)
            {
                var polylines = routes.Polylines;
                for (int i = 0; i < polylines.Count; i++)
                {
                    var line = polylines[i];
                    if (line == null) continue;
                    WorldBiome roadBiome = line.Waypoints.Count > 0
                        ? WorldHydrology.NearestBiome(line.Waypoints[line.Waypoints.Count / 2].x,
                            line.Waypoints[line.Waypoints.Count / 2].z)
                        : biome;
                    if (roadBiome != biome) continue;
                    counts.RoadsTotal++;
                    if (_session.RouteKnowledge.Knows(line.Id)) counts.RoadsDriven++;
                }
            }

            return counts;
        }

        List<AtlasCounts> _atlasScratch = new List<AtlasCounts>(5);

        AtlasProgress BuildAtlasProgress()
        {
            _atlasScratch.Clear();
            for (int i = 0; i < AtlasBiomes.Length; i++) _atlasScratch.Add(AtlasCountsFor(AtlasBiomes[i]));
            return AtlasCompletionModel.Compute(AtlasBiomes, _atlasScratch);
        }

        /// <summary>The compact Atlas block in the Journal (§F4.3): one line per biome plus the overall.</summary>
        string AtlasText()
        {
            var progress = BuildAtlasProgress();
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(Loc.Format("journal.atlas", "Atlas {0}%", progress.Percent));
            for (int i = 0; i < progress.Biomes.Length; i++)
            {
                var b = progress.Biomes[i];
                sb.AppendLine(Loc.Format("journal.atlas.biome", "{0}: {1}%", BiomeLabel(b.Biome), b.Percent));
            }
            return sb.ToString();
        }

        // ---- Photo mode (§F4.4, BUG 2) ------------------------------------------------------------

        Text _photoTimeLabel;
        RectTransform _photoToolbar;

        /// <summary>Lighting presets in cycle order: live, dawn, day, noon, golden hour, dusk, night.</summary>
        static string PhotoTimeLabel(int preset) => preset switch
        {
            -1 => Loc.Get("photo.time.real", "Lighting: live"),
            0 => Loc.Get("photo.time.dawn", "Lighting: dawn"),
            1 => Loc.Get("photo.time.day", "Lighting: day"),
            2 => Loc.Get("photo.time.noon", "Lighting: noon"),
            3 => Loc.Get("photo.time.golden", "Lighting: golden hour"),
            4 => Loc.Get("photo.time.dusk", "Lighting: dusk"),
            _ => Loc.Get("photo.time.night", "Lighting: night")
        };

        void EnterPhotoMode()
        {
            if (_photo == null || _session == null || !_session.Expedition.IsActive || _photo.Active) return;
            SetPaused(false);                     // closes the pause plate and restores normal time first
            // The tools drawer must not stay open behind the camera: it is the menu that launched photo mode.
            _toolsDrawerOpen = false;
            if (_toolsDrawer != null) _toolsDrawer.gameObject.SetActive(false);
            _drivePanel.gameObject.SetActive(false);   // the whole HUD goes: no chrome in a photograph
            _photo.Enter();                       // Screen.PhotoMode + its own pause token through the flow
            ApplyFlowPause();
            ShowPhotoUi();
        }

        void ExitPhotoMode()
        {
            if (_photo == null || !_photo.Active) return;
            _photo.Exit();                        // restores ambient exactly and releases its own token
            ApplyFlowPause();
            CloseOverlay();
            _photoToolbar = null;
            _drivePanel.gameObject.SetActive(true);
            _photoTimeLabel = null;
            ApplyDynamicHudLayout();
        }

        /// <summary>
        /// Brings the capture toolbar back after "Hide UI", or hides it again from the toolbar button.
        /// </summary>
        void TogglePhotoToolbar()
        {
            if (_photo == null || !_photo.Active) return;
            bool hidden = _photo.ToggleUiHidden();
            if (_photoToolbar != null) _photoToolbar.gameObject.SetActive(!hidden);
        }

        /// <summary>A tap on the frame: only meaningful while the toolbar is hidden.</summary>
        void OnPhotoSurfaceTapped()
        {
            if (_photo == null || !_photo.Active || !_photo.UiHidden) return;
            _photo.SetUiHidden(false);
            if (_photoToolbar != null) _photoToolbar.gameObject.SetActive(true);
        }

        /// <summary>
        /// The photo-mode screen: the world, edge to edge, with one translucent toolbar along the bottom.
        ///
        /// BUG 2 was the opposite of this: <see cref="OpenOverlay"/> paints a full-screen frosted sheet and the
        /// five controls were half the screen, so the "photo" was a photo of a menu. The overlay here is
        /// transparent (its <see cref="Image"/> alpha is zero), nothing dims the scene, and the toolbar carries
        /// the four things a capture needs — lighting, zoom, hide-UI and exit — at the bottom edge where a thumb
        /// already is. Dragging anywhere on the frame orbits the camera (<see cref="PhotoOrbitSurface"/>).
        /// </summary>
        void ShowPhotoUi()
        {
            CloseOverlay();                       // intentionally *not* OpenOverlay: no dimming sheet
            _overlay = PrototypeUi.Rect("Photo Mode", _root, Vector2.zero, Vector2.one);
            var surface = _overlay.gameObject.AddComponent<Image>();
            surface.color = new Color(0f, 0f, 0f, 0f);   // invisible, still raycastable
            surface.raycastTarget = true;
            var orbit = _overlay.gameObject.AddComponent<PhotoOrbitSurface>();
            orbit.Orbit = (yaw, pitch) => _photo.Lens(yaw, pitch, 0f);
            orbit.Tapped = OnPhotoSurfaceTapped;

            _photoToolbar = PrototypeUi.Panel(_overlay, "PhotoToolbar",
                new Vector2(.03f, .025f), new Vector2(.97f, .135f));

            var lighting = PrototypeUi.Button(_photoToolbar, PhotoTimeLabel(_photo.PreviewPreset),
                new Vector2(.02f, .52f), new Vector2(.40f, .98f));
            AccessibleControl.Apply(lighting, "photo.time", _drivePanel.GetComponentInParent<Canvas>());
            _photoTimeLabel = lighting.GetComponentInChildren<Text>(true);
            lighting.onClick.AddListener(() =>
            {
                _photo.CyclePreview();
                if (_photoTimeLabel != null) _photoTimeLabel.text = PhotoTimeLabel(_photo.PreviewPreset);
            });

            var zoomOut = PrototypeUi.Button(_photoToolbar, Loc.Get("photo.zoom.out", "Zoom -"),
                new Vector2(.42f, .52f), new Vector2(.55f, .98f));
            AccessibleControl.Apply(zoomOut, "photo.zoom", _drivePanel.GetComponentInParent<Canvas>());
            zoomOut.onClick.AddListener(() => _photo.Lens(0f, 0f, -1.5f));

            var zoomIn = PrototypeUi.Button(_photoToolbar, Loc.Get("photo.zoom.in", "Zoom +"),
                new Vector2(.57f, .52f), new Vector2(.70f, .98f));
            AccessibleControl.Apply(zoomIn, "photo.zoom", _drivePanel.GetComponentInParent<Canvas>());
            zoomIn.onClick.AddListener(() => _photo.Lens(0f, 0f, 1.5f));

            var hide = PrototypeUi.Button(_photoToolbar, Loc.Get("photo.hide.ui", "Hide UI"),
                new Vector2(.72f, .52f), new Vector2(.85f, .98f));
            AccessibleControl.Apply(hide, "photo.hide", _drivePanel.GetComponentInParent<Canvas>());
            hide.onClick.AddListener(TogglePhotoToolbar);

            var exit = PrototypeUi.Button(_photoToolbar, Loc.Get("photo.exit", "Exit"),
                new Vector2(.87f, .52f), new Vector2(.98f, .98f));
            AccessibleControl.Apply(exit, "photo.exit", _drivePanel.GetComponentInParent<Canvas>());
            exit.onClick.AddListener(ExitPhotoMode);

            // Second row: the shot's name on the left, and two orbit buttons for players who cannot drag (the same
            // gesture the surface handles, in 15° steps — the accessibility half of BUG 2's "you cannot frame a shot").
            var caption = PrototypeUi.Label(_photoToolbar, Loc.Get("photo.title", "Photo mode"),
                new Vector2(.02f, .04f), new Vector2(.40f, .46f), 18);
            caption.raycastTarget = false;

            var orbitLeft = PrototypeUi.Button(_photoToolbar, Loc.Get("photo.orbit.left", "<"),
                new Vector2(.42f, .04f), new Vector2(.52f, .46f));
            AccessibleControl.Apply(orbitLeft, "photo.orbit", _drivePanel.GetComponentInParent<Canvas>());
            orbitLeft.onClick.AddListener(() => _photo.Lens(-15f, 0f, 0f));

            var orbitRight = PrototypeUi.Button(_photoToolbar, Loc.Get("photo.orbit.right", ">"),
                new Vector2(.54f, .04f), new Vector2(.64f, .46f));
            AccessibleControl.Apply(orbitRight, "photo.orbit", _drivePanel.GetComponentInParent<Canvas>());
            orbitRight.onClick.AddListener(() => _photo.Lens(15f, 0f, 0f));

            if (_photo.UiHidden && _photoToolbar != null) _photoToolbar.gameObject.SetActive(false);
        }

        void TickPhotoMode()
        {
            if (_photo == null || !_photo.Active) return;
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) ExitPhotoMode();
        }

        /// <summary>
        /// Hardcore's darker night (§F4.5). Applied at the 10 Hz HUD tick, and always restored when the phase
        /// leaves night or the mode is off, so the ambient can never stay down.
        /// </summary>
        void ApplyHardcoreNightAmbient()
        {
            if (_session == null) return;
            bool night = _session.Clock.Phase == DayNightPhase.Night;
            float multiplier = HardcoreModeRules.NightAmbientFor(_session.HardcoreMode, night);
            if (multiplier >= 1f)
            {
                if (_hardcoreAmbientApplied && _baseAmbientIntensity >= 0f)
                {
                    RenderSettings.ambientIntensity = _baseAmbientIntensity;
                    _hardcoreAmbientApplied = false;
                }
                return;
            }

            if (_baseAmbientIntensity < 0f) _baseAmbientIntensity = RenderSettings.ambientIntensity;
            if (_hardcoreAmbientApplied) return;
            RenderSettings.ambientIntensity = _baseAmbientIntensity * multiplier;
            _hardcoreAmbientApplied = true;
        }

        // ------------------------------------------------------------------ UI: overlays

        RectTransform OpenOverlay(string name)
        {
            CloseOverlay();
            _overlay = PrototypeUi.Rect(name, _root, Vector2.zero, Vector2.one);
            var background = _overlay.gameObject.AddComponent<Image>();
            // Phase I5: every dialog — pause, map, garage, journal, settings, tutorial, summary — is one frosted
            // sheet. The scene stays a soft shape behind it instead of disappearing.
            background.color = UiTheme.Panel(modal: true);
            return _overlay;
        }

        void CloseOverlay()
        {
            if (_overlay != null) Destroy(_overlay.gameObject);
            _overlay = null;
        }

        void ShowSummary(ExpeditionSummary summary)
        {
            vehicle.ZeroInputsAndHold();
            PlaceVehicle(_session.ResumePose);
            ApplySessionToVehicle();
            var overlay = OpenOverlay("Expedition Summary");
            var text = PrototypeUi.Label(overlay, SummaryText.Describe(summary, _session), new Vector2(.08f, .25f), new Vector2(.92f, .92f), 20);
            text.alignment = TextAnchor.UpperLeft;
            PrototypeUi.Button(overlay, "Continue to garage", new Vector2(.35f, .08f), new Vector2(.65f, .2f)).onClick.AddListener(ShowGarage);
        }

        /// <summary>
        /// Phase I6: a frosted card behind one band of a full-screen page. Created before the band's content, so it
        /// is drawn behind it, and it is never a raycast target, so it cannot swallow a tap meant for a button.
        /// The geometry for every page comes from <see cref="UiScreenRules"/> (header, body columns, footer).
        /// </summary>
        static RectTransform ScreenCard(RectTransform overlay, string name, float x0, float y0, float x1, float y1) =>
            PrototypeUi.Panel(overlay, name, new Vector2(x0, y0), new Vector2(x1, y1));

        void ShowGarage()
        {
            var overlay = OpenOverlay("Garage");
            // Header band, then the two body columns, then the action band the departure buttons live in.
            ScreenCard(overlay, "Garage Header", .015f, .905f, .985f, .99f);
            ScreenCard(overlay, "Garage Left", .012f, .20f, .495f, .90f);
            ScreenCard(overlay, "Garage Right", .505f, .20f, .988f, .90f);
            ScreenCard(overlay, "Garage Actions", .50f, .012f, .988f, .19f);
            ScreenCard(overlay, "Garage Actions Left", .012f, .012f, .255f, .09f);
            var model = GarageModel.Build(_session, researchRowsShown);
            PrototypeUi.Label(overlay, $"Home Garage · {model.Wallet} Salvage · {model.CapacityLine}", new Vector2(.02f, .92f), new Vector2(.98f, .99f), 20);

            // Missions (left top)
            float y = .90f;
            foreach (var mission in model.Missions)
            {
                string objectives = string.Join("  ", mission.Objectives);
                var label = PrototypeUi.Label(overlay, $"{mission.Code} {mission.Name} — {mission.State}\n{objectives}",
                    new Vector2(.02f, y - .07f), new Vector2(.40f, y), 14);
                label.alignment = TextAnchor.UpperLeft;
                if (mission.CanAccept)
                {
                    string code = mission.Code;
                    PrototypeUi.Button(overlay, "Accept", new Vector2(.41f, y - .06f), new Vector2(.49f, y - .01f))
                        .onClick.AddListener(() => Act(_session.AcceptMission(code)));
                }
                y -= .075f;
            }

            // Research (left bottom) — one confirm, no drag purchase (§13.3). Buying a module fits it;
            // the button then becomes the §10.2 slot control. Fitting is free and reversible, so unlike
            // a purchase it needs no second tap (§10.4 "vehicle change").
            y = .58f;
            foreach (var row in model.Research)
            {
                bool owned = row.State == GarageModel.ResearchState.Researched;
                string slotText = row.Slot == ModuleSlot.None ? "unlock" : row.SlotName;
                var label = PrototypeUi.Label(overlay, $"T{row.Tier} {row.Name} · {slotText} · {row.Cost} · {row.Result}",
                    new Vector2(.02f, y - .06f), new Vector2(.40f, y), 14);
                label.alignment = TextAnchor.MiddleLeft;
                string id = row.UpgradeId;
                string caption = !owned
                    ? (row.State == GarageModel.ResearchState.NeedsMission ? "Needs " + row.RequiredMission
                        : row.State == GarageModel.ResearchState.NeedsPreviousTier ? "Locked"
                        : row.State == GarageModel.ResearchState.NeedsSalvage ? "Need Salvage"
                        : _armedResearchId == id ? $"Confirm {row.Cost}?" : "Research")
                    : row.Slot == ModuleSlot.None ? "Owned"
                    : row.IsFitted ? "Fitted ✓"
                    : row.CanFit ? "Fit" : "Slots full";
                var button = PrototypeUi.Button(overlay, caption, new Vector2(.41f, y - .055f), new Vector2(.49f, y - .005f));
                button.interactable = owned ? row.CanFit || row.CanUnfit : row.CanPurchase;
                if (owned)
                    button.onClick.AddListener(() => Act(row.IsFitted ? _session.UnequipModule(id) : _session.EquipModule(id)));
                else
                    button.onClick.AddListener(() =>
                    {
                        if (_armedResearchId != id) { _armedResearchId = id; ShowGarage(); return; }
                        _armedResearchId = string.Empty;
                        Act(_session.ResearchUpgrade(id));
                    });
                y -= .065f;
            }

            // Tire sets (§10.2): one set mounted at a time; unlocks come from research and survive
            // fitting anything else, so a locked row says which tier unlocks it.
            y -= .005f;
            PrototypeUi.Label(overlay, $"Tire set — mounted: {model.SelectedTireSet}",
                new Vector2(.02f, y - .04f), new Vector2(.40f, y), 14);
            y -= .045f;
            foreach (var tire in model.TireSets)
            {
                var set = (TireSet)Enum.Parse(typeof(TireSet), tire.TireSetId);
                var tireLabel = PrototypeUi.Label(overlay,
                    tire.Unlocked ? tire.Name : $"{tire.Name} — needs {tire.UnlockName}",
                    new Vector2(.02f, y - .045f), new Vector2(.30f, y), 14);
                tireLabel.alignment = TextAnchor.MiddleLeft;
                var tireButton = PrototypeUi.Button(overlay, tire.Mounted ? "Mounted ✓" : "Mount",
                    new Vector2(.31f, y - .04f), new Vector2(.40f, y - .005f));
                tireButton.interactable = tire.CanMount;
                tireButton.onClick.AddListener(() => Act(_session.SelectTireSet(set)));
                y -= .05f;
            }

            // Cargo and storage (right)
            y = .90f;
            PrototypeUi.Label(overlay, "Cargo (loaded)", new Vector2(.52f, y - .04f), new Vector2(.98f, y), 16);
            y -= .045f;
            foreach (var stack in model.Cargo)
            {
                PrototypeUi.Label(overlay, $"{stack.Name} ×{stack.Quantity} ({stack.MassKg:0.#} kg)", new Vector2(.52f, y - .045f), new Vector2(.74f, y), 14);
                string item = stack.ItemId;
                int qty = stack.Quantity;
                SellButton(overlay, stack, fromCargo: true, y);
                PrototypeUi.Button(overlay, "Unload", new Vector2(.85f, y - .045f), new Vector2(.98f, y - .005f))
                    .onClick.AddListener(() => Act(_session.UnloadCargo(item, qty)));
                y -= .05f;
            }
            y -= .02f;
            PrototypeUi.Label(overlay, "Garage storage", new Vector2(.52f, y - .04f), new Vector2(.98f, y), 16);
            y -= .045f;
            foreach (var stack in model.Storage)
            {
                PrototypeUi.Label(overlay, $"{stack.Name} ×{stack.Quantity}", new Vector2(.52f, y - .045f), new Vector2(.74f, y), 14);
                string item = stack.ItemId;
                int qty = stack.Quantity;
                SellButton(overlay, stack, fromCargo: false, y);
                PrototypeUi.Button(overlay, "Load", new Vector2(.85f, y - .045f), new Vector2(.98f, y - .005f))
                    .onClick.AddListener(() => Act(_session.LoadCargo(item, qty)));
                y -= .05f;
                if (y < .2f) break;
            }

            // Community logistics (§10.4): pick a partner hub, then send from the store you are
            // standing at or pull from theirs. Free and instant, and only while at a hub.
            y -= .02f;
            if (y > .22f)
            {
                GarageModel.LogisticsRow here = null;
                foreach (var h in model.Logistics) if (h.IsCurrent) { here = h; break; }

                PrototypeUi.Label(overlay, $"Community logistics — at {DisplayNames.Hub(model.CurrentHubId)}",
                    new Vector2(.52f, y - .04f), new Vector2(.98f, y), 16);
                y -= .045f;
                foreach (var hub in model.Logistics)
                {
                    if (y < .22f) break;
                    string hubId = hub.HubId;
                    bool armed = _armedLogisticsHub == hubId;
                    string detail = hub.SharedStore ? "shared, unlimited" : $"{hub.MassKg:0}/{hub.CapacityKg:0} kg";
                    var hubLabel = PrototypeUi.Label(overlay, (hub.IsCurrent ? "• " : "") + hub.Name + " — " + detail,
                        new Vector2(.52f, y - .045f), new Vector2(.74f, y), 14);
                    hubLabel.alignment = TextAnchor.MiddleLeft;
                    var choose = PrototypeUi.Button(overlay, armed ? "Partner ✓" : "Choose",
                        new Vector2(.75f, y - .045f), new Vector2(.84f, y - .005f));
                    choose.interactable = !hub.IsCurrent;
                    choose.onClick.AddListener(() =>
                    {
                        _armedLogisticsHub = armed ? string.Empty : hubId;
                        ShowGarage();
                    });
                    y -= .05f;
                    if (!armed || !hub.CanExchange || here == null) continue;

                    foreach (var mine in here.Stacks)
                    {
                        if (y < .22f) break;
                        string item = mine.ItemId;
                        int qty = mine.Quantity;
                        PrototypeUi.Label(overlay, $"send {mine.Name} ×{qty}", new Vector2(.56f, y - .04f), new Vector2(.78f, y), 13);
                        PrototypeUi.Button(overlay, "Send", new Vector2(.79f, y - .04f), new Vector2(.88f, y - .005f))
                            .onClick.AddListener(() => Act(_session.TransferToHub(hubId, item, qty)));
                        y -= .045f;
                    }
                    foreach (var theirs in hub.Stacks)
                    {
                        if (y < .22f) break;
                        string item = theirs.ItemId;
                        int qty = theirs.Quantity;
                        PrototypeUi.Label(overlay, $"pull {theirs.Name} ×{qty}", new Vector2(.56f, y - .04f), new Vector2(.78f, y), 13);
                        PrototypeUi.Button(overlay, "Pull", new Vector2(.79f, y - .04f), new Vector2(.88f, y - .005f))
                            .onClick.AddListener(() => Act(_session.TransferFromHub(hubId, item, qty)));
                        y -= .045f;
                    }
                }
            }

            PrototypeUi.Button(overlay, "Craft camp kit (80 + materials)", new Vector2(.52f, .10f), new Vector2(.74f, .18f))
                .onClick.AddListener(() => Act(_session.Craft("recipe.camp_kit")));
            PrototypeUi.Button(overlay, "Depart", new Vector2(.76f, .10f), new Vector2(.98f, .18f)).onClick.AddListener(OnDepart);
            PrototypeUi.Button(overlay, Loc.Get("hud.map", "Map (M)"), new Vector2(.52f, .02f), new Vector2(.66f, .08f)).onClick.AddListener(OpenMap);
            PrototypeUi.Button(overlay, "Fleet & Jobs", new Vector2(.67f, .02f), new Vector2(.82f, .08f)).onClick.AddListener(ShowFleetAndContracts);
            PrototypeUi.Button(overlay, "Settings & Time", new Vector2(.83f, .02f), new Vector2(.98f, .08f)).onClick.AddListener(ShowSettingsOverlay);
            PrototypeUi.Button(overlay, "Save & quit to title", new Vector2(.02f, .02f), new Vector2(.24f, .08f)).onClick.AddListener(GoToTitle);
        }

        void ShowFleetAndContracts()
        {
            var overlay = OpenOverlay("Fleet");
            var m = GarageModel.Build(_session);
            PrototypeUi.Label(overlay, $"{DisplayNames.Garage(_session.Expedition.LastGarageId)} — Fleet, All Missions & Contracts",
                new Vector2(.02f, .92f), new Vector2(.98f, .99f), 22).alignment = TextAnchor.MiddleLeft;

            float y = .88f;
            PrototypeUi.Label(overlay, "Fleet (§10.1)", new Vector2(.02f, y - .04f), new Vector2(.48f, y), 18).alignment = TextAnchor.MiddleLeft;
            y -= .045f;
            foreach (var f in m.Fleet)
            {
                string id = f.VehicleId;
                PrototypeUi.Label(overlay, $"{f.Name} · {f.CargoSlots} slots · {f.PayloadKg:0} kg · {f.FuelLiters:0} L",
                    new Vector2(.02f, y - .045f), new Vector2(.34f, y), 14).alignment = TextAnchor.MiddleLeft;
                string action = f.Active ? "Active" : f.Owned ? "Select" : $"Unlock ({f.Cost})";
                var btn = PrototypeUi.Button(overlay, action, new Vector2(.35f, y - .045f), new Vector2(.48f, y - .005f));
                btn.interactable = f.CanSelect || f.CanPurchase;
                btn.onClick.AddListener(() =>
                {
                    var res = f.Owned ? _session.SelectVehicle(id) : _session.PurchaseVehicle(id);
                    if (!res.Success) _toasts.Enqueue(res.Detail);
                    ApplySessionToVehicle();
                    ShowFleetAndContracts();
                });
                y -= .05f;
            }

            y -= .02f;
            PrototypeUi.Label(overlay, "Contract Board (§9.3)", new Vector2(.02f, y - .04f), new Vector2(.48f, y), 18).alignment = TextAnchor.MiddleLeft;
            y -= .045f;
            foreach (var offer in _session.AvailableContracts())
            {
                string cid = offer.Id;
                int payout = offer.RewardSalvage > 0 ? offer.RewardSalvage : offer.RewardMin;
                PrototypeUi.Label(overlay, $"{offer.Id} ({offer.Pattern}) · +{payout} Salvage",
                    new Vector2(.02f, y - .045f), new Vector2(.35f, y), 14).alignment = TextAnchor.MiddleLeft;
                PrototypeUi.Button(overlay, "Accept", new Vector2(.36f, y - .045f), new Vector2(.48f, y - .005f))
                    .onClick.AddListener(() =>
                    {
                        var r = _session.AcceptContract(cid);
                        if (!r.Success) _toasts.Enqueue(r.Detail);
                        ShowFleetAndContracts();
                    });
                y -= .05f;
            }

            float ry = .88f;
            PrototypeUi.Label(overlay, "Campaign Spine Q01–Q20 (§9.2)", new Vector2(.52f, ry - .04f), new Vector2(.98f, ry), 18).alignment = TextAnchor.MiddleLeft;
            ry -= .045f;
            foreach (var mr in m.AllMissions)
            {
                if (mr.State == Wayfinder.Core.MissionState.Locked && ry < .32f) continue;
                if (ry < .16f) break;
                string code = mr.Code;
                PrototypeUi.Label(overlay, $"{mr.Code} {mr.Name} [{mr.State}]",
                    new Vector2(.52f, ry - .038f), new Vector2(.84f, ry), 13).alignment = TextAnchor.MiddleLeft;
                if (mr.CanAccept)
                {
                    PrototypeUi.Button(overlay, "Accept", new Vector2(.85f, ry - .038f), new Vector2(.98f, ry - .003f))
                        .onClick.AddListener(() => { _session.AcceptMission(code); ShowFleetAndContracts(); });
                }
                ry -= .04f;
            }

            if (_session.CampaignCompleted)
            {
                PrototypeUi.Label(overlay, "★ AN ATLAS FOR EVERYONE COMPLETE — Frontier Observatory broadcast active. Continue exploring freely!",
                    new Vector2(.02f, .10f), new Vector2(.98f, .16f), 16).alignment = TextAnchor.MiddleCenter;
                PrototypeUi.Button(overlay, Loc.Get("journal.certificate.open", "View the expedition certificate"),
                    new Vector2(.30f, .03f), new Vector2(.70f, .095f)).onClick.AddListener(ShowCertificate);
            }

            PrototypeUi.Button(overlay, "Back to Garage", new Vector2(.76f, .02f), new Vector2(.98f, .08f))
                .onClick.AddListener(ShowGarage);
        }

        void ShowSettingsOverlay()
        {
            var overlay = OpenOverlay("Settings");
            // Two column cards under the toggle grid, and a header card: the same page geometry as the garage and
            // the journal, so the settings sheet reads as part of the same system.
            ScreenCard(overlay, "Settings Header", .015f, .885f, .985f, .99f);
            ScreenCard(overlay, "Settings Left", .012f, .03f, .495f, .875f);
            ScreenCard(overlay, "Settings Right", .505f, .03f, .988f, .875f);
            var s = _session.Settings;
            PrototypeUi.Label(overlay, Loc.Get("settings.title", "Settings, Accessibility & Calm Time (§3.5, §12.2, §17.3)"),
                new Vector2(.02f, .90f), new Vector2(.98f, .98f), 22).alignment = TextAnchor.MiddleLeft;

            // Two columns of cycle buttons. Every toggle writes the same SettingsFile the
            // rest of the slice reads, so a change is live and persists (§17.3). ISS-030/032.
            Toggle(overlay, "interact", .03f, .78f, .48f, .84f,
                s.holdToInteract ? Loc.Get("settings.interact.hold", "Interact Mode: Hold") : Loc.Get("settings.interact.tap", "Interact Mode: Single Tap"),
                () => _session.UpdateSettings(cfg => cfg.holdToInteract = !cfg.holdToInteract));
            Toggle(overlay, "ui_scale", .52f, .78f, .97f, .84f,
                Loc.Format("settings.ui_scale", "UI Scale: {0:0.00}× (cycle 1.0–1.5×)", AccessibilityRules.ClampUiScale(s.uiScale)),
                () => _session.UpdateSettings(cfg => cfg.uiScale = cfg.uiScale >= 1.45f ? 1.0f : cfg.uiScale + 0.25f));
            Toggle(overlay, "left_handed", .03f, .70f, .48f, .76f,
                Loc.Format("settings.left_handed", "Left-Handed Controls: {0}", OnOff(s.leftHandedLayout)),
                () => _session.UpdateSettings(cfg => cfg.leftHandedLayout = !cfg.leftHandedLayout));
            Toggle(overlay, "quality", .52f, .70f, .97f, .76f,
                Loc.Format("settings.quality", "Quality Tier: {0}", QualityTierName(s.qualityTier)),
                () => _session.UpdateSettings(cfg => cfg.qualityTier = cfg.qualityTier == "Low" ? "Balanced" : cfg.qualityTier == "Balanced" ? "High" : "Low"));
            Toggle(overlay, "reduced_motion", .03f, .62f, .48f, .68f,
                Loc.Format("settings.accessibility.motion", "Reduce camera motion: {0}", OnOff(s.reducedCameraMotion)),
                () => _session.UpdateSettings(cfg => cfg.reducedCameraMotion = !cfg.reducedCameraMotion));
            Toggle(overlay, "contrast", .52f, .62f, .97f, .68f,
                Loc.Format("settings.accessibility.contrast", "High contrast: {0}", OnOff(s.highContrast)),
                () => _session.UpdateSettings(cfg => cfg.highContrast = !cfg.highContrast), a11yId: "settings.contrast");

            // Audio buses (ISS-030): master scales everything, the three buses scale themselves.
            Toggle(overlay, "volume_master", .03f, .54f, .48f, .60f,
                Loc.Format("settings.audio.master", "Master volume: {0:0}%", s.masterVolume * 100f),
                () => _session.UpdateSettings(cfg => cfg.masterVolume = NextStep(cfg.masterVolume)));
            Toggle(overlay, "volume_sfx", .52f, .54f, .97f, .60f,
                Loc.Format("settings.audio.sfx", "Effects: {0:0}%", s.sfxVolume * 100f),
                () => _session.UpdateSettings(cfg => cfg.sfxVolume = NextStep(cfg.sfxVolume)));
            Toggle(overlay, "volume_ambient", .03f, .46f, .48f, .52f,
                Loc.Format("settings.audio.ambient", "Ambience: {0:0}%", s.ambientVolume * 100f),
                () => _session.UpdateSettings(cfg => cfg.ambientVolume = NextStep(cfg.ambientVolume)));
            Toggle(overlay, "volume_ui", .52f, .46f, .97f, .52f,
                Loc.Format("settings.audio.ui", "Interface: {0:0}%", s.uiVolume * 100f),
                () => _session.UpdateSettings(cfg => cfg.uiVolume = NextStep(cfg.uiVolume)), a11yId: "settings.audio");

            // Phase H4: a touch laptop (or a player who prefers pads) can bring the thumbs back on a desktop;
            // the row shows the platform default until it is touched.
            _touchToggle = PrototypeUi.Button(overlay, TouchDriveLabel(),
                new Vector2(.52f, .38f), new Vector2(.97f, .44f));
            _touchToggle.onClick.AddListener(CycleTouchDrive);

            // REM-010: the language row cycles only the tables this build actually ships, so a
            // single-language build shows a label that reads "English" and nothing to mis-tap.
            var language = PrototypeUi.Button(overlay,
                Loc.Format("settings.language", "Language: {0}", Loc.DisplayName(s.language)),
                new Vector2(.03f, .38f), new Vector2(.48f, .44f));
            language.onClick.AddListener(() =>
            {
                _session.UpdateSettings(cfg => cfg.language = NextLanguage(cfg.language));
                ApplySettingsToUi();
                ShowSettingsOverlay();
            });
            language.interactable = Loc.Languages.Count > 1;
            AccessibleControl.Apply(language, "settings.language", overlay.GetComponentInParent<Canvas>());

            // Phase F2: the steering mode is a cycle, not three switches — one row, one thumb.
            var steering = PrototypeUi.Button(overlay,
                Loc.Format("settings.steering", "Steering: {0}", SteeringModeName(CurrentSteeringMode)),
                new Vector2(.52f, .38f), new Vector2(.97f, .44f));
            steering.onClick.AddListener(() =>
            {
                var next = SteeringInputRules.Next(CurrentSteeringMode);
                _session.UpdateSettings(cfg => cfg.steeringMode = SteeringInputRules.ToSetting(next));
                ApplySteeringMode();
                ApplySettingsToUi();
                ShowSettingsOverlay();
            });
            AccessibleControl.Apply(steering, "settings.steering", overlay.GetComponentInParent<Canvas>());

            // Phase E4 (KI-066): captions for audio cues, persisted in SettingsFile.subtitlesEnabled.
            Toggle(overlay, "subtitles", .03f, .30f, .48f, .36f,
                Loc.Format("settings.subtitles", "Subtitles & captions: {0}", OnOff(s.subtitlesEnabled)),
                () => _session.UpdateSettings(cfg => cfg.subtitlesEnabled = !cfg.subtitlesEnabled),
                a11yId: "settings.subtitles");

            PrototypeUi.Label(overlay, Loc.Format("settings.tide", "Current Wetlands Tide: {0}", TideName(_session.CurrentTideState)),
                new Vector2(.52f, .30f), new Vector2(.97f, .36f), 18).alignment = TextAnchor.MiddleLeft;
            PrototypeUi.Button(overlay, Loc.Get("settings.tide.low", "Rest → Low Tide"), new Vector2(.03f, .19f), new Vector2(.48f, .26f))
                .onClick.AddListener(() => { _session.WaitForTide(Wayfinder.World.WetlandWaterState.LowWater); ShowSettingsOverlay(); });
            PrototypeUi.Button(overlay, Loc.Get("settings.tide.high", "Rest → High Tide"), new Vector2(.52f, .19f), new Vector2(.97f, .26f))
                .onClick.AddListener(() => { _session.WaitForTide(Wayfinder.World.WetlandWaterState.HighWater); ShowSettingsOverlay(); });

            // Phase F1: feel settings. Haptics is the motor switch; Auto Drivetrain is the casual
            // assist that engages 4H by itself when the rig bogs down.
            Toggle(overlay, "haptics", .03f, .13f, .48f, .19f,
                Loc.Format("settings.haptics", "Haptics: {0}", OnOff(s.hapticsEnabled)),
                () => _session.UpdateSettings(cfg => cfg.hapticsEnabled = !cfg.hapticsEnabled),
                a11yId: "settings.haptics");
            Toggle(overlay, "drivetrain_auto", .52f, .13f, .97f, .19f,
                Loc.Format("settings.drivetrain.auto", "Auto drivetrain: {0}", OnOff(s.autoDrivetrain)),
                () => _session.UpdateSettings(cfg => cfg.autoDrivetrain = !cfg.autoDrivetrain),
                a11yId: "settings.drivetrain.auto");
            // Phase I4: the climate pace. Calm ≈ 18 min a cycle, Dynamic ≈ 10, Dramatic ≈ 6; the setting is
            // persisted as a string so a v2 save from before this phase still loads (as Dynamic).
            Toggle(overlay, "climate", .03f, .05f, .48f, .12f,
                Loc.Format("settings.climate", "Climate pace: {0}", ClimatePaceName(s.climatePace)),
                () =>
                {
                    var next = DynamicClimateRules.Next(DynamicClimateRules.Parse(s.climatePace));
                    _session.UpdateSettings(cfg => cfg.climatePace = DynamicClimateRules.ToSetting(next));
                    if (_visualFidelity != null) _visualFidelity.SetClimatePace(next);
                },
                a11yId: "settings.climate");

            PrototypeUi.Button(overlay, Loc.Get("settings.back", "Back to Garage"), new Vector2(.76f, .05f), new Vector2(.97f, .12f))
                .onClick.AddListener(ShowGarage);
        }

        /// <summary>The localized name of a climate pace (Phase I4), for the settings row.</summary>
        static string ClimatePaceName(string pace)
        {
            switch (DynamicClimateRules.Parse(pace))
            {
                case ClimatePace.Calm: return Loc.Get("settings.climate.calm", "Calm");
                case ClimatePace.Dramatic: return Loc.Get("settings.climate.dramatic", "Dramatic");
                default: return Loc.Get("settings.climate.dynamic", "Dynamic");
            }
        }

        /// <summary>
        /// One settings row: rebuilds the overlay after the change so every label stays in
        /// sync (the overlay is cheap and never mid-animation).
        /// </summary>
        void Toggle(RectTransform overlay, string id, float x0, float y0, float x1, float y1, string label,
            UnityEngine.Events.UnityAction change, string a11yId = null)
        {
            var button = PrototypeUi.Button(overlay, label, new Vector2(x0, y0), new Vector2(x1, y1));
            button.onClick.AddListener(() =>
            {
                change();
                ApplySettingsToUi();
                ShowSettingsOverlay();
            });
            if (a11yId != null) AccessibleControl.Apply(button, a11yId, overlay.GetComponentInParent<Canvas>());
            else button.gameObject.name = "Settings · " + id;
        }

        /// <summary>
        /// The language after one press: the next table this build ships, wrapping to English.
        /// With one table loaded there is nothing to cycle, so the row stays on English.
        /// </summary>
        static string NextLanguage(string current)
        {
            var languages = Loc.Languages;
            if (languages == null || languages.Count < 2) return Loc.FallbackLanguage;
            int index = 0;
            for (int i = 0; i < languages.Count; i++)
            {
                if (!string.Equals(languages[i], current, StringComparison.Ordinal)) continue;
                index = i;
                break;
            }
            return languages[(index + 1) % languages.Count];
        }

        static string SteeringModeName(SteeringMode mode)
        {
            switch (mode)
            {
                case SteeringMode.Wheel: return Loc.Get("settings.steering.wheel", "Virtual wheel");
                case SteeringMode.Tilt: return Loc.Get("settings.steering.tilt", "Tilt");
                default: return Loc.Get("settings.steering.buttons", "Buttons");
            }
        }

        /// <summary>
        /// Phase G3 (KI-066): the quality tier used to be printed as the raw save value ("Low"/"Balanced"/"High"),
        /// which put untranslated English inside a translated sentence. The three names are now loc keys.
        /// </summary>
        static string QualityTierName(string tier)
        {
            switch (tier)
            {
                case "Low": return Loc.Get("settings.quality.low", "Low");
                case "High": return Loc.Get("settings.quality.high", "High");
                default: return Loc.Get("settings.quality.balanced", "Balanced");
            }
        }

        /// <summary>The tide line printed the enum itself ("LowWater"). Now a real, translated phrase.</summary>
        static string TideName(WetlandWaterState state) =>
            state == WetlandWaterState.HighWater
                ? Loc.Get("settings.tide.state.high", "High Water")
                : Loc.Get("settings.tide.state.low", "Low Water");

        static string OnOff(bool value) =>
            value ? Loc.Get("settings.on", "On") : Loc.Get("settings.off", "Off");

        /// <summary>0 → 25 → 50 → 75 → 100 → 0 %, the same stepping the UI scale button uses.</summary>
        static float NextStep(float volume) =>
            Mathf.Clamp01(volume + 0.25f) > volume + 0.001f ? Mathf.Clamp01(volume + 0.25f) : 1f;

        /// <summary>§10.4 sell-back (40 %, rounded down): first tap arms, second tap sells one unit (critical save).</summary>
        void SellButton(RectTransform overlay, GarageModel.StackRow stack, bool fromCargo, float y)
        {
            string key = (fromCargo ? "cargo:" : "storage:") + stack.ItemId;
            string item = stack.ItemId;
            var sell = PrototypeUi.Button(overlay, !stack.Sellable ? "—" : _armedSellKey == key ? "Confirm?" : $"Sell +{stack.SellPriceEach}",
                new Vector2(.75f, y - .045f), new Vector2(.84f, y - .005f));
            sell.interactable = stack.Sellable;
            sell.onClick.AddListener(() =>
            {
                if (_armedSellKey != key)
                {
                    _armedSellKey = key;
                    ShowGarage();
                    return;
                }
                _armedSellKey = string.Empty;
                Act(_session.SellItems(item, 1, fromCargo));
            });
        }

        void Act(CommandResult result)
        {
            if (!result.Success) _toasts.Enqueue(string.IsNullOrEmpty(result.Detail) ? result.Reason.ToString() : result.Detail);
            ApplySessionToVehicle();
            ShowGarage();
        }

        void OnDepart()
        {
            var result = _session.Depart();
            if (!result.Success)
            {
                _toasts.Enqueue(result.Detail);
                return;
            }
            PlaceVehicle(_session.ResumePose);
            ApplySessionToVehicle();
            ShowDrive();
        }

        void GoToTitle()
        {
            Time.timeScale = 1f;
            if (_host != null) _host.CloseSession();
            SceneManager.LoadScene("Title");
        }

        void OnDestroy()
        {
            if (_lifecycle != null) _lifecycle.OnSuspendRequested -= OnSuspend;
            _screenReader?.Detach();
            _mapPresenter?.Dispose();
            Time.timeScale = 1f;
        }
    }
}
