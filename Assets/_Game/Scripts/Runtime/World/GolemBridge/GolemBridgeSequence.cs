using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace GameJam
{
    public enum GolemBridgeState { Dormant, Rising, WalkingToRock, Grabbing, Carrying, Placing, Settling, Returning, Done }

    /// <summary>
    /// JAM-082 golem bridge. Scripted and deterministic (no physics, no NavMesh): when <see cref="StartSequence"/> is called the dormant golem wakes (Awaken trigger, Startup clip),
    /// walks to <see cref="rockApproach"/>, grabs the rock (Attack clip, the rock lifts to <see cref="carryPoint"/> at the clip's impact), walks the <see cref="carryWaypoints"/>,
    /// lowers the rock onto <see cref="socket"/> (Attack clip again, the rock lands on the impact), settles, and walks to <see cref="returnSpot"/>.
    /// The rock's collider is off from the grab until it is placed; it is switched on only when the player is not inside the rock volume, so she can never be trapped.
    /// Nothing here pushes or damages the player. One-shot per scene load: respawns, checkpoint restarts and player death do not touch it; a second StartSequence does nothing.
    /// State lives on this instance, so reloading the scene (Play again) resets it. All motion runs through <see cref="Step"/>, which the editor tests drive without Play mode.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GolemBridgeSequence : MonoBehaviour
    {
        [Header("Actors")]
        [Tooltip("Moved and turned by the script (the Animator model is a child of it).")]
        [SerializeField] Transform golem;
        [SerializeField] Animator animator;
        [Tooltip("The bridge piece. Its parent is remembered and restored when it is set down.")]
        [SerializeField] Transform rock;
        [Tooltip("Rock collider: off from the grab until placed.")]
        [SerializeField] Collider rockCollider;
        [Tooltip("Child of the golem where the rock is held (the rock's pivot goes here).")]
        [SerializeField] Transform carryPoint;
        [Tooltip("Where the rock ends up. The final rock pose equals this transform's pose exactly.")]
        [SerializeField] Transform socket;
        [Tooltip("Ghost outline hidden when the rock is lowered (optional).")]
        [SerializeField] GameObject socketGhost;

        [Header("Route")]
        [Tooltip("Where the golem stands to grab the rock; it faces the rock.")]
        [SerializeField] Transform rockApproach;
        [Tooltip("Walked in order while carrying. The last one is where the golem stands to set the rock down; it faces the socket.")]
        [SerializeField] List<Transform> carryWaypoints = new List<Transform>();
        [Tooltip("Where the golem stands idle afterwards (position and yaw).")]
        [SerializeField] Transform returnSpot;

        [Header("Timing (seconds) and speed")]
        [SerializeField, Min(0.1f)] float walkSpeed = 3f;
        [SerializeField, Min(10f)] float turnSpeed = 90f;
        [Tooltip("Length of the Startup clip in AC_RockGolem_Bridge (4.3 s).")]
        [SerializeField, Min(0.1f)] float riseDuration = 4.3f;
        [Tooltip("Attack clip time of the impact (1.13 s). The rock leaves the ground then and lands on the socket on the same beat.")]
        [SerializeField, Min(0.1f)] float attackImpactTime = 1.13f;
        [SerializeField, Min(0.1f)] float liftDuration = 1.6f;
        [SerializeField, Min(0.05f)] float settleDuration = 0.6f;
        [Tooltip("Height (m) of the small hop while the rock settles.")]
        [SerializeField, Min(0f)] float settleHop = 0.15f;

        [Header("Events")]
        public UnityEvent SequenceStarted = new UnityEvent();
        [Tooltip("Raised once the rock is placed and its collider is on: the bridge can be walked.")]
        public UnityEvent BridgeCompleted = new UnityEvent();

        static readonly int WalkingHash = Animator.StringToHash("Walking");
        static readonly int AttackHash = Animator.StringToHash("Attack");
        static readonly int AwakenHash = Animator.StringToHash("Awaken");

        public GolemBridgeState State { get; private set; } = GolemBridgeState.Dormant;
        public bool IsStarted => State != GolemBridgeState.Dormant;
        public bool IsBuilt { get; private set; }
        /// <summary>Seconds since StartSequence (scaled time).</summary>
        public float Elapsed { get; private set; }

        public Transform Rock => rock;
        public Transform Socket => socket;
        public Transform Golem => golem;

        // runtime state
        float phaseTime;
        Transform rockHome;
        List<Vector3> route = new List<Vector3>();
        int routeIndex;
        float? finalYaw;
        bool walking;
        bool lifting;
        bool carried;
        float blockedTime, lastDt;
        Vector3 liftFromLocalPos; Quaternion liftFromLocalRot;
        Vector3 placeFromPos; Quaternion placeFromRot;
        PlayerController player;
        float playerFindTimer;

        void Awake()
        {
            if (rock != null) rockHome = rock.parent;
        }

        void Update()
        {
            if (State == GolemBridgeState.Dormant || State == GolemBridgeState.Done) return;
            Step(Time.deltaTime);
        }

        /// <summary>Starts the sequence. Returns false (and does nothing) when it already started or the set is not wired.</summary>
        public bool StartSequence()
        {
            if (State != GolemBridgeState.Dormant) return false;
            if (golem == null || rock == null || socket == null || carryPoint == null || rockApproach == null)
            {
                Debug.LogWarning("GolemBridgeSequence: golem, rock, socket, carryPoint and rockApproach must be assigned.", this);
                return false;
            }
            if (rockHome == null && rock != null) rockHome = rock.parent;
            State = GolemBridgeState.Rising;
            Elapsed = 0f; phaseTime = 0f; IsBuilt = false;
            SetWalking(false);
            Trigger(AwakenHash);
            SequenceStarted.Invoke();
            return true;
        }

        /// <summary>Advances the sequence by dt seconds. Called from Update; editor tests call it directly.</summary>
        public void Step(float dt)
        {
            if (State == GolemBridgeState.Dormant || State == GolemBridgeState.Done || dt <= 0f) return;
            Elapsed += dt; lastDt = dt;
            phaseTime += dt;
            if (carried && rock.parent != carryPoint) SetCarried(Vector3.zero, Quaternion.identity); // edit-mode follow
            switch (State)
            {
                case GolemBridgeState.Rising:
                    if (phaseTime >= riseDuration) BeginWalk(GolemBridgeState.WalkingToRock, new[] { rockApproach.position }, YawFrom(rockApproach.position, rock.position));
                    break;

                case GolemBridgeState.WalkingToRock:
                    if (Walk(dt)) BeginGrab();
                    break;

                case GolemBridgeState.Grabbing:
                    StepGrab();
                    break;

                case GolemBridgeState.Carrying:
                    if (Walk(dt)) BeginPlace();
                    break;

                case GolemBridgeState.Placing:
                    StepPlace();
                    break;

                case GolemBridgeState.Settling:
                    StepSettle();
                    break;

                case GolemBridgeState.Returning:
                    if (Walk(dt)) { SetWalking(false); State = GolemBridgeState.Done; }
                    break;
            }
        }

        // ---- Phases ------------------------------------------------------------------------------------

        void BeginWalk(GolemBridgeState next, IList<Vector3> points, float? endYaw)
        {
            State = next;
            phaseTime = 0f;
            route.Clear(); route.AddRange(points);
            routeIndex = 0;
            finalYaw = endYaw;
        }

        void BeginGrab()
        {
            State = GolemBridgeState.Grabbing;
            phaseTime = 0f;
            lifting = false;
            SetWalking(false);
            Trigger(AttackHash);
        }

        void StepGrab()
        {
            if (!lifting && phaseTime >= attackImpactTime)
            {
                lifting = true;
                if (rockCollider != null) rockCollider.enabled = false; // she may be standing on it: she drops, nothing crushes her
                carried = true;
                if (Application.isPlaying) rock.SetParent(carryPoint, true); // edit-mode tests cannot reparent a prefab instance: they follow the carry point instead
                liftFromLocalPos = carryPoint.InverseTransformPoint(rock.position); liftFromLocalRot = Quaternion.Inverse(carryPoint.rotation) * rock.rotation;
            }
            if (!lifting) return;
            float u = Mathf.Clamp01((phaseTime - attackImpactTime) / liftDuration);
            float s = u * u * (3f - 2f * u);
            SetCarried(Vector3.Lerp(liftFromLocalPos, Vector3.zero, s), Quaternion.Slerp(liftFromLocalRot, Quaternion.identity, s));
            if (u < 1f) return;
            SetCarried(Vector3.zero, Quaternion.identity);
            var pts = new List<Vector3>();
            foreach (Transform t in carryWaypoints) if (t != null) pts.Add(t.position);
            float? yaw = null;
            Vector3 last = pts.Count > 0 ? pts[pts.Count - 1] : golem.position;
            Vector3 toSocket = socket.position - last; toSocket.y = 0f;
            if (toSocket.sqrMagnitude > 0.01f) yaw = Mathf.Atan2(toSocket.x, toSocket.z) * Mathf.Rad2Deg;
            BeginWalk(GolemBridgeState.Carrying, pts, yaw);
        }

        void BeginPlace()
        {
            State = GolemBridgeState.Placing;
            phaseTime = 0f;
            SetWalking(false);
            if (socketGhost != null) socketGhost.SetActive(false);
            carried = false;
            if (rock.parent == carryPoint) rock.SetParent(rockHome, true);
            placeFromPos = rock.position; placeFromRot = rock.rotation;
            Trigger(AttackHash);
        }

        void StepPlace()
        {
            float u = Mathf.Clamp01(phaseTime / attackImpactTime);
            float e = u * u;                          // accelerates into the impact
            float s = u * u * (3f - 2f * u);
            rock.SetPositionAndRotation(Vector3.Lerp(placeFromPos, socket.position, e), Quaternion.Slerp(placeFromRot, socket.rotation, s));
            if (u < 1f) return;
            rock.SetPositionAndRotation(socket.position, socket.rotation);
            State = GolemBridgeState.Settling;
            phaseTime = 0f;
        }

        void StepSettle()
        {
            float u = Mathf.Clamp01(phaseTime / settleDuration);
            float hop = Mathf.Abs(Mathf.Sin(u * Mathf.PI * 2f)) * (1f - u) * settleHop;
            rock.SetPositionAndRotation(socket.position + Vector3.up * hop, socket.rotation);
            if (u < 1f) return;
            rock.SetPositionAndRotation(socket.position, socket.rotation); // exact
            if (PlayerInsideRock())                                         // wait: never close the collider on her, but at most 3 s
            {
                blockedTime += lastDt;
                if (blockedTime < 3f) return;
            }
            if (rockCollider != null) rockCollider.enabled = true;
            IsBuilt = true;
            BridgeCompleted.Invoke();
            Vector3 home = returnSpot != null ? returnSpot.position : golem.position;
            BeginWalk(GolemBridgeState.Returning, new[] { home }, returnSpot != null ? returnSpot.eulerAngles.y : (float?)null);
        }

        void SetCarried(Vector3 localPos, Quaternion localRot)
        {
            if (rock.parent == carryPoint) { rock.localPosition = localPos; rock.localRotation = localRot; }
            else rock.SetPositionAndRotation(carryPoint.TransformPoint(localPos), carryPoint.rotation * localRot);
        }

        // ---- Walking -----------------------------------------------------------------------------------

        /// <summary>Walks the route at walkSpeed, turning in place when the heading is off by more than 20 degrees. Returns true when the route and the final turn are done.</summary>
        bool Walk(float dt)
        {
            bool moving = false;
            bool done = false;
            if (routeIndex < route.Count)
            {
                Vector3 pos = golem.position;
                Vector3 target = route[routeIndex];
                Vector3 flat = target - pos; flat.y = 0f;
                if (flat.magnitude < 0.02f) { golem.position = target; routeIndex++; }
                else
                {
                    float want = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
                    float yaw = Mathf.MoveTowardsAngle(golem.eulerAngles.y, want, turnSpeed * dt);
                    golem.rotation = Quaternion.Euler(0f, yaw, 0f);
                    if (Mathf.Abs(Mathf.DeltaAngle(yaw, want)) < 20f)
                    {
                        golem.position = Vector3.MoveTowards(pos, target, walkSpeed * dt);
                        moving = true;
                    }
                }
            }
            else if (finalYaw.HasValue)
            {
                float yaw = Mathf.MoveTowardsAngle(golem.eulerAngles.y, finalYaw.Value, turnSpeed * dt);
                golem.rotation = Quaternion.Euler(0f, yaw, 0f);
                done = Mathf.Abs(Mathf.DeltaAngle(yaw, finalYaw.Value)) < 0.01f;
            }
            else done = true;
            SetWalking(moving);
            return done;
        }

        float YawFrom(Vector3 from, Vector3 point)
        {
            Vector3 d = point - from; d.y = 0f;
            return d.sqrMagnitude < 0.0001f ? golem.eulerAngles.y : Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        }

        // ---- Player safety -----------------------------------------------------------------------------

        /// <summary>
        /// True while the player's capsule really overlaps the rock's box (more than 5 cm of penetration, in world units: the capsule is scaled by the
        /// player's lossyScale). Standing on top of or beside the rock does not count. Pure maths, no physics query, so it also works in edit mode.
        /// </summary>
        bool PlayerInsideRock()
        {
            if (rockCollider == null) return false;
            if (player == null)
            {
                playerFindTimer -= Time.unscaledDeltaTime;
                if (playerFindTimer > 0f) return false;
                playerFindTimer = 0.25f;
                player = FindFirstObjectByType<PlayerController>();
                if (player == null) return false;
            }
            var cc = player.GetComponent<CharacterController>();
            return cc != null && CapsuleOverlapsRock(cc);
        }

        /// <summary>Editor tests: use this player instead of searching the scene.</summary>
        public void SetPlayer(PlayerController p) => player = p;

        /// <summary>Capsule-versus-box overlap with the capsule radius shrunk by 5 cm, using the capsule's world-space size.</summary>
        public bool CapsuleOverlapsRock(CharacterController cc)
        {
            var box = rockCollider as BoxCollider;
            Transform rt = rockCollider.transform;
            Vector3 half = box != null ? Vector3.Scale(box.size, rt.lossyScale) * 0.5f : rock.lossyScale * 0.5f;
            Vector3 centre = box != null ? rt.TransformPoint(box.center) : rock.position;
            Vector3 ls = cc.transform.lossyScale;
            float radius = cc.radius * Mathf.Max(Mathf.Abs(ls.x), Mathf.Abs(ls.z));
            float height = cc.height * Mathf.Abs(ls.y);
            float halfSeg = Mathf.Max(height * 0.5f - radius, 0f);
            Vector3 c = cc.transform.TransformPoint(cc.center);
            Quaternion inv = Quaternion.Inverse(rt.rotation);
            float limit = Mathf.Max(radius - 0.05f, 0f);
            const int samples = 9;
            for (int i = 0; i < samples; i++)
            {
                Vector3 p = c + Vector3.up * Mathf.Lerp(-halfSeg, halfSeg, i / (samples - 1f));
                Vector3 l = inv * (p - centre);
                Vector3 outside = new Vector3(Mathf.Max(Mathf.Abs(l.x) - half.x, 0f), Mathf.Max(Mathf.Abs(l.y) - half.y, 0f), Mathf.Max(Mathf.Abs(l.z) - half.z, 0f));
                if (outside.magnitude < limit || (outside == Vector3.zero)) return true;
            }
            return false;
        }

        // ---- Animator ----------------------------------------------------------------------------------

        void SetWalking(bool value)
        {
            if (walking == value) return;
            walking = value;
            if (Application.isPlaying && animator != null && animator.isActiveAndEnabled) animator.SetBool(WalkingHash, value);
        }

        void Trigger(int hash)
        {
            if (Application.isPlaying && animator != null && animator.isActiveAndEnabled) animator.SetTrigger(hash);
        }

        // ---- Editor test helper --------------------------------------------------------------------------

        /// <summary>Starts (if needed) and steps to the end at a fixed step. Returns the simulated seconds. For edit-mode tests; gameplay uses Update.</summary>
        public float SimulateToEnd(float step = 0.02f, float maxSeconds = 600f)
        {
            if (State == GolemBridgeState.Dormant) StartSequence();
            while (State != GolemBridgeState.Done && Elapsed < maxSeconds) Step(step);
            return Elapsed;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.7f, 0.2f);
            Vector3 prev = rockApproach != null ? rockApproach.position : transform.position;
            if (golem != null) { Gizmos.DrawLine(golem.position, prev); }
            if (rockApproach != null) Gizmos.DrawWireSphere(rockApproach.position, 0.6f);
            foreach (Transform t in carryWaypoints)
            {
                if (t == null) continue;
                Gizmos.DrawLine(prev, t.position); Gizmos.DrawWireSphere(t.position, 0.6f); prev = t.position;
            }
            if (returnSpot != null) { Gizmos.color = Color.cyan; Gizmos.DrawLine(prev, returnSpot.position); Gizmos.DrawWireSphere(returnSpot.position, 0.6f); }
            if (socket != null) { Gizmos.color = Color.green; Gizmos.DrawWireCube(socket.position, new Vector3(10f, 5f, 20f)); }
        }
    }
}
