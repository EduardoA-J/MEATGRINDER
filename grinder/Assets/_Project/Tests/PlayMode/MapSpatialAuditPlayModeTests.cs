using System.Collections;
using System.Linq;
using Meatgrinder.Pickups;
using Meatgrinder.Weapons;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Meatgrinder.Tests
{
    public sealed class MapSpatialAuditPlayModeTests
    {
        // Diagnostic evidence, not proof that routes are traversable in live combat.
        [UnityTest]
        public IEnumerator ReportSpawnSightlinesAndPickupSupportInAllMaps()
        {
            string[] names = { "M01_TheSlaughterhouse", "M02_CastleOfTheDamned", "M03_RuinsOfTheForgotten", "M04_TheLongestVoid" };
            foreach (string name in names)
            {
                var load = SceneManager.LoadSceneAsync(name, LoadSceneMode.Single);
                Assert.IsNotNull(load, name);
                while (!load.isDone) yield return null;
                yield return new WaitForFixedUpdate();
                var markers = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None);
                var humans = markers.Where(t => t.name.StartsWith("Spawn_Human_")).OrderBy(t => t.name).ToArray();
                var monsters = markers.Where(t => t.name.StartsWith("Spawn_Monster_")).OrderBy(t => t.name).ToArray();
                Assert.GreaterOrEqual(humans.Length, 2, name);
                Assert.GreaterOrEqual(monsters.Length, 2, name);
                Debug.Log("[Map audit] " + name);
                foreach (var human in humans)
                foreach (var monster in monsters)
                {
                    Vector3 from = human.position + Vector3.up * 1.2f;
                    Vector3 delta = monster.position + Vector3.up * 1.2f - from;
                    var hits = Physics.RaycastAll(from, delta.normalized, delta.magnitude,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    bool covered = hits.Any(h => h.collider.GetComponentInParent<Meatgrinder.Combat.HealthComponent>() == null);
                    Debug.Log("  sight " + human.name + " -> " + monster.name + ": " + (covered ? "covered" : "EXPOSED"));
                    Assert.IsTrue(covered, name + ": " + human.name + " can see " + monster.name);
                }
                var barrels = Object.FindObjectsByType<ExplosiveBarrel>(FindObjectsSortMode.None);
                Assert.AreEqual(1, barrels.Length, name + ": expected one contest barrel");
                var barrelHealth = barrels[0].GetComponent<Meatgrinder.Combat.HealthComponent>();
                Assert.IsNotNull(barrelHealth);
                Assert.Greater(barrelHealth.Max, 0f);
                foreach (var spawn in humans.Concat(monsters))
                    Assert.GreaterOrEqual(Vector3.Distance(spawn.position, barrels[0].transform.position), 8f, name + ": barrel near " + spawn.name);
                var pickups = Object.FindObjectsByType<PickupController>(FindObjectsSortMode.None);
                Assert.Greater(pickups.Length, 0, name);
                foreach (var pickup in pickups)
                    Assert.GreaterOrEqual(Vector3.Distance(pickup.transform.position, barrels[0].transform.position), 4f, name + ": barrel near " + pickup.name);
                foreach (string weapon in new[] { "MachineGun", "SuperShotgun", "LightningGun" })
                {
                    var matching = pickups.Where(p => p.name == "Supply_" + weapon).ToArray();
                    Assert.AreEqual(1, matching.Length, name + ": expected one pickup for " + weapon);
                    Assert.IsNotNull(matching[0].Definition, name + ": missing definition for " + weapon);
                    Assert.IsNotNull(matching[0].Definition.Weapon, name + ": missing weapon for " + weapon);
                }
                foreach (var item in pickups.OrderBy(p => p.name))
                {
                    Vector3 p = item.transform.position;
                    var hits = Physics.RaycastAll(p + Vector3.up * 0.1f, Vector3.down, 5f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    var ground = hits.Where(h => h.collider.GetComponentInParent<PickupController>() == null &&
                        h.collider.GetComponentInParent<Meatgrinder.Combat.HealthComponent>() == null)
                        .OrderBy(h => h.distance).FirstOrDefault();
                    Debug.Log("  pickup " + item.name + " @ " + p + ": " +
                        (ground.collider != null ? "support " + ground.distance.ToString("F2") + "m " + ground.collider.name : "NO SUPPORT WITHIN 5m"));
                    if (item.name == "Supply_MachineGun" || item.name == "Supply_SuperShotgun" || item.name == "Supply_LightningGun" ||
                        item.name == "Pickup_Regeneration_Bowl" || item.name == "Pickup_Haste_Bridge" ||
                        item.name == "Pickup_Invulnerability_Terrace" || item.name == "Pickup_Invulnerability_Core" ||
                        item.name == "Pickup_Megahealth_High")
                    {
                        Assert.IsNotNull(ground.collider, name + ": " + item.name + " has no floor");
                        Assert.Less(ground.distance, 1f, name + ": " + item.name + " is suspended above its floor");
                    }
                }
            }
        }
    }
}

