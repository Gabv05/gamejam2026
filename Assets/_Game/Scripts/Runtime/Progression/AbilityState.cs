using System;
using UnityEngine;

namespace GameJam
{
    /// <summary>Abilities the temples hand out, in story order (JAM-080).</summary>
    public enum Ability { Knife = 0, Rope = 1, WallRun = 2, Golem = 3 }

    /// <summary>
    /// Shared contract for ability gating (JAM-080). Everything is unlocked unless a scene object
    /// (GameProgression) locks abilities at start, so test scenes keep working with no setup.
    /// Unlocks live for the whole run: checkpoint respawns and "Restart from checkpoint" keep them.
    /// </summary>
    public static class AbilityState
    {
        const int All = (1 << 4) - 1;
        static int unlocked = All;

        /// <summary>Raised once per ability when it becomes available during play.</summary>
        public static event Action<Ability> Unlocked;

        public static bool Has(Ability ability) => (unlocked & (1 << (int)ability)) != 0;

        /// <summary>Grants an ability. Returns false when it was already available.</summary>
        public static bool Unlock(Ability ability)
        {
            if (Has(ability)) return false;
            unlocked |= 1 << (int)ability;
            Unlocked?.Invoke(ability);
            return true;
        }

        /// <summary>Scene start: sets exactly which abilities are available. No event is raised.</summary>
        public static void SetStartingAbilities(bool knife, bool rope, bool wallRun, bool golem)
        {
            unlocked = (knife ? 1 : 0) | (rope ? 2 : 0) | (wallRun ? 4 : 0) | (golem ? 8 : 0);
        }

        public static void UnlockAll() => unlocked = All;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            unlocked = All;
            Unlocked = null;
        }
    }
}
