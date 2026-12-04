using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace Meatgrinder.Presentation
{
    // This gate is a client-side product switch, not an authorization boundary.
    // The service must enforce identity and its own independent admission policy.
    public interface IRankedQueueAdmission
    {
        bool CanEnterQueue { get; }
    }

    [Serializable]
    public sealed class RankedQueueStatus
    {
        public string state;
        public string match_id;
        public string region;
        public int size;
        public int team;
        public long queued_at;
    }

    public sealed class RankedQueueClient : MonoBehaviour
    {
        [Serializable] sealed class EnqueueRequest
        {
            public string season;
            public string region;
            public int size;
            public int latency_ms;
        }

        Uri endpoint;
        IRankedIdentityProvider identity;
        IRankedQueueAdmission admission;

        public bool Configure(string serviceUrl, IRankedIdentityProvider provider, IRankedQueueAdmission gate = null,
            bool allowLoopbackDevelopment = false)
        {
            StopAllCoroutines();
            endpoint = null;
            identity = null;
            admission = null;
            if (!Uri.TryCreate(serviceUrl, UriKind.Absolute, out var uri) || provider == null ||
                !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) ||
                (uri.Scheme != Uri.UriSchemeHttps && !(allowLoopbackDevelopment && uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)))
                return false;
            endpoint = uri;
            identity = provider;
            admission = gate;
            return true;
        }

        // The caller receives a failure code and never a raw server body or credential.
        public bool EnterQueue(string season, string region, int teamSize, int latencyMs,
            Action<RankedQueueStatus, string> completed)
        {
            if (admission == null || !admission.CanEnterQueue || string.IsNullOrWhiteSpace(season) ||
                string.IsNullOrWhiteSpace(region) || (teamSize != 2 && teamSize != 4) || latencyMs < 0)
                return Reject(completed, "unavailable");
            var request = new EnqueueRequest { season = season, region = region, size = teamSize, latency_ms = latencyMs };
            return Send("POST", "/v1/queue", JsonUtility.ToJson(request), completed);
        }

        public bool GetQueue(string season, Action<RankedQueueStatus, string> completed)
        {
            if (string.IsNullOrWhiteSpace(season)) return Reject(completed, "invalid_request");
            return Send("GET", "/v1/queue?season=" + Uri.EscapeDataString(season), null, completed);
        }

        public bool LeaveQueue(string season, Action<RankedQueueStatus, string> completed)
        {
            if (string.IsNullOrWhiteSpace(season)) return Reject(completed, "invalid_request");
            return Send("DELETE", "/v1/queue?season=" + Uri.EscapeDataString(season), null, completed);
        }

        bool Send(string method, string path, string body, Action<RankedQueueStatus, string> completed)
        {
            if (endpoint == null || identity == null || !identity.TryGetAccessToken(out var token) || string.IsNullOrWhiteSpace(token))
                return Reject(completed, "identity_unavailable");
            StartCoroutine(Request(method, path, body, token, completed));
            return true;
        }

        IEnumerator Request(string method, string path, string body, string token, Action<RankedQueueStatus, string> completed)
        {
            using (var request = new UnityWebRequest(new Uri(endpoint, path), method))
            {
                request.downloadHandler = new DownloadHandlerBuffer();
                if (body != null)
                {
                    request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                    request.SetRequestHeader("Content-Type", "application/json");
                }
                request.SetRequestHeader("Authorization", "Bearer " + token);
                request.timeout = 5;
                request.redirectLimit = 0;
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    completed?.Invoke(null, request.responseCode == 401 ? "unauthorized" :
                        request.responseCode == 503 ? "unavailable" : "request_failed");
                    yield break;
                }
                RankedQueueStatus result = null;
                try { result = JsonUtility.FromJson<RankedQueueStatus>(request.downloadHandler.text); }
                catch (ArgumentException) { }
                if (result == null || (result.state != "idle" && result.state != "queued" && result.state != "assigned"))
                    completed?.Invoke(null, "invalid_response");
                else completed?.Invoke(result, null);
            }
        }

        static bool Reject(Action<RankedQueueStatus, string> completed, string error)
        {
            completed?.Invoke(null, error);
            return false;
        }
    }
}
