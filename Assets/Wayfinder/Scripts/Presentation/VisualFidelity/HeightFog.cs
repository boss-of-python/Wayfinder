using System;
using System.Collections.Generic;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Prompt 4's second half: <em>height</em> fog, not just distance fog.
    /// URP's <c>RenderSettings</c> fog is a single homogeneous medium, so ground
    /// mist and valley haze have to be evaluated per pixel against world height.
    /// This struct is the engine-free definition (density, start height,
    /// fall-off, horizon colour, opacity clamp) that the driver exports as
    /// global shader properties <c>_WayfinderHeightFog*</c> for Wayfinder's own
    /// shaders; stock URP Lit surfaces keep the homogeneous distance fog.
    ///
    /// Deterministic and side-effect free, so the ladder tests can assert the
    /// curve instead of eyeballing a screenshot.
    /// </summary>
    public readonly struct HeightFogParams
    {
        /// <summary>Ground level the exponential fall-off is measured from.</summary>
        public const float DefaultStartHeightMeters = 2f;
        /// <summary>Height over which the medium halves its density (1/e at falloff).</summary>
        public const float DefaultFalloffMeters = 26f;
        /// <summary>Never let haze swallow the foreground (hero contrast protection).</summary>
        public const float MaxOpacity = 0.82f;

        public readonly bool Enabled;
        public readonly LinearRgb Color;
        /// <summary>Optical depth per metre at <see cref="StartHeightMeters"/>.</summary>
        public readonly float Density;
        public readonly float StartHeightMeters;
        public readonly float FalloffMeters;

        public HeightFogParams(bool enabled, LinearRgb color, float density,
            float startHeightMeters = DefaultStartHeightMeters, float falloffMeters = DefaultFalloffMeters)
        {
            if (density < 0f) throw new ArgumentOutOfRangeException(nameof(density));
            if (falloffMeters <= 0f) throw new ArgumentOutOfRangeException(nameof(falloffMeters));
            Enabled = enabled;
            Color = color;
            Density = enabled ? density : 0f;
            StartHeightMeters = startHeightMeters;
            FalloffMeters = falloffMeters;
        }

        /// <summary>The ladder's LEVEL &gt;= 3 profile, or a disabled medium below it.</summary>
        public static HeightFogParams FromProfile(VisualFidelityProfile profile)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            if (!profile.HeightFogEnabled) return default;
            // The profile's density is authored for a homogeneous medium; spread it
            // over the fall-off so the valley reads hazy and the ridge reads clear.
            float density = profile.FogDensity <= 0f ? 0.0035f : profile.FogDensity * 0.35f;
            return new HeightFogParams(true, profile.FogColor, density);
        }

        /// <summary>Relative density at a world height: 1 at or below the start
        /// height, decaying exponentially with height above it.</summary>
        public float DensityAt(float worldY)
        {
            if (!Enabled) return 0f;
            float above = worldY - StartHeightMeters;
            if (above <= 0f) return 1f;
            return (float)Math.Exp(-above / FalloffMeters);
        }

        /// <summary>Fraction of the horizon colour mixed over a surface
        /// <paramref name="distanceMeters"/> away at <paramref name="worldY"/>.
        /// Continuous in both inputs, monotonic in distance, clamped to
        /// <see cref="MaxOpacity"/> so the hero vehicle never disappears.</summary>
        public float Factor(float worldY, float distanceMeters)
        {
            if (!Enabled) return 0f;
            if (distanceMeters <= 0f) return 0f;
            double optical = Density * DensityAt(worldY) * distanceMeters;
            double factor = 1.0 - Math.Exp(-optical);
            return MathUtil.Clamp01((float)Math.Min(factor, MaxOpacity));
        }

        /// <summary>Validates the medium (used by the ladder tests).</summary>
        public static List<string> Validate(HeightFogParams fog, VisualFidelityProfile profile)
        {
            var errors = new List<string>();
            if (fog.Density < 0f) errors.Add("height fog density must not be negative");
            if (fog.FalloffMeters <= 0f) errors.Add("height fog fall-off must be positive");
            if (fog.Enabled && !fog.Color.IsFinite) errors.Add("height fog colour must be finite");
            if (fog.Enabled && profile != null && !profile.HeightFogEnabled)
                errors.Add("height fog must stay off when the profile has no height fog");
            if (fog.Factor(0f, 0f) != 0f) errors.Add("no haze at zero distance");
            if (fog.Enabled && fog.Factor(0f, 10000f) > MaxOpacity + 0.0001f)
                errors.Add("haze must stay below the hero-contrast clamp");
            if (fog.Enabled && fog.Factor(200f, 500f) > fog.Factor(0f, 500f))
                errors.Add("higher ground must be clearer than the valley");
            return errors;
        }
    }
}
