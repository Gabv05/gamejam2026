using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace GameJam.Editor
{
    /// <summary>
    /// JAM-020: import settings for the modeller's Canopy Scout clips (Assets/_Game/Art/Animations/CanopyScout/CanopyScout_*.fbx, skeleton-only,
    /// authored on the CanopyScoutV2 skeleton). Sets Humanoid, the avatar source, one renamed clip per file ("Idle", "Walk", ... so the driver finds
    /// "Roll" by name) and the loop / root-transform flags. Only the .meta import settings change; the FBX files are never edited.
    /// Re-runnable: a second run changes nothing. Add a batch by appending to <see cref="Clips"/>.
    /// </summary>
    public static class CanopyScoutClipImporter
    {
        public const string Folder = "Assets/_Game/Art/Animations/CanopyScout/";
        public const string RetargetAvatarPath = "Assets/_Game/Art/Animations/Avatars/CanopyScoutV2Retarget.asset";

        /// <summary>TurnInPlace (JAM-047/048): one-shot whose root YAW is kept (lockRootRotation false, Body Orientation) so PlayerAnimatorDriver can read Animator.deltaRotation;
        /// Y (Original) and XZ (Centre of Mass) are baked, net translation is 0.</summary>
        public enum Kind { Loop, OneShotRootMotion, OneShotInPlace, RootMotionFull, TurnInPlace,
            /// <summary>JAM-050/051 combat-stance strafe: loops (Loop Time + Loop Pose), root rotation baked (Original), Y baked (Original), XZ NOT baked (Centre of Mass): the clip's travel is its authored speed.</summary>
            LoopRootMotion,
            /// <summary>JAM-059/060 rope climb up and down: loops, rotation and XZ baked (in place on the rope), Y NOT baked (the clip's hip rise stays as the climb), all three Based Upon Original.</summary>
            LoopRootY,
            /// <summary>JAM-059/060 rope top out: one shot, rotation baked, Y and XZ both left in the clip (root delta up 1.927 m, forward 0.682 m, unscaled); Original everywhere. PlayerRopeSwing moves the body itself, so the root motion is not applied.</summary>
            OneShotRootAll }

        // clip role (also the FBX suffix and the imported clip name), kind. Batch 1 only; later batches append here.
        public static readonly (string name, Kind kind)[] Clips =
        {
            ("Idle", Kind.Loop), ("Walk", Kind.Loop), ("WalkSlow", Kind.Loop), ("Run", Kind.Loop), ("Roll", Kind.OneShotRootMotion),
            // JAM-022 rope clips (in place, no root motion)
            ("RopeGrab", Kind.OneShotInPlace), ("RopeHang", Kind.Loop), ("RopeSwingForward", Kind.Loop), ("RopeSwingBack", Kind.Loop),
            ("RopeRelease", Kind.OneShotInPlace), ("RopeReachAir", Kind.Loop), ("RopeCatch", Kind.OneShotInPlace),
            // JAM-059/060 rope climbing (in place; the grip slides along the rope under script control, and PlayerRopeSwing moves her over the ledge for the top out)
            ("RopeClimbIdle", Kind.Loop), ("RopeClimbUp", Kind.LoopRootY), ("RopeClimbDown", Kind.LoopRootY), ("RopeClimbTopOut", Kind.OneShotRootAll),
            // JAM-019 Batch 2 (in place; hip rise stays in the clip, Y baked so the scripted jump does not add it twice)
            ("JumpStart", Kind.OneShotInPlace), ("JumpLeap", Kind.OneShotInPlace), ("Fall", Kind.Loop), ("FallLeap", Kind.Loop), ("Land", Kind.OneShotInPlace),
            // JAM-019 Batch 3 (ledge set; ClimbUp keeps XZ and Y root motion for PlayerLedgeClimb)
            ("LedgeGrab", Kind.OneShotInPlace), ("LedgeHang", Kind.Loop), ("LedgeShimmyLeft", Kind.Loop), ("LedgeShimmyRight", Kind.Loop),
            ("ClimbUp", Kind.RootMotionFull), ("LedgeDrop", Kind.OneShotInPlace),
            // JAM-029 edge catch: in place, one shot, 180 degree turn baked into the pose; its last frame equals LedgeHang f0 (see OriginalOrientation)
            ("LedgeCatchTurn", Kind.OneShotInPlace),
            // JAM-019 Batch 4 (vault keeps XZ and Y root motion for PlayerVault)
            ("Vault", Kind.RootMotionFull),
            // JAM-028 wall run (in place; same Humanoid + retarget-limit settings, Loop Pose on the loops; rotation, Y (Original) and XZ (Centre of Mass) baked)
            ("WallRunLeft", Kind.Loop), ("WallRunRight", Kind.Loop), ("WallJumpLeft", Kind.OneShotInPlace), ("WallJumpRight", Kind.OneShotInPlace),
            // JAM-033 knife melee (in place; played through the UpperBody mask, so root/legs never matter). KnifeGrip loops on the Grip layer (right-hand fingers).
            ("KnifeGrip", Kind.Loop),
            ("KnifeSlash1", Kind.OneShotInPlace), ("KnifeSlash2", Kind.OneShotInPlace), ("KnifeSlash3", Kind.OneShotInPlace),
            ("KnifeAirSlash1", Kind.OneShotInPlace), ("KnifeAirSlash2", Kind.OneShotInPlace), ("KnifeAirSlash3", Kind.OneShotInPlace),
            // JAM-047/048 turn in place (0.7 / 0.9 / 1.1 s one-shots; the yaw is root rotation, applied by PlayerAnimatorDriver.OnAnimatorMove)
            ("TurnL45", Kind.TurnInPlace), ("TurnR45", Kind.TurnInPlace), ("TurnL90", Kind.TurnInPlace), ("TurnR90", Kind.TurnInPlace), ("TurnL180", Kind.TurnInPlace), ("TurnR180", Kind.TurnInPlace),
            // JAM-049/051 hit reactions (in place; Y baked, impact at f2) and the knockback / deaths (rotation and Y baked, XZ kept as root motion for PlayerHealth's Staggered / Dead modes)
            ("HitFront", Kind.OneShotInPlace), ("HitBack", Kind.OneShotInPlace), ("HitLeft", Kind.OneShotInPlace), ("HitRight", Kind.OneShotInPlace),
            ("HitHeavy", Kind.OneShotRootMotion), ("DeathForward", Kind.OneShotRootMotion), ("DeathBackward", Kind.OneShotRootMotion),
            // JAM-050/051 combat-stance strafe: idle loops in place; the 16 moving clips loop with XZ root motion (walk 1.5 m/s 0.8 s, run 4.0 m/s 0.667 s; left foot plants at 0.0, right at 0.5)
            ("StrafeIdle", Kind.Loop),
            ("StrafeWalkFwd", Kind.LoopRootMotion), ("StrafeWalkFwdL", Kind.LoopRootMotion), ("StrafeWalkLeft", Kind.LoopRootMotion), ("StrafeWalkBackL", Kind.LoopRootMotion),
            ("StrafeWalkBack", Kind.LoopRootMotion), ("StrafeWalkBackR", Kind.LoopRootMotion), ("StrafeWalkRight", Kind.LoopRootMotion), ("StrafeWalkFwdR", Kind.LoopRootMotion),
            ("StrafeRunFwd", Kind.LoopRootMotion), ("StrafeRunFwdL", Kind.LoopRootMotion), ("StrafeRunLeft", Kind.LoopRootMotion), ("StrafeRunBackL", Kind.LoopRootMotion),
            ("StrafeRunBack", Kind.LoopRootMotion), ("StrafeRunBackR", Kind.LoopRootMotion), ("StrafeRunRight", Kind.LoopRootMotion), ("StrafeRunFwdR", Kind.LoopRootMotion)
        };

        public static readonly string[] StrafeRoles =
        {
            "StrafeIdle",
            "StrafeWalkFwd", "StrafeWalkFwdL", "StrafeWalkLeft", "StrafeWalkBackL", "StrafeWalkBack", "StrafeWalkBackR", "StrafeWalkRight", "StrafeWalkFwdR",
            "StrafeRunFwd", "StrafeRunFwdL", "StrafeRunLeft", "StrafeRunBackL", "StrafeRunBack", "StrafeRunBackR", "StrafeRunRight", "StrafeRunFwdR"
        };

        /// <summary>The seven JAM-049 roles. Their import settings were applied by the modeller; <see cref="ApplyHitDeathMenu"/> re-applies them (a no-op when nothing changed).</summary>
        public static readonly string[] HitDeathRoles = { "HitFront", "HitBack", "HitLeft", "HitRight", "HitHeavy", "DeathForward", "DeathBackward" };

        // Clips whose authored yaw and XZ are kept (Based Upon: Original): Body Orientation would end the baked turn facing away from the wall.
        public static readonly string[] OriginalOrientation = { "LedgeCatchTurn", "RopeClimbIdle", "RopeClimbUp", "RopeClimbDown", "RopeClimbTopOut" };

        /// <summary>JAM-060 rope climb clips: the modeller set their import flags in the .meta files. <see cref="Apply"/> only compares and (when a flag differs) rewrites the clip flags for these; avatar and human description are left alone, so a re-run is byte-identical.</summary>
        public static readonly string[] RopeClimbRoles = { "RopeClimbIdle", "RopeClimbUp", "RopeClimbDown", "RopeClimbTopOut" };

        [MenuItem("GameJam/Player/Import CanopyScout Rope Climb Clips only (flags check)")]
        public static void ApplyRopeClimbMenu() => Debug.Log(Apply(true, null, RopeClimbRoles));

        static void SetClipFlags(ref ModelImporterClipAnimation clip, string role, Kind kind)
        {
            bool loop = kind == Kind.Loop || kind == Kind.LoopRootMotion || kind == Kind.LoopRootY;
            clip.loopTime = loop;
            clip.loop = loop;
            clip.loopPose = loop;
            clip.wrapMode = loop ? WrapMode.Loop : WrapMode.Once;
            clip.lockRootRotation = kind != Kind.TurnInPlace;
            clip.keepOriginalOrientation = System.Array.IndexOf(OriginalOrientation, role) >= 0 || kind == Kind.LoopRootMotion;
            clip.lockRootHeightY = kind != Kind.RootMotionFull && kind != Kind.LoopRootY && kind != Kind.OneShotRootAll;
            clip.keepOriginalPositionY = true;
            clip.lockRootPositionXZ = kind != Kind.OneShotRootMotion && kind != Kind.RootMotionFull && kind != Kind.LoopRootMotion && kind != Kind.OneShotRootAll;
            clip.keepOriginalPositionXZ = System.Array.IndexOf(OriginalOrientation, role) >= 0;
            clip.heightFromFeet = false;
            clip.cycleOffset = 0f;
        }

        static bool SameFlags(ModelImporterClipAnimation a, ModelImporterClipAnimation b) =>
            a.loopTime == b.loopTime && a.loop == b.loop && a.loopPose == b.loopPose && a.wrapMode == b.wrapMode && a.lockRootRotation == b.lockRootRotation
            && a.keepOriginalOrientation == b.keepOriginalOrientation && a.lockRootHeightY == b.lockRootHeightY && a.keepOriginalPositionY == b.keepOriginalPositionY
            && a.lockRootPositionXZ == b.lockRootPositionXZ && a.keepOriginalPositionXZ == b.keepOriginalPositionXZ && a.heightFromFeet == b.heightFromFeet
            && Mathf.Approximately(a.cycleOffset, b.cycleOffset) && a.name == b.name;

        static string ApplyFlagsOnly(string role, Kind kind)
        {
            var imp = AssetImporter.GetAtPath(FbxPath(role)) as ModelImporter;
            if (imp == null) return $"{role}: no importer";
            var existing = imp.clipAnimations;
            if (existing.Length != 1) return $"{role}: expected 1 authored clip, found {existing.Length}; left alone";
            var want = existing[0];
            want.name = role;
            SetClipFlags(ref want, role, kind);
            if (SameFlags(existing[0], want)) return $"{role}: {kind} flags already match (not touched)";
            imp.clipAnimations = new[] { want };
            imp.SaveAndReimport();
            return $"{role}: {kind} flags rewritten";
        }

        public static string FbxPath(string role) => Folder + "CanopyScout_" + role + ".fbx";

        [MenuItem("GameJam/Player/Import CanopyScout Clips (retarget muscle limits)")]
        public static void ApplyMenu() => Debug.Log(Apply(true));

        /// <summary>
        /// retargetLimits true: each file keeps its own avatar (Copy From Other cannot be used: the skeleton-only hierarchy differs from the model's), but the
        /// avatar's muscle limits, twist and stretch values are copied from the Adventurer description exactly as PlayerVisualSwap.BuildRetargetAvatar does.
        /// The clips are then in the same muscle space as the Animator's CanopyScoutV2Retarget avatar, so the authored pose round-trips.
        /// With false the file's default limits are kept (a pose only round-trips on the model's own avatar).
        /// </summary>
        [MenuItem("GameJam/Player/Import CanopyScout Turn-In-Place Clips only")]
        public static void ApplyTurnMenu() => Debug.Log(Apply(true, Kind.TurnInPlace));

        [MenuItem("GameJam/Player/Import CanopyScout Hit + Death Clips only")]
        public static void ApplyHitDeathMenu() => Debug.Log(Apply(true, null, HitDeathRoles));

        [MenuItem("GameJam/Player/Import CanopyScout Strafe Clips only")]
        public static void ApplyStrafeMenu() => Debug.Log(Apply(true, null, StrafeRoles));

        public static string Apply(bool retargetLimits, Kind? only = null, string[] onlyRoles = null)
        {
            bool copyRetargetAvatar = false;
            var modelDesc = ((ModelImporter)AssetImporter.GetAtPath("Assets/_Game/Art/Models/CanopyScoutV2/CanopyScoutV2.fbx")).humanDescription;
            var adv = retargetLimits ? ((ModelImporter)AssetImporter.GetAtPath(PlayerVisualSwap.Adventurer.modelPath)).humanDescription : default;
            Avatar avatar = null;
            var report = new System.Text.StringBuilder();
            foreach (var (role, kind) in Clips)
            {
                if (only.HasValue && kind != only.Value) continue;
                if (onlyRoles != null && System.Array.IndexOf(onlyRoles, role) < 0) continue;
                if (System.Array.IndexOf(RopeClimbRoles, role) >= 0) { report.AppendLine(ApplyFlagsOnly(role, kind)); continue; }
                var path = FbxPath(role);
                var imp = AssetImporter.GetAtPath(path) as ModelImporter;
                if (imp == null) { report.AppendLine($"{role}: no importer at {path}"); continue; }

                imp.animationType = ModelImporterAnimationType.Human;
                imp.importAnimation = true;
                imp.importBlendShapes = false;
                imp.importCameras = false;
                imp.importLights = false;
                imp.materialImportMode = ModelImporterMaterialImportMode.None;
                imp.animationCompression = ModelImporterAnimationCompression.Off; // exact authored curves: 30 fps clips are tiny
                if (copyRetargetAvatar) { imp.avatarSetup = ModelImporterAvatarSetup.CopyFromOther; imp.sourceAvatar = avatar; }
                else { imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel; imp.sourceAvatar = null; }
                imp.SaveAndReimport(); // clip list and take names are only valid after the rig switch is imported
                if (retargetLimits)
                {
                    imp = AssetImporter.GetAtPath(path) as ModelImporter;
                    var hd = imp.humanDescription;
                    var human = hd.human;
                    for (int i = 0; i < human.Length; i++)
                        foreach (var a in adv.human)
                            if (a.humanName == human[i].humanName) { human[i].limit = a.limit; break; }
                    hd.human = human;
                    // The skeleton-only FBX stores its own rest pose (up to 40 degrees off at the knee). Muscle values are relative to the avatar's reference pose,
                    // so the clip is converted against the model's reference pose (same bone names), exactly like the Animator's retarget avatar.
                    var skel = hd.skeleton;
                    for (int i = 0; i < skel.Length; i++)
                        foreach (var m in modelDesc.skeleton)
                            if (m.name == skel[i].name) { skel[i].position = m.position; skel[i].rotation = m.rotation; skel[i].scale = m.scale; break; }
                    hd.skeleton = skel;
                    hd.upperLegTwist = adv.upperLegTwist; hd.lowerLegTwist = adv.lowerLegTwist; hd.upperArmTwist = adv.upperArmTwist; hd.lowerArmTwist = adv.lowerArmTwist;
                    hd.armStretch = adv.armStretch; hd.legStretch = adv.legStretch; hd.feetSpacing = adv.feetSpacing;
                    imp.humanDescription = hd;
                    imp.SaveAndReimport();
                }

                imp = AssetImporter.GetAtPath(path) as ModelImporter;
                var defaults = imp.defaultClipAnimations;
                if (defaults.Length == 0) { report.AppendLine($"{role}: no clips found after humanoid import"); continue; }
                var clip = defaults[0];
                clip.name = role;
                bool loop = kind == Kind.Loop || kind == Kind.LoopRootMotion || kind == Kind.LoopRootY;
                clip.loopTime = loop;
                clip.loop = loop;
                clip.loopPose = loop;        // Loop Pose: closes the seam if the authored first and last frames differ slightly
                clip.wrapMode = loop ? WrapMode.Loop : WrapMode.Once;
                // Root transform. Loops bake rotation, Y and XZ into the pose (in place, like the Adventurer loops).
                // The roll bakes rotation and Y only: XZ stays as root motion, which PlayerAnimatorDriver forwards to the controller.
                clip.lockRootRotation = kind != Kind.TurnInPlace; // turns keep the yaw as root rotation (read through Animator.deltaRotation)
                clip.keepOriginalOrientation = System.Array.IndexOf(OriginalOrientation, role) >= 0 || kind == Kind.LoopRootMotion;
                clip.lockRootHeightY = kind != Kind.RootMotionFull && kind != Kind.LoopRootY && kind != Kind.OneShotRootAll;
                clip.keepOriginalPositionY = true;
                clip.lockRootPositionXZ = kind != Kind.OneShotRootMotion && kind != Kind.RootMotionFull && kind != Kind.LoopRootMotion && kind != Kind.OneShotRootAll;
                clip.keepOriginalPositionXZ = System.Array.IndexOf(OriginalOrientation, role) >= 0; // the catch clip's XZ is authored against the root path (Original)
                clip.heightFromFeet = false;
                clip.cycleOffset = 0f;
                imp.clipAnimations = new[] { clip };
                imp.SaveAndReimport();
                report.AppendLine($"{role}: {kind} avatar=own{(retargetLimits ? " + retarget limits" : "")}");
            }
            AssetDatabase.SaveAssets();
            return report.ToString();
        }

        /// <summary>Returns the clip bound for a role: the leg-twist-clamped derived clip for roles in <see cref="TwistClamped"/>, otherwise the imported clip, or null.</summary>
        public static AnimationClip LoadClip(string role)
        {
            var fbx = LoadFbxClip(role);
            if (fbx != null && System.Array.IndexOf(TwistClamped, role) >= 0) return BuildTwistClamped(role, fbx) ?? fbx;
            if (fbx != null && System.Array.IndexOf(LegSmoothed, role) >= 0) return BuildLegSmoothed(role, fbx) ?? fbx;
            return fbx;
        }

        // JAM-032: CanopyScout_Vault.fbx swings both thighs over the box in 2-3 frames (Left Upper Leg In-Out 0.19 -> -0.74 over f5-f7, Right Upper Leg In-Out
        // 0.14 -> 1.04, i.e. past the muscle range). On the avatar that is 50-70 degrees per 30 fps frame at the hip and 0.3-0.5 m of knee travel: a leg spasm.
        // The runtime clip is a copy with every leg muscle clamped to [-1,1] and low-passed (1-2-1 passes, ends pinned) only until its largest frame-to-frame step
        // is LegMaxStep. Root motion, arm and spine curves are copied untouched. Roll's path (BuildTwistClamped) is not shared.
        public static readonly string[] LegSmoothed = { "Vault" };
        public const float LegMaxStep = 0.09f;
        public const int LegMaxPasses = 30;

        static bool IsLegMuscle(string n) => n.StartsWith("Left Upper Leg") || n.StartsWith("Right Upper Leg") || n.StartsWith("Left Lower Leg") || n.StartsWith("Right Lower Leg")
            || n.StartsWith("Left Foot") || n.StartsWith("Right Foot");

        // JAM-032 (arms): Right Arm Twist In-Out / Right Forearm Twist In-Out jump +-1.0 at f9 and back at f17 (a twist unwrap: the two cancel at the hand but the
        // arm corkscrews in one frame), and Left Hand In-Out / Down-Up reach 1.46 / 1.35 (outside the range) stepping 0.4-0.66 per frame while the palm plants.
        public const float ArmMaxStep = 0.12f;
        static bool IsArmMuscle(string n) => System.Text.RegularExpressions.Regex.IsMatch(n, "^(Left|Right) (Shoulder|Arm|Forearm|Hand) ");

        // Replaces a twist that jumps by more than UnwrapJump and jumps back later with a straight line between the clean keys either side.
        public const float UnwrapJump = 0.6f;
        static void Unwrap(float[] v)
        {
            int i = -1, j = -1;
            for (int k = 1; k < v.Length && j < 0; k++)
                if (Mathf.Abs(v[k] - v[k - 1]) > UnwrapJump) { if (i < 0) i = k; else j = k; }
            if (i < 0 || j < 0) return;
            float a = v[i - 1], b = v[j];
            for (int k = i; k < j; k++) v[k] = Mathf.Lerp(a, b, (k - i + 1f) / (j - i + 1f));
        }

        static float MaxStep(float[] v) { float m = 0f; for (int i = 1; i < v.Length; i++) m = Mathf.Max(m, Mathf.Abs(v[i] - v[i - 1])); return m; }

        public static AnimationClip BuildLegSmoothed(string role, AnimationClip source)
        {
            if (!AssetDatabase.IsValidFolder(DerivedFolder)) AssetDatabase.CreateFolder("Assets/_Game/Art/Animations/CanopyScout", "Derived");
            string path = DerivedFolder + "/" + role + ".anim";
            var copy = new AnimationClip { name = role, frameRate = source.frameRate };
            AnimationUtility.SetAnimationClipSettings(copy, AnimationUtility.GetAnimationClipSettings(source));
            AnimationUtility.SetAnimationEvents(copy, AnimationUtility.GetAnimationEvents(source));
            foreach (var b in AnimationUtility.GetCurveBindings(source))
            {
                var curve = AnimationUtility.GetEditorCurve(source, b);
                bool leg = IsLegMuscle(b.propertyName), arm = IsArmMuscle(b.propertyName);
                if (b.type != typeof(Animator) || !(leg || arm) || curve.length < 4) { AnimationUtility.SetEditorCurve(copy, b, curve); continue; }
                var keys = curve.keys;
                var v = new float[keys.Length];
                for (int i = 0; i < v.Length; i++) v[i] = Mathf.Clamp(keys[i].value, -1f, 1f);
                if (arm && b.propertyName.Contains("Twist")) Unwrap(v);
                float cap = arm ? ArmMaxStep : LegMaxStep;
                for (int pass = 0; pass < LegMaxPasses && MaxStep(v) > cap; pass++)
                {
                    var w = (float[])v.Clone();
                    for (int i = 1; i < v.Length - 1; i++) w[i] = 0.25f * v[i - 1] + 0.5f * v[i] + 0.25f * v[i + 1];
                    v = w;
                }
                for (int i = 0; i < keys.Length; i++) keys[i].value = v[i];
                curve.keys = keys;
                for (int i = 0; i < curve.length; i++)
                {
                    AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                    AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                }
                AnimationUtility.SetEditorCurve(copy, b, curve);
            }
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(copy, path);
            copy.name = role;
            EditorUtility.SetDirty(copy);
            AssetDatabase.SaveAssets();
            return copy;
        }

        public static AnimationClip LoadFbxClip(string role)
        {
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(FbxPath(role)))
                if (o is AnimationClip c && c.name == role) return c;
            return null;
        }

        // JAM-025: CanopyScout_Roll.fbx stores leg twist muscles far outside [-1,1] (Right Upper Leg Twist down to -2.94). Applied to the avatar the twist wraps past
        // 180 degrees inside two frames and the knee swivels 0.3-0.4 m around the hip-foot axis in one frame (a visible leg spasm in every roll). The runtime clip is
        // a copy with those twist curves clamped to the muscle range; the FBX is untouched and the copy is rebuilt from it on every controller build.
        public static readonly string[] TwistClamped = { "Roll" };
        public const int RepairFrom = 14, RepairTo = 20;
        public const string DerivedFolder = "Assets/_Game/Art/Animations/CanopyScout/Derived";

        public static AnimationClip BuildTwistClamped(string role, AnimationClip source)
        {
            if (!AssetDatabase.IsValidFolder(DerivedFolder)) AssetDatabase.CreateFolder("Assets/_Game/Art/Animations/CanopyScout", "Derived");
            string path = DerivedFolder + "/" + role + ".anim"; // file name = clip name, or Unity warns
            // A fresh clip, not Instantiate(source): edits to an instantiated imported humanoid clip do not reach its baked muscle data, so playback ignored them.
            var copy = new AnimationClip { name = role, frameRate = source.frameRate };
            AnimationUtility.SetAnimationClipSettings(copy, AnimationUtility.GetAnimationClipSettings(source));
            AnimationUtility.SetAnimationEvents(copy, AnimationUtility.GetAnimationEvents(source));
            int fixedKeys = 0;
            foreach (var b in AnimationUtility.GetCurveBindings(source))
            {
                string n = b.propertyName;
                var curve = AnimationUtility.GetEditorCurve(source, b);
                if (!(n.StartsWith("Left Upper Leg") || n.StartsWith("Right Upper Leg") || n.StartsWith("Left Lower Leg") || n.StartsWith("Right Lower Leg") || n.StartsWith("Left Foot") || n.StartsWith("Right Foot")) || curve.length <= RepairTo + 1) { AnimationUtility.SetEditorCurve(copy, b, curve); continue; }
                var keys = curve.keys;
                // Keys RepairFrom..RepairTo (30 fps) hold the unwrapped twist (-2.9 and never returning) and swing values bouncing 0.4 in a frame:
                // the thigh passes the twist/swing singularity of the source bake. Replace them with a straight line between the clean keys either side.
                float t0 = keys[RepairFrom - 1].time, t1 = keys[RepairTo + 1].time, v0 = keys[RepairFrom - 1].value, v1 = keys[RepairTo + 1].value;
                if (n.Contains("Twist")) // the right leg twist stays unwrapped at -2.9 / -2.0 to the end of the clip, the left spikes: twist is held at the neutral 0 from RepairFrom on
                    for (int i = RepairFrom; i < keys.Length; i++) { keys[i].value = 0f; fixedKeys++; }
                else
                    for (int i = RepairFrom; i <= RepairTo; i++) { keys[i].value = Mathf.Lerp(v0, v1, Mathf.InverseLerp(t0, t1, keys[i].time)); fixedKeys++; }
                curve.keys = keys;
                for (int i = 0; i < curve.length; i++)
                {
                    AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                    AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                }
                AnimationUtility.SetEditorCurve(copy, b, curve);
            }
            AssetDatabase.DeleteAsset(path); // recreated each build: only the controller references it, and CopySerialized onto an existing clip kept stale curves
            AssetDatabase.CreateAsset(copy, path);
            copy.name = role;
            EditorUtility.SetDirty(copy);
            AssetDatabase.SaveAssets();
            return copy;
        }
    }
}
