namespace Wayfinder.Presentation
{
    /// <summary>
    /// The minimap's place in the clean HUD — which is usually nowhere.
    ///
    /// <para>
    /// BUG 5 on the Moto G45: a permanent minimap sat in the top-right corner of every frame, over the pause and
    /// MAP buttons and over the right-hand side of the road. MudRunner's phone HUD has no map at all: the world is
    /// the map, and a map is something you *ask* for. So the minimap is <b>hidden by default</b> and the MAP button
    /// in the top row toggles it; tapping the minimap itself opens the full map screen, which is the only place a
    /// route is actually planned.
    /// </para>
    ///
    /// <para>
    /// Its rectangle is derived from the same <see cref="HudFrame"/> every other box comes from, in the right
    /// column under the climate badge and the sighting chip: outside the centre viewport the 82 % rule measures, so
    /// an open minimap cannot cover the truck, and above the tools button and the steering pad, so it cannot swallow
    /// a tap target. The context pills hide while the map is up (they are context-only chrome), which is what gives
    /// the column its height. While the tools drawer is open there is no room, so there is no minimap.
    /// Engine-free and asserted at 16:9, 20:9 and 19.5:9-with-notch.
    /// </para>
    /// </summary>
    public static class MinimapRules
    {
        /// <summary>The minimap is not part of the driving chrome: the player asks for it (BUG 5).</summary>
        public const bool VisibleByDefault = false;
        /// <summary>Width as a fraction of the safe width: the same column the climate badge occupies.</summary>
        public const float WidthFraction = 0.26f;
        /// <summary>Height as a fraction of the safe height.</summary>
        public const float HeightFraction = 0.20f;
        /// <summary>Smallest height worth drawing; below this the button does nothing rather than draw a sliver.</summary>
        public const float MinimumHeightFraction = 0.09f;
        /// <summary>True when a tap on the minimap opens the full map screen.</summary>
        public const bool TapOpensFullMap = true;

        /// <summary>
        /// The minimap rectangle for this frame, or an empty rectangle when it cannot be shown (drawer open, or no
        /// room between the pills row and the notice column).
        /// </summary>
        public static HudRect Rect(in HudFrame frame, bool open)
        {
            if (!open || frame.Safe.IsEmpty || frame.Drawer.Width > 0f) return default;
            if (frame.ClimateBadge.IsEmpty) return default;

            float gap = System.Math.Max(6f, frame.Safe.Height * 0.012f);
            float minX = frame.ClimateBadge.MinX;
            float maxX = frame.ClimateBadge.MaxX;
            // It may take the sighting chip's band — the chip is transient chrome and the driver clears it while a
            // minimap is up — but it may never take a pixel from the climate badge above it.
            float maxY = frame.ClimateBadge.MinY - gap;

            // The floor is the tools button: the minimap grows upward from it and never takes a pixel from it, the
            // pedals or the interact control. The context pills are hidden while the map is up (the driver clears
            // them), which is what gives the column the height it needs on a 720p-wide screen.
            float floor = System.Math.Max(frame.ToolsButton.MaxY, frame.PedalPad.MaxY);
            if (frame.InteractButton.MaxY > floor) floor = frame.InteractButton.MaxY;
            float minY = maxY - frame.Safe.Height * HeightFraction;
            if (minY < floor + gap) minY = floor + gap;
            if (maxY - minY < frame.Safe.Height * MinimumHeightFraction) return default;
            if (maxX - minX <= 0f) return default;

            var rect = new HudRect(minX, minY, maxX, maxY);
            return rect.IsInside(frame.Safe) ? rect : default;
        }

        /// <summary>
        /// True when the minimap rectangle touches no other *reachable* HUD box. The drawer case is handled
        /// by <see cref="Rect"/> returning empty, so a frame with the drawer open has nothing to prove; the sighting
        /// chip is excluded because the driver hides it while a minimap is on screen.
        /// </summary>
        public static bool IsClear(in HudFrame frame, in HudRect minimap)
        {
            if (minimap.Width <= 0f || minimap.Height <= 0f) return true;
            if (!minimap.IsInside(frame.Safe)) return false;
            var boxes = frame.AlwaysVisible();
            for (int i = 0; i < boxes.Length; i++)
            {
                if (boxes[i].Width <= 0f || boxes[i].Height <= 0f) continue;
                if (boxes[i].MinX == frame.SightingChip.MinX && boxes[i].MinY == frame.SightingChip.MinY &&
                    boxes[i].MaxY == frame.SightingChip.MaxY) continue;   // the chip yields to the map
                if (minimap.Overlaps(boxes[i])) return false;
            }
            // The context pills are hidden while the map is up — they are context-only chrome and the driver's pill
            // mask is what makes this true on the device (asserted in DeviceVisualHudFixTests) — so they are not
            // compared here. Everything the player can still tap or read is.
            return true;
        }
    }
}
