using System.Collections;
using System.Collections.Generic;
using Meatgrinder.Combat;
using Meatgrinder.Players;
using Meatgrinder.Weapons;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Meatgrinder.Tests
{
    public sealed class CombatPlayModeTests
    {
        readonly List<Object> trash = new List<Object>();

        [UnityTest]
        public IEnumerator BarrelExplosionIsAuthoritativeBlockedByWallsAndAppliedOnce()
        {
            var barrel = CreateBarrel(new Vector3(900f, 400f, 0f));
            var target = CreateHealth(new Vector3(901.6f, 400f, 0f), 100f, 920, 2);
            var covered = CreateHealth(new Vector3(900f, 400f, -2f), 100f, 921, 2);
            Box(new Vector3(900f, 400.5f, -1f), new Vector3(2f, 3f, .25f));
            yield return null;
            Physics.SyncTransforms();
            var health = barrel.GetComponent<HealthComponent>();
            var resolver = new DamageResolver();
            int explosions = 0;
            barrel.Exploded += () => explosions++;
            var untrusted = new DamageInfo(100, 1, health, 100f, DamageType.Hitscan, Vector3.zero, 1, false, true, "shotgun");
            Assert.IsFalse(resolver.Apply(untrusted));
            Assert.IsFalse(barrel.Destroyed);
            var shot = new DamageInfo(100, 1, health, 100f, DamageType.Hitscan, Vector3.zero, 2, true, true, "shotgun");
            Assert.IsTrue(resolver.Apply(shot));
            Assert.IsTrue(barrel.Destroyed);
            Assert.Less(target.Current, 100f);
            Assert.AreEqual(100f, covered.Current, .001f);
            float remaining = target.Current;
            Assert.IsFalse(resolver.Apply(shot));
            Assert.AreEqual(remaining, target.Current, .001f);
            Assert.AreEqual(1, explosions);
        }

        [UnityTest]
        public IEnumerator BarrelChainExplodesEachBarrelOnce()
        {
            var first = CreateBarrel(new Vector3(920f, 400f, 0f));
            var second = CreateBarrel(new Vector3(921.1f, 400f, 0f));
            yield return null;
            Physics.SyncTransforms();
            int explosions = 0;
            first.Exploded += () => explosions++;
            second.Exploded += () => explosions++;
            var resolver = new DamageResolver();
            Assert.IsTrue(resolver.Apply(new DamageInfo(100, 1, first.GetComponent<HealthComponent>(), 100f,
                DamageType.Hitscan, Vector3.zero, 5, true, true, "shotgun")));
            Assert.IsTrue(first.Destroyed);
            Assert.IsTrue(second.Destroyed);
            Assert.AreEqual(2, explosions);
        }

        ExplosiveBarrel CreateBarrel(Vector3 position)
        {
            var root = new GameObject("Test barrel");
            trash.Add(root);
            root.transform.position = position;
            var body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = Vector3.up * .5f;
            body.transform.localScale = new Vector3(.7f, .5f, .7f);
            return root.AddComponent<ExplosiveBarrel>();
        }

        [UnityTest]
        public IEnumerator StyleUsesConfirmedCombatDecaysAndResetsOnDeath()
        {
            var attacker = CreateHealth(new Vector3(700f, 296f, 0f), 100f, 71, 1);
            var target = CreateHealth(new Vector3(700f, 297f, 0f), 100f, 72, 2);
            var host = attacker.gameObject.AddComponent<DamageResolverHost>();
            var style = attacker.gameObject.AddComponent<StyleMeter>();
            yield return null;
            var hit = new DamageInfo(71, 1, target, 20f, DamageType.Hitscan, Vector3.zero, 1, true, true, "shotgun");
            Assert.IsTrue(host.Resolver.Apply(hit));
            float first = style.Value;
            Assert.Greater(first, 0);
            Assert.IsFalse(host.Resolver.Apply(hit));
            Assert.AreEqual(first, style.Value, .001f);
            Assert.IsFalse(host.Resolver.Apply(new DamageInfo(71, 1, target, 10f, DamageType.Hitscan, Vector3.zero, 2, false, true, "rocket")));
            Assert.AreEqual(first, style.Value, .001f);
            Assert.IsTrue(host.Resolver.Apply(new DamageInfo(71, 1, target, 30f, DamageType.Explosion, Vector3.zero, 3, true, true, "rocket")));
            Assert.Greater(style.Value - first, 30f);
            Assert.AreEqual("C", style.Rank);
            Assert.AreEqual(50f, target.Current, .001f);
            float beforeDecay = style.Value;
            style.Tick(5f);
            Assert.Less(style.Value, beforeDecay);
            attacker.ReceiveConfirmed(100f);
            Assert.AreEqual(0f, style.Value, .001f);
        }

        [TearDown]
        public void Cleanup()
        {
            for (int i = 0; i < trash.Count; i++)
            {
                if (trash[i] != null)
                {
                    Object.Destroy(trash[i]);
                }
            }

            trash.Clear();
        }

        [UnityTest]
        public IEnumerator ShotgunDamagesTheOpenTargetAndNotTheHiddenOne()
        {
            WeaponDefinition weapon = ScriptableObject.CreateInstance<WeaponDefinition>();
            trash.Add(weapon);
            weapon.SetSpread(0f, 1);
            weapon.SetFalloff(20f, 30f, 0.25f, 40f);
            weapon.SetMaxRange(30f);
            weapon.SetAmmo(2, 0, 2, 1);
            weapon.SetFireInterval(0f);
            weapon.SetRecoil(0f);
            HealthComponent open = CreateHealth(new Vector3(700f, 300f, 4f), 50f, 71, 2);
            Box(new Vector3(700f, 300f, 8f), new Vector3(3f, 3f, 0.5f));
            HealthComponent hidden = CreateHealth(new Vector3(700f, 300f, 11f), 50f, 72, 2);
            GameObject shooter = new GameObject("play-shooter");
            trash.Add(shooter);
            shooter.transform.position = new Vector3(700f, 300f, 0f);
            WeaponController weapons = shooter.AddComponent<WeaponController>();
            weapons.LoadForTests(new[] { weapon });
            PlayerImpactFeedback feedback = shooter.AddComponent<PlayerImpactFeedback>();
            PlayerCombat combat = shooter.AddComponent<PlayerCombat>();
            combat.BindForTests(
                weapons,
                shooter.AddComponent<DamageResolverHost>(),
                feedback,
                null,
                null,
                null);
            yield return new WaitForFixedUpdate();
            combat.FireFrom(shooter.transform.position, Vector3.forward, 4);
            Assert.Less(open.Current, 50f);
            Assert.AreEqual(50f, hidden.Current, 0.001f);
            Assert.Greater(feedback.TargetConfirms, 0);
            open.gameObject.SetActive(false);
            combat.FireFrom(shooter.transform.position, Vector3.forward, 5);
            Assert.Greater(feedback.WorldMarks, 0);
        }

        [UnityTest]
        public IEnumerator RocketMovesAndSparesTheCoveredTarget()
        {
            WeaponDefinition weapon = ScriptableObject.CreateInstance<WeaponDefinition>();
            trash.Add(weapon);
            weapon.SetDelivery(WeaponDelivery.Projectile);
            weapon.SetSpeed(20f);
            weapon.SetBlast(6.5f, 70f, 0.2f);
            weapon.SetAmmo(1, 0, 1, 1);
            HealthComponent open = CreateHealth(new Vector3(735f, 320f, 2.4f), 90f, 81, 2);
            HealthComponent covered = CreateHealth(new Vector3(730f, 320f, 7f), 90f, 82, 2);
            HealthComponent shooter = CreateHealth(new Vector3(730f, 320f, -1.2f), 90f, 80, 1);
            Box(new Vector3(730f, 320f, 4.2f), new Vector3(2f, 3f, 1f));
            GameObject host = new GameObject("play-rocket");
            trash.Add(host);
            WeaponController weapons = host.AddComponent<WeaponController>();
            weapons.LoadForTests(new[] { weapon });
            LocalProjectileSpawner spawner = host.AddComponent<LocalProjectileSpawner>();
            PlayerCombat combat = host.AddComponent<PlayerCombat>();
            combat.BindForTests(
                weapons,
                host.AddComponent<DamageResolverHost>(),
                host.AddComponent<PlayerImpactFeedback>(),
                spawner,
                shooter,
                null);
            combat.FireFrom(new Vector3(730f, 320f, 0f), Vector3.forward, 1);
            for (int i = 0; i < 25; i++)
            {
                yield return new WaitForFixedUpdate();
            }

            Assert.Less(open.Current, 90f);
            Assert.AreEqual(90f, covered.Current, 0.001f);
            Assert.Less(shooter.Current, 90f);
        }

        HealthComponent CreateHealth(Vector3 position, float max, int id, int team)
        {
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            trash.Add(body);
            body.transform.position = position;
            HealthProfile profile = ScriptableObject.CreateInstance<HealthProfile>();
            trash.Add(profile);
            profile.SetMaxHealth(max);
            HealthComponent health = body.AddComponent<HealthComponent>();
            health.UseProfile(profile);
            health.SetStableId(id);
            health.SetTeam(team);
            return health;
        }

        void Box(Vector3 position, Vector3 scale)
        {
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            trash.Add(body);
            body.transform.position = position;
            body.transform.localScale = scale;
        }
    }
}
