// JAM-062 stylised jungle water (hand-written URP 17.6 HLSL, Forward+ safe).
// Based on the scenario-unity-shaders AgentWater template, extended for the jungle look:
//   - colour from VERTICAL water depth (scene depth reconstructed to a world point), so the shallow
//     turquoise -> deep teal gradient and the foam width do not change with view angle (rope swing from above
//     or the low gameplay camera read the same).
//   - shoreline / intersection foam from the same depth difference: a solid contact line plus animated bands
//     that travel toward the shore, broken by a cellular noise channel.
//   - two scrolling ripple normal layers from one packed procedural texture (RG normal, B cellular, A macro).
//   - fresnel sky tint: sky gradient blended with the environment reflection (one cubemap tap, no planar).
//   - soft sun glints (Blinn lobe + soft threshold), main-light shadows received.
//   - refraction of the camera Opaque Texture (material toggle; needs URP asset > Opaque Texture, ON on PC_RPAsset).
//   - gentle world-space vertex waves with an analytic normal.
// Depth/fog contract: Transparent-10 queue, ZWrite Off, no DepthOnly/ShadowCaster pass. The water never enters
// _CameraDepthTexture, so its own depth fade and the VolumetricFog composite (BeforePostProcessing, opaque depth)
// both see the bed: no halo at the shore. Needs URP asset > Depth Texture ON (PC_RPAsset: on; Mobile_RPAsset: off).
// Perspective cameras only.
Shader "GameJam/VFX/Stylised Water"
{
    Properties
    {
        [Header(Depth Colour)]
        _ShallowColor ("Shallow Color", Color) = (0.24, 0.86, 0.80, 1)
        _DeepColor ("Deep Color", Color) = (0.015, 0.28, 0.34, 1)
        _DepthDistance ("Depth To Deep (m, vertical)", Float) = 2.6
        _DepthCurve ("Depth Curve (power)", Range(0.2, 3)) = 1
        _Clarity ("Clarity (bed visible in shallows)", Range(0, 1)) = 0.8
        _RefractionTint ("Underwater Tint", Color) = (0.62, 0.95, 0.90, 1)
        _ShallowAlpha ("Shallow Alpha (no refraction)", Range(0, 1)) = 0.45
        _DeepAlpha ("Deep Alpha (no refraction)", Range(0, 1)) = 0.95
        _EdgeSoftness ("Edge Softness (m)", Float) = 0.12

        [Header(Sky Reflection)]
        _SkyHorizonColor ("Sky Horizon", Color) = (0.78, 0.95, 1.0, 1)
        _SkyZenithColor ("Sky Zenith", Color) = (0.32, 0.66, 0.95, 1)
        _ReflectionProbeWeight ("Env Reflection Weight", Range(0, 1)) = 0.35
        _FresnelPower ("Fresnel Power", Range(1, 8)) = 4
        _FresnelStrength ("Fresnel Strength", Range(0, 1)) = 0.65

        [Header(Sun Glints)]
        [HDR] _GlintColor ("Glint Color", Color) = (1.4, 1.35, 1.2, 1)
        _GlintSharpness ("Glint Sharpness", Range(16, 2048)) = 600
        _GlintThreshold ("Glint Threshold", Range(0, 1)) = 0.55
        _GlintNormalBoost ("Glint Normal Boost", Range(1, 4)) = 1.4

        [Header(Ripples)]
        [NoScaleOffset] _NoiseTex ("Packed Noise (RG normal, B cells, A macro)", 2D) = "gray" {}
        _RippleTilingA ("Ripple Tiling A (per m)", Float) = 0.11
        _RippleTilingB ("Ripple Tiling B (per m)", Float) = 0.23
        _RippleScrollA ("Ripple Scroll A (m/s xy)", Vector) = (0.045, 0.03, 0, 0)
        _RippleScrollB ("Ripple Scroll B (m/s xy)", Vector) = (-0.035, 0.05, 0, 0)
        _RippleStrength ("Ripple Strength", Range(0, 2)) = 0.7

        [Header(Refraction)]
        [Toggle(_WATER_REFRACTION)] _Refraction ("Refraction (needs Opaque Texture)", Float) = 1
        _RefractionStrength ("Refraction Strength (screen)", Range(0, 0.1)) = 0.03

        [Header(Foam)]
        _FoamColor ("Foam Color", Color) = (0.97, 1.0, 0.98, 1)
        _FoamDistance ("Contact Foam Width (m, vertical)", Float) = 0.4
        _FoamBandDistance ("Foam Band Reach (m, vertical)", Float) = 1.2
        _FoamBandCount ("Foam Bands", Float) = 2.5
        _FoamBandSpeed ("Foam Band Speed (bands/s)", Float) = 0.3
        _FoamBandWidth ("Foam Band Width", Range(0.02, 0.9)) = 0.32
        _FoamNoiseScale ("Foam Noise Tiling (per m)", Float) = 0.45
        _FoamNoiseScroll ("Foam Noise Scroll (m/s xy)", Vector) = (0.02, 0.015, 0, 0)
        _FoamSoftness ("Foam Edge Softness", Range(0.001, 0.3)) = 0.04
        _SurfaceFoam ("Open Water Foam Flecks", Range(0, 1)) = 0.1

        [Header(Lighting)]
        _AmbientStrength ("Ambient Strength", Range(0, 2)) = 1
        _ShadowStrength ("Received Shadow Strength", Range(0, 1)) = 0.55

        [Header(Vertex Waves)]
        _WaveAmplitude ("Wave Amplitude (m)", Float) = 0.05
        _WaveLength ("Wave Length (m)", Float) = 6
        _WaveSpeed ("Wave Speed (m/s)", Float) = 0.9

        [Header(Time)]
        _TimeScale ("Time Scale (0 = frozen)", Float) = 1
        _TimeOffset ("Time Offset (s)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
        CBUFFER_START(UnityPerMaterial)
            half4 _ShallowColor;
            half4 _DeepColor;
            float _DepthDistance;
            half _DepthCurve;
            half _Clarity;
            half4 _RefractionTint;
            half _ShallowAlpha;
            half _DeepAlpha;
            float _EdgeSoftness;
            half4 _SkyHorizonColor;
            half4 _SkyZenithColor;
            half _ReflectionProbeWeight;
            half _FresnelPower;
            half _FresnelStrength;
            half4 _GlintColor;
            half _GlintSharpness;
            half _GlintThreshold;
            half _GlintNormalBoost;
            float _RippleTilingA;
            float _RippleTilingB;
            float4 _RippleScrollA;
            float4 _RippleScrollB;
            half _RippleStrength;
            half _RefractionStrength;
            half4 _FoamColor;
            float _FoamDistance;
            float _FoamBandDistance;
            float _FoamBandCount;
            float _FoamBandSpeed;
            half _FoamBandWidth;
            float _FoamNoiseScale;
            float4 _FoamNoiseScroll;
            half _FoamSoftness;
            half _SurfaceFoam;
            half _AmbientStrength;
            half _ShadowStrength;
            float _WaveAmplitude;
            float _WaveLength;
            float _WaveSpeed;
            float _TimeScale;
            float _TimeOffset;
            half _Refraction;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "StylisedWaterForward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex WaterVert
            #pragma fragment WaterFrag
            #pragma shader_feature_local_fragment _WATER_REFRACTION
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float  eyeDepth   : TEXCOORD2;
                half   fogFactor  : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float WaterTime() { return _Time.y * _TimeScale + _TimeOffset; }

            // Two crossing sines in world XZ, added to Y; analytic normal.
            float WaveHeight(float2 xz, float t, out float3 normalWS)
            {
                float k = TWO_PI / max(_WaveLength, 0.01);
                float2 d1 = float2(0.8, 0.6), d2 = float2(-0.45, 0.89);
                float p1 = k * (dot(d1, xz) + _WaveSpeed * t);
                float p2 = 1.7 * k * (dot(d2, xz) + 0.8 * _WaveSpeed * t);
                float h = _WaveAmplitude * (sin(p1) + 0.5 * sin(p2));
                float2 dh = _WaveAmplitude * k * (cos(p1) * d1 + 0.85 * cos(p2) * d2);
                normalWS = normalize(float3(-dh.x, 1.0, -dh.y));
                return h;
            }

            Varyings WaterVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 waveNormal;
                positionWS.y += WaveHeight(positionWS.xz, WaterTime(), waveNormal);
                output.positionWS = positionWS;
                output.normalWS = waveNormal;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.eyeDepth = -TransformWorldToView(positionWS).z;
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            // Vertical water depth (m) under this surface point for a given screen UV.
            float VerticalDepthAt(float2 uv, float3 positionWS, float surfaceEye, out float sceneEye)
            {
                sceneEye = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                float3 camPos = GetCameraPositionWS();
                float3 sceneWS = camPos + (positionWS - camPos) * (sceneEye / max(surfaceEye, 1e-4));
                return positionWS.y - sceneWS.y;
            }

            half4 WaterFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float t = WaterTime();
                float3 positionWS = input.positionWS;
                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);

                // ---- depth -------------------------------------------------------------------------------------
                float sceneEye;
                float vDepth = max(VerticalDepthAt(screenUV, positionWS, input.eyeDepth, sceneEye), 0.0);
                // fully deep at _DepthDistance with zero slope there (C1 landing): a plain saturate() has a kink that
                // grazing views compress into a hard contour where a bank slope meets a flat bed
                half s = saturate(vDepth / max(_DepthDistance, 0.001));
                half g = pow(1.0h - (1.0h - s) * (1.0h - s), _DepthCurve);
                half shoreCalm = saturate(vDepth / 0.6);   // ripples and refraction calm down at the shore

                // ---- ripples: two scrolled layers of one packed texture -----------------------------------------
                float2 xz = positionWS.xz;
                half4 sA = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, xz * _RippleTilingA + _RippleScrollA.xy * _RippleTilingA * t);
                half4 sB = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(-xz.y, xz.x) * _RippleTilingB + _RippleScrollB.xy * _RippleTilingB * t);
                half2 slope = (sA.rg * 2.0h - 1.0h) + (sB.rg * 2.0h - 1.0h) * 0.7h;   // whiteout-style blend of xy slopes
                half macro = sA.a;
                half3 baseN = normalize(input.normalWS);
                half3 N = normalize(baseN + half3(slope.x, 0, slope.y) * (_RippleStrength * (0.35h + 0.65h * shoreCalm)));
                half3 Nglint = normalize(baseN + half3(slope.x, 0, slope.y) * (_RippleStrength * _GlintNormalBoost));

                // ---- lighting terms -----------------------------------------------------------------------------
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(positionWS));
                half shadow = lerp(1.0h, mainLight.shadowAttenuation, _ShadowStrength);
                half3 V = GetWorldSpaceNormalizeViewDir(positionWS);
                half3 ambient = SampleSH(half3(0, 1, 0)) * _AmbientStrength;
                half sunUp = saturate(mainLight.direction.y);
                half3 lightTerm = ambient + mainLight.color * (0.35h + 0.65h * sunUp) * shadow;

                // ---- water body ---------------------------------------------------------------------------------
                half3 body = lerp(_ShallowColor.rgb, _DeepColor.rgb, g) * lightTerm;
                half transmit = (1.0h - g) * _Clarity;

            #if defined(_WATER_REFRACTION)
                float2 offset = slope * (_RefractionStrength * shoreCalm);
                float2 refrUV = screenUV + offset;
                float refrEye = LinearEyeDepth(SampleSceneDepth(refrUV), _ZBufferParams);
                refrUV = (refrEye < input.eyeDepth) ? screenUV : refrUV;    // never refract things in front of the water
                half3 bed = SampleSceneColor(refrUV) * _RefractionTint.rgb;
                half3 under = lerp(body, bed, transmit);
                half alpha = 1.0h;
            #else
                half3 under = body;
                half alpha = lerp(_ShallowAlpha, _DeepAlpha, g);
            #endif

                // ---- fresnel sky tint -----------------------------------------------------------------------------
                half3 R = reflect(-V, N);
                half3 skyGrad = lerp(_SkyHorizonColor.rgb, _SkyZenithColor.rgb, saturate(R.y * 1.6h));
                half3 env = GlossyEnvironmentReflection(R, 0.12h, 1.0h);
                half3 sky = lerp(skyGrad * (0.6h + 0.4h * mainLight.color), env, _ReflectionProbeWeight);
                half fresnel = _FresnelStrength * pow(1.0h - saturate(dot(N, V)), _FresnelPower);
                half3 color = lerp(under, sky, fresnel);
            #if !defined(_WATER_REFRACTION)
                alpha = saturate(alpha + fresnel);
            #endif

                // ---- soft sun glints -------------------------------------------------------------------------------
                half3 H = SafeNormalize(mainLight.direction + V);
                half spec = pow(saturate(dot(Nglint, H)), _GlintSharpness);
                half glint = smoothstep(_GlintThreshold, _GlintThreshold + 0.25h, spec) + spec * 0.25h;
                color += _GlintColor.rgb * mainLight.color * (glint * mainLight.shadowAttenuation);

                // ---- foam -----------------------------------------------------------------------------------------
                float2 foamUV = xz * _FoamNoiseScale + _FoamNoiseScroll.xy * _FoamNoiseScale * t;
                half cells = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, foamUV).b;   // 0 at cell centres, ~1 at far edges
                half n = cells * 0.8h + macro * 0.2h;

                // contact line: solid where the water is thinner than _FoamDistance, noise-broken edge
                half contact = 1.0h - saturate(vDepth / max(_FoamDistance, 0.001));
                half aaC = max(fwidth(contact), 1e-3h);
                half foam = smoothstep(n - _FoamSoftness - aaC, n + _FoamSoftness + aaC, contact * 1.25h);

                // animated bands travelling toward the shore, fading with depth
                float d = vDepth / max(_FoamBandDistance, 0.001);
                float phase = d * _FoamBandCount + t * _FoamBandSpeed;
                float v = abs(frac(phase) - 0.5) * 2.0;       // 0 at band centre
                float aaB = max(fwidth(phase) * 2.0, 1e-3);
                half band = 1.0h - smoothstep(_FoamBandWidth - aaB, _FoamBandWidth + aaB, v);
                half reach = saturate(1.0h - d);
                band *= smoothstep(n * 0.9h - 0.05h, n * 0.9h + 0.05h, reach * reach);
                foam = max(foam, band);

                // sparse flecks on open water (cellular centres)
                half fleckMask = (1.0h - cells) * saturate(macro * 2.5h - 1.0h);   // only near cell centres, only in macro-bright patches
                half fleckCut = 1.0h - _SurfaceFoam * 0.5h;
                half fleck = smoothstep(fleckCut, fleckCut + 0.015h, fleckMask);
                foam = max(foam, fleck * 0.8h * shoreCalm);

                half3 foamCol = _FoamColor.rgb * (lightTerm * 0.85h + 0.15h);
                color = lerp(color, foamCol, foam * _FoamColor.a);
                alpha = max(alpha, foam * _FoamColor.a);

                // ---- soft contact edge: fade to the bed so the intersection never shows a hard line -------------
                half edge = saturate(vDepth / max(_EdgeSoftness, 1e-3));
            #if defined(_WATER_REFRACTION)
                color = lerp(SampleSceneColor(screenUV), color, edge);
            #else
                alpha *= edge;
            #endif

                color = MixFog(color, InitializeInputDataFog(float4(positionWS, 1.0), input.fogFactor));
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
