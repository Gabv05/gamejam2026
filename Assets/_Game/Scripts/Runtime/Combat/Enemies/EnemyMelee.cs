using System.Collections.Generic;
using UnityEngine;

namespace GameJam
{
    /// <summary>States of <see cref="EnemyMelee"/>.</summary>
    public enum EnemyState { Dormant, Idle, Alert, Chase, Attack, Recover, Hit, Return, Dead, Forming, Curling }

    /// <summary>
    /// JAM-081: small melee enemy brain. One component, one state machine, no NavMesh (the map is 1000 m of streamed chunks, fights happen in open clearings).
    ///
    ///   Idle (at its post) -> Alert (player inside noticeRadius, in front, line of sight) -> Chase -> Attack (wind-up in the clip, ONE hit at attackImpactTime if she is still in
    ///   reach and arc) -> Recover -> Chase.  Hit (stagger, interrupts a wind-up) from any live state.  Return when the player is gone, dead, out of loseRadius, the monkey is past
    ///   leashRadius from its post or stuck: walks home, health restored on arrival.  Dead: collider off, body tips over, lies for a while, sinks, switches off.
    ///   Dormant: stands still and ignores the player until <see cref="Wake"/> (an <see cref="EnemyEncounter"/> does that) or until it is hit.
    ///
    /// Movement: CharacterController, gravity, slope limit from the config, side-probe obstacle avoidance (sphere cast ahead, then +-35/70/110 degrees, never walks off a drop deeper
    /// than maxDropAhead) and a soft push between monkeys. Animation: Gab's AC_MonkeyEnemy through its real parameters, Running (bool) and Attack (trigger); the controller has no hit or
    /// death clips, so those are procedural (lean, red flash, tip over) on the <see cref="visual"/> child. Per-run state lives here; tunables in <see cref="EnemyConfig"/>. No statics except
    /// the live-monkey list used for separation (reset on domain reload). <see cref="Tick"/> is the whole update, public so edit-mode tests can step it.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController), typeof(EnemyHealth))]
    public sealed class EnemyMelee : MonoBehaviour
    {
        [SerializeField] EnemyConfig config;
        [SerializeField] Animator animator;
        [Tooltip("The model child. The monkey FBX faces -Z, so the prefab rotates this child 180 degrees about Y so the root's +Z is forward.")]
        [SerializeField] Transform visual;
        [Tooltip("Start in Dormant (stands still, ignores the player). EnemyEncounter sets this for its monkeys.")]
        [SerializeField] bool startDormant;
        [Tooltip("Layers that block line of sight and path probes. Triggers are always ignored.")]
        [SerializeField] LayerMask obstacleMask = ~0;

        // ---- Read-only state ---------------------------------------------------------------
        public EnemyState State { get; private set; } = EnemyState.Idle;
        public EnemyHealth Health { get; private set; }
        public bool IsDead => Health != null && Health.IsDead;
        public Vector3 PostPosition => postPosition;
        public float PostYaw => postYaw;
        public float StateTime => stateTime;
        public Vector3 Velocity => velocity;
        /// <summary>Swings started / damage moments reached / hits that landed (tests and tuning).</summary>
        public int AttacksStarted { get; private set; }
        public int ImpactsReached { get; private set; }
        public int HitsLanded { get; private set; }
        /// <summary>Seconds into the attack at which the last damage moment ran (compare to config.attackImpactTime).</summary>
        public float LastImpactStateTime { get; private set; }

        public EnemyConfig Config { get => config; set => config = value; }

        /// <summary>Edit-mode tests only: when set, each step's displacement goes to this callback instead of CharacterController.Move (CharacterController does not collide inside preview scenes) and the monkey counts as grounded.</summary>
        public System.Action<Vector3> TestMover { get; set; }

        static readonly List<EnemyMelee> live = new List<EnemyMelee>();
        static readonly int RunningParam = Animator.StringToHash("Running");
        static readonly int WalkingParam = Animator.StringToHash("Walking");
        static readonly int AwakenHash = Animator.StringToHash("Awaken");
        static readonly int CurlStateHash = Animator.StringToHash("Curl");
        static readonly int DormantStateHash = Animator.StringToHash("Dormant");
        static readonly int AttackHash = Animator.StringToHash("Attack");
        static readonly int IdleStateHash = Animator.StringToHash("Idle");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly RaycastHit[] hitBuffer = new RaycastHit[12];

