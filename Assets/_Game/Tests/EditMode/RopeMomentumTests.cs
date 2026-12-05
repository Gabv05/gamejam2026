using NUnit.Framework;
using UnityEngine;

namespace GameJam.Tests
{
    /// <summary>EditMode tests for the rope "body gyro" maths (JAM-021). Pure maths, no scene.</summary>
    public sealed class RopeMomentumTests
    {
        const float G = 15.4f;
        const float L = 5f;

        static RopeSwingParams P(float damping = 0f, float pump = 5f, float capDeg = 75f, float maxW = 3f) => new RopeSwingParams
        {
            gravity = G, pumpAccel = pump, airDamping = damping, maxSwingAngleDeg = capDeg, maxAngularSpeed = maxW
        };

        static Vector3 Offset(float angleDeg, float length = L)
        {
            float a = angleDeg * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(a), -Mathf.Cos(a), 0f) * length;
        }

        [TestCase(1f / 60f)]
        [TestCase(1f / 30f)]
        [TestCase(1f / 20f)]
        public void EnergyIsConservedWithoutDampingOrPump(float dt)
        {
            var m = new RopeMomentum { Params = P() };
            m.Attach(Vector3.zero, Offset(50f));
            float e0 = m.Energy;
            float range = G * L * (1f - Mathf.Cos(50f * Mathf.Deg2Rad)); // energy gap from rest to the start height
            float maxDrift = 0f, maxAngle = 0f;
            int steps = Mathf.RoundToInt(30f / dt); // about 8 periods
            for (int i = 0; i < steps; i++)
            {
                m.Step(dt, 0f, Vector3.zero);
                maxDrift = Mathf.Max(maxDrift, Mathf.Abs(m.Energy - e0) / range);
                maxAngle = Mathf.Max(maxAngle, m.SwingAngleDeg);
            }
            TestContext.Out.WriteLine($"energy dt={dt:F4}: max drift {maxDrift * 100f:F4} % of the swing energy, max angle {maxAngle:F3} deg (start 50)");
            Assert.Less(maxDrift, 0.005f, "energy drift above 0.5 %");
            Assert.AreEqual(50f, maxAngle, 0.6f, "amplitude must stay at the release height");
            Assert.AreEqual(L, m.Length, 1e-5f);
            Assert.AreEqual(1f, m.BobDirection.magnitude, 1e-4f);
            Assert.AreEqual(0f, Vector3.Dot(m.AngularVelocity, m.BobDirection), 1e-4f, "angular velocity stays perpendicular to the rope");
        }

        [Test]
        public void SpeedAtTheBottomMatchesEnergyConservation()
        {
            var m = new RopeMomentum { Params = P() };
            m.Attach(Vector3.zero, Offset(60f));
            float expected = Mathf.Sqrt(2f * G * L * (1f - Mathf.Cos(60f * Mathf.Deg2Rad)));
            float best = 0f;
            for (int i = 0; i < 600; i++) { m.Step(1f / 60f, 0f, Vector3.zero); best = Mathf.Max(best, m.TangentVelocity.magnitude); }
            TestContext.Out.WriteLine($"bottom speed {best:F4} m/s, expected sqrt(2 g L (1-cos 60)) = {expected:F4}");
            Assert.AreEqual(expected, best, expected * 0.01f);
        }

        [Test]
        public void PumpGrowsAmplitudeToTheCapAndStops()
        {
            float cap = 75f;
            var m = new RopeMomentum { Params = P(damping: 0.04f, pump: 5f, capDeg: cap) };
            m.Attach(Vector3.zero, Offset(5f));
            const float dt = 1f / 60f;
            float maxAngle = 0f, reachedAt = -1f, maxJump = 0f;
            Vector3 prev = m.BobOffset;
            float tailMin = float.MaxValue, tailMax = 0f;
            for (int i = 0; i < 60 * 60; i++)
            {
                float t = i * dt;
                Vector3 v = m.TangentVelocity;
                Vector3 dir = v.magnitude > 0.05f ? v.normalized : Vector3.right;
                m.Step(dt, 1f, dir);
                maxAngle = Mathf.Max(maxAngle, m.SwingAngleDeg);
                if (reachedAt < 0f && m.AmplitudeDeg >= cap - 3f) reachedAt = t;
                maxJump = Mathf.Max(maxJump, (m.BobOffset - prev).magnitude);
                prev = m.BobOffset;
                if (t > 45f) { tailMin = Mathf.Min(tailMin, m.AmplitudeDeg); tailMax = Mathf.Max(tailMax, m.AmplitudeDeg); }
            }
            float vMax = m.MaxTangentSpeed;
            TestContext.Out.WriteLine($"pump: amplitude within 3 deg of the cap ({cap}) after {reachedAt:F1} s; max angle {maxAngle:F2} deg; steady amplitude {tailMin:F2}..{tailMax:F2}; max frame step {maxJump * 1000f:F1} mm (speed limit {vMax:F2} m/s -> {vMax * dt * 1000f:F1} mm)");
            Assert.Greater(reachedAt, 0f, "pumping never reached the cap");
            Assert.LessOrEqual(maxAngle, cap + 0.5f, "pumping overshot the cap");
            Assert.Less(tailMax - tailMin, 1.5f, "amplitude still changing at the cap: pumping did not stop");
            Assert.LessOrEqual(maxJump, vMax * dt * 1.02f, "a frame step exceeded the speed limit (jitter)");
        }

