using UnityEngine;
using UnityEngine.InputSystem;

namespace GameJam
{
    /// <summary>
    /// JAM-082 summon spot (rune circle). While the player stands inside the circle: without the Golem ability (AbilityState) a hint says the stones do not answer;
    /// with it, "{Interact} Summon golem" is shown with the live key name and pressing Interact (E / gamepad North, action "Interact" of the player's input asset) starts the sequence.
    /// Distance based, not trigger based, so teleports, respawns and disabled players cannot leave a stale "inside" flag. After the sequence starts the point goes quiet.
    /// </summary>
    public sealed class GolemSummonPoint : MonoBehaviour
    {
        [SerializeField] GolemBridgeSequence sequence;
        [Tooltip("Horizontal radius of the rune circle the player must stand in.")]
        [SerializeField, Min(0.5f)] float radius = 3.5f;
        [Tooltip("Vertical tolerance above/below this transform.")]
        [SerializeField, Min(0.5f)] float height = 3f;
        [SerializeField] string lockedHint = "The stones do not answer yet";
        [SerializeField] string readyHint = "{Interact} Summon golem";

        PlayerController player;
        float findTimer;
        bool hintShown;
        InputAction interact;
        GameUI ui;

        public bool PlayerInside { get; private set; }

        void OnDisable() => ClearHint();

        void Update()
        {
            if (sequence == null || sequence.IsStarted) { ClearHint(); return; }
            if (player == null)
            {
                findTimer -= Time.unscaledDeltaTime;
                if (findTimer > 0f) return;
                findTimer = 0.5f;
                player = FindFirstObjectByType<PlayerController>();
                if (player == null) return;
            }
            Vector3 d = player.transform.position - transform.position;
            float horizontal = new Vector2(d.x, d.z).magnitude;
            PlayerInside = horizontal <= radius && Mathf.Abs(d.y) <= height;
            if (!PlayerInside || Time.timeScale <= 0f) { ClearHint(); return; }

            bool unlocked = AbilityState.Has(Ability.Golem);
            ShowHint(unlocked ? readyHint : lockedHint);
            if (unlocked && InteractPressed()) { sequence.StartSequence(); ClearHint(); }
        }

        bool InteractPressed()
        {
            if (interact == null)
            {
                InputActionAsset asset = InputHints.AssetFor(player);
                interact = asset != null ? asset.FindAction("Interact", false) : null;
                if (interact != null && !interact.enabled) interact.Enable();
            }
            if (interact != null) return interact.WasPressedThisFrame();
            Keyboard k = Keyboard.current; Gamepad g = Gamepad.current; // fallback if the asset has no Interact action
            return (k != null && k.eKey.wasPressedThisFrame) || (g != null && g.buttonNorth.wasPressedThisFrame);
        }

        void ShowHint(string text)
        {
            if (ui == null) ui = GameUI.Current;
            if (ui == null) return;
            ui.SetContextHint(this, text);
            hintShown = true;
        }

        void ClearHint()
        {
            if (!hintShown) return;
            hintShown = false;
            if (GameUI.Current != null) GameUI.Current.ClearContextHint(this);
            ui = null;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.6f, 0.1f);
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}
