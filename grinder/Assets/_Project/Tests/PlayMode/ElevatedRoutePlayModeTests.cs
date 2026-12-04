using System.Collections;
using Meatgrinder.Movement;
using Meatgrinder.Players;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Meatgrinder.Tests
{
    public sealed class ElevatedRoutePlayModeTests
    {
        [UnityTest]
        public IEnumerator RuinsWestTempleStairsReachTheBridge()
        {
            yield return Load("M03_RuinsOfTheForgotten");
            yield return Walk(new Vector3(-8f, 3.65f, 62f), Quaternion.identity,
                p => p.z >= 68.2f && p.y >= 7f, "M03 west bridge stairs");
        }

        [UnityTest]
        public IEnumerator RuinsEastTempleStairsReachTheBridge()
        {
            yield return Load("M03_RuinsOfTheForgotten");
            yield return Walk(new Vector3(8f, 3.65f, 62f), Quaternion.identity,
                p => p.z >= 68.2f && p.y >= 7f, "M03 east bridge stairs");
        }

        [UnityTest]
        public IEnumerator VoidEastStairsReachTheRaisedIsland()
        {
            yield return Load("M04_TheLongestVoid");
            yield return Walk(new Vector3(26f, 6.05f, 2f), Quaternion.Euler(0f, 90f, 0f),
                p => p.x >= 34.5f && p.y >= 10f, "M04 east island stairs");
        }

        [UnityTest]
        public IEnumerator VoidSatelliteStairsReachTheRaisedIsland()
        {
            yield return Load("M04_TheLongestVoid");
            yield return Walk(new Vector3(15f, 6.05f, 36f), Quaternion.Euler(0f, 90f, 0f),
                p => p.x >= 22.5f && p.y >= 10f, "M04 satellite stairs");
        }

        [UnityTest]
        public IEnumerator VoidCrownStairsReachTheCrown()
        {
            yield return Load("M04_TheLongestVoid");
            yield return Walk(new Vector3(-1.3f, 6.05f, 31f), Quaternion.identity,
                p => p.z >= 38.5f && p.y >= 10.3f, "M04 crown stairs");
        }

        static IEnumerator Load(string sceneName)
        {
            AsyncOperation operation = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            Assert.IsNotNull(operation);
            while (!operation.isDone) yield return null;
            yield return new WaitForFixedUpdate();
        }

        static IEnumerator Walk(Vector3 start, Quaternion facing, System.Func<Vector3, bool> reached, string route)
        {
            var player = GameObject.Find("LocalPlayer");
            Assert.IsNotNull(player);
            var movement = player.GetComponent<PlayerMovement>();
            var controller = player.GetComponent<CharacterController>();
            Assert.IsNotNull(movement);
            Assert.IsNotNull(controller);
            var input = player.GetComponent<RouteInput>() ?? player.AddComponent<RouteInput>();
            movement.SetPlanarInput(input);
            input.Move = Vector2.zero;
            controller.enabled = false;
            player.transform.SetPositionAndRotation(start, facing);
            player.GetComponent<PlayerLook>()?.ResetLook(facing);
            controller.enabled = true;
            movement.ResetMotion();
            Physics.SyncTransforms();
            yield return new WaitForFixedUpdate();
            input.Move = Vector2.up;
            bool success = false;
            for (int frame = 0; frame < 200; frame++)
            {
                yield return new WaitForFixedUpdate();
                if (reached(player.transform.position)) { success = true; break; }
            }
            input.Move = Vector2.zero;
            Assert.IsTrue(success, route + " did not reach the destination; final position " + player.transform.position);
        }

        sealed class RouteInput : MonoBehaviour, IPlanarInput
        {
            public Vector2 Move { get; set; }
            public bool JumpHeld => false;
            public Vector2 LookDelta => Vector2.zero;
        }
    }
}
