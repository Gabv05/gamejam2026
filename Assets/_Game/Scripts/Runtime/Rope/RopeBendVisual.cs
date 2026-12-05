using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// JAM-034: visual-only bendy rope. A verlet particle chain drives a bone chain that skins the generated rope tube. The pendulum in
    /// <see cref="PlayerRopeSwing"/> stays the only physics: this component never moves the player.
    /// Pinned: particle 0 at the anchor; while held also the last particle at the drawn end (the rope end at the hands), so the hands stay
    /// on the rope. A little slack (length margin) plus gravity and damping lets the rope in between lag and bow. Free: only the top is
    /// pinned, so the rope sways, settles, and keeps its momentum when released. Ticked by <see cref="RopeAnchor"/> (one update path,
    /// no per-frame allocations). Each rope instance owns its own state.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RopeBendVisual : MonoBehaviour
    {
        [SerializeField] SkinnedMeshRenderer skinned;
        [Tooltip("Bone chain from the anchor down; bone count = particle count. Bones are driven in world space.")]
        [SerializeField] Transform[] bones;

        [Header("Simulation")]
        [SerializeField, Min(0f)] float gravity = 9.8f;
        [Tooltip("Velocity damping, 1/s. Higher settles faster.")]
        [SerializeField, Min(0f)] float damping = 0.9f;
        [Tooltip("While held: extra rope length as a fraction (0.012 = 1.2%), so the span between anchor and hands bows a little instead of being a rod.")]
        [SerializeField, Range(0f, 0.15f)] float heldSlack = 0.012f;
        [SerializeField, Range(2, 40)] int iterations = 16;
        [Tooltip("JAM-037: simulated points. The bones (many more) are laid on a smooth curve through these, so the rope looks round in a bend without a long, stretchy chain to solve.")]
        [SerializeField, Range(8, 64)] int simPoints = 32;
        [Tooltip("Longest simulation substep, seconds.")]
        [SerializeField, Min(0.004f)] float maxStep = 1f / 60f;
        [SerializeField, Range(1, 6)] int maxSubsteps = 4;

        static readonly int BaseMapSt = Shader.PropertyToID("_BaseMap_ST");
        MaterialPropertyBlock block;
        float lastRatio = -1f;
        Vector3[] pos;
        Vector3[] prev;
        Vector3 lastTop;
        Vector3 lastEnd;
        bool wasHeld;
        bool inited;

        public bool IsReady => bones != null && bones.Length >= 3 && skinned != null && ValidBones();

        bool ValidBones()
        {
            for (int i = 0; i < bones.Length; i++) if (bones[i] == null) return false;
            return true;
        }

        void OnDisable() { inited = false; }

        /// <summary>Hang straight down from the anchor with no velocity (restart, teleport, enable).</summary>
        public void ResetToRest(Vector3 anchor, float length)
        {
            if (!IsReady) return;
            int n = Mathf.Min(simPoints, bones.Length);
            if (pos == null || pos.Length != n) { pos = new Vector3[n]; prev = new Vector3[n]; }
            float seg = length / (n - 1);
            for (int i = 0; i < n; i++) { pos[i] = anchor + Vector3.down * (seg * i); prev[i] = pos[i]; }
            lastTop = anchor;
            lastEnd = pos[n - 1];
            wasHeld = false;
            inited = true;
            skinned.localBounds = new Bounds(new Vector3(0f, -length * 0.5f, 0f), new Vector3(2f * length + 1f, length + 1f, 2f * length + 1f));
            SetTextureRatio(1f);
            Apply();
        }

        /// <param name="pinDir">Unit direction from the anchor to the drawn end while held (RopeAnchor's eased visual direction).</param>
        public void Tick(float dt, Vector3 anchor, bool held, Vector3 pinDir, float drawLength, float fullLength)
        {
            if (!IsReady) return;
            if (!inited || pos == null || pos.Length != Mathf.Min(simPoints, bones.Length) || (anchor - lastTop).sqrMagnitude > 4f) ResetToRest(anchor, fullLength);
            if (dt <= 0f) return;
            int n = pos.Length;
            float length = held ? drawLength : Mathf.Max(drawLength, 0.01f);
            float seg = length * (held ? 1f + heldSlack : 1f) / (n - 1);

            Vector3 topNow = anchor;
            Vector3 endNow = anchor + pinDir * length;
            Vector3 endStart = wasHeld ? lastEnd : pos[n - 1];
            int steps = Mathf.Clamp(Mathf.CeilToInt(dt / maxStep), 1, maxSubsteps);
            float h = dt / steps;
            float keep = Mathf.Exp(-damping * h);
            Vector3 g = Vector3.down * (gravity * h * h);

            for (int s = 1; s <= steps; s++)
            {
                float t = s / (float)steps;
                for (int i = 1; i < n; i++)
                {
                    if (held && i == n - 1) continue;
                    Vector3 p = pos[i];
                    pos[i] = p + (p - prev[i]) * keep + g;
                    prev[i] = p;
                }
                prev[0] = pos[0];
                pos[0] = Vector3.Lerp(lastTop, topNow, t);
                if (held)
                {
                    prev[n - 1] = pos[n - 1];
                    pos[n - 1] = Vector3.Lerp(endStart, endNow, t);
                }
                for (int it = 0; it < iterations; it++)
                {
                    if ((it & 1) == 0) for (int i = 0; i < n - 1; i++) Solve(i, i + 1, seg, held, n);
                    else for (int i = n - 2; i >= 0; i--) Solve(i, i + 1, seg, held, n);
                }
            }
            lastTop = topNow;
            lastEnd = endNow;
            wasHeld = held;
            // The mesh compresses with the drawn length (grip trim, catch blend); scale V by the same ratio so the braid keeps its
            // size and stays anchored at the top instead of squashing or swimming.
            SetTextureRatio(seg * (n - 1) / Mathf.Max(0.01f, fullLength));
            Apply();
        }

        void SetTextureRatio(float ratio)
        {
            if (Mathf.Abs(ratio - lastRatio) < 1e-4f) return;
            lastRatio = ratio;
            if (block == null) block = new MaterialPropertyBlock();
            skinned.GetPropertyBlock(block);
            block.SetVector(BaseMapSt, new Vector4(1f, ratio, 0f, 0f));
            skinned.SetPropertyBlock(block);
        }

        void Solve(int a, int b, float seg, bool held, int n)
        {
            Vector3 d = pos[b] - pos[a];
            float m = d.magnitude;
            if (m < 1e-6f) return;
            float wa = a == 0 ? 0f : 1f;
            float wb = held && b == n - 1 ? 0f : 1f;
            float sum = wa + wb;
            if (sum <= 0f) return;
            Vector3 corr = d * ((m - seg) / m / sum);
            pos[a] += corr * wa;
            pos[b] -= corr * wb;
        }

        // Bones sit on a Catmull-Rom curve through the simulated points (position and tangent), evenly spaced along the chain.
        void Apply()
        {
            int nb = bones.Length, np = pos.Length;
            for (int i = 0; i < nb; i++)
            {
                float f = i / (float)(nb - 1) * (np - 1);
                int k = Mathf.Min((int)f, np - 2);
                float t = f - k;
                Vector3 p1 = pos[k], p2 = pos[k + 1];
                Vector3 p0 = k > 0 ? pos[k - 1] : p1 + (p1 - p2);
                Vector3 p3 = k + 2 < np ? pos[k + 2] : p2 + (p2 - p1);
                float t2 = t * t, t3 = t2 * t;
                Vector3 p = 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3);
                Vector3 dir = 0.5f * ((p2 - p0) + (2f * p0 - 5f * p1 + 4f * p2 - p3) * (2f * t) + (3f * p1 - p0 - 3f * p2 + p3) * (3f * t2));
                Quaternion rot = dir.sqrMagnitude > 1e-10f ? Quaternion.FromToRotation(Vector3.down, dir) : Quaternion.identity;
                bones[i].SetPositionAndRotation(p, rot);
            }
        }

        void OnValidate()
        {
            if (skinned == null) skinned = GetComponentInChildren<SkinnedMeshRenderer>();
        }
    }
}
