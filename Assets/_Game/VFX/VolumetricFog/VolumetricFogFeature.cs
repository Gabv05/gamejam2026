using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace GameJam.VFX.VolumetricFog
{
    /// <summary>
    /// JAM-042 volumetric height fog for URP 17.6 (Render Graph only).
    /// Passes: raymarch at half or quarter resolution (IGN jitter, main-light shadow map,
    /// Henyey-Greenstein phase, analytic far tail) -> optional separable bilateral blur ->
    /// depth-aware upsample composited onto the camera colour with blending (no colour copy).
    /// All look and quality values come from the VolumetricFogSettings volume component.
    /// </summary>
    [DisallowMultipleRendererFeature("Volumetric Fog (GameJam)")]
    public sealed class VolumetricFogFeature : ScriptableRendererFeature
    {
        public enum CompositePoint
        {
            [Tooltip("After transparents, before post-processing: bloom and tonemapping grade the fog with the scene.")]
            BeforePostProcessing,
            [Tooltip("After the skybox, before transparents: transparents draw over the fog unfogged.")]
            BeforeTransparents,
        }

        [Serializable]
        public sealed class FeatureSettings
        {
            [Tooltip("Hidden/GameJam/VolumetricFog. Referenced here so the shader ships in player builds.")]
            public Shader shader;

            public CompositePoint compositePoint = CompositePoint.BeforePostProcessing;

            [Tooltip("Render in Scene view cameras (also respects the Scene view Fog toggle).")]
            public bool showInSceneView = true;
        }

        public FeatureSettings settings = new FeatureSettings();

        Material m_Material;
        VolumetricFogPass m_Pass;

        public override void Create()
        {
#if UNITY_EDITOR
            if (settings.shader == null)
                settings.shader = Shader.Find(VolumetricFogPass.k_ShaderName);
#endif
            if (settings.shader == null)
                return;

            if (m_Material == null || m_Material.shader != settings.shader)
            {
                CoreUtils.Destroy(m_Material);
                m_Material = CoreUtils.CreateEngineMaterial(settings.shader);
            }

            m_Pass ??= new VolumetricFogPass();
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (m_Material == null || m_Pass == null)
                return;

            Camera camera = renderingData.cameraData.camera;
            CameraType type = renderingData.cameraData.cameraType;
            if (type == CameraType.Preview || type == CameraType.Reflection)
                return;
#if UNITY_EDITOR
            if (type == CameraType.SceneView && (!settings.showInSceneView || !CoreUtils.IsSceneViewFogEnabled(camera)))
                return;
#endif
            var fog = VolumeManager.instance.stack.GetComponent<VolumetricFogSettings>();
            if (fog == null || !fog.IsActive())
                return;

            m_Pass.renderPassEvent = settings.compositePoint == CompositePoint.BeforeTransparents
                ? RenderPassEvent.AfterRenderingSkybox
                : RenderPassEvent.BeforeRenderingPostProcessing;
            m_Pass.Setup(m_Material, fog);
            renderer.EnqueuePass(m_Pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(m_Material);
            m_Material = null;
            m_Pass = null;
        }
    }

    sealed class VolumetricFogPass : ScriptableRenderPass
    {
        internal const string k_ShaderName = "Hidden/GameJam/VolumetricFog";

        const int k_PassRaymarch = 0;
        const int k_PassBlurH = 1;
        const int k_PassBlurV = 2;
        const int k_PassComposite = 3;

        static readonly int s_FogTex = Shader.PropertyToID("_VFogTex");
        static readonly int s_FullSize = Shader.PropertyToID("_VFogFullSize");      // w, h, 1/w, 1/h
        static readonly int s_LowSize = Shader.PropertyToID("_VFogLowSize");        // w, h, 1/w, 1/h
        static readonly int s_Params0 = Shader.PropertyToID("_VFogParams0");        // density, baseHeight, falloff, distanceStart
        static readonly int s_Params1 = Shader.PropertyToID("_VFogParams1");        // maxDistance, steps, anisotropy, mainLightIntensity
        static readonly int s_Params2 = Shader.PropertyToID("_VFogParams2");        // farFogScale, maxOpacity, shadowsOn, cascadeCount
        static readonly int s_Params3 = Shader.PropertyToID("_VFogParams3");        // downscale, frameJitter, farSunVisibility, unused
        static readonly int s_Albedo = Shader.PropertyToID("_VFogAlbedo");
        static readonly int s_Ambient = Shader.PropertyToID("_VFogAmbient");

        class RaymarchData
        {
            public Material material;
            public MaterialPropertyBlock props;
            public Vector4 fullSize, lowSize, p0, p1, p2, p3, albedo, ambient;
        }

        class BlurData
        {
            public Material material;
            public MaterialPropertyBlock props;
            public TextureHandle source;
            public Vector4 fullSize, lowSize, p3;
            public int pass;
        }

        class CompositeData
        {
            public Material material;
            public MaterialPropertyBlock props;
            public TextureHandle fog;
            public Vector4 fullSize, lowSize, p3;
        }

        // Allocated once; reused every frame (no per-frame GC).
        readonly MaterialPropertyBlock m_RaymarchProps = new MaterialPropertyBlock();
        readonly MaterialPropertyBlock m_BlurHProps = new MaterialPropertyBlock();
        readonly MaterialPropertyBlock m_BlurVProps = new MaterialPropertyBlock();
        readonly MaterialPropertyBlock m_CompositeProps = new MaterialPropertyBlock();
        readonly ProfilingSampler m_RaymarchSampler = new ProfilingSampler("VolumetricFog.Raymarch");
        readonly ProfilingSampler m_BlurSampler = new ProfilingSampler("VolumetricFog.Blur");
        readonly ProfilingSampler m_CompositeSampler = new ProfilingSampler("VolumetricFog.Composite");

        Material m_Material;
        VolumetricFogSettings m_Fog;

        public VolumetricFogPass()
        {
            profilingSampler = new ProfilingSampler("VolumetricFog");
            // The composite blends onto the camera colour; it must not be the back buffer.
            requiresIntermediateTexture = true;
            // Raymarch and upsample read scene depth.
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public void Setup(Material material, VolumetricFogSettings fog)
        {
            m_Material = material;
            m_Fog = fog;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (m_Material == null || m_Fog == null)
                return;

            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            UniversalShadowData shadowData = frameData.Get<UniversalShadowData>();
            UniversalLightData lightData = frameData.Get<UniversalLightData>();

            // XR-safe: the passes use 2D (non-array) targets; skip stereo rather than render one eye wrong.
            if (cameraData.xr != null && cameraData.xr.enabled)
                return;
            if (cameraData.renderType == CameraRenderType.Overlay)
                return;
            if (resourceData.isActiveTargetBackBuffer)
                return;

            TextureHandle depth = resourceData.cameraDepthTexture;
            TextureHandle color = resourceData.activeColorTexture;
            if (!depth.IsValid() || !color.IsValid())
                return;

            TextureDesc colorDesc = renderGraph.GetTextureDesc(color);
            int fullW = colorDesc.width;
            int fullH = colorDesc.height;
            if (fullW <= 0 || fullH <= 0)
                return;

            int div = (int)m_Fog.resolution.value;
            int lowW = Mathf.Max(1, (fullW + div - 1) / div);
            int lowH = Mathf.Max(1, (fullH + div - 1) / div);

            // Graph-derived descriptor: keep everything from the camera colour except what must differ.
            TextureDesc lowDesc = colorDesc;
            lowDesc.width = lowW;
            lowDesc.height = lowH;
            lowDesc.format = GraphicsFormat.R16G16B16A16_SFloat;
            lowDesc.msaaSamples = MSAASamples.None;
            lowDesc.bindTextureMS = false;
            lowDesc.useMipMap = false;
            lowDesc.enableRandomWrite = false;
            lowDesc.filterMode = FilterMode.Point;
            lowDesc.wrapMode = TextureWrapMode.Clamp;
            lowDesc.clearBuffer = false;
            lowDesc.name = "_VFogRaymarch";

            TextureHandle fogA = renderGraph.CreateTexture(lowDesc);

            TextureHandle mainShadows = resourceData.mainShadowsTexture;
            bool shadowsOn = m_Fog.mainLightShadows.value
                             && shadowData.supportsMainLightShadows
                             && lightData.mainLightIndex >= 0
                             && mainShadows.IsValid();

            bool taa = cameraData.antialiasing == AntialiasingMode.TemporalAntiAliasing;

            var fullSize = new Vector4(fullW, fullH, 1f / fullW, 1f / fullH);
            var lowSize = new Vector4(lowW, lowH, 1f / lowW, 1f / lowH);
            var p3 = new Vector4(div, taa ? (Time.frameCount & 63) : 0f, m_Fog.farSunVisibility.value, 0f);

            // 1. Raymarch.
            using (var builder = renderGraph.AddRasterRenderPass<RaymarchData>("VolumetricFog Raymarch", out var data, m_RaymarchSampler))
            {
                data.material = m_Material;
                data.props = m_RaymarchProps;
                data.fullSize = fullSize;
                data.lowSize = lowSize;
                data.p0 = new Vector4(m_Fog.density.value, m_Fog.baseHeight.value, m_Fog.heightFalloff.value, m_Fog.distanceStart.value);
                data.p1 = new Vector4(m_Fog.maxDistance.value, m_Fog.steps.value, m_Fog.anisotropy.value, m_Fog.mainLightIntensity.value);
                data.p2 = new Vector4(m_Fog.farFogScale.value, m_Fog.maxOpacity.value, shadowsOn ? 1f : 0f,
                    Mathf.Max(1, shadowData.mainLightShadowCascadesCount));
                data.p3 = p3;
                Color a = m_Fog.albedo.value;
                Color amb = m_Fog.ambientColor.value;
                data.albedo = new Vector4(a.r, a.g, a.b, 0f);
                data.ambient = new Vector4(amb.r, amb.g, amb.b, 0f);

                builder.UseTexture(depth, AccessFlags.Read);
                if (shadowsOn)
                    builder.UseTexture(mainShadows, AccessFlags.Read);
                builder.SetRenderAttachment(fogA, 0, AccessFlags.WriteAll);

                builder.SetRenderFunc(static (RaymarchData d, RasterGraphContext ctx) =>
                {
                    MaterialPropertyBlock p = d.props;
                    p.Clear();
                    p.SetVector(s_FullSize, d.fullSize);
                    p.SetVector(s_LowSize, d.lowSize);
                    p.SetVector(s_Params0, d.p0);
                    p.SetVector(s_Params1, d.p1);
                    p.SetVector(s_Params2, d.p2);
                    p.SetVector(s_Params3, d.p3);
                    p.SetVector(s_Albedo, d.albedo);
                    p.SetVector(s_Ambient, d.ambient);
                    ctx.cmd.DrawProcedural(Matrix4x4.identity, d.material, k_PassRaymarch, MeshTopology.Triangles, 3, 1, p);
                });
            }

            TextureHandle fogResult = fogA;

            // 2. Separable depth-aware blur (H then V) at low resolution.
            if (m_Fog.bilateralBlur.value)
            {
                lowDesc.name = "_VFogBlur";
                TextureHandle fogB = renderGraph.CreateTexture(lowDesc);
                AddBlur(renderGraph, k_PassBlurH, m_BlurHProps, fogA, fogB, depth, fullSize, lowSize, p3);
                AddBlur(renderGraph, k_PassBlurV, m_BlurVProps, fogB, fogA, depth, fullSize, lowSize, p3);
                fogResult = fogA;
            }

            // 3. Depth-aware upsample + composite with blending: color = color * T + inscatter.
            using (var builder = renderGraph.AddRasterRenderPass<CompositeData>("VolumetricFog Composite", out var data, m_CompositeSampler))
            {
                data.material = m_Material;
                data.props = m_CompositeProps;
                data.fog = fogResult;
                data.fullSize = fullSize;
                data.lowSize = lowSize;
                data.p3 = p3;

                builder.UseTexture(fogResult, AccessFlags.Read);
                builder.UseTexture(depth, AccessFlags.Read);
                builder.SetRenderAttachment(color, 0, AccessFlags.ReadWrite);

                builder.SetRenderFunc(static (CompositeData d, RasterGraphContext ctx) =>
                {
                    MaterialPropertyBlock p = d.props;
                    p.Clear();
                    p.SetTexture(s_FogTex, d.fog);
                    p.SetVector(s_FullSize, d.fullSize);
                    p.SetVector(s_LowSize, d.lowSize);
                    p.SetVector(s_Params3, d.p3);
                    ctx.cmd.DrawProcedural(Matrix4x4.identity, d.material, k_PassComposite, MeshTopology.Triangles, 3, 1, p);
                });
            }
        }

        void AddBlur(RenderGraph renderGraph, int pass, MaterialPropertyBlock props, TextureHandle source, TextureHandle dest,
            TextureHandle depth, Vector4 fullSize, Vector4 lowSize, Vector4 p3)
        {
            using (var builder = renderGraph.AddRasterRenderPass<BlurData>(
                       pass == k_PassBlurH ? "VolumetricFog BlurH" : "VolumetricFog BlurV", out var data, m_BlurSampler))
            {
                data.material = m_Material;
                data.props = props;
                data.source = source;
                data.fullSize = fullSize;
                data.lowSize = lowSize;
                data.p3 = p3;
                data.pass = pass;

                builder.UseTexture(source, AccessFlags.Read);
                builder.UseTexture(depth, AccessFlags.Read);
                builder.SetRenderAttachment(dest, 0, AccessFlags.WriteAll);

                builder.SetRenderFunc(static (BlurData d, RasterGraphContext ctx) =>
                {
                    MaterialPropertyBlock p = d.props;
                    p.Clear();
                    p.SetTexture(s_FogTex, d.source);
                    p.SetVector(s_FullSize, d.fullSize);
                    p.SetVector(s_LowSize, d.lowSize);
                    p.SetVector(s_Params3, d.p3);
                    ctx.cmd.DrawProcedural(Matrix4x4.identity, d.material, d.pass, MeshTopology.Triangles, 3, 1, p);
                });
            }
        }
    }
}
