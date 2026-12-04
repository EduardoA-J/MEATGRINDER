using Meatgrinder.Combat;
using UnityEngine;

namespace Meatgrinder.Weapons
{
    [RequireComponent(typeof(HealthComponent))]
    public sealed class ExplosiveBarrel : MonoBehaviour, IConfirmedDeathReaction
    {
        [SerializeField] WeaponDefinition blast;
        [SerializeField] HealthProfile healthProfile;
        static ulong nextExplosion = 1;
        public bool Destroyed { get; private set; }
        public event System.Action Exploded;
        public static event System.Action<Vector3> PresentationRequested;

        void Awake()
        {
            if (blast == null) blast = Resources.Load<WeaponDefinition>("BarrelBlast");
            if (healthProfile == null) healthProfile = Resources.Load<HealthProfile>("BarrelHealth");
            if (healthProfile != null)
            {
                var health = GetComponent<HealthComponent>();
                health.SetProfile(healthProfile);
                health.RespawnAtFullHealth();
            }
        }

        public void OnConfirmedDeath(DamageInfo cause, DamageResolver resolver)
        {
            if (Destroyed || !cause.HasAuthority || resolver == null || blast == null) return;
            ShowDestroyedReplica();
            Exploded?.Invoke();
            var previousAttacker = resolver.AttackerPowerUps;
            var previousTarget = resolver.TargetPowerUps;
            try
            {
                // Powerups were applied to the triggering hit; do not multiply environmental damage again.
                resolver.AttackerPowerUps = null;
                resolver.TargetPowerUps = null;
                ExplosionQuery.Apply(new ProjectileLaunch
                {
                    Origin = transform.position + Vector3.up * .5f,
                    Weapon = blast,
                    Resolver = resolver,
                    AttackerId = cause.AttackerId,
                    AttackerTeam = cause.AttackerTeam,
                    ConfirmationBase = nextExplosion++,
                    HasAuthority = true,
                    AllowSelfDamage = true
                });
            }
            finally { resolver.AttackerPowerUps = previousAttacker; resolver.TargetPowerUps = previousTarget; }
        }

        public void ShowDestroyedReplica()
        {
            if (Destroyed) return;
            Destroyed = true;
            foreach (var item in GetComponentsInChildren<Renderer>()) item.enabled = false;
            foreach (var item in GetComponentsInChildren<Collider>()) item.enabled = false;
            PresentationRequested?.Invoke(transform.position + Vector3.up * .5f);
        }
    }
}
