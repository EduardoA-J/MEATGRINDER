using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

namespace Meatgrinder.Presentation
{
    public interface IRankedIdentityProvider
    {
        bool TryGetAccessToken(out string token);
    }

    public sealed class RankedAvailabilityClient : MonoBehaviour
    {
        [Serializable] sealed class ReadinessResponse { public bool ranked_available; }

        IRankedIdentityProvider identity;
        Uri endpoint;
        public string Status { get; private set; } = "RANKED NO DISPONIBLE";
        public event Action<string> StatusChanged;

        // A real identity integration must supply a short-lived token in memory.
        // This probe never enables admission: the complete Ranked flow is not integrated.
        public bool Configure(string serviceUrl, IRankedIdentityProvider provider, bool allowLoopbackDevelopment = false)
        {
            StopAllCoroutines();
            endpoint = null;
            identity = null;
            SetStatus("RANKED NO DISPONIBLE");
            if (!Uri.TryCreate(serviceUrl, UriKind.Absolute, out var uri) || provider == null ||
                !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) ||
                (uri.Scheme != Uri.UriSchemeHttps && !(allowLoopbackDevelopment && uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)))
                return false;
            endpoint = uri;
            identity = provider;
            return true;
        }

        public void CheckAvailability()
        {
            StopAllCoroutines();
            SetStatus("RANKED NO DISPONIBLE");
            if (endpoint == null || identity == null || !identity.TryGetAccessToken(out var token) || string.IsNullOrWhiteSpace(token)) return;
            StartCoroutine(Probe(token));
        }

        IEnumerator Probe(string token)
        {
            var target = new Uri(endpoint, "/v1/readiness");
            using (var request = UnityWebRequest.Get(target))
            {
                request.SetRequestHeader("Authorization", "Bearer " + token);
                request.timeout = 5;
                request.redirectLimit = 0;
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success) yield break;
                ReadinessResponse response;
                try { response = JsonUtility.FromJson<ReadinessResponse>(request.downloadHandler.text); }
                catch (ArgumentException) { yield break; }
                if (response != null && response.ranked_available)
                    SetStatus("RANKED NO DISPONIBLE · INTEGRACIÓN PENDIENTE");
            }
        }

        void SetStatus(string status)
        {
            Status = status;
            StatusChanged?.Invoke(status);
        }
    }
}
