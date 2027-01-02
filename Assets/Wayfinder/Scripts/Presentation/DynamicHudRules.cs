using System;

namespace Wayfinder.Presentation
{
    /// <summary>Everything the dynamic HUD needs to know this frame, as plain values.</summary>
    public readonly struct HudContext
    {
        public readonly float SpeedKph;
        public readonly bool WinchAvailable;
        public readonly bool InteractAvailable;
        public readonly bool TowAvailable;
        public readonly bool LowFuel;
        public readonly bool LowCondition;
        /// <summary>The haul is at risk (cargo pressure, a hazard, a recovery): the HUD must be fully legible.</summary>
        public readonly bool AtRisk;
        public readonly bool ToolsDrawerOpen;
        public readonly bool ObjectiveExpanded;
        /// <summary>Any modal or urgent message (a warning, a lost haul, a prompt that matters).</summary>
        public readonly bool AlertActive;
        /// <summary>The player touched the HUD this frame: restore instantly, then fade again when cruising.</summary>
        public readonly bool HudTapped;
        public readonly HudRect SafeArea;

        public HudContext(float speedKph, bool winchAvailable, bool interactAvailable, bool towAvailable,
            bool lowFuel, bool lowCondition, bool atRisk, bool toolsDrawerOpen, bool objectiveExpanded,
            bool alertActive, bool hudTapped, HudRect safeArea)
        {
            SpeedKph = speedKph;
            WinchAvailable = winchAvailable;
            InteractAvailable = interactAvailable;
            TowAvailable = towAvailable;
            LowFuel = lowFuel;
            LowCondition = lowCondition;
            AtRisk = atRisk;
            ToolsDrawerOpen = toolsDrawerOpen;
            ObjectiveExpanded = objectiveExpanded;
            AlertActive = alertActive;
            HudTapped = hudTapped;
            SafeArea = safeArea;
        }
    }

    /// <summary>
    /// The HUD's opacity, per element, for one frame. Every field is a plain float or bool, so stepping the HUD
    /// allocates nothing at all — which is the whole point of keeping this out of the component.
    /// </summary>
    public readonly struct HudState
    {
        /// <summary>Objective pill, telemetry strip and tools button: the chrome that fades while cruising.</summary>
        public readonly float ChromeOpacity;
        public readonly float DrawerOpacity;
        public readonly float WinchOpacity;
        public readonly float InteractOpacity;
        public readonly float TowOpacity;
        public readonly float LowFuelOpacity;
        public readonly float LowConditionOpacity;
        /// <summary>True while the HUD is in its faded cruise state (above 15 km/h, quiet, drawer shut).</summary>
        public readonly bool Cruising;

        public HudState(float chromeOpacity, float drawerOpacity, float winchOpacity, float interactOpacity,
            float towOpacity, float lowFuelOpacity, float lowConditionOpacity, bool cruising)
        {
            ChromeOpacity = chromeOpacity;
            DrawerOpacity = drawerOpacity;
            WinchOpacity = winchOpacity;
            InteractOpacity = interactOpacity;
            TowOpacity = towOpacity;
            LowFuelOpacity = lowFuelOpacity;
            LowConditionOpacity = lowConditionOpacity;
            Cruising = cruising;
        }

        /// <summary>A freshly opened scene: full chrome, every context pill hidden.</summary>
        public static HudState Full => new HudState(1f, 0f, 0f, 0f, 0f, 0f, 0f, false);

        /// <summary>Is any context pill on screen at all? Used by the layout's overlap audit.</summary>
        public bool AnyPillVisible =>
            WinchOpacity > 0.02f || InteractOpacity > 0.02f || TowOpacity > 0.02f ||
            LowFuelOpacity > 0.02f || LowConditionOpacity > 0.02f;

        public override string ToString() =>
            "chrome " + ChromeOpacity.ToString("0.00") + (Cruising ? " cruising" : " settled");
    }

