using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// JAM-081 melee enemy tunables, shared by every monkey prefab (same pattern as PlayerMovementConfig / KnifeConfig).
    /// Definitions only: per-run state (health, state machine, post) lives on EnemyHealth / EnemyMelee.
    /// Speeds are world metres per second (the player walks at 5.2, sprints at 9.1), distances are world metres measured between root pivots (feet).
    /// </summary>
    [CreateAssetMenu(menuName = "GameJam/Enemy Config", fileName = "EnemyConfig")]
    public sealed class EnemyConfig : ScriptableObject
    {
        [Header("Disguise (rock golem: sits as a boulder, forms when she comes near)")]
        [Tooltip("True: the enemy starts as a frozen boulder (Dormant), cannot be damaged or noticed, wakes by itself when she is within wakeRadius, plays the forming clip (Forming, invulnerable), fights, and curls back up (Curling) after it walks home.")]
        public bool disguised = false;
        [Min(1f)] public float wakeRadius = 8f;
        [Tooltip("Seconds of the forming clip (Startup clip: 4.3 s). It is invulnerable and still for this long.")]
        [Min(0.1f)] public float formSeconds = 4.3f;
        [Tooltip("Seconds of the curl-up (the forming clip played backwards at speed 2).")]
        [Min(0.1f)] public float curlSeconds = 2.15f;
        [Tooltip("World metres. While a boulder (Dormant, Forming, Curling) the CharacterController shrinks to this radius and height so the rock is the right size. 0 keeps the awake size.")]
        [Min(0f)] public float dormantRadius = 0f;
        [Min(0f)] public float dormantHeight = 0f;

        [Header("Health")]
        [Min(1f)] public float maxHealth = 100f;
        [Tooltip("Seconds after an accepted hit during which further hits are ignored (guards against one swing hitting on several frames).")]
        [Min(0f)] public float hitInvulnerableSeconds = 0.12f;

        [Header("Senses")]
        [Tooltip("Idle monkey notices the player inside this distance when she is in front of it (see noticeHalfAngle) and in line of sight.")]
        [Min(1f)] public float noticeRadius = 14f;
        [Tooltip("Half of the field of view, degrees. 180 = sees all round.")]
        [Range(10f, 180f)] public float noticeHalfAngle = 100f;
        [Tooltip("Inside this distance the monkey notices her even from behind (hearing), still needs line of sight.")]
        [Min(0f)] public float hearRadius = 5f;
        [Tooltip("Metres above the feet used for the line-of-sight ray, on the monkey and on the player.")]
        [Min(0.1f)] public float eyeHeight = 1.3f;
        [Tooltip("Seconds the monkey stands facing her before it charges.")]
        [Min(0f)] public float alertSeconds = 0.6f;

        [Header("Movement")]
        [Tooltip("Chase speed. Keep below the player's walk speed (5.2) so she can always back away; sprinting (9.1) always escapes.")]
        [Min(0.1f)] public float chaseSpeed = 4.2f;
        [Tooltip("Speed when walking back to the post.")]
        [Min(0.1f)] public float returnSpeed = 3.6f;
        [Min(1f)] public float acceleration = 14f;
        [Tooltip("Degrees per second while moving or alert.")]
        [Min(10f)] public float turnSpeed = 420f;
        [Tooltip("Degrees per second while winding up an attack (until lockFacingBeforeImpact).")]
        [Min(0f)] public float attackTurnSpeed = 150f;
        [Min(1f)] public float gravity = 25f;
        [Range(0f, 80f)] public float slopeLimit = 50f;
        [Min(0f)] public float stepOffset = 0.35f;
        [Tooltip("Obstacle side-probe: the monkey looks this far ahead for walls and drops, metres.")]
        [Min(0.5f)] public float probeDistance = 2.2f;
        [Tooltip("Drops deeper than this ahead of the monkey count as blocked (it will not walk off a cliff).")]
        [Min(0.5f)] public float maxDropAhead = 2.5f;
        [Tooltip("Monkeys closer than this push each other apart.")]
        [Min(0f)] public float separationRadius = 1.6f;
        [Min(0f)] public float separationStrength = 3f;
        [Tooltip("Chasing and not closer by at least 0.3 m for this many seconds gives up and walks home (stuck behind something).")]
        [Min(1f)] public float stuckSeconds = 4f;

        [Header("Leash")]
        [Tooltip("Monkey this far from its post gives up, walks home and is healed.")]
        [Min(2f)] public float leashRadius = 30f;
        [Tooltip("Player farther than this from the monkey for loseSeconds makes it give up (she sprinted away or teleported).")]
        [Min(2f)] public float loseRadius = 24f;
        [Min(0.5f)] public float loseSeconds = 3f;
        [Tooltip("Walking home taking longer than this snaps the monkey to its post (cannot get stuck forever).")]
        [Min(2f)] public float returnTimeoutSeconds = 25f;
        [Tooltip("Return counts as arrived inside this distance of the post.")]
        [Min(0.1f)] public float postArriveDistance = 0.6f;

        [Header("Attack")]
        [Min(0f)] public float damage = 15f;
        [Tooltip("The monkey starts a swing when the player is closer than this.")]
        [Min(0.5f)] public float attackStartRange = 2.5f;
        [Tooltip("At the impact moment the hit only lands if she is still within this distance and the arc below. Larger than attackStartRange so a step back dodges it only when she really leaves.")]
        [Min(0.5f)] public float attackReach = 3.0f;
        [Range(10f, 180f)] public float attackHalfAngle = 75f;
        [Tooltip("Max height difference between feet for the hit to land (she can jump over a swing).")]
        [Min(0.5f)] public float attackHeightTolerance = 1.6f;
        [Tooltip("Seconds from the Attack trigger to the damage frame. MEASURED: hands reach the ground (z -0.64 m, y 0.16 m) at 0.63 s of the 1.0 s Attack clip (monkey FBX, 30 fps); wind-up raises both arms 0.13 to 0.53 s.")]
        [Min(0.05f)] public float attackImpactTime = 0.62f;
        [Tooltip("Seconds until the attack state ends. Gab's controller leaves Attack at normalized 0.95 of the 1.0 s clip.")]
        [Min(0.1f)] public float attackDuration = 0.95f;
        [Tooltip("Facing stops following the player this long before the impact, so a sidestep during the wind-up dodges it.")]
        [Min(0f)] public float lockFacingBeforeImpact = 0.2f;
        [Tooltip("Seconds standing after a swing before it moves or swings again.")]
        [Min(0f)] public float recoverSeconds = 0.6f;
        [Tooltip("Minimum seconds between the starts of two swings.")]
        [Min(0f)] public float attackCooldown = 1.4f;
        [Tooltip("Hits taken after this many seconds into a swing do not stagger it (heavy enemies finish the blow). 999 = every hit interrupts.")]
        [Min(0f)] public float attackArmorAfter = 999f;
        [Tooltip("Ask the player's health for the heavy reaction (knockback) on every hit.")]
        public bool attackKnockback = false;

        [Header("Hit reaction and death")]
        [Tooltip("A hit interrupts a wind-up and staggers the monkey this long.")]
        [Min(0f)] public float hitStaggerSeconds = 0.35f;
        [Tooltip("Shove away from the attacker, metres per second, decaying over the stagger.")]
        [Min(0f)] public float hitKnockSpeed = 3.5f;
        [Min(0f)] public float flashSeconds = 0.12f;
        [Tooltip("Degrees the model tilts back during a stagger.")]
        public float hitLeanDegrees = 18f;
        [Tooltip("Degrees the model tips about its right axis when it dies (-90 = onto its back).")]
        public float deathTipDegrees = -90f;
        public Color flashColor = new Color(1f, 0.25f, 0.2f, 1f);
        [Tooltip("Seconds the body takes to fall over.")]
        [Min(0.1f)] public float deathFallSeconds = 0.6f;
        [Tooltip("Metres the model is lifted while it lies on its back so it rests on the ground instead of in it (measured from the bones at -90 degrees).")]
        public float deathLift = 0.3f;
        [Tooltip("Seconds the body lies there before it sinks.")]
        [Min(0f)] public float deathLingerSeconds = 4f;
        [Min(0.1f)] public float deathSinkSeconds = 2.5f;
        [Min(0.1f)] public float deathSinkDepth = 1.4f;
        [Tooltip("Switch the GameObject off after sinking (the encounter still counts it dead).")]
        public bool disableAfterSink = true;
        [Tooltip("Play PlayerAudio.PlayImpact(flesh) on every accepted hit, the fatal one included. Off by default: the knife (PlayerMelee) already plays the flesh cue; tick on for non-knife damage.")]
        public bool playImpactSound = false;


        [Header("Health bar (EnemyHealthBar)")]
        [Min(0.1f)] public float barWidth = 1.4f;
        [Min(0.02f)] public float barHeight = 0.22f;
        [Tooltip("World metres above the feet.")]
        [Min(0f)] public float barOffsetY = 2.3f;
        [Tooltip("Bar grows with distance (size x distance / this) between 1x and 2.2x so it stays readable at 25 m.")]
        [Min(1f)] public float barScaleDistance = 12f;
        [Tooltip("Seconds the empty bar stays after death, then it fades out over the same time.")]
        [Min(0f)] public float barDeathHoldSeconds = 1.5f;
    }
}
