using Fusion;
using Meatgrinder.Combat;
using Meatgrinder.Players;
using Meatgrinder.Weapons;
using Meatgrinder.Pickups;
using Meatgrinder.Movement;
using UnityEngine;

namespace Meatgrinder.Networking
{
    public enum VersusMode { Campaign, Continuous, Private }
    public enum VersusPhase { Lobby, Loading, Playing, Results }
    public enum VersusTeam { Marines, Demons, Unassigned }
    public enum VersusButton { Jump, Sprint, Crouch, Attack, Reload, Melee, Shotgun, Rocket, MachineGun, SuperShotgun, LightningGun, AttackHeld, NextWeapon, PreviousWeapon }

    public struct VersusInput : INetworkInput
    {
        public Vector2 Move;
        public Vector2 Aim;
        public NetworkButtons Buttons;
    }

    public sealed class VersusState : NetworkBehaviour
    {
        [Networked] public NetworkBool IsMatch { get; set; }
        [Networked] public NetworkBool IsProjectile { get; set; }
        [Networked] public NetworkBool IsLoot { get; set; }
        [Networked] public VersusMode Mode { get; set; }
        [Networked] public VersusPhase Phase { get; set; }
        [Networked] public int Map { get; set; }
        [Networked] public int Half { get; set; }
        [Networked] public int ScoreA { get; set; }
        [Networked] public int ScoreB { get; set; }
        [Networked] public int ForfeitWinner { get; set; }
        [Networked, Capacity(512)] public string KillFeed { get; set; }
        [Networked] public TickTimer Deadline { get; set; }
        [Networked, Capacity(128)] public NetworkArray<NetworkBool> Pickups => default;
        [Networked] public ulong DestroyedBarrelBits { get; set; }
        public bool IsBarrelDestroyed(int index) => index >= 0 && index < 64 && (DestroyedBarrelBits & (1UL << index)) != 0;
        public void SetBarrelDestroyed(int index, bool destroyed)
        {
            if (index < 0 || index >= 64) return;
            ulong bit = 1UL << index;
            DestroyedBarrelBits = destroyed ? DestroyedBarrelBits | bit : DestroyedBarrelBits & ~bit;
        }
        [Networked, Capacity(32)] public NetworkArray<NetworkBool> Gates => default;
        [Networked, Capacity(32)] public NetworkArray<NetworkBool> Keys => default;
        [Networked] public int Team { get; set; }
        [Networked] public int TeamCapacity { get; set; }
        [Networked, Capacity(8)] public NetworkDictionary<PlayerRef, VersusTeam> TeamByPlayer => default;
        [Networked, Capacity(8)] public NetworkDictionary<PlayerRef, NetworkBool> ReadyPlayers => default;
        [Networked] public NetworkBool TeamsLocked { get; set; }
        [Networked] public int SceneVersion { get; set; }
        [Networked, Capacity(8)] public NetworkDictionary<PlayerRef, int> LoadedScenes => default;
        [Networked] public NetworkBool Monster { get; set; }
        [Networked] public MonsterKind Archetype { get; set; }
        [Networked, Capacity(8)] public NetworkDictionary<PlayerRef, MonsterKind> MonsterChoices => default;
        [Networked, Capacity(8)] public NetworkDictionary<PlayerRef, int> MarineChoices => default;
        [Networked, Capacity(8)] public NetworkDictionary<PlayerRef, VersusTeam> MatchRoster => default;
        [Networked, Capacity(8)] public NetworkDictionary<PlayerRef, int> MatchKills => default;
        [Networked, Capacity(8)] public NetworkDictionary<PlayerRef, int> MatchDeaths => default;
        [Networked, Capacity(8)] public NetworkDictionary<PlayerRef, int> MatchAssists => default;
        [Networked] public int MarineIndex { get; set; }
        [Networked] public float Swing { get; set; }
        [Networked] public int Kills { get; set; }
        [Networked] public int Deaths { get; set; }
        [Networked] public Vector3 Position { get; set; }
        [Networked] public Vector3 Velocity { get; set; }
        [Networked] public NetworkBool Grounded { get; set; }
        [Networked] public NetworkBool CollisionGrounded { get; set; }
        [Networked] public NetworkBool JumpHeld { get; set; }
        [Networked] public NetworkBool Crouching { get; set; }
        [Networked] public float JumpBuffer { get; set; }
        [Networked] public float LandingAge { get; set; }
        [Networked] public float GroundLock { get; set; }
        [Networked] public float SpeedScale { get; set; }
        [Networked] public Vector2 Aim { get; set; }
        [Networked] public float Health { get; set; }
        [Networked] public float Armor { get; set; }
        [Networked] public float MaxHealth { get; set; }
        [Networked] public float MaxArmor { get; set; }
        [Networked] public float EyeHeight { get; set; }
        [Networked] public int Loaded { get; set; }
        [Networked] public int Reserve { get; set; }
        [Networked] public int WeaponSlot { get; set; }
        [Networked] public float StyleValue { get; set; }
        [Networked] public int StyleRank { get; set; }
        [Networked] public NetworkBool Reloading { get; set; }
        [Networked] public float ReloadProgress { get; set; }
        [Networked] public NetworkBool Protected { get; set; }
        [Networked] public float RespawnSeconds { get; set; }
        [Networked] public float VoidProgress { get; set; }
        [Networked, Capacity(6)] public NetworkArray<float> PowerSeconds => default;
        [Networked] public int ShotSerial { get; set; }
        [Networked] public int MeleeSerial { get; set; }
        [Networked] public int DamageSerial { get; set; }
        [Networked] public int HitSerial { get; set; }
        [Networked] public int PickupSerial { get; set; }
        [Networked, Capacity(48)] public string LastPickup { get; set; }

