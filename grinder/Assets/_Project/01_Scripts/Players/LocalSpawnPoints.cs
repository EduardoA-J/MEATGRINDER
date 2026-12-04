using Meatgrinder.Combat;
using UnityEngine;

namespace Meatgrinder.Players
{
    public sealed class LocalSpawnPoints : MonoBehaviour
    {
        [SerializeField] private Transform[] points;
        [SerializeField] private float voidHeight = -15f;
        public float VoidHeight => voidHeight;
        public Transform[] Points => points;

        public void SetPoints(Transform[] value) => points = value;

        public Transform Choose(Vector3 deathPosition, Transform previous, Transform body, float height, float radius)
        {
            return ChooseInternal(deathPosition, previous, body, height, radius, true);
        }

        // Initial spawn uses the same enemy-aware ranking as respawn, without a death location.
        public Transform ChooseInitial(Transform body, int teamId, float height, float radius)
        {
            return ChooseInternal(Vector3.zero, null, body, height, radius, false, teamId);
        }

        Transform ChooseInternal(Vector3 deathPosition, Transform previous, Transform body, float height,
            float radius, bool avoidDeath, int initialTeam = 0)
        {
            Transform best = null;
            int bestVisible = int.MaxValue;
            float bestThreatDistance = -1f;
            float bestDeathDistance = -1f;
            if (points == null) return null;
            HealthComponent ownHealth = body != null ? body.GetComponent<HealthComponent>() : null;
            int team = ownHealth != null ? ownHealth.TeamId : initialTeam;
            // A neutral practice target is not an opposing team. Restrict this policy to
            // assigned competitive teams and to the scene that owns the spawn group.
            HealthComponent[] combatants = team > 0
                ? Object.FindObjectsByType<HealthComponent>(FindObjectsSortMode.None)
                : System.Array.Empty<HealthComponent>();
            foreach (Transform point in points)
            {
                if (point == null || point == previous) continue;
                float deathDistance = (point.position - deathPosition).sqrMagnitude;
                if (avoidDeath && deathDistance < 1f) continue;
                if (!Physics.Raycast(point.position + Vector3.up * 0.1f, Vector3.down, 0.6f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                if (!IsClear(point.position, body, height, radius)) continue;

                int visible = 0;
                float nearest = float.PositiveInfinity;
                foreach (HealthComponent enemy in combatants)
                {
                    if (enemy == null || !enemy.IsAlive || enemy.TeamId <= 0 || enemy.TeamId == team ||
                        enemy.gameObject.scene != gameObject.scene || (body != null && enemy.transform.IsChildOf(body))) continue;
                    Vector3 from = point.position + Vector3.up * Mathf.Min(height * 0.75f, 1.5f);
                    Vector3 to = enemy.transform.position + Vector3.up * 1.2f;
                    nearest = Mathf.Min(nearest, (to - from).sqrMagnitude);
                    if (!HasCover(from, to, body)) visible++;
                }
                if (visible > bestVisible || (visible == bestVisible && nearest < bestThreatDistance) ||
                    (visible == bestVisible && nearest == bestThreatDistance && deathDistance <= bestDeathDistance)) continue;
                best = point;
                bestVisible = visible;
                bestThreatDistance = nearest;
                bestDeathDistance = deathDistance;
            }
            return best;
        }

        static bool HasCover(Vector3 from, Vector3 to, Transform body)
        {
            Vector3 delta = to - from;
            foreach (RaycastHit hit in Physics.RaycastAll(from, delta.normalized, delta.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (body != null && hit.transform.IsChildOf(body)) continue;
                // Players do not provide reliable world cover for spawn selection.
                if (hit.collider.GetComponentInParent<HealthComponent>() != null) continue;
                return true;
            }
            return false;
        }

        public static bool IsClear(Vector3 position, Transform body, float height, float radius)
        {
            foreach (var hit in Physics.OverlapCapsule(position + Vector3.up * radius,
                position + Vector3.up * (height - radius), radius * 0.95f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (body == null || !hit.transform.IsChildOf(body)) return false;
            return true;
        }
    }
}