        CharacterController cc;
        BoxCollider[] boulderBoxes;
        bool boulderSolid;
        float boulderCheck;
        static readonly Collider[] overlapBuffer = new Collider[16];
        int runHash = RunningParam;
        bool hasAwaken;
        bool paramsResolved;
        float awakeRadius, awakeHeight;
        Vector3 awakeCenter;
        Transform targetTransform;
        IDamageable targetDamageable;
        PlayerAudio targetAudio;
        Renderer[] flashRenderers;
        Color[] flashBase;
        MaterialPropertyBlock block;
        Quaternion visualBaseRotation = Quaternion.identity;
        Vector3 visualBasePosition;

        Vector3 postPosition;
        float postYaw;
        bool postSet;
        Vector3 velocity;
        Vector3 knock;
        float verticalSpeed;
        float stateTime;
        float cooldownTimer;
        float noticeTimer;
        float loseTimer;
        float stuckTimer;
        Vector3 stuckAnchor;
        float flashTimer;
        float targetSearchTimer;
        float deadTime;
        float sinkStartY;
        bool attackApplied;
        bool dormantAfterReturn;
        bool animatorChecked;
        int probeSide = 1;
        Vector3 steerDir;
        float steerHold;
        float followTimer;
        bool initialised;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => live.Clear();

        // ---- Setup ----------------------------------------------------------------------------

        void Awake() => Init();

        void Init()
        {
            if (initialised) return;
            initialised = true;
            cc = GetComponent<CharacterController>();
            Health = GetComponent<EnemyHealth>();
            if (config == null && Health.Config != null) config = Health.Config;
            if (Health.Config == null) Health.Config = config;
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (visual == null && animator != null && animator.transform != transform) visual = animator.transform;
            if (visual != null) { visualBaseRotation = visual.localRotation; visualBasePosition = visual.localPosition; }
            if (config != null)
            {
                cc.slopeLimit = config.slopeLimit;
                cc.stepOffset = config.stepOffset;
            }
            var rs = new List<Renderer>();
            Transform modelRoot = visual != null ? visual : transform; // the model only: the health bar quads live under the root, not under the visual
            foreach (Renderer r in modelRoot.GetComponentsInChildren<Renderer>(true)) rs.Add(r);
            flashRenderers = rs.ToArray();
            boulderBoxes = GetComponents<BoxCollider>();
            awakeRadius = cc.radius; awakeHeight = cc.height; awakeCenter = cc.center;
            flashBase = new Color[flashRenderers.Length];
            for (int i = 0; i < flashRenderers.Length; i++)
            {
                Material m = flashRenderers[i].sharedMaterial;
                flashBase[i] = m != null && m.HasProperty(BaseColorId) ? m.GetColor(BaseColorId) : Color.white;
            }
            block = new MaterialPropertyBlock();
            postPosition = transform.position;
            postYaw = transform.eulerAngles.y;
            postSet = true;
            State = startDormant ? EnemyState.Dormant : EnemyState.Idle;
            ApplyBoulder();
            Health.Damaged += OnDamaged;
            Health.Died += OnDied;
            if (!live.Contains(this)) live.Add(this);
            if (config == null) Debug.LogError($"{nameof(EnemyMelee)} on '{name}' has no {nameof(EnemyConfig)} assigned; it will not move.", this);
        }

        void OnEnable()
        {
            Init();
            if (!live.Contains(this)) live.Add(this);
        }

        void OnDisable() => live.Remove(this);

        void OnDestroy()
        {
            live.Remove(this);
            if (Health != null) { Health.Damaged -= OnDamaged; Health.Died -= OnDied; }
        }

        /// <summary>Moves the monkey to a post and makes it the home it returns to.</summary>
        public void SetPost(Vector3 position, float yawDegrees)
        {
            Init();
            postPosition = position;
            postYaw = yawDegrees;
            postSet = true;
            if (!IsDead) SnapHome();
        }

        /// <summary>Stands still and ignores the player (true) or goes back to normal idling (false).</summary>
        public void SetDormant(bool dormant)
        {
            Init();
            if (IsDead) return;
            if (dormant) { if (State != EnemyState.Dormant && State != EnemyState.Curling) BeginReturn(true); }
            else if (State == EnemyState.Dormant) State = EnemyState.Idle;
            else dormantAfterReturn = false;
        }

