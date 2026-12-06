using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// JAM-080 ability shrine trigger. When the player enters the trigger volume the serialized <see cref="ability"/> is unlocked (once), a cue plays, the glow
    /// goes out and a toast shows for about 4 s. Entering again does nothing. The unlock lives in <see cref="AbilityState"/> (static), so respawns keep it.
    /// A shrine whose ability is already available at Start (a scene without GameProgression, or unlocked elsewhere) starts dark and never fires.
    /// Spec and placement: Docs/Mechanics/Abilities.md.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AbilityUnlock : MonoBehaviour
    {
        [SerializeField] Ability ability = Ability.Knife;
        [Tooltip("Toast text. {Action} tokens show the real binding (InputHints). Empty = the default line for the ability.")]
        [SerializeField, TextArea] string message = "";
        [Tooltip("Seconds-long message prefab (Prefabs/UI/AbilityToast.prefab). Empty = no toast.")]
        [SerializeField] AbilityToast toastPrefab;
        [Tooltip("Hidden once the ability is unlocked (glow mesh and light).")]
        [SerializeField] GameObject glow;
        [Tooltip("Existing cue played on unlock, 2D. Empty = silent.")]
        [SerializeField] SoundCue unlockCue;
        [SerializeField] AudioSource audioSource;
        [Header("Model glow (optional)")]
        [Tooltip("Renderer whose emissive material slot is dimmed (per-renderer property block, the shared material is not changed) when the ability is unlocked.")]
        [SerializeField] Renderer emissionRenderer;
        [SerializeField, Min(0)] int emissionMaterialIndex = 1;

        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        MaterialPropertyBlock block;

        public Ability Ability => ability;

        void OnEnable()
        {
            AbilityState.Unlocked += OnUnlocked;
            Refresh();
        }

        void OnDisable() => AbilityState.Unlocked -= OnUnlocked;

        void Start() => Refresh(); // GameProgression (Awake) has set the starting state by now

        void OnUnlocked(Ability a) { if (a == ability) Refresh(); }

        void Refresh()
        {
            bool lit = !AbilityState.Has(ability);
            if (glow != null) glow.SetActive(lit);
            if (emissionRenderer != null && emissionMaterialIndex < emissionRenderer.sharedMaterials.Length)
            {
                if (block == null) block = new MaterialPropertyBlock();
                emissionRenderer.GetPropertyBlock(block, emissionMaterialIndex);
                if (lit) block.Clear(); else block.SetColor(EmissionId, Color.black);
                emissionRenderer.SetPropertyBlock(block, emissionMaterialIndex);
            }
        }

        void OnTriggerEnter(Collider other)
        {
            PlayerController player = other.GetComponentInParent<PlayerController>();
            if (player == null) return;
            Activate(player);
        }

        /// <summary>Unlocks the ability for <paramref name="player"/> (also callable from tests). Does nothing when it is already unlocked.</summary>
        public bool Activate(PlayerController player)
        {
            if (!AbilityState.Unlock(ability)) return false;   // fires Unlocked, which hides the glow
            PlayCue();
            if (toastPrefab != null)
            {
                string text = string.IsNullOrEmpty(message) ? DefaultMessage(ability) : message;
                AbilityToast.Show(toastPrefab, InputHints.Resolve(text, InputHints.AssetFor(player)));
            }
            return true;
        }

        void PlayCue()
        {
            if (unlockCue == null || audioSource == null) return;
            AudioClip clip = unlockCue.Pick();
            if (clip == null) return;
            audioSource.outputAudioMixerGroup = unlockCue.group;
            audioSource.spatialBlend = 0f;
            audioSource.pitch = Random.Range(Mathf.Min(unlockCue.pitch.x, unlockCue.pitch.y), Mathf.Max(unlockCue.pitch.x, unlockCue.pitch.y));
            audioSource.PlayOneShot(clip, unlockCue.RandomVolume());
        }

        public static string DefaultMessage(Ability a)
        {
            switch (a)
            {
                case Ability.Knife: return "Knife unlocked. {Attack} to slash";
                case Ability.Rope: return "Rope swinging unlocked. {Jump} near a rope to grab it";
                case Ability.WallRun: return "Wall running unlocked. Jump at a wall at speed";
                case Ability.Golem: return "Golem summoning unlocked";
                default: return a + " unlocked";
            }
        }
    }
}
