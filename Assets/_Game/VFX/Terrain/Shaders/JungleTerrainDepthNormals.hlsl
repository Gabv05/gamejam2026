#ifndef JUNGLE_TERRAIN_DEPTH_NORMALS_INCLUDED
#define JUNGLE_TERRAIN_DEPTH_NORMALS_INCLUDED

// JAM-055: URP 17.6 TerrainLitDepthNormalsPass.hlsl reworked for the slope-triplanar shader.
// Gentle ground: the stock planar detail normal. Cliffs: the macro terrain normal (no stretched
// detail normal for SSAO, and no side texture fetches in the prepass).
// Reuses the forward Varyings/SplatmapVert so interpolators match the forward pass exactly.

#define JUNGLE_NO_SIDE_SAMPLES 1
#include "JungleTerrainPasses.hlsl"

Varyings DepthNormalOnlyVertex(Attributes v)
{
    return SplatmapVert(v);
}

void DepthNormalOnlyFragment(
    Varyings IN
    , out half4 outNormalWS : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
    )
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
    #ifdef _ALPHATEST_ON
        ClipHoles(IN.uvMainAndLM.xy);
    #endif

    half3 geomN; half3x3 tbn;
    JungleGeomFrame(IN, geomN, tbn);
    JungleSurface surf = JungleTerrainSurface(IN.uvMainAndLM.xy, IN.uvSplat01, IN.uvSplat23, IN.positionWS, geomN, tbn);
    half3 normalWS = surf.normalWS;

    #if defined(_GBUFFER_NORMALS_OCT)
    normalWS = normalize(normalWS);
    float2 octNormalWS = PackNormalOctQuadEncode(normalWS);
    float2 remappedOctNormalWS = saturate(octNormalWS * 0.5 + 0.5);
    half3 packedNormalWS = PackFloat2To888(remappedOctNormalWS);
    outNormalWS = half4(packedNormalWS, 0.0);
    #else
    outNormalWS = half4(NormalizeNormalPerPixel(normalWS), 0.0);
    #endif

    #if defined(_WRITE_SMOOTHNESS)
        outNormalWS.a = surf.smoothness;
    #endif

    #ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
    #endif
}

#endif