        /// <summary>Encounter trigger: a dormant or idle monkey turns on the player now, skipping the notice test.</summary>
        public void Wake(PlayerHealth player = null)
        {
            Init();
            if (IsDead) return;
            if (config != null && config.disguised)
            {
                if (State == EnemyState.Dormant) { ResolveTargetIfNeeded(player); if (TargetAlive) BeginForming(); }
                return;
            }
            if (State == EnemyState.Dormant || State == EnemyState.Idle || State == EnemyState.Return)
            {
                dormantAfterReturn = false;
                if (player != null) SetTarget(player.transform, player); else ResolveTarget(true);
                if (TargetAlive) Enter(EnemyState.Alert);
            }
        }

        /// <summary>Encounter reset: give up the fight, walk home, heal there and stand dormant.</summary>
        public void StandDown()
        {
            Init();
            if (IsDead || State == EnemyState.Dormant || State == EnemyState.Curling) return; // a boulder or a curling golem is already standing down
            BeginReturn(true);
        }

        /// <summary>Tests and tools: picks who it fights instead of searching the scene for a PlayerHealth.</summary>
        public void SetTarget(Transform t, IDamageable d)
        {
            targetTransform = t; targetDamageable = d;
            targetAudio = t != null ? t.GetComponentInParent<PlayerAudio>() : null;
        }

        void ResolveTargetIfNeeded(PlayerHealth player)
        {
            if (player != null) SetTarget(player.transform, player); else ResolveTarget(false);
        }

        bool TargetAlive => targetTransform != null && targetDamageable != null && !targetDamageable.IsDead;

        void ResolveTarget(bool force)
        {
            if (targetTransform != null && !force) return;
            PlayerHealth ph = FindAnyObjectByType<PlayerHealth>();
            if (ph != null) SetTarget(ph.transform, ph);
        }

        // ---- Update ---------------------------------------------------------------------------

        void Update() => Tick(Time.deltaTime);

        /// <summary>One simulation step. Update calls it; edit-mode tests call it with a fixed step.</summary>
        public void Tick(float dt)
        {
            Init();
            if (config == null || dt <= 0f) return;
            stateTime += dt;
            cooldownTimer -= dt;
            if (steerHold > 0f) steerHold -= dt;
            if (followTimer > 0f) followTimer -= dt;
            if (targetTransform == null)
            {
                targetSearchTimer -= dt;
                if (targetSearchTimer <= 0f) { targetSearchTimer = 0.5f; ResolveTarget(false); }
            }
            UpdateFlash(dt);
            UpdateBoulder(dt);

            switch (State)
            {
                case EnemyState.Dormant: TickDormant(dt); break;
                case EnemyState.Forming: TickForming(dt); break;
                case EnemyState.Curling: TickCurling(dt); break;
                case EnemyState.Idle: TickIdle(dt); break;
                case EnemyState.Alert: TickAlert(dt); break;
                case EnemyState.Chase: TickChase(dt); break;
                case EnemyState.Attack: TickAttack(dt); break;
                case EnemyState.Recover: TickRecover(dt); break;
                case EnemyState.Hit: TickHit(dt); break;
                case EnemyState.Return: TickReturn(dt); break;
                case EnemyState.Dead: TickDead(dt); return;
            }
            UpdateAnimator();
        }

        void Enter(EnemyState next)
        {
            State = next;
            stateTime = 0f;
            ApplyBoulder();
            if (next == EnemyState.Chase) { loseTimer = 0f; stuckTimer = 0f; stuckAnchor = transform.position; }
        }

        // ---- States ---------------------------------------------------------------------------

        void TickStill(float dt) => Move(Vector3.zero, 0f, dt);

        void TickDormant(float dt)
        {
            TickStill(dt);
            if (!config.disguised) return;
            noticeTimer -= dt;
            if (noticeTimer > 0f) return;
            noticeTimer = 0.15f;
            if (!TargetAlive) return;
            Vector3 to = FlatTo(targetTransform.position);
            if (to.magnitude <= config.wakeRadius && Mathf.Abs(targetTransform.position.y - transform.position.y) <= 6f) BeginForming();
        }

        /// <summary>The boulder unfolds: the forming clip plays in full, still and immune, then it charges.</summary>
        void BeginForming()
        {
            Enter(EnemyState.Forming);
            if (ResolveParams() && hasAwaken)
            {
                animator.ResetTrigger(AttackHash);
                animator.SetTrigger(AwakenHash);
            }
        }