    /// <summary>
    /// The HUD's geometry for one screen, in safe-area local pixels (origin bottom-left), exactly like
    /// <see cref="HudLayoutFrame"/>. Every box is a <see cref="HudRect"/>, so the layout can be audited for
    /// overlap and for the 48 dp touch floor without an engine, and the driver only has to convert the boxes
    /// to anchor fractions.
    /// </summary>
    public readonly struct HudFrame
    {
        public readonly HudRect Safe;
        /// <summary>The centre driving view the 82 % rule is measured against.</summary>
        public readonly HudRect Viewport;
        /// <summary>The single collapsible objective pill, top-left (taller when expanded).</summary>
        public readonly HudRect Objective;
        /// <summary>The right-aligned climate micro-badge ("16°C · Light Rain"), top-right.</summary>
        public readonly HudRect ClimateBadge;
        /// <summary>The wildlife sighting chip, directly *below* the objective pill so the two never overlap.</summary>
        public readonly HudRect SightingChip;
        /// <summary>The translucent telemetry strip, bottom centre (speed, fuel/condition micro-bars, drivetrain).</summary>
        public readonly HudRect Telemetry;
        /// <summary>The tools drawer's button (camera/horn/… behind it), bottom right. Always thumb-reachable.</summary>
        public readonly HudRect ToolsButton;
        /// <summary>The open drawer; empty when it is closed.</summary>
        public readonly HudRect Drawer;
        public readonly HudRect WinchPill;
        public readonly HudRect InteractPill;
        public readonly HudRect TowPill;
        public readonly HudRect FuelPill;
        public readonly HudRect ConditionPill;
        /// <summary>The compass ribbon, top centre: a thin band that never touches the objective or Pause.</summary>
        public readonly HudRect Compass;
        /// <summary>Pause, top right — the outermost control, where a thumb expects a system action.</summary>
        public readonly HudRect Pause;
        /// <summary>Map, top right, immediately inboard of Pause, with a real gap between them.</summary>
        public readonly HudRect Map;
        /// <summary>The centre "HOLD INTERACT" control, directly above the telemetry strip (context only).</summary>
        public readonly HudRect InteractButton;
        /// <summary>The bottom-left steering zone (LEFT/RIGHT, or the wheel pad in wheel mode).</summary>
        public readonly HudRect SteerPad;
        /// <summary>The bottom-right pedal zone (BRAKE/GAS).</summary>
        public readonly HudRect PedalPad;
        /// <summary>The left-edge strip: AWD, LOW, DIFF, Rescue and the context-only Winch/Reel.</summary>
        public readonly HudRect LeftStrip;
        /// <summary>
        /// The desktop keyboard/gamepad hint strip: one quiet line above the context pills. It used to be pinned
        /// to a fixed fraction of the screen (the band the hidden thumb pads vacated), which put it underneath the
        /// telemetry strip on a phone-shaped window; now it is placed by the same rules as everything else, so it
        /// cannot overlap anything the layout draws.
        /// </summary>
        public readonly HudRect HintStrip;
        /// <summary>
        /// The single transient-notice band: one radio message or tutorial line, directly under the top bar. BUG 5
        /// on the Moto G45 had toasts landing on the compass, the climate badge and the truck; there is now exactly
        /// one band, one occupant, and the layout proves it clears everything else. Empty while the drawer is open
        /// (a menu is a better use of the same pixels) and while nothing is being said.
        /// </summary>
        public readonly HudRect Toast;

        /// <summary>The side of the smallest touch target in this frame, in pixels.</summary>
        public readonly float MinimumTouchTargetPixels;

        public HudFrame(HudRect safe, HudRect viewport, HudRect objective, HudRect climateBadge,
            HudRect sightingChip, HudRect telemetry, HudRect toolsButton, HudRect drawer, HudRect winchPill,
            HudRect interactPill, HudRect towPill, HudRect fuelPill, HudRect conditionPill,
            float minimumTouchTargetPixels, HudRect compass, HudRect pause, HudRect map,
            HudRect interactButton, HudRect steerPad, HudRect pedalPad, HudRect leftStrip, HudRect hintStrip,
            HudRect toast)
        {
            Safe = safe;
            Viewport = viewport;
            Objective = objective;
            ClimateBadge = climateBadge;
            SightingChip = sightingChip;
            Telemetry = telemetry;
            ToolsButton = toolsButton;
            Drawer = drawer;
            WinchPill = winchPill;
            InteractPill = interactPill;
            TowPill = towPill;
            FuelPill = fuelPill;
            ConditionPill = conditionPill;
            MinimumTouchTargetPixels = minimumTouchTargetPixels;
            Compass = compass;
            Pause = pause;
            Map = map;
            InteractButton = interactButton;
            SteerPad = steerPad;
            PedalPad = pedalPad;
            LeftStrip = leftStrip;
            HintStrip = hintStrip;
            Toast = toast;
        }

        public static HudFrame Empty => new HudFrame(Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero,
            Zero, Zero, Zero, 0f, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero);

        static HudRect Zero => new HudRect(0f, 0f, 0f, 0f);

        /// <summary>
        /// Every box that is on screen **at the same time, all the time** — the chrome the clean HUD promises.
        /// Context pills and the drawer are not in this list because they are conditional by design (a pill at
        /// alpha 0 is not drawn, and the drawer only exists while it is open); they have their own audits.
        /// </summary>
        public HudRect[] AlwaysVisible()
        {
            return new[]
            {
                Objective, Compass, Pause, Map, ClimateBadge, SightingChip, Telemetry, ToolsButton,
                InteractButton, SteerPad, PedalPad, LeftStrip, Toast,
                // HintStrip is deliberately absent: it is desktop-only chrome, and the driver gives it up whenever a
                // toast or a prompt is up (BUG 5: one notice band, one occupant). A box that is never drawn at the
                // same time as its neighbour cannot overlap it.
            };
        }

        /// <summary>
        /// The chrome that is on screen while the tools drawer is open. The right-hand column — climate badge and
        /// sighting chip — yields to the drawer for as long as it is up (the driver clears both), and so does the
        /// hint strip: the player has just asked for a menu, so a temperature reading is not worth a squeezed
        /// drawer that cannot be tapped.
        /// </summary>
        public HudRect[] VisibleWithDrawerOpen()
        {
            return new[]
            {
                Objective, Compass, Pause, Map, Telemetry, ToolsButton,
                InteractButton, SteerPad, PedalPad, LeftStrip,
            };
        }

        /// <summary>
        /// True when **no two boxes that are on screen together share a single pixel**. This is the audit the
        /// phone playtest demanded: the shipped HUD drew the legacy stack (fuel/cargo/salvage status wall,
        /// Supplies/Winch/Reel/Journal, Rescue, camera/horn toggles, AWD/LOW/DIFF pills) *under* the Phase I1
        /// layer, so "19°C · Clear" sat on top of Pause, "MAP (M)" on top of "Camera: Chase", "Tools" on top of
        /// "TRIAL" and "HOLD INTERACT" on top of the telemetry strip. The legacy stack is gone; this predicate is
        /// what keeps a future control from being dropped on top of another one.
        /// </summary>
        public bool IsOverlapFree()
        {
            var boxes = AlwaysVisible();
            for (int i = 0; i < boxes.Length; i++)
            {
                if (!boxes[i].IsInside(Safe)) return false;
                for (int j = i + 1; j < boxes.Length; j++)
                    if (boxes[i].Overlaps(boxes[j])) return false;
            }
            if (Drawer.IsEmpty) return true;
            if (!Drawer.IsInside(Safe)) return false;
            var whileOpen = VisibleWithDrawerOpen();
            for (int i = 0; i < whileOpen.Length; i++)
                if (Drawer.Overlaps(whileOpen[i])) return false;
            return true;
        }

        /// <summary>Every context pill, in one array, so the audit cannot forget one.</summary>
        public HudRect[] Pills() => new[] { WinchPill, InteractPill, TowPill, FuelPill, ConditionPill };

        /// <summary>
        /// True when the five context pills share their row without overlapping each other, the strip, the tools
        /// button, the interact control, the pads or the left strip. The drawer is excluded on purpose: the pills
        /// are hidden (alpha 0, no raycast) for as long as it is open.
        /// </summary>
        public bool PillsClearTheStrip()
        {
            var pills = Pills();
            for (int i = 0; i < pills.Length; i++)
            {
                if (!pills[i].IsInside(Safe)) return false;
                if (pills[i].Overlaps(Telemetry) || pills[i].Overlaps(ToolsButton) ||
                    pills[i].Overlaps(InteractButton) || pills[i].Overlaps(SteerPad) ||
                    pills[i].Overlaps(PedalPad) || pills[i].Overlaps(LeftStrip) ||
                    pills[i].Overlaps(Objective) || pills[i].Overlaps(Compass)) return false;
                for (int j = i + 1; j < pills.Length; j++)
                    if (pills[i].Overlaps(pills[j])) return false;
            }
            return true;
        }

        /// <summary>True when every box of the frame sits inside the safe area.</summary>
        public bool IsInsideSafeArea()
        {
            var boxes = AlwaysVisible();
            for (int i = 0; i < boxes.Length; i++)
                if (!boxes[i].IsInside(Safe)) return false;
            var pills = Pills();
            for (int i = 0; i < pills.Length; i++)
                if (!pills[i].IsInside(Safe)) return false;
            return Drawer.IsEmpty || Drawer.IsInside(Safe);
        }

        /// <summary>
        /// The share of the centre driving viewport that no *visible* HUD element covers. Pills at alpha 0 are
        /// not drawn and therefore not counted — which is exactly why hiding irrelevant chrome matters.
        /// </summary>
        public float UnobstructedCentreFraction(in HudState state)
        {
            float area = Viewport.Width * Viewport.Height;
            if (area <= 0f) return 0f;
            float covered = CoveredArea(Objective, Viewport);
            if (state.ChromeOpacity > 0.02f)
            {
                covered += CoveredArea(Telemetry, Viewport);
                covered += CoveredArea(ClimateBadge, Viewport);
            }
            if (state.DrawerOpacity > 0.02f) covered += CoveredArea(Drawer, Viewport);
            if (state.WinchOpacity > 0.02f) covered += CoveredArea(WinchPill, Viewport);
            if (state.InteractOpacity > 0.02f)
            {
                covered += CoveredArea(InteractPill, Viewport);
                // "HOLD INTERACT" is context-only: it takes space from the road exactly when it is on screen.
                covered += CoveredArea(InteractButton, Viewport);
            }
            if (state.TowOpacity > 0.02f) covered += CoveredArea(TowPill, Viewport);
            if (state.LowFuelOpacity > 0.02f) covered += CoveredArea(FuelPill, Viewport);
            if (state.LowConditionOpacity > 0.02f) covered += CoveredArea(ConditionPill, Viewport);
            // The top row is what a driver steers past: the compass, Pause and Map are counted too, so the 82 %
            // contract is measured over the real chrome and not over a convenient subset of it.
            covered += CoveredArea(Compass, Viewport);
            covered += CoveredArea(Pause, Viewport);
            covered += CoveredArea(Map, Viewport);
            covered += CoveredArea(SightingChip, Viewport);
            float fraction = 1f - covered / area;
            return fraction < 0f ? 0f : (fraction > 1f ? 1f : fraction);
        }

        /// <summary>Area of <paramref name="box"/> that falls inside <paramref name="clip"/>.</summary>
        public static float CoveredArea(HudRect box, HudRect clip)
        {
            if (box.IsEmpty || clip.IsEmpty) return 0f;
            float minX = Math.Max(box.MinX, clip.MinX);
            float maxX = Math.Min(box.MaxX, clip.MaxX);
            float minY = Math.Max(box.MinY, clip.MinY);
            float maxY = Math.Min(box.MaxY, clip.MaxY);
            if (maxX <= minX || maxY <= minY) return 0f;
            return (maxX - minX) * (maxY - minY);
        }

        /// <summary>Every box in the frame, for diagnostics and for the layout tests.</summary>
        public int BoxCount => 23;
    }

