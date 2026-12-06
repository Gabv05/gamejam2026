using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace GameJam.Editor
{
    /// <summary>
    /// Builds the JAM-044 surface FX assets under Assets/_Game/VFX/Surface: procedural textures, a pebble mesh,
    /// URP particle materials, the pooled SurfaceFxPool prefab and the SurfaceFxConfig. Idempotent; the config is
    /// only created once so tuned values survive a rebuild.
    /// </summary>
    public static class SurfaceFxBuilder
    {
        public const string Root = "Assets/_Game/VFX/Surface";
        const string TexDir = Root + "/Textures";
        const string MatDir = Root + "/Materials";
        const string MeshDir = Root + "/Meshes";
        const string PrefabDir = Root + "/Prefabs";
        public const string ConfigPath = Root + "/SurfaceFxConfig.asset";
        public const string PoolPrefabPath = PrefabDir + "/SurfaceFxPool.prefab";
        const string PlayerPrefabPath = "Assets/_Game/Prefabs/Player.prefab";

        [MenuItem("GameJam/VFX/Build Surface FX Assets")]
        public static void BuildAll()
        {
            EnsureFolder(Root); EnsureFolder(TexDir); EnsureFolder(MatDir); EnsureFolder(MeshDir); EnsureFolder(PrefabDir);

            Texture2D dust = MakeDustFlipbook(TexDir + "/T_SurfaceDust_2x2.png");
            Texture2D fleck = MakeFleck(TexDir + "/T_SurfaceFleck.png");
            Mesh pebble = MakePebbleMesh(MeshDir + "/SurfaceFx_Pebble.asset");

            Material mDust = MakeMaterial(MatDir + "/M_SurfaceDust.mat", "Universal Render Pipeline/Particles/Simple Lit", dust, Mode.Transparent);
            Material mFleck = MakeMaterial(MatDir + "/M_SurfaceFleck.mat", "Universal Render Pipeline/Particles/Unlit", fleck, Mode.Cutout);
            Material mPebble = MakeMaterial(MatDir + "/M_SurfacePebble.mat", "Universal Render Pipeline/Particles/Simple Lit", null, Mode.Opaque);

            BuildPoolPrefab(mDust, mFleck, mPebble, pebble);
            EnsureConfig(false);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[SurfaceFx] Built assets under " + Root);
        }

        [MenuItem("GameJam/VFX/Reset Surface FX Config To Defaults")]
        public static void ResetConfig() { EnsureConfig(true); }

        [MenuItem("GameJam/VFX/Attach Surface FX To Selection")]
        public static void AttachToSelection()
        {
            GameObject go = Selection.activeGameObject;
            if (go == null) { Debug.LogWarning("[SurfaceFx] Select the player object first."); return; }
            Attach(go);
        }

        [MenuItem("GameJam/VFX/Attach Surface FX To Player.prefab (only when handed over)")]
        public static void AttachToPlayerPrefab()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                Attach(root);
                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            Debug.Log("[SurfaceFx] PlayerSurfaceFx attached to " + PlayerPrefabPath);
        }

        /// <summary>Add PlayerSurfaceFx to the object holding PlayerController and wire config and pool prefab.</summary>
        public static PlayerSurfaceFx Attach(GameObject go)
        {
            var pc = go.GetComponentInChildren<PlayerController>(true);
            GameObject host = pc != null ? pc.gameObject : go;
            var fx = host.GetComponent<PlayerSurfaceFx>();
            if (fx == null) fx = host.AddComponent<PlayerSurfaceFx>();
            var so = new SerializedObject(fx);
            so.FindProperty("config").objectReferenceValue = AssetDatabase.LoadAssetAtPath<SurfaceFxConfig>(ConfigPath);
            so.FindProperty("poolPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<SurfaceFxPool>(PoolPrefabPath);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(fx);
            return fx;
        }

        // ------------------------------------------------------------------ config

        static void EnsureConfig(bool reset)
        {
            var cfg = AssetDatabase.LoadAssetAtPath<SurfaceFxConfig>(ConfigPath);
            if (cfg == null)
            {
                cfg = ScriptableObject.CreateInstance<SurfaceFxConfig>();
                cfg.profiles = SurfaceFxConfig.CreateDefaultProfiles();
                AssetDatabase.CreateAsset(cfg, ConfigPath);
            }
            else if (reset)
            {
                cfg.profiles = SurfaceFxConfig.CreateDefaultProfiles();
                EditorUtility.SetDirty(cfg);
            }
        }

        // ------------------------------------------------------------------ prefab

        static void BuildPoolPrefab(Material mDust, Material mFleck, Material mPebble, Mesh pebbleMesh)
        {
            var root = new GameObject("SurfaceFxPool");
            ParticleSystem dust = MakeSystem(root.transform, "Dust", 96, -0.015f);
            ParticleSystem fleck = MakeSystem(root.transform, "Fleck", 96, 0.7f);
            ParticleSystem pebble = MakeSystem(root.transform, "Pebble", 48, 1.1f);

            // Dust: soft flipbook, random fixed frame, fades in and out, grows and slows.
            var dm = dust.main;
            dm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var dcol = dust.colorOverLifetime;
            dcol.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.5f, 0.55f), new GradientAlphaKey(0f, 1f) });
            dcol.color = g;
            var dsz = dust.sizeOverLifetime;
            dsz.enabled = true;
            dsz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.45f, 3f, 3f), new Keyframe(0.4f, 0.85f, 0.6f, 0.6f), new Keyframe(1f, 1f, 0.2f, 0.2f)));
            var dlim = dust.limitVelocityOverLifetime;
            dlim.enabled = true;
            dlim.limit = 0.1f;
            dlim.dampen = 0.05f;
            dlim.drag = 2.2f;
            var dts = dust.textureSheetAnimation;
            dts.enabled = true;
            dts.mode = ParticleSystemAnimationMode.Grid;
            dts.numTilesX = 2; dts.numTilesY = 2;
            dts.animation = ParticleSystemAnimationType.WholeSheet;
            dts.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
            dts.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.99f);
            dts.cycleCount = 1;
            var dr = dust.GetComponent<ParticleSystemRenderer>();
            dr.renderMode = ParticleSystemRenderMode.Billboard;
            dr.sharedMaterial = mDust;
            dr.sortMode = ParticleSystemSortMode.None;
            dr.maxParticleSize = 0.3f;

            // Fleck: tiny stretched cut-out billboards that shrink away.
            var fl = fleck.main;
            fl.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var fsz = fleck.sizeOverLifetime;
            fsz.enabled = true;
            fsz.size = new ParticleSystem.MinMaxCurve(1f, Shrink());
            var fr = fleck.GetComponent<ParticleSystemRenderer>();
            fr.renderMode = ParticleSystemRenderMode.Stretch;
            fr.velocityScale = 0.05f;
            fr.lengthScale = 1.6f;
            fr.cameraVelocityScale = 0f;
            fr.sharedMaterial = mFleck;
            fr.maxParticleSize = 0.05f;

            // Pebble: instanced low-poly mesh, 3D rotation, shrinks at the end of life.
            var pm = pebble.main;
            pm.startRotation3D = true;
            var psz = pebble.sizeOverLifetime;
            psz.enabled = true;
            psz.size = new ParticleSystem.MinMaxCurve(1f, Shrink());
            var pr = pebble.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.Mesh;
            pr.mesh = pebbleMesh;
            pr.sharedMaterial = mPebble;
            pr.enableGPUInstancing = true;
            pr.maxParticleSize = 0.1f;

            var pool = root.AddComponent<SurfaceFxPool>();
            var so = new SerializedObject(pool);
            so.FindProperty("dust").objectReferenceValue = dust;
            so.FindProperty("fleck").objectReferenceValue = fleck;
            so.FindProperty("pebble").objectReferenceValue = pebble;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, PoolPrefabPath);
            Object.DestroyImmediate(root);
        }

        static AnimationCurve Shrink()
        {
            return new AnimationCurve(new Keyframe(0f, 1f, 0f, 0f), new Keyframe(0.6f, 0.95f, -0.2f, -0.2f), new Keyframe(1f, 0f, -3f, -3f));
        }

        static ParticleSystem MakeSystem(Transform parent, string name, int max, float gravity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 1f;
            main.loop = true;
            main.playOnAwake = false;
            main.prewarm = false;
            main.startLifetime = 1f;
            main.startSpeed = 0f;
            main.startSize = 0.3f;
            main.startColor = Color.white;
            main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.gravityModifier = gravity;
            main.stopAction = ParticleSystemStopAction.None;
            main.cullingMode = ParticleSystemCullingMode.Automatic;
            main.useUnscaledTime = false;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            r.allowOcclusionWhenDynamic = false;
            return ps;
        }

        // ------------------------------------------------------------------ materials

        enum Mode { Opaque, Cutout, Transparent }

        static Material MakeMaterial(string path, string shaderName, Texture2D tex, Mode mode)
        {
            Shader sh = Shader.Find(shaderName);
            if (sh == null) { Debug.LogError("[SurfaceFx] Shader not found: " + shaderName); return null; }
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            if (tex != null) m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.05f);
            if (m.HasProperty("_SpecColor")) m.SetColor("_SpecColor", new Color(0.05f, 0.05f, 0.05f, 1f));
            if (m.HasProperty("_SpecularHighlights")) { m.SetFloat("_SpecularHighlights", 0f); m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); }
            m.SetFloat("_Cull", 2f);
            switch (mode)
            {
                case Mode.Transparent:
                    m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f); m.SetFloat("_AlphaClip", 0f);
                    m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                    m.SetFloat("_ZWrite", 0f);
                    m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.DisableKeyword("_ALPHATEST_ON"); m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                    m.SetOverrideTag("RenderType", "Transparent");
                    m.renderQueue = (int)RenderQueue.Transparent;
                    m.SetShaderPassEnabled("ShadowCaster", false);
                    SoftParticles(m);
                    break;
                case Mode.Cutout:
                    m.SetFloat("_Surface", 0f); m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.5f);
                    m.SetFloat("_SrcBlend", 1f); m.SetFloat("_DstBlend", 0f); m.SetFloat("_ZWrite", 1f);
                    m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.EnableKeyword("_ALPHATEST_ON");
                    m.SetOverrideTag("RenderType", "TransparentCutout");
                    m.renderQueue = (int)RenderQueue.AlphaTest;
                    m.SetShaderPassEnabled("ShadowCaster", false);
                    break;
                default:
                    m.SetFloat("_Surface", 0f); m.SetFloat("_AlphaClip", 0f);
                    m.SetFloat("_SrcBlend", 1f); m.SetFloat("_DstBlend", 0f); m.SetFloat("_ZWrite", 1f);
                    m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.DisableKeyword("_ALPHATEST_ON");
                    m.SetOverrideTag("RenderType", "Opaque");
                    m.renderQueue = (int)RenderQueue.Geometry;
                    m.SetShaderPassEnabled("ShadowCaster", false);
                    break;
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Soft particles hide the quad-meets-ground cut, but only work when the URP asset renders a depth texture.</summary>
        static void SoftParticles(Material m)
        {
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            bool depth = urp != null && urp.supportsCameraDepthTexture;
            m.SetFloat("_SoftParticlesEnabled", depth ? 1f : 0f);
            m.SetFloat("_SoftParticlesNearFadeDistance", 0f);
            m.SetFloat("_SoftParticlesFarFadeDistance", 0.4f);
            m.SetVector("_SoftParticleFadeParams", depth ? new Vector4(0f, 1f / 0.4f, 0f, 0f) : Vector4.zero);
            if (depth) m.EnableKeyword("_SOFTPARTICLES_ON"); else m.DisableKeyword("_SOFTPARTICLES_ON");
        }

        // ------------------------------------------------------------------ textures

        static Texture2D MakeDustFlipbook(string path)
        {
            const int cell = 128, n = 2, size = cell * n;
            var px = new Color32[size * size];
            for (int cy = 0; cy < n; cy++)
            for (int cx = 0; cx < n; cx++)
            {
                int seed = 11 + cx * 7 + cy * 13;
                for (int y = 0; y < cell; y++)
                for (int x = 0; x < cell; x++)
                {
                    float u = (x + 0.5f) / cell * 2f - 1f, v = (y + 0.5f) / cell * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float nz = Fbm(u * 2.4f + seed, v * 2.4f - seed, seed);
                    float edge = 0.62f + 0.34f * (nz - 0.5f) * 2f;
                    float a = 1f - Smooth(0.1f, 1f, r / Mathf.Max(0.2f, edge));
                    float body = 0.5f + 0.6f * Fbm(u * 5f - seed, v * 5f + seed, seed + 3);
                    a = Mathf.Clamp01(a * a * body);
                    a *= 1f - Smooth(0.82f, 1f, Mathf.Max(Mathf.Abs(u), Mathf.Abs(v)));
                    byte c = (byte)Mathf.RoundToInt(Mathf.Lerp(190f, 255f, nz));
                    px[(cy * cell + y) * size + cx * cell + x] = new Color32(c, c, c, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            return WriteTexture(path, size, size, px, alphaIsTransparency: true);
        }

        static Texture2D MakeFleck(string path)
        {
            const int s = 32;
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float u = (x + 0.5f) / s * 2f - 1f, v = (y + 0.5f) / s * 2f - 1f;
                float d = Mathf.Abs(u) * 1.0f + Mathf.Abs(v) * 1.5f + 0.15f * Mathf.Sin(u * 5f);
                float a = Mathf.Clamp01((0.85f - d) * 6f);
                px[y * s + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
            return WriteTexture(path, s, s, px, alphaIsTransparency: false);
        }

        static Texture2D WriteTexture(string path, int w, int h, Color32[] px, bool alphaIsTransparency)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.SetPixels32(px);
            t.Apply();
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = true;
            imp.alphaSource = TextureImporterAlphaSource.FromInput;
            imp.alphaIsTransparency = alphaIsTransparency;
            imp.mipmapEnabled = false;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.filterMode = FilterMode.Bilinear;
            imp.maxTextureSize = 256;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static float Smooth(float a, float b, float x) { x = Mathf.Clamp01((x - a) / (b - a)); return x * x * (3f - 2f * x); }

        static float Hash(int x, int y, int s)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + s * 1442695041;
                h = (h ^ (h >> 13)) * 1274126177;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / (float)0x1000000;
            }
        }

        static float VNoise(float x, float y, int s)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            float a = Hash(xi, yi, s), b = Hash(xi + 1, yi, s), c = Hash(xi, yi + 1, s), d = Hash(xi + 1, yi + 1, s);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        static float Fbm(float x, float y, int s)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int i = 0; i < 4; i++) { sum += VNoise(x, y, s + i) * amp; norm += amp; x *= 2f; y *= 2f; amp *= 0.5f; }
            return sum / norm;
        }

        // ------------------------------------------------------------------ mesh

        static Mesh MakePebbleMesh(string path)
        {
            // Icosahedron with seeded vertex jitter, flat shaded (60 vertices, 20 triangles), unit diameter.
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            Vector3[] v =
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1)
            };
            int[] f =
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1
            };
            for (int i = 0; i < v.Length; i++)
            {
                float j = 0.75f + 0.5f * Hash(i, 3, 91);
                v[i] = v[i].normalized * 0.5f * j;
                v[i].y *= 0.8f;
            }
            var verts = new Vector3[f.Length];
            var norms = new Vector3[f.Length];
            var tris = new int[f.Length];
            for (int i = 0; i < f.Length; i += 3)
            {
                Vector3 a = v[f[i]], b = v[f[i + 1]], c = v[f[i + 2]];
                Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                if (Vector3.Dot(n, (a + b + c) / 3f) < 0f) { Vector3 tmp = b; b = c; c = tmp; n = -n; }
                verts[i] = a; verts[i + 1] = b; verts[i + 2] = c;
                norms[i] = norms[i + 1] = norms[i + 2] = n;
                tris[i] = i; tris[i + 1] = i + 1; tris[i + 2] = i + 2;
            }
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool isNew = mesh == null;
            if (isNew) mesh = new Mesh { name = "SurfaceFx_Pebble" };
            mesh.Clear();
            mesh.vertices = verts; mesh.normals = norms; mesh.triangles = tris;
            mesh.RecalculateBounds();
            if (isNew) AssetDatabase.CreateAsset(mesh, path); else EditorUtility.SetDirty(mesh);
            return mesh;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