        void TickForming(float dt)
        {
            Move(Vector3.zero, 0f, dt);
            if (stateTime < config.formSeconds) return;
            if (TargetAlive) Enter(EnemyState.Chase); else BeginReturn(false);
        }

        void BeginCurl()
        {
            Enter(EnemyState.Curling);
            if (animator != null && animator.isActiveAndEnabled)
            {
                ResolveParams();
                animator.ResetTrigger(AwakenHash);
                animator.SetBool(runHash, false);
                animator.Play(CurlStateHash, 0, 1f);
            }
        }

        void TickCurling(float dt)
        {
            Move(Vector3.zero, 0f, dt);
            if (stateTime < config.curlSeconds) return;
            if (animator != null && animator.isActiveAndEnabled) animator.Play(DormantStateHash, 0, 0f);
            Enter(EnemyState.Dormant);
            noticeTimer = 0.5f;
        }

        bool IsBoulder => config != null && config.disguised && (State == EnemyState.Dormant || State == EnemyState.Forming || State == EnemyState.Curling);

        /// <summary>
        /// Boulder boxes (BoxColliders on the root, sized to the curled model) are the rock while Dormant or Curling; the CharacterController is off then. From Forming on the boxes go
        /// off and the controller takes over at once. Re-enabling waits until the player's colliders are clear of every box (checked 5 times a second), so she is never trapped inside the rock.
        /// </summary>
        void UpdateBoulder(float dt)
        {
            if (boulderBoxes == null || boulderBoxes.Length == 0 || config == null || !config.disguised || cc == null || IsDead) return;
            bool want = State == EnemyState.Dormant || State == EnemyState.Curling;
            if (!want) { if (boulderSolid || !cc.enabled) SetBoulderSolid(false); return; }
            if (boulderSolid) return;
            boulderCheck -= dt;
            if (boulderCheck > 0f) return;
            boulderCheck = 0.2f;
            if (!PlayerInsideBoulder()) SetBoulderSolid(true);
        }

        /// <summary>True while the boulder boxes are the enemy's solid body (tests read it).</summary>
        public bool BoulderSolid => boulderSolid;

        void SetBoulderSolid(bool solid)
        {
            boulderSolid = solid;
            foreach (BoxCollider b in boulderBoxes) b.enabled = solid;
            cc.enabled = !solid;
            velocity = Vector3.zero; knock = Vector3.zero; verticalSpeed = 0f;
        }

        bool PlayerInsideBoulder()
        {
            if (targetTransform == null) return false;
            PhysicsScene physics = gameObject.scene.GetPhysicsScene();
            foreach (BoxCollider b in boulderBoxes)
            {
                Vector3 center = b.transform.TransformPoint(b.center);
                Vector3 half = Vector3.Scale(b.size * 0.5f, b.transform.lossyScale) + Vector3.one * 0.05f;
                int n = physics.OverlapBox(center, half, overlapBuffer, b.transform.rotation, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    Transform t = overlapBuffer[i].transform;
                    if (!t.IsChildOf(transform) && t.IsChildOf(targetTransform)) return true;
                }
            }
            return false;
        }

        /// <summary>Boulder: shrink the controller to the rock's size and ignore all damage. Awake: full size.</summary>
        void ApplyBoulder()
        {
            if (Health == null || cc == null || config == null) return;
            bool boulder = IsBoulder;
            Health.Immune = boulder;
            if (boulderBoxes != null && boulderBoxes.Length > 0) { UpdateBoulder(0f); return; } // solid boulder boxes replace the capsule shrink
            if (config.dormantHeight <= 0f || config.dormantRadius <= 0f) return;
            float scale = WorldScale;
            if (boulder)
            {
                float r = config.dormantRadius / scale, h = Mathf.Max(config.dormantHeight / scale, 2f * r);
                cc.radius = r; cc.height = h; cc.center = new Vector3(awakeCenter.x, h * 0.5f, awakeCenter.z);
            }
            else { cc.radius = awakeRadius; cc.height = awakeHeight; cc.center = awakeCenter; }
        }

        void TickIdle(float dt)
        {
            Move(Vector3.zero, 0f, dt);
            noticeTimer -= dt;
            if (noticeTimer > 0f) return;
            noticeTimer = 0.1f;
            if (TargetAlive && CanNotice()) Enter(EnemyState.Alert);
        }

        void TickAlert(float dt)
        {
            if (!TargetAlive) { BeginReturn(false); return; }
            Move(Vector3.zero, 0f, dt);
            FaceDirection(FlatTo(targetTransform.position), config.turnSpeed, dt);
            if (stateTime >= config.alertSeconds) Enter(EnemyState.Chase);
        }