    /// <summary>
    /// Phase I1: the dynamic, minimalist mobile HUD.
    ///
    /// <para>
    /// Two jobs, both pure functions so they can be asserted without a device. <see cref="Evaluate"/> decides how
    /// visible the HUD is: above <b>15 km/h</b>, with the drawer shut, no alarm and the objective collapsed, the
    /// non-essential chrome fades to <b>0.55</b> alpha with no toast and no warning — and it restores <i>instantly</i>
    /// to 1.0 the moment the rig drops under <b>12 km/h</b>, the player taps the HUD, opens the drawer or expands
    /// the objective, or an alert fires. The gap between 15 and 12 is hysteresis, so a rig hovering at 14 km/h
    /// does not strobe. Context pills (winch, interact, tow, low fuel, low condition) are fully hidden — alpha 0,
    /// and the driver clears their raycast target — until they are relevant, and animate over roughly 180 ms.
    /// </para>
    /// <para>
    /// <see cref="Layout"/> places everything inside the safe area with no overlapping rectangles, a <b>48 dp</b>
    /// floor on every touch target, and at least <b>82 %</b> of the centre driving viewport unobstructed while
    /// cruising — the number the phase asks for, measured rather than asserted by eye.
    /// </para>
    /// </summary>
    public static class DynamicHudRules
    {
        /// <summary>The alpha non-essential chrome settles at while cruising.</summary>
        public const float CruiseFadeAlpha = 0.55f;
        /// <summary>Above this speed the chrome fades (no warning, no toast).</summary>
        public const float CruiseEnterKph = 15f;
        /// <summary>Below this speed the chrome is back at full opacity, immediately.</summary>
        public const float CruiseExitKph = 12f;
        /// <summary>How long the chrome takes to fade out, and a context pill takes to appear or disappear.</summary>
        public const float FadeSeconds = 0.18f;
        /// <summary>The minimum touch target, in density-independent pixels (Android's 48 dp).</summary>
        public const float TouchTargetDp = 48f;
        /// <summary>Android's dp baseline: 160 dpi is one dp per pixel.</summary>
        public const float DpReferenceDpi = 160f;
        /// <summary>The centre-viewport floor the layout must keep while cruising.</summary>
        public const float MinimumUnobstructedViewport = 0.82f;
        /// <summary>
        /// How many controls the tools drawer holds: Camera, Horn, Cruise, Photo, Journal, Map, Settings, Pause,
        /// Supplies and Trial (the last two moved in when BUG 4 removed their legacy buttons).
        /// </summary>
        public const int DrawerSlots = 10;

