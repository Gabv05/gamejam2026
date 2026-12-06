using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// Predicted landing arc while swinging (JAM-059): a thin LineRenderer along the ballistic path of the release PlayerRopeSwing.PredictRelease would give right now.
    /// Cheap: about 20 points, no allocation per frame, one Linecast per segment to stop the line on the first surface. Created by PlayerRopeSwing at run time;
    /// toggle with PlayerRopeSwing.AimIndicatorEnabled (or RopeSwingConfig.showAimIndicator). Hidden while climbing, topping out and when not swinging.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RopeAimIndicator : MonoBehaviour
    {
        const int MaxPoints = 24;

        PlayerRopeSwing swing;
        PlayerController controller;
        LineRenderer line;
        Material ownMaterial;
        readonly Vector3[] points = new Vector3[MaxPoints];

        void Awake()
        {
            swing = GetComponent<PlayerRopeSwing>();
            controller = GetComponent<PlayerController>();
        }

        void OnDisable() { if (line != null) line.enabled = false; }

        void OnDestroy()
        {
            if (line != null) Destroy(line.gameObject);
            if (ownMaterial != null) Destroy(ownMaterial);
        }

        void EnsureLine()
        {
            if (line != null) return;
            var go = new GameObject("RopeAimArc") { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(null, false); // world-space points, never parented to the moving player
            line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.numCapVertices = 2;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.textureMode = LineTextureMode.Tile;
            line.widthCurve = new AnimationCurve(new Keyframe(0f, 0.035f), new Keyframe(1f, 0.09f)); // grows toward the landing
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(new Color(0.55f, 0.95f, 1f), 0f), new GradientColorKey(new Color(1f, 0.95f, 0.6f), 1f) },
                new[] { new GradientAlphaKey(0.15f, 0f), new GradientAlphaKey(0.75f, 0.35f), new GradientAlphaKey(0.9f, 1f) });
            line.colorGradient = grad;
            Material m = swing != null && swing.Config != null ? swing.Config.aimArcMaterial : null;
            if (m == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
                if (sh == null) sh = Shader.Find("Sprites/Default");
                if (sh != null) { ownMaterial = new Material(sh) { hideFlags = HideFlags.HideAndDontSave }; m = ownMaterial; }
            }
            if (m != null) line.sharedMaterial = m;
            line.enabled = false;
        }

        void LateUpdate()
        {
            bool show = swing != null && swing.AimIndicatorEnabled && swing.IsSwinging && !swing.IsToppingOut && !swing.IsClimbing
                        && swing.Config != null && controller != null && controller.Mode == PlayerControlMode.RopeSwinging;
            if (!show) { if (line != null && line.enabled) line.enabled = false; return; }
            EnsureLine();
            if (line.sharedMaterial == null) return;

            Vector3 v = swing.PredictRelease(true);
            float g = controller.Config != null ? controller.Config.gravity : 22f;
            Vector3 p = transform.position + Vector3.up * 1.0f; // roughly the centre of mass
            float total = swing.Config.aimArcSeconds;
            float step = total / (MaxPoints - 1);
            int count = 0;
            Vector3 vel = v;
            points[count++] = p;
            for (int i = 1; i < MaxPoints; i++)
            {
                Vector3 next = p + vel * step;
                vel.y -= g * step; // the release keeps its horizontal speed in the air (AirMomentumKept), gravity acts on the vertical part
                next.y = p.y + (vel.y + g * step * 0.5f) * step; // midpoint integration of the vertical part
                if (Physics.Linecast(p, next, out RaycastHit hit, swing.Config.obstructionLayers, QueryTriggerInteraction.Ignore) && !hit.collider.transform.IsChildOf(transform))
                {
                    points[count++] = hit.point + hit.normal * 0.03f;
                    break;
                }
                points[count++] = next;
                p = next;
            }
            line.positionCount = count;
            line.SetPositions(points);
            line.enabled = true;
        }
    }
}
