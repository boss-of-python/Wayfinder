// Wayfinder height fog (prompt 4) — shared by Wayfinder's own shaders.
//
// URP's RenderSettings.fog is a single homogeneous medium, so ground mist and
// valley haze cannot be expressed with it. VisualFidelityDriver exports the
// engine-free HeightFogParams (Assets/Wayfinder/Scripts/Presentation/
// VisualFidelity/HeightFog.cs) as these globals; this file turns them into a
// per-pixel blend toward the horizon colour.
//
// Stock URP Lit surfaces (generated PBR materials) keep the homogeneous
// distance fog; the full-screen height-haze pass is scheduled with the LEVEL 7
// volumetric feature (Docs/VISUAL_FIDELITY_LEVELS.md).
#ifndef WAYFINDER_HEIGHT_FOG_INCLUDED
#define WAYFINDER_HEIGHT_FOG_INCLUDED

// Phase I5: aerial perspective. The fog is no longer one flat colour mixed in: distant ridges take the
// horizon's own tone (warm peach at golden hour, cool blue-grey at midday, indigo at night) plus a forward
// scattering term that brightens the haze toward the sun. AtmosphericSkyView publishes all three; their
// defaults keep the previous behaviour when nothing does.
float4 _WayfinderFogZenithColor;
float4 _WayfinderFogHorizonColor;
float4 _WayfinderFogSunColor;
float4 _WayfinderFogSunDirection;

float  _WayfinderHeightFogEnabled;
float4 _WayfinderHeightFogColor;
float  _WayfinderHeightFogDensity;
float  _WayfinderHeightFogStartHeight;
float  _WayfinderHeightFogFalloff;
float  _WayfinderHeightFogMaxOpacity;

// Fog factor for a surface at positionWS seen from the active camera.
float WayfinderHeightFogFactor(float3 positionWS)
{
    if (_WayfinderHeightFogEnabled <= 0.0)
        return 0.0;

    float distanceMeters = distance(positionWS, _WorldSpaceCameraPos.xyz);
    float above = positionWS.y - _WayfinderHeightFogStartHeight;
    float densityAtHeight = above <= 0.0 ? 1.0 : exp(-above / max(0.0001, _WayfinderHeightFogFalloff));
    float optical = _WayfinderHeightFogDensity * densityAtHeight * max(0.0, distanceMeters);
    float factor = 1.0 - exp(-optical);
    return clamp(min(factor, _WayfinderHeightFogMaxOpacity), 0.0, 1.0);
}

// The colour the haze takes at a world position: the authored fog colour, warmed toward the horizon and toward
// the sun along the view ray. Cheap (one dot, one pow) and stable in every URP pass.
half3 WayfinderFogColorAt(float3 positionWS)
{
    half3 base = _WayfinderHeightFogColor.rgb;
    float3 toSurface = positionWS - _WorldSpaceCameraPos.xyz;
    float distanceMeters = length(toSurface);
    if (distanceMeters > 0.0001)
    {
        float3 viewDir = toSurface / distanceMeters;
        // Horizon dominance: a ray closer to horizontal picks up more of the horizon band.
        float horizonWeight = 1.0 - saturate(abs(viewDir.y));
        base = lerp(base, _WayfinderFogHorizonColor.rgb, horizonWeight * 0.55);
        // Forward scattering toward the sun: the classic warm bloom in valley haze.
        float sunDot = saturate(dot(viewDir, normalize(_WayfinderFogSunDirection.xyz + float3(0.0, 1e-4, 0.0))));
        base += _WayfinderFogSunColor.rgb * (pow(sunDot, 6.0) * 0.35);
    }
    return base;
}

half3 ApplyWayfinderHeightFog(half3 color, float3 positionWS)
{
    float factor = WayfinderHeightFogFactor(positionWS);
    if (factor <= 0.0001)
        return color;
    return lerp(color, WayfinderFogColorAt(positionWS), factor);
}

#endif // WAYFINDER_HEIGHT_FOG_INCLUDED