        [Test]
        public void PumpNeverExceedsAngularSpeedCap()
        {
            var m = new RopeMomentum { Params = P(damping: 0f, pump: 40f, capDeg: 85f, maxW: 1.2f) };
            m.Attach(Vector3.zero, Offset(10f));
            float maxW = 0f;
            for (int i = 0; i < 1200; i++)
            {
                Vector3 v = m.TangentVelocity;
                m.Step(1f / 60f, 1f, v.magnitude > 0.05f ? v.normalized : Vector3.right);
                maxW = Mathf.Max(maxW, m.AngularVelocity.magnitude);
            }
            TestContext.Out.WriteLine($"angular speed cap 1.2 rad/s: max {maxW:F4}");
            Assert.LessOrEqual(maxW, 1.2f + 1e-4f);
        }

        [Test]
        public void DampingWithoutPumpDecaysTheSwing()
        {
            var m = new RopeMomentum { Params = P(damping: 0.3f) };
            m.Attach(Vector3.zero, Offset(50f));
            float start = m.AmplitudeDeg;
            for (int i = 0; i < 60 * 20; i++) m.Step(1f / 60f, 0f, Vector3.zero);
            TestContext.Out.WriteLine($"damping 0.3/s over 20 s: amplitude {start:F1} -> {m.AmplitudeDeg:F2} deg");
            Assert.Less(m.AmplitudeDeg, start * 0.2f);
        }

        [Test]
        public void AttachConvertsIncomingVelocityToAngularSpeed()
        {
            var m = new RopeMomentum { Params = P() };
            // Horizontal 5 m/s under a 5 m rope: w = r x v / |r|^2 = (0, 0, 1) rad/s.
            m.Attach(new Vector3(5f, 0f, 0f), new Vector3(0f, -5f, 0f));
            TestContext.Out.WriteLine($"attach v=(5,0,0) r=(0,-5,0): w={m.AngularVelocity} (expected (0,0,1)); tangent v={m.TangentVelocity}");
            Assert.AreEqual(0f, (m.AngularVelocity - new Vector3(0f, 0f, 1f)).magnitude, 1e-4f);
            Assert.AreEqual(0f, (m.TangentVelocity - new Vector3(5f, 0f, 0f)).magnitude, 1e-4f);

            // A diagonal velocity: the radial part (-4 down the rope) is lost to the rope, the tangent part (3) survives.
            m.Attach(new Vector3(3f, -4f, 0f), new Vector3(0f, -5f, 0f));
            Assert.AreEqual(0.6f, m.AngularVelocity.z, 1e-4f);
            Assert.AreEqual(3f, m.TangentVelocity.x, 1e-4f);
            Assert.AreEqual(0f, m.TangentVelocity.y, 1e-4f);

            // Any offset and velocity: w equals r x v / |r|^2, and the grip velocity equals v minus its radial part.
            var r = new Vector3(1.2f, -4.1f, 0.7f);
            var v = new Vector3(-2.5f, 1.5f, 3.2f);
            m.Params = P(maxW: 100f, capDeg: 179f);
            m.Attach(v, r);
            Vector3 expectedW = Vector3.Cross(r, v) / r.sqrMagnitude;
            Assert.AreEqual(0f, (m.AngularVelocity - expectedW).magnitude, 1e-4f);
            Assert.AreEqual(0f, (m.TangentVelocity - Vector3.ProjectOnPlane(v, r)).magnitude, 1e-3f);
            Assert.AreEqual(r.magnitude, m.Length, 1e-5f);
        }

        [Test]
        public void AttachClampsSpeedAndAmplitude()
        {
            var m = new RopeMomentum { Params = P(capDeg: 60f, maxW: 3f) };
            m.Attach(new Vector3(30f, 0f, 0f), new Vector3(0f, -5f, 0f));
            TestContext.Out.WriteLine($"attach at 30 m/s: w={m.AngularVelocity.magnitude:F3} rad/s, amplitude {m.AmplitudeDeg:F2} deg (cap 60)");
            Assert.LessOrEqual(m.AngularVelocity.magnitude, 3f + 1e-4f);
            Assert.LessOrEqual(m.AmplitudeDeg, 60f + 0.2f);
        }

