using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// JAM-033: puts the knife in the Player's right hand. Finds the hand bone (default "CC_Base_R_Hand", else the Humanoid right hand) on the active visual,
    /// parents a runtime "KnifeSocket" child with the socket transform and instantiates <see cref="knifePrefab"/> under it.
    ///
    /// TO USE YOUR OWN KNIFE: assign your model prefab to "Knife Prefab" below (inspector on Player.prefab, or the KnifeHolder field of the Player prefab).
    /// The prefab's own origin is the grip point and its +Y is the blade direction (the placeholder is built that way); if your model faces another way,
    /// wrap it in an empty parent prefab or tune "Socket Local Euler/Position". Optional child named "Tip" at the blade end feeds <see cref="Tip"/> for damage sweeps.
    /// Colliders on the knife are switched off at runtime (they would collide with the CharacterController).
    ///
    /// The socket exists at runtime only (nothing is saved into Player.prefab), so a PlayerVisualSwap, an Adventurer fallback or a model replaced in the prefab
    /// just works: the holder rebinds whenever its bone disappears. A missing hand bone is warned once and disables the component (no knife, no grip).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(60)]
    public sealed class KnifeHolder : MonoBehaviour
    {
        [Header("Knife (swap this for the real model)")]
        [Tooltip("Prefab instantiated under the socket. Origin = grip, +Y = blade. Empty = no knife (and no grip pose).")]
        [SerializeField] GameObject knifePrefab;

        [Header("Socket in the hand bone's local space (placeholder values until the modeller reports the real ones)")]
        [SerializeField] Vector3 socketLocalPosition = Vector3.zero;
        [SerializeField] Vector3 socketLocalEuler = Vector3.zero;
        [SerializeField] Vector3 socketLocalScale = Vector3.one;

        [Header("Hand bone")]
        [SerializeField] string handBoneName = "CC_Base_R_Hand";
        [Tooltip("When the bone is not found by name, use the Humanoid right hand of the model's Animator.")]
        [SerializeField] bool fallbackToHumanoidHand = true;

        [Header("Behaviour")]
        [Tooltip("Hide the knife (and drop the grip pose) while the hands are busy: ledge hang, climb, rope swing.")]
        [SerializeField] bool hideWhileHandsBusy = true;
        [Tooltip("Switch off every Collider on the knife instance.")]
        [SerializeField] bool stripColliders = true;

        [Header("Links (auto-found when empty)")]
        [SerializeField] PlayerController controller;

        Transform socket;
        Transform hand;
        GameObject knife;
        Transform tip;
        bool warned;
        float nextBindTime;

        /// <summary>The knife exists in the hand (it may be hidden by hideWhileHandsBusy).</summary>
        public bool IsEquipped => knife != null;
        /// <summary>The knife exists and is visible: the animator plays the right-hand grip only then.</summary>
        public bool IsGripping => knife != null && knife.activeSelf;
        public Transform Socket => socket;
        /// <summary>Blade end ("Tip" child of the knife prefab, else the socket). Null without a knife.</summary>
        public Transform Tip => knife != null ? (tip != null ? tip : socket) : null;
        public GameObject KnifePrefab => knifePrefab;

        void Reset()
        {
            controller = GetComponent<PlayerController>();
        }

        void OnEnable()
        {
            if (controller == null) controller = GetComponent<PlayerController>();
            warned = false;
            Bind();
        }

        void OnDisable() => Unbind();
        void OnDestroy() => Unbind(); // idempotent

        /// <summary>Replaces the knife at runtime (for example a pickup). Null removes it.</summary>
        public void SetKnifePrefab(GameObject prefab)
        {
            knifePrefab = prefab;
            if (isActiveAndEnabled) { Unbind(); Bind(); }
        }

        void Update()
        {
            // The hand bone is gone (visual swapped or rebuilt): bind again, at most twice a second.
            if (hand == null && Time.unscaledTime >= nextBindTime)
            {
                nextBindTime = Time.unscaledTime + 0.5f;
                Unbind();
                Bind();
            }
        }

        void LateUpdate()
        {
            if (knife == null) return;
            // JAM-080: hidden until the knife ability is unlocked (the grip pose follows IsGripping).
            bool busy = !AbilityState.Has(Ability.Knife) || (hideWhileHandsBusy && controller != null && (controller.IsHanging || controller.IsClimbing || controller.IsRopeSwinging));
            if (knife.activeSelf == busy) knife.SetActive(!busy);
        }

        void Bind()
        {
            if (hand != null) return;
            Transform root = FindVisualRoot(out Animator animator);
            hand = root != null ? FindDeep(root, handBoneName) : null;
            if (hand == null && fallbackToHumanoidHand && animator != null && animator.isHuman)
                hand = animator.GetBoneTransform(HumanBodyBones.RightHand);

            if (hand == null)
            {
                if (!warned)
                {
                    warned = true;
                    Debug.LogWarning($"{nameof(KnifeHolder)} on '{name}': hand bone '{handBoneName}' not found under the visual; the knife is disabled. " +
                                     "Check the model under Player/Visual (Scout V2 expected) or the Hand Bone Name field.", this);
                }
                enabled = false;
                return;
            }

            var go = new GameObject("KnifeSocket");
            socket = go.transform;
            socket.SetParent(hand, false);
            socket.SetLocalPositionAndRotation(socketLocalPosition, Quaternion.Euler(socketLocalEuler));
            socket.localScale = socketLocalScale;

            if (knifePrefab == null) return; // socket only: nothing to show, no grip
            knife = Instantiate(knifePrefab, socket);
            knife.name = "Knife";
            knife.transform.localPosition = Vector3.zero;
            knife.transform.localRotation = Quaternion.identity;
            if (stripColliders)
                foreach (var c in knife.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            tip = knife.transform.Find("Tip");
            if (!AbilityState.Has(Ability.Knife)) knife.SetActive(false);   // JAM-080: not visible even for the first frame
        }

        void Unbind()
        {
            if (socket != null) Destroy(socket.gameObject);
            socket = null;
            hand = null;
            knife = null;
            tip = null;
        }

        Transform FindVisualRoot(out Animator animator)
        {
            Transform visual = controller != null ? controller.Visual : null;
            animator = (visual != null ? visual : transform).GetComponentInChildren<Animator>(true);
            if (animator != null) return animator.transform;
            return visual;
        }

        static Transform FindDeep(Transform root, string boneName)
        {
            if (string.IsNullOrEmpty(boneName)) return null;
            if (root.name == boneName) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var found = FindDeep(root.GetChild(i), boneName);
                if (found != null) return found;
            }
            return null;
        }
    }
}