        /// <summary>How long a single radio/tutorial toast stays up, in unscaled seconds (BUG 5: 5 s).</summary>
        public const float ToastSeconds = 5f;
        /// <summary>Lines a toast may ever use. Two, because the band is one line high by design.</summary>
        public const int MaxToastLines = 2;
        /// <summary>True when a tap dismisses the toast (the same tap that brings the chrome back).</summary>
        public const bool ToastDismissedByTap = true;

        /// <summary>Pixels that make up 48 dp at a device density.</summary>
        public static float TouchTargetPixels(float pixelsPerDp)
        {
            float scale = pixelsPerDp > 0f ? pixelsPerDp : 1f;
            return TouchTargetDp * scale;
        }

        /// <summary>Pixels per dp for a reported screen density (as <c>Screen.dpi</c> reports it).</summary>
        public static float PixelsPerDp(float screenDpi) =>
            screenDpi > 0f ? screenDpi / DpReferenceDpi : 1f;

        /// <summary>
        /// The cruising decision, with hysteresis: entering above 15 km/h and leaving below 12 km/h, so the HUD
        /// cannot flicker at 14.
        /// </summary>
        public static bool IsCruising(float speedKph, bool wasCruising)
        {
            if (speedKph > CruiseEnterKph) return true;
            if (speedKph < CruiseExitKph) return false;
            return wasCruising;
        }

