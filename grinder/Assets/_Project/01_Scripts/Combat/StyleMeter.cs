using UnityEngine;

namespace Meatgrinder.Combat
{
    // Presentation feedback from confirmed combat only; never changes damage or match scoring.
    public sealed class StyleMeter : MonoBehaviour
    {
        [SerializeField] StyleTuning tuning;
        DamageResolver resolver;
        HealthComponent health;
        string lastWeapon;
        float sinceEvent, lastVariety = float.NegativeInfinity;
        public float Value { get; private set; }
        public float Maximum => tuning != null ? Mathf.Max(1, tuning.Maximum) : 300f;
        public int RankIndex => Value >= Maximum * (tuning != null ? tuning.RankS : .8f) ? 4 :
            Value >= Maximum * (tuning != null ? tuning.RankA : .6f) ? 3 :
            Value >= Maximum * (tuning != null ? tuning.RankB : .4f) ? 2 :
            Value >= Maximum * (tuning != null ? tuning.RankC : .2f) ? 1 : 0;
        public string Rank => RankLabel(RankIndex);
        public static string RankLabel(int rank) => rank switch { 4 => "S", 3 => "A", 2 => "B", 1 => "C", _ => "D" };

        void Awake()
        {
            if (tuning == null) tuning = Resources.Load<StyleTuning>("StyleTuning");
            resolver = GetComponent<DamageResolverHost>()?.Resolver;
            health = GetComponent<HealthComponent>();
        }
        void OnEnable()
        {
            if (resolver != null) { resolver.Confirmed += OnConfirmed; resolver.Killed += OnKilled; }
            if (health != null) health.Died += ResetStyle;
        }
        void OnDisable()
        {
            if (resolver != null) { resolver.Confirmed -= OnConfirmed; resolver.Killed -= OnKilled; }
            if (health != null) health.Died -= ResetStyle;
        }
        void FixedUpdate() => Tick(Time.fixedDeltaTime);
        public void Tick(float seconds)
        {
            if (seconds <= 0f) return;
            float before = sinceEvent;
            sinceEvent += seconds;
            float delay = tuning != null ? tuning.DecayDelay : 3f;
            float decayTime = Mathf.Max(0f, sinceEvent - delay) - Mathf.Max(0f, before - delay);
            Value = Mathf.Max(0f, Value - decayTime * (tuning != null ? tuning.DecayPerSecond : 10f));
        }
        bool Enemy(DamageInfo hit) => health != null && hit.AttackerId == health.StableId &&
            hit.Target != null && hit.AttackerId != hit.Target.StableId && hit.Type != DamageType.Void &&
            !(hit.Target is HealthComponent target && target.GetComponent<IConfirmedDeathReaction>() != null) &&
            (hit.AttackerTeam == 0 || hit.Target.TeamId != hit.AttackerTeam);
        void OnConfirmed(DamageInfo hit, float amount)
        {
            if (!Enemy(hit)) return;
            float points = amount * (tuning != null ? tuning.PointsPerDamage : 1f);
            float cooldown = tuning != null ? tuning.VarietyCooldown : 2f;
            if (!string.IsNullOrEmpty(lastWeapon) && lastWeapon != hit.WeaponId && Time.time - lastVariety >= cooldown)
            {
                points += tuning != null ? tuning.VarietyBonus : 15f;
                lastVariety = Time.time;
            }
            lastWeapon = hit.WeaponId;
            Value = Mathf.Clamp(Value + points, 0f, Maximum);
            sinceEvent = 0f;
        }
        void OnKilled(DamageInfo hit)
        {
            if (Enemy(hit)) Value = Mathf.Min(Maximum, Value + (tuning != null ? tuning.KillBonus : 25f));
        }
        public void ResetStyle() { Value = 0f; sinceEvent = 0f; lastWeapon = null; lastVariety = float.NegativeInfinity; }
    }
}
