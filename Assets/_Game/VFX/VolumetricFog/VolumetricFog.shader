// JAM-042 volumetric height fog. Driven by VolumetricFogFeature (Render Graph, URP 17.6).
// Pass 0 raymarch (low res) -> 1/2 bilateral blur H/V (low res) -> 3 depth-aware upsample + blend composite.
// Keyword-free: shadows and cascade count are uniforms (dynamic branch), so there is one variant per pass.
Shader "Hidden/GameJam/VolumetricFog"
{
    HLSLINCLUDE
    #pragma target 3.5
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

    TEXTURE2D(_VFogTex);

    float4 _VFogFullSize;   // w, h, 1/w, 1/h of the camera target
    float4 _VFogLowSize;    // w, h, 1/w, 1/h of the raymarch target
    float4 _VFogParams0;    // density, baseHeight, heightFalloff, distanceStart
    float4 _VFogParams1;    // maxDistance, steps, anisotropy, mainLightIntensity
    float4 _VFogParams2;    // farFogScale, maxOpacity, shadowsOn, cascadeCount
    float4 _VFogParams3;    // downscale, frameJitter, farSunVisibility, unused
    float4 _VFogAlbedo;
    float4 _VFogAmbient;

    struct Attributes { uint vertexID : SV_VertexID; };
    struct Varyings   { float4 positionCS : SV_POSITION; };

    Varyings Vert(Attributes input)
    {
        Varyings o;
        o.positionCS = GetFullScreenTriangleVertexPosition(input.vertexID);
        return o;
    }

    // Full-res texel that represents a low-res texel. Raymarch, blur and upsample all use the same one,
    // so the depths they compare are identical (no edge mismatch on foliage).
    uint2 RepresentativeFullPixel(int2 lowPix)
    {
        int div = (int)_VFogParams3.x;
        int2 p = lowPix * div + (div >> 1);
        return (uint2)clamp(p, int2(0, 0), (int2)_VFogFullSize.xy - 1);
    }

    float EyeDepthAtFull(uint2 fullPix)
    {
        return LinearEyeDepth(LoadSceneDepth(fullPix), _ZBufferParams);
    }

    float EyeDepthAtLow(int2 lowPix)
    {
        lowPix = clamp(lowPix, int2(0, 0), (int2)_VFogLowSize.xy - 1);
        return EyeDepthAtFull(RepresentativeFullPixel(lowPix));
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off

        // 0: Raymarch
        Pass
        {
            Name "VolumetricFog Raymarch"
            Blend Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragRaymarch

            float InterleavedGradient(float2 p, float frame)
            {
                p += frame * 5.588238;
                return frac(52.9829189 * frac(dot(p, float2(0.06711056, 0.00583715))));
            }

            // Henyey-Greenstein, scaled by 4*pi so isotropic = 1 (same units as ambient).
            float PhaseHG(float cosTheta, float g)
            {
                float g2 = g * g;
                return (1.0 - g2) / pow(max(1.0 + g2 - 2.0 * g * cosTheta, 1e-4), 1.5);
            }

            float DensityAt(float h)
            {
                return _VFogParams0.x * exp(-_VFogParams0.z * max(h - _VFogParams0.y, 0.0));
            }

            // Exact optical depth of the clamped exponential height fog along a segment.
            float OpticalDepth(float h0, float dy, float len)
            {
                float D = _VFogParams0.x, base = _VFogParams0.y, F = _VFogParams0.z;
                if (abs(dy) < 1e-5)
                    return DensityAt(h0) * len;

                float sc = clamp((base - h0) / dy, 0.0, len);
                float belowLen = dy > 0.0 ? sc : len - sc;
                float aStart = dy > 0.0 ? sc : 0.0;
                float aEnd   = dy > 0.0 ? len : sc;
                float ha = h0 + dy * aStart;
                float he = h0 + dy * aEnd;
                float x = F * dy * (aEnd - aStart);
                float ea = exp(-F * max(ha - base, 0.0));
                float above = abs(x) < 1e-3
                    ? D * ea * (aEnd - aStart)
                    : D * (ea - exp(-F * max(he - base, 0.0))) / (F * dy);
                return D * belowLen + above;
            }

            float SunVisibility(float3 positionWS)
            {
                float farVis = _VFogParams3.z;
                float vis = farVis;
                UNITY_BRANCH
                if (_VFogParams2.z > 0.5)
                {
                    half cascade = _VFogParams2.w > 1.5 ? ComputeCascadeIndex(positionWS) : half(0.0);
                    float4 shadowCoord = float4(mul(_MainLightWorldToShadow[cascade], float4(positionWS, 1.0)).xyz, 0.0);
                    // One hard compare tap per step; the jitter + blur soften it (cheaper than URP's soft filters).
                    half s = SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, shadowCoord.xyz);
                    s = LerpWhiteTo(s, GetMainLightShadowParams().x);
                    s = BEYOND_SHADOW_FAR(shadowCoord) ? half(1.0) : s;
                    vis = lerp(s, farVis, GetMainLightShadowFade(positionWS));
                }
                return vis;
            }

            float4 FragRaymarch(Varyings input) : SV_Target
            {
                int2 lowPix = (int2)input.positionCS.xy;
                uint2 fullPix = RepresentativeFullPixel(lowPix);
                float2 uv = (fullPix + 0.5) * _VFogFullSize.zw;

                float deviceDepth = LoadSceneDepth(fullPix);
            #if !UNITY_REVERSED_Z
                deviceDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, deviceDepth);
            #endif
                float3 positionWS = ComputeWorldSpacePosition(uv, deviceDepth, UNITY_MATRIX_I_VP);
                float3 camPos = _WorldSpaceCameraPos.xyz;
                float3 toP = positionWS - camPos;
                float sceneDist = length(toP);
                float3 dir = toP / max(sceneDist, 1e-4);

                float tStart = _VFogParams0.w;
                float maxDist = _VFogParams1.x;
                int steps = (int)_VFogParams1.y;

                float3 sunColor = _MainLightColor.rgb * _VFogParams1.w;
                float phase = PhaseHG(dot(dir, _MainLightPosition.xyz), _VFogParams1.z);
                float3 sunScatter = sunColor * phase * _VFogAlbedo.rgb;
                float3 ambScatter = _VFogAmbient.rgb * _VFogAlbedo.rgb;

                float3 inscatter = 0.0;
                float T = 1.0;

                // Shadowed raymarch over [tStart, min(sceneDist, maxDist)], quadratic step spacing
                // (dense near the camera, where shadow-map detail and shafts are).
                float tEnd = min(sceneDist, maxDist);
                UNITY_BRANCH
                if (tEnd > tStart)
                {
                    float range = tEnd - tStart;
                    float jitter = InterleavedGradient((float2)lowPix, _VFogParams3.y);
                    float invSteps = 1.0 / steps;
                    UNITY_LOOP
                    for (int i = 0; i < steps; i++)
                    {
                        float ua = i * invSteps;
                        float ub = ua + invSteps;
                        float ta = tStart + range * ua * ua;
                        float tb = tStart + range * ub * ub;
                        float t = lerp(ta, tb, jitter);
                        float ds = tb - ta;
                        float3 p = camPos + dir * t;

                        float sigma = DensityAt(p.y);
                        float stepT = exp(-sigma * ds);
                        float3 L = sunScatter * SunVisibility(p) + ambScatter;
                        // Energy-conserving integration (albedo = scattering / extinction).
                        inscatter += T * L * (1.0 - stepT);
                        T *= stepT;
                    }
                }

                // Analytic, unshadowed far tail: hides distant LOD and chunk transitions cheaply.
                float tailStart = max(tEnd, tStart);
                UNITY_BRANCH
                if (sceneDist > tailStart && _VFogParams2.x > 0.0)
                {
                    float h0 = camPos.y + dir.y * tailStart;
                    float od = OpticalDepth(h0, dir.y, sceneDist - tailStart) * _VFogParams2.x;
                    float tailT = exp(-od);
                    inscatter += T * (sunScatter * _VFogParams3.z + ambScatter) * (1.0 - tailT);
                    T *= tailT;
                }

                // Opacity cap keeps the sky and far terrain from turning into a flat card.
                float opacity = 1.0 - T;
                float maxOpacity = _VFogParams2.y;
                if (opacity > maxOpacity)
                {
                    inscatter *= maxOpacity / max(opacity, 1e-4);
                    T = 1.0 - maxOpacity;
                }

                return float4(inscatter, T);
            }
            ENDHLSL
        }

        // 1: Bilateral blur, horizontal
        Pass
        {
            Name "VolumetricFog BlurH"
            Blend Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragBlurH

            float4 Blur(int2 p, int2 axis)
            {
                static const float kW[5] = { 1.0, 4.0, 6.0, 4.0, 1.0 };
                float zc = EyeDepthAtLow(p);
                float4 sum = 0.0;
                float wsum = 0.0;
                int2 hi = (int2)_VFogLowSize.xy - 1;
                UNITY_UNROLL
                for (int k = -2; k <= 2; k++)
                {
                    int2 q = clamp(p + axis * k, int2(0, 0), hi);
                    float z = EyeDepthAtLow(q);
                    float w = kW[k + 2] * exp2(-abs(z - zc) / max(zc, 1e-3) * 40.0);
                    sum += LOAD_TEXTURE2D(_VFogTex, q) * w;
                    wsum += w;
                }
                return sum / max(wsum, 1e-5);
            }

            float4 FragBlurH(Varyings input) : SV_Target { return Blur((int2)input.positionCS.xy, int2(1, 0)); }
            ENDHLSL
        }

        // 2: Bilateral blur, vertical
        Pass
        {
            Name "VolumetricFog BlurV"
            Blend Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragBlurV

            float4 Blur(int2 p, int2 axis)
            {
                static const float kW[5] = { 1.0, 4.0, 6.0, 4.0, 1.0 };
                float zc = EyeDepthAtLow(p);
                float4 sum = 0.0;
                float wsum = 0.0;
                int2 hi = (int2)_VFogLowSize.xy - 1;
                UNITY_UNROLL
                for (int k = -2; k <= 2; k++)
                {
                    int2 q = clamp(p + axis * k, int2(0, 0), hi);
                    float z = EyeDepthAtLow(q);
                    float w = kW[k + 2] * exp2(-abs(z - zc) / max(zc, 1e-3) * 40.0);
                    sum += LOAD_TEXTURE2D(_VFogTex, q) * w;
                    wsum += w;
                }
                return sum / max(wsum, 1e-5);
            }

            float4 FragBlurV(Varyings input) : SV_Target { return Blur((int2)input.positionCS.xy, int2(0, 1)); }
            ENDHLSL
        }

        // 3: Depth-aware upsample + composite. color = color * T + inscatter.
        Pass
        {
            Name "VolumetricFog Composite"
            Blend One SrcAlpha, Zero One

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragComposite

            float4 FragComposite(Varyings input) : SV_Target
            {
                uint2 fullPix = (uint2)input.positionCS.xy;
                float zc = EyeDepthAtFull(fullPix);
                float div = max(_VFogParams3.x, 1.0);

                float2 f = (float2(fullPix) + 0.5) / div - 0.5;
                int2 b = (int2)floor(f);
                float2 fr = f - b;
                int2 hi = (int2)_VFogLowSize.xy - 1;

                int2 q0 = clamp(b,               int2(0, 0), hi);
                int2 q1 = clamp(b + int2(1, 0),  int2(0, 0), hi);
                int2 q2 = clamp(b + int2(0, 1),  int2(0, 0), hi);
                int2 q3 = clamp(b + int2(1, 1),  int2(0, 0), hi);

                float4 rel = abs(float4(EyeDepthAtLow(q0), EyeDepthAtLow(q1), EyeDepthAtLow(q2), EyeDepthAtLow(q3)) - zc)
                             / max(zc, 1e-3);
                float4 wb = float4((1 - fr.x) * (1 - fr.y), fr.x * (1 - fr.y), (1 - fr.x) * fr.y, fr.x * fr.y);
                float4 w = wb / (rel * 50.0 + 1e-3);

                float4 s0 = LOAD_TEXTURE2D(_VFogTex, q0);
                float4 s1 = LOAD_TEXTURE2D(_VFogTex, q1);
                float4 s2 = LOAD_TEXTURE2D(_VFogTex, q2);
                float4 s3 = LOAD_TEXTURE2D(_VFogTex, q3);

                float4 fog = (s0 * w.x + s1 * w.y + s2 * w.z + s3 * w.w) / max(dot(w, 1.0), 1e-5);

                // No tap on this surface (thin leaf, branch silhouette): take the nearest-depth tap.
                float minRel = min(min(rel.x, rel.y), min(rel.z, rel.w));
                if (minRel > 0.05)
                {
                    fog = rel.x == minRel ? s0 : (rel.y == minRel ? s1 : (rel.z == minRel ? s2 : s3));
                }
                return fog;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
