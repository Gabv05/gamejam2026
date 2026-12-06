#ifndef JUNGLE_TERRAIN_SURFACE_INCLUDED
#define JUNGLE_TERRAIN_SURFACE_INCLUDED

// JAM-055: slope-gated triplanar for the URP 17.6 terrain.
// Flat and gentle ground keeps the stock 4-layer splat (terrain UVs, identical samples).
// Above _TriSlopeStart the X and Z side projections fade in, fully triplanar at _TriSlopeEnd,
// so the planar UV stretching on cliffs disappears. Optional: push the splat toward one
// layer (_RockLayer) by slope.
// Side projections only run inside a dynamic branch, so flat pixels pay nothing extra.
// Side samples use explicit gradients (taken outside the branch) so mips stay correct at the edge.

struct JungleSurface
{
    half3 albedo;
    half  metallic;
    half  smoothness;
    half  occlusion;
    half  alpha;        // splat weight sum (stock behaviour)
    half3 normalWS;     // final shading normal, world space
};

float2 JungleTerrainSizeXZ()
{
#ifdef UNITY_INSTANCING_ENABLED
    // _TerrainHeightmapScale.xz = metres per heightmap texel; RecipSize.zw = 1 / (res - 1)
    return _TerrainHeightmapScale.xz / _TerrainHeightmapRecipSize.zw;
#else
    return _TriTerrainSizeFallback.xx;
#endif
}

// 0 on gentle ground, 1 on steep ground. nY = world normal Y of the macro surface.
half JungleSlopeMask(half nY, half startDeg, half endDeg)
{
    half cStart = cos(radians(startDeg));
    half cEnd   = cos(radians(max(endDeg, startDeg + 0.5h)));
    half t = saturate((cStart - nY) / max(cStart - cEnd, 1e-4h));
    return t * t * (3.0h - 2.0h * t);
}

