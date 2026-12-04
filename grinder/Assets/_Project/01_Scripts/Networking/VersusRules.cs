using UnityEngine;

namespace Meatgrinder.Networking
{
    [CreateAssetMenu(menuName = "MEATGRINDER/Versus rules")]
    public sealed class VersusRules : ScriptableObject
    {
        // PENDIENTE (D-05 / D-14): values for product iteration.
        [Min(1)] public int RoundSeconds = 300;
        [Min(1)] public int ContinuousKillLimit = 20;
        [Range(1, 4)] public int PlayersPerTeam = 2;
        [Min(5)] public int SceneTimeoutSeconds = 45;
        [Tooltip("Presentation only. Feet at origin, +Z forward, +Y up. PENDIENTE: final Marine model.")]
        public GameObject MarineVisualPrefab;
        [Tooltip("Host-validated hitscan rewind limit. PENDIENTE: latency/balance playtest.")]
        [Range(0, .3f)] public float MaxHitscanRewindSeconds = .2f;
        [Tooltip("PENDIENTE: contribution window for assists, seconds before a confirmed kill.")]
        [Min(0)] public float AssistWindowSeconds = 8f;
        [Tooltip("PENDIENTE: minimum effective health and armor damage in the assist window.")]
        [Min(0)] public float AssistMinimumDamage = 20f;
        [Tooltip("Clean prefab source; avoids cloning runtime HUD/audio from an awakened scene player.")]
        public GameObject CombatantPrefab;
        [Tooltip("Room codes are scoped to a Photon region. PENDIENTE: deployment region review.")]
        public string DefaultRegion = "cae";
    }
}
