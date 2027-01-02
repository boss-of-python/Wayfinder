using System;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// An axis-aligned rectangle in HUD pixels, with the origin at the bottom-left corner (Unity's UI
    /// convention). Engine-free so the HUD layout can be asserted without a device.
    /// </summary>
    public readonly struct HudRect
    {
        public HudRect(float minX, float minY, float maxX, float maxY)
        {
            MinX = minX;
            MinY = minY;
            MaxX = maxX;
            MaxY = maxY;
        }

        public float MinX { get; }
        public float MinY { get; }
        public float MaxX { get; }
        public float MaxY { get; }
        public float Width => MaxX - MinX;
        public float Height => MaxY - MinY;
        public float CenterX => (MinX + MaxX) * 0.5f;
        public float CenterY => (MinY + MaxY) * 0.5f;
        public bool IsEmpty => MaxX <= MinX || MaxY <= MinY;

        /// <summary>True when the two boxes share any area at all (touching edges do not count).</summary>
        public bool Overlaps(HudRect other) =>
            MinX < other.MaxX && other.MinX < MaxX && MinY < other.MaxY && other.MinY < MaxY;

        /// <summary>True when this box is fully inside <paramref name="outer"/>.</summary>
        public bool IsInside(HudRect outer) =>
            MinX >= outer.MinX && MinY >= outer.MinY && MaxX <= outer.MaxX && MaxY <= outer.MaxY;

        /// <summary>True when the two boxes share an edge and no area, i.e. they are laid out back to back.</summary>
        public bool Touches(HudRect other) => !Overlaps(other) &&
            (Math.Abs(MaxX - other.MinX) < 0.001f || Math.Abs(other.MaxX - MinX) < 0.001f ||
             Math.Abs(MaxY - other.MinY) < 0.001f || Math.Abs(other.MaxY - MinY) < 0.001f);

        public override string ToString() =>
            "(" + MinX.ToString("0") + "," + MinY.ToString("0") + ")-(" +
            MaxX.ToString("0") + "," + MaxY.ToString("0") + ")";
    }

    /// <summary>
    /// How far the usable screen is inset by hardware (notches, punch-holes, rounded corners, the Android
    /// gesture bar), in pixels, measured from each edge of the screen.
    /// </summary>
    public readonly struct HudInsets
    {
        public HudInsets(float left, float bottom, float right, float top)
        {
            Left = left;
            Bottom = bottom;
            Right = right;
            Top = top;
        }

        public float Left { get; }
        public float Bottom { get; }
        public float Right { get; }
        public float Top { get; }

        public bool IsZero => Left == 0f && Bottom == 0f && Right == 0f && Top == 0f;

        public override string ToString() =>
            "L" + Left.ToString("0") + " B" + Bottom.ToString("0") + " R" + Right.ToString("0") + " T" + Top.ToString("0");
    }

    /// <summary>
    /// The HUD boxes for one screen size. Every rectangle is expressed in pixels **inside the safe area**,
    /// origin at its bottom-left corner, so the host converts them to anchor fractions by dividing by
    /// <see cref="SafeWidth"/> / <see cref="SafeHeight"/>. That conversion is what keeps text readable: the
    /// anchors are resolution independent and the only thing that scales the font is
    /// <c>CanvasScaler.scaleFactor</c>, never this class (KI-037 Part B).
    /// </summary>
    public sealed class HudLayoutFrame
    {
        public HudLayoutFrame(HudRect safe, HudRect objective, HudRect status, HudRect risk,
            HudRect toast, HudRect prompt, HudRect leftControls, HudRect rightControls, int statusLines)
        {
            Safe = safe;
            Objective = objective;
            Status = status;
            Risk = risk;
            Toast = toast;
            Prompt = prompt;
            LeftControls = leftControls;
            RightControls = rightControls;
            StatusLines = statusLines;
        }

        /// <summary>The usable area the layout was computed inside, in safe-area local pixels.</summary>
        public HudRect Safe { get; }
        public float SafeWidth => Safe.Width;
        public float SafeHeight => Safe.Height;

        /// <summary>The tracked objective line, top-left.</summary>
        public HudRect Objective { get; }
        /// <summary>The status block (fuel, cargo, salvage, save, speed, tutorial, streaming), left.</summary>
        public HudRect Status { get; }
        /// <summary>The "at risk" haul line, under the status block.</summary>
        public HudRect Risk { get; }
        /// <summary>Transient toasts, upper middle.</summary>
        public HudRect Toast { get; }
        /// <summary>Context prompts, lower middle.</summary>
        public HudRect Prompt { get; }
        /// <summary>The left control stack (journal, event, winch, reel, supplies).</summary>
        public HudRect LeftControls { get; }
        /// <summary>The right control stack (pause, rescue, drivetrain pills, trial).</summary>
        public HudRect RightControls { get; }
        /// <summary>Lines the status block was sized for.</summary>
        public int StatusLines { get; }

        /// <summary>Every box the layout owns, in a fixed order.</summary>
        public HudRect[] All() => new[] { Objective, Status, Risk, Toast, Prompt, LeftControls, RightControls };

        /// <summary>True when no two boxes share area and all of them sit inside the safe area.</summary>
        public bool IsOverlapFree()
        {
            var boxes = All();
            for (int i = 0; i < boxes.Length; i++)
            {
                if (boxes[i].IsEmpty || !boxes[i].IsInside(Safe)) return false;
                for (int j = i + 1; j < boxes.Length; j++)
                {
                    if (boxes[i].Overlaps(boxes[j])) return false;
                }
            }
            return true;
        }
    }

    /// <summary>
    /// The 20:9-safe HUD layout (KI-037 Part B). The HUD was authored against 16:9 1280 × 720 with a single
    /// left text column; on a tall phone (1600 × 720, 2532 × 1170) with a notch on one side and a gesture bar
    /// along the bottom, the old fixed anchors let the status block run under the notch and into the control
    /// stacks. This class owns that arithmetic, and nothing else:
    ///
    ///  * <see cref="Insets"/> turns <c>Screen.safeArea</c> into four clamped pixel insets.
    ///  * <see cref="Layout"/> places the seven HUD boxes inside what is left, top-down and left-to-right,
    ///    growing the status block with the number of lines it has to show (the tutorial line and the new
    ///    streaming badge both add one).
    ///  * <see cref="HudLayoutFrame.IsOverlapFree"/> is the assertion the tests make at 16:9, 20:9 and
    ///    19.5:9-with-notch.
    ///
    /// Font sizes never pass through here: the boxes are converted to anchors and the text keeps its authored
    /// point size, so <c>CanvasScaler.scaleFactor</c> stays the single source of UI scaling.
    /// </summary>
    public static class HudLayoutRules
    {
        /// <summary>The resolution the prototype HUD was authored at.</summary>
        public const float ReferenceWidth = 1280f;
        public const float ReferenceHeight = 720f;

        /// <summary>Minimum breathing room between the safe edge and any box, in pixels.</summary>
        public const float MinGutterPixels = 12f;

        /// <summary>Gutter as a fraction of the safe width, so a tablet does not look cramped.</summary>
        public const float GutterFraction = 0.02f;

        /// <summary>Fraction of the safe width the left text column may use.</summary>
        public const float TextColumnFraction = 0.46f;

        /// <summary>Width of a side control stack, as a fraction of the safe width.</summary>
        public const float ControlColumnFraction = 0.14f;

        /// <summary>Width of the desktop hint strip, as a fraction of the safe width: one readable line.</summary>
        public const float HintWidthFraction = 0.37f;

        /// <summary>Bottom edge of the left stack (above the steer buttons and the virtual wheel, §13.2).</summary>
        public const float LeftStackBottomFraction = 0.26f;

        /// <summary>Top edge of the left stack (supplies is its topmost button).</summary>
        public const float LeftStackTopFraction = 0.64f;

        /// <summary>Bottom edge of the right stack (the trial button is its lowest slot).</summary>
        public const float RightStackBottomFraction = 0.29f;

        /// <summary>Top edge of the right stack (pause sits under the objective line).</summary>
        public const float RightStackTopFraction = 0.98f;

        /// <summary>Height of the tracked-objective box as a fraction of the safe height.</summary>
        public const float ObjectiveHeightFraction = 0.082f;

        /// <summary>Height of one status line as a fraction of the safe height (at 720p ≈ 21 px).</summary>
        public const float StatusLineHeightFraction = 0.030f;

        /// <summary>Vertical gap between two stacked boxes as a fraction of the safe height.</summary>
        public const float StackGapFraction = 0.012f;

        /// <summary>Padding above and below the status text inside its box, in line heights.</summary>
        public const float StatusPaddingLines = 0.35f;

        /// <summary>Lines the status block always carries (fuel, cargo, salvage, save + speed).</summary>
        public const int MinimumStatusLines = 4;

        /// <summary>Largest line count the status block will size itself for.</summary>
        public const int MaximumStatusLines = 9;

        /// <summary>Left edge of the camera toggle (Phase H2), as a fraction of the safe area.</summary>
        public const float CameraToggleMinX = 0.84f;
        /// <summary>Bottom edge of the camera toggle; it sits under the rescue button.</summary>
        public const float CameraToggleMinY = 0.70f;
        /// <summary>Right edge of the camera toggle.</summary>
        public const float CameraToggleMaxX = 0.98f;
        /// <summary>Top edge of the camera toggle.</summary>
        public const float CameraToggleMaxY = 0.78f;

        /// <summary>Left edge of the horn button (Phase H3), under the camera toggle.</summary>
        public const float HornToggleMinX = 0.84f;
        /// <summary>Bottom edge of the horn button.</summary>
        public const float HornToggleMinY = 0.61f;
        /// <summary>Right edge of the horn button.</summary>
        public const float HornToggleMaxX = 0.98f;
        /// <summary>Top edge of the horn button.</summary>
        public const float HornToggleMaxY = 0.69f;

        /// <summary>The horn button's rect inside a safe area (Phase H3), clamped exactly like the camera toggle.</summary>
        public static HudRect HornToggle(HudRect safe) =>
            Anchored(safe, HornToggleMinX, HornToggleMinY, HornToggleMaxX, HornToggleMaxY);

        /// <summary>
        /// The camera toggle's rect inside a safe area (Phase H2). Anchored like the rest of the right stack, then
        /// clamped so a notched, short or odd-aspect screen still has a tappable button that cannot leave the safe
        /// area — the same contract every other box in this file keeps.
        /// </summary>
        public static HudRect CameraToggle(HudRect safe) =>
            Anchored(safe, CameraToggleMinX, CameraToggleMinY, CameraToggleMaxX, CameraToggleMaxY);

        /// <summary>
        /// Anchors a box to fractions of the safe area and clamps it inside — the one place the H2/H3 toggle buttons
        /// get their geometry, so a new button cannot be added outside the safe area by accident.
        /// </summary>
        public static HudRect Anchored(HudRect safe, float minXFraction, float minYFraction, float maxXFraction,
            float maxYFraction)
        {
            if (safe.IsEmpty) return new HudRect(0f, 0f, 0f, 0f);
            float minX = Clamp(safe.MinX + safe.Width * minXFraction, safe.MinX, safe.MaxX);
            float maxX = Clamp(safe.MinX + safe.Width * maxXFraction, safe.MinX, safe.MaxX);
            float minY = Clamp(safe.MinY + safe.Height * minYFraction, safe.MinY, safe.MaxY);
            float maxY = Clamp(safe.MinY + safe.Height * maxYFraction, safe.MinY, safe.MaxY);
            return new HudRect(minX, minY, maxX, maxY);
        }

        static float Clamp(float value, float min, float max) => value < min ? min : (value > max ? max : value);
        static float Clamp01(float value) => Clamp(value, 0f, 1f);

        /// <summary>
        /// Screen-safe-area insets in pixels. Values are clamped to the screen, NaN and negative numbers are
        /// treated as zero, and a nonsensical safe area (wider than the screen, or empty) falls back to none —
        /// a broken <c>Screen.safeArea</c> must never push the HUD off the screen.
        /// </summary>
        public static HudInsets Insets(HudRect safeArea, float screenWidth, float screenHeight)
        {
            if (screenWidth <= 0f || screenHeight <= 0f) return new HudInsets(0f, 0f, 0f, 0f);
            float left = Sanitize(safeArea.MinX, screenWidth);
            float bottom = Sanitize(safeArea.MinY, screenHeight);
            float right = Sanitize(screenWidth - safeArea.MaxX, screenWidth);
            float top = Sanitize(screenHeight - safeArea.MaxY, screenHeight);
            // Reject a safe area that leaves nothing to lay out in.
            if (left + right >= screenWidth || bottom + top >= screenHeight)
                return new HudInsets(0f, 0f, 0f, 0f);
            return new HudInsets(left, bottom, right, top);
        }

        static float Sanitize(float value, float limit)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f) return 0f;
            return value > limit ? limit : value;
        }

        /// <summary>
        /// Lays the HUD out for one screen. <paramref name="insets"/> come from <see cref="Insets"/>; the
        /// returned rectangles are in pixels inside the safe area with the origin at its bottom-left corner.
        /// </summary>
        public static HudLayoutFrame Layout(float screenWidth, float screenHeight, HudInsets insets,
            int statusLines = MinimumStatusLines)
        {
            if (screenWidth <= 0f || screenHeight <= 0f)
            {
                var empty = new HudRect(0f, 0f, 0f, 0f);
                return new HudLayoutFrame(empty, empty, empty, empty, empty, empty, empty, empty, 0);
            }

            insets = Sanitize(insets, screenWidth, screenHeight);
            float width = screenWidth - insets.Left - insets.Right;
            float height = screenHeight - insets.Bottom - insets.Top;
            var safe = new HudRect(0f, 0f, width, height);      // safe-area local space

            int lines = (int)Clamp(statusLines, MinimumStatusLines, MaximumStatusLines);
            float gutter = Math.Max(MinGutterPixels, width * GutterFraction);
            float gap = height * StackGapFraction;
            float lineHeight = height * StatusLineHeightFraction;
            float textWidth = Math.Min(width * TextColumnFraction, width - 2f * gutter);
            float controlWidth = Math.Min(width * ControlColumnFraction, width * 0.25f);

            // The two side stacks are reserved, not discovered: the driver lays its buttons out inside these
            // boxes, so reserving them is enough to keep the text column clear of every tap target.
            var leftControls = new HudRect(gutter, height * LeftStackBottomFraction,
                gutter + controlWidth, height * LeftStackTopFraction);
            var rightControls = new HudRect(width - gutter - controlWidth, height * RightStackBottomFraction,
                width - gutter, height * RightStackTopFraction);

            // Top-left column: tracked objective, then the status block, stacked downward.
            float objectiveTop = height - gutter;
            float objectiveHeight = Math.Max(lineHeight * 1.6f, height * ObjectiveHeightFraction);
            var objective = new HudRect(gutter, objectiveTop - objectiveHeight,
                gutter + textWidth, objectiveTop);

            float statusTop = objective.MinY - gap;
            float statusHeight = lineHeight * (lines + 2f * StatusPaddingLines);
            // The block grows with its line count but never reaches the left stack or the lower half.
            float statusFloor = Math.Max(leftControls.MaxY + gap, height * 0.52f + gap);
            if (statusTop - statusHeight < statusFloor)
                statusHeight = Math.Max(lineHeight, statusTop - statusFloor);
            var status = new HudRect(gutter, statusTop - statusHeight, gutter + textWidth, statusTop);

            // The risk line sits under the status block but to the right of the left stack, so it can never be
            // drawn across the journal or winch buttons the way the old fixed anchors did.
            float riskHeight = Math.Max(lineHeight * 1.2f, height * 0.042f);
            float riskTop = status.MinY - gap * 0.5f;
            float riskMinX = leftControls.MaxX + gap;
            var risk = new HudRect(riskMinX, riskTop - riskHeight,
                riskMinX + textWidth * 0.72f, riskTop);

            // Centre column: toasts hang under the risk line, prompts stay above the bottom band. Both start to
            // the right of the left stack and end to the left of the right one.
            float centreMin = leftControls.MaxX + gap;
            float centreMax = rightControls.MinX - gap;
            if (centreMax < centreMin) centreMax = centreMin;   // an absurd aspect: collapse rather than overlap
            var prompt = new HudRect(centreMin, height * 0.28f, centreMax, height * 0.36f);
            float toastHeight = height * 0.072f;
            float toastTop = Math.Min(height * 0.64f, risk.MinY - gap);
            if (toastTop - toastHeight < prompt.MaxY + gap) toastTop = prompt.MaxY + gap + toastHeight;
            var toast = new HudRect(centreMin, toastTop - toastHeight, centreMax, toastTop);

            return new HudLayoutFrame(safe, objective, status, risk, toast, prompt,
                leftControls, rightControls, lines);
        }

        /// <summary>
        /// Converts a safe-area local rectangle into anchor fractions for a child of the safe-area root.
        /// This is the whole "no double scaling" contract: anchors are ratios, so the frames scale with the
        /// canvas and the font size is only ever touched by <c>CanvasScaler</c>.
        /// </summary>
        public static void ToAnchors(HudLayoutFrame frame, HudRect rect,
            out float minX, out float minY, out float maxX, out float maxY)
        {
            float w = frame.SafeWidth <= 0f ? 1f : frame.SafeWidth;
            float h = frame.SafeHeight <= 0f ? 1f : frame.SafeHeight;
            minX = Clamp01(rect.MinX / w);
            minY = Clamp01(rect.MinY / h);
            maxX = Clamp01(rect.MaxX / w);
            maxY = Clamp01(rect.MaxY / h);
        }

        /// <summary>
        /// How many lines the status block will show, from what the session currently has to say: fuel, cargo,
        /// salvage and the save/speed line always, plus the tutorial line and the streaming badge when they
        /// are showing. The risk line has its own box and does not count here.
        /// </summary>
        public static int StatusLinesFor(bool tutorialActive, bool streamingPending)
        {
            int lines = MinimumStatusLines + (tutorialActive ? 1 : 0) + (streamingPending ? 1 : 0);
            return (int)Clamp(lines, MinimumStatusLines, MaximumStatusLines);
        }

        static HudInsets Sanitize(HudInsets insets, float screenWidth, float screenHeight) =>
            new HudInsets(
                Clamp(Sanitize(insets.Left, screenWidth), 0f, screenWidth),
                Clamp(Sanitize(insets.Bottom, screenHeight), 0f, screenHeight),
                Clamp(Sanitize(insets.Right, screenWidth), 0f, screenWidth),
                Clamp(Sanitize(insets.Top, screenHeight), 0f, screenHeight));
    }
}
