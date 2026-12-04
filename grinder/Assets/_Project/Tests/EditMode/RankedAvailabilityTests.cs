using Meatgrinder.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace Meatgrinder.Tests
{
    public sealed class RankedAvailabilityTests
    {
        sealed class TestIdentity : IRankedIdentityProvider
        {
            public bool TryGetAccessToken(out string token) { token = null; return false; }
        }

        [Test]
        public void RankedRemainsUnavailableUntilRealIntegration()
        {
            var gameObject = new GameObject("RankedAvailabilityTest");
            try
            {
                var client = gameObject.AddComponent<RankedAvailabilityClient>();
                Assert.AreEqual("RANKED NO DISPONIBLE", client.Status);
                Assert.IsFalse(client.Configure("http://example.com", new TestIdentity()));
                Assert.IsFalse(client.Configure("https://example.com", null));
                Assert.IsFalse(client.Configure("http://127.0.0.1:8000", new TestIdentity()));
                Assert.IsTrue(client.Configure("http://127.0.0.1:8000", new TestIdentity(), true));
                client.CheckAvailability();
                Assert.AreEqual("RANKED NO DISPONIBLE", client.Status);
            }
            finally { Object.DestroyImmediate(gameObject); }
        }
    }
}
