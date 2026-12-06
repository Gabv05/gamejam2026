using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// JAM-080 scene start flags for the ability gates. Place one in a scene that should lock abilities; a scene without it stays fully unlocked
    /// (CharacterTest, RopeDev). Defaults (Lewis, JAM-080): knife and golem locked, rope and wall run unlocked (the tutorial needs them). Tick or untick to change.
    /// Awake applies the flags with <see cref="AbilityState.SetStartingAbilities"/> (before any other script's Start). Unlocks during play live in the static
    /// <see cref="AbilityState"/>, so checkpoint respawns and "Restart from checkpoint" keep them. Spec: Docs/Mechanics/Abilities.md.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-1000)]
    public sealed class GameProgression : MonoBehaviour
    {
        [Header("Unlocked at the start of the game (default: rope and wall run available, knife and golem locked)")]
        [SerializeField] bool knife;
        [SerializeField] bool rope = true;
        [SerializeField] bool wallRun = true;
        [SerializeField] bool golem;

        void Awake() => Apply();

        /// <summary>Sets the ability state to exactly the ticked flags (no unlock event).</summary>
        public void Apply() => AbilityState.SetStartingAbilities(knife, rope, wallRun, golem);

        // Test helpers: right-click the component header in the Inspector (Play mode, or Edit mode to check the statics).
        [ContextMenu("Unlock all")]
        void UnlockAllNow()
        {
            foreach (Ability a in System.Enum.GetValues(typeof(Ability))) AbilityState.Unlock(a); // raises events so shrines and listeners update
        }

        [ContextMenu("Lock all")]
        void LockAllNow() => AbilityState.SetStartingAbilities(false, false, false, false);

        [ContextMenu("Apply start flags")]
        void ApplyNow() => Apply();
    }
}