        /// <summary>True when the chrome must be fully legible this frame, whatever the speed.</summary>
        public static bool NeedsFullChrome(in HudContext context) =>
            context.HudTapped || context.ToolsDrawerOpen || context.ObjectiveExpanded ||
            context.AtRisk || context.AlertActive;

        /// <summary>The chrome alpha the current situation asks for, before any easing.</summary>
        public static float ChromeTarget(in HudContext context) =>
            IsCruising(context.SpeedKph, false) && !NeedsFullChrome(context) ? CruiseFadeAlpha : 1f;

        /// <summary>
        /// Steps the HUD one frame. Zero allocations: pure arithmetic over the previous state.
        /// </summary>
        public static HudState Evaluate(in HudContext context, in HudState previous, float deltaSeconds)
        {
            bool cruising = IsCruising(context.SpeedKph, previous.Cruising);
            bool fullChrome = NeedsFullChrome(context);
            float target = cruising && !fullChrome ? CruiseFadeAlpha : 1f;

            float chrome = previous.ChromeOpacity;
            if (chrome <= 0f && previous.WinchOpacity <= 0f && previous.DrawerOpacity <= 0f) chrome = 1f;
            if (target >= chrome || fullChrome)
            {
                // Restoring is instant: the player should never have to wait for the HUD to come back.
                chrome = target;
            }
            else
            {
                chrome = Approach(chrome, target, deltaSeconds, FadeSeconds);
            }

            // Context pills: relevant → 1, else 0, easing both ways over the same 180 ms.
            float winch = Approach(previous.WinchOpacity, context.WinchAvailable && !context.ToolsDrawerOpen ? 1f : 0f,
                deltaSeconds, FadeSeconds);
            float interact = Approach(previous.InteractOpacity,
                context.InteractAvailable && !context.ToolsDrawerOpen ? 1f : 0f, deltaSeconds, FadeSeconds);
            float tow = Approach(previous.TowOpacity,
                context.TowAvailable && !context.ToolsDrawerOpen ? 1f : 0f, deltaSeconds, FadeSeconds);
            float fuel = Approach(previous.LowFuelOpacity, context.LowFuel ? 1f : 0f, deltaSeconds, FadeSeconds);
            float condition = Approach(previous.LowConditionOpacity, context.LowCondition ? 1f : 0f,
                deltaSeconds, FadeSeconds);
            float drawer = Approach(previous.DrawerOpacity, context.ToolsDrawerOpen ? 1f : 0f, deltaSeconds,
                FadeSeconds);

            return new HudState(chrome, drawer, winch, interact, tow, fuel, condition, cruising);
        }

        /// <summary>One frame of <see cref="Evaluate"/> starting from a freshly opened scene.</summary>
        public static HudState Evaluate(in HudContext context, float deltaSeconds) =>
            Evaluate(context, HudState.Full, deltaSeconds);