        [Test]
        public void ReleaseReturnsTheTangentVelocity()
        {
            var m = new RopeMomentum { Params = P() };
            m.Attach(new Vector3(4f, 0f, 2f), new Vector3(0.5f, -4.8f, 0.2f));
            for (int i = 0; i < 90; i++) m.Step(1f / 60f, 0f, Vector3.zero);
            Vector3 v = m.ReleaseVelocity();
            Vector3 byHand = Vector3.Cross(m.AngularVelocity, m.BobOffset);
            float kineticSpeed = Mathf.Sqrt(Mathf.Max(0f, 2f * (m.Energy - G * m.Length * m.BobDirection.y)));
            TestContext.Out.WriteLine($"release velocity {v} (|v| {v.magnitude:F3}); w x r = {byHand}; speed from kinetic energy {kineticSpeed:F3}");
            Assert.AreEqual(0f, (v - byHand).magnitude, 1e-5f);
            Assert.AreEqual(0f, Vector3.Dot(v, m.BobDirection), 1e-3f, "launch velocity is tangent to the rope");
            Assert.AreEqual(kineticSpeed, v.magnitude, 1e-2f, "speed from kinetic energy");
        }

        static RopeSwingParams Planar(float rate) { var p = P(); p.planeDamping = rate; return p; }

        [Test]
        public void SidewaysAttachSettlesIntoAPlanarSwing()
        {
            // Bob 30 deg out along x, grabbed while moving 45 deg between x and z: the swing plane follows the approach (x+z),
            // so the offset along x starts 45 deg off-plane. After 1 s the bob must be within 3 deg of the plane.
            var m = new RopeMomentum { Params = Planar(10f) };
            Vector3 offset = Offset(30f);
            Vector3 vel = new Vector3(1f, 0f, 1f).normalized * 4f;
            m.Attach(vel, offset, Vector3.forward);
            float start = m.OutOfPlaneDeg, max1s = 0f, maxAfter = 0f;
            const float dt = 1f / 60f;
            for (int i = 0; i < 240; i++)
            {
                m.Step(dt, 0f, Vector3.zero);
                if (i < 60) max1s = Mathf.Max(max1s, m.OutOfPlaneDeg);
                if (i == 59) Assert.Less(m.OutOfPlaneDeg, 3f, "still out of plane after 1 s");
                if (i >= 60) maxAfter = Mathf.Max(maxAfter, m.OutOfPlaneDeg);
            }
            // The same attach on a free spherical pendulum keeps orbiting.
            var free = new RopeMomentum { Params = P() };
            free.Attach(vel, offset, Vector3.forward);
            float freeMax = 0f;
            Vector3 n = free.PlaneNormal;
            for (int i = 0; i < 240; i++) { free.Step(dt, 0f, Vector3.zero); freeMax = Mathf.Max(freeMax, free.OutOfPlaneDeg); }
            TestContext.Out.WriteLine($"planar: out-of-plane start {start:F1} deg, after 1 s {m.OutOfPlaneDeg:F3}, max after 1 s {maxAfter:F3}; free pendulum max {freeMax:F1} deg");
            Assert.Less(maxAfter, 3f);
            Assert.Greater(freeMax, 10f, "control: the free pendulum should leave the plane");
            Assert.AreEqual(0f, Vector3.Dot(m.AngularVelocity, m.BobDirection), 1e-4f);
        }

        [Test]
        public void SidewaysVelocityFromAHangingRopeBecomesForwardAndBack()
        {
            // Rope hanging straight down, grabbed at 5 m/s along x with 3 m/s sideways (z): plane follows the horizontal approach.
            var m = new RopeMomentum { Params = Planar(10f) };
            m.Attach(new Vector3(4f, 0f, 3f), new Vector3(0f, -5f, 0f), Vector3.forward);
            float maxOut = 0f;
            for (int i = 0; i < 600; i++) { m.Step(1f / 60f, 0f, Vector3.zero); maxOut = Mathf.Max(maxOut, m.OutOfPlaneDeg); }
            TestContext.Out.WriteLine($"hanging-rope attach: max out-of-plane {maxOut:F3} deg, plane forward {m.PlaneForward}");
            Assert.Less(maxOut, 0.5f);
            Assert.AreEqual(0.8f, m.PlaneForward.x, 1e-4f);
            Assert.AreEqual(0.6f, m.PlaneForward.z, 1e-4f);
        }

