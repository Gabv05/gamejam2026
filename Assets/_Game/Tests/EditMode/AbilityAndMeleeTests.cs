using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GameJam.Tests
{
    /// <summary>JAM-080: ability state contract and the knife hit check (once per swing, never the player, cone and reach).</summary>
    public class AbilityAndMeleeTests
    {
        sealed class Dummy : MonoBehaviour, IDamageable
        {
            public int hits; public float lastAmount; public bool lastKnockback; public bool dead;
            public bool IsDead => dead;
            public bool TakeDamage(float amount, Vector3 sourcePosition, bool knockback = false) { hits++; lastAmount = amount; lastKnockback = knockback; return true; }
        }

        GameObject player;
        PlayerMelee melee;
        KnifeConfig config;
        MethodInfo hitCheck;

        [SetUp]
        public void SetUp()
        {
            AbilityState.UnlockAll();
            player = new GameObject("TestPlayer");
            player.SetActive(false); // no OnEnable validation: only DoHitCheck is exercised
            melee = player.AddComponent<PlayerMelee>();
            config = ScriptableObject.CreateInstance<KnifeConfig>();
            new SerializedObject(melee).FindProperty("config").objectReferenceValue = config;
            new SerializedObject(melee).ApplyModifiedPropertiesWithoutUndo();
            var so = new SerializedObject(melee);
            so.FindProperty("config").objectReferenceValue = config;
            so.ApplyModifiedPropertiesWithoutUndo();
            hitCheck = typeof(PlayerMelee).GetMethod("DoHitCheck", BindingFlags.NonPublic | BindingFlags.Instance);
        }

        [TearDown]
        public void TearDown()
        {
            AbilityState.UnlockAll();
            Object.DestroyImmediate(player);
            Object.DestroyImmediate(config);
        }

        Dummy MakeTarget(Vector3 pos)
        {
            var g = new GameObject("Target");
            g.transform.position = pos;
            g.AddComponent<CapsuleCollider>();
            return g.AddComponent<Dummy>();
        }

        void Swing(int id, int step) { hitCheck.Invoke(melee, new object[] { new MeleeSwing(id, step, false) }); Physics.SyncTransforms(); }

        [Test]
        public void HitsInFrontOncePerSwing_NewSwingHitsAgain_Swing3Knocks()
        {
            var t = MakeTarget(new Vector3(0, 1.2f, 1.2f));
            Physics.SyncTransforms();
            Swing(1, 1); Swing(1, 1); Swing(1, 1);          // three frames of the same hit window
            Assert.AreEqual(1, t.hits); Assert.AreEqual(34f, t.lastAmount); Assert.IsFalse(t.lastKnockback);
            Swing(2, 2);
            Assert.AreEqual(2, t.hits); Assert.AreEqual(34f, t.lastAmount);
            Swing(3, 3);
            Assert.AreEqual(3, t.hits); Assert.AreEqual(40f, t.lastAmount); Assert.IsTrue(t.lastKnockback);
            Object.DestroyImmediate(t.gameObject);
        }

        [Test]
        public void HitsATargetWhoseOnlyColliderIsACharacterController()
        {
            var g = new GameObject("CCTarget");
            g.transform.position = new Vector3(0, 0, 1.2f);
            g.AddComponent<CharacterController>();
            var d = g.AddComponent<Dummy>();
            Physics.SyncTransforms();
            Swing(1, 1);
            Assert.AreEqual(1, d.hits);
            Object.DestroyImmediate(g);
        }

        [Test]
        public void IgnoresBehindOutOfReachAndDead()
        {
            var behind = MakeTarget(new Vector3(0, 1.2f, -1.2f));
            var far = MakeTarget(new Vector3(0, 1.2f, 4f));
            var dead = MakeTarget(new Vector3(0.3f, 1.2f, 1f)); dead.dead = true;
            Physics.SyncTransforms();
            Swing(1, 1);
            Assert.AreEqual(0, behind.hits); Assert.AreEqual(0, far.hits); Assert.AreEqual(0, dead.hits);
            Object.DestroyImmediate(behind.gameObject); Object.DestroyImmediate(far.gameObject); Object.DestroyImmediate(dead.gameObject);
        }

        [Test]
        public void NeverDamagesThePlayerItself()
        {
            var self = player.AddComponent<Dummy>();
            var col = new GameObject("PlayerCollider"); col.transform.SetParent(player.transform, false); col.transform.localPosition = new Vector3(0, 1.2f, 0.5f);
            col.AddComponent<CapsuleCollider>();
            Physics.SyncTransforms();
            Swing(1, 1);
            Assert.AreEqual(0, self.hits);
        }

        [Test]
        public void AbilityContract()
        {
            Assert.IsTrue(AbilityState.Has(Ability.Golem));
            AbilityState.SetStartingAbilities(false, false, false, false);
            foreach (Ability a in System.Enum.GetValues(typeof(Ability))) Assert.IsFalse(AbilityState.Has(a));
            int events = 0; System.Action<Ability> h = _ => events++;
            AbilityState.Unlocked += h;
            Assert.IsTrue(AbilityState.Unlock(Ability.Knife));
            Assert.IsFalse(AbilityState.Unlock(Ability.Knife));
            AbilityState.Unlocked -= h;
            Assert.AreEqual(1, events); Assert.IsTrue(AbilityState.Has(Ability.Knife)); Assert.IsFalse(AbilityState.Has(Ability.Rope));
        }
    }
}
