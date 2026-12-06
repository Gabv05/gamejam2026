using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace GameJam.VFX.VolumetricFog
{
    /// <summary>Resolution of the raymarch buffer relative to the camera target.</summary>
    public enum VolumetricFogResolution
    {
        Half = 2,
        Quarter = 4,
    }

    [Serializable]
    public sealed class VolumetricFogResolutionParameter : VolumeParameter<VolumetricFogResolution>
    {
        public VolumetricFogResolutionParameter(VolumetricFogResolution value, bool overrideState = false)
            : base(value, overrideState) { }
    }

    /// <summary>
    /// Volume-driven settings for the jungle volumetric height fog (JAM-042).
    /// Every field is a VolumeParameter so per-area profiles blend.
    /// Density 0 (the default) means the effect is off and the passes are skipped.
    /// </summary>
    [Serializable, VolumeComponentMenu("GameJam/Volumetric Fog")]
    [DisplayInfo(name = "Volumetric Fog (GameJam)")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    [VolumeRequiresRendererFeatures(typeof(VolumetricFogFeature))]
    public sealed class VolumetricFogSettings : VolumeComponent
    {
        [Header("Density")]
        [Tooltip("Extinction per metre at and below Base Height. 0 disables the effect.")]
        public ClampedFloatParameter density = new ClampedFloatParameter(0f, 0f, 0.2f);

        [Tooltip("World height (m) below which fog density is constant.")]
        public FloatParameter baseHeight = new FloatParameter(0f);

        [Tooltip("Exponential falloff per metre above Base Height. Density halves every 0.693 / falloff metres.")]
        public ClampedFloatParameter heightFalloff = new ClampedFloatParameter(0.05f, 0.001f, 1f);

        [Tooltip("Camera distance (m) where fog starts.")]
        public MinFloatParameter distanceStart = new MinFloatParameter(1f, 0f);

        [Tooltip("Raymarched (shadowed) range in metres. Fog beyond this is integrated analytically without shadows.")]
        public ClampedFloatParameter maxDistance = new ClampedFloatParameter(96f, 8f, 1000f);

        [Tooltip("Scale on the analytic fog beyond Max Distance (distant haze that hides LOD and chunk pop). 0 = none.")]
        public ClampedFloatParameter farFogScale = new ClampedFloatParameter(1f, 0f, 4f);

        [Tooltip("Upper limit of the total fog opacity per pixel; keeps the sky and far terrain from washing out to a flat colour.")]
        public ClampedFloatParameter maxOpacity = new ClampedFloatParameter(0.92f, 0f, 1f);

        [Header("Colour and light")]
        [Tooltip("Scattering albedo (fog colour under white light).")]
        public ColorParameter albedo = new ColorParameter(new Color(0.78f, 0.86f, 0.76f), false, false, true);

        [Tooltip("Ambient in-scattered light (HDR). Fog colour where the sun does not reach.")]
        public ColorParameter ambientColor = new ColorParameter(new Color(0.32f, 0.40f, 0.33f), true, false, true);

        [Tooltip("Main light contribution scale.")]
        public MinFloatParameter mainLightIntensity = new MinFloatParameter(1f, 0f);

        [Tooltip("Henyey-Greenstein anisotropy: 0 isotropic, towards 1 strong forward scattering (bright towards the sun).")]
        public ClampedFloatParameter anisotropy = new ClampedFloatParameter(0.6f, -0.9f, 0.95f);

        [Tooltip("Sample the main light shadow map along the ray (light shafts through the canopy).")]
        public BoolParameter mainLightShadows = new BoolParameter(true);

        [Tooltip("Sun visibility used where there is no shadow map (beyond the shadow distance, or shadows off): the average canopy gap. 1 = open sky.")]
        public ClampedFloatParameter farSunVisibility = new ClampedFloatParameter(0.35f, 0f, 1f);

        [Header("Quality")]
        [Tooltip("Raymarch samples per pixel within Max Distance.")]
        public ClampedIntParameter steps = new ClampedIntParameter(24, 4, 96);

        [Tooltip("Raymarch buffer resolution.")]
        public VolumetricFogResolutionParameter resolution = new VolumetricFogResolutionParameter(VolumetricFogResolution.Half);

        [Tooltip("Depth-aware separable blur of the raymarch buffer (removes jitter noise).")]
        public BoolParameter bilateralBlur = new BoolParameter(true);

        public bool IsActive() => active && density.value > 0f;
    }
}
