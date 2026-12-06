using System.Collections.Generic;
using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// Feeds <see cref="PlayerController"/>'s read-only state contract into an Animator and forwards root motion for climb and roll.
    /// Lives on the model root (the object with the Animator, under Player/Visual).
    /// Parameters: Speed (float, m/s, damped, clamped to the blend tree extents), Grounded, Leap, Hanging, Climbing, Rolling (bool), VerticalVelocity (float),
    /// Jump, Land, LedgeGrab, ClimbUp, Roll (triggers). Leap is latched at take-off: speed at or above config.leapMinSpeed selects JumpLeap/FallLeap,
    /// otherwise the stationary JumpStart/Fall. Parameters absent from the controller are skipped (logged once).
    /// Root motion: Animator.applyRootMotion is on only while climbing or rolling with a clip; OnAnimatorMove forwards deltaPosition to the controller (one Move per frame).
    /// JAM-051: with a PlayerHealth on the player it also raises Hit / HitUpper / HitHeavy (+ HitDir) and holds Dead / DeathBackward; HitHeavy and Death root motion go through OnAnimatorMove.
    /// Missing Animator, controller or PlayerController is logged once and disables the component.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(50)] // after PlayerController.Update so this frame's state is read
    public sealed class PlayerAnimatorDriver : MonoBehaviour
    {
        [Header("Links (auto-found when empty)")]
        [SerializeField] Animator animator;
        [SerializeField] PlayerController controller;

        [Header("Parameter names (must match the Animator Controller)")]
        [SerializeField] string speedParameter = "Speed";
        [SerializeField] string groundedParameter = "Grounded";
        [Tooltip("Seconds the player must be continuously airborne before the animator is told it is not grounded (Fall / FallLeap). Hides edge flicker.")]
        [Min(0f)] [SerializeField] float fallEntryDelay = 0.1f;
        [SerializeField] string verticalVelocityParameter = "VerticalVelocity";
        [SerializeField] string leapParameter = "Leap";
        [SerializeField] string hangingParameter = "Hanging";
        [SerializeField] string climbingParameter = "Climbing";
        [SerializeField] string rollingParameter = "Rolling";
        [SerializeField] string jumpTrigger = "Jump";
        [SerializeField] string landTrigger = "Land";
        [SerializeField] string ledgeGrabTrigger = "LedgeGrab";
        [SerializeField] string climbUpTrigger = "ClimbUp";
        [SerializeField] string rollTrigger = "Roll";
        [SerializeField] string ledgeDropTrigger = "LedgeDrop";
        [Tooltip("JAM-029 edge catch: one-shot turn from a walk-off into the hang. Skipped when the controller lacks it (LedgeGrab then plays).")]
        [SerializeField] string ledgeCatchTurnTrigger = "LedgeCatchTurn";
        [SerializeField] string vaultTrigger = "Vault";
        [SerializeField] string vaultingParameter = "Vaulting";
        [SerializeField] string vaultSpeedParameter = "VaultSpeed";
        [SerializeField] string rollSpeedParameter = "RollSpeed";
        [SerializeField] string shimmyParameter = "Shimmy";
        [Header("Rope swing parameters (JAM-021; skipped when the controller or PlayerRopeSwing is absent)")]
        [SerializeField] string ropeSwingingParameter = "RopeSwinging";
        [SerializeField] string swingLeanParameter = "SwingLean";
        [SerializeField] string swingSpeedParameter = "SwingSpeed";
        [SerializeField] string ropeGrabTrigger = "RopeGrab";
        [SerializeField] string ropeReleaseTrigger = "RopeRelease";
        [SerializeField] string ropeCatchTrigger = "RopeCatch";
        [Header("Rope climb parameters (JAM-059)")]
        [SerializeField] string ropeClimbingParameter = "RopeClimbing";
        [SerializeField] string ropeClimbSpeedParameter = "RopeClimbSpeed";
        [SerializeField] string ropeTopOutTrigger = "RopeTopOut";
        [Tooltip("Imported clip whose length becomes the top out duration (0 until the modeller's clip is bound: PlayerRopeSwing uses RopeSwingConfig.topOutDuration).")]
        [SerializeField] string ropeTopOutClipName = "RopeClimbTopOut";
        [Header("Wall run parameters (JAM-027; skipped when PlayerWallRun is absent)")]
        [SerializeField] string wallRunningParameter = "WallRunning";
        [SerializeField] string wallSideParameter = "WallSide";
        [SerializeField] string wallRunStartTrigger = "WallRunStart";
        [SerializeField] string wallJumpTrigger = "WallJump";

        [Header("Knife melee parameters and layers (JAM-033; skipped when PlayerMelee or the controller layers are absent)")]
        [SerializeField] string attackTrigger = "Attack";
        [SerializeField] string comboStepParameter = "ComboStep";
        [SerializeField] string attackAirParameter = "AttackAir";
        [Tooltip("True while a swing is active (authority for leaving the slash states, like Rolling for Roll).")]
        [SerializeField] string attackingParameter = "Attacking";
        [SerializeField] string knifeEquippedParameter = "KnifeEquipped";
        [SerializeField] string upperBodyLayerName = "UpperBody";
        [SerializeField] string gripLayerName = "Grip";
        [Tooltip("Seconds for the UpperBody layer weight to reach 1 at swing start / return to 0 after the swing.")]
        [SerializeField, Min(0.01f)] float upperBodyFadeIn = 0.05f;
        [SerializeField, Min(0.01f)] float upperBodyFadeOut = 0.12f;
        [Tooltip("Seconds for the right-hand Grip layer weight to fade in or out with the knife.")]
        [SerializeField, Min(0.01f)] float gripFade = 0.1f;

        [Header("Turn in place (JAM-048; skipped when the controller lacks the parameters or Turn-tagged states)")]
        [SerializeField] string turningParameter = "Turning";
        [SerializeField] string turnClipParameter = "TurnClip";
        [Tooltip("Animator state tag on the six Turn states.")]
        [SerializeField] string turnStateTag = "Turn";
        [Tooltip("Animator state tag on Idle and Locomotion: a turn may only start from these.")]
        [SerializeField] string turnReadyTag = "TurnReady";

        [Header("Health reactions (JAM-051; skipped when PlayerHealth or the controller parameters are absent)")]
        [Tooltip("Trigger: whole-body light hit on the base layer (standing). HitDir picks the clip.")]
        [SerializeField] string hitTrigger = "Hit";
        [Tooltip("Trigger: light hit on the UpperBody mask layer (moving or airborne).")]
        [SerializeField] string hitUpperTrigger = "HitUpper";
        [SerializeField] string hitHeavyTrigger = "HitHeavy";
        [Tooltip("0 Front, 1 Back, 2 Left, 3 Right (HitDirection).")]
        [SerializeField] string hitDirParameter = "HitDir";
        [Tooltip("True from the fatal hit until the respawn (authority for leaving the Death states).")]
        [SerializeField] string deadParameter = "Dead";
        [SerializeField] string deathBackwardParameter = "DeathBackward";
        [Tooltip("Seconds the UpperBody layer stays at weight 1 after an upper-body hit (hit clip about 0.5 s plus its blend out).")]
        [SerializeField, Min(0.1f)] float upperHitHold = 0.65f;

        [Header("Combat stance strafe (JAM-051 part 2; skipped when the controller lacks the parameters or the Strafe-tagged state)")]
        [SerializeField] string stanceParameter = "Stance";
        [SerializeField] string strafeXParameter = "StrafeX";
        [SerializeField] string strafeYParameter = "StrafeY";
        [Tooltip("Animator state tag on the strafe state (its normalised time is the plant phase).")]
        [SerializeField] string strafeStateTag = "Strafe";
        [Tooltip("Largest local velocity magnitude fed to the strafe tree (m/s at character scale 1; the run ring is at 4).")]
        [SerializeField, Min(0.1f)] float maxStrafeSpeed = 4f;
        [Tooltip("Animator.SetFloat damping for StrafeX / StrafeY, seconds (0.1 to 0.15).")]
        [SerializeField, Min(0f)] float strafeDampTime = 0.12f;

        [Header("Clip names whose root motion drives the player")]
        [SerializeField] string climbClipName = "ClimbUp";
        [SerializeField] string rollClipName = "Roll";
        [SerializeField] string vaultClipName = "Vault";
        [SerializeField] string catchTurnClipName = "LedgeCatchTurn";

        [Header("Tuning")]
        [Tooltip("Largest Speed value the locomotion blend tree defines (m/s). Sprint speed = Run clip threshold.")]
        [SerializeField, Min(0.1f)] float maxBlendSpeed = 7f;
        [Tooltip("Animator.SetFloat damping for Speed, seconds.")]
        [SerializeField, Min(0f)] float speedDampTime = 0.08f;
        [Tooltip("A trigger nobody consumed is cleared after this many seconds so it cannot fire a stale transition later.")]
        [SerializeField, Min(0.05f)] float triggerLifetime = 0.35f;
        [Tooltip("A Humanoid Animator whose controller references no clips writes a collapsed default pose (hips at the origin, legs through the floor). " +
                 "While true, the Animator is switched off in that case so the model keeps its authored bind pose. Has no effect once clips are bound.")]
        [SerializeField] bool holdBindPoseWhenNoClips = true;

        int speedHash, groundedHash, verticalHash, leapHash, hangingHash, climbingHash, rollingHash;
        int ropeSwingingHash, swingLeanHash, swingSpeedHash, ropeGrabHash, ropeReleaseHash, ropeCatchHash;
        int ropeClimbingHash, ropeClimbSpeedHash, ropeTopOutHash;
        PlayerRopeSwing rope;
        int wallRunningHash, wallSideHash, wallRunStartHash, wallJumpHash;
        PlayerWallRun wallRun;
        int catchTurnHash;
        int turningHash, turnClipHash, turnStateTagHash, turnReadyTagHash;
        PlayerLedgeClimb edgeCatch;
        int hitHash, hitUpperHash, hitHeavyHash, hitDirHash, deadHash, deathBackHash;
        PlayerHealth health;
        int stanceHash, strafeXHash, strafeYHash, strafeTagHash;
        float upperHitTimer;
        int attackHash, comboStepHash, attackAirHash, attackingHash, knifeEquippedHash;
        int upperLayer = -1, gripLayer = -1;
        PlayerMelee melee;
        KnifeHolder knifeHolder;
        int jumpHash, landHash, grabHash, climbHash, rollHash, dropHash, vaultHash, vaultingHash, vaultSpeedHash, rollSpeedHash, shimmyHash;
        readonly HashSet<int> available = new HashSet<int>();
        readonly List<int> triggerIds = new List<int>(6);
        readonly List<float> triggerAges = new List<float>(6);
        bool subscribed;
        bool failed;
        bool noClipsLogged;

        void Reset()
        {
            animator = GetComponent<Animator>();
            controller = GetComponentInParent<PlayerController>();
        }

        void Awake()
        {
            speedHash = Animator.StringToHash(speedParameter);
            groundedHash = Animator.StringToHash(groundedParameter);
            verticalHash = Animator.StringToHash(verticalVelocityParameter);
            leapHash = Animator.StringToHash(leapParameter);
            hangingHash = Animator.StringToHash(hangingParameter);
            climbingHash = Animator.StringToHash(climbingParameter);
            rollingHash = Animator.StringToHash(rollingParameter);
            jumpHash = Animator.StringToHash(jumpTrigger);
            landHash = Animator.StringToHash(landTrigger);
            grabHash = Animator.StringToHash(ledgeGrabTrigger);
            climbHash = Animator.StringToHash(climbUpTrigger);
            rollHash = Animator.StringToHash(rollTrigger);
            dropHash = Animator.StringToHash(ledgeDropTrigger);
            catchTurnHash = Animator.StringToHash(ledgeCatchTurnTrigger);
            vaultHash = Animator.StringToHash(vaultTrigger);
            vaultingHash = Animator.StringToHash(vaultingParameter);
            vaultSpeedHash = Animator.StringToHash(vaultSpeedParameter);
            shimmyHash = Animator.StringToHash(shimmyParameter);
            rollSpeedHash = Animator.StringToHash(rollSpeedParameter);
            ropeSwingingHash = Animator.StringToHash(ropeSwingingParameter);
            swingLeanHash = Animator.StringToHash(swingLeanParameter);
            swingSpeedHash = Animator.StringToHash(swingSpeedParameter);
            ropeGrabHash = Animator.StringToHash(ropeGrabTrigger);
            ropeReleaseHash = Animator.StringToHash(ropeReleaseTrigger);
            ropeCatchHash = Animator.StringToHash(ropeCatchTrigger);
            ropeClimbingHash = Animator.StringToHash(ropeClimbingParameter);
            ropeClimbSpeedHash = Animator.StringToHash(ropeClimbSpeedParameter);
            ropeTopOutHash = Animator.StringToHash(ropeTopOutTrigger);
            wallRunningHash = Animator.StringToHash(wallRunningParameter);
            wallSideHash = Animator.StringToHash(wallSideParameter);
            wallRunStartHash = Animator.StringToHash(wallRunStartTrigger);
            wallJumpHash = Animator.StringToHash(wallJumpTrigger);
            attackHash = Animator.StringToHash(attackTrigger);
            comboStepHash = Animator.StringToHash(comboStepParameter);
            attackAirHash = Animator.StringToHash(attackAirParameter);
            attackingHash = Animator.StringToHash(attackingParameter);
            knifeEquippedHash = Animator.StringToHash(knifeEquippedParameter);
            turningHash = Animator.StringToHash(turningParameter);
            turnClipHash = Animator.StringToHash(turnClipParameter);
            turnStateTagHash = Animator.StringToHash(turnStateTag);
            turnReadyTagHash = Animator.StringToHash(turnReadyTag);
            stanceHash = Animator.StringToHash(stanceParameter);
            strafeXHash = Animator.StringToHash(strafeXParameter);
            strafeYHash = Animator.StringToHash(strafeYParameter);
            strafeTagHash = Animator.StringToHash(strafeStateTag);
            hitHash = Animator.StringToHash(hitTrigger);
            hitUpperHash = Animator.StringToHash(hitUpperTrigger);
            hitHeavyHash = Animator.StringToHash(hitHeavyTrigger);
            hitDirHash = Animator.StringToHash(hitDirParameter);
            deadHash = Animator.StringToHash(deadParameter);
            deathBackHash = Animator.StringToHash(deathBackwardParameter);
        }

        void OnEnable()
        {
            failed = false;
            if (animator == null) animator = GetComponent<Animator>();
            if (controller == null) controller = GetComponentInParent<PlayerController>();
            rope = controller != null ? controller.GetComponent<PlayerRopeSwing>() : null;
            wallRun = controller != null ? controller.GetComponent<PlayerWallRun>() : null;
            edgeCatch = controller != null ? controller.GetComponent<PlayerLedgeClimb>() : null;
            melee = controller != null ? controller.GetComponent<PlayerMelee>() : null;
            knifeHolder = controller != null ? controller.GetComponent<KnifeHolder>() : null;
            health = controller != null ? controller.GetComponent<PlayerHealth>() : null;

            if (animator == null) { Fail("no Animator on this object"); return; }
            if (controller == null) { Fail("no PlayerController found in parents"); return; }
            if (animator.runtimeAnimatorController == null) { Fail("Animator has no controller assigned"); return; }

            CacheParameterAvailability();
            controller.TurnClipsAvailable = Has(turningHash) && Has(turnClipHash);
            controller.StanceClipsAvailable = Has(stanceHash) && Has(strafeXHash) && Has(strafeYHash);
            upperLayer = animator.GetLayerIndex(upperBodyLayerName);
            gripLayer = animator.GetLayerIndex(gripLayerName);
            if (upperLayer >= 0) animator.SetLayerWeight(upperLayer, 0f);
            if (gripLayer >= 0) animator.SetLayerWeight(gripLayer, 0f);
            ReportClips();

            bool hasClips = animator.runtimeAnimatorController.animationClips.Length > 0;
            animator.enabled = hasClips || !holdBindPoseWhenNoClips;
            if (!animator.enabled && !noClipsLogged)
            {
                noClipsLogged = true;
                Debug.Log($"{nameof(PlayerAnimatorDriver)} on '{name}': controller '{animator.runtimeAnimatorController.name}' has no clips yet; " +
                          "Animator held off so the model stays in its bind pose.", this);
            }

            controller.Jumped += OnJumped;
            controller.AirBoosted += OnJumped;
            controller.Landed += OnLanded;
            controller.Teleported += OnTeleported;
            controller.GrabbedLedge += OnGrabbedLedge;
            controller.ClimbStarted += OnClimbStarted;
            controller.RollStarted += OnRollStarted;
            controller.LetGo += OnLetGo;
            controller.VaultStarted += OnVaultStarted;
            if (edgeCatch != null) edgeCatch.EdgeCatchStarted += OnEdgeCatchStarted;
            if (rope != null)
            {
                rope.RopeGrabbed += OnRopeGrabbed;
                rope.RopeCaught += OnRopeCaught;
                rope.RopeReleased += OnRopeReleased;
                rope.TopOutStarted += OnRopeTopOutStarted;
            }
            if (wallRun != null)
            {
                wallRun.WallRunStarted += OnWallRunStarted;
                wallRun.WallJumped += OnWallJumped;
                wallRun.WallRunEnded += OnWallRunEnded;
            }
            if (melee != null)
            {
                melee.SwingStarted += OnSwingStarted;
                melee.SwingEnded += OnSwingEnded;
            }
            if (health != null)
            {
                health.Damaged += OnDamaged;
                health.Died += OnDied;
                health.Respawned += OnRespawned;
            }
            upperHitTimer = 0f;
            subscribed = true;
            triggerIds.Clear();
            triggerAges.Clear();
        }

        void OnDisable() => Cleanup();
        void OnDestroy() => Cleanup(); // idempotent; older editors only disable direct children on Destroy

        void Cleanup()
        {
            if (subscribed && controller != null)
            {
                controller.Jumped -= OnJumped;
                controller.AirBoosted -= OnJumped;
                controller.Landed -= OnLanded;
                controller.Teleported -= OnTeleported;
                controller.GrabbedLedge -= OnGrabbedLedge;
                controller.ClimbStarted -= OnClimbStarted;
                controller.RollStarted -= OnRollStarted;
                controller.LetGo -= OnLetGo;
                controller.VaultStarted -= OnVaultStarted;
                if (edgeCatch != null) { edgeCatch.EdgeCatchStarted -= OnEdgeCatchStarted; edgeCatch.CatchClipLength = 0f; }
                if (rope != null)
                {
                    rope.RopeGrabbed -= OnRopeGrabbed;
                    rope.RopeCaught -= OnRopeCaught;
                    rope.RopeReleased -= OnRopeReleased;
                    rope.TopOutStarted -= OnRopeTopOutStarted;
                }
                if (wallRun != null)
                {
                    wallRun.WallRunStarted -= OnWallRunStarted;
                    wallRun.WallJumped -= OnWallJumped;
                    wallRun.WallRunEnded -= OnWallRunEnded;
                }
                if (melee != null)
                {
                    melee.SwingStarted -= OnSwingStarted;
                    melee.SwingEnded -= OnSwingEnded;
                }
                if (health != null)
                {
                    health.Damaged -= OnDamaged;
                    health.Died -= OnDied;
                    health.Respawned -= OnRespawned;
                }
                controller.TurnClipsAvailable = false;
                controller.StanceClipsAvailable = false;
                controller.StrafePhase = -1f;
                controller.TurnAnimReady = controller.TurnAnimPlaying = false;
                controller.VaultClipLength = 0f;
                controller.ClimbClipLength = 0f;
                controller.RollClipLength = 0f;
            }
            subscribed = false;
            if (animator != null) animator.applyRootMotion = false;
        }

        void Fail(string reason)
        {
            failed = true;
            Debug.LogWarning($"{nameof(PlayerAnimatorDriver)} on '{name}' disabled: {reason}.", this);
            enabled = false;
        }

        bool Has(int hash) => available.Contains(hash);

        void CacheParameterAvailability()
        {
            available.Clear();
            var parameters = animator.parameters;
            for (int i = 0; i < parameters.Length; i++) available.Add(parameters[i].nameHash);

            var missing = new List<string>();
            void Check(int h, string n) { if (!Has(h)) missing.Add(n); }
            Check(speedHash, speedParameter); Check(groundedHash, groundedParameter); Check(verticalHash, verticalVelocityParameter);
            Check(leapHash, leapParameter); Check(hangingHash, hangingParameter); Check(climbingHash, climbingParameter); Check(rollingHash, rollingParameter); Check(jumpHash, jumpTrigger); Check(landHash, landTrigger);
            Check(vaultHash, vaultTrigger); Check(vaultingHash, vaultingParameter); Check(vaultSpeedHash, vaultSpeedParameter); Check(shimmyHash, shimmyParameter); Check(rollSpeedHash, rollSpeedParameter); Check(grabHash, ledgeGrabTrigger); Check(climbHash, climbUpTrigger); Check(rollHash, rollTrigger); Check(dropHash, ledgeDropTrigger);
            if (edgeCatch != null) Check(catchTurnHash, ledgeCatchTurnTrigger);
            if (rope != null)
            {
                Check(ropeSwingingHash, ropeSwingingParameter); Check(swingLeanHash, swingLeanParameter); Check(swingSpeedHash, swingSpeedParameter);
                Check(ropeGrabHash, ropeGrabTrigger); Check(ropeReleaseHash, ropeReleaseTrigger); Check(ropeCatchHash, ropeCatchTrigger);
                Check(ropeClimbingHash, ropeClimbingParameter); Check(ropeClimbSpeedHash, ropeClimbSpeedParameter); Check(ropeTopOutHash, ropeTopOutTrigger);
            }
            if (wallRun != null)
            {
                Check(wallRunningHash, wallRunningParameter); Check(wallSideHash, wallSideParameter);
                Check(wallRunStartHash, wallRunStartTrigger); Check(wallJumpHash, wallJumpTrigger);
            }
            if (melee != null)
            {
                Check(attackHash, attackTrigger); Check(comboStepHash, comboStepParameter); Check(attackAirHash, attackAirParameter);
                Check(attackingHash, attackingParameter); Check(knifeEquippedHash, knifeEquippedParameter);
                if (animator.GetLayerIndex(upperBodyLayerName) < 0) missing.Add("layer " + upperBodyLayerName);
                if (animator.GetLayerIndex(gripLayerName) < 0) missing.Add("layer " + gripLayerName);
            }
            Check(stanceHash, stanceParameter); Check(strafeXHash, strafeXParameter); Check(strafeYHash, strafeYParameter);
            if (health != null)
            {
                Check(hitHash, hitTrigger); Check(hitUpperHash, hitUpperTrigger); Check(hitHeavyHash, hitHeavyTrigger);
                Check(hitDirHash, hitDirParameter); Check(deadHash, deadParameter); Check(deathBackHash, deathBackwardParameter);
            }
            if (missing.Count > 0)
                Debug.LogWarning($"{nameof(PlayerAnimatorDriver)} on '{name}': controller '{animator.runtimeAnimatorController.name}' lacks parameter(s): " +
                                 $"{string.Join(", ", missing)}. They are skipped.", this);
        }

        void ReportClips()
        {
            float climb = 0f, roll = 0f, vault = 0f, catchTurn = 0f, topOut = 0f;
            foreach (var clip in animator.runtimeAnimatorController.animationClips)
            {
                if (clip == null) continue;
                if (clip.name == climbClipName) climb = clip.length;
                else if (clip.name == rollClipName) roll = clip.length;
                else if (clip.name == vaultClipName) vault = clip.length;
                else if (clip.name == catchTurnClipName) catchTurn = clip.length;
                else if (clip.name == ropeTopOutClipName) topOut = clip.length;
                else if (melee != null) CheckKnifeClip(clip);
            }
            // 0 = no real LedgeCatchTurn clip (or no trigger): PlayerLedgeClimb then turns the body itself and the LedgeGrab clip plays.
            if (edgeCatch != null) edgeCatch.CatchClipLength = Has(catchTurnHash) ? catchTurn : 0f;
            if (rope != null) rope.TopOutClipLength = Has(ropeTopOutHash) ? topOut : 0f;
            controller.ClimbClipLength = climb;
            controller.RollClipLength = roll;
            controller.VaultClipLength = vault;
        }

        // JAM-033: KnifeConfig durations are the swing lengths PlayerMelee uses; a clip of another length would drift away from the code. Warn only.
        void CheckKnifeClip(AnimationClip clip)
        {
            if (melee.Config == null) return;
            bool air = clip.name.StartsWith("KnifeAirSlash");
            if (!air && !clip.name.StartsWith("KnifeSlash")) return;
            if (!int.TryParse(clip.name.Substring(clip.name.Length - 1), out int step)) return;
            float configured = melee.Config.Get(step, air).duration;
            if (Mathf.Abs(configured - clip.length) > 0.05f)
                Debug.LogWarning($"{nameof(PlayerAnimatorDriver)} on '{name}': clip '{clip.name}' is {clip.length:F3} s but KnifeConfig {(air ? "airSteps" : "groundSteps")}[{step - 1}].duration is {configured:F3} s. " +
                                 "Paste the modeller's frame report into the KnifeConfig asset.", this);
        }

        void FadeLayer(int layer, float target, float seconds)
        {
            if (layer < 0) return;
            float w = animator.GetLayerWeight(layer);
            if (!Mathf.Approximately(w, target)) animator.SetLayerWeight(layer, Mathf.MoveTowards(w, target, Time.deltaTime / Mathf.Max(0.01f, seconds)));
        }

        float airborneTime;
        bool wasRolling;

        void Update()
        {
            if (failed || animator == null || controller == null || !animator.enabled) return;

            if (Has(speedHash))
            {
                // JAM-043: the blend tree thresholds and clip speeds are in unscaled metres; the model is CharacterScale times bigger, so feed the speed it would have at 1.0.
                float speed = Mathf.Clamp(controller.Speed / controller.CharacterScale, 0f, maxBlendSpeed);
                if (wasRolling && !controller.IsRolling) animator.SetFloat(speedHash, speed); // roll exit: no damping, so Roll blends straight into Locomotion
                else animator.SetFloat(speedHash, speed, speedDampTime, Time.deltaTime);
            }
            // Fall and FallLeap only start after a short continuous airborne time, so an edge flicker or a one-frame loss of ground
            // never flashes the Fall pose. Jumps are unaffected: they enter JumpStart through their own trigger.
            airborneTime = controller.IsGrounded ? 0f : airborneTime + Time.deltaTime;
            bool delayedFall = airborneTime < fallEntryDelay && controller.VerticalVelocity <= 0.1f; // rising (a jump) is airborne at once
            bool animGrounded = controller.IsGrounded || delayedFall || controller.IsHanging || controller.IsClimbing || controller.IsRolling || controller.IsVaulting;
            if (Has(groundedHash)) animator.SetBool(groundedHash, animGrounded);
            if (Has(verticalHash)) animator.SetFloat(verticalHash, controller.VerticalVelocity);
            if (Has(leapHash)) animator.SetBool(leapHash, controller.IsLeapTakeoff);
            if (Has(hangingHash)) animator.SetBool(hangingHash, controller.IsHanging);
            if (Has(climbingHash)) animator.SetBool(climbingHash, controller.IsClimbing);
            if (Has(rollingHash)) animator.SetBool(rollingHash, controller.IsRolling);
            if (Has(vaultingHash)) animator.SetBool(vaultingHash, controller.IsVaulting);
            if (Has(vaultSpeedHash)) animator.SetFloat(vaultSpeedHash, controller.VaultAnimSpeed);
            if (Has(rollSpeedHash)) animator.SetFloat(rollSpeedHash, controller.RollAnimSpeed);
            if (Has(shimmyHash)) animator.SetFloat(shimmyHash, controller.ShimmyInput, 0.08f, Time.deltaTime);
            if (Has(ropeSwingingHash)) animator.SetBool(ropeSwingingHash, controller.IsRopeSwinging);
            if (rope != null)
            {
                if (Has(swingLeanHash)) animator.SetFloat(swingLeanHash, rope.IsSwinging ? rope.SwingLean : 0f);
                if (Has(swingSpeedHash)) animator.SetFloat(swingSpeedHash, rope.IsSwinging ? rope.SwingSpeed : 0f);
                // JAM-059: -1 down, 0 hanging, +1 up. The climbing flag also holds while she hangs calm on a climbable rope, so the RopeClimb tree (idle child) takes over from the swing blend.
                bool onClimbRope = rope.IsSwinging && !rope.IsToppingOut && rope.CurrentRope != null && rope.CurrentRope.Climbable && (rope.IsClimbing || rope.SwingSpeed < 0.12f);
                if (Has(ropeClimbingHash)) animator.SetBool(ropeClimbingHash, onClimbRope && (rope.IsClimbing || Mathf.Abs(rope.ClimbSpeed01) > 0.02f));
                if (Has(ropeClimbSpeedHash)) animator.SetFloat(ropeClimbSpeedHash, rope.IsSwinging ? rope.ClimbSpeed01 : 0f);
            }
            if (Has(wallRunningHash)) animator.SetBool(wallRunningHash, controller.IsWallRunning);
            if (wallRun != null && wallRun.IsRunning && Has(wallSideHash)) animator.SetFloat(wallSideHash, wallRun.Side); // holds its last value after the run (only the entry reads it)

            bool swinging = melee != null && melee.IsSwinging;
            bool gripping = knifeHolder != null && knifeHolder.IsGripping;
            if (melee != null)
            {
                if (Has(attackingHash)) animator.SetBool(attackingHash, swinging);
                if (Has(comboStepHash)) animator.SetInteger(comboStepHash, melee.ComboStep);
                if (swinging && Has(attackAirHash)) animator.SetBool(attackAirHash, melee.SwingIsAir);
            }
            if (Has(knifeEquippedHash)) animator.SetBool(knifeEquippedHash, gripping);
            // JAM-051: a staggered or dead body plays on the base layer alone (UpperBody weight 0); an upper-body hit holds the layer for upperHitHold seconds.
            bool bodyReaction = controller.IsStaggered || controller.IsDead;
            if (upperHitTimer > 0f) upperHitTimer -= Time.deltaTime;
            bool upperWanted = (swinging || upperHitTimer > 0f) && !bodyReaction;
            FadeLayer(upperLayer, upperWanted ? 1f : 0f, upperWanted ? upperBodyFadeIn : upperBodyFadeOut);
            if (bodyReaction && upperLayer >= 0) animator.SetLayerWeight(upperLayer, 0f);
            if (health != null && Has(deadHash)) animator.SetBool(deadHash, health.IsDead);
            FadeLayer(gripLayer, gripping ? 1f : 0f, gripFade);

            if (controller.TurnClipsAvailable)
            {
                if (Has(turningHash)) animator.SetBool(turningHash, controller.IsTurningInPlace);
                if (Has(turnClipHash)) animator.SetInteger(turnClipHash, controller.TurnClipIndex);
                var cur = animator.GetCurrentAnimatorStateInfo(0);
                bool trans = animator.IsInTransition(0);
                var next = trans ? animator.GetNextAnimatorStateInfo(0) : cur;
                bool curTurn = cur.tagHash == turnStateTagHash, nextTurn = trans && next.tagHash == turnStateTagHash;
                controller.TurnAnimPlaying = curTurn || nextTurn;
                controller.TurnAnimTime = nextTurn && !curTurn ? next.normalizedTime : cur.normalizedTime;
                controller.TurnAnimReady = cur.tagHash == turnReadyTagHash && (!trans || next.tagHash == turnReadyTagHash);
            }

            if (controller.StanceClipsAvailable)
            {
                animator.SetBool(stanceHash, controller.InCombatStance);
                // Local velocity in the strafe tree's unscaled metres (x = her right, y = her forward); the tree thresholds are the clips' authored speeds.
                Vector3 local = controller.transform.InverseTransformDirection(controller.HorizontalVelocity) / controller.CharacterScale;
                Vector2 v = new Vector2(local.x, local.z);
                if (v.sqrMagnitude > maxStrafeSpeed * maxStrafeSpeed) v = v.normalized * maxStrafeSpeed;
                animator.SetFloat(strafeXHash, v.x, strafeDampTime, Time.deltaTime);
                animator.SetFloat(strafeYHash, v.y, strafeDampTime, Time.deltaTime);
                var sCur = animator.GetCurrentAnimatorStateInfo(0);
                float t = sCur.normalizedTime;
                controller.StrafePhase = sCur.tagHash == strafeTagHash && !animator.IsInTransition(0) ? t - Mathf.Floor(t) : -1f;
            }

            wasRolling = controller.IsRolling;
            bool rootDriven = (controller.IsClimbing && controller.ClimbClipLength > 0.05f) ||
                              (controller.IsRolling && controller.RollClipLength > 0.05f) ||
                              (controller.IsVaulting && controller.VaultClipLength > 0.05f) ||
                              controller.IsStaggered || controller.IsDead; // JAM-051: HitHeavy / Death root motion
            animator.applyRootMotion = rootDriven || controller.IsTurningInPlace; // turns: only the yaw is used (OnAnimatorMove)

            for (int i = triggerIds.Count - 1; i >= 0; i--)
            {
                triggerAges[i] += Time.deltaTime;
                if (triggerAges[i] > triggerLifetime)
                {
                    animator.ResetTrigger(triggerIds[i]);
                    triggerIds.RemoveAt(i);
                    triggerAges.RemoveAt(i);
                }
            }
        }

        // Called by Unity after the Animator evaluates. Defining it takes root motion away from the Transform;
        // the controller applies it with one CharacterController.Move per frame, and only while climbing or rolling.
        void OnAnimatorMove()
        {
            if (failed || animator == null || controller == null) return;
            if (controller.IsTurningInPlace) { controller.ApplyTurnRotation(animator.deltaRotation); return; } // no double rotation: the script does not rotate during a turn
            if (animator.applyRootMotion) controller.ApplyRootMotion(animator.deltaPosition);
        }

        void Fire(int hash)
        {
            if (animator == null || !Has(hash)) return;
            animator.SetTrigger(hash);
            int index = triggerIds.IndexOf(hash);
            if (index >= 0) triggerAges[index] = 0f;
            else { triggerIds.Add(hash); triggerAges.Add(0f); }
        }

        void Clear(int hash)
        {
            if (animator == null || !Has(hash)) return;
            animator.ResetTrigger(hash);
            int index = triggerIds.IndexOf(hash);
            if (index >= 0) { triggerIds.RemoveAt(index); triggerAges.RemoveAt(index); }
        }

        void OnJumped()
        {
            if (animator == null) return;
            Clear(landHash);
            Clear(rollHash);
            if (Has(leapHash)) animator.SetBool(leapHash, controller.IsLeapTakeoff); // before the trigger, so the right JumpStart/JumpLeap is chosen
            Fire(jumpHash);
        }

        void OnLanded(float impactSpeed)
        {
            if (animator == null) return;
            Clear(jumpHash);
            // Light landings (a normal jump) skip the Land pose so run-jump chains flow straight into the next jump.
            if (controller.Config != null && impactSpeed < controller.Config.landImpactSpeedThreshold) return;
            Fire(landHash);
        }

        void OnGrabbedLedge(Vector3 top)
        {
            Clear(jumpHash); Clear(landHash); Clear(rollHash);
            Fire(grabHash);
        }

        void OnClimbStarted() => Fire(climbHash);

        // JAM-029: the module raises this only when the LedgeCatchTurn clip exists (otherwise GrabbedLedge, which fires LedgeGrab).
        void OnEdgeCatchStarted()
        {
            Clear(jumpHash); Clear(landHash); Clear(rollHash); Clear(grabHash);
            Fire(catchTurnHash);
        }

        void OnVaultStarted()
        {
            Clear(jumpHash); Clear(landHash);
            Fire(vaultHash);
        }

        void OnLetGo() => Fire(dropHash);

        // Rope swing (JAM-021). The release goes through ApplyAirImpulse, which raised AirBoosted (a Jump trigger) just before: cancel it so the Fall
        // states cannot start a JumpStart/JumpLeap from the stale trigger. Leap stays latched true so the air pose is FallLeap.
        void OnRopeGrabbed(RopeAnchor r)
        {
            Clear(jumpHash); Clear(landHash); Clear(rollHash); Clear(ropeReleaseHash); Clear(ropeCatchHash);
            Fire(ropeGrabHash);
        }

        void OnRopeCaught(RopeAnchor r)
        {
            Clear(jumpHash); Clear(landHash); Clear(rollHash); Clear(ropeReleaseHash); Clear(ropeGrabHash);
            Fire(ropeCatchHash);
        }

        void OnRopeTopOutStarted(RopeAnchor r)
        {
            Clear(jumpHash); Clear(landHash); Clear(rollHash); Clear(ropeReleaseHash); Clear(ropeGrabHash); Clear(ropeCatchHash);
            Fire(ropeTopOutHash);
        }

        void OnRopeReleased(RopeAnchor r, Vector3 velocity)
        {
            Clear(jumpHash); Clear(landHash); Clear(ropeGrabHash); Clear(ropeCatchHash);
            if (Has(leapHash)) animator.SetBool(leapHash, true);
            Fire(ropeReleaseHash);
        }

        // Wall run (JAM-027). A wall jump and a run end go through ApplyAirImpulse, which raised AirBoosted (a Jump trigger) just before: cancel it so the
        // WallJump/Fall states cannot start a JumpStart/JumpLeap from the stale trigger. Leap is latched true so the air pose is FallLeap.
        void OnWallRunStarted(int side)
        {
            Clear(jumpHash); Clear(landHash); Clear(rollHash); Clear(wallJumpHash);
            if (Has(wallSideHash)) animator.SetFloat(wallSideHash, side); // before the trigger, so the entry picks the matching Left/Right state
            Fire(wallRunStartHash);
        }

        void OnWallJumped(int side, Vector3 launch)
        {
            Clear(jumpHash); Clear(landHash); Clear(wallRunStartHash);
            if (Has(leapHash)) animator.SetBool(leapHash, true);
            Fire(wallJumpHash);
        }

        void OnWallRunEnded(WallRunEnd reason)
        {
            Clear(jumpHash); Clear(wallRunStartHash);
            if (reason != WallRunEnd.WallJump) Clear(wallJumpHash);
            if (Has(leapHash)) animator.SetBool(leapHash, true);
        }

        // Knife melee (JAM-033). SwingEnded always precedes the next SwingStarted of a chain in the same frame, so clearing here never eats the chain trigger.
        void OnSwingStarted(MeleeSwing swing)
        {
            if (animator == null) return;
            if (Has(comboStepHash)) animator.SetInteger(comboStepHash, swing.Step);
            if (Has(attackAirHash)) animator.SetBool(attackAirHash, swing.Air);
            if (Has(attackingHash)) animator.SetBool(attackingHash, true);
            Fire(attackHash);
        }

        void OnSwingEnded(MeleeSwing swing, bool cancelled)
        {
            if (animator == null) return;
            Clear(attackHash);
        }

        void OnRollStarted(float impact)
        {
            Clear(landHash);
            Fire(rollHash);
        }

        void OnTeleported(Vector3 delta)
        {
            if (animator == null) return;
            Clear(jumpHash); Clear(landHash); Clear(grabHash); Clear(climbHash); Clear(rollHash); Clear(dropHash); Clear(catchTurnHash);
            Clear(ropeGrabHash); Clear(ropeReleaseHash); Clear(ropeCatchHash); Clear(ropeTopOutHash);
            if (Has(ropeClimbingHash)) animator.SetBool(ropeClimbingHash, false);
            if (Has(ropeClimbSpeedHash)) animator.SetFloat(ropeClimbSpeedHash, 0f);
            Clear(wallRunStartHash); Clear(wallJumpHash); Clear(attackHash);
            if (Has(attackingHash)) animator.SetBool(attackingHash, false);
            if (Has(comboStepHash)) animator.SetInteger(comboStepHash, 0);
            if (Has(swingLeanHash)) animator.SetFloat(swingLeanHash, 0f);
            if (Has(swingSpeedHash)) animator.SetFloat(swingSpeedHash, 0f);
            if (Has(speedHash)) animator.SetFloat(speedHash, 0f);
            if (Has(turningHash)) animator.SetBool(turningHash, false);
            Clear(hitHash); Clear(hitUpperHash); Clear(hitHeavyHash);
            upperHitTimer = 0f;
        }

        // ---- Health reactions (JAM-051) ----------------------------------------------------------
        // PlayerHealth has already set up the controller side (hit stun, Staggered / Dead mode). Here the matching animator triggers are raised.
        void OnDamaged(DamageInfo d)
        {
            if (animator == null) return;
            if (Has(hitDirHash)) animator.SetInteger(hitDirHash, (int)d.Direction);
            switch (d.Reaction)
            {
                case HitReaction.LightBase:
                    Clear(hitUpperHash); Clear(hitHeavyHash);
                    Fire(hitHash);
                    break;
                case HitReaction.LightUpper:
                    Clear(hitHash); Clear(hitHeavyHash);
                    Fire(hitUpperHash);
                    upperHitTimer = upperHitHold;
                    if (upperLayer >= 0) animator.SetLayerWeight(upperLayer, 1f); // impact is at frame 2: no fade-in
                    break;
                case HitReaction.Heavy:
                    Clear(hitHash); Clear(hitUpperHash);
                    Fire(hitHeavyHash);
                    upperHitTimer = 0f;
                    if (upperLayer >= 0) animator.SetLayerWeight(upperLayer, 0f);
                    break;
            }
        }

        void OnDied(DamageInfo d)
        {
            if (animator == null) return;
            // Whatever was pending (jump, land, ledge, rope, swing, hit) must not fire after the death state is entered.
            Clear(jumpHash); Clear(landHash); Clear(grabHash); Clear(climbHash); Clear(rollHash); Clear(dropHash); Clear(catchTurnHash); Clear(vaultHash);
            Clear(ropeGrabHash); Clear(ropeReleaseHash); Clear(ropeCatchHash); Clear(ropeTopOutHash); Clear(wallRunStartHash); Clear(wallJumpHash); Clear(attackHash);
            Clear(hitHash); Clear(hitUpperHash); Clear(hitHeavyHash);
            if (Has(attackingHash)) animator.SetBool(attackingHash, false);
            if (Has(hitDirHash)) animator.SetInteger(hitDirHash, (int)d.Direction);
            if (Has(deathBackHash)) animator.SetBool(deathBackHash, health != null && health.DeathBackward);
            if (Has(deadHash)) animator.SetBool(deadHash, true);
            upperHitTimer = 0f;
            if (upperLayer >= 0) animator.SetLayerWeight(upperLayer, 0f);
        }

        void OnRespawned()
        {
            if (animator == null) return;
            Clear(hitHash); Clear(hitUpperHash); Clear(hitHeavyHash);
            if (Has(deadHash)) animator.SetBool(deadHash, false);
            if (Has(deathBackHash)) animator.SetBool(deathBackHash, false);
            upperHitTimer = 0f;
        }
    }
}
