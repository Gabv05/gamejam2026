using UnityEngine;

namespace GameJam.World
{
    /// <summary>Result of <see cref="TraversalProbe.SampleWall"/>: a wall measured over a fan of rays instead of one ray, so bumps in organic rock average out.</summary>
    public struct WallFan
    {
        /// <summary>Horizontal unit normal averaged over the accepted hits, pointing out of the wall toward the player.</summary>
        public Vector3 normal;
        /// <summary>Vertical component of the averaged 3D unit normal: 0 is a vertical wall, positive leans back (a slope), negative overhangs.</summary>
        public float normalY;
        /// <summary>Mean of the accepted hit points.</summary>
        public Vector3 point;
        /// <summary>Mean horizontal distance from the fan origin to the wall, along -normal.</summary>
        public float distance;
        /// <summary>Smallest horizontal distance among the accepted hits: the most protruding bump.</summary>
        public float nearestDistance;
        /// <summary>Mean dot of each ray's horizontal normal with <see cref="normal"/>: 1 is a flat plane, lower is bumpier.</summary>
        public float coherence;
        public int hits;
        public int rays;
        public Collider nearestCollider;
        public float HitFraction => rays > 0 ? (float)hits / rays : 0f;
    }

    /// <summary>Shared, allocation-free probes for the traversal modules (ledge, wall run, vault). Main thread only; buffers are static.</summary>
    public static class TraversalProbe
    {
        const int MaxRays = 25;
        static readonly RaycastHit[] buffer = new RaycastHit[16];
        static readonly Vector3[] points = new Vector3[MaxRays];
        static readonly Vector3[] normals = new Vector3[MaxRays];
        static readonly float[] ranges = new float[MaxRays];
        static readonly float[] scratch = new float[MaxRays];
        static readonly Collider[] colliders = new Collider[MaxRays];

        /// <summary>Nearest raycast hit that is not part of <paramref name="ignoreRoot"/>, did not start inside the geometry and is not refused for <paramref name="move"/>.</summary>
        public static bool NearestHit(Vector3 origin, Vector3 direction, float distance, int mask, Transform ignoreRoot, TraversalMoves move, out RaycastHit best)
        {
            best = default;
            int n = Physics.RaycastNonAlloc(origin, direction, buffer, distance, mask, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = buffer[i];
                Collider c = h.collider;
                if (c == null || h.distance >= nearest) continue;
                if (ignoreRoot != null && c.transform.IsChildOf(ignoreRoot)) continue;
                if (h.distance <= 0f && h.point == Vector3.zero) continue; // started inside geometry
                if (!TraversalSurface.Allows(c, move)) continue;
                nearest = h.distance;
                best = h;
                found = true;
            }
            return found;
        }

        /// <summary>
        /// Casts a <paramref name="cols"/> x <paramref name="rows"/> grid of parallel rays along the horizontal <paramref name="direction"/> (columns spread sideways by +-<paramref name="lateralHalf"/>,
        /// rows vertically by +-<paramref name="verticalHalf"/>) and averages the walls they hit. Only hits within <paramref name="depthWindow"/> of the median range are kept, so a ray that
        /// slipped past the wall into a far surface does not count. Returns false when nothing was hit; callers decide with <see cref="WallFan.HitFraction"/>, normalY and coherence.
        /// </summary>
        public static bool SampleWall(Vector3 origin, Vector3 direction, float maxDistance, int cols, float lateralHalf, int rows, float verticalHalf,
            int mask, Transform ignoreRoot, TraversalMoves move, float depthWindow, out WallFan fan)
        {
            fan = default;
            direction.y = 0f;
            if (direction.sqrMagnitude < 1e-6f) return false;
            direction.Normalize();
            cols = Mathf.Clamp(cols, 1, 5);
            rows = Mathf.Clamp(rows, 1, 5);
            Vector3 right = Vector3.Cross(Vector3.up, direction);
            fan.rays = cols * rows;

            int count = 0;
            for (int r = 0; r < rows; r++)
            {
                float oy = rows == 1 ? 0f : Mathf.Lerp(-verticalHalf, verticalHalf, r / (rows - 1f));
                for (int c = 0; c < cols; c++)
                {
                    float ox = cols == 1 ? 0f : Mathf.Lerp(-lateralHalf, lateralHalf, c / (cols - 1f));
                    Vector3 o = origin + right * ox + Vector3.up * oy;
                    if (!NearestHit(o, direction, maxDistance, mask, ignoreRoot, move, out RaycastHit h)) continue;
                    points[count] = h.point;
                    normals[count] = h.normal;
                    ranges[count] = h.distance;
                    colliders[count] = h.collider;
                    count++;
                }
            }
            if (count == 0) return false;

            for (int i = 0; i < count; i++) scratch[i] = ranges[i];
            System.Array.Sort(scratch, 0, count);
            float median = scratch[count / 2];

            Vector3 sum = Vector3.zero, pointSum = Vector3.zero;
            int kept = 0;
            float nearestRange = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (Mathf.Abs(ranges[i] - median) > depthWindow) continue;
                sum += normals[i];
                pointSum += points[i];
                kept++;
                if (ranges[i] < nearestRange) { nearestRange = ranges[i]; fan.nearestCollider = colliders[i]; }
            }
            if (kept == 0) return false;

            Vector3 flat = new Vector3(sum.x, 0f, sum.z);
            if (flat.sqrMagnitude < 1e-6f || sum.sqrMagnitude < 1e-6f) return false;
            flat.Normalize();
            fan.hits = kept;
            fan.normal = flat;
            fan.normalY = sum.y / sum.magnitude;
            fan.point = pointSum / kept;

            float distSum = 0f, dotSum = 0f, nearest = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (Mathf.Abs(ranges[i] - median) > depthWindow) continue;
                Vector3 toHit = points[i] - origin;
                toHit.y = 0f;
                float d = Vector3.Dot(toHit, -flat);
                distSum += d;
                if (d < nearest) nearest = d;
                Vector3 nf = new Vector3(normals[i].x, 0f, normals[i].z);
                dotSum += nf.sqrMagnitude < 1e-6f ? 0f : Vector3.Dot(nf.normalized, flat);
            }
            fan.distance = distSum / kept;
            fan.nearestDistance = nearest;
            fan.coherence = dotSum / kept;
            return true;
        }
    }
}