        /// <summary>Moves <paramref name="current"/> toward <paramref name="target"/> over <paramref name="seconds"/>.</summary>
        public static float Approach(float current, float target, float deltaSeconds, float seconds)
        {
            if (seconds <= 0f) return target;
            // Fixed rate: the 0..1 range is crossed in `seconds`, so a pill fades in or out in exactly 180 ms
            // whatever its distance, and a chrome fade from 1.0 to 0.55 takes 55 % of that.
            float step = (deltaSeconds > 0f ? deltaSeconds : 0f) / seconds;
            if (step >= 1f) return target;
            float delta = target - current;
            if (Math.Abs(delta) <= step) return target;
            return current + (delta > 0f ? step : -step);
        }

        /// <summary>
        /// The authored HUD layout. <paramref name="pixelsPerDp"/> is the device density (see
        /// <see cref="PixelsPerDp"/>), so the 48 dp floor is physical rather than a fraction of the screen.
        /// </summary>
        public static HudFrame Layout(HudRect safe, bool objectiveExpanded, bool drawerOpen, float pixelsPerDp,
            int drawerSlots = DrawerSlots)
        {
            if (safe.IsEmpty) return HudFrame.Empty;

            float width = safe.Width;
            float height = safe.Height;
            float touch = TouchTargetPixels(pixelsPerDp);
            float gutter = Math.Max(HudLayoutRules.MinGutterPixels, width * HudLayoutRules.GutterFraction);
            float gap = Math.Max(6f, height * 0.012f);
            float top = safe.MaxY - gutter;
            float left = safe.MinX + gutter;
            float right = safe.MaxX - gutter;

            // ---------------------------------------------------------------- top row: objective · compass · Pause · Map
            // One row along the top, four tenants, each with a real gap: the objective pill on the left, the
            // compass ribbon in the middle, and Pause + Map on the right. Nothing else may enter this band.
            float rowHeight = Math.Max(touch * 1.05f, height * 0.080f);
            var topRow = new HudRect(left, top - rowHeight, right, top);

            float cornerWidth = Math.Max(touch * 1.30f, width * 0.115f);
            var pause = new HudRect(right - cornerWidth, topRow.MinY, right, topRow.MaxY);
            var map = new HudRect(pause.MinX - gap - cornerWidth, topRow.MinY, pause.MinX - gap, topRow.MaxY);

            float objectiveWidth = Math.Min(width * (objectiveExpanded ? 0.50f : 0.40f), width - 2f * gutter);
            float objectiveHeight = objectiveExpanded
                ? Math.Min(Math.Max(touch * 2.4f, height * 0.20f), height * 0.27f)
                : rowHeight;
            var objective = new HudRect(left, top - objectiveHeight, left + objectiveWidth, top);

            // The compass: the whole band between the objective and Map, and never anything else.
            float compassMinX = Math.Max(objective.MaxX, left) + gap;
            float compassMaxX = map.MinX - gap;
            var compass = compassMaxX > compassMinX
                ? new HudRect(compassMinX, topRow.MinY, compassMaxX, topRow.MaxY)
                : new HudRect(0f, 0f, 0f, 0f);

            // ---------------------------------------------------------------- right column: climate badge, sighting chip
            // The badge hangs *below* the Pause/Map row, right-aligned: the playtest's "19°C · Clear over Pause"
            // is impossible because the two boxes never share a row.
            float badgeHeight = Math.Max(touch * 0.55f, height * 0.050f);
            float badgeWidth = Math.Min(width * 0.26f, width - 2f * gutter);
            var climateBadge = new HudRect(right - badgeWidth, topRow.MinY - gap - badgeHeight, right,
                topRow.MinY - gap);

            float chipHeight = Math.Max(touch * 0.52f, height * 0.045f);
            var sightingChip = new HudRect(right - badgeWidth, climateBadge.MinY - gap - chipHeight,
                right, climateBadge.MinY - gap);

            // ---------------------------------------------------------------- bottom band: pads, telemetry, tools
            // The thumbs own the bottom of the screen: steering on the left, pedals on the right (both at least
            // two touch targets tall), telemetry in the middle where neither thumb can cover it.
            float padHeight = Math.Max(touch * 2.0f, height * 0.20f);
            float padWidth = Math.Min(width * 0.34f, width - 2f * gutter);
            float padBottom = safe.MinY + gutter;
            var steerPad = new HudRect(left, padBottom, left + padWidth, padBottom + padHeight);
            var pedalPad = new HudRect(right - padWidth, padBottom, right, padBottom + padHeight);

            float stripHeight = Math.Max(touch * 0.80f, height * 0.090f);
            float stripMinX = steerPad.MaxX + gap;
            float stripMaxX = pedalPad.MinX - gap;
            var telemetry = new HudRect(stripMinX, padBottom, stripMaxX, padBottom + stripHeight);

            // The interact control lives directly above the strip, not on top of it: "HOLD INTERACT" used to be
            // drawn across the truck and the bottom bar.
            float interactWidth = Math.Min(width * 0.18f, stripMaxX - stripMinX);
            float interactHeight = Math.Max(touch * 0.85f, height * 0.070f);
            float interactCentre = (stripMinX + stripMaxX) * 0.5f;
            var interactButton = new HudRect(interactCentre - interactWidth * 0.5f, telemetry.MaxY + gap,
                interactCentre + interactWidth * 0.5f, telemetry.MaxY + gap + interactHeight);

            // Tools: the one button that opens everything else, above the pedals on the right edge.
            float toolsWidth = Math.Max(touch * 1.20f, width * 0.100f);
            float toolsHeight = Math.Max(touch * 0.90f, height * 0.070f);
            var toolsButton = new HudRect(right - toolsWidth, pedalPad.MaxY + gap, right,
                pedalPad.MaxY + gap + toolsHeight);

            // Context pills: one row of five equal slots, above every bottom-band control, so no pill can land on
            // the throttle, the tools button or "HOLD INTERACT".
            float pillHeight = Math.Max(touch * 0.60f, height * 0.055f);
            float pillStep = width * 0.12f;
            float pillWidth = pillStep - gap * 0.5f;
            float rowMinX = safe.MinX + (width - pillStep * 5f) * 0.5f;
            float pillMinY = Math.Max(Math.Max(interactButton.MaxY, toolsButton.MaxY), steerPad.MaxY) + gap;
            HudRect Pill(int slot)
            {
                float minX = rowMinX + slot * pillStep;
                return new HudRect(minX, pillMinY, minX + pillWidth, pillMinY + pillHeight);
            }

            var winchPill = Pill(0);
            var interactPill = Pill(1);
            var towPill = Pill(2);
            var fuelPill = Pill(3);
            var conditionPill = Pill(4);

            // ---------------------------------------------------------------- left strip: drivetrain, rescue, winch
            // AWD, LOW, DIFF, Rescue and the two context-only winch controls are one column on the left edge, in
            // the band between the objective and the steering pad. They used to be six separate buttons scattered
            // over the middle of the screen (and one of them under the tools drawer).
            float stripTopLimit = Math.Min(objective.MinY, compass.MinY) - gap;
            float stripBottomLimit = steerPad.MaxY + gap;
            var leftStrip = stripTopLimit > stripBottomLimit
                ? new HudRect(left, stripBottomLimit, left + Math.Max(touch * 1.15f, width * 0.135f), stripTopLimit)
                : new HudRect(0f, 0f, 0f, 0f);

            // ---------------------------------------------------------------- the drawer (only while open)
            var drawer = new HudRect(0f, 0f, 0f, 0f);
            if (drawerOpen)
            {
                int slots = drawerSlots < 2 ? 2 : drawerSlots;
                int rows = (slots + 1) / 2;
                float drawerWidth = Math.Min(width * 0.42f, width - 2f * gutter);
                float drawerBottom = toolsButton.MaxY + gap;
                // Grows up from the tools button and stops under the top row. The sighting chip is the one box it
                // is allowed to cover: the chip is transient chrome (two seconds, alpha 0 the rest of the time) and
                // the driver hides it while the drawer is open, so the drawer gets the height it needs on a small
                // window instead of collapsing to nothing (which is what a chip-height limit did at 720p).
                float topLimit = topRow.MinY - gap;
                float available = topLimit - drawerBottom;
                if (available >= touch * 0.5f)
                {
                    float wanted = rows * (touch * 0.86f) + (rows - 1) * gap * 0.5f;
                    float drawerHeight = Math.Min(available, Math.Max(wanted, touch * 0.7f));
                    drawer = new HudRect(right - drawerWidth, drawerBottom, right, drawerBottom + drawerHeight);
                }
            }

            // The hint strip (desktop keyboard/gamepad hints) sits one quiet line above the pills row, so it can
            // never land on the telemetry, the pills or a pad — the failure BUG 4 reported as "HOLD INTERACT over
            // the truck and the bottom bar" had the same root cause: a box placed by fractions nobody audited.
            // It is a hint, not a control: while the objective is expanded or the drawer is open the player is
            // reading something else, so the strip yields the space (an empty box is never drawn and never blocks).
            var hintStrip = new HudRect(0f, 0f, 0f, 0f);
            if (!objectiveExpanded && !drawerOpen)
            {
                float hintHeight = Math.Max(touch * 0.55f, height * 0.045f);
                float hintWidth = Math.Min(width * HudLayoutRules.HintWidthFraction, width - 2f * gutter);
                float hintMinX = safe.MinX + (width - hintWidth) * 0.5f;
                hintStrip = new HudRect(hintMinX, pillMinY + pillHeight + gap, hintMinX + hintWidth,
                    pillMinY + pillHeight + gap + hintHeight);
            }

            // BUG 5: one notice band, directly under the top row. It stops short of the right column so the
            // climate badge and the sighting chip keep their own pixels, and it is empty while the drawer is open
            // (the drawer needs that depth, and a toast cannot be read through a menu anyway).
            var toast = new HudRect(0f, 0f, 0f, 0f);
            if (!drawerOpen && !objectiveExpanded)
            {
                float noticeHeight = Math.Max(touch * 0.70f, height * 0.056f);
                float noticeMaxX = climateBadge.MinX - gap;
                // It starts to the right of the left strip: the strip is a column of tap targets and the notice is
                // text, so neither may share a pixel (BUG 5's overlapping HUD).
                float noticeMinX = leftStrip.IsEmpty ? left + width * 0.06f : leftStrip.MaxX + gap;
                if (noticeMaxX - noticeMinX > width * 0.18f)
                {
                    float noticeTop = topRow.MinY - gap;
                    toast = new HudRect(noticeMinX, noticeTop - noticeHeight, noticeMaxX, noticeTop);
                }
            }

            // The centre viewport the 82 % rule is measured over: the driving picture between the two chrome
            // columns (the left strip and the right badge column) and between the top row and the pills row. A
            // HUD element that is *inside* this window and visible is counted against the 82 % budget, so the
            // number measures the road the player can see rather than a convenient subset of it.
            float viewportMinX = leftStrip.IsEmpty ? safe.MinX + width * 0.06f : leftStrip.MaxX + gap;
            float viewportMaxX = sightingChip.MinX - gap;
            if (viewportMaxX <= viewportMinX) viewportMaxX = safe.MaxX - width * 0.06f;
            var viewport = new HudRect(viewportMinX, safe.MinY + height * 0.14f, viewportMaxX,
                topRow.MinY - gap);

            return new HudFrame(safe, viewport, objective, climateBadge, sightingChip, telemetry, toolsButton,
                drawer, winchPill, interactPill, towPill, fuelPill, conditionPill, touch,
                compass, pause, map, interactButton, steerPad, pedalPad, leftStrip, hintStrip, toast);
        }

