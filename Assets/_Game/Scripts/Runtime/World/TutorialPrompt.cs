using System;
using UnityEngine;

namespace GameJam
{
    /// <summary>What the player must do to dismiss a <see cref="TutorialPrompt"/>.</summary>
    public enum TutorialComplete { None, Jumped, Vaulted, LedgeGrabbed, Shimmied, ClimbedUp, RopeGrabbed, WallRan, KnifeSwung, Rolled }

    /// <summary>
    /// Trigger zone that asks the UI (TutorialPromptPanel) to show a hint while the player stands inside it.
    /// {Jump}, {Sprint}, {Aim}, {Interact}, {Attack}, {Crouch}... in the message become the current binding display string (keyboard or gamepad by last device).
    /// The prompt hides when the player leaves, or earlier when <see cref="completeWhen"/> happens; it never hides before <see cref="minDisplay"/> seconds.
    /// With <see cref="showOnce"/> it will not show again after it has been shown and dismissed. Reset adds a trigger BoxCollider.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TutorialPrompt : MonoBehaviour
    {
        [Tooltip("Optional heading, shown above the message.")]
        [SerializeField] string title = "";
        [TextArea(2, 4)]
        [Tooltip("Text with {Action} tokens, for example: Hold {Sprint} and press {Jump} to leap the gap.")]
        [SerializeField] string message = "Press {Jump} to jump.";
        [Tooltip("Show the prompt only the first time (after it was shown and dismissed).")]
        [SerializeField] bool showOnce = true;
        [Tooltip("Seconds the prompt stays up at least, even if the move is done at once or she walks out.")]
        [SerializeField, Min(0f)] float minDisplay = 2f;
        [Tooltip("Hide as soon as the player performs this move (None: only when she leaves the zone).")]
        [SerializeField] TutorialComplete completeWhen = TutorialComplete.None;

        /// <summary>A prompt became visible / was dismissed (the presenter listens). No instance state is static except these.</summary>
        public static event Action<TutorialPrompt> Shown;
        public static event Action<TutorialPrompt> Dismissed;
        /// <summary>The prompt currently on screen, if any.</summary>
        public static TutorialPrompt Current { get; private set; }

        public string Title => title;
        public string Message => message;
        public PlayerController Player { get; private set; }
        public bool HasBeenShown { get; private set; }
        public bool IsShowing => Current == this;

        float shownAt;
        bool inside, done;
        PlayerLedgeClimb ledge;
        PlayerRopeSwing rope;
        PlayerWallRun wallRun;
        PlayerMelee melee;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Shown = null; Dismissed = null; Current = null; }

        void Reset()
        {
            BoxCollider box = GetComponent<BoxCollider>();
            if (box == null) box = gameObject.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(6f, 3f, 6f);
        }

        void OnDisable() { if (IsShowing) Dismiss(true); Unhook(); inside = false; }

        void OnTriggerEnter(Collider other)
        {
            PlayerController p = other.GetComponentInParent<PlayerController>();
            if (p == null || inside) return;
            inside = true;
            if (showOnce && HasBeenShown) return;
            Show(p);
        }

        void OnTriggerExit(Collider other)
        {
            PlayerController p = other.GetComponentInParent<PlayerController>();
            if (p == null || p != Player && Player != null) return;
            inside = false;
        }

        void Show(PlayerController p)
        {
            if (Current != null && Current != this) Current.Dismiss(true);
            Unhook();
            Player = p;
            done = false;
            HasBeenShown = true;
            shownAt = Time.unscaledTime;
            Current = this;
            Hook(p);
            Shown?.Invoke(this);
        }

        void Update()
        {
            if (!IsShowing) return;
            if (completeWhen == TutorialComplete.Shimmied && ledge != null && ledge.IsShimmying) done = true;
            if (Player != null && !Player.isActiveAndEnabled) { Dismiss(false); return; }
            bool leave = !inside && completeWhen == TutorialComplete.None;
            if ((done || leave || !inside && done) && Time.unscaledTime - shownAt >= minDisplay) Dismiss(false);
            else if (!inside && Time.unscaledTime - shownAt >= minDisplay + 6f) Dismiss(false); // she walked away from an unfinished move
        }

        void Dismiss(bool immediate)
        {
            if (!IsShowing) return;
            Current = null;
            Unhook();
            Dismissed?.Invoke(this);
        }

        // ---- completion hooks ------------------------------------------------------------------

        void Hook(PlayerController p)
        {
            switch (completeWhen)
            {
                case TutorialComplete.Jumped: p.Jumped += Done; break;
                case TutorialComplete.Vaulted: p.VaultStarted += Done; break;
                case TutorialComplete.LedgeGrabbed: p.GrabbedLedge += DoneV; break;
                case TutorialComplete.ClimbedUp: p.ClimbedUp += Done; break;
                case TutorialComplete.Rolled: p.RollStarted += DoneF; break;
                case TutorialComplete.Shimmied: ledge = p.GetComponentInChildren<PlayerLedgeClimb>(); break;
                case TutorialComplete.RopeGrabbed: rope = p.GetComponentInChildren<PlayerRopeSwing>(); if (rope != null) rope.RopeGrabbed += DoneR; break;
                case TutorialComplete.WallRan: wallRun = p.GetComponentInChildren<PlayerWallRun>(); if (wallRun != null) wallRun.WallRunStarted += DoneI; break;
                case TutorialComplete.KnifeSwung: melee = p.GetComponentInChildren<PlayerMelee>(); if (melee != null) melee.SwingStarted += DoneM; break;
            }
        }

        void Unhook()
        {
            PlayerController p = Player;
            if (p != null)
            {
                p.Jumped -= Done; p.VaultStarted -= Done; p.GrabbedLedge -= DoneV; p.ClimbedUp -= Done; p.RollStarted -= DoneF;
            }
            if (rope != null) rope.RopeGrabbed -= DoneR;
            if (wallRun != null) wallRun.WallRunStarted -= DoneI;
            if (melee != null) melee.SwingStarted -= DoneM;
            ledge = null; rope = null; wallRun = null; melee = null;
        }

        void Done() => done = true;
        void DoneV(Vector3 _) => done = true;
        void DoneF(float _) => done = true;
        void DoneR(RopeAnchor _) => done = true;
        void DoneI(int _) => done = true;
        void DoneM(MeleeSwing _) => done = true;
    }
}
