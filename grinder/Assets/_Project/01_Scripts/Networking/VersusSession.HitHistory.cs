using System;
using System.Collections.Generic;
using System.Linq;
using Meatgrinder.Combat;
using Meatgrinder.Weapons;
using UnityEngine;

namespace Meatgrinder.Networking
{
    public sealed partial class VersusSession
    {
        readonly Dictionary<VersusState, List<HitPose>> hitHistory = new();
        readonly struct HitPose
        {
            public readonly double Time;
            public readonly Vector3 Position;
            public readonly int Deaths;
            public readonly float Height, Radius;
            public HitPose(VersusState state)
            {
                Time = UnityEngine.Time.unscaledTimeAsDouble;
                Position = state.Body.transform.position;
                Deaths = state.Deaths;
                var capsule = state.Body.GetComponent<CharacterController>();
                Height = capsule.height; Radius = capsule.radius;
            }
        }

        public void RecordHitPose(VersusState state)
        {
            if (runner == null || !runner.IsServer || state.Body == null) return;
            if (!hitHistory.TryGetValue(state, out var poses)) hitHistory.Add(state, poses = new List<HitPose>(32));
            poses.Add(new HitPose(state));
            double cutoff = Time.unscaledTimeAsDouble - Mathf.Max(.05f, rules.MaxHitscanRewindSeconds) - .1f;
            while (poses.Count > 2 && poses[1].Time < cutoff) poses.RemoveAt(0);
        }

        sealed class HitscanHistory : IHitscanHistory
        {
            readonly VersusSession session;
            readonly VersusState attacker;
            public HitscanHistory(VersusSession session, VersusState attacker) { this.session = session; this.attacker = attacker; }
            public IDisposable BeginQuery() => session.RewindHitboxes(attacker);
        }

        sealed class RestoreHitboxes : IDisposable
        {
            public readonly List<(CharacterController Body, Vector3 Position, float Height, float Radius)> Poses = new();
            public void Dispose()
            {
                foreach (var pose in Poses)
                {
                    if (pose.Body == null) continue;
                    pose.Body.transform.position = pose.Position;
                    pose.Body.height = pose.Height; pose.Body.radius = pose.Radius;
                    pose.Body.center = Vector3.up * pose.Height * .5f;
                }
                Physics.SyncTransforms();
            }
        }

        IDisposable RewindHitboxes(VersusState attacker)
        {
            if (runner == null || !runner.IsServer || rules.MaxHitscanRewindSeconds <= 0) return null;
            // Use measured connection RTT, never a client-controlled timestamp or position.
            double age = attacker.Object.InputAuthority == runner.LocalPlayer ? 0 :
                Math.Min(rules.MaxHitscanRewindSeconds, Math.Max(0, runner.GetPlayerRtt(attacker.Object.InputAuthority) * .5));
            if (age <= 0) return null;
            double target = Time.unscaledTimeAsDouble - age;
            var restore = new RestoreHitboxes();
            try
            {
                foreach (var entry in hitHistory)
                {
                    var state = entry.Key;
                    if (state == null || state == attacker || state.Body == null || state.Vitality == null || !state.Vitality.IsAlive) continue;
                    var poses = entry.Value;
                    if (poses.Count < 2 || poses[0].Time > target) continue;
                    int index = poses.FindLastIndex(pose => pose.Time <= target);
                    var before = poses[Math.Max(0, index)];
                    var after = poses[Math.Min(poses.Count - 1, index + 1)];
                    // Do not rewind through death, respawn or a teleport.
                    if (before.Deaths != state.Deaths || after.Deaths != state.Deaths || (after.Position - before.Position).sqrMagnitude > 16) continue;
                    var body = state.Body.GetComponent<CharacterController>();
                    restore.Poses.Add((body, body.transform.position, body.height, body.radius));
                    float t = after.Time > before.Time ? (float)((target - before.Time) / (after.Time - before.Time)) : 0;
                    body.transform.position = Vector3.Lerp(before.Position, after.Position, Mathf.Clamp01(t));
                    body.height = before.Height; body.radius = before.Radius;
                    body.center = Vector3.up * before.Height * .5f;
                }
                Physics.SyncTransforms();
                return restore;
            }
            catch { restore.Dispose(); throw; }
        }
    }
}
