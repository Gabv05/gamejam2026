using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// JAM-065 air grab assist planner: pure maths, no scene access, so edit-mode simulations run exactly what the game runs.
    /// Given the hands, the current velocity and the rope's grippable span it finds the hand height at which the ballistic arc
    /// can meet the rope line, and the horizontal velocity that gets her there.
    /// </summary>
    public static class RopeAirAssist
    {
        /// <summary>Seconds until the hands (ballistic, rise gravity then fall gravity) are at height y on the way down; negative when never.</summary>
        public static float TimeToHeight(float handsY, float vy, float gUp, float gDown, float y)
        {
            if (vy > 0f)
            {
                float apex = handsY + vy * vy / (2f * gUp);
                if (y > apex) return -1f;
                return vy / gUp + Mathf.Sqrt(2f * (apex - y) / gDown);
            }
            float dd = handsY - y;
            if (dd < 0f) return -1f;
            return (-vy + Mathf.Sqrt(vy * vy + 2f * gDown * dd)) / gDown;
        }

        /// <summary>
        /// Plans the homing. toLine = horizontal vector from the hands to the rope line (y ignored). yHigh/yLow bound the hand height at arrival.
        /// Chooses the highest arrival height that needs at most curSpeed + 0.7 x boost (else up to maxSpeed), scanning down.
        /// desiredSpeed never drops below curSpeed (never slows her). Returns false when the arc cannot meet the rope.
        /// </summary>
        public static bool Plan(Vector3 handsPos, float vy, float gUp, float gDown, Vector3 toLine, float curSpeed, float boost, float maxSpeed,
            float yHigh, float yLow, out float desiredSpeed, out float arriveY, out float arriveTime)
        {
            desiredSpeed = curSpeed; arriveY = handsPos.y; arriveTime = 0f;
            float d = new Vector2(toLine.x, toLine.z).magnitude;
            if (d < 0.01f) return true;
            float soft = Mathf.Min(maxSpeed, curSpeed + 0.7f * boost);
            float hard = maxSpeed;
            for (int pass = 0; pass < 2; pass++)
            {
                float limit = pass == 0 ? soft : hard;
                for (float y = yHigh; y >= yLow - 1e-3f; y -= 0.2f)
                {
                    float t = TimeToHeight(handsPos.y, vy, gUp, gDown, y);
                    if (t < 0.05f) continue;
                    float need = d / t;
                    if (need > limit) continue;
                    desiredSpeed = Mathf.Max(need, curSpeed);
                    arriveY = y; arriveTime = t;
                    return true;
                }
            }
            return false;
        }
    }
}
