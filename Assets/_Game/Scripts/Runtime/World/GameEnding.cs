using UnityEngine;
using UnityEngine.Events;

namespace GameJam
{
    /// <summary>
    /// JAM-082 ending trigger. When the player enters, GameUI shows the "You escaped the valley" panel (input locked like the pause menu, cursor freed).
    /// Fires once per scene load. Needs a trigger collider (Reset adds a box). Works without a GameUI only as a logged warning.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GameEnding : MonoBehaviour
    {
        public UnityEvent Reached = new UnityEvent();
        public bool HasTriggered { get; private set; }

        void Reset()
        {
            var box = GetComponent<BoxCollider>();
            if (box == null) box = gameObject.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(8f, 8f, 8f);
            box.center = new Vector3(0f, 4f, 0f);
        }

        void OnTriggerEnter(Collider other)
        {
            if (HasTriggered || other.GetComponentInParent<PlayerController>() == null) return;
            Trigger();
        }

        /// <summary>Shows the ending (also callable from a UnityEvent or Timeline).</summary>
        public void Trigger()
        {
            if (HasTriggered) return;
            HasTriggered = true;
            Reached.Invoke();
            GameUI ui = GameUI.Current != null ? GameUI.Current : FindFirstObjectByType<GameUI>();
            if (ui != null) ui.ShowEnding();
            else Debug.LogWarning("GameEnding: no GameUI in the scene, cannot show the ending screen.", this);
        }
    }
}
