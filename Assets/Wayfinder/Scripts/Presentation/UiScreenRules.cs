using System;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Phase I6: the geometry every full-screen page shares. The title, the save slots, the pause sheet, the map, the
    /// garage, the journal, the settings and the tutorial all sit inside the safe area, a page has one header band
    /// for its title, one body band split into one or two columns, and one footer band for its actions — and nothing
    /// overlaps anything else by even a pixel. Engine-free, so the contract is proved headlessly instead of by
    /// squinting at a phone.
    ///
    /// These are fractions of the safe area, not pixels: a 20:9 Moto G45 and a 16:9 laptop get the same proportions,
    /// and the flow of a page does not change when the aspect ratio does. The only pixel-based rule here is the
    /// 48 dp floor on a footer action, which is physical.
    /// </summary>
    public static class UiScreenRules
    {
        /// <summary>Inset from the safe-area edge to a page's content.</summary>
        public const float MarginFraction = 0.035f;
        /// <summary>Height of the title band as a fraction of the page.</summary>
        public const float HeaderHeightFraction = 0.10f;
        /// <summary>Height of the action band as a fraction of the page.</summary>
        public const float FooterHeightFraction = 0.12f;
        /// <summary>Space kept between the header/body/footer bands.</summary>
        public const float BandGapFraction = 0.012f;
        /// <summary>Space kept between two columns.</summary>
        public const float ColumnGapFraction = 0.025f;
        /// <summary>The narrower column may never fall below this fraction of the body width.</summary>
        public const float MinimumColumnFraction = 0.30f;
        /// <summary>An action button is at least this tall in dp (§13.2: the same floor as the driving HUD).</summary>
        public const float ActionHeightDp = 48f;

        /// <summary>The three horizontal bands of a page plus its two body columns.</summary>
        public readonly struct ScreenFrame
        {
            public ScreenFrame(HudRect safe, HudRect content, HudRect header, HudRect body, HudRect left,
                HudRect right, HudRect footer)
            {
                Safe = safe;
                Content = content;
                Header = header;
                Body = body;
                Left = left;
                Right = right;
                Footer = footer;
            }

            /// <summary>The safe area the page was laid out inside.</summary>
            public HudRect Safe { get; }
            /// <summary>The page's content box (the safe area less its margins).</summary>
            public HudRect Content { get; }
            /// <summary>The title band.</summary>
            public HudRect Header { get; }
            /// <summary>The body band, spanning both columns.</summary>
            public HudRect Body { get; }
            /// <summary>The left (or only) column.</summary>
            public HudRect Left { get; }
            /// <summary>The right column; empty for a single-column page.</summary>
            public HudRect Right { get; }
            /// <summary>The action band.</summary>
            public HudRect Footer { get; }

            public bool IsEmpty => Content.IsEmpty || Header.IsEmpty;

            /// <summary>True when the page is a two-column layout.</summary>
            public bool TwoColumns => !Right.IsEmpty;

            /// <summary>
            /// The whole contract in one call: everything inside the safe area, the three bands back to back with a
            /// gap, and the columns sharing the body without overlapping it or each other.
            /// </summary>
            public bool IsCoherent
            {
                get
                {
                    if (IsEmpty) return false;
                    if (!Content.IsInside(Safe) || !Header.IsInside(Content) || !Body.IsInside(Content) ||
                        !Footer.IsInside(Content)) return false;
                    if (Header.Overlaps(Body) || Body.Overlaps(Footer) || Header.Overlaps(Footer)) return false;
                    if (Header.MinY < Body.MaxY) return false;
                    if (TwoColumns)
                    {
                        if (Left.Overlaps(Right)) return false;
                        if (!Left.IsInside(Body) || !Right.IsInside(Body)) return false;
                        if (Left.MaxX > Right.MinX) return false;
                    }
                    else if (!Left.IsInside(Body))
                    {
                        return false;
                    }
                    return Footer.MinY < Body.MinY;
                }
            }

            public override string ToString() =>
                "page header " + Header + " body " + Body + " footer " + Footer +
                (TwoColumns ? " columns " + Left + " " + Right : string.Empty);
        }

        /// <summary>
        /// A page with a header, one body column and a footer — the journal, the settings, the tutorial and the
        /// certificate. The body is the whole width of the content box.
        /// </summary>
        public static ScreenFrame SingleColumn(HudRect safe) => Build(safe, twoColumns: false);

        /// <summary>A page with two body columns — the garage (research beside cargo) and the map's side panel.</summary>
        public static ScreenFrame TwoColumn(HudRect safe) => Build(safe, twoColumns: true);

        static ScreenFrame Build(HudRect safe, bool twoColumns)
        {
            if (safe.IsEmpty || safe.Width <= 0f || safe.Height <= 0f)
                return new ScreenFrame(safe, default, default, default, default, default, default);

            float marginX = Math.Max(1f, safe.Width * MarginFraction);
            float marginY = Math.Max(1f, safe.Height * MarginFraction);
            float gap = Math.Max(1f, safe.Height * BandGapFraction);

            var content = new HudRect(safe.MinX + marginX, safe.MinY + marginY,
                safe.MaxX - marginX, safe.MaxY - marginY);

            float headerHeight = content.Height * HeaderHeightFraction;
            float footerHeight = content.Height * FooterHeightFraction;
            float bodyHeight = content.Height - headerHeight - footerHeight - 2f * gap;
            if (bodyHeight <= 0f) return new ScreenFrame(safe, content, default, default, default, default, default);

            var footer = new HudRect(content.MinX, content.MinY, content.MaxX, content.MinY + footerHeight);
            var body = new HudRect(content.MinX, footer.MaxY + gap, content.MaxX,
                footer.MaxY + gap + bodyHeight);
            var header = new HudRect(content.MinX, body.MaxY + gap, content.MaxX, content.MaxY);

            if (!twoColumns)
                return new ScreenFrame(safe, content, header, body, body, default, footer);

            float columnGap = body.Width * ColumnGapFraction;
            float leftWidth = (body.Width - columnGap) * 0.5f;
            // Keep both columns usable on a very wide or very narrow page.
            float minimum = body.Width * MinimumColumnFraction;
            if (leftWidth < minimum) leftWidth = minimum;
            var left = new HudRect(body.MinX, body.MinY, body.MinX + leftWidth, body.MaxY);
            var right = new HudRect(left.MaxX + columnGap, body.MinY, body.MaxX, body.MaxY);
            if (right.Width <= 0f) right = default;
            return new ScreenFrame(safe, content, header, body, left, right, footer);
        }

        /// <summary>
        /// A card inset inside a band by a fraction of the band's own height — how a screen mounts a frosted panel
        /// on a column without re-deriving the geometry.
        /// </summary>
        public static HudRect Card(HudRect band, float insetFraction = 0f)
        {
            if (band.IsEmpty) return band;
            float inset = Math.Max(0f, insetFraction) * Math.Min(band.Width, band.Height);
            var card = new HudRect(band.MinX + inset, band.MinY + inset, band.MaxX - inset, band.MaxY - inset);
            return card.Width <= 0f || card.Height <= 0f ? default : card;
        }

        /// <summary>
        /// How many action buttons fit side by side in the footer band: never more than three (a phone thumb cannot
        /// reach a fourth), and each one at least <see cref="ActionHeightDp"/> tall at the device's real density.
        /// </summary>
        public static int ActionsPerRow(HudRect footer, float pixelsPerDp)
        {
            if (footer.IsEmpty) return 0;
            float dp = pixelsPerDp <= 0f ? 1f : pixelsPerDp;
            float minimumHeight = ActionHeightDp * dp;
            if (footer.Height < minimumHeight) return 0;
            float minimumWidth = minimumHeight * 2.5f;   // a wide, thumb-sized action, not a square
            int fit = (int)Math.Floor(footer.Width / Math.Max(1f, minimumWidth));
            return fit < 0 ? 0 : (fit > 3 ? 3 : fit);
        }

        /// <summary>One action slot inside the footer band, evenly split and inset from the edges.</summary>
        public static HudRect ActionSlot(HudRect footer, int index, int total)
        {
            if (footer.IsEmpty || total <= 0 || index < 0 || index >= total) return default;
            float inset = footer.Height * 0.18f;
            float usable = footer.Width - 2f * inset;
            if (usable <= 0f) return default;
            float slotWidth = usable / total;
            float gap = slotWidth * 0.12f;
            float minX = footer.MinX + inset + slotWidth * index;
            return new HudRect(minX + gap * 0.5f, footer.MinY + inset * 0.5f,
                minX + slotWidth - gap * 0.5f, footer.MaxY - inset * 0.5f);
        }

        /// <summary>The fraction of the screen a page's frosted content covers — measured, so a page cannot
        /// quietly swallow the whole viewport and hide that the world is still there behind it.</summary>
        public static float ContentCoverage(ScreenFrame frame, HudRect viewport)
        {
            if (viewport.IsEmpty || frame.Content.IsEmpty) return 0f;
            float area = frame.Content.Width * frame.Content.Height;
            float total = viewport.Width * viewport.Height;
            return total <= 0f ? 0f : Math.Min(1f, area / total);
        }
    }
}
