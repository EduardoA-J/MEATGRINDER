using System.Collections;
using Meatgrinder.Combat;
using Meatgrinder.Players;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Meatgrinder.Tests
{
    public sealed class SpawnSafetyPlayModeTests
    {
        [UnityTest]
        public IEnumerator SpawnPrefersCoverThenDistanceFromLiveOpponents()
        {
            var root = new GameObject("SpawnSafetyTest");
            try
            {
                var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.transform.SetParent(root.transform);
                floor.transform.position = new Vector3(0, -0.5f, 0);
                floor.transform.localScale = new Vector3(50, 1, 50);
                var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.transform.SetParent(root.transform);
                wall.transform.position = new Vector3(0, 1, 5);
                wall.transform.localScale = new Vector3(2, 3, 1);
                var covered = new GameObject("Covered").transform;
                covered.SetParent(root.transform);
                covered.position = Vector3.zero;
                var exposed = new GameObject("Exposed").transform;
                exposed.SetParent(root.transform);
                exposed.position = new Vector3(10, 0, 0);
                var enemy = new GameObject("Enemy");
                enemy.transform.SetParent(root.transform);
                enemy.transform.position = new Vector3(0, 0, 10);
                enemy.AddComponent<HealthComponent>().SetTeam(2);
                var points = root.AddComponent<LocalSpawnPoints>();
                points.SetPoints(new[] { covered, exposed });
                Physics.SyncTransforms();
                Assert.AreSame(covered, points.ChooseInitial(null, 1, 1.8f, 0.4f));
                wall.SetActive(false);
                Physics.SyncTransforms();
                Assert.AreSame(exposed, points.ChooseInitial(null, 1, 1.8f, 0.4f));
                Assert.AreSame(covered, points.Choose(new Vector3(10, 0, 0), exposed, null, 1.8f, 0.4f));
            }
            finally { Object.Destroy(root); }
            yield return null;
        }
    }
}