        public GameObject Body { get; private set; }
        public HealthComponent Vitality { get; private set; }
        PlayerInputReader input;
        PlayerLook look;
        WeaponController weapons;
        StyleMeter style;
        PlayerMelee melee;
        GameObject silhouette;
        MonsterKind renderedKind;
        int renderedMarine = -1;
        Animator visualAnimator;
        RocketProjectile projectile;
        DeathLoot loot;
        bool placed;
        PlayerLife life;
        PowerUpManager powers;
        PlayerVoidFall fall;
        PlayerMovement movement;
        MonsterKind bodyKind;
        bool initializedPrediction;
        VersusSession session;
        CapsuleCollider predictionObstacle;

        public override void Spawned()
        {
            if (IsMatch)
            {
                Runner.MakeDontDestroyOnLoad(gameObject);
                return;
            }
            if ((IsProjectile || IsLoot) && HasStateAuthority) return;
            if (HasInputAuthority) return;
            if (!HasStateAuthority && !IsProjectile && !IsLoot) predictionObstacle = gameObject.AddComponent<CapsuleCollider>();
            UpdateVisual();
        }

        void UpdateVisual()
        {
            if (silhouette != null && renderedKind == Archetype && renderedMarine == MarineIndex) return;
            if (silhouette != null) { silhouette.SetActive(false); Destroy(silhouette); }
            renderedKind = Archetype;
            renderedMarine = MarineIndex;
            var definition = IsProjectile || IsLoot ? null : MonsterDefinition.Get(renderedKind);
            var visual = definition != null ? definition.VisualPrefab :
                !IsProjectile && !IsLoot ? MarineDefinition.Get(MarineIndex)?.VisualPrefab ?? Resources.Load<VersusRules>("VersusRules")?.MarineVisualPrefab : null;
            if (visual != null)
            {
                silhouette = Instantiate(visual, transform, false);
                // Replacement models are presentation only.
                foreach (var hitbox in silhouette.GetComponentsInChildren<Collider>(true)) hitbox.enabled = false;
                foreach (var behaviour in silhouette.GetComponentsInChildren<MonoBehaviour>(true)) behaviour.enabled = false;
                foreach (var camera in silhouette.GetComponentsInChildren<Camera>(true)) camera.enabled = false;
                foreach (var listener in silhouette.GetComponentsInChildren<AudioListener>(true)) listener.enabled = false;
                visualAnimator = silhouette.GetComponentInChildren<Animator>();
                return;
            }
            silhouette = GameObject.CreatePrimitive(IsLoot ? PrimitiveType.Cube : IsProjectile ? PrimitiveType.Sphere : PrimitiveType.Capsule);
            silhouette.transform.SetParent(transform, false);
            silhouette.transform.localPosition = IsProjectile || IsLoot ? Vector3.zero : Vector3.up * .9f;
            silhouette.transform.localScale = IsLoot ? new Vector3(.65f, .4f, .45f) : IsProjectile ? Vector3.one * .22f : new Vector3(.72f, .9f, .72f);
            var collider = silhouette.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            var renderer = silhouette.GetComponent<Renderer>();
            var color = new MaterialPropertyBlock();
            color.SetColor("_BaseColor", IsProjectile ? new Color(1f, .4f, .12f) :
                Monster ? new Color(.75f, .14f, .10f) : new Color(.28f, .55f, .75f));
            renderer.SetPropertyBlock(color);
        }

