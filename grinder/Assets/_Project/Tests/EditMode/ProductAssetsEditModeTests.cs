using Meatgrinder.Players;
using Meatgrinder.Combat;
using Meatgrinder.Presentation;
using Meatgrinder.Pickups;
using Meatgrinder.Weapons;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Meatgrinder.Tests
{
    public sealed class ProductAssetsEditModeTests
    {
        [Test]
        public void AdditionalWeaponsUseIndependentInventoryAndStableSlots()
        {
            const string root = "Assets/_Project/02_ScriptableObjects/";
            var gun = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(root + "Weapons/MachineGun.asset");
            var super = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(root + "Weapons/SuperShotgun.asset");
            var lightning = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(root + "Weapons/LightningGun.asset");
            Assert.NotNull(gun); Assert.NotNull(super); Assert.NotNull(lightning);
            Assert.IsTrue(gun.Automatic); Assert.IsFalse(super.Automatic); Assert.IsTrue(lightning.Automatic);
            var go = new GameObject("Weapon inventory test");
            try
            {
                var inventory = go.AddComponent<WeaponController>();
                // Pickups can arrive in any order; slot identity must not depend on inventory index.
                inventory.TryGrant(lightning, 20);
                inventory.TryGrant(gun, 20);
                inventory.TryGrant(super, 8);
                Assert.AreEqual(5, WeaponController.SlotForWeapon(lightning.WeaponId));
                Assert.AreEqual(3, WeaponController.SlotForWeapon(gun.WeaponId));
                Assert.AreEqual(4, WeaponController.SlotForWeapon(super.WeaponId));
                Assert.IsTrue(inventory.SelectWeapon(WeaponController.WeaponForSlot(3)));
                inventory.Tick(1f);
                int before = inventory.Loaded;
                Assert.IsTrue(inventory.TryBeginShot().Accepted);
                Assert.AreEqual(before - gun.AmmoPerShot, inventory.Loaded);
                Assert.IsFalse(inventory.TryBeginShot().Accepted);
                inventory.Tick(gun.FireInterval + .01f);
                Assert.IsTrue(inventory.TryBeginShot().Accepted);
                Assert.IsTrue(inventory.SelectWeapon(WeaponController.WeaponForSlot(4)));
                inventory.Tick(1f);
                Assert.AreEqual(super.StartingLoaded, inventory.Loaded);
                Assert.IsTrue(inventory.TryBeginShot().Accepted);
                Assert.IsTrue(inventory.SelectWeapon(WeaponController.WeaponForSlot(5)));
                inventory.Tick(1f);
                Assert.AreEqual(lightning.StartingLoaded, inventory.Loaded);
                Assert.IsTrue(inventory.TryBeginShot().Accepted);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void BaselineWeaponsLeaveAnUnarmoredPlayerTimeToRespond()
        {
            const string root = "Assets/_Project/02_ScriptableObjects/";
            var shotgun = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(root + "Weapons/Shotgun.asset");
            var rocket = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(root + "Weapons/RocketLauncher.asset");
            var light = AssetDatabase.LoadAssetAtPath<MeleeTuning>(root + "Players/DemonLightMelee.asset");
            var heavy = AssetDatabase.LoadAssetAtPath<MeleeTuning>(root + "Players/DemonHeavyMelee.asset");
            var human = AssetDatabase.LoadAssetAtPath<HealthProfile>(root + "Combat/HealthHuman.asset");
            Assert.NotNull(shotgun); Assert.NotNull(rocket); Assert.NotNull(light); Assert.NotNull(heavy); Assert.NotNull(human);

            var targetObject = new GameObject("Balance target");
            try
            {
                var target = targetObject.AddComponent<HealthComponent>();
                target.SetProfile(human);
                target.SetStableId(1001);
                target.SetTeam(2);
                target.RespawnAtFullHealth();
                var resolver = new DamageResolver();
                float closeShot = shotgun.DamageAt(0f) * shotgun.PelletCount;
                Assert.IsTrue(resolver.Apply(new DamageInfo(1, 1, target, closeShot, DamageType.Hitscan, Vector3.zero, 1, true, true, shotgun.WeaponId)));
                Assert.IsTrue(resolver.Apply(new DamageInfo(1, 1, target, closeShot, DamageType.Hitscan, Vector3.zero, 2, true, true, shotgun.WeaponId)));
                Assert.IsTrue(target.IsAlive, "Two full unboosted shotgun hits must leave a fresh human alive.");
                Assert.IsTrue(resolver.Apply(new DamageInfo(1, 1, target, closeShot, DamageType.Hitscan, Vector3.zero, 3, true, true, shotgun.WeaponId)));
                Assert.IsFalse(target.IsAlive);

                target.RespawnAtFullHealth();
                Assert.IsTrue(resolver.Apply(new DamageInfo(1, 1, target, rocket.BlastAmount(0f), DamageType.Explosion, Vector3.zero, 4, true, true, rocket.WeaponId)));
                Assert.IsTrue(target.IsAlive, "An unboosted maximum rocket blast must not kill a fresh human.");
                Assert.Less(light.Damage * 4f, human.MaxHealth);
                Assert.Less(heavy.Damage * 2f, human.MaxHealth);

                target.RespawnAtFullHealth();
                target.AddArmor(25f);
                Assert.IsTrue(resolver.Apply(new DamageInfo(1, 1, target, closeShot, DamageType.Hitscan, Vector3.zero, 5, true, true, shotgun.WeaponId)));
                Assert.AreEqual(human.MaxHealth - closeShot * 0.5f, target.Current, 0.001f);
                Assert.AreEqual(25f - closeShot * 0.5f, target.Armor, 0.001f);
            }
            finally
            {
                Object.DestroyImmediate(targetObject);
            }
        }

        [Test]
        public void ProductPrefabHasTuningIconsAmmoAndProjectileAssets()
        {
            const string root = "Assets/_Project/";
            var player = AssetDatabase.LoadAssetAtPath<GameObject>(root + "03_Prefabs/Players/LocalPlayer.prefab");
            Assert.NotNull(player);
            foreach (var component in new Component[] { player.GetComponent<PlayerLife>(), player.GetComponent<PlayerMelee>(), player.GetComponent<PlayerVoidFall>() })
            {
                Assert.NotNull(component);
                Assert.NotNull(new SerializedObject(component).FindProperty("tuning").objectReferenceValue, component.GetType().Name);
            }
            var theme = AssetDatabase.LoadAssetAtPath<PresentationTheme>(root + "02_ScriptableObjects/Presentation/ProductTheme.asset");
            for (int i = 0; i < 6; i++) Assert.NotNull(theme.Icon((PowerUpType)i), "Power icon " + i);
            var rocket = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(root + "02_ScriptableObjects/Weapons/RocketLauncher.asset");
            Assert.NotNull(rocket.ProjectilePrefab); Assert.NotNull(rocket.ShotSound);
            Assert.NotNull(player.GetComponentInChildren<WeaponVisualRig>(true));
            Assert.NotNull(new SerializedObject(player.GetComponent<PlayerCombat>()).FindProperty("projectileMuzzle").objectReferenceValue);
        }
    }
}