        void TickChase(float dt)
        {
            if (!TargetAlive) { BeginReturn(false); return; }
            Vector3 toTarget = FlatTo(targetTransform.position);
            float dist = toTarget.magnitude;
            Vector3 toPost = postPosition - transform.position; toPost.y = 0f;

            if (toPost.magnitude > config.leashRadius) { BeginReturn(false); return; }
            loseTimer = dist > config.loseRadius ? loseTimer + dt : 0f;
            if (loseTimer >= config.loseSeconds) { BeginReturn(false); return; }

            bool inRange = dist <= config.attackStartRange && Mathf.Abs(targetTransform.position.y - transform.position.y) <= config.attackHeightTolerance;
            // stuck = THIS monkey/golem is physically not getting anywhere (blocked), never "she is out of reach": kiting must not make it give up and heal
            if (inRange || (transform.position - stuckAnchor).sqrMagnitude > 1f) { stuckAnchor = transform.position; stuckTimer = 0f; }
            else { stuckTimer += dt; if (stuckTimer >= config.stuckSeconds) { BeginReturn(false); return; } }

            FaceDirection(toTarget, config.turnSpeed, dt);
            if (inRange)
            {
                Move(Vector3.zero, 0f, dt);
                if (cooldownTimer <= 0f && Vector3.Angle(transform.forward, toTarget) <= 50f) BeginAttack();
                return;
            }
            Vector3 dir = dist > 0.01f ? toTarget / dist : transform.forward;
            Move(Steer(dir), config.chaseSpeed, dt);
        }

        void BeginAttack()
        {
            Enter(EnemyState.Attack);
            attackApplied = false;
            cooldownTimer = config.attackCooldown;
            AttacksStarted++;
            if (animator != null && animator.isActiveAndEnabled)
            {
                ResolveParams();
                animator.SetBool(runHash, false);
                animator.ResetTrigger(AttackHash);
                animator.SetTrigger(AttackHash);
            }
        }

        void TickAttack(float dt)
        {
            Move(Vector3.zero, 0f, dt);
            if (TargetAlive && stateTime < config.attackImpactTime - config.lockFacingBeforeImpact)
                FaceDirection(FlatTo(targetTransform.position), config.attackTurnSpeed, dt);
            if (!attackApplied && stateTime >= config.attackImpactTime) DoImpact();
            if (stateTime >= config.attackDuration) Enter(EnemyState.Recover);
        }

        /// <summary>The damage moment: only lands if the player is still in reach, height and arc right now.</summary>
        void DoImpact()
        {
            attackApplied = true;
            ImpactsReached++;
            LastImpactStateTime = stateTime;
            if (!TargetAlive) return;
            Vector3 to = FlatTo(targetTransform.position);
            if (to.magnitude > config.attackReach) return;
            if (Mathf.Abs(targetTransform.position.y - transform.position.y) > config.attackHeightTolerance) return;
            if (to.sqrMagnitude > 0.0001f && Vector3.Angle(transform.forward, to) > config.attackHalfAngle) return;
            IDamageable d = targetTransform.GetComponentInParent<IDamageable>() ?? targetDamageable;
            if (d != null && d.TakeDamage(config.damage, transform.position, config.attackKnockback)) HitsLanded++;
        }

        void TickRecover(float dt)
        {
            Move(Vector3.zero, 0f, dt);
            if (stateTime < config.recoverSeconds) return;
            if (TargetAlive) Enter(EnemyState.Chase); else BeginReturn(false);
        }

        void TickHit(float dt)
        {
            Move(Vector3.zero, 0f, dt);
            if (stateTime < config.hitStaggerSeconds) return;
            if (TargetAlive) Enter(EnemyState.Chase); else BeginReturn(false);
        }

        void BeginReturn(bool toDormant)
        {
            dormantAfterReturn = toDormant;
            CancelAttackAnimation();
            Enter(EnemyState.Return);
        }

        void TickReturn(float dt)
        {
            Vector3 toPost = postPosition - transform.position; toPost.y = 0f;
            float dist = toPost.magnitude;
            if (dist <= config.postArriveDistance || stateTime >= config.returnTimeoutSeconds)
            {
                if (dist > config.postArriveDistance) SnapHome();
                Arrive();
                return;
            }
            Vector3 dir = toPost / dist;
            FaceDirection(dir, config.turnSpeed, dt);
            Move(Steer(dir), config.returnSpeed, dt);
        }

