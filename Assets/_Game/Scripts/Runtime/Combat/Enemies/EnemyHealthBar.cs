using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// JAM-085: world-space health bar above an enemy. Two quads (dark back, red fill) under a billboard root, one shared transparent Unlit material (set on this component) tinted
    /// per renderer with a MaterialPropertyBlock. No per-frame allocation: the quad mesh is built once, the property block and camera are reused.
    ///
    /// Shown while the enemy is awake and fighting (Alert, Forming, Chase, Attack, Recover, Hit) and while it walks home hurt; hidden while it is a boulder, idle at full health, curling.
    /// On death the empty bar stays <c>barDeathHoldSeconds</c> then fades over the same time. Grows with camera distance (1x to 2.2x) so it reads from 5 to 25 m.
    /// Sizes and offsets come from <see cref="EnemyConfig"/>. <see cref="Tick"/> is public so edit-mode tests can step it.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(EnemyHealth), typeof(EnemyMelee))]
    public sealed class EnemyHealthBar : MonoBehaviour
    {
        [Tooltip("Transparent URP Unlit material (Prefabs/Enemies/Mat_EnemyHealthBar.mat).")]
        [SerializeField] Material material;
        [SerializeField] Color fillColor = new Color(0.85f, 0.16f, 0.1f, 1f);
        [SerializeField] Color backColor = new Color(0.04f, 0.04f, 0.04f, 0.75f);

        /// <summary>Alpha the bar is drawn with now (0 = hidden).</summary>
        public float Alpha { get; private set; }
        /// <summary>Fill fraction drawn now (0..1, eases toward the real health).</summary>
        public float Fill { get; private set; } = 1f;
        public bool Visible => Alpha > 0.01f;

        static Mesh quad;
        EnemyHealth health;
        EnemyMelee melee;
        Transform root;
        Transform fillT;
        Renderer backR, fillR;
        MaterialPropertyBlock block;
        Camera cam;
        float camTimer;
        float deadTime;
        bool built;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => quad = null;

        void Awake() => Build();

        /// <summary>Creates the quads once. Safe to call repeatedly.</summary>
        public void Build()
        {
            if (built) return;
            built = true;
            health = GetComponent<EnemyHealth>();
            melee = GetComponent<EnemyMelee>();
            block = new MaterialPropertyBlock();
            if (quad == null) quad = MakeQuad();
            root = new GameObject("HealthBar").transform;
            root.SetParent(transform, false);
            backR = MakeQuadRenderer("Back", root, 0.002f, out _);
            fillR = MakeQuadRenderer("Fill", root, 0f, out fillT);
            SetAlpha(0f);
        }

        Renderer MakeQuadRenderer(string name, Transform parent, float zOffset, out Transform t)
        {
            var go = new GameObject(name);
            t = go.transform;
            t.SetParent(parent, false);
            t.localPosition = new Vector3(0f, 0f, zOffset); // +z is away from the viewer: the back sits behind the fill
            go.AddComponent<MeshFilter>().sharedMesh = quad;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }

        static Mesh MakeQuad()
        {
            var m = new Mesh { name = "EnemyBarQuad" };
            m.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f) };
            m.uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one };
            m.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            m.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            m.UploadMeshData(false);
            return m;
        }

        void LateUpdate() => Tick(Time.deltaTime, Camera.main != null ? Camera.main.transform : null);

        /// <summary>One step: decides visibility from the enemy's state, eases alpha and fill, billboards to <paramref name="viewer"/> (may be null).</summary>
        public void Tick(float dt, Transform viewer)
        {
            Build();
            EnemyConfig cfg = melee.Config;
            if (cfg == null) return;
            float target;
            if (health.IsDead)
            {
                deadTime += dt;
                float hold = cfg.barDeathHoldSeconds;
                target = deadTime <= hold ? 1f : hold <= 0f ? 0f : Mathf.Clamp01(1f - (deadTime - hold) / hold);
                Alpha = target;
            }
            else
            {
                deadTime = 0f;
                target = ShouldShow() ? 1f : 0f;
                Alpha = Mathf.MoveTowards(Alpha, target, dt / 0.2f);
            }
            float ratio = health.Max > 0f ? Mathf.Clamp01(health.Current / health.Max) : 0f;
            Fill = Mathf.MoveTowards(Fill, ratio, dt * 1.5f);
            if (health.IsDead) Fill = 0f;
            bool show = Alpha > 0.01f;
            if (backR.enabled != show) { backR.enabled = show; fillR.enabled = show; }
            if (!show) return;

            float scale = Mathf.Max(0.01f, transform.lossyScale.x);
            float k = 1f;
            if (viewer != null)
            {
                k = Mathf.Clamp(Vector3.Distance(viewer.position, transform.position) / cfg.barScaleDistance, 1f, 2.2f);
                root.rotation = viewer.rotation;
            }
            root.position = transform.position + Vector3.up * (cfg.barOffsetY + (k - 1f) * 0.25f);
            root.localScale = Vector3.one * (k / scale);
            float w = cfg.barWidth, h = cfg.barHeight;
            backR.transform.localScale = new Vector3(w, h, 1f);
            float fw = Mathf.Max(0.0001f, w * Fill);
            fillT.localScale = new Vector3(fw, h * 0.78f, 1f);
            fillT.localPosition = new Vector3(-0.5f * (w - fw), 0f, 0f);
            SetAlpha(Alpha);
        }

        bool ShouldShow()
        {
            switch (melee.State)
            {
                case EnemyState.Alert: case EnemyState.Forming: case EnemyState.Chase: case EnemyState.Attack: case EnemyState.Recover: case EnemyState.Hit:
                    return true;
                case EnemyState.Return:
                    return health.Current < health.Max;
                default:
                    return false;
            }
        }

        void SetAlpha(float a)
        {
            Tint(backR, backColor, a);
            Tint(fillR, fillColor, a);
        }

        void Tint(Renderer r, Color c, float a)
        {
            c.a *= a;
            r.GetPropertyBlock(block);
            block.SetColor("_BaseColor", c);
            r.SetPropertyBlock(block);
        }
    }
}