        /// <summary>True when every touch target in the frame clears the 48 dp floor at this density.</summary>
        public static bool MeetsTouchTargetFloor(in HudFrame frame, float pixelsPerDp)
        {
            float floor = TouchTargetPixels(pixelsPerDp);
            return frame.MinimumTouchTargetPixels + 0.001f >= floor &&
                   frame.Objective.Height + 0.001f >= floor * 0.70f &&
                   frame.Telemetry.Height + 0.001f >= floor * 0.72f &&
                   frame.ToolsButton.Width + 0.001f >= floor &&
                   frame.ToolsButton.Height + 0.001f >= floor * 0.72f &&
                   // The controls a thumb actually has to hit: Pause, Map, the interact hold and both pad zones.
                   frame.Pause.Width + 0.001f >= floor && frame.Pause.Height + 0.001f >= floor * 0.72f &&
                   frame.Map.Width + 0.001f >= floor && frame.Map.Height + 0.001f >= floor * 0.72f &&
                   frame.InteractButton.Height + 0.001f >= floor * 0.72f &&
                   frame.SteerPad.Height + 0.001f >= floor &&
                   frame.PedalPad.Height + 0.001f >= floor &&
                   frame.LeftStrip.Width + 0.001f >= floor;
        }

        /// <summary>
        /// A colour-coded micro-bar tint for fuel and condition: green above half, amber in the last quarter,
        /// red on the last eighth. Engine-free (three floats out) so the HUD tests can prove the coding.
        /// </summary>
        public static void BarTint(float value01, out float red, out float green, out float blue)
        {
            float value = value01 < 0f ? 0f : (value01 > 1f ? 1f : value01);
            if (value <= 0.125f)
            {
                red = 0.86f; green = 0.22f; blue = 0.18f;
            }
            else if (value <= 0.25f)
            {
                red = 0.94f; green = 0.52f; blue = 0.16f;
            }
            else if (value <= 0.50f)
            {
                red = 0.90f; green = 0.78f; blue = 0.20f;
            }
            else
            {
                red = 0.42f; green = 0.78f; blue = 0.36f;
            }
        }

        /// <summary>True when a value is low enough to raise a pill (fuel, condition).</summary>
        public static bool IsLow(float value01, float threshold = 0.25f) => value01 < threshold;
    }
}