        void Arrive()
        {
            Health.RestoreFull();
            velocity = Vector3.zero;
            transform.rotation = Quaternion.Euler(0f, postYaw, 0f);
            if (config.disguised) BeginCurl();
            else Enter(dormantAfterReturn ? EnemyState.Dormant : EnemyState.Idle);
            noticeTimer = 0.5f;
        }

        void SnapHome()
        {
            bool was = cc != null && cc.enabled;
            if (was) cc.enabled = false;
            transform.SetPositionAndRotation(postPosition, Quaternion.Euler(0f, postYaw, 0f));
            if (was) cc.enabled = true;
            velocity = Vector3.zero; knock = Vector3.zero; verticalSpeed = 0f;
        }

        // ---- Damage and death -----------------------------------------------------------------

        void OnDamaged(float amount, Vector3 source, bool knockback, float healthAfter)
        {
            flashTimer = config != null ? config.flashSeconds : 0f;
            if (targetTransform == null) ResolveTarget(true);
            if (config != null && config.playImpactSound && targetAudio != null) targetAudio.PlayImpact(true);
            if (healthAfter <= 0f || config == null) return;
            switch (State)
            {
                case EnemyState.Return: return; // no flip-flop at the leash edge: it keeps walking home
                case EnemyState.Dead: return;
            }
            if (State == EnemyState.Attack && stateTime >= config.attackArmorAfter) return; // heavy enemy finishes the blow
            CancelAttackAnimation();
            Vector3 away = transform.position - source; away.y = 0f;
            knock = (away.sqrMagnitude > 0.0001f ? away.normalized : -transform.forward) * config.hitKnockSpeed * (knockback ? 1.6f : 1f);
            Enter(EnemyState.Hit);
        }

        void OnDied()
        {
            CancelAttackAnimation();
            if (cc != null) cc.enabled = false;
            foreach (Collider c in GetComponentsInChildren<Collider>(true)) c.enabled = false;
            if (animator != null) animator.enabled = false;
            velocity = Vector3.zero; knock = Vector3.zero;
            deadTime = 0f;
            sinkStartY = transform.position.y;
            ClearFlash();
            Enter(EnemyState.Dead);
        }

        void TickDead(float dt)
        {
            deadTime += dt;
            float t = Mathf.Clamp01(deadTime / config.deathFallSeconds);
            float eased = t * t * (3f - 2f * t);
            if (visual != null)
            {
                visual.localRotation = Quaternion.Euler(config.deathTipDegrees * eased, 0f, 0f) * visualBaseRotation;
                visual.localPosition = visualBasePosition + Vector3.up * (config.deathLift * eased);
            }
            float sinkT = (deadTime - config.deathFallSeconds - config.deathLingerSeconds) / config.deathSinkSeconds;
            if (sinkT > 0f)
            {
                Vector3 p = transform.position; p.y = sinkStartY - config.deathSinkDepth * Mathf.Clamp01(sinkT);
                transform.position = p;
                if (sinkT >= 1f && config.disableAfterSink) gameObject.SetActive(false);
            }
        }

        void CancelAttackAnimation()
        {
            if (animator == null || !animator.isActiveAndEnabled) return;
            animator.ResetTrigger(AttackHash);
            if (State == EnemyState.Attack) animator.CrossFadeInFixedTime(IdleStateHash, 0.08f);
        }

        // ---- Perception -----------------------------------------------------------------------

        bool CanNotice()
        {
            Vector3 to = FlatTo(targetTransform.position);
            float dist = to.magnitude;
            if (dist > config.noticeRadius || Mathf.Abs(targetTransform.position.y - transform.position.y) > 8f) return false;
            if (dist > config.hearRadius && Vector3.Angle(transform.forward, to) > config.noticeHalfAngle) return false;
            return HasLineOfSight();
        }

