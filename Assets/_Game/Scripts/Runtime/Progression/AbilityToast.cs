using UnityEngine;
using UnityEngine.UI;

namespace GameJam
{
    /// <summary>
    /// JAM-080 small on-screen message ("Knife unlocked. Left Mouse to slash") for about 4 s. Own prefab and canvas (Prefabs/UI/AbilityToast.prefab), independent
    /// of GameUI. <see cref="Show"/> creates the single instance on demand from the prefab and reuses it; a new message replaces the current one.
    /// Uses unscaled time so it also fades while the game is paused. {Action} tokens are resolved by <see cref="InputHints"/> by the caller.
    /// </summary>
    public sealed class AbilityToast : MonoBehaviour
    {
        [SerializeField] CanvasGroup group;
        [SerializeField] Text label;
        [SerializeField, Min(0.5f)] float holdSeconds = 4f;
        [SerializeField, Min(0.05f)] float fadeSeconds = 0.35f;

        static AbilityToast instance;
        float timer;
        bool showing;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => instance = null;

        /// <summary>Shows <paramref name="message"/> (already resolved text). Returns false when no prefab or instance is available.</summary>
        public static bool Show(AbilityToast prefab, string message)
        {
            if (instance == null)
            {
                if (prefab == null) return false;
                instance = Instantiate(prefab);
                instance.name = "AbilityToast";
            }
            instance.Display(message);
            return true;
        }

        void Awake()
        {
            if (instance == null) instance = this;
            if (group != null) group.alpha = 0f;
        }

        void OnDestroy() { if (instance == this) instance = null; }

        void Display(string message)
        {
            if (label != null) label.text = message;
            timer = holdSeconds + fadeSeconds;
            showing = true;
        }

        void Update()
        {
            if (group == null) return;
            float dt = Time.unscaledDeltaTime;
            if (showing)
            {
                timer -= dt;
                if (timer <= 0f) showing = false;
            }
            float target = showing && timer > fadeSeconds ? 1f : 0f;
            // fade in over the same time, fade out over the last fadeSeconds
            group.alpha = Mathf.MoveTowards(group.alpha, target, dt / fadeSeconds);
        }
    }
}
