using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace GameJam
{
    /// <summary>
    /// Plays the Canopy Scout's voice and sound effects from existing player events (JAM-040). Spec: Docs/Mechanics/Audio.md.
    /// Cues are data (<see cref="PlayerAudioCues"/> of <see cref="SoundCue"/>); sources are pooled and created once in Awake (no per-play allocation).
    /// One voice at a time (higher voicePriority interrupts), per-cue cooldowns, loops fade and stop on disable/teleport/release.
    /// A missing cue or clip is silent with one warning. Lives on the Player root next to <see cref="PlayerController"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(60)] // after the controller and modules have updated this frame
    public sealed class PlayerAudio : MonoBehaviour
    {
        sealed class Loop
        {
            public AudioSource src;
            public float target;
            public float fadeRate = 8f;
        }

        [Header("Data (required)")]
        [SerializeField] PlayerAudioCues cues;
        [Tooltip("GameMixer. Used for voice ducking and the volume parameters.")]
        [SerializeField] AudioMixer mixer;

        [Header("Pool")]
        [SerializeField, Range(4, 16)] int sfxVoices = 8;

        [Header("Footsteps (driven by the animation's foot plants, JAM-046)")]
        [Tooltip("Ground speed (m/s) below which plants are ignored, so idle, turning on the spot and creeping stay silent.")]
        [SerializeField, Min(0f)] float minStepSpeed = 0.6f;
        [Tooltip("Master level of every footstep, so steps sit under voice and effects. The cue's own random volume (0.8 to 1) is applied on top.")]
        [SerializeField, Range(0f, 1f)] float stepLevel = 0.42f;
        [Tooltip("Level at a walk relative to a sprint (1 = same).")]
        [SerializeField, Range(0.3f, 1f)] float stepWalkRelative = 0.8f;
        [Tooltip("Seconds after a landing during which plants are ignored (the landing cue covers the impact).")]
        [SerializeField, Min(0f)] float stepAfterLandQuiet = 0.14f;

        [Header("Long fall (annoyed line)")]
        [SerializeField, Min(1f)] float longFallMeters = 10f;
        [SerializeField, Min(0f)] float fallLineDelay = 0.9f;
        [SerializeField, Min(1f)] float fallLineExpiry = 25f;

        [Header("Rope")]
        [SerializeField, Range(0f, 1f)] float swingPassMinSpeed = 0.35f;
        [SerializeField, Range(0f, 1f)] float creakMinVolume = 0.15f;

        [Header("Voice ducking (dB, applied on top of the user volume)")]
        [SerializeField] float duckMusicDb = -6f;
        [SerializeField] float duckSfxDb = -3f;
        [SerializeField, Min(0.01f)] float duckAttack = 0.06f;
        [SerializeField, Min(0.01f)] float duckRelease = 0.5f;

        [Header("Knife stone hit probe")]
        [SerializeField] bool probeKnifeStone = true;
        [SerializeField, Min(0.05f)] float knifeProbeLength = 0.35f;
        [SerializeField] LayerMask probeMask = ~0;

        // ---- Events for other systems (VFX dust and debris, JAM-044) ----------------------------
        /// <summary>A foot plant: world position, ground surface, speed 0..1 (of sprint speed).</summary>
        public event Action<Vector3, SurfaceType, float> Footstep;
        /// <summary>A landing: world position, ground surface, impact 0..1 (1 = roll-height impact).</summary>
        public event Action<Vector3, SurfaceType, float> Landed;

        // ---- Debug counters (smoke tests) ---------------------------------------------------------
        public int TotalPlays { get; private set; }
        public string LastCue { get; private set; } = "";
        public int FootstepEvents { get; private set; }
        public int CountOf(string cueName) => counts.TryGetValue(cueName, out int n) ? n : 0;
        public int ActiveSources
        {
            get { int n = 0; for (int i = 0; i < pool.Length; i++) if (pool[i].isPlaying) n++; if (voice.isPlaying) n++; return n; }
        }
        public bool IsVoicePlaying => voice != null && voice.isPlaying;

        PlayerController controller;
        readonly FootPlantDetector plants = new FootPlantDetector();
        float lastLandTime = -10f, lastStepPitch = 1f, nextBindTry;
        int bindTries;
        PlayerLedgeClimb ledge;
        PlayerRopeSwing rope;
        PlayerWallRun wallRun;
        PlayerMelee melee;
        KnifeHolder knife;

        AudioSource[] pool;
        float[] poolStart;
        AudioSource voice;
        int voicePriority;
        readonly Loop creak = new Loop();
        readonly Loop wallLoop = new Loop();

        readonly Dictionary<SoundCue, float> lastPlay = new Dictionary<SoundCue, float>(48);
        readonly Dictionary<string, int> counts = new Dictionary<string, int>(48);
        readonly HashSet<string> warned = new HashSet<string>();
        readonly RaycastHit[] hits = new RaycastHit[6];

        bool subscribed;
        float peakY;
        bool pendingFall;
        float pendingFallTime;
        float prevY, prevDy;
        int knifeProbeSwingId = -1;
        float duckLevel; // 0..1
        bool initialised;

        // ---- Lifecycle -----------------------------------------------------------------------------

        void Awake() => BuildPool();

        void BuildPool()
        {
            if (pool != null) return;
            var root = new GameObject("AudioSources").transform;
            root.SetParent(transform, false);
            pool = new AudioSource[sfxVoices];
            poolStart = new float[sfxVoices];
            for (int i = 0; i < sfxVoices; i++) pool[i] = MakeSource(root, "Sfx" + i);
            voice = MakeSource(root, "Voice");
            creak.src = MakeSource(root, "CreakLoop");
            wallLoop.src = MakeSource(root, "WallRunLoop");
        }

        static AudioSource MakeSource(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            s.dopplerLevel = 0f;
            return s;
        }

        void OnEnable()
        {
            BuildPool();
            controller = GetComponent<PlayerController>();
            if (controller == null)
            {
                Debug.LogError($"{nameof(PlayerAudio)} on '{name}' needs a {nameof(PlayerController)} on the same object.", this);
                enabled = false;
                return;
            }
            if (cues == null) Warn("cues", $"{nameof(PlayerAudio)} on '{name}' has no {nameof(PlayerAudioCues)} assigned; the player is silent.");
            ledge = GetComponent<PlayerLedgeClimb>();
            rope = GetComponent<PlayerRopeSwing>();
            wallRun = GetComponent<PlayerWallRun>();
            melee = GetComponent<PlayerMelee>();
            knife = GetComponentInChildren<KnifeHolder>(true);

            controller.Jumped += OnJumped;
            controller.Landed += OnLanded;
            controller.Teleported += OnTeleported;
            controller.GrabbedLedge += OnGrabbedLedge;
            controller.ClimbStarted += OnClimbStarted;
            controller.RollStarted += OnRollStarted;
            controller.VaultStarted += OnVaultStarted;
            if (ledge != null) ledge.EdgeCatchStarted += OnEdgeCatch;
            if (rope != null) { rope.RopeGrabbed += OnRopeGrab; rope.RopeCaught += OnRopeGrab; rope.RopeReleased += OnRopeRelease; rope.ClimbCycle += OnRopeClimbCycle; }
            if (wallRun != null) { wallRun.WallRunStarted += OnWallRunStarted; wallRun.WallRunEnded += OnWallRunEnded; wallRun.WallJumped += OnWallJumped; }
            if (melee != null) melee.SwingStarted += OnSwingStarted;
            subscribed = true;
            plants.Planted += OnFootPlanted;
            bindTries = 0; nextBindTry = 0f;
            ResetState();
        }

        void Start()
        {
            if (mixer != null) GameAudio.ApplyAll(mixer);
            foreach (Terrain t in Terrain.activeTerrains) SurfaceResolver.Prewarm(t); // build terrain surface maps now, not on the first footstep
            initialised = true;
        }

        void OnDisable()
        {
            if (subscribed)
            {
                if (controller != null)
                {
                    controller.Jumped -= OnJumped; controller.Landed -= OnLanded; controller.Teleported -= OnTeleported;
                    controller.GrabbedLedge -= OnGrabbedLedge; controller.ClimbStarted -= OnClimbStarted;
                    controller.RollStarted -= OnRollStarted; controller.VaultStarted -= OnVaultStarted;
                }
                if (ledge != null) ledge.EdgeCatchStarted -= OnEdgeCatch;
                if (rope != null) { rope.RopeGrabbed -= OnRopeGrab; rope.RopeCaught -= OnRopeGrab; rope.RopeReleased -= OnRopeRelease; rope.ClimbCycle -= OnRopeClimbCycle; }
                if (wallRun != null) { wallRun.WallRunStarted -= OnWallRunStarted; wallRun.WallRunEnded -= OnWallRunEnded; wallRun.WallJumped -= OnWallJumped; }
                if (melee != null) melee.SwingStarted -= OnSwingStarted;
                subscribed = false;
            }
            plants.Planted -= OnFootPlanted;
            plants.Reset();
            StopAllNow();
            if (mixer != null && initialised) GameAudio.SetDuck(mixer, 0f, 0f);
            duckLevel = 0f;
        }

        void OnDestroy()
        {
            Footstep = null;
            Landed = null;
        }

        void ResetState()
        {
            plants.Reset();
            peakY = transform.position.y;
            prevY = peakY; prevDy = 0f;
            pendingFall = false;
            knifeProbeSwingId = -1;
        }

        // ---- Per-frame -------------------------------------------------------------------------------

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            TrackFall();
            UpdateShimmy();
            UpdateRope();
            UpdateKnifeProbe();
            UpdatePendingFall();
            UpdateLoops(dt);
            UpdateDuck(dt);
        }

        void TrackFall()
        {
            float y = transform.position.y;
            if (controller.Mode != PlayerControlMode.Normal || controller.IsGrounded) peakY = y;
            else if (y > peakY) peakY = y;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || controller == null) return;
            if (!plants.HasBones)
            {
                // The Animator may be created or rebound after OnEnable; retry a few times at 0.5 s intervals.
                if (bindTries < 8 && Time.time >= nextBindTry)
                {
                    bindTries++;
                    nextBindTry = Time.time + 0.5f;
                    plants.Bind(GetComponentInChildren<Animator>());
                }
                if (!plants.HasBones) { if (bindTries >= 8) Warn("feet", $"{nameof(PlayerAudio)}: no humanoid foot bones found under '{name}'; footsteps are silent."); return; }
            }
            // Grounded locomotion only: not idle, in the air, climbing/hanging, rolling, vaulting, wall running, or just after a landing.
            bool active = controller.Mode == PlayerControlMode.Normal && controller.IsGrounded
                          && !controller.IsRolling && !controller.IsVaulting && !controller.IsWallRunning && !controller.InHitStun // JAM-051: hit poses move the feet, no steps or dust
                          && (controller.HorizontalVelocity.magnitude >= minStepSpeed || controller.IsTurningInPlace) // JAM-048: turn steps are plants too
                          && Time.time - lastLandTime >= stepAfterLandQuiet;
            plants.Tick(transform.position, controller.CharacterScale, dt, Time.time, active);
            UpdateStrafePlants(active);
        }

        // JAM-051 part 2: the strafe clips plant the left foot at phase 0.0 and the right at 0.5. The geometric detector normally fires first; this timed fallback
        // (FootPlantDetector.ForcePlant skips a foot that planted in the last 0.25 s) guarantees steps and dust when a clip's foot lift is too small for it.
        float prevStrafePhase = -1f;
        void UpdateStrafePlants(bool active)
        {
            float ph = active && controller.InCombatStance ? controller.StrafePhase : -1f;
            if (ph >= 0f && prevStrafePhase >= 0f)
            {
                if (ph < prevStrafePhase - 0.5f) plants.ForcePlant(0, Time.time);               // wrapped past 1.0 -> 0.0: left foot
                else if (prevStrafePhase < 0.5f && ph >= 0.5f) plants.ForcePlant(1, Time.time); // crossed 0.5: right foot
            }
            prevStrafePhase = ph;
        }

        void OnFootPlanted(Vector3 footPos, int foot)
        {
            SurfaceType s = SampleSurface(footPos, out Vector3 groundPos);
            float speed01 = controller.IsTurningInPlace ? Mathf.Max(controller.NormalizedSpeed, 0.2f) : controller.NormalizedSpeed; // turn steps: quiet walk-level step and dust
            SoundCue cue = IsSoft(s) ? Cue(c => c.stepDirt) : Cue(c => c.stepStone);
            if (cue != null)
            {
                float pitch = cue.RandomPitchAvoiding(lastStepPitch, 0.04f);
                lastStepPitch = pitch;
                float level = stepLevel * Mathf.Lerp(stepWalkRelative, 1f, speed01);
                Play(cue, level, 1f, 0f, pitch);
            }
            FootstepEvents++;
            Footstep?.Invoke(groundPos, s, speed01);
        }

        static bool IsSoft(SurfaceType s) => s == SurfaceType.Dirt || s == SurfaceType.Path || s == SurfaceType.Grass;

        void UpdateShimmy()
        {
            if (controller.IsHanging && Mathf.Abs(controller.ShimmyInput) > 0.2f) Play(Cue(c => c.scrape));
        }

        void UpdateRope()
        {
            float y = transform.position.y;
            if (rope == null || !rope.IsSwinging)
            {
                creak.target = 0f;
                prevY = y; prevDy = 0f;
                return;
            }
            float speed = Mathf.Max(rope.SwingSpeed, Mathf.Abs(rope.ClimbSpeed01) * 0.7f); // climbing creaks the rope too
            SoundCue creakCue = Cue(c => c.ropeCreakLoop);
            if (creakCue != null)
            {
                float vol = creakCue.RandomVolumeMid() * Mathf.Lerp(creakMinVolume, 1f, speed);
                StartLoop(creak, creakCue, vol);
                creak.src.pitch = Mathf.Lerp(0.9f, 1.1f, speed);
            }
            // Bottom of the arc: the body stops descending and starts rising, fast enough to hear.
            float dy = y - prevY;
            if (prevDy < -0.0005f && dy >= -0.0005f && speed >= swingPassMinSpeed)
                Play(Cue(c => c.ropeSwingPass), Mathf.Lerp(0.6f, 1f, speed));
            if (Mathf.Abs(dy) > 0.0005f || dy >= 0f) prevDy = dy;
            prevY = y;
        }

        void UpdateKnifeProbe()
        {
            if (!probeKnifeStone || melee == null || !melee.HitWindowOpen) return;
            int id = melee.Current.Id;
            if (id == knifeProbeSwingId) return;
            Transform tip = knife != null ? knife.Tip : null;
            if (tip == null) return;
            Vector3 dir = transform.forward;
            int n = Physics.RaycastNonAlloc(tip.position - dir * 0.1f, dir, hits, knifeProbeLength + 0.1f, probeMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Collider c = hits[i].collider;
                if (c == null || c.transform.IsChildOf(transform) || hits[i].rigidbody != null) continue; // static geometry only
                knifeProbeSwingId = id; // once per swing
                PlayImpact(false);
                return;
            }
        }

        void UpdatePendingFall()
        {
            if (!pendingFall) return;
            float age = Time.time - pendingFallTime;
            if (age > fallLineExpiry) { pendingFall = false; return; }
            if (age < fallLineDelay) return;
            bool moving = controller.Mode == PlayerControlMode.Climbing || controller.Mode == PlayerControlMode.Hanging || controller.HorizontalVelocity.magnitude > 1.5f;
            if (!moving) return;
            pendingFall = false;
            if (!AnnoyedVoiceZone.IsAllowedAt(transform.position)) return; // annoyed lines only inside an AnnoyedVoiceZone
            Play(Cue(c => c.fallVO)); // the cue's 30 s cooldown drops it when one just played
        }

        void UpdateLoops(float dt)
        {
            TickLoop(creak, dt);
            TickLoop(wallLoop, dt);
        }

        void UpdateDuck(float dt)
        {
            if (mixer == null) return;
            float goal = voice.isPlaying ? 1f : 0f;
            float rate = goal > duckLevel ? 1f / duckAttack : 1f / duckRelease;
            duckLevel = Mathf.MoveTowards(duckLevel, goal, rate * dt);
            GameAudio.SetDuck(mixer, duckMusicDb * duckLevel, duckSfxDb * duckLevel);
        }

        // ---- Event handlers -----------------------------------------------------------------------------

        void OnJumped() => Play(Cue(c => c.jumpVO));

        void OnLanded(float impact)
        {
            float heavy = controller.Config != null ? controller.Config.landImpactSpeedThreshold : 11.5f;
            float rollAt = controller.Config != null ? controller.Config.rollImpactSpeedThreshold : 14f;
            if (impact >= rollAt) { Play(Cue(c => c.roll)); Play(Cue(c => c.hardLandVO)); }
            else if (impact >= heavy) { Play(Cue(c => c.landHeavy)); Play(Cue(c => c.hardLandVO)); }
            else Play(Cue(c => c.landLight), Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(impact / Mathf.Max(0.01f, heavy))));
            SurfaceType s = SampleSurface(transform.position, out Vector3 pos);
            Landed?.Invoke(pos, s, Mathf.Clamp01(impact / Mathf.Max(0.01f, rollAt)));
            lastLandTime = Time.time;
            plants.Reset();
            ConsiderLongFall();
        }

        void OnRollStarted(float impact) => Play(Cue(c => c.roll));

        void OnVaultStarted() => Play(Cue(c => c.vault));

        void OnGrabbedLedge(Vector3 top)
        {
            if (ledge != null && ledge.IsEdgeCatching) { OnEdgeCatch(); return; } // placeholder-clip edge catch raises GrabbedLedge
            Play(Cue(c => c.crumble));
            Play(Cue(c => c.ledgeGrabVO));
            ConsiderLongFall();
        }

        void OnEdgeCatch()
        {
            float delay = ledge != null && ledge.CatchClipLength > 0f ? ledge.CatchClipLength * 0.75f : 0.1f; // palms land late in the turn
            Play(Cue(c => c.vault), 1f, 1f, delay);
            Play(Cue(c => c.crumble), 1f, 1f, delay);
            Play(Cue(c => c.edgeCatchVO));
            ConsiderLongFall();
        }

        void OnClimbStarted()
        {
            Play(Cue(c => c.climbPullup));
            Play(Cue(c => c.climbUpVO));
        }

        void OnRopeGrab(RopeAnchor anchor)
        {
            Play(Cue(c => c.ropeGrab));
            prevY = transform.position.y; prevDy = 0f;
            ConsiderLongFall();
        }

        // JAM-059: each hand-over-hand cycle grips the rope again (the existing grab cue, softer than a catch).
        void OnRopeClimbCycle(RopeAnchor anchor) => Play(Cue(c => c.ropeGrab), 0.45f);

        void OnRopeRelease(RopeAnchor anchor, Vector3 velocity)
        {
            creak.target = 0f; creak.fadeRate = 14f;
            Play(Cue(c => c.ropeRelease));
            Play(Cue(c => c.ropeReleaseVO));
        }

        void OnWallRunStarted(int side)
        {
            SoundCue cue = Cue(c => c.wallRunLoop);
            if (cue != null) StartLoop(wallLoop, cue, cue.RandomVolumeMid());
        }

        void OnWallRunEnded(WallRunEnd reason) { wallLoop.target = 0f; wallLoop.fadeRate = 12f; }

        void OnWallJumped(int side, Vector3 velocity)
        {
            Play(Cue(c => c.wallJump));
            Play(Cue(c => c.wallJumpVO));
        }

        void OnSwingStarted(MeleeSwing swing)
        {
            if (swing.Step >= 3) Play(Cue(c => c.swingHeavy)); // step 3 is whoosh only: VO_ATK3_01 rejected by Lewis 2026-12-06
            else
            {
                Play(Cue(c => c.swingLight), 1f, swing.Step == 2 ? 1.08f : 1f);
                Play(swing.Step == 2 ? Cue(c => c.atk2VO) : Cue(c => c.atk1VO));
            }
        }

        void OnTeleported(Vector3 delta)
        {
            StopAllNow();
            ResetState();
        }

        // ---- Public API for a future health system -------------------------------------------------------

        /// <summary>Death: stops loops, then the body-fall effect and the death cry.</summary>
        public void PlayDeath()
        {
            StopLoopsNow();
            Play(Cue(c => c.deathSfx));
            Play(Cue(c => c.deathVO));
        }

        /// <summary>Hurt grunt; severity 0..1 (below 0.5 the light grunt, otherwise the heavier one).</summary>
        public void PlayHurt(float severity)
        {
            if (severity < 0.5f) Play(Cue(c => c.hurtLightVO)); else Play(Cue(c => c.hurtHeavyVO));
        }

        /// <summary>Respawn shimmer and the line "Rise... I need help."</summary>
        public void PlayRespawn()
        {
            Play(Cue(c => c.respawnSfx));
            Play(Cue(c => c.respawnVO));
        }

        /// <summary>The short annoyed line (fallVO, "Ugh...") for a splash or a missed jump. The cue's own cooldown drops it when one just played.</summary>
        public void PlayAnnoyed(bool force = false)
        {
            if (!force && !AnnoyedVoiceZone.IsAllowedAt(transform.position)) return; // default off: only inside an AnnoyedVoiceZone or when the hazard forces it
            Play(Cue(c => c.fallVO));
        }

        /// <summary>A fight bark ("Back off!" / "Is that all you've got?").</summary>
        public void PlayBark() => Play(Cue(c => c.barkVO));

        /// <summary>Knife impact hook for a future damage system: flesh = a creature, otherwise stone.</summary>
        public void PlayImpact(bool flesh) => Play(flesh ? Cue(c => c.impactFlesh) : Cue(c => c.impactStone));

        // ---- Playback -------------------------------------------------------------------------------------

        SoundCue Cue(Func<PlayerAudioCues, SoundCue> pick)
        {
            if (cues == null) return null;
            SoundCue cue = pick(cues);
            if (cue == null) Warn("missingcue", $"{nameof(PlayerAudio)}: at least one cue is not assigned in '{cues.name}' (run GameJam/Audio/Build Cues); those events are silent.");
            return cue;
        }

        /// <summary>Plays one cue through the pool or the voice channel. Returns false when skipped (cooldown, chance, no clip, lower-priority voice).</summary>
        bool Play(SoundCue cue, float volumeScale = 1f, float pitchScale = 1f, float delay = 0f, float pitchOverride = 0f)
        {
            if (cue == null || pool == null) return false;
            float now = Time.time;
            if (cue.cooldown > 0f && lastPlay.TryGetValue(cue, out float last) && now - last < cue.cooldown) return false;
            if (cue.playChance < 1f && UnityEngine.Random.value > cue.playChance) return false;
            if (cue.isVoice && voice.isPlaying && cue.voicePriority < voicePriority) return false;

            AudioClip clip = cue.Pick();
            if (clip == null) { Warn("noclip:" + cue.name, $"{nameof(PlayerAudio)}: cue '{cue.name}' has no clip; silent."); return false; }

            AudioSource src;
            if (cue.isVoice) { src = voice; src.Stop(); voicePriority = cue.voicePriority; }
            else src = Acquire();
            Configure(src, cue, clip, cue.RandomVolume() * volumeScale, pitchOverride > 0f ? pitchOverride : cue.RandomPitch() * pitchScale);
            if (delay > 0.001f) src.PlayDelayed(delay); else src.Play();
            if (!cue.isVoice) poolStart[Array.IndexOf(pool, src)] = now + delay;

            lastPlay[cue] = now;
            TotalPlays++;
            LastCue = cue.name;
            counts.TryGetValue(cue.name, out int c0);
            counts[cue.name] = c0 + 1;
            return true;
        }

        static void Configure(AudioSource src, SoundCue cue, AudioClip clip, float volume, float pitch)
        {
            src.clip = clip;
            src.loop = false;
            src.volume = Mathf.Clamp01(volume);
            src.pitch = pitch;
            src.outputAudioMixerGroup = cue.group;
            src.spatialBlend = cue.spatialBlend;
            src.minDistance = cue.minDistance;
            src.maxDistance = cue.maxDistance;
            src.priority = cue.priority;
        }

        AudioSource Acquire()
        {
            int oldest = 0;
            for (int i = 0; i < pool.Length; i++)
            {
                if (!pool[i].isPlaying) return pool[i];
                if (poolStart[i] < poolStart[oldest]) oldest = i;
            }
            pool[oldest].Stop(); // steal the oldest
            return pool[oldest];
        }

        void StartLoop(Loop l, SoundCue cue, float vol)
        {
            l.target = Mathf.Clamp01(vol);
            l.fadeRate = 8f;
            if (l.src.isPlaying && l.src.loop) return;
            AudioClip clip = cue.Pick();
            if (clip == null) { Warn("noclip:" + cue.name, $"{nameof(PlayerAudio)}: loop cue '{cue.name}' has no clip; silent."); return; }
            Configure(l.src, cue, clip, 0f, 1f);
            l.src.loop = true;
            l.src.Play();
            TotalPlays++;
            LastCue = cue.name;
            counts.TryGetValue(cue.name, out int c0);
            counts[cue.name] = c0 + 1;
        }

        static void TickLoop(Loop l, float dt)
        {
            if (l.src == null || !l.src.isPlaying) return;
            l.src.volume = Mathf.MoveTowards(l.src.volume, l.target, l.fadeRate * dt);
            if (l.target <= 0f && l.src.volume <= 0.001f) l.src.Stop();
        }

        void StopLoopsNow()
        {
            creak.target = 0f; wallLoop.target = 0f;
            if (creak.src != null) creak.src.Stop();
            if (wallLoop.src != null) wallLoop.src.Stop();
        }

        void StopAllNow()
        {
            StopLoopsNow();
            if (pool != null) for (int i = 0; i < pool.Length; i++) pool[i].Stop();
            if (voice != null) voice.Stop();
            pendingFall = false;
        }

        void ConsiderLongFall()
        {
            float drop = peakY - transform.position.y;
            if (drop < longFallMeters) return;
            pendingFall = true;
            pendingFallTime = Time.time;
            peakY = transform.position.y;
        }

        SurfaceType SampleSurface(Vector3 at, out Vector3 pos)
        {
            pos = at;
            pos.y = Mathf.Min(pos.y, transform.position.y + 0.3f);
            int n = Physics.RaycastNonAlloc(pos + Vector3.up * 0.3f, Vector3.down, hits, 1.8f, ~0, QueryTriggerInteraction.Ignore);
            int best = -1; float bestD = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                Collider c = hits[i].collider;
                if (c == null || c.transform.IsChildOf(transform)) continue;
                if (hits[i].distance < bestD) { bestD = hits[i].distance; best = i; }
            }
            if (best < 0) { pos.y = transform.position.y; return SurfaceType.Default; }
            pos = hits[best].point;
            return SurfaceResolver.Resolve(hits[best]);
        }

        void Warn(string key, string message)
        {
            if (warned.Add(key)) Debug.LogWarning(message, this);
        }
    }
}