        public void BindBody(GameObject body)
        {
            Body = body;
            input = body.GetComponent<PlayerInputReader>();
            look = body.GetComponent<PlayerLook>();
            Vitality = body.GetComponent<HealthComponent>();
            weapons = body.GetComponent<WeaponController>();
            style = body.GetComponent<StyleMeter>();
            melee = body.GetComponent<PlayerMelee>();
            life = body.GetComponent<PlayerLife>();
            powers = body.GetComponent<PowerUpManager>();
            fall = body.GetComponent<PlayerVoidFall>();
            movement = body.GetComponent<PlayerMovement>();
            movement.ExternalSimulation = true;
            session = UnityEngine.Object.FindAnyObjectByType<VersusSession>();
            Vitality.Died += CountDeath;
            Vitality.Damaged += _ => DamageSerial++;
            melee.Swung += () => MeleeSerial++;
            var feedback = body.GetComponent<PlayerImpactFeedback>();
            feedback.Recoiled += _ => { ShotSerial++; RPC_RemoteShot(weapons.ActiveDefinition != null ? WeaponController.SlotForWeapon(weapons.ActiveDefinition.WeaponId) : 0); };
            feedback.Presented += hit => { if (hit) HitSerial++; };
            feedback.PresentedAt += (point, hit) => RPC_Impact(point, hit);
            Position = body.transform.position;
            Aim = new Vector2(look.Yaw, look.Pitch);
            Health = Vitality.Current;
            MaxHealth = Vitality.Max;
            MaxArmor = Vitality.MaxArmor;
            SpeedScale = 1;
            CaptureMovement();
        }
        void CaptureMovement()
        {
            var snapshot = movement.CaptureSimulation();
            Position = Body.transform.position;
            Velocity = snapshot.State.Velocity;
            Grounded = snapshot.State.IsGrounded;
            LandingAge = snapshot.State.LandingAge;
            GroundLock = snapshot.State.GroundLockRemaining;
            CollisionGrounded = snapshot.CollisionGrounded;
            JumpHeld = snapshot.JumpWasHeld;
            JumpBuffer = snapshot.JumpBuffer;
            Crouching = snapshot.Crouching;
        }

        void PreparePrediction()
        {
            if (initializedPrediction) return;
            var session = UnityEngine.Object.FindAnyObjectByType<VersusSession>();
            if (session == null) return;
            Body = session.CreatePredictedBody(this);
            if (Body == null) return;
            input = Body.GetComponent<PlayerInputReader>();
            look = Body.GetComponent<PlayerLook>();
            movement = Body.GetComponent<PlayerMovement>();
            initializedPrediction = true;
            bodyKind = Archetype;
        }
        public void ConfirmPickup(PickupDefinition definition)
        {
            if (!HasStateAuthority) return;
            PickupSerial++;
            LastPickup = definition.DisplayName.Length > 48 ? definition.DisplayName.Substring(0, 48) : definition.DisplayName;
        }