        bool HasLineOfSight()
        {
            Vector3 from = transform.position + Vector3.up * config.eyeHeight;
            Vector3 dest = targetTransform.position + Vector3.up * config.eyeHeight;
            Vector3 d = dest - from;
            float len = d.magnitude;
            if (len < 0.01f) return true;
            int n = gameObject.scene.GetPhysicsScene().Raycast(from, d / len, hitBuffer, len, obstacleMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (!IgnoredForProbe(hitBuffer[i].collider)) return false;
            return true;
        }

        bool IgnoredForProbe(Collider c)
        {
            if (c == null) return true;
            Transform t = c.transform;
            if (t.IsChildOf(transform)) return true;
            if (targetTransform != null && t.IsChildOf(targetTransform)) return true;
            return c.GetComponentInParent<EnemyMelee>() != null;
        }

        Vector3 FlatTo(Vector3 worldPoint)
        {
            Vector3 v = worldPoint - transform.position; v.y = 0f; return v;
        }

        // ---- Movement -------------------------------------------------------------------------

        float WorldScale => Mathf.Max(0.01f, transform.lossyScale.x);

        /// <summary>
        /// Walking direction for <paramref name="dir"/>: unchanged when clear, else slides along the blocking wall (or the edge of a drop), toward the side that is nearer to
        /// dir, keeping the same side while the wall is the same, and holds the detour for half a second so it does not jitter. Zero when boxed in.
        /// </summary>
        Vector3 Steer(Vector3 dir)
        {
            if (!Probe(dir, out Vector3 n)) { steerHold = 0f; return dir; }
            if (steerHold > 0f && !Blocked(steerDir)) return steerDir;
            n.y = 0f;
            n = n.sqrMagnitude > 0.001f ? n.normalized : -dir;
            Vector3 tangent = Vector3.Cross(Vector3.up, n);
            float along = Vector3.Dot(tangent, dir);
            if (followTimer <= 0f && Mathf.Abs(along) > 0.05f) probeSide = along > 0f ? 1 : -1; // pick the side once per wall, then keep it
            followTimer = 1.5f;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                Vector3 slide = (tangent * probeSide + n * 0.25f).normalized;
                if (!Blocked(slide)) { steerDir = slide; steerHold = 0.5f; return slide; }
                probeSide = -probeSide;
            }
            if (!Blocked(n)) { steerDir = n; steerHold = 0.3f; return n; }
            return Vector3.zero;
        }

        bool Blocked(Vector3 dir) => Probe(dir, out _);

        /// <summary>True when something solid (or a drop) is in the way along <paramref name="dir"/>; <paramref name="normal"/> is the nearest blocker's surface normal.</summary>
        bool Probe(Vector3 dir, out Vector3 normal)
        {
            normal = Vector3.zero;
            float scale = WorldScale;
            float r = cc.radius * scale;
            Vector3 origin = transform.position + Vector3.up * (r + (config.stepOffset + 0.1f) * scale);
            PhysicsScene physics = gameObject.scene.GetPhysicsScene();
            int n = physics.SphereCast(origin, r * 0.9f, dir, hitBuffer, config.probeDistance, obstacleMask, QueryTriggerInteraction.Ignore);
            float walkableY = Mathf.Cos(config.slopeLimit * Mathf.Deg2Rad);
            float best = float.MaxValue;
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = hitBuffer[i];
                if (h.distance <= 0.001f || IgnoredForProbe(h.collider) || h.normal.y >= walkableY) continue;
                if (h.distance < best) { best = h.distance; normal = h.normal; found = true; }
            }
            if (found) return true;
            Vector3 ahead = transform.position + dir * Mathf.Min(config.probeDistance, 1.3f) + Vector3.up * 0.6f;
            if (physics.Raycast(ahead, Vector3.down, out _, 0.6f + config.maxDropAhead, obstacleMask, QueryTriggerInteraction.Ignore)) return false;
            normal = -dir;
            return true;
        }

        Vector3 Separation()
        {
            Vector3 push = Vector3.zero;
            float radius = config.separationRadius;
            if (radius <= 0f) return push;
            for (int i = live.Count - 1; i >= 0; i--)
            {
                EnemyMelee o = live[i];
                if (o == null) { live.RemoveAt(i); continue; }
                if (o == this || o.State == EnemyState.Dead) continue;
                Vector3 d = transform.position - o.transform.position; d.y = 0f;
                float dist = d.magnitude;
                if (dist >= radius) continue;
                push += (dist > 0.01f ? d / dist : Vector3.right) * (1f - dist / radius);
            }
            return push * config.separationStrength;
        }

