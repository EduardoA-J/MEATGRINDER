using UnityEngine;

namespace Meatgrinder.Combat
{
    [CreateAssetMenu(menuName = "MEATGRINDER/Style tuning")]
    public sealed class StyleTuning : ScriptableObject
    {
        // PENDIENTE: proposed presentation-only values; playtest and approve.
        [Min(0)] public float PointsPerDamage = 1f;
        [Min(0)] public float KillBonus = 25f;
        [Min(0)] public float VarietyBonus = 15f;
        [Min(0)] public float VarietyCooldown = 2f;
        [Min(0)] public float DecayDelay = 3f;
        [Min(0)] public float DecayPerSecond = 10f;
        [Min(1)] public float Maximum = 300f;
        [Range(0, 1)] public float RankC = .2f;
        [Range(0, 1)] public float RankB = .4f;
        [Range(0, 1)] public float RankA = .6f;
        [Range(0, 1)] public float RankS = .8f;
    }
}
