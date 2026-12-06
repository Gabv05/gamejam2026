using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace GameJam.Tests
{
    /// <summary>JAM-089: passive health regeneration (delay, hit restarts the delay, clamp at max, nothing while dead or disabled).</summary>
    public class PlayerHealthRegenTests
    {
        GameObject go;
        PlayerHealth health;
        int events;

        static void Set(object o, string prop, object v) => o.GetType().GetProperty(prop).GetSetMethod(true).Invoke(o, new[] { v });

        [SetUp]
        public void SetUp()
        {
            go = new GameObject("RegenTest");
            go.SetActive(false); // OnEnable never runs: state is set directly
            health = go.AddComponent<PlayerHealth>();
            Set(health, "Current", 50f);
            events = 0;
            health.HealthChanged += (c, m) => events++;
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(go);

        void Run(float seconds) { for (float t = 0f; t < seconds - 1e-4f; t += 0.02f) health.TickRegen(0.02f); }

        [Test]
        public void WaitsForTheDelayThenRegenerates()
        {
            Run(4.9f);
            Assert.AreEqual(50f, health.Current, 0.001f);
            Run(2.1f);                           // total 7 s: delay ends at 5 s, then about 2 s of regen = 16
            Assert.AreEqual(66f, health.Current, 1.5f);
            Assert.Greater(events, 15); Assert.Less(events, 25); // about 10 per second over 2 s, not every frame (100 frames)
        }

        [Test]
        public void HitRestartsTheDelay()
        {
            Run(6f);
            float before = health.Current;
            Assert.Greater(before, 50f);
            typeof(PlayerHealth).GetMethod("MarkDamaged", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(health, null);
            Run(4.9f);
            Assert.AreEqual(before, health.Current, 0.001f);
            Run(1.5f);
            Assert.Greater(health.Current, before);
        }

        [Test]
        public void ClampsAtMax()
        {
            Run(5f + 12.5f + 3f);
            Assert.AreEqual(health.Max, health.Current, 0.001f);
            int e = events; Run(2f);
            Assert.AreEqual(e, events);          // no events at full health
        }

        [Test]
        public void NoRegenWhileDead()
        {
            Set(health, "IsDead", true);
            Run(30f);
            Assert.AreEqual(50f, health.Current, 0.001f);
        }

        [Test]
        public void NoRegenWhenDisabled()
        {
            new UnityEditor.SerializedObject(health).FindProperty("regenEnabled").boolValue = false;
            var so = new UnityEditor.SerializedObject(health); so.FindProperty("regenEnabled").boolValue = false; so.ApplyModifiedPropertiesWithoutUndo();
            Run(30f);
            Assert.AreEqual(50f, health.Current, 0.001f);
        }
    }
}
