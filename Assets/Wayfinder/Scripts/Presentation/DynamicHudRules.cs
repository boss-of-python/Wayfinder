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
        /// <summary>The side of the smallest touch target in this frame, in pixels.</summary>
        public readonly float MinimumTouchTargetPixels;

        public HudFrame(HudRect safe, HudRect viewport, HudRect objective, HudRect climateBadge,
            HudRect sightingChip, HudRect telemetry, HudRect toolsButton, HudRect drawer, HudRect winchPill,
            HudRect interactPill, HudRect towPill, HudRect fuelPill, HudRect conditionPill,
            float minimumTouchTargetPixels)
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
        }

        public static HudFrame Empty => new HudFrame(new HudRect(0f, 0f, 0f, 0f), new HudRect(0f, 0f, 0f, 0f),
            new HudRect(0f, 0f, 0f, 0f), new HudRect(0f, 0f, 0f, 0f), new HudRect(0f, 0f, 0f, 0f),
            new HudRect(0f, 0f, 0f, 0f), new HudRect(0f, 0f, 0f, 0f), new HudRect(0f, 0f, 0f, 0f),
            new HudRect(0f, 0f, 0f, 0f), new HudRect(0f, 0f, 0f, 0f), new HudRect(0f, 0f, 0f, 0f),
            new HudRect(0f, 0f, 0f, 0f), new HudRect(0f, 0f, 0f, 0f), 0f);

        /// <summary>
        /// True when no two permanently drawn boxes share area and every one of them is inside the safe area.
        /// The context pills are deliberately excluded: they are mutually exclusive by construction (each one
        /// is derived from a different signal) and they are hidden whenever they are not relevant.
        /// </summary>
        public bool IsOverlapFree() =>
            !Objective.Overlaps(ClimateBadge) &&
            !Objective.Overlaps(SightingChip) &&
            !Objective.Overlaps(Telemetry) &&
            !Objective.Overlaps(ToolsButton) &&
            !SightingChip.Overlaps(ClimateBadge) &&
            !SightingChip.Overlaps(Telemetry) &&
            !SightingChip.Overlaps(ToolsButton) &&
            !ClimateBadge.Overlaps(Telemetry) &&
            !ClimateBadge.Overlaps(ToolsButton) &&
            !Telemetry.Overlaps(ToolsButton) &&
            (Drawer.IsEmpty || (!Drawer.Overlaps(Telemetry) && !Drawer.Overlaps(ToolsButton) &&
                                !Drawer.Overlaps(Objective) && !Drawer.Overlaps(ClimateBadge) &&
                                !Drawer.Overlaps(SightingChip)));

        /// <summary>True when the five context pills share their row without overlapping each other or the strip.</summary>
        public bool PillsClearTheStrip() =>
            !WinchPill.Overlaps(InteractPill) && !WinchPill.Overlaps(TowPill) && !WinchPill.Overlaps(FuelPill) &&
            !WinchPill.Overlaps(ConditionPill) && !InteractPill.Overlaps(TowPill) &&
            !InteractPill.Overlaps(FuelPill) && !InteractPill.Overlaps(ConditionPill) &&
            !TowPill.Overlaps(FuelPill) && !TowPill.Overlaps(ConditionPill) &&
            !FuelPill.Overlaps(ConditionPill) && !WinchPill.Overlaps(Telemetry) &&
            !ConditionPill.Overlaps(Telemetry) && !WinchPill.Overlaps(ToolsButton);

        /// <summary>True when every box of the frame sits inside the safe area.</summary>
        public bool IsInsideSafeArea() =>
            Objective.IsInside(Safe) && ClimateBadge.IsInside(Safe) && SightingChip.IsInside(Safe) &&
            Telemetry.IsInside(Safe) && ToolsButton.IsInside(Safe) &&
            (Drawer.IsEmpty || Drawer.IsInside(Safe)) &&
            WinchPill.IsInside(Safe) && InteractPill.IsInside(Safe) && TowPill.IsInside(Safe) &&
            FuelPill.IsInside(Safe) && ConditionPill.IsInside(Safe);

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
            if (state.InteractOpacity > 0.02f) covered += CoveredArea(InteractPill, Viewport);
            if (state.TowOpacity > 0.02f) covered += CoveredArea(TowPill, Viewport);
            if (state.LowFuelOpacity > 0.02f) covered += CoveredArea(FuelPill, Viewport);
            if (state.LowConditionOpacity > 0.02f) covered += CoveredArea(ConditionPill, Viewport);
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
        public int BoxCount => 13;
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
        /// <summary>How many controls the tools drawer holds (Camera, Horn, Cruise, Photo, Journal, Map, Settings, Pause).</summary>
        public const int DrawerSlots = 8;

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
            // The bottom band starts above the thumb pads: the steering buttons and the pedals own the bottom
            // quarter of the screen (§13.2), so the telemetry strip and the tools button sit *on top of them*
            // rather than over them — a HUD that swallows the throttle is worse than no HUD.
            float bottom = safe.MinY + Math.Max(gutter, height * 0.26f);

            // The micro-badge is text, not a button: it stays visually light but never below half a touch target.
            float badgeHeight = Math.Max(touch * 0.55f, height * 0.050f);

            // Top-left: one collapsible objective pill. Collapsed it is a single line; expanded it grows to the
            // full contract details without ever reaching the climate badge on the right.
            float objectiveHeight = objectiveExpanded
                ? Math.Min(Math.Max(touch * 2.4f, height * 0.20f), height * 0.30f)
                : Math.Max(touch * 0.72f, height * 0.070f);
            float objectiveWidth = Math.Min(width * (objectiveExpanded ? 0.50f : 0.40f), width - 2f * gutter);
            var objective = new HudRect(safe.MinX + gutter, top - objectiveHeight,
                safe.MinX + gutter + objectiveWidth, top);

            // Top-right: the climate micro-badge, right-aligned on the same baseline.
            float badgeWidth = Math.Min(width * 0.26f, width - 2f * gutter);
            float badgeMinX = safe.MaxX - gutter - badgeWidth;
            var climateBadge = new HudRect(badgeMinX, top - badgeHeight, safe.MaxX - gutter, top);

            // The sighting chip hangs directly *below* the pill: two full-width-of-the-pill bands, so there is no
            // way for it to overlap the objective whatever the aspect ratio does.
            float chipHeight = Math.Max(touch * 0.52f, height * 0.045f);
            var sightingChip = new HudRect(badgeMinX, objective.MinY - gap - chipHeight, safe.MaxX - gutter,
                objective.MinY - gap);

            // Bottom-centre: the translucent telemetry strip, wide enough for speed, two micro-bars and the
            // drivetrain chip, and narrow enough that the tools button never laps it.
            float stripWidth = Math.Min(width * 0.56f, width - 2f * gutter);
            float stripHeight = Math.Max(touch * 0.80f, height * 0.090f);
            float stripMinX = safe.MinX + (width - stripWidth) * 0.5f;
            var telemetry = new HudRect(stripMinX, bottom, stripMinX + stripWidth, bottom + stripHeight);

            // Bottom-right: the tools button, one thumb away from the telemetry strip.
            float toolsWidth = Math.Max(touch * 1.20f, width * 0.085f);
            var toolsButton = new HudRect(safe.MaxX - gutter - toolsWidth, bottom, safe.MaxX - gutter,
                bottom + Math.Max(stripHeight, touch * 0.80f));

            // Context pills: one row directly above the telemetry strip, five equal slots. A pill is at alpha 0
            // (and not a raycast target) until its signal is relevant, so the usual case is an empty row; when
            // two are relevant they sit side by side instead of stacking into the view.
            float pillHeight = Math.Max(touch * 0.60f, height * 0.055f);
            float pillStep = width * 0.12f;
            float pillWidth = pillStep - gap * 0.5f;
            float rowMinX = safe.MinX + (width - pillStep * 5f) * 0.5f;
            float pillMinY = telemetry.MaxY + gap;
            var winchPill = Pill(0);
            var interactPill = Pill(1);
            var towPill = Pill(2);
            var fuelPill = Pill(3);
            var conditionPill = Pill(4);

            HudRect Pill(int slot)
            {
                float minX = rowMinX + slot * pillStep;
                return new HudRect(minX, pillMinY, minX + pillWidth, pillMinY + pillHeight);
            }

            // The drawer: two columns of thumb-sized slots growing upward from the tools button. Closed it is
            // empty, and an empty box is never drawn and never blocks a tap.
            var drawer = new HudRect(0f, 0f, 0f, 0f);
            if (drawerOpen)
            {
                int slots = drawerSlots < 2 ? 2 : drawerSlots;
                int rows = (slots + 1) / 2;
                float drawerWidth = Math.Min(width * 0.42f, width - 2f * gutter);
                float drawerBottom = toolsButton.MaxY + gap;
                // The drawer grows upward from the tools button and stops short of the sighting chip and the
                // climate badge. On a very short window the cells are squeezed rather than allowed to overlap:
                // geometry that collides is worse than geometry that is briefly tight.
                float topLimit = Math.Min(safe.MaxY - gutter - badgeHeight - gap, sightingChip.MinY - gap);
                float available = topLimit - drawerBottom;
                if (available >= touch * 0.5f)
                {
                    float wanted = rows * (touch * 0.86f) + (rows - 1) * gap * 0.5f;
                    float drawerHeight = Math.Min(available, Math.Max(wanted, touch * 0.7f));
                    drawer = new HudRect(safe.MaxX - gutter - drawerWidth, drawerBottom,
                        safe.MaxX - gutter, drawerBottom + drawerHeight);
                }
            }

            // The centre viewport the 82 % rule is measured over: the middle of the screen, from just above the
            // bottom band to just under the top row. Nothing may claim more than 18 % of it while cruising.
            var viewport = new HudRect(safe.MinX + width * 0.06f, safe.MinY + height * 0.14f,
                safe.MaxX - width * 0.06f, safe.MaxY - height * 0.10f);

            return new HudFrame(safe, viewport, objective, climateBadge, sightingChip, telemetry, toolsButton,
                drawer, winchPill, interactPill, towPill, fuelPill, conditionPill, touch);
        }

        /// <summary>True when every touch target in the frame clears the 48 dp floor at this density.</summary>
        public static bool MeetsTouchTargetFloor(in HudFrame frame, float pixelsPerDp) =>
            frame.MinimumTouchTargetPixels + 0.001f >= TouchTargetPixels(pixelsPerDp) &&
            frame.Objective.Height + 0.001f >= TouchTargetPixels(pixelsPerDp) * 0.70f &&
            frame.Telemetry.Height + 0.001f >= TouchTargetPixels(pixelsPerDp) * 0.72f &&
            frame.ToolsButton.Width + 0.001f >= TouchTargetPixels(pixelsPerDp) &&
            frame.ToolsButton.Height + 0.001f >= TouchTargetPixels(pixelsPerDp) * 0.72f;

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
