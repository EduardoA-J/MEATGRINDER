using Meatgrinder.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace Meatgrinder.Tests
{
    public sealed class RankedQueueClientTests
    {
        sealed class MissingIdentity : IRankedIdentityProvider
        {
            public bool TryGetAccessToken(out string token) { token = null; return false; }
        }

        [Test]
        public void AdmissionIsClosedAndIdentityIsRequired()
        {
            var gameObject = new GameObject("RankedQueueClientTest");
            try
            {
                var client = gameObject.AddComponent<RankedQueueClient>();
                string error = null;
                Assert.IsFalse(client.Configure("http://example.com", new MissingIdentity()));
                Assert.IsTrue(client.Configure("https://example.com", new MissingIdentity()));
                Assert.IsFalse(client.EnterQueue("season", "region", 2, 20, (_, value) => error = value));
                Assert.AreEqual("unavailable", error);
                Assert.IsFalse(client.GetQueue("season", (_, value) => error = value));
                Assert.AreEqual("identity_unavailable", error);
                Assert.IsFalse(client.LeaveQueue("", (_, value) => error = value));
                Assert.AreEqual("invalid_request", error);
            }
            finally { Object.DestroyImmediate(gameObject); }
        }
    }
}