        void Move(Vector3 direction, float speed, float dt)
        {
            if (cc == null || !cc.enabled) return;
            Vector3 want = direction * speed;
            if (State != EnemyState.Dormant && State != EnemyState.Attack) want += Separation();
            velocity = Vector3.MoveTowards(velocity, want, config.acceleration * dt);
            knock = Vector3.MoveTowards(knock, Vector3.zero, config.hitKnockSpeed / Mathf.Max(0.05f, config.hitStaggerSeconds) * dt);
            verticalSpeed = (TestMover != null || cc.isGrounded) ? -2f : Mathf.Max(-40f, verticalSpeed - config.gravity * dt);
            Vector3 step = (velocity + knock + Vector3.up * verticalSpeed) * dt;
            if (TestMover != null) TestMover(step); else cc.Move(step);
            // fell out of the world: back to the post (no soft-lock)
            if (transform.position.y < postPosition.y - 60f) { SnapHome(); Enter(EnemyState.Idle); }
        }

        void FaceDirection(Vector3 dir, float degreesPerSecond, float dt)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) return;
            float target = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            float yaw = Mathf.MoveTowardsAngle(transform.eulerAngles.y, target, degreesPerSecond * dt);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        // ---- Presentation ---------------------------------------------------------------------

        /// <summary>Reads the animator's parameters once it has some (the array can be empty right after Instantiate). Returns false until then.</summary>
        bool ResolveParams()
        {
            if (paramsResolved) return true;
            if (animator == null || !animator.isActiveAndEnabled || animator.parameterCount == 0) return false;
            foreach (AnimatorControllerParameter ap in animator.parameters)
            {
                if (ap.nameHash == WalkingParam) runHash = WalkingParam;
                if (ap.nameHash == AwakenHash) hasAwaken = true;
            }
            paramsResolved = true;
            return true;
        }

        void UpdateAnimator()
        {
            if (animator == null || !animator.isActiveAndEnabled || !ResolveParams()) return;
            if (!animatorChecked) { animatorChecked = true; WarnMissingParameters(); }
            bool moving = !IsBoulder && (State == EnemyState.Chase || State == EnemyState.Return) && new Vector2(velocity.x, velocity.z).sqrMagnitude > 0.4f * 0.4f;
            animator.SetBool(runHash, moving);
            if (visual != null && State != EnemyState.Dead)
            {
                float lean = State == EnemyState.Hit ? Mathf.Sin(Mathf.PI * Mathf.Clamp01(stateTime / Mathf.Max(0.05f, config.hitStaggerSeconds))) * config.hitLeanDegrees : 0f;
                visual.localRotation = Quaternion.Euler(-lean, 0f, 0f) * visualBaseRotation;
            }
        }

        void WarnMissingParameters()
        {
            bool running = false, attack = false;
            foreach (AnimatorControllerParameter p in animator.parameters)
            {
                if (p.nameHash == runHash && p.type == AnimatorControllerParameterType.Bool) running = true;
                if (p.nameHash == AttackHash && p.type == AnimatorControllerParameterType.Trigger) attack = true;
            }
            if (!running || !attack) Debug.LogWarning($"{nameof(EnemyMelee)} on '{name}': animator needs a Bool 'Running' and a Trigger 'Attack'.", this);
        }

        void UpdateFlash(float dt)
        {
            if (flashTimer <= 0f) return;
            flashTimer -= dt;
            if (flashTimer <= 0f) { ClearFlash(); return; }
            float k = Mathf.Clamp01(flashTimer / Mathf.Max(0.01f, config.flashSeconds));
            for (int i = 0; i < flashRenderers.Length; i++)
            {
                Renderer r = flashRenderers[i];
                if (r == null || !(r is SkinnedMeshRenderer || r is MeshRenderer)) continue;
                r.GetPropertyBlock(block);
                block.SetColor(BaseColorId, Color.Lerp(flashBase[i], config.flashColor, k));
                r.SetPropertyBlock(block);
            }
        }

        void ClearFlash()
        {
            if (flashRenderers == null) return;
            foreach (Renderer r in flashRenderers) if (r != null) r.SetPropertyBlock(null);
        }

        void OnDrawGizmosSelected()
        {
            if (config == null) return;
            Vector3 home = Application.isPlaying && postSet ? postPosition : transform.position;
            Gizmos.color = new Color(1f, 0.9f, 0.2f); Gizmos.DrawWireSphere(transform.position, config.noticeRadius);
            Gizmos.color = new Color(1f, 0.4f, 0.1f); Gizmos.DrawWireSphere(transform.position, config.attackStartRange);
            Gizmos.color = new Color(0.4f, 0.8f, 1f); Gizmos.DrawWireSphere(home, config.leashRadius);
        }
    }
}
