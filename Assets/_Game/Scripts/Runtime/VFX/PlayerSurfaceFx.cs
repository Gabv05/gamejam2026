using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// Surface-aware dust and debris for the player (JAM-044). Listens to PlayerAudio footstep/landing events
    /// (which carry the resolved SurfaceType) and to the existing climb, shimmy, wall-run and roll events, then emits
    /// into a persistent <see cref="SurfaceFxPool"/>. Zero allocation per effect. Tunables live on <see cref="SurfaceFxConfig"/>.
    ///
    /// Cues: a step puffs dust behind the foot, bigger when sprinting, in the colour of the ground; a landing throws a
    /// ring of dust scaled by impact; a roll drags a short dust trail; a ledge grab or edge catch crumbles grit from the
    /// hands; shimmy trickles grit; the pull-up bursts grit; wall running scuffs at the feet.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(60)]
    public sealed class PlayerSurfaceFx : MonoBehaviour
    {
        [Header("Assets")]
        [SerializeField] SurfaceFxConfig config;
        [Tooltip("Prefab with a SurfaceFxPool at the origin. Instantiated once, unparented, so particles stay in world space.")]
        [SerializeField] SurfaceFxPool poolPrefab;

        [Header("Sources (auto-found when empty)")]
        [SerializeField] PlayerController controller;
        [SerializeField] PlayerLedgeClimb ledge;
        [SerializeField] PlayerWallRun wallRun;
        [SerializeField] PlayerAudio playerAudio;

        enum Burst : byte { Grab, PullUp, EdgeCatch, LetGo }

        struct Pending { public float time; public Burst kind; }

        const int MaxPending = 6;
        readonly Pending[] pending = new Pending[MaxPending];
        int pendingCount;

        SurfaceFxPool pool;
        bool subscribed;

        Transform lHand, rHand, lFoot, rFoot;
        float nextBoneTry;
        int boneTries;

        float lastStep = -10f;
        float shimmyTimer, wallTimer, rollTimer;
        bool shimmyLeft, wallLeft;

        public SurfaceFxConfig Config => config;
        public SurfaceFxPool Pool => pool;

        void Awake()
        {
            if (controller == null) controller = GetComponentInParent<PlayerController>();
            if (controller == null) controller = GetComponent<PlayerController>();
            if (ledge == null) ledge = GetComponentInParent<PlayerLedgeClimb>();
            if (wallRun == null) wallRun = GetComponentInParent<PlayerWallRun>();
            if (playerAudio == null) playerAudio = GetComponentInParent<PlayerAudio>();
            if (playerAudio == null) playerAudio = GetComponentInChildren<PlayerAudio>();

            if (config == null || poolPrefab == null)
            {
                Debug.LogWarning("PlayerSurfaceFx: config or poolPrefab missing, disabling.", this);
                enabled = false;
                return;
            }
            pool = Instantiate(poolPrefab, Vector3.zero, Quaternion.identity);
            pool.name = "SurfaceFxPool (" + name + ")";
        }

        void OnDestroy()
        {
            if (pool != null) Destroy(pool.gameObject);
        }

        void OnEnable()
        {
            if (pool == null || subscribed) return;
            subscribed = true;
            if (playerAudio != null)
            {
                playerAudio.Footstep += OnFootstep;
                playerAudio.Landed += OnLanded;
            }
            if (controller != null)
            {
                controller.GrabbedLedge += OnGrabbedLedge;
                controller.ClimbStarted += OnClimbStarted;
                controller.ClimbedUp += OnClimbedUp;
                controller.LetGo += OnLetGo;
                controller.RollStarted += OnRollStarted;
                controller.Teleported += OnTeleported;
            }
            if (ledge != null) ledge.EdgeCatchStarted += OnEdgeCatch;
            if (wallRun != null)
            {
                wallRun.WallRunStarted += OnWallRunStarted;
                wallRun.WallJumped += OnWallJumped;
            }
        }

        void OnDisable()
        {
            if (!subscribed) return;
            subscribed = false;
            if (playerAudio != null)
            {
                playerAudio.Footstep -= OnFootstep;
                playerAudio.Landed -= OnLanded;
            }
            if (controller != null)
            {
                controller.GrabbedLedge -= OnGrabbedLedge;
                controller.ClimbStarted -= OnClimbStarted;
                controller.ClimbedUp -= OnClimbedUp;
                controller.LetGo -= OnLetGo;
                controller.RollStarted -= OnRollStarted;
                controller.Teleported -= OnTeleported;
            }
            if (ledge != null) ledge.EdgeCatchStarted -= OnEdgeCatch;
            if (wallRun != null)
            {
                wallRun.WallRunStarted -= OnWallRunStarted;
                wallRun.WallJumped -= OnWallJumped;
            }
            pendingCount = 0;
        }

        // ---------------------------------------------------------------- per-frame

        void Update()
        {
            if (config == null || pool == null || config.intensity <= 0f) return;
            float dt = Time.deltaTime;

            // Deferred hand bursts (hands need a few frames to reach the wall).
            for (int i = pendingCount - 1; i >= 0; i--)
            {
                if (Time.time < pending[i].time) continue;
                Burst kind = pending[i].kind;
                pending[i] = pending[--pendingCount];
                RunBurst(kind);
            }

            // Shimmy trickle.
            if (ledge != null && ledge.IsShimmying)
            {
                shimmyTimer -= dt;
                if (shimmyTimer <= 0f)
                {
                    shimmyTimer = config.shimmyInterval * Random.Range(0.85f, 1.3f);
                    shimmyLeft = !shimmyLeft;
                    ShimmyTrickle(shimmyLeft);
                }
            }
            else shimmyTimer = 0.05f;

            // Wall-run scuffs.
            if (wallRun != null && wallRun.IsRunning)
            {
                wallTimer -= dt;
                if (wallTimer <= 0f)
                {
                    wallTimer = config.wallRunScuffInterval * Random.Range(0.9f, 1.2f);
                    wallLeft = !wallLeft;
                    WallScuff(wallLeft, 1f);
                }
            }
            else wallTimer = 0f;

            // Roll trail.
            if (controller != null && controller.IsRolling)
            {
                rollTimer -= dt;
                if (rollTimer <= 0f)
                {
                    rollTimer = config.rollTrailInterval;
                    RollTrail();
                }
            }
            else rollTimer = 0f;
        }

        // ---------------------------------------------------------------- ground events

        void OnFootstep(Vector3 pos, SurfaceType s, float speed01)
        {
            if (config == null || pool == null || config.intensity <= 0f) return;
            if (speed01 < config.minStepSpeed01) return;
            if (Time.time - lastStep < config.minStepInterval) return;
            lastStep = Time.time;
            float k = Mathf.InverseLerp(config.walkSpeed01, config.sprintSpeed01, speed01);
            StepPuff(pos, s, k, 1f);
        }

        void OnLanded(Vector3 pos, SurfaceType s, float impact01)
        {
            if (config == null || pool == null || config.intensity <= 0f) return;
            LandingRing(pos, s, impact01);
        }

        void OnRollStarted(float impactSpeed)
        {
            if (config == null || pool == null || config.intensity <= 0f) return;
            rollTimer = 0f;
            // The landing ring already came from PlayerAudio.Landed; the roll adds a forward scuff.
            SurfaceType s = GroundSurface(transform.position, out Vector3 gp);
            StepPuff(gp, s, 1f, 0.7f);
        }

        void OnTeleported(Vector3 delta)
        {
            if (pool != null) pool.Clear();
            pendingCount = 0;
        }

        void StepPuff(Vector3 pos, SurfaceType s, float sprintK, float scale)
        {
            SurfaceFxConfig.SurfaceProfile p = config.Get(s);
            if (p == null) return;
            float sz = config.sizeScale;
            Vector3 back = Vector3.zero;
            if (controller != null)
            {
                Vector3 hv = controller.HorizontalVelocity;
                hv.y = 0f;
                if (hv.sqrMagnitude > 0.01f) back = -hv.normalized;
            }
            float push = Mathf.Lerp(0.3f, 1.1f, sprintK) * sz;
            float alpha = p.dustColor.a * config.intensity;

            int n = Roll(Mathf.Lerp(p.dustWalk, p.dustSprint, sprintK) * config.intensity * scale);
            for (int i = 0; i < n; i++)
            {
                Vector2 o = Random.insideUnitCircle * (0.09f * sz);
                Vector3 vel = back * push * Random.Range(0.5f, 1f) + new Vector3(o.x, 0f, o.y) * 2f + Vector3.up * Random.Range(0.3f, 0.6f);
                float size = Random.Range(p.dustSize.x, p.dustSize.y) * sz * Mathf.Lerp(0.95f, 1.3f, sprintK);
                pool.Dust(pos + new Vector3(o.x, 0.16f * sz, o.y), vel, size, Tint(p.dustColor, alpha, 0.08f), Random.Range(0.7f, 1.1f), Random.value * 360f, Random.Range(-25f, 25f));
            }

            n = Roll(Mathf.Lerp(p.fleckWalk, p.fleckSprint, sprintK) * config.intensity * scale);
            for (int i = 0; i < n; i++)
            {
                Vector2 o = Random.insideUnitCircle * (0.07f * sz);
                Vector3 vel = back * push * Random.Range(0.4f, 1.2f) + new Vector3(o.x, 0f, o.y) * 3f + Vector3.up * Random.Range(0.5f, 1.3f) * sz;
                pool.Fleck(pos + new Vector3(o.x, 0.05f * sz, o.y), vel, Random.Range(0.02f, 0.035f) * sz, Tint(p.fleckColor, 1f, 0.15f), Random.Range(0.35f, 0.6f));
            }

            n = Roll(Mathf.Lerp(p.pebbleWalk, p.pebbleSprint, sprintK) * config.intensity * scale);
            for (int i = 0; i < n; i++) EmitPebble(pos + Vector3.up * (0.06f * sz), back * push + Vector3.up * Random.Range(0.6f, 1.4f) * sz, p, 0.02f);
        }

        void LandingRing(Vector3 pos, SurfaceType s, float impact01)
        {
            impact01 = Mathf.Clamp01(impact01);
            if (impact01 < config.ringMinImpact01) return;
            SurfaceFxConfig.SurfaceProfile p = config.Get(s);
            if (p == null) return;
            float sz = config.sizeScale;
            int n = Mathf.Max(3, Roll(Mathf.Lerp(config.ringCount.x, config.ringCount.y, impact01) * config.intensity));
            float alpha = Mathf.Min(1f, p.dustColor.a * config.intensity * Mathf.Lerp(1.35f, 1.8f, impact01));
            float a0 = Random.value * Mathf.PI * 2f;
            for (int i = 0; i < n; i++)
            {
                float a = a0 + (i + Random.value * 0.6f) / n * Mathf.PI * 2f;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float spd = Mathf.Lerp(config.ringSpeed.x, config.ringSpeed.y, impact01) * Random.Range(0.75f, 1.1f) * sz;
                float size = Mathf.Lerp(config.ringSize.x, config.ringSize.y, impact01) * Random.Range(0.8f, 1.15f) * sz;
                pool.Dust(pos + dir * (0.18f * sz) + Vector3.up * (0.14f * sz), dir * spd + Vector3.up * 0.35f, size, Tint(p.dustColor, alpha, 0.08f), Random.Range(0.8f, 1.2f), Random.value * 360f, Random.Range(-20f, 20f));
            }
            int f = Roll(p.fleckSprint * 2f * impact01 * config.intensity);
            for (int i = 0; i < f; i++)
            {
                Vector2 d = Random.insideUnitCircle.normalized;
                Vector3 dir = new Vector3(d.x, 0f, d.y);
                pool.Fleck(pos + dir * (0.15f * sz) + Vector3.up * (0.05f * sz), dir * Random.Range(1f, 2.4f) * sz + Vector3.up * Random.Range(1f, 2.2f) * sz, Random.Range(0.02f, 0.04f) * sz, Tint(p.fleckColor, 1f, 0.15f), Random.Range(0.4f, 0.65f));
            }
            int pb = Roll(p.pebbleSprint * 1.5f * impact01 * config.intensity);
            for (int i = 0; i < pb; i++)
            {
                Vector2 d = Random.insideUnitCircle.normalized;
                EmitPebble(pos + Vector3.up * (0.06f * sz), new Vector3(d.x, 0f, d.y) * Random.Range(0.8f, 1.8f) * sz + Vector3.up * Random.Range(1.2f, 2.4f) * sz, p, 0.025f);
            }
        }

        void RollTrail()
        {
            SurfaceType s = GroundSurface(transform.position, out Vector3 gp);
            SurfaceFxConfig.SurfaceProfile p = config.Get(s);
            if (p == null) return;
            float sz = config.sizeScale;
            Vector3 back = -controller.RollDirection;
            if (back.sqrMagnitude < 0.01f) back = -transform.forward;
            back.y = 0f;
            back.Normalize();
            float alpha = p.dustColor.a * config.intensity * 0.9f;
            int n = Roll(config.rollTrailDust * config.intensity);
            for (int i = 0; i < n; i++)
            {
                Vector2 o = Random.insideUnitCircle * (0.14f * sz);
                Vector3 vel = back * Random.Range(0.3f, 0.9f) * sz + new Vector3(o.x, 0f, o.y) * 2.5f + Vector3.up * Random.Range(0.15f, 0.35f);
                pool.Dust(gp + new Vector3(o.x, 0.07f * sz, o.y), vel, Random.Range(p.dustSize.x, p.dustSize.y) * 1.1f * sz, Tint(p.dustColor, alpha, 0.08f), Random.Range(0.7f, 1.0f), Random.value * 360f, Random.Range(-30f, 30f));
            }
            int f = Roll(p.fleckSprint * 0.5f * config.intensity);
            for (int i = 0; i < f; i++)
                pool.Fleck(gp + Vector3.up * (0.05f * sz), back * Random.Range(0.3f, 1f) * sz + Vector3.up * Random.Range(0.6f, 1.4f) * sz, Random.Range(0.02f, 0.035f) * sz, Tint(p.fleckColor, 1f, 0.15f), Random.Range(0.35f, 0.55f));
        }

        // ---------------------------------------------------------------- climbing events

        void OnGrabbedLedge(Vector3 top) { Queue(Burst.Grab, config != null ? config.handBurstDelay : 0.1f); }
        void OnClimbStarted() { Queue(Burst.PullUp, config != null ? config.handBurstDelay : 0.1f); }
        void OnEdgeCatch() { Queue(Burst.EdgeCatch, config != null ? config.edgeCatchHandDelay : 0.2f); }
        void OnLetGo() { Queue(Burst.LetGo, 0f); }

        void OnClimbedUp()
        {
            if (config == null || pool == null || config.intensity <= 0f) return;
            SurfaceType s = GroundSurface(transform.position, out Vector3 gp);
            StepPuff(gp, s, 0.5f, 1f);
        }

        void Queue(Burst kind, float delay)
        {
            if (config == null || pool == null || config.intensity <= 0f) return;
            if (pendingCount >= MaxPending) return;
            pending[pendingCount].kind = kind;
            pending[pendingCount].time = Time.time + delay;
            pendingCount++;
        }

        void RunBurst(Burst kind)
        {
            if (config == null || pool == null) return;
            float scale;
            switch (kind)
            {
                case Burst.Grab: scale = 1f; break;
                case Burst.PullUp: scale = 1.15f; break;
                case Burst.EdgeCatch: scale = 1.5f; break;
                default: scale = 0.5f; break;
            }
            Vector3 normal = HandNormal();
            ResolveBones();
            Vector3 l = HandPos(true), r = HandPos(false);
            SurfaceType s = WallSurface((l + r) * 0.5f, normal);
            Crumble(l, normal, s, scale);
            Crumble(r, normal, s, scale);
        }

        void ShimmyTrickle(bool left)
        {
            ResolveBones();
            Vector3 normal = HandNormal();
            Vector3 h = HandPos(left);
            SurfaceType s = WallSurface(h, normal);
            // Light trickle: mostly flecks, a pebble now and then, rarely a puff.
            Crumble(h, normal, s, 0.3f);
        }

        /// <summary>Grit falling from a hand. Gravity pulls the pebbles and flecks down; there is no collision.</summary>
        void Crumble(Vector3 hand, Vector3 normal, SurfaceType s, float scale)
        {
            SurfaceFxConfig.SurfaceProfile p = config.Get(s);
            if (p == null) return;
            float g = p.grit * scale * config.intensity;
            if (g <= 0.01f) return;
            float sz = config.sizeScale;
            int n = Roll(config.crumblePebbles * g);
            // Non-rock surfaces still crumble a little, as bits of their own colour via the fleck path below.
            if (p.pebbleSprint > 0f)
                for (int i = 0; i < n; i++)
                    EmitPebble(hand, normal * Random.Range(0.1f, 0.5f) * sz + Random.insideUnitSphere * (0.35f * sz) + Vector3.down * 0.15f, p, 0.022f);
            n = Roll(config.crumbleFlecks * g);
            for (int i = 0; i < n; i++)
                pool.Fleck(hand + Random.insideUnitSphere * (0.05f * sz), normal * Random.Range(0.1f, 0.6f) * sz + Random.insideUnitSphere * (0.4f * sz) + Vector3.down * 0.2f, Random.Range(0.015f, 0.03f) * sz, Tint(p.fleckColor, 1f, 0.15f), Random.Range(0.4f, 0.7f));
            n = Roll(config.crumbleDust * g);
            float alpha = p.dustColor.a * config.intensity * 0.8f;
            for (int i = 0; i < n; i++)
                pool.Dust(hand + normal * (0.06f * sz), normal * Random.Range(0.1f, 0.4f) * sz + Random.insideUnitSphere * (0.15f * sz) + Vector3.down * 0.1f, Random.Range(p.dustSize.x * 0.6f, p.dustSize.y * 0.8f) * sz, Tint(p.dustColor, alpha, 0.08f), Random.Range(0.6f, 0.9f), Random.value * 360f, Random.Range(-30f, 30f));
        }

        // ---------------------------------------------------------------- wall run

        void OnWallRunStarted(int side)
        {
            if (config == null || pool == null || config.intensity <= 0f) return;
            wallTimer = config.wallRunScuffInterval;
            WallScuff(true, 1.4f);
            WallScuff(false, 1.4f);
        }

        void OnWallJumped(int side, Vector3 velocity)
        {
            if (config == null || pool == null || config.intensity <= 0f) return;
            WallScuff(true, 1.6f);
            WallScuff(false, 1.6f);
        }

        void WallScuff(bool left, float scale)
        {
            ResolveBones();
            Vector3 foot = FootPos(left);
            Vector3 n = wallRun != null && wallRun.IsRunning ? wallRun.WallNormal : -transform.right * (left ? -1f : 1f);
            n.y = 0f;
            if (n.sqrMagnitude < 0.01f) n = -transform.forward;
            n.Normalize();
            SurfaceType s = WallSurface(foot, n);
            SurfaceFxConfig.SurfaceProfile p = config.Get(s);
            if (p == null) return;
            float sz = config.sizeScale;
            Vector3 run = wallRun != null ? wallRun.RunDirection : transform.forward;
            Vector3 back = -run;
            back.y = 0f;
            back = back.sqrMagnitude > 0.01f ? back.normalized : -transform.forward;
            float alpha = p.dustColor.a * config.intensity * 1.1f;
            int d = Roll(config.wallRunScuffDust * scale * config.intensity);
            for (int i = 0; i < d; i++)
                pool.Dust(foot - n * (0.03f * sz), back * Random.Range(0.4f, 1.2f) * sz + n * Random.Range(0.2f, 0.6f) * sz + Vector3.up * Random.Range(0.1f, 0.4f), Random.Range(p.dustSize.x * 0.7f, p.dustSize.y) * sz, Tint(p.dustColor, alpha, 0.08f), Random.Range(0.6f, 1.0f), Random.value * 360f, Random.Range(-30f, 30f));
            int f = Roll(Mathf.Max(1f, p.fleckSprint) * scale * 0.8f * config.intensity);
            for (int i = 0; i < f; i++)
                pool.Fleck(foot, back * Random.Range(0.4f, 1.4f) * sz + n * Random.Range(0.3f, 0.9f) * sz + Random.insideUnitSphere * (0.3f * sz), Random.Range(0.015f, 0.03f) * sz, Tint(p.fleckColor, 1f, 0.15f), Random.Range(0.35f, 0.6f));
            if (p.pebbleSprint > 0f && Random.value < 0.5f)
                EmitPebble(foot, back * 0.5f * sz + n * 0.4f * sz + Vector3.down * 0.2f, p, 0.02f);
        }

        // ---------------------------------------------------------------- helpers

        void EmitPebble(Vector3 pos, Vector3 vel, SurfaceFxConfig.SurfaceProfile p, float baseSize)
        {
            float sz = config.sizeScale;
            pool.Pebble(pos, vel, baseSize * Random.Range(0.7f, 1.3f) * sz, Tint(p.pebbleColor, 1f, 0.15f), Random.Range(0.6f, 0.9f),
                new Vector3(Random.value * 360f, Random.value * 360f, Random.value * 360f),
                new Vector3(Random.Range(-360f, 360f), Random.Range(-360f, 360f), Random.Range(-360f, 360f)));
        }

        /// <summary>Colour with an explicit alpha and a small random brightness shift so puffs do not look stamped.</summary>
        static Color32 Tint(Color c, float alpha, float variation)
        {
            float k = 1f + Random.Range(-variation, variation);
            return new Color(Mathf.Clamp01(c.r * k), Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k), Mathf.Clamp01(alpha));
        }

        static int Roll(float expected)
        {
            if (expected <= 0f) return 0;
            int n = (int)expected;
            if (Random.value < expected - n) n++;
            return n;
        }

        SurfaceType GroundSurface(Vector3 near, out Vector3 groundPoint)
        {
            groundPoint = near;
            if (Physics.Raycast(near + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 1.4f, config.surfaceMask, QueryTriggerInteraction.Ignore))
            {
                groundPoint = hit.point;
                return SurfaceResolver.Resolve(hit);
            }
            return SurfaceType.Default;
        }

        Vector3 HandNormal()
        {
            if (ledge != null)
            {
                ledge.GetHandFrame(out Vector3 _, out Vector3 n, out bool _);
                n.y = 0f;
                if (n.sqrMagnitude > 0.01f) return n.normalized;
            }
            return -transform.forward;
        }

        /// <summary>Surface of the wall in front of a hand or foot. Falls back to Rock when climbing unresolved geometry.</summary>
        SurfaceType WallSurface(Vector3 point, Vector3 outwardNormal)
        {
            SurfaceType s = SurfaceType.Default;
            if (Physics.Raycast(point + outwardNormal * 0.3f, -outwardNormal, out RaycastHit hit, 0.8f, config.surfaceMask, QueryTriggerInteraction.Ignore))
                s = SurfaceResolver.Resolve(hit);
            else if (ledge != null && ledge.IsBusy)
            {
                ledge.GetHandFrame(out Vector3 edge, out Vector3 n, out bool _);
                if (Physics.Raycast(edge + n * 0.3f + Vector3.down * 0.25f, -n, out hit, 0.8f, config.surfaceMask, QueryTriggerInteraction.Ignore))
                    s = SurfaceResolver.Resolve(hit);
            }
            if (s == SurfaceType.Default && config.climbDefaultIsRock) s = SurfaceType.Rock;
            return s;
        }

        void ResolveBones()
        {
            if (lHand != null && rHand != null && lFoot != null && rFoot != null) return;
            if (boneTries >= 5 || Time.unscaledTime < nextBoneTry) return;
            nextBoneTry = Time.unscaledTime + 1f;
            boneTries++;
            Animator anim = GetComponentInChildren<Animator>();
            if (anim == null && controller != null) anim = controller.GetComponentInChildren<Animator>();
            if (anim != null && anim.isHuman)
            {
                if (lHand == null) lHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
                if (rHand == null) rHand = anim.GetBoneTransform(HumanBodyBones.RightHand);
                if (lFoot == null) lFoot = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
                if (rFoot == null) rFoot = anim.GetBoneTransform(HumanBodyBones.RightFoot);
            }
            Transform root = controller != null ? controller.transform : transform;
            if (lHand == null) lHand = FindDeep(root, "CC_Base_L_Hand");
            if (rHand == null) rHand = FindDeep(root, "CC_Base_R_Hand");
            if (lFoot == null) lFoot = FindDeep(root, "CC_Base_L_Foot");
            if (rFoot == null) rFoot = FindDeep(root, "CC_Base_R_Foot");
        }

        static Transform FindDeep(Transform t, string boneName)
        {
            if (t.name == boneName) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                Transform r = FindDeep(t.GetChild(i), boneName);
                if (r != null) return r;
            }
            return null;
        }

        Vector3 HandPos(bool left)
        {
            Transform b = left ? lHand : rHand;
            if (b != null) return b.position;
            return transform.position + transform.up * (1.3f * config.sizeScale) + transform.right * ((left ? -0.25f : 0.25f) * config.sizeScale);
        }

        Vector3 FootPos(bool left)
        {
            Transform b = left ? lFoot : rFoot;
            if (b != null) return b.position;
            return transform.position + Vector3.up * (0.08f * config.sizeScale) + transform.right * ((left ? -0.12f : 0.12f) * config.sizeScale);
        }
    }
}
