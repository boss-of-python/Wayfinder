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

half3 ApplyWayfinderHeightFog(half3 color, float3 positionWS)
{
    float factor = WayfinderHeightFogFactor(positionWS);
    return lerp(color, _WayfinderHeightFogColor.rgb, factor);
}

#endif // WAYFINDER_HEIGHT_FOG_INCLUDED
