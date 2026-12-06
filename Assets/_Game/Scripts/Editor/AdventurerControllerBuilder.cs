using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace GameJam.Editor
{
    /// <summary>
    /// Builds Assets/_Game/Art/Animations/Adventurer.controller in place (the asset keeps its GUID, so the
    /// Player prefab reference survives a rebuild). Motion slots are left empty until the clip FBX files exist;
    /// BindClipsByName fills them from clips named Idle/Walk/Run/JumpStart/JumpLeap/Fall/FallLeap/Land/Roll/LedgeGrab/LedgeHang/ClimbUp inside Adventurer_*.fbx.
    /// Parameters: Speed, VerticalVelocity (float), Grounded (bool), Jump, Land (trigger).
    /// </summary>
    public static class AdventurerControllerBuilder
    {
        public const string ControllerPath = "Assets/_Game/Art/Animations/Adventurer.controller";
        // Per blend-tree child (Idle, WalkSlow, Walk, Run): clip playback speed so the stance foot speed matches the character speed.
        // Measured stance ankle speeds were 1.06 / 3.06 / 5.33 against 1.333 / 4.0 / 7.0 (needed 1.25 / 1.31 / 1.31).
        public static readonly float[] LocoTimeScale = { 1f, 1.25f, 1.3f, 1.3f };
        public const float LandStateSpeed = 0.6f;
        public const float CatchEnterBlend = 0f; // JAM-029: any state -> LedgeCatchTurn, seconds (0 = cut; raise to about 0.08 if the clip holds no turn)
        const float WalkSlowSpeed = 1.333f; // m/s, true speed of the WalkSlow clip (Adventurer: measured; Scout: authored for it)
        const float WalkSpeed = 4f; // m/s, matches PlayerMovementConfig.walkSpeed
        const float RunSpeed = 7f;  // m/s, matches PlayerMovementConfig.sprintSpeed

        [MenuItem("GameJam/Player/Build Adventurer Animator Controller (keeps bound clips)")]
        public static void BuildMenu() => Debug.Log(Build());

        // JAM-018: the Canopy Scout's legs are about 12 percent longer than the Adventurer's, so with the same muscle limits each stride is 12 percent longer;
        // the blend-tree clips play 12 percent slower (measured stance-foot speed vs ground speed) so the feet do not slide.
        public const string ScoutControllerPath = "Assets/_Game/Art/Animations/CanopyScout.controller";
        // JAM-020: the Scout's own clips are authored for these speeds, so the time scales stay close to 1; the residual 4-5 percent is the stance-foot speed measured in CharacterTest (median world velocity of the planted ankle driven to 0.00 m/s).
        public static readonly float[] ScoutLocoTimeScale = { 1f, 1.05f, 1.045f, 1.04f };
        // Scout clip map: controller state / blend-tree slot key (as stored in "kept") -> role of Assets/_Game/Art/Animations/CanopyScout/CanopyScout_<role>.fbx.
        // A Scout controller rebuild always takes these clips over whatever was bound before; slots not listed keep their bound (Adventurer-retargeted) clips.
        public static readonly (string slot, string role)[] ScoutClipMap =
        {
            ("Idle", "Idle"), ("Loco:0.0", "Idle"), ("Loco:1.3", "WalkSlow"), ("Loco:4.0", "Walk"), ("Loco:7.0", "Run"), ("Roll", "Roll"),
            ("JumpStart", "JumpStart"), ("JumpLeap", "JumpLeap"), ("Fall", "Fall"), ("FallLeap", "FallLeap"), ("Land", "Land"),
            ("LedgeCatchTurn", "LedgeCatchTurn"), // JAM-029 edge catch (absent FBX: the slot is skipped and the state borrows LedgeGrab)
            ("LedgeGrab", "LedgeGrab"), ("LedgeHang", "LedgeHang"), ("LedgeShimmyLeft", "LedgeShimmyLeft"), ("LedgeShimmyRight", "LedgeShimmyRight"), ("ClimbUp", "ClimbUp"), ("LedgeDrop", "LedgeDrop"), ("Vault", "Vault"),
            ("RopeGrab", "RopeGrab"), ("RopeHang", "RopeHang"), ("RopeRelease", "RopeRelease"), ("RopeReachAir", "RopeReachAir"), ("RopeCatch", "RopeCatch"),
            ("RopeSwing:-1.0", "RopeSwingBack"), ("RopeSwing:1.0", "RopeSwingForward"),
            // JAM-059/060 rope climbing (absent FBX: the slots stay on RopeHang placeholders with a playback speed, TopOut on ClimbUp)
            ("RopeClimb:-1.0", "RopeClimbDown"), ("RopeClimb:0.0", "RopeClimbIdle"), ("RopeClimb:1.0", "RopeClimbUp"), ("RopeTopOut", "RopeClimbTopOut"),
            // JAM-027/028 wall run clips (in place; imported by CanopyScoutClipImporter)
            ("WallRunLeft", "WallRunLeft"), ("WallRunRight", "WallRunRight"), ("WallJumpLeft", "WallJumpLeft"), ("WallJumpRight", "WallJumpRight"),
            // JAM-033 knife melee (in place, played on the UpperBody / Grip layers; absent FBX: the slash states borrow LedgeGrab until the modeller delivers)
            ("KnifeGrip", "KnifeGrip"), ("KnifeSlash1", "KnifeSlash1"), ("KnifeSlash2", "KnifeSlash2"), ("KnifeSlash3", "KnifeSlash3"),
            ("KnifeAirSlash1", "KnifeAirSlash1"), ("KnifeAirSlash2", "KnifeAirSlash2"), ("KnifeAirSlash3", "KnifeAirSlash3"),
            // JAM-048 turn in place (imported with root yaw kept, see CanopyScoutClipImporter.Kind.TurnInPlace)
            ("TurnL45", "TurnL45"), ("TurnR45", "TurnR45"), ("TurnL90", "TurnL90"), ("TurnR90", "TurnR90"), ("TurnL180", "TurnL180"), ("TurnR180", "TurnR180"),
            // JAM-049/051 hit reactions and deaths (Hit* in place, HitHeavy and Death* with XZ root motion; see CanopyScoutClipImporter)
            ("HitFront", "HitFront"), ("HitBack", "HitBack"), ("HitLeft", "HitLeft"), ("HitRight", "HitRight"), ("HitHeavy", "HitHeavy"),
            ("DeathForward", "DeathForward"), ("DeathBackward", "DeathBackward"),
            // JAM-050/051 combat-stance strafe (Loop + XZ root motion; the tree is driven by StrafeX / StrafeY in m/s)
            ("StrafeIdle", "StrafeIdle"),
            ("StrafeWalkFwd", "StrafeWalkFwd"), ("StrafeWalkFwdL", "StrafeWalkFwdL"), ("StrafeWalkLeft", "StrafeWalkLeft"), ("StrafeWalkBackL", "StrafeWalkBackL"),
            ("StrafeWalkBack", "StrafeWalkBack"), ("StrafeWalkBackR", "StrafeWalkBackR"), ("StrafeWalkRight", "StrafeWalkRight"), ("StrafeWalkFwdR", "StrafeWalkFwdR"),
            ("StrafeRunFwd", "StrafeRunFwd"), ("StrafeRunFwdL", "StrafeRunFwdL"), ("StrafeRunLeft", "StrafeRunLeft"), ("StrafeRunBackL", "StrafeRunBackL"),
            ("StrafeRunBack", "StrafeRunBack"), ("StrafeRunBackR", "StrafeRunBackR"), ("StrafeRunRight", "StrafeRunRight"), ("StrafeRunFwdR", "StrafeRunFwdR")
        };
        // JAM-048 tuning (seconds); change and rebuild the controller. Exit times live in PlayerController.TurnExitTimes.
        public const float TurnEnterBlend = 0.12f, TurnExitBlend = 0.15f, TurnInterruptBlend = 0.10f;

        // JAM-051 tuning (seconds); change and rebuild the controller. The controller-side lock times live on PlayerHealth (lightStunSeconds, heavyLockSeconds).
        public const float HitEnterBlend = 0.05f, HitExitBlend = 0.12f, HitInterruptTime = 0.27f; // light hit: interruptible from frame 8 (0.27 s), blend at least 0.1 s
        public const float HeavyEnterBlend = 0.05f, HeavyExitBlend = 0.15f, HeavyMoveUnlockTime = 0.90f; // HitHeavy: movement interrupts it only after 0.90 s
        public const float StrafeEnterBlend = 0.18f, StrafeExitBlend = 0.18f; // JAM-051 part 2: strafe tree in / out (0.15 to 0.2 s)
        public const float StrafeWalkRadius = 1.5f, StrafeRunRadius = 4f;      // authored clip speeds, m/s
        public const float DeathEnterBlend = 0.08f, RespawnExitBlend = 0.2f;

        public static string Build() => Build(ControllerPath, LocoTimeScale);

        [MenuItem("GameJam/Player/Build CanopyScout Animator Controller (keeps bound clips)")]
        public static void BuildScoutMenu() => Debug.Log(Build(ScoutControllerPath, ScoutLocoTimeScale));

        public static string Build(string controllerPath, float[] locoTimeScale)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (controller == null)
                controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);

            // Remember motions already bound so a rebuild never loses Stage B work.
            var kept = new System.Collections.Generic.Dictionary<string, Motion>();
            var oldMachine = controller.layers.Length > 0 ? controller.layers[0].stateMachine : null;
            if (oldMachine != null)
            {
                foreach (var cs in oldMachine.states)
                {
                    if (cs.state.name == "Strafe") continue; // JAM-051: the 2D strafe tree is rebuilt from the StrafeXxx clips (a 2D child has no 1D threshold to key on)
                    if (cs.state.motion is BlendTree bt)
                    {
                        string prefix = cs.state.name == RopeSwingState ? "RopeSwing:" : cs.state.name == RopeClimbState ? "RopeClimb:" : "Loco:";
                        foreach (var c in bt.children)
                            if (c.motion != null) kept[prefix + c.threshold.ToString("F1")] = c.motion;
                    }
                    else if (cs.state.motion != null) kept[cs.state.name] = cs.state.motion;
                }
            }

            if (controllerPath == ScoutControllerPath)
                foreach (var (slot, role) in ScoutClipMap)
                {
                    var sc = CanopyScoutClipImporter.LoadClip(role);
                    if (sc != null) kept[slot] = sc;
                }

            // Reset: remove sub-assets (blend trees), states and parameters.
            if (oldMachine != null)
            {
                foreach (var cs in oldMachine.states)
                {
                    if (cs.state.motion is BlendTree bt) Object.DestroyImmediate(bt, true);
                    oldMachine.RemoveState(cs.state);
                }
            }
            if (oldMachine != null)
                foreach (var t in oldMachine.anyStateTransitions) oldMachine.RemoveAnyStateTransition(t);
            for (int i = controller.parameters.Length - 1; i >= 0; i--) controller.RemoveParameter(i);

            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("VerticalVelocity", AnimatorControllerParameterType.Float);
            controller.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Leap", AnimatorControllerParameterType.Bool);    // latched at take-off: running/walking jump or walk-off
            controller.AddParameter("Hanging", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Climbing", AnimatorControllerParameterType.Bool); // authority for leaving ClimbUp
            controller.AddParameter("Rolling", AnimatorControllerParameterType.Bool);  // authority for leaving Roll
            controller.AddParameter("Vaulting", AnimatorControllerParameterType.Bool);  // authority for leaving Vault
            controller.AddParameter("VaultSpeed", AnimatorControllerParameterType.Float); // state speed multiplier, set by PlayerVault
            controller.AddParameter("RollSpeed", AnimatorControllerParameterType.Float);  // Roll state speed multiplier, set by PlayerRoll
            controller.AddParameter("Shimmy", AnimatorControllerParameterType.Float);    // -1 left .. +1 right while hanging
            controller.AddParameter("Vault", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Jump", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Land", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("LedgeGrab", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("ClimbUp", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Roll", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("LedgeDrop", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("LedgeCatchTurn", AnimatorControllerParameterType.Trigger); // JAM-029: raised by PlayerAnimatorDriver on an edge catch
            // Rope swing (JAM-021): PlayerAnimatorDriver feeds these from PlayerRopeSwing.
            controller.AddParameter("RopeSwinging", AnimatorControllerParameterType.Bool);  // authority for leaving the Rope* states
            controller.AddParameter("SwingLean", AnimatorControllerParameterType.Float);    // -1 back .. +1 forward along the facing
            controller.AddParameter("SwingSpeed", AnimatorControllerParameterType.Float);   // 0 hanging still .. 1 fastest swing
            controller.AddParameter("RopeGrab", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("RopeRelease", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("RopeCatch", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("RopeClimbing", AnimatorControllerParameterType.Bool);  // JAM-059: hanging on a climbable rope (idle child) or climbing it
            controller.AddParameter("RopeClimbSpeed", AnimatorControllerParameterType.Float); // -1 down .. 0 hang .. +1 up
            controller.AddParameter("RopeTopOut", AnimatorControllerParameterType.Trigger);  // JAM-059: climbing over the ledge at the anchor
            // Wall run (JAM-027): PlayerAnimatorDriver feeds these from PlayerWallRun.
            controller.AddParameter("WallRunning", AnimatorControllerParameterType.Bool);  // authority for leaving the WallRun states
            controller.AddParameter("WallSide", AnimatorControllerParameterType.Float);    // -1 wall on the left, +1 wall on the right (read at entry)
            controller.AddParameter("WallRunStart", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("WallJump", AnimatorControllerParameterType.Trigger);
            // Knife melee (JAM-033): PlayerAnimatorDriver feeds these from PlayerMelee / KnifeHolder.
            controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);      // raised at the start of every swing, chained ones too
            controller.AddParameter("ComboStep", AnimatorControllerParameterType.Int);       // 1..3 while swinging
            controller.AddParameter("AttackAir", AnimatorControllerParameterType.Bool);      // the swing in progress uses the air variant
            controller.AddParameter("Attacking", AnimatorControllerParameterType.Bool);      // authority for leaving the slash states
            controller.AddParameter("KnifeEquipped", AnimatorControllerParameterType.Bool);  // the knife is in the hand (Grip layer on)
            controller.AddParameter("Turning", AnimatorControllerParameterType.Bool);        // JAM-048: a turn-in-place clip is wanted (authority for leaving the Turn states)
            controller.AddParameter("TurnClip", AnimatorControllerParameterType.Int);        // 1 L45, 2 R45, 3 L90, 4 R90, 5 L180, 6 R180
            // Health reactions (JAM-051): PlayerAnimatorDriver feeds these from PlayerHealth.
            // Combat stance strafe (JAM-051 part 2): PlayerAnimatorDriver feeds these from PlayerController.
            controller.AddParameter("Stance", AnimatorControllerParameterType.Bool);         // combat stance on (aim held or 3 s after a swing): enter / leave the Strafe state
            controller.AddParameter("StrafeX", AnimatorControllerParameterType.Float);       // local velocity, her right, m/s (unscaled)
            controller.AddParameter("StrafeY", AnimatorControllerParameterType.Float);       // local velocity, her forward, m/s (unscaled)
            controller.AddParameter("Hit", AnimatorControllerParameterType.Trigger);         // light hit, whole body (base layer)
            controller.AddParameter("HitUpper", AnimatorControllerParameterType.Trigger);    // light hit on the UpperBody layer (moving / airborne)
            controller.AddParameter("HitHeavy", AnimatorControllerParameterType.Trigger);    // knockback (base layer, root motion)
            controller.AddParameter("HitDir", AnimatorControllerParameterType.Int);          // 0 Front, 1 Back, 2 Left, 3 Right
            controller.AddParameter("Dead", AnimatorControllerParameterType.Bool);           // true from the fatal hit to the respawn (authority for leaving Death*)
            controller.AddParameter("DeathBackward", AnimatorControllerParameterType.Bool);  // true: fell backward (attacker in front)

            { // RollSpeed must default to 1 so the Roll state never plays at speed 0 before the driver writes it
                var ps = controller.parameters;
                for (int i = 0; i < ps.Length; i++) if (ps[i].name == "RollSpeed") ps[i].defaultFloat = 1f;
                controller.parameters = ps;
            }
            var sm = controller.layers[0].stateMachine;
            sm.entryPosition = new Vector3(-250, 0);
            sm.anyStatePosition = new Vector3(-250, 120);

            // Locomotion blend tree: thresholds are gameplay metres/second (scenario-unity-animation stance 2).
            var tree = new BlendTree
            {
                name = "Locomotion",
                blendType = BlendTreeType.Simple1D,
                blendParameter = "Speed",
                useAutomaticThresholds = false,
                hideFlags = HideFlags.HideInHierarchy
            };
            AssetDatabase.AddObjectToAsset(tree, controller);
            tree.AddChild(Pick(kept, "Loco:0.0"), 0f);
            tree.AddChild(Pick(kept, "Loco:" + WalkSlowSpeed.ToString("F1")), WalkSlowSpeed);
            tree.AddChild(Pick(kept, "Loco:" + WalkSpeed.ToString("F1")), WalkSpeed);
            tree.AddChild(Pick(kept, "Loco:" + RunSpeed.ToString("F1")), RunSpeed);
            var children = tree.children;
            for (int i = 0; i < children.Length; i++) children[i].timeScale = i < locoTimeScale.Length ? locoTimeScale[i] : 1f;
            tree.children = children;

            var idle = sm.AddState("Idle", new Vector3(0, -110));
            idle.motion = Pick(kept, "Idle");
            idle.writeDefaultValues = true;
            var loco = sm.AddState("Locomotion", new Vector3(0, 0));
            loco.motion = tree;
            loco.writeDefaultValues = true;
            sm.defaultState = idle;
            var strafe = BuildStrafeState(sm, controller, kept);

            var jumpStart = sm.AddState("JumpStart", new Vector3(260, -160));
            jumpStart.motion = Pick(kept, "JumpStart");
            var jumpLeap = sm.AddState("JumpLeap", new Vector3(260, -60));
            jumpLeap.motion = Pick(kept, "JumpLeap");
            var fall = sm.AddState("Fall", new Vector3(520, -160));
            fall.motion = Pick(kept, "Fall");
            var fallLeap = sm.AddState("FallLeap", new Vector3(520, -60));
            fallLeap.motion = Pick(kept, "FallLeap");
            var land = sm.AddState("Land", new Vector3(260, 100));
            land.motion = Pick(kept, "Land");
            var roll = sm.AddState("Roll", new Vector3(520, 100));
            roll.motion = Pick(kept, "Roll"); // only set for a Scout clip override; otherwise BindClipsByName fills it
            roll.speedParameterActive = true; roll.speedParameter = "RollSpeed";
            land.speed = LandStateSpeed; // 0.3 s clip plays over about 0.5 s

            var ledgeGrab = sm.AddState("LedgeGrab", new Vector3(780, -160));

            var ledgeHang = sm.AddState("LedgeHang", new Vector3(780, -60));

            var climbUp = sm.AddState("ClimbUp", new Vector3(780, 60));

            var ledgeDrop = sm.AddState("LedgeDrop", new Vector3(1040, -160));
            var catchTurn = sm.AddState("LedgeCatchTurn", new Vector3(780, 160)); // JAM-029
            catchTurn.writeDefaultValues = true;
            var shimmyL = sm.AddState("LedgeShimmyLeft", new Vector3(1040, -60));
            var shimmyR = sm.AddState("LedgeShimmyRight", new Vector3(1040, 40));
            var vault = sm.AddState("Vault", new Vector3(260, 220));
            vault.speedParameterActive = true; vault.speedParameter = "VaultSpeed";
            foreach (var st in new[] { shimmyL, shimmyR, vault, ledgeDrop, jumpStart, jumpLeap, fall, fallLeap, land, roll, ledgeGrab, ledgeHang, climbUp }) st.writeDefaultValues = true;

            var jump = ("Jump", AnimatorConditionMode.If, 0f);
            var notGrounded = ("Grounded", AnimatorConditionMode.IfNot, 0f);
            var grounded = ("Grounded", AnimatorConditionMode.If, 0f);
            var leap = ("Leap", AnimatorConditionMode.If, 0f);
            var noLeap = ("Leap", AnimatorConditionMode.IfNot, 0f);

            // Ground states. Take-off: a jump picks JumpStart (standing) or JumpLeap (Leap bool, latched from take-off speed);
            // leaving the ground without a jump picks Fall or FallLeap by the same Leap bool. Jump transitions come first so a take-off beats a walk-off.
            idle.tag = "TurnReady"; loco.tag = "TurnReady"; // PlayerAnimatorDriver: a turn may only start from these states
            var turnStates = BuildTurnStates(sm, kept, idle, loco, jumpStart, jumpLeap, fall, fallLeap, vault);
            foreach (var ground in new[] { idle, loco })
            {
                // Combat stance: before the turns and the Idle <-> Locomotion pair, so an active stance always wins and the turn-in-place clips never play in it.
                if (strafe != null) Transition(ground, strafe, false, 0f, StrafeEnterBlend, ("Stance", AnimatorConditionMode.If, 0f), ("Grounded", AnimatorConditionMode.If, 0f));
                Transition(ground, jumpStart, false, 0f, 0.05f, jump, noLeap);
                Transition(ground, jumpLeap, false, 0f, 0.05f, jump, leap);
                Transition(ground, fall, false, 0f, 0.1f, notGrounded, noLeap);
                Transition(ground, fallLeap, false, 0f, 0.1f, notGrounded, leap);
                // Turn in place: before Idle<->Locomotion so a standing turn wins. Destination interruption lets the Turn state's own exits (running out of it) cut in during the blend-in.
                for (int i = 0; i < turnStates.Length; i++)
                {
                    var t = Transition(ground, turnStates[i], false, 0f, TurnEnterBlend, ("Turning", AnimatorConditionMode.If, 0f), ("TurnClip", AnimatorConditionMode.Equals, i + 1));
                    t.interruptionSource = TransitionInterruptionSource.Destination;
                }
            }
            Transition(idle, loco, false, 0f, 0.15f, ("Speed", AnimatorConditionMode.Greater, 0.1f));
            Transition(loco, idle, false, 0f, 0.15f, ("Speed", AnimatorConditionMode.Less, 0.05f));
            int reactionStates = BuildReactionStates(sm, kept, idle, loco, jumpStart, jumpLeap, fall, fallLeap, vault, strafe);
            if (strafe != null)
            {
                Transition(strafe, jumpStart, false, 0f, 0.05f, jump, noLeap);
                Transition(strafe, jumpLeap, false, 0f, 0.05f, jump, leap);
                Transition(strafe, fall, false, 0f, 0.1f, notGrounded, noLeap);
                Transition(strafe, fallLeap, false, 0f, 0.1f, notGrounded, leap);
                Transition(strafe, vault, false, 0f, 0.05f, ("Vault", AnimatorConditionMode.If, 0f));
                Transition(strafe, loco, false, 0f, StrafeExitBlend, ("Stance", AnimatorConditionMode.IfNot, 0f), ("Speed", AnimatorConditionMode.Greater, 0.1f));
                Transition(strafe, idle, false, 0f, StrafeExitBlend, ("Stance", AnimatorConditionMode.IfNot, 0f));
            }

            // Air. Roll (trigger raised by the controller on a long-fall landing) is listed before Land so it wins on the touchdown frame.
            // Land is entered on the Land trigger only, which PlayerAnimatorDriver fires only for impact >= landImpactSpeedThreshold (a hard landing).
            // A light landing (Grounded true, no Land trigger) flows straight into Locomotion/Idle, so run-jump chains never show the Land pose
            // and a fall that ends in a light landing does not stay in the Fall pose. A Jump trigger from Fall/FallLeap (jump pressed on the
            // touchdown frame, coyote jump after a walk-off, air boost) goes straight to the matching JumpStart/JumpLeap.
            var landT = ("Land", AnimatorConditionMode.If, 0f);
            var moving = ("Speed", AnimatorConditionMode.Greater, 0.1f);
            Transition(jumpStart, roll, false, 0f, 0.05f, ("Roll", AnimatorConditionMode.If, 0f));
            Transition(jumpStart, land, false, 0f, 0.05f, landT);
            Transition(jumpStart, loco, false, 0f, 0.1f, grounded, moving);
            Transition(jumpStart, idle, false, 0f, 0.1f, grounded);
            Transition(jumpStart, fall, true, 1.0f, 0.1f);
            Transition(jumpLeap, roll, false, 0f, 0.05f, ("Roll", AnimatorConditionMode.If, 0f));
            Transition(jumpLeap, land, false, 0f, 0.05f, landT);
            Transition(jumpLeap, loco, false, 0f, 0.1f, grounded, moving);
            Transition(jumpLeap, idle, false, 0f, 0.1f, grounded);
            Transition(jumpLeap, fallLeap, true, 1.0f, 0.1f);
            foreach (var air in new[] { fall, fallLeap })
            {
                Transition(air, roll, false, 0f, 0.05f, ("Roll", AnimatorConditionMode.If, 0f));
                Transition(air, land, false, 0f, 0.05f, landT);
                Transition(air, jumpStart, false, 0f, 0.05f, jump, noLeap);
                Transition(air, jumpLeap, false, 0f, 0.05f, jump, leap);
                Transition(air, loco, false, 0f, 0.1f, grounded, moving);
                Transition(air, idle, false, 0f, 0.1f, grounded);
            }

            // Land plays out in full (no early cut by movement) and blends into Locomotion if the player is moving, else Idle.
            // Only a walk-off or a jump (never within the post-landing cooldown, so in practice a coyote walk-off) interrupts it.
            Transition(land, jumpStart, false, 0f, 0.05f, jump, noLeap);
            Transition(land, jumpLeap, false, 0f, 0.05f, jump, leap);
            Transition(land, fall, false, 0f, 0.1f, notGrounded, noLeap);
            Transition(land, fallLeap, false, 0f, 0.1f, notGrounded, leap);
            Transition(land, vault, false, 0f, 0.05f, ("Vault", AnimatorConditionMode.If, 0f)); // a vault is its own action: never held back by Land
            Transition(land, loco, true, 0.8f, 0.1f, ("Speed", AnimatorConditionMode.Greater, 0.1f));
            Transition(land, idle, true, 0.8f, 0.1f);

            // Roll: root-motion driven (clip length is the authority; the controller ends the roll). Falling off an edge mid-roll leaves it.
            Transition(roll, fall, false, 0f, 0.1f, notGrounded);
            Transition(roll, loco, false, 0f, 0.15f, ("Rolling", AnimatorConditionMode.IfNot, 0f), ("Speed", AnimatorConditionMode.Greater, 0.1f)); // keeps running out of the roll
            Transition(roll, idle, false, 0f, 0.1f, ("Rolling", AnimatorConditionMode.IfNot, 0f)); // the controller ends the roll at clip length + grace

            // Ledge: the controller raises LedgeGrab from any airborne state; Hanging stays true until pull-up or let-go.
            var any = sm.AddAnyStateTransition(ledgeGrab);
            any.hasExitTime = false; any.hasFixedDuration = true; any.duration = 0.1f; any.canTransitionToSelf = false;
            any.interruptionSource = TransitionInterruptionSource.None;
            any.AddCondition(AnimatorConditionMode.If, 0f, "LedgeGrab");
            // Edge catch (JAM-029): a one-shot 180 degree turn from a walk-off whose last frame equals LedgeHang f0. Duration 0 on entry: when the clip carries the turn the
            // controller has already rotated the root by the clip's first-frame yaw, so any blend with the old pose would show it rotated for a few frames.
            var anyCatch = sm.AddAnyStateTransition(catchTurn);
            anyCatch.hasExitTime = false; anyCatch.hasFixedDuration = true; anyCatch.duration = CatchEnterBlend; anyCatch.canTransitionToSelf = false;
            anyCatch.interruptionSource = TransitionInterruptionSource.None;
            anyCatch.AddCondition(AnimatorConditionMode.If, 0f, "LedgeCatchTurn");
            Transition(catchTurn, climbUp, false, 0f, 0.05f, ("ClimbUp", AnimatorConditionMode.If, 0f));
            Transition(catchTurn, ledgeDrop, false, 0f, 0.05f, ("LedgeDrop", AnimatorConditionMode.If, 0f));
            Transition(catchTurn, fall, false, 0f, 0.1f, ("Hanging", AnimatorConditionMode.IfNot, 0f));
            Transition(catchTurn, ledgeHang, true, 0.98f, 0.04f); // last frame equals LedgeHang f0; very short blend hides the Original-vs-Centre-of-Mass XZ offset
            Transition(ledgeGrab, climbUp, false, 0f, 0.05f, ("ClimbUp", AnimatorConditionMode.If, 0f));
            Transition(ledgeGrab, ledgeHang, true, 0.9f, 0.1f);
            Transition(ledgeGrab, ledgeDrop, false, 0f, 0.05f, ("LedgeDrop", AnimatorConditionMode.If, 0f));
            Transition(ledgeGrab, fall, false, 0f, 0.1f, ("Hanging", AnimatorConditionMode.IfNot, 0f));
            Transition(ledgeHang, climbUp, false, 0f, 0.05f, ("ClimbUp", AnimatorConditionMode.If, 0f));
            Transition(ledgeHang, ledgeDrop, false, 0f, 0.05f, ("LedgeDrop", AnimatorConditionMode.If, 0f));
            Transition(ledgeHang, fall, false, 0f, 0.1f, ("Hanging", AnimatorConditionMode.IfNot, 0f)); // fallback if the drop trigger was lost
            // Shimmy: input-driven sideways travel along the hang; back to LedgeHang when input stops. Pull-up and drop interrupt from either direction.
            Transition(ledgeHang, shimmyL, false, 0f, 0.1f, ("Shimmy", AnimatorConditionMode.Less, -0.15f));
            Transition(ledgeHang, shimmyR, false, 0f, 0.1f, ("Shimmy", AnimatorConditionMode.Greater, 0.15f));
            foreach (var sh in new[] { shimmyL, shimmyR })
            {
                Transition(sh, climbUp, false, 0f, 0.05f, ("ClimbUp", AnimatorConditionMode.If, 0f));
                Transition(sh, ledgeDrop, false, 0f, 0.05f, ("LedgeDrop", AnimatorConditionMode.If, 0f));
                Transition(sh, fall, false, 0f, 0.1f, ("Hanging", AnimatorConditionMode.IfNot, 0f));
            }
            Transition(shimmyL, ledgeHang, false, 0f, 0.12f, ("Shimmy", AnimatorConditionMode.Greater, -0.1f));
            Transition(shimmyR, ledgeHang, false, 0f, 0.12f, ("Shimmy", AnimatorConditionMode.Less, 0.1f));

            // Vault: root-motion driven; the controller ends it (Vaulting false) and the player keeps running into Locomotion.
            Transition(idle, vault, false, 0f, 0.02f, ("Vault", AnimatorConditionMode.If, 0f));
            Transition(loco, vault, false, 0f, 0.02f, ("Vault", AnimatorConditionMode.If, 0f));
            Transition(vault, loco, false, 0f, 0.15f, ("Vaulting", AnimatorConditionMode.IfNot, 0f));

            Transition(ledgeDrop, roll, false, 0f, 0.05f, ("Roll", AnimatorConditionMode.If, 0f));
            Transition(ledgeDrop, land, false, 0f, 0.05f, landT);
            Transition(ledgeDrop, loco, false, 0f, 0.1f, grounded, moving);
            Transition(ledgeDrop, idle, false, 0f, 0.1f, grounded);
            Transition(ledgeDrop, fall, true, 1.0f, 0.1f);
            Transition(climbUp, idle, false, 0f, 0.1f, ("Climbing", AnimatorConditionMode.IfNot, 0f));

            foreach (var st in sm.states) // a rebuild keeps ledge/vault motions already bound (Scout clips via ScoutClipMap, or the retargeted Adventurer clips)
                if (st.state.motion == null && kept.TryGetValue(st.state.name, out var keptMotion) && !(keptMotion is BlendTree) &&
                    (st.state.name.StartsWith("Ledge") || st.state.name == "ClimbUp" || st.state.name == "Vault")) st.state.motion = keptMotion;

            BuildRopeStates(sm, controller, kept, idle, loco, fall, fallLeap, land, roll);
            BuildWallRunStates(sm, kept, idle, loco, fallLeap, land, roll);

            var layers = controller.layers; layers[0].iKPass = true; controller.layers = layers; // PlayerFootIK uses OnAnimatorIK
            int bound = BindClipsByName(controller, tree);
            if (catchTurn.motion == null) catchTurn.motion = ledgeGrab.motion; // JAM-029 placeholder until CanopyScout_LedgeCatchTurn.fbx exists; the driver reports no clip and the LedgeGrab trigger plays instead
            bound += ResolveRopeMotions(sm, kept);
            int knifePlaceholders = BuildKnifeLayers(controller, kept, sm);
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            return $"Built {controllerPath}: params={controller.parameters.Length} states={sm.states.Length} kept motions={kept.Count} clips bound={bound} layers={controller.layers.Length} knife slash slots on placeholder={knifePlaceholders}/6 reaction states={reactionStates}/7 (+4 upper)";
        }


        // ---- Hit reaction and death states (JAM-051) ---------------------------------------------
        // Base layer: HitFront/Back/Left/Right (Any State, Hit trigger + HitDir; whole body, in place), HitHeavy (Any State, HitHeavy trigger; XZ root motion forwarded by PlayerAnimatorDriver
        // while PlayerHealth holds the Staggered mode), DeathForward / DeathBackward (Any State on Dead + DeathBackward; no exit but Dead == false at the respawn, so the clip holds its last frame).
        // The moving / airborne light hits live on the UpperBody layer (BuildUpperHitStates). All seven clips or none, so a partial import can never stall the driver. Every Any State
        // transition requires Dead == false, so nothing but a death can leave a death state, and every reaction can interrupt anything else.
        static readonly string[] HitRoles = { "HitFront", "HitBack", "HitLeft", "HitRight" }; // HitDir 0..3
        static AnimationClip KeptClip(System.Collections.Generic.Dictionary<string, Motion> kept, string role) =>
            kept.TryGetValue(role, out var m) ? m as AnimationClip : null;

        static bool HaveReactionClips(System.Collections.Generic.Dictionary<string, Motion> kept)
        {
            foreach (var r in HitRoles) if (KeptClip(kept, r) == null) return false;
            return KeptClip(kept, "HitHeavy") != null && KeptClip(kept, "DeathForward") != null && KeptClip(kept, "DeathBackward") != null;
        }

        static AnimatorStateTransition AnyTo(AnimatorStateMachine sm, AnimatorState target, float duration, bool toSelf, params (string param, AnimatorConditionMode mode, float threshold)[] conditions)
        {
            var any = sm.AddAnyStateTransition(target);
            any.hasExitTime = false; any.hasFixedDuration = true; any.duration = duration; any.canTransitionToSelf = toSelf;
            any.interruptionSource = TransitionInterruptionSource.None;
            foreach (var c in conditions) any.AddCondition(c.mode, c.threshold, c.param);
            return any;
        }

        // Leaves a one-shot reaction: interrupts (jump, walk-off, vault) at once, movement from `unlock` (normalised), the natural end back to Idle.
        static void ReactionExits(AnimationClip clip, AnimatorState st, float unlockSeconds, float blend,
            AnimatorState idle, AnimatorState loco, AnimatorState jumpStart, AnimatorState jumpLeap, AnimatorState fall, AnimatorState fallLeap, AnimatorState vault, AnimatorState strafe)
        {
            float len = Mathf.Max(0.1f, clip.length);
            float unlock = Mathf.Clamp(unlockSeconds / len, 0f, 0.95f);
            float end = Mathf.Max(unlock, 1f - blend / len);
            Transition(st, jumpStart, false, 0f, 0.05f, ("Jump", AnimatorConditionMode.If, 0f), ("Leap", AnimatorConditionMode.IfNot, 0f));
            Transition(st, jumpLeap, false, 0f, 0.05f, ("Jump", AnimatorConditionMode.If, 0f), ("Leap", AnimatorConditionMode.If, 0f));
            Transition(st, fall, false, 0f, 0.1f, ("Grounded", AnimatorConditionMode.IfNot, 0f), ("Leap", AnimatorConditionMode.IfNot, 0f));
            Transition(st, fallLeap, false, 0f, 0.1f, ("Grounded", AnimatorConditionMode.IfNot, 0f), ("Leap", AnimatorConditionMode.If, 0f));
            Transition(st, vault, false, 0f, 0.05f, ("Vault", AnimatorConditionMode.If, 0f));
            if (strafe != null) Transition(st, strafe, true, unlock, blend, ("Stance", AnimatorConditionMode.If, 0f)); // still in the combat stance: back to the strafe tree
            Transition(st, loco, true, unlock, blend, ("Speed", AnimatorConditionMode.Greater, 0.1f));
            Transition(st, idle, true, end, blend, ("Speed", AnimatorConditionMode.Less, 0.1f));
        }

        // ---- Combat-stance strafe state (JAM-051 part 2) -----------------------------------------
        // One state with a 2D Freeform Directional tree on (StrafeX = her right, StrafeY = her forward) in m/s: StrafeIdle at the origin, the walk ring at r = 1.5 and the run ring
        // at r = 4.0 in the same eight directions. All clips loop with their left foot plant at normalised 0.0 and the right at 0.5, so the tree's time sync keeps the feet in step.
        // Foot IK stays off (PlayerFootIK skips the stance). All 17 clips or no state, so a partial import never leaves the tree half empty.
        static readonly (string suffix, Vector2 dir)[] StrafeDirections =
        {
            ("Fwd", new Vector2(0f, 1f)), ("FwdR", new Vector2(0.7071f, 0.7071f)), ("Right", new Vector2(1f, 0f)), ("BackR", new Vector2(0.7071f, -0.7071f)),
            ("Back", new Vector2(0f, -1f)), ("BackL", new Vector2(-0.7071f, -0.7071f)), ("Left", new Vector2(-1f, 0f)), ("FwdL", new Vector2(-0.7071f, 0.7071f))
        };

        static AnimatorState BuildStrafeState(AnimatorStateMachine sm, AnimatorController controller, System.Collections.Generic.Dictionary<string, Motion> kept)
        {
            if (KeptClip(kept, "StrafeIdle") == null) return null;
            foreach (var (suffix, _) in StrafeDirections)
                if (KeptClip(kept, "StrafeWalk" + suffix) == null || KeptClip(kept, "StrafeRun" + suffix) == null) return null;
            var tree = new BlendTree
            {
                name = "Strafe",
                blendType = BlendTreeType.FreeformDirectional2D,
                blendParameter = "StrafeX",
                blendParameterY = "StrafeY",
                useAutomaticThresholds = false,
                hideFlags = HideFlags.HideInHierarchy
            };
            AssetDatabase.AddObjectToAsset(tree, controller);
            tree.AddChild(KeptClip(kept, "StrafeIdle"), Vector2.zero);
            foreach (var (suffix, dir) in StrafeDirections) tree.AddChild(KeptClip(kept, "StrafeWalk" + suffix), dir * StrafeWalkRadius);
            foreach (var (suffix, dir) in StrafeDirections) tree.AddChild(KeptClip(kept, "StrafeRun" + suffix), dir * StrafeRunRadius);
            var st = sm.AddState("Strafe", new Vector3(260, -300));
            st.motion = tree;
            st.writeDefaultValues = true;
            st.tag = "Strafe";
            st.iKOnFeet = false;
            return st;
        }

        static int BuildReactionStates(AnimatorStateMachine sm, System.Collections.Generic.Dictionary<string, Motion> kept,
            AnimatorState idle, AnimatorState loco, AnimatorState jumpStart, AnimatorState jumpLeap, AnimatorState fall, AnimatorState fallLeap, AnimatorState vault, AnimatorState strafe)
        {
            if (!HaveReactionClips(kept)) return 0;
            var notDead = ("Dead", AnimatorConditionMode.IfNot, 0f);
            for (int i = 0; i < HitRoles.Length; i++)
            {
                var clip = KeptClip(kept, HitRoles[i]);
                var st = sm.AddState(HitRoles[i], new Vector3(-540, -240 + 70 * i));
                st.motion = clip; st.writeDefaultValues = true;
                AnyTo(sm, st, HitEnterBlend, true, ("Hit", AnimatorConditionMode.If, 0f), ("HitDir", AnimatorConditionMode.Equals, i), notDead);
                ReactionExits(clip, st, HitInterruptTime, HitExitBlend, idle, loco, jumpStart, jumpLeap, fall, fallLeap, vault, strafe);
            }
            var heavyClip = KeptClip(kept, "HitHeavy");
            var heavy = sm.AddState("HitHeavy", new Vector3(-540, 60));
            heavy.motion = heavyClip; heavy.writeDefaultValues = true;
            AnyTo(sm, heavy, HeavyEnterBlend, true, ("HitHeavy", AnimatorConditionMode.If, 0f), notDead);
            ReactionExits(heavyClip, heavy, HeavyMoveUnlockTime, HeavyExitBlend, idle, loco, jumpStart, jumpLeap, fall, fallLeap, vault, strafe);

            var deathF = sm.AddState("DeathForward", new Vector3(-540, 140));
            var deathB = sm.AddState("DeathBackward", new Vector3(-540, 210));
            deathF.motion = KeptClip(kept, "DeathForward"); deathB.motion = KeptClip(kept, "DeathBackward");
            foreach (var d in new[] { deathF, deathB })
            {
                d.writeDefaultValues = true;
                Transition(d, idle, false, 0f, RespawnExitBlend, ("Dead", AnimatorConditionMode.IfNot, 0f)); // the only exit: the respawn
            }
            AnyTo(sm, deathF, DeathEnterBlend, false, ("Dead", AnimatorConditionMode.If, 0f), ("DeathBackward", AnimatorConditionMode.IfNot, 0f));
            AnyTo(sm, deathB, DeathEnterBlend, false, ("Dead", AnimatorConditionMode.If, 0f), ("DeathBackward", AnimatorConditionMode.If, 0f));
            return HitRoles.Length + 3;
        }

        // UpperBody layer: HitUpperFront/Back/Left/Right from that layer's Any State (HitUpper trigger + HitDir). They end back in None, or go straight into slash 1 on an Attack
        // after frame 8. PlayerAnimatorDriver holds the layer weight at 1 while one plays and at 0 during HitHeavy and Death.
        static void BuildUpperHitStates(AnimatorStateMachine upper, System.Collections.Generic.Dictionary<string, Motion> kept, AnimatorState none, AnimatorState slashGround1, AnimatorState slashAir1)
        {
            if (!HaveReactionClips(kept)) return;
            var attack = ("Attack", AnimatorConditionMode.If, 0f);
            var step1 = ("ComboStep", AnimatorConditionMode.Equals, 1f);
            for (int i = 0; i < HitRoles.Length; i++)
            {
                var clip = KeptClip(kept, HitRoles[i]);
                var st = upper.AddState("HitUpper" + HitRoles[i].Substring(3), new Vector3(-250, -160 + 80 * i));
                st.motion = clip; st.writeDefaultValues = false; // a masked layer must not write defaults over the legs
                var any = upper.AddAnyStateTransition(st);
                any.hasExitTime = false; any.hasFixedDuration = true; any.duration = HitEnterBlend; any.canTransitionToSelf = true;
                any.interruptionSource = TransitionInterruptionSource.None;
                any.AddCondition(AnimatorConditionMode.If, 0f, "HitUpper");
                any.AddCondition(AnimatorConditionMode.Equals, i, "HitDir");
                any.AddCondition(AnimatorConditionMode.IfNot, 0f, "Dead");

                float len = Mathf.Max(0.1f, clip.length);
                float early = Mathf.Clamp(HitInterruptTime / len, 0f, 0.95f);
                Transition(st, slashGround1, true, early, KnifeEnterBlend, attack, step1, ("AttackAir", AnimatorConditionMode.IfNot, 0f));
                Transition(st, slashAir1, true, early, KnifeEnterBlend, attack, step1, ("AttackAir", AnimatorConditionMode.If, 0f));
                Transition(st, none, true, Mathf.Max(early, 1f - HitExitBlend / len), HitExitBlend);
            }
        }

        // ---- Turn in place states (JAM-048) ----------------------------------------------------
        static readonly string[] TurnRoles = { "TurnL45", "TurnR45", "TurnL90", "TurnR90", "TurnL180", "TurnR180" };
        static AnimatorState[] BuildTurnStates(AnimatorStateMachine sm, System.Collections.Generic.Dictionary<string, Motion> kept,
            AnimatorState idle, AnimatorState loco, AnimatorState jumpStart, AnimatorState jumpLeap, AnimatorState fall, AnimatorState fallLeap, AnimatorState vault)
        {
            var list = new System.Collections.Generic.List<AnimatorState>();
            for (int i = 0; i < TurnRoles.Length; i++)
            {
                if (!kept.TryGetValue(TurnRoles[i], out var clip) || clip == null) return new AnimatorState[0]; // all six or none: a partial set would stall the driver
            }
            for (int i = 0; i < TurnRoles.Length; i++)
            {
                var st = sm.AddState(TurnRoles[i], new Vector3(-260, -240 + 80 * i));
                st.motion = kept[TurnRoles[i]];
                st.writeDefaultValues = true;
                st.tag = "Turn";
                list.Add(st);
                var notTurning = ("Turning", AnimatorConditionMode.IfNot, 0f);
                Transition(st, jumpStart, false, 0f, 0.05f, ("Jump", AnimatorConditionMode.If, 0f), ("Leap", AnimatorConditionMode.IfNot, 0f));
                Transition(st, jumpLeap, false, 0f, 0.05f, ("Jump", AnimatorConditionMode.If, 0f), ("Leap", AnimatorConditionMode.If, 0f));
                Transition(st, fall, false, 0f, 0.1f, ("Grounded", AnimatorConditionMode.IfNot, 0f), ("Leap", AnimatorConditionMode.IfNot, 0f));
                Transition(st, fallLeap, false, 0f, 0.1f, ("Grounded", AnimatorConditionMode.IfNot, 0f), ("Leap", AnimatorConditionMode.If, 0f));
                Transition(st, vault, false, 0f, 0.05f, ("Vault", AnimatorConditionMode.If, 0f));
                // Movement input interrupts into locomotion at any time (the controller drops Turning when a held key is within the interrupt angle).
                Transition(st, loco, false, 0f, TurnInterruptBlend, notTurning, ("Speed", AnimatorConditionMode.Greater, 0.1f));
                Transition(st, idle, false, 0f, TurnExitBlend, notTurning, ("Speed", AnimatorConditionMode.Less, 0.1f));
                // Natural end: hand back after the last foot plant (exit times 45 -> 0.86, 90 -> 0.89, 180 -> 0.94).
                Transition(st, idle, true, PlayerController.TurnExitTimes[i + 1], TurnExitBlend, ("Speed", AnimatorConditionMode.Less, 0.1f));
                Transition(st, loco, true, PlayerController.TurnExitTimes[i + 1], TurnExitBlend, ("Speed", AnimatorConditionMode.Greater, 0.1f));
            }
            return list.ToArray();
        }

        // ---- Rope swing states (JAM-021) ------------------------------------------------------
        // Motion slots (swap the clip in the Animator window or with SetRopeClip): states RopeGrab, RopeHang, RopeRelease (backflip), RopeReachAir (airborne reach loop), RopeCatch, and the
        // RopeSwing blend tree children RopeSwingBack (SwingLean -1), RopeHang (0, shares the RopeHang state clip), RopeSwingForward (+1).
        // Until the modeller's clips (JAM-022) exist the slots borrow the ledge/jump clips of the same controller (placeholders, not the final look).
        public const string RopeSwingState = "RopeSwing";
        public const string RopeClimbState = "RopeClimb";
        // JAM-059 placeholders until JAM-060's clips arrive: up and down play RopeHang at these speeds, idle plays RopeHang, TopOut plays ClimbUp. Change and rebuild.
        public const float RopeClimbUpPlaceholderSpeed = 1.8f, RopeClimbDownPlaceholderSpeed = 1.4f;
        static readonly (string slot, string borrow)[] RopeStateSlots =
        {
            ("RopeGrab", "LedgeGrab"), ("RopeHang", "LedgeHang"), ("RopeRelease", "JumpLeap"), ("RopeReachAir", "FallLeap"), ("RopeCatch", "LedgeGrab")
        };

        static void BuildRopeStates(AnimatorStateMachine sm, AnimatorController controller, System.Collections.Generic.Dictionary<string, Motion> kept,
            AnimatorState idle, AnimatorState loco, AnimatorState fall, AnimatorState fallLeap, AnimatorState land, AnimatorState roll)
        {
            var grab = sm.AddState("RopeGrab", new Vector3(1300, -160));
            var hang = sm.AddState("RopeHang", new Vector3(1300, -60));
            var swing = sm.AddState(RopeSwingState, new Vector3(1300, 40));
            var release = sm.AddState("RopeRelease", new Vector3(1560, -160));
            var catchS = sm.AddState("RopeCatch", new Vector3(1560, -60));
            var reach = sm.AddState("RopeReachAir", new Vector3(1820, -160));
            var climb = sm.AddState(RopeClimbState, new Vector3(1300, 140));
            var topOut = sm.AddState("RopeTopOut", new Vector3(1560, 140));
            foreach (var st in new[] { grab, hang, swing, release, catchS, reach, climb, topOut }) st.writeDefaultValues = true;

            var climbTree = new BlendTree
            {
                name = "RopeClimbBlend",
                blendType = BlendTreeType.Simple1D,
                blendParameter = "RopeClimbSpeed",
                useAutomaticThresholds = false,
                hideFlags = HideFlags.HideInHierarchy
            };
            AssetDatabase.AddObjectToAsset(climbTree, controller);
            climbTree.AddChild(null, -1f); // RopeClimbDown
            climbTree.AddChild(null, 0f);  // RopeClimbIdle
            climbTree.AddChild(null, 1f);  // RopeClimbUp
            climb.motion = climbTree;

            var tree = new BlendTree
            {
                name = "RopeSwingBlend",
                blendType = BlendTreeType.Simple1D,
                blendParameter = "SwingLean",
                useAutomaticThresholds = false,
                hideFlags = HideFlags.HideInHierarchy
            };
            AssetDatabase.AddObjectToAsset(tree, controller);
            tree.AddChild(null, -1f);
            tree.AddChild(null, 0f);
            tree.AddChild(null, 1f);
            swing.motion = tree;

            // Any state: the driver raises these on the frame of a catch or let-go. Any-state transitions are checked before the state's own exits.
            foreach (var (trigger, target, duration) in new[] { ("RopeGrab", grab, 0.1f), ("RopeCatch", catchS, 0.1f), ("RopeRelease", release, 0.08f), ("RopeTopOut", topOut, 0.12f) })
            {
                var any = sm.AddAnyStateTransition(target);
                any.hasExitTime = false; any.hasFixedDuration = true; any.duration = duration; any.canTransitionToSelf = false;
                any.interruptionSource = TransitionInterruptionSource.None;
                any.AddCondition(AnimatorConditionMode.If, 0f, trigger);
            }

            // JAM-059: on a climbable rope the hang pose is the climb tree's idle child. These come before the hang/swing exits so they win the tie.
            var climbing = ("RopeClimbing", AnimatorConditionMode.If, 0f);
            var notClimbing = ("RopeClimbing", AnimatorConditionMode.IfNot, 0f);
            foreach (var s2 in new[] { grab, catchS, hang, swing }) Transition(s2, climb, false, 0f, 0.15f, climbing);
            Transition(climb, swing, false, 0f, 0.2f, notClimbing, ("SwingSpeed", AnimatorConditionMode.Greater, 0.06f));
            Transition(climb, hang, false, 0f, 0.2f, notClimbing);
            Transition(grab, hang, true, 0.9f, 0.1f);
            Transition(catchS, hang, true, 0.9f, 0.1f);
            Transition(hang, swing, false, 0f, 0.15f, ("SwingSpeed", AnimatorConditionMode.Greater, 0.12f));
            Transition(swing, hang, false, 0f, 0.2f, ("SwingSpeed", AnimatorConditionMode.Less, 0.06f));

            // Leaving the rope without a RopeRelease trigger (Teleport, rope vanished): follow the real state.
            var notRoping = ("RopeSwinging", AnimatorConditionMode.IfNot, 0f);
            var grounded = ("Grounded", AnimatorConditionMode.If, 0f);
            var notGrounded = ("Grounded", AnimatorConditionMode.IfNot, 0f);
            var moving = ("Speed", AnimatorConditionMode.Greater, 0.1f);
            foreach (var s in new[] { grab, hang, swing, catchS, climb, topOut })
            {
                Transition(s, loco, false, 0f, 0.1f, notRoping, grounded, moving);
                Transition(s, idle, false, 0f, 0.1f, notRoping, grounded);
                Transition(s, fallLeap, false, 0f, 0.1f, notRoping, notGrounded);
            }

            // The Original-basis climb clips leave the body about 6.6 cm behind the root (x CharacterScale): hide the pop into Idle/Loco with a longer exit blend.
            foreach (var t in topOut.transitions) t.duration = 0.2f;

            // Release plays out, then the air pose; a touchdown during it behaves like any other air state.
            Transition(release, roll, false, 0f, 0.05f, ("Roll", AnimatorConditionMode.If, 0f));
            Transition(release, land, false, 0f, 0.05f, ("Land", AnimatorConditionMode.If, 0f));
            Transition(release, loco, false, 0f, 0.1f, grounded, moving);
            Transition(release, idle, false, 0f, 0.1f, grounded);
            // Backflip (one-shot) then the Tarzan arms-out reach loop while airborne. A touchdown, or a fast descent (reach timed out), leaves the loop.
            Transition(release, reach, true, 0.9f, 0.1f);
            Transition(reach, roll, false, 0f, 0.05f, ("Roll", AnimatorConditionMode.If, 0f));
            Transition(reach, land, false, 0f, 0.05f, ("Land", AnimatorConditionMode.If, 0f));
            Transition(reach, loco, false, 0f, 0.1f, grounded, moving);
            Transition(reach, idle, false, 0f, 0.1f, grounded);
            Transition(reach, fallLeap, false, 0f, 0.15f, ("VerticalVelocity", AnimatorConditionMode.Less, -6f));
        }

        // ---- Knife melee layers (JAM-033) -----------------------------------------------------
        // Layer 1 "UpperBody" (Override, mask Body+Head+both arms+left fingers, no legs, no Root): a state "None" plus KnifeSlash1-3 and KnifeAirSlash1-3. The legs keep the base layer's
        // Idle / Locomotion / Jump / Fall, so one set of in-place clips reads the same standing, walking, running and airborne, and nothing pops when the player starts or stops moving
        // mid-swing. Layer 2 "Grip" (Override, mask right-hand fingers only): KnifeGrip loop, weight driven by PlayerAnimatorDriver while the knife is in the hand.
        // Transitions are driven by the Attack trigger + ComboStep + AttackAir; every slash state leaves to None on Attacking == false. The layer weights are driven by the driver
        // (default 0), so an empty layer can never overwrite the body. The layers are cleared and rebuilt on every build; clips come from ScoutClipMap, absent ones borrow LedgeGrab.
        public const string UpperBodyLayer = "UpperBody";
        public const string GripLayer = "Grip";
        public const string MaskFolder = "Assets/_Game/Art/Animations/Masks";
        public const string UpperBodyMaskPath = MaskFolder + "/UpperBodyMask.mask";
        public const string RightHandFingersMaskPath = MaskFolder + "/RightHandFingersMask.mask";
        public const float KnifeEnterBlend = 0.08f, KnifeChainBlend = 0.07f, KnifeExitBlend = 0.12f;
        static readonly string[] KnifeGroundRoles = { "KnifeSlash1", "KnifeSlash2", "KnifeSlash3" };
        static readonly string[] KnifeAirRoles = { "KnifeAirSlash1", "KnifeAirSlash2", "KnifeAirSlash3" };

        static int BuildKnifeLayers(AnimatorController controller, System.Collections.Generic.Dictionary<string, Motion> kept, AnimatorStateMachine baseMachine)
        {
            var upperMask = GetOrCreateMask(UpperBodyMaskPath, new[] { AvatarMaskBodyPart.Body, AvatarMaskBodyPart.Head, AvatarMaskBodyPart.LeftArm, AvatarMaskBodyPart.RightArm, AvatarMaskBodyPart.LeftFingers });
            var gripMask = GetOrCreateMask(RightHandFingersMaskPath, new[] { AvatarMaskBodyPart.RightFingers });

            Motion placeholder = null;
            foreach (var cs in baseMachine.states) if (cs.state.name == "LedgeGrab") placeholder = cs.state.motion;
            int borrowed = 0;
            Motion Slot(string role)
            {
                if (kept.TryGetValue(role, out var m) && m != null) return m;
                if (role == "KnifeGrip") return null;
                if (placeholder != null) borrowed++;
                return placeholder;
            }

            var upper = PrepareLayer(controller, UpperBodyLayer, upperMask);
            var none = upper.AddState("None", new Vector3(-250, 0));
            none.writeDefaultValues = false; // an empty state must not write defaults over the body
            upper.defaultState = none;
            upper.entryPosition = new Vector3(-500, 0);
            upper.anyStatePosition = new Vector3(-500, 120);

            var ground = new AnimatorState[3];
            var air = new AnimatorState[3];
            for (int i = 0; i < 3; i++)
            {
                ground[i] = upper.AddState(KnifeGroundRoles[i], new Vector3(100 + 300 * i, -80));
                air[i] = upper.AddState(KnifeAirRoles[i], new Vector3(100 + 300 * i, 80));
                ground[i].motion = Slot(KnifeGroundRoles[i]);
                air[i].motion = Slot(KnifeAirRoles[i]);
                ground[i].writeDefaultValues = false;
                air[i].writeDefaultValues = false;
            }

            var attack = ("Attack", AnimatorConditionMode.If, 0f);
            var isAir = ("AttackAir", AnimatorConditionMode.If, 0f);
            var notAir = ("AttackAir", AnimatorConditionMode.IfNot, 0f);
            (string, AnimatorConditionMode, float) Step(int n) => ("ComboStep", AnimatorConditionMode.Equals, n);

            // Start: click 1 picks the variant by AttackAir.
            Transition(none, ground[0], false, 0f, KnifeEnterBlend, attack, Step(1), notAir);
            Transition(none, air[0], false, 0f, KnifeEnterBlend, attack, Step(1), isAir);
            // Chain: swing n -> swing n+1; the variant is chosen again at each swing start, so ground and air chain into each other.
            for (int n = 0; n < 2; n++)
                foreach (var src in new[] { ground[n], air[n] })
                {
                    Transition(src, ground[n + 1], false, 0f, KnifeChainBlend, attack, Step(n + 2), notAir);
                    Transition(src, air[n + 1], false, 0f, KnifeChainBlend, attack, Step(n + 2), isAir);
                }
            BuildUpperHitStates(upper, kept, none, ground[0], air[0]);
            // Restart: a late click starts swing 1 again while the animator is still in a slash state (including the same state: self transition).
            foreach (var src in new[] { ground[0], ground[1], ground[2], air[0], air[1], air[2] })
            {
                Transition(src, ground[0], false, 0f, KnifeChainBlend, attack, Step(1), notAir).canTransitionToSelf = true;
                Transition(src, air[0], false, 0f, KnifeChainBlend, attack, Step(1), isAir).canTransitionToSelf = true;
            }
            // Leave: the swing is over (played out or cancelled by a mode change, teleport or disable).
            foreach (var src in new[] { ground[0], ground[1], ground[2], air[0], air[1], air[2] })
                Transition(src, none, false, 0f, KnifeExitBlend, ("Attacking", AnimatorConditionMode.IfNot, 0f));

            var gripSm = PrepareLayer(controller, GripLayer, gripMask);
            var grip = gripSm.AddState("KnifeGrip", new Vector3(100, 0));
            grip.motion = Slot("KnifeGrip");
            grip.writeDefaultValues = false;
            gripSm.defaultState = grip;
            gripSm.entryPosition = new Vector3(-150, 0);
            gripSm.anyStatePosition = new Vector3(-150, 120);
            return borrowed;
        }

        /// <summary>Finds or adds a layer by name (index kept, so a rebuild keeps GUIDs) and empties its state machine.</summary>
        static AnimatorStateMachine PrepareLayer(AnimatorController controller, string name, AvatarMask mask)
        {
            int index = -1;
            var layers = controller.layers;
            for (int i = 0; i < layers.Length; i++) if (layers[i].name == name) index = i;
            if (index < 0)
            {
                controller.AddLayer(name);
                layers = controller.layers;
                index = layers.Length - 1;
            }
            var layer = layers[index];
            layer.avatarMask = mask;
            layer.blendingMode = AnimatorLayerBlendingMode.Override;
            layer.defaultWeight = 0f; // PlayerAnimatorDriver sets the weight every frame
            layer.iKPass = false;
            layer.syncedLayerIndex = -1;
            controller.layers = layers;
            var sm = layer.stateMachine;
            foreach (var cs in sm.states) sm.RemoveState(cs.state);
            foreach (var t in sm.anyStateTransitions) sm.RemoveAnyStateTransition(t);
            return sm;
        }

        static AvatarMask GetOrCreateMask(string path, AvatarMaskBodyPart[] active)
        {
            if (!AssetDatabase.IsValidFolder(MaskFolder)) AssetDatabase.CreateFolder("Assets/_Game/Art/Animations", "Masks");
            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(path);
            bool isNew = mask == null;
            if (isNew) mask = new AvatarMask();
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
                mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, System.Array.IndexOf(active, (AvatarMaskBodyPart)i) >= 0);
            if (isNew) AssetDatabase.CreateAsset(mask, path);
            EditorUtility.SetDirty(mask);
            return mask;
        }

        // ---- Wall run states (JAM-027) ---------------------------------------------------------
        // WallRunLeft/Right (loops, wall on that side) are entered from any state on the WallRunStart trigger, picked by WallSide (-1 / +1), in 0.12 s
        // (FallLeap, JumpLeap and a chained WallJump all blend into the run). Exit: WallJump trigger -> WallJumpLeft/Right (one-shot) -> FallLeap at the end
        // (0.1 s blend); a run that ends without a wall jump (timeout, wall end, steer, floor, Teleport) leaves on WallRunning false: Locomotion/Idle when
        // grounded, else FallLeap. Slots are filled by name from kept (the Scout clips via ScoutClipMap); the Adventurer controller borrows Run / JumpLeap.
        static void BuildWallRunStates(AnimatorStateMachine sm, System.Collections.Generic.Dictionary<string, Motion> kept,
            AnimatorState idle, AnimatorState loco, AnimatorState fallLeap, AnimatorState land, AnimatorState roll)
        {
            var runL = sm.AddState("WallRunLeft", new Vector3(2080, -160));
            var runR = sm.AddState("WallRunRight", new Vector3(2080, -60));
            var jumpL = sm.AddState("WallJumpLeft", new Vector3(2340, -160));
            var jumpR = sm.AddState("WallJumpRight", new Vector3(2340, -60));
            runL.motion = Pick(kept, "WallRunLeft"); runR.motion = Pick(kept, "WallRunRight");
            jumpL.motion = Pick(kept, "WallJumpLeft"); jumpR.motion = Pick(kept, "WallJumpRight");
            foreach (var st in new[] { runL, runR, jumpL, jumpR }) st.writeDefaultValues = true;

            foreach (var (target, mode, threshold) in new[] { (runL, AnimatorConditionMode.Less, -0.5f), (runR, AnimatorConditionMode.Greater, 0.5f) })
            {
                var any = sm.AddAnyStateTransition(target);
                any.hasExitTime = false; any.hasFixedDuration = true; any.duration = 0.12f; any.canTransitionToSelf = false;
                any.interruptionSource = TransitionInterruptionSource.None;
                any.AddCondition(AnimatorConditionMode.If, 0f, "WallRunStart");
                any.AddCondition(mode, threshold, "WallSide");
            }

            var notRunning = ("WallRunning", AnimatorConditionMode.IfNot, 0f);
            var grounded = ("Grounded", AnimatorConditionMode.If, 0f);
            var moving = ("Speed", AnimatorConditionMode.Greater, 0.1f);
            foreach (var (run, wallJump) in new[] { (runL, jumpL), (runR, jumpR) })
            {
                Transition(run, wallJump, false, 0f, 0.05f, ("WallJump", AnimatorConditionMode.If, 0f));
                Transition(run, loco, false, 0f, 0.1f, notRunning, grounded, moving);
                Transition(run, idle, false, 0f, 0.1f, notRunning, grounded);
                Transition(run, fallLeap, false, 0f, 0.12f, notRunning);

                Transition(wallJump, roll, false, 0f, 0.05f, ("Roll", AnimatorConditionMode.If, 0f));
                Transition(wallJump, land, false, 0f, 0.05f, ("Land", AnimatorConditionMode.If, 0f));
                Transition(wallJump, loco, false, 0f, 0.1f, grounded, moving);
                Transition(wallJump, idle, false, 0f, 0.1f, grounded);
                Transition(wallJump, fallLeap, true, 0.75f, 0.1f); // 0.4 s clip: the 0.1 s blend ends with it, on FallLeap frame 0
            }
        }

        /// <summary>Gives every empty rope slot a motion: a real clip kept from the old controller, else the placeholder borrowed from the same controller. Returns slots filled.</summary>
        static int ResolveRopeMotions(AnimatorStateMachine sm, System.Collections.Generic.Dictionary<string, Motion> kept)
        {
            int filled = 0;
            AnimatorState Find(string n) { foreach (var cs in sm.states) if (cs.state.name == n) return cs.state; return null; }
            Motion Resolve(string slotKey, string borrowState)
            {
                kept.TryGetValue(slotKey, out var old);
                kept.TryGetValue(borrowState, out var oldBorrow);
                var borrow = Find(borrowState)?.motion;
                // A motion different from the old borrowed placeholder is a real clip the animator bound: keep it.
                if (old != null && old != oldBorrow && old != borrow) return old;
                return borrow;
            }
            foreach (var (slot, borrow) in RopeStateSlots)
            {
                var st = Find(slot);
                if (st == null) continue;
                st.motion = Resolve(slot, borrow);
                if (st.motion != null) filled++;
            }
            // JAM-059 climb tree and top out: a real clip when the modeller's FBX is bound, else RopeHang (up/down at a playback speed) and ClimbUp.
            var topOutState = Find("RopeTopOut");
            if (topOutState != null) { topOutState.motion = Resolve("RopeTopOut", "ClimbUp"); if (topOutState.motion != null) filled++; }
            var climbState = Find(RopeClimbState);
            if (climbState != null && climbState.motion is BlendTree climbTree)
            {
                Motion hangMotion = Find("RopeHang")?.motion;
                var cc = climbTree.children;
                string[] keys = { "RopeClimb:-1.0", "RopeClimb:0.0", "RopeClimb:1.0" };
                float[] placeholderSpeed = { RopeClimbDownPlaceholderSpeed, 1f, RopeClimbUpPlaceholderSpeed };
                for (int i = 0; i < 3; i++)
                {
                    cc[i].motion = Resolve(keys[i], "RopeHang");
                    cc[i].timeScale = cc[i].motion != null && cc[i].motion == hangMotion ? placeholderSpeed[i] : 1f;
                    if (cc[i].motion != null) filled++;
                }
                climbTree.children = cc;
            }
            var swing = Find(RopeSwingState);
            if (swing != null && swing.motion is BlendTree tree)
            {
                var children = tree.children;
                children[0].motion = Resolve("RopeSwing:-1.0", "LedgeHang");
                children[1].motion = Find("RopeHang")?.motion;
                children[2].motion = Resolve("RopeSwing:1.0", "LedgeHang");
                tree.children = children;
                foreach (var c in children) if (c.motion != null) filled++;
            }
            return filled;
        }

        /// <summary>Swaps a rope motion slot (RopeGrab, RopeHang, RopeRelease, RopeReachAir, RopeCatch, RopeSwingBack, RopeSwingForward, RopeClimbDown, RopeClimbIdle, RopeClimbUp, RopeTopOut) for a real clip, keeping everything else.</summary>
        public static string SetRopeClip(string controllerPath, string slot, AnimationClip clip)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (controller == null) return "no controller at " + controllerPath;
            var sm = controller.layers[0].stateMachine;
            foreach (var cs in sm.states)
            {
                if (cs.state.name == slot) { cs.state.motion = clip; if (slot == "RopeHang") SyncSwingNeutral(sm, clip); EditorUtility.SetDirty(controller); AssetDatabase.SaveAssets(); return "set state " + slot; }
                if (cs.state.name == RopeClimbState && cs.state.motion is BlendTree cbt && (slot == "RopeClimbDown" || slot == "RopeClimbIdle" || slot == "RopeClimbUp"))
                {
                    var cch = cbt.children;
                    int idx = slot == "RopeClimbDown" ? 0 : slot == "RopeClimbIdle" ? 1 : 2;
                    cch[idx].motion = clip; cch[idx].timeScale = 1f;
                    cbt.children = cch;
                    EditorUtility.SetDirty(controller); AssetDatabase.SaveAssets();
                    return "set climb child " + slot;
                }
                if (cs.state.name == RopeSwingState && cs.state.motion is BlendTree bt && (slot == "RopeSwingBack" || slot == "RopeSwingForward"))
                {
                    var children = bt.children;
                    children[slot == "RopeSwingBack" ? 0 : 2].motion = clip;
                    bt.children = children;
                    EditorUtility.SetDirty(controller); AssetDatabase.SaveAssets();
                    return "set blend child " + slot;
                }
            }
            return "no slot named " + slot;
        }

        static void SyncSwingNeutral(AnimatorStateMachine sm, Motion clip)
        {
            foreach (var cs in sm.states)
                if (cs.state.name == RopeSwingState && cs.state.motion is BlendTree bt)
                {
                    var children = bt.children; children[1].motion = clip; bt.children = children;
                }
        }

        // Stage A only: the new states have no authored clip yet. They borrow an existing clip so the humanoid does not collapse to its
        // default pose (hips at the origin). Recomputed on every build, never kept, so the real clip replaces it as soon as the FBX exists.
        static readonly System.Collections.Generic.Dictionary<string, string> PlaceholderFor = new System.Collections.Generic.Dictionary<string, string>
        {
            { "JumpLeap", "JumpStart" }, { "FallLeap", "Fall" }, { "LedgeGrab", "Fall" }, { "LedgeHang", "Fall" }, { "ClimbUp", "Idle" }, { "Roll", "Land" }, { "LedgeShimmyLeft", "LedgeHang" }, { "LedgeShimmyRight", "LedgeHang" }, { "Vault", "Run" },
            { "WallRunLeft", "Run" }, { "WallRunRight", "Run" }, { "WallJumpLeft", "JumpLeap" }, { "WallJumpRight", "JumpLeap" }
        };
        public static bool UsePlaceholders = true;

        /// <summary>Fills empty motion slots from clips named Idle/Walk/Run/JumpStart/Fall/Land in Art/Animations/Adventurer_*.fbx.</summary>
        static int BindClipsByName(AnimatorController controller, BlendTree tree)
        {
            int bound = 0;
            AnimationClip Find(string name)
            {
                string path = $"Assets/_Game/Art/Animations/Adventurer_{name}.fbx";
                foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
                    if (o is AnimationClip c && c.name == name) return c;
                return null;
            }
            var children = tree.children;
            string[] treeNames = { "Idle", "WalkSlow", "Walk", "Run" };
            for (int i = 0; i < children.Length && i < treeNames.Length; i++)
            {
                if (children[i].motion != null) continue;
                var c = Find(treeNames[i]);
                if (c != null) { children[i].motion = c; bound++; }
            }
            tree.children = children;
            foreach (var cs in controller.layers[0].stateMachine.states)
            {
                if (cs.state.motion != null) continue;
                var c = Find(cs.state.name); // Idle, JumpStart, JumpLeap, Fall, FallLeap, Land, Roll, LedgeGrab, LedgeHang, ClimbUp
                if (c == null && UsePlaceholders && PlaceholderFor.TryGetValue(cs.state.name, out var borrow)) c = Find(borrow);
                if (c != null) { cs.state.motion = c; bound++; }
            }
            return bound;
        }

        static Motion Pick(System.Collections.Generic.Dictionary<string, Motion> kept, string key) =>
            kept.TryGetValue(key, out var m) ? m : null;

        static AnimatorStateTransition Transition(AnimatorState from, AnimatorState to, bool exitTime, float exitAt, float duration,
            params (string param, AnimatorConditionMode mode, float threshold)[] conditions)
        {
            var t = from.AddTransition(to);
            t.hasExitTime = exitTime;
            t.exitTime = exitAt;
            t.hasFixedDuration = true;
            t.duration = duration;
            t.interruptionSource = TransitionInterruptionSource.None;
            t.canTransitionToSelf = false;
            foreach (var c in conditions) t.AddCondition(c.mode, c.threshold, c.param);
            return t;
        }
    }
}
