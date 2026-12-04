using System.Collections.Generic;
using UnityEngine;

namespace Meatgrinder.Combat
{
    // Local history only. Network authority must supply its own confirmed attack identity.
    public sealed class DamageResolver
    {
        const int HistoryCapacity = 8192;
        readonly HashSet<(int, int, DamageType, string, ulong)> confirmations = new();
        readonly Queue<(int, int, DamageType, string, ulong)> order = new();

        public bool FriendlyFire { get; set; }
        public event System.Action<DamageInfo> Killed;
        public event System.Action<DamageInfo, float> Confirmed;
        public IDamageModifiers AttackerPowerUps { get; set; }
        public IDamageModifiers TargetPowerUps { get; set; }

        public bool Apply(in DamageInfo info)
        {
            if (!info.HasAuthority || info.Target == null || !info.Target.IsAlive ||
                info.Amount <= 0f || float.IsNaN(info.Amount) || float.IsInfinity(info.Amount)) return false;

            bool environmental = info.Type == DamageType.Void;
            bool self = info.AttackerId == info.Target.StableId;
            if (!environmental)
            {
                if (info.ExcludeAttacker && self) return false;
                if (!self && !FriendlyFire && info.AttackerTeam != 0 && info.Target.TeamId == info.AttackerTeam) return false;
                if (info.Target is HealthComponent protectedBody && protectedBody.IsSpawnProtected) return false;
            }

            var key = (info.AttackerId, info.Target.StableId, info.Type, info.WeaponId, info.ConfirmationId);
            if (!confirmations.Add(key)) return false;
            order.Enqueue(key);
            if (order.Count > HistoryCapacity) confirmations.Remove(order.Dequeue());

            float finalDamage = info.Amount;
            if (!environmental)
            {
                if (info.Type == DamageType.Melee && AttackerPowerUps != null)
                    finalDamage *= AttackerPowerUps.GetMeleeMultiplier();
                if (AttackerPowerUps != null && !(self && info.Type == DamageType.Explosion))
                    finalDamage *= AttackerPowerUps.GetDamageMultiplier();
                if (TargetPowerUps != null)
                    finalDamage *= 1f - Mathf.Clamp01(TargetPowerUps.GetDamageReduction());
            }
            if (finalDamage <= 0f) return false;
            var health = info.Target as HealthComponent;
            float before = health != null ? health.Current + health.Armor : 0f;
            if (environmental && info.Target is HealthComponent body) body.ReceiveConfirmed(finalDamage, true);
            else info.Target.ReceiveConfirmed(finalDamage);
            float applied = health != null ? Mathf.Max(0f, before - health.Current - health.Armor) : finalDamage;
            if (applied > 0f) Confirmed?.Invoke(info, applied);
            if (!info.Target.IsAlive) Killed?.Invoke(info);
            if (!info.Target.IsAlive && health != null)
                health.GetComponent<IConfirmedDeathReaction>()?.OnConfirmedDeath(info, this);
            return true;
        }
    }

    // Environmental targets react only after the authoritative, deduplicated death confirmation.
    public interface IConfirmedDeathReaction
    {
        void OnConfirmedDeath(DamageInfo cause, DamageResolver resolver);
    }

    // Host-owned, per-life contribution history. Times use the server's local simulation clock.
    public sealed class AssistTracker
    {
        readonly Dictionary<int, List<(int attacker, float amount, float time)>> hits = new();

        public void Record(int victim, int attacker, float amount, float now, float window)
        {
            if (victim == attacker || attacker <= 0 || amount <= 0f || float.IsNaN(amount) || float.IsInfinity(amount)) return;
            if (!hits.TryGetValue(victim, out var history)) hits[victim] = history = new();
            history.RemoveAll(hit => now - hit.time > Mathf.Max(0f, window));
            history.Add((attacker, amount, now));
        }

        public List<int> Consume(int victim, int killer, float now, float window, float minimum)
        {
            var result = new List<int>();
            if (!hits.TryGetValue(victim, out var history)) return result;
            hits.Remove(victim);
            var totals = new Dictionary<int, float>();
            foreach (var hit in history)
            {
                if (hit.attacker == killer || now - hit.time > Mathf.Max(0f, window)) continue;
                totals.TryGetValue(hit.attacker, out float total);
                totals[hit.attacker] = total + hit.amount;
            }
            foreach (var entry in totals)
                if (entry.Value >= Mathf.Max(0f, minimum)) result.Add(entry.Key);
            return result;
        }

        public void Clear() => hits.Clear();
    }
}