        public int CountTeam(VersusTeam team)
        {
            int count = 0;
            foreach (var assignment in TeamByPlayer)
                if (assignment.Value == team) count++;
            return count;
        }
        public bool FullRosterReady
        {
            get
            {
                if (TeamByPlayer.Count != TeamCapacity * 2 || CountTeam(VersusTeam.Marines) != TeamCapacity || CountTeam(VersusTeam.Demons) != TeamCapacity) return false;
                var identities = new System.Collections.Generic.HashSet<(VersusTeam, int)>();
                foreach (var entry in TeamByPlayer)
                {
                    if (!ReadyPlayers.TryGet(entry.Key, out var ready) || !ready ||
                        !MarineChoices.TryGet(entry.Key, out var marine) || MarineDefinition.Get(marine)?.VisualPrefab == null ||
                        !identities.Add((entry.Value, marine))) return false;
                }
                return true;
            }
        }

        public bool AllScenesReady
        {
            get
            {
                foreach (var entry in TeamByPlayer)
                    if (!LoadedScenes.TryGet(entry.Key, out var version) || version != SceneVersion) return false;
                return TeamByPlayer.Count > 0;
            }
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority, HostMode = RpcHostMode.SourceIsHostPlayer)]
        public void RPC_SceneReady(int version, RpcInfo info = default)
        {
            if (!IsMatch || Phase != VersusPhase.Loading || version != SceneVersion ||
                !info.Source.IsRealPlayer || !TeamByPlayer.ContainsKey(info.Source)) return;
            LoadedScenes.Set(info.Source, version);
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority, HostMode = RpcHostMode.SourceIsHostPlayer)]
        public void RPC_SetReady(NetworkBool ready, RpcInfo info = default)
        {
            if (!IsMatch || Phase != VersusPhase.Lobby || TeamsLocked || !info.Source.IsRealPlayer ||
                !TeamByPlayer.TryGet(info.Source, out var team) || team == VersusTeam.Unassigned) return;
            ReadyPlayers.Set(info.Source, ready);
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority, HostMode = RpcHostMode.SourceIsHostPlayer)]
        public void RPC_ChooseTeam(VersusTeam requested, RpcInfo info = default)
        {
            if (!IsMatch || Phase != VersusPhase.Lobby || TeamsLocked || !info.Source.IsRealPlayer ||
                (requested != VersusTeam.Marines && requested != VersusTeam.Demons && requested != VersusTeam.Unassigned)) return;
            if (!TeamByPlayer.TryGet(info.Source, out var current) || current == requested ||
                (requested != VersusTeam.Unassigned && CountTeam(requested) >= TeamCapacity)) return;
            TeamByPlayer.Set(info.Source, requested);
            ReadyPlayers.Set(info.Source, false);
            if (requested == VersusTeam.Unassigned) return;
            // Keep Marine identities unique within each roster, including after Campaign role swap.
            int selected = MarineChoices.TryGet(info.Source, out var index) ? index : 0;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                int candidate = (selected + attempt) % 4;
                bool occupied = false;
                foreach (var entry in MarineChoices)
                    if (entry.Key != info.Source && entry.Value == candidate && TeamByPlayer.TryGet(entry.Key, out var team) && team == requested) occupied = true;
                if (!occupied) { MarineChoices.Set(info.Source, candidate); break; }
            }
            ReadyPlayers.Set(info.Source, false);
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority, HostMode = RpcHostMode.SourceIsHostPlayer)]
        public void RPC_ChooseMarine(int index, RpcInfo info = default)
        {
            if (!IsMatch || Phase != VersusPhase.Lobby || TeamsLocked || !info.Source.IsRealPlayer || MarineDefinition.Get(index) == null ||
                !TeamByPlayer.TryGet(info.Source, out var team)) return;
            foreach (var entry in MarineChoices)
                if (entry.Key != info.Source && entry.Value == index && TeamByPlayer.TryGet(entry.Key, out var other) && other == team) return;
            MarineChoices.Set(info.Source, index);
            ReadyPlayers.Set(info.Source, false);
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority, HostMode = RpcHostMode.SourceIsHostPlayer)]
        public void RPC_ChooseMonster(MonsterKind choice, RpcInfo info = default)
        {
            if (!IsMatch || TeamsLocked || !info.Source.IsRealPlayer || MonsterDefinition.Get(choice) == null) return;
            foreach (var player in Runner.ActivePlayers)
            {
                if (player != info.Source) continue;
                MonsterChoices.Set(player, choice);
                if (Phase == VersusPhase.Lobby) ReadyPlayers.Set(player, false);
                break;
            }
        }

        void CountDeath() { Deaths++; session?.RecordDeath(this); }

        public void BindProjectile(RocketProjectile value) => projectile = value;
        public void BindLoot(DeathLoot value) => loot = value;
        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        void RPC_Impact(Vector3 point, NetworkBool damaged)
        {
            var presentation = session != null ? session : UnityEngine.Object.FindAnyObjectByType<VersusSession>();
            presentation?.PresentImpact(point, damaged);
        }
        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        void RPC_RemoteShot(int slot)
        {
            if (HasInputAuthority) return;
            var presentation = session != null ? session : UnityEngine.Object.FindAnyObjectByType<VersusSession>();
            presentation?.PresentRemoteShot(Position, slot);
        }
        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        public void RPC_Explosion(Vector3 point)
        {
            var presentation = session != null ? session : UnityEngine.Object.FindAnyObjectByType<VersusSession>();
            presentation?.PresentExplosion(point);
        }
        public void ConfirmLoot()
        {
            if (!HasStateAuthority) return;
            PickupSerial++; LastPickup = "ARMAS Y MUNICIÓN RECUPERADAS";
        }

        public override void FixedUpdateNetwork()
        {
            if (IsProjectile || IsLoot)
            {
                if (!HasStateAuthority) return;
                var source = IsLoot ? loot != null ? loot.transform : null : projectile != null ? projectile.transform : null;
                if (source == null) Runner.Despawn(Object);
                else Position = source.position;
                return;
            }
            if (IsMatch || (!HasStateAuthority && !HasInputAuthority)) return;
            if (!HasStateAuthority) PreparePrediction();
            if (Body == null) return;
            if (!HasStateAuthority)
            {
                if (bodyKind != Archetype)
                {
                    MonsterDefinition.Get(Archetype)?.Apply(Body);
                    bodyKind = Archetype;
                }
                movement.RestoreSimulation(Position, new MovementSnapshot
                {
                    State = new MovementState { Velocity = Velocity, IsGrounded = Grounded, LandingAge = LandingAge, GroundLockRemaining = GroundLock },
                    CollisionGrounded = CollisionGrounded, JumpWasHeld = JumpHeld, JumpBuffer = JumpBuffer, Crouching = Crouching
                });
            }
            bool alive = HasStateAuthority ? Vitality.IsAlive : Health > 0;
            if (GetInput<VersusInput>(out var command) && alive &&
                float.IsFinite(command.Aim.x) && float.IsFinite(command.Aim.y) &&
                float.IsFinite(command.Move.x) && float.IsFinite(command.Move.y))
            {
                var b = command.Buttons;
                look.SetExternalAim(Mathf.Repeat(command.Aim.x, 360), command.Aim.y);
                input.SetExternalInput(Vector2.ClampMagnitude(command.Move, 1), b.IsSet(VersusButton.Jump),
                    b.IsSet(VersusButton.Sprint), b.IsSet(VersusButton.Crouch), !Monster && b.IsSet(VersusButton.Attack),
                    HasStateAuthority && !Monster && b.IsSet(VersusButton.Reload), HasStateAuthority && (b.IsSet(VersusButton.Melee) || (Monster && b.IsSet(VersusButton.Attack))),
                    Monster ? 0 : b.IsSet(VersusButton.Shotgun) ? 1 : b.IsSet(VersusButton.Rocket) ? 2 :
                    b.IsSet(VersusButton.MachineGun) ? 3 : b.IsSet(VersusButton.SuperShotgun) ? 4 : b.IsSet(VersusButton.LightningGun) ? 5 : 0,
                    !Monster && b.IsSet(VersusButton.AttackHeld),
                    Monster ? 0 : b.IsSet(VersusButton.NextWeapon) ? 1 : b.IsSet(VersusButton.PreviousWeapon) ? -1 : 0);
            }
            else input.SetExternalInput(Vector2.zero, false, false, false, false, false, false, 0);

            if (HasStateAuthority) SpeedScale = powers.GetSpeedMultiplier();
            movement.ExternalSpeedScale = SpeedScale > 0 ? SpeedScale : 1;
            if (alive && movement.enabled) movement.Simulate(Runner.DeltaTime);
            CaptureMovement();
            Aim = new Vector2(look.Yaw, look.Pitch);
            EyeHeight = look.View.transform.localPosition.y;
            if (!HasStateAuthority) return;
            Health = Vitality.Current;
            Armor = Vitality.Armor;
            MaxHealth = Vitality.Max;
            MaxArmor = Vitality.MaxArmor;
            Swing = melee.IsSwinging ? melee.SwingProgress : 0;
            Loaded = weapons.Loaded;
            Reserve = weapons.Reserve;
            WeaponSlot = weapons.ActiveDefinition != null ? WeaponController.SlotForWeapon(weapons.ActiveDefinition.WeaponId) : 0;
            StyleValue = style != null ? style.Value : 0f;
            StyleRank = style != null ? style.RankIndex : 0;
            Reloading = weapons.IsReloading;
            ReloadProgress = weapons.IsReloading && weapons.ActiveDefinition != null ? 1 - weapons.ReloadRemaining / Mathf.Max(.01f, weapons.ActiveDefinition.ReloadDuration) : 0;
            Protected = Vitality.IsSpawnProtected;
            RespawnSeconds = life.RespawnRemaining;
            VoidProgress = fall != null && fall.IsFalling ? fall.Progress : 0;
            for (int i = 0; i < PowerSeconds.Length; i++) PowerSeconds.Set(i, powers.GetTimeRemaining((PowerUpType)i));
            session?.RecordHitPose(this);
        }

        public override void Render()
        {
            if (IsMatch || HasInputAuthority || ((IsProjectile || IsLoot) && HasStateAuthority)) return;
            UpdateVisual();
            bool snap = !placed || (transform.position - Position).sqrMagnitude > 16;
            transform.SetPositionAndRotation(snap ? Position : Vector3.Lerp(transform.position, Position, 20 * Time.deltaTime),
                Quaternion.Euler(0, Aim.x, 0));
            placed = true;
            if (predictionObstacle != null)
            {
                var profile = MonsterDefinition.Get(Archetype)?.Movement ?? Resources.Load<VersusRules>("VersusRules")?.CombatantPrefab?.GetComponent<PlayerMovement>()?.Tuning;
                predictionObstacle.enabled = Health > 0;
                predictionObstacle.height = profile != null ? Crouching ? profile.CrouchHeight : profile.Height : 1.8f;
                predictionObstacle.radius = profile != null ? profile.Radius : .4f;
                predictionObstacle.center = Vector3.up * predictionObstacle.height * .5f;
            }
            silhouette.SetActive(IsProjectile || IsLoot || Health > 0 || visualAnimator != null);
            if (Monster) silhouette.transform.localRotation = Quaternion.Euler(Mathf.Sin(Swing * Mathf.PI) * 14, 0, 0);
            if (visualAnimator != null)
            {
                visualAnimator.SetFloat("Speed", new Vector2(Velocity.x, Velocity.z).magnitude);
                visualAnimator.SetBool("Grounded", Grounded);
                visualAnimator.SetBool("Crouching", Crouching);
                visualAnimator.SetBool("Alive", Health > 0);
                visualAnimator.SetFloat("Swing", Swing);
            }
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (Body != null)
            {
                Body.SetActive(false);
                Destroy(Body);
            }
        }
    }
}