// Side (X and Z facing) samples of one layer, with explicit gradients.
#define JUNGLE_SIDE_LAYER(i, ctrl)                                                                            \
    [branch] if (ctrl > 0.002h)                                                                                \
    {                                                                                                          \
        float2 k##i = _Splat##i##_ST.xy / sizeXZ * _TriScale;                                                  \
        float2 uvX = float2(posOS.z * axisSign.x, posOS.y) * k##i + _Splat##i##_ST.zw;                         \
        float2 uvZ = float2(-posOS.x * axisSign.z, posOS.y) * k##i + _Splat##i##_ST.zw;                        \
        float2 gXx = float2(dPdx.z * axisSign.x, dPdx.y) * k##i, gXy = float2(dPdy.z * axisSign.x, dPdy.y) * k##i; \
        float2 gZx = float2(-dPdx.x * axisSign.z, dPdx.y) * k##i, gZy = float2(-dPdy.x * axisSign.z, dPdy.y) * k##i; \
        half4 aX = SAMPLE_TEXTURE2D_GRAD(_Splat##i, sampler_Splat0, uvX, gXx, gXy);                            \
        half4 aZ = SAMPLE_TEXTURE2D_GRAD(_Splat##i, sampler_Splat0, uvZ, gZx, gZy);                            \
        diffAlbedo[i] = diffAlbedo[i] * w.y + aX * w.x + aZ * w.z;                                             \
        JUNGLE_SIDE_MASK(i)                                                                                    \
        JUNGLE_SIDE_NORMAL(i, ctrl)                                                                            \
    }

#ifdef _MASKMAP
    #define JUNGLE_SIDE_MASK(i)                                                                                \
        {                                                                                                      \
            half4 mX = SAMPLE_TEXTURE2D_GRAD(_Mask##i, sampler_Mask0, uvX, gXx, gXy);                          \
            half4 mZ = SAMPLE_TEXTURE2D_GRAD(_Mask##i, sampler_Mask0, uvZ, gZx, gZy);                          \
            rawMask[i] = rawMask[i] * w.y + mX * w.x + mZ * w.z;                                               \
        }
#else
    #define JUNGLE_SIDE_MASK(i)
#endif

#ifdef _NORMALMAP
    #define JUNGLE_SIDE_NORMAL(i, ctrl)                                                                        \
        {                                                                                                      \
            nX += ctrl * UnpackNormalScale(SAMPLE_TEXTURE2D_GRAD(_Normal##i, sampler_Normal0, uvX, gXx, gXy), _NormalScale##i); \
            nZ += ctrl * UnpackNormalScale(SAMPLE_TEXTURE2D_GRAD(_Normal##i, sampler_Normal0, uvZ, gZx, gZy), _NormalScale##i); \
        }
#else
    #define JUNGLE_SIDE_NORMAL(i, ctrl)
#endif

// uvControl: terrain uv (0..1). uvSplat01/23: stock per-layer uvs from the vertex shader.
// geomN: macro surface normal (world). tangentToWorld: stock terrain TBN (rows -T, B, N).
JungleSurface JungleTerrainSurface(float2 uvControl, float4 uvSplat01, float4 uvSplat23, float3 positionWS,
                                   half3 geomN, half3x3 tangentToWorld)
{
    JungleSurface o = (JungleSurface)0;

    // Gradients before any branch.
    float3 posOS = TransformWorldToObject(positionWS);
    float3 dPdx = ddx(posOS);
    float3 dPdy = ddy(posOS);

    // ---- Stock top (planar) samples -------------------------------------------------------
    half4 diffAlbedo[4];
    diffAlbedo[0] = SAMPLE_TEXTURE2D(_Splat0, sampler_Splat0, uvSplat01.xy);
    diffAlbedo[1] = SAMPLE_TEXTURE2D(_Splat1, sampler_Splat0, uvSplat01.zw);
    diffAlbedo[2] = SAMPLE_TEXTURE2D(_Splat2, sampler_Splat0, uvSplat23.xy);
    diffAlbedo[3] = SAMPLE_TEXTURE2D(_Splat3, sampler_Splat0, uvSplat23.zw);

    half4 rawMask[4];
    rawMask[0] = 0.5h; rawMask[1] = 0.5h; rawMask[2] = 0.5h; rawMask[3] = 0.5h;
#ifdef _MASKMAP
    rawMask[0] = SAMPLE_TEXTURE2D(_Mask0, sampler_Mask0, uvSplat01.xy);
    rawMask[1] = SAMPLE_TEXTURE2D(_Mask1, sampler_Mask0, uvSplat01.zw);
    rawMask[2] = SAMPLE_TEXTURE2D(_Mask2, sampler_Mask0, uvSplat23.xy);
    rawMask[3] = SAMPLE_TEXTURE2D(_Mask3, sampler_Mask0, uvSplat23.zw);
#endif
    half4 hasMask = half4(_LayerHasMask0, _LayerHasMask1, _LayerHasMask2, _LayerHasMask3);

    float2 splatUV = (uvControl * (_Control_TexelSize.zw - 1.0f) + 0.5f) * _Control_TexelSize.xy;
    half4 splatControl = SAMPLE_TEXTURE2D(_Control, sampler_Control, splatUV);
    o.alpha = dot(splatControl, 1.0h);

#ifdef _TERRAIN_BLEND_HEIGHT
    if (_NumLayersCount <= 4)
    {
        half4 masksH[4];
        masksH[0] = lerp(0.5h, rawMask[0], hasMask.x) * _MaskMapRemapScale0 + _MaskMapRemapOffset0;
        masksH[1] = lerp(0.5h, rawMask[1], hasMask.y) * _MaskMapRemapScale1 + _MaskMapRemapOffset1;
        masksH[2] = lerp(0.5h, rawMask[2], hasMask.z) * _MaskMapRemapScale2 + _MaskMapRemapOffset2;
        masksH[3] = lerp(0.5h, rawMask[3], hasMask.w) * _MaskMapRemapScale3 + _MaskMapRemapOffset3;
        HeightBasedSplatModify(splatControl, masksH);
    }
#else
    if (_NumLayersCount <= 4)
    {
        half4 opacityAsDensity = saturate((half4(diffAlbedo[0].a, diffAlbedo[1].a, diffAlbedo[2].a, diffAlbedo[3].a) - (1 - splatControl)) * 20.0);
        opacityAsDensity += 0.001h * splatControl;
        half4 useOpacityAsDensityParam = { _DiffuseRemapScale0.w, _DiffuseRemapScale1.w, _DiffuseRemapScale2.w, _DiffuseRemapScale3.w };
        splatControl = lerp(opacityAsDensity, splatControl, useOpacityAsDensityParam);
    }
#endif
    half weight = dot(splatControl, 1.0h);
    splatControl /= (weight + HALF_MIN);

    // ---- Slope masks --------------------------------------------------------------------
    half3 N = normalize(geomN);
    half triMask  = JungleSlopeMask(N.y, _TriSlopeStart, _TriSlopeEnd);
    half rockMask = JungleSlopeMask(N.y, _RockSlopeStart, _RockSlopeEnd) * _RockStrength;

    // Rock layer by slope (weights stay normalised).
    half4 rockOneHot = half4(_RockLayer < 0.5h, abs(_RockLayer - 1.0h) < 0.5h, abs(_RockLayer - 2.0h) < 0.5h, _RockLayer > 2.5h);
    splatControl = lerp(splatControl, rockOneHot, rockMask);

    // ---- Tangent-space top normal (stock) -------------------------------------------------
    half3 nTop = half3(0, 0, 1);
#ifdef _NORMALMAP
    nTop  = splatControl.r * UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal0, sampler_Normal0, uvSplat01.xy), _NormalScale0);
    nTop += splatControl.g * UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal1, sampler_Normal0, uvSplat01.zw), _NormalScale1);
    nTop += splatControl.b * UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal2, sampler_Normal0, uvSplat23.xy), _NormalScale2);
    nTop += splatControl.a * UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal3, sampler_Normal0, uvSplat23.zw), _NormalScale3);
    nTop.z += 1e-3h;
    nTop = normalize(nTop);
#endif
    half3 normalWS = TransformTangentToWorld(nTop, tangentToWorld);

    // ---- Side projections, only where steep ------------------------------------------------
    [branch] if (triMask > 0.001h)
    {
        half3 bw = pow(abs(N), _TriBlendSharpness);
        bw /= max(dot(bw, 1.0h), 1e-4h);
        half3 w = lerp(half3(0, 1, 0), bw, triMask);   // x: X-facing, y: top (stock), z: Z-facing

#ifdef JUNGLE_NO_SIDE_SAMPLES
        // DepthNormals (SSAO): the unstretched macro normal on cliffs, no side texture fetches.
        normalWS = normalWS * w.y + N * (w.x + w.z);
#else
        float2 sizeXZ = JungleTerrainSizeXZ();
        half3 axisSign = half3(N.x < 0 ? -1.0h : 1.0h, 1.0h, N.z < 0 ? -1.0h : 1.0h);
        half3 nX = 0, nZ = 0;

        JUNGLE_SIDE_LAYER(0, splatControl.r)
        JUNGLE_SIDE_LAYER(1, splatControl.g)
        JUNGLE_SIDE_LAYER(2, splatControl.b)
        JUNGLE_SIDE_LAYER(3, splatControl.a)

  #ifdef _NORMALMAP
        // Whiteout blend per projection (Golus), with the u-flip correction.
        nX.x *= axisSign.x;
        nZ.x *= -axisSign.z;
        half3 tX = half3(nX.xy + N.zy, abs(nX.z) * N.x);
        half3 tZ = half3(nZ.xy + N.xy, abs(nZ.z) * N.z);
        normalWS = normalWS * w.y + tX.zyx * w.x + tZ.xyz * w.z;
  #else
        normalWS = normalWS * w.y + N * (w.x + w.z);
  #endif
#endif
    }
    o.normalWS = normalize(normalWS);

    // ---- Material channels (stock logic on the blended samples) --------------------------
    half4 masks[4];
    masks[0] = lerp(0.5h, rawMask[0], hasMask.x) * _MaskMapRemapScale0 + _MaskMapRemapOffset0;
    masks[1] = lerp(0.5h, rawMask[1], hasMask.y) * _MaskMapRemapScale1 + _MaskMapRemapOffset1;
    masks[2] = lerp(0.5h, rawMask[2], hasMask.z) * _MaskMapRemapScale2 + _MaskMapRemapOffset2;
    masks[3] = lerp(0.5h, rawMask[3], hasMask.w) * _MaskMapRemapScale3 + _MaskMapRemapOffset3;
    half4 mixedDiffuse = 0.0h;
    mixedDiffuse += diffAlbedo[0] * half4(_DiffuseRemapScale0.rgb * splatControl.rrr, 1.0h);
    mixedDiffuse += diffAlbedo[1] * half4(_DiffuseRemapScale1.rgb * splatControl.ggg, 1.0h);
    mixedDiffuse += diffAlbedo[2] * half4(_DiffuseRemapScale2.rgb * splatControl.bbb, 1.0h);
    mixedDiffuse += diffAlbedo[3] * half4(_DiffuseRemapScale3.rgb * splatControl.aaa, 1.0h);
    o.albedo = mixedDiffuse.rgb;

    half4 diffuseAlpha = half4(diffAlbedo[0].a, diffAlbedo[1].a, diffAlbedo[2].a, diffAlbedo[3].a);
    half4 smoothnessConstants = half4(_Smoothness0, _Smoothness1, _Smoothness2, _Smoothness3);
    half4 smoothnessSources = half4(_SmoothnessSource0, _SmoothnessSource1, _SmoothnessSource2, _SmoothnessSource3);
    half4 defaultSmoothness = (smoothnessSources < 0.5h) ? diffuseAlpha * smoothnessConstants :
                              ((smoothnessSources < 1.5h) ? diffuseAlpha : smoothnessConstants);
    defaultSmoothness = lerp(defaultSmoothness, half4(masks[0].a, masks[1].a, masks[2].a, masks[3].a), hasMask);
    o.smoothness = dot(splatControl, defaultSmoothness);

    half4 defaultMetallic = half4(_Metallic0, _Metallic1, _Metallic2, _Metallic3);
    defaultMetallic = lerp(defaultMetallic, half4(masks[0].r, masks[1].r, masks[2].r, masks[3].r), hasMask);
    o.metallic = dot(splatControl, defaultMetallic);

    half4 defaultOcclusion = half4(_MaskMapRemapScale0.g, _MaskMapRemapScale1.g, _MaskMapRemapScale2.g, _MaskMapRemapScale3.g) +
                             half4(_MaskMapRemapOffset0.g, _MaskMapRemapOffset1.g, _MaskMapRemapOffset2.g, _MaskMapRemapOffset3.g);
    defaultOcclusion = lerp(defaultOcclusion, half4(masks[0].g, masks[1].g, masks[2].g, masks[3].g), hasMask);
    o.occlusion = dot(splatControl, defaultOcclusion);

    if (_TriDebug > 0.5h)
        o.albedo = half3(triMask, rockMask, 0.15h) + o.albedo * 0.15h;

    return o;
}

#endif