        [Test]
        public void AttachAtRestUsesFallbackFacing()
        {
            var m = new RopeMomentum { Params = Planar(10f) };
            m.Attach(Vector3.zero, new Vector3(0f, -5f, 0f), new Vector3(0f, 0f, -1f));
            Assert.AreEqual(-1f, m.PlaneForward.z, 1e-5f);
        }

        [Test]
        public void InPlaneEnergyBehaviourIsUnchangedByThePlane()
        {
            const float dt = 1f / 60f;
            var a = new RopeMomentum { Params = P() };
            var b = new RopeMomentum { Params = Planar(10f) };
            a.Attach(new Vector3(2f, 0f, 0f), Offset(40f)); // approach along +x, bob in the x-y plane: already planar
            b.Attach(new Vector3(2f, 0f, 0f), Offset(40f), Vector3.forward);
            float e0 = b.Energy, maxDrift = 0f, maxDiff = 0f;
            for (int i = 0; i < 1800; i++)
            {
                a.Step(dt, 0f, Vector3.zero); b.Step(dt, 0f, Vector3.zero);
                maxDrift = Mathf.Max(maxDrift, Mathf.Abs(b.Energy - e0));
                maxDiff = Mathf.Max(maxDiff, (a.BobDirection - b.BobDirection).magnitude);
            }
            TestContext.Out.WriteLine($"in-plane swing 30 s: energy drift {maxDrift:E2}, bob difference vs unconstrained {maxDiff:E2}, out-of-plane {b.OutOfPlaneDeg:E2} deg");
            Assert.Less(maxDiff, 1e-3f);
            Assert.Less(maxDrift / (G * L), 0.005f);
        }

        [Test]
        public void PumpActsOnlyAlongThePlane()
        {
            var m = new RopeMomentum { Params = Planar(10f) };
            m.Attach(Vector3.zero, Offset(5f), Vector3.forward); // plane = x (bob direction)
            float maxOut = 0f;
            for (int i = 0; i < 600; i++)
            {
                m.Step(1f / 60f, 1f, Vector3.forward); // push straight across the plane
                maxOut = Mathf.Max(maxOut, m.OutOfPlaneDeg);
            }
            TestContext.Out.WriteLine($"sideways pump 10 s: max out-of-plane {maxOut:F3} deg, amplitude {m.AmplitudeDeg:F2}");
            Assert.Less(maxOut, 3f);
        }

        [Test]
        public void SteerPlaneTurnsTheWholeSwing()
        {
            var m = new RopeMomentum { Params = Planar(10f) };
            m.Attach(new Vector3(4f, 0f, 0f), new Vector3(0f, -5f, 0f), Vector3.forward);
            m.SteerPlane(30f);
            Assert.AreEqual(Mathf.Cos(30f * Mathf.Deg2Rad), m.PlaneForward.x, 1e-4f);
            Assert.AreEqual(-0.5f, m.PlaneForward.z, 1e-4f); // turned toward the right of the travel direction
            Assert.AreEqual(0f, Vector3.Dot(m.AngularVelocity, m.BobDirection), 1e-4f);
            for (int i = 0; i < 120; i++) m.Step(1f / 60f, 0f, Vector3.zero);
            Assert.Less(m.OutOfPlaneDeg, 0.5f);
        }

        [Test]
        public void ResetZeroesEverything()
        {
            var m = new RopeMomentum { Params = P() };
            m.Attach(new Vector3(5f, 1f, 0f), new Vector3(1f, -4f, 0f));
            m.Step(0.5f, 1f, Vector3.right);
            Assert.IsTrue(m.IsAttached);
            m.Reset();
            Assert.IsFalse(m.IsAttached);
            Assert.AreEqual(Vector3.zero, m.AngularVelocity);
            Assert.AreEqual(Vector3.zero, m.ReleaseVelocity());
            Assert.AreEqual(Vector3.down, m.BobDirection);
            Assert.AreEqual(0f, m.Length);
            Assert.AreEqual(0f, m.Energy);
            m.Step(1f, 1f, Vector3.right); // stepping a detached store is a no-op
            Assert.AreEqual(Vector3.zero, m.AngularVelocity);
        }

        [Test]
        public void SetBobDirectionKeepsAngularVelocityPerpendicular()
        {
            var m = new RopeMomentum { Params = P() };
            m.Attach(new Vector3(5f, 0f, 0f), new Vector3(0f, -5f, 0f));
            m.SetBobDirection(new Vector3(0.3f, -1f, 0.2f));
            Assert.AreEqual(1f, m.BobDirection.magnitude, 1e-5f);
            Assert.AreEqual(0f, Vector3.Dot(m.AngularVelocity, m.BobDirection), 1e-5f);
            m.ScaleAngular(0f);
            Assert.AreEqual(Vector3.zero, m.AngularVelocity);
        }
    }
}
