using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fusion;
using Fusion.Photon.Realtime;
using Fusion.Sockets;
using Meatgrinder.Combat;
using Meatgrinder.Core;
using Meatgrinder.Pickups;
using Meatgrinder.Players;
using Meatgrinder.Presentation;
using Meatgrinder.Weapons;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Meatgrinder.Networking
{
    public sealed partial class VersusSession : MonoBehaviour, INetworkRunnerCallbacks
    {
        static readonly NetworkPrefabRef StatePrefab = NetworkPrefabRef.Parse("c137af85b708448ba1e36c1c617c10b2");
        readonly Dictionary<PlayerRef, int> seats = new();
        readonly AssistTracker assistTracker = new();
        LocalGameSession local;
        NetworkRunner runner;
        VersusState match, viewedPlayer;
        VersusRules rules;
        Scene arena;
        GameObject template;
        Transform bodyFactory;
        LocalSpawnPoints[] spawns;
        PickupController[] pickups = Array.Empty<PickupController>();
        ExplosiveBarrel[] barrels = Array.Empty<ExplosiveBarrel>();
        KeyGate[] gates = Array.Empty<KeyGate>();
        RouteKey[] routeKeys = Array.Empty<RouteKey>();
        Camera menuCamera;
        AudioListener menuListener;
        Camera view;
        Vector2 aim;
        NetworkButtons buffered;
        VersusMode mode;
        string room = "", status = "";
        string selectedRegion = "cae";
        readonly string[] regionChoices = { "cae", "us", "sa", "eu", "asia" };
        UnityEngine.UI.Button regionButton;
        int firstMap, teamSize, roundScoreA, roundScoreB, roundsPlayed;
        int nextCombatantId = 10000;
        bool busy, friendlyFire, paused, leaving;
        Task sceneCleanup = Task.CompletedTask;
        int connectionGeneration;
        bool routeCompleted, killLimitReached;
        Canvas roomCanvas;
        Canvas vitalsCanvas;
        VitalsPanel combatVitals;
        RectTransform roomSetup, roomSummary, mapOptions;
        RectTransform monsterOptions, teamOptions;
        RectTransform marineOptions;
        readonly UnityEngine.UI.Button[] marineButtons = new UnityEngine.UI.Button[4];
        readonly UnityEngine.UI.Image[] marineMarkers = new UnityEngine.UI.Image[4];
        CharacterPreview characterPreview;
        readonly UnityEngine.UI.Button[] teamButtons = new UnityEngine.UI.Button[2];
        readonly UnityEngine.UI.Image[] teamMarkers = new UnityEngine.UI.Image[2];
        UnityEngine.UI.Image lightMarker, heavyMarker;
        UnityEngine.UI.InputField roomCode;
        UnityEngine.UI.Text roomTitle, roomDetails, roomStatus, mapName;
        UnityEngine.UI.Button primaryAction, leaveAction, fireOption;
        UnityEngine.UI.Button readyAction;
        UnityEngine.UI.Button optionsAction;
        UnityEngine.UI.Text rosterText;
        UnityEngine.UI.Image[] modeMarkers, mapMarkers, sizeMarkers;
        UnityEngine.UI.Image fireMarker;
        bool PanelVisible => match == null || match.Phase != VersusPhase.Playing || paused || local.OnlineLoading;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            LocalGameSession.OnlineRequested -= Open;
            LocalGameSession.OnlineRequested += Open;
        }

        static void Open(LocalGameSession local)
        {
            if (local.TryGetComponent<VersusSession>(out _)) return;
            var online = local.gameObject.AddComponent<VersusSession>();
            online.local = local;
            online.rules = Resources.Load<VersusRules>("VersusRules");
            if (online.rules == null) online.rules = ScriptableObject.CreateInstance<VersusRules>();
            online.teamSize = online.rules.PlayersPerTeam == 4 ? 4 : 2;
            online.selectedRegion = string.IsNullOrWhiteSpace(online.rules.DefaultRegion) ? "cae" : online.rules.DefaultRegion.Trim().ToLowerInvariant();
            local.SetOnline(true);
            online.BuildRoomMenu();
            DeathLoot.Dropped += online.ReplicateLoot;
            DeathLoot.Collected += online.ConfirmLoot;
            online.vitalsCanvas = GameUi.Canvas(online.transform, "VersusVitals", 20);
            online.combatVitals = new VitalsPanel(online.vitalsCanvas.transform, new Vector2(30, 30));
            online.BuildCombatPresentation();
            online.vitalsCanvas.enabled = false;
        }

        async Task Connect(bool host)
        {
            await sceneCleanup;
            if (runner != null || busy || leaving) return;
            if (!PhotonAppSettings.TryGetGlobal(out var settings) || string.IsNullOrWhiteSpace(settings.AppSettings?.AppIdFusion))
            {
                status = "Configura el App ID de Fusion en PhotonAppSettings local.";
                return;
            }
            string code = room.Trim().ToUpperInvariant();
            if (code.Length is < 4 or > 24 || code.Any(c => !(c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '-')))
            {
                status = "Código de 4 a 24 caracteres: letras, números o guiones.";
                return;
            }
            busy = true;
            status = "Conectando…";
            var root = new GameObject("VersusRunner");
            DontDestroyOnLoad(root);
            runner = root.AddComponent<NetworkRunner>();
            var connectingRunner = runner;
            int generation = ++connectionGeneration;
            runner.ProvideInput = true;
            runner.AddCallbacks(this);
            var sceneManager = root.AddComponent<NetworkSceneManagerDefault>();
            try
            {
                var appSettings = settings.AppSettings.GetCopy();
                appSettings.FixedRegion = selectedRegion;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                if (!string.IsNullOrEmpty(probeRegion)) appSettings.FixedRegion = probeRegion;
#endif
                var result = await runner.StartGame(new StartGameArgs
                {
                    GameMode = host ? GameMode.Host : GameMode.Client,
                    SessionName = "MG-" + code,
                    SceneManager = sceneManager,
                    ObjectProvider = root.AddComponent<NetworkObjectProviderDefault>(),
                    PlayerCount = teamSize * 2,
                    CustomPhotonAppSettings = appSettings,
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                    DisableNATPunchthrough = probeRelay,
#endif
                    IsVisible = mode != VersusMode.Private,
                    EnableClientSessionCreation = false,
                    IsOpen = true
                });
                if (leaving || generation != connectionGeneration || runner != connectingRunner) return;
                if (!result.Ok) throw new InvalidOperationException(result.ShutdownReason.ToString());
                room = code;
                if (host)
                {
                    match = runner.Spawn(StatePrefab, onBeforeSpawned: (_, obj) =>
                    {
                        var state = obj.GetComponent<VersusState>();
                        state.IsMatch = true;
                        state.Mode = mode;
                        state.Phase = VersusPhase.Lobby;
                        state.TeamCapacity = teamSize;
                    }).GetComponent<VersusState>();
                    foreach (var entry in seats)
                    {
                        match.TeamByPlayer.Set(entry.Key, VersusTeam.Unassigned);
                        match.MarineChoices.Set(entry.Key, entry.Value / 2);
                    }
                }
                status = "";
            }
            catch (Exception error)
            {
                if (generation == connectionGeneration) status = "Conexión fallida: " + error.Message;
                if (connectingRunner != null && runner == connectingRunner) await connectingRunner.Shutdown();
                if (runner == connectingRunner) runner = null;
                if (root != null) Destroy(root);
            }
            finally { if (generation == connectionGeneration) busy = false; }
        }

        async Task Leave()
        {
            if (leaving) return;
            leaving = true;
            ++connectionGeneration;
            try { if (runner != null) await runner.Shutdown(); }
            finally
            {
                await sceneCleanup;
                if (arena.IsValid() && arena.isLoaded) await CleanupArena();
                roomCanvas.gameObject.SetActive(false);
                Destroy(roomCanvas.gameObject);
                Destroy(vitalsCanvas.gameObject);
                local.SetOnline(false);
                Destroy(this);
            }
        }

        void Update()
        {
            if (runner == null || !runner.IsRunning) return;
            if (match == null)
                match = FindObjectsByType<VersusState>()
                    .FirstOrDefault(candidate => candidate.Object != null && candidate.Object.IsValid && candidate.Runner == runner && candidate.IsMatch);
            if (match == null) return;
            var keyboard = Keyboard.current;
            if (match.Phase == VersusPhase.Playing && keyboard?.escapeKey.wasPressedThisFrame == true)
            {
                var menu = GetComponent<SessionMenu>();
                if (menu.OnlineOptionsOpen) menu.CloseOnlineOptions();
                else paused = !paused;
            }
            Cursor.lockState = PanelVisible ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = PanelVisible;

            if (runner.TryGetPlayerObject(runner.LocalPlayer, out var obj) && obj != null)
            {
                var player = obj.GetComponent<VersusState>();
                if (viewedPlayer != player)
                {
                    viewedPlayer = player;
                    aim = player.Aim;
                    buffered = default;
                }
                if (!PanelVisible && player.Health > 0)
                {
                    Vector2 delta = Mouse.current?.delta.ReadValue() ?? Vector2.zero;
                    aim.x = Mathf.Repeat(aim.x + delta.x * .1f * local.Sensitivity, 360);
                    aim.y = Mathf.Clamp(aim.y - delta.y * .1f * local.Sensitivity, -89, 89);
                    Latch(VersusButton.Jump, keyboard?.spaceKey.wasPressedThisFrame == true);
                    Latch(VersusButton.Attack, Mouse.current?.leftButton.wasPressedThisFrame == true);
                    Latch(VersusButton.Reload, keyboard?.rKey.wasPressedThisFrame == true);
                    Latch(VersusButton.Melee, keyboard?.vKey.wasPressedThisFrame == true);
                    Latch(VersusButton.Shotgun, keyboard?.digit1Key.wasPressedThisFrame == true);
                    Latch(VersusButton.Rocket, keyboard?.digit2Key.wasPressedThisFrame == true);
                    Latch(VersusButton.MachineGun, keyboard?.digit3Key.wasPressedThisFrame == true);
                    Latch(VersusButton.SuperShotgun, keyboard?.digit4Key.wasPressedThisFrame == true);
                    Latch(VersusButton.LightningGun, keyboard?.digit5Key.wasPressedThisFrame == true);
                }
            }
            else viewedPlayer = null;

            if (arena.IsValid() && arena.isLoaded && match.Phase == VersusPhase.Playing)
            {
                SyncEnvironment();
                if (runner.IsServer && !busy && !HasBothTeams())
                    EndMatch(WinnerByForfeit());
                else if (runner.IsServer && !busy && (routeCompleted || killLimitReached || match.Deadline.Expired(runner)))
                    _ = Advance(routeCompleted);
            }
        }

        void LateUpdate()
        {
            UpdateOnlinePresentation();
            RefreshRoomMenu();
            if (vitalsCanvas != null)
            {
                vitalsCanvas.enabled = !PanelVisible && viewedPlayer != null && viewedPlayer.MaxHealth > 0;
                if (vitalsCanvas.enabled)
                    combatVitals.Show(viewedPlayer.Health, viewedPlayer.MaxHealth, viewedPlayer.Armor, viewedPlayer.MaxArmor);
            }
            if (view == null || viewedPlayer == null) return;
            var player = viewedPlayer;
            var body = player.Body;
            Vector3 position = body != null ? body.transform.position : player.Position;
            view.transform.SetPositionAndRotation(position + Vector3.up * Mathf.Max(.4f, player.EyeHeight),
                ViewRotation(player));
            view.fieldOfView = local.FieldOfView;
        }

        void Latch(VersusButton button, bool pressed)
        {
            if (pressed) buffered.Set(button, true);
        }

        public void OnInput(NetworkRunner current, NetworkInput input)
        {
            var command = new VersusInput { Aim = aim };
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            if (probeClient || probeHost)
            {
                command.Move = probeMove ? Vector2.up : Vector2.zero;
                input.Set(command);
                return;
            }
#endif
            if (!PanelVisible && viewedPlayer != null && viewedPlayer.Health > 0 && Keyboard.current is Keyboard keys)
            {
                command.Move = new Vector2((keys.dKey.isPressed ? 1 : 0) - (keys.aKey.isPressed ? 1 : 0),
                    (keys.wKey.isPressed ? 1 : 0) - (keys.sKey.isPressed ? 1 : 0));
                command.Buttons = buffered;
                if (keys.spaceKey.isPressed) command.Buttons.Set(VersusButton.Jump, true);
                command.Buttons.Set(VersusButton.Sprint, keys.leftShiftKey.isPressed);
                command.Buttons.Set(VersusButton.Crouch, keys.leftCtrlKey.isPressed);
                command.Buttons.Set(VersusButton.AttackHeld, Mouse.current?.leftButton.isPressed == true);
            }
            buffered = default;
            input.Set(command);
        }

        async Task LoadRound(int index)
        {
            if (runner == null || !runner.IsServer || busy) return;
            assistTracker.Clear();
            for (int i = 0; i < match.DestroyedBarrels.Length; i++) match.DestroyedBarrels.Set(i, false);
            var roundRunner = runner;
            int generation = connectionGeneration;
            void EnsureCurrentSession()
            {
                if (leaving || runner != roundRunner || generation != connectionGeneration)
                    throw new OperationCanceledException("La sesión cambió durante la carga.");
            }
            busy = true;
            match.TeamsLocked = true;
            match.SceneVersion++;
            match.LoadedScenes.Clear();
            match.Phase = VersusPhase.Loading;
            match.Map = index;
            float loadingStarted = Time.realtimeSinceStartup;
            local.ShowOnlineMap(local.Maps[index], true, 0);
            match.Deadline = TickTimer.None;
            roundScoreA = roundScoreB = 0;
            routeCompleted = killLimitReached = false;
            float deadline = Time.realtimeSinceStartup + rules.SceneTimeoutSeconds;
            try
            {
                foreach (var player in seats.Keys.ToArray()) Despawn(player);
                foreach (var state in FindObjectsByType<VersusState>())
                    if (state.Runner == runner && (state.IsProjectile || state.IsLoot)) runner.Despawn(state.Object);
                if (arena.IsValid() && arena.isLoaded)
                    await WaitForScene(runner.UnloadScene(SceneRef.FromIndex(arena.buildIndex)), deadline);
                EnsureCurrentSession();
                var map = local.Maps[index];
                var sceneRef = runner.GetSceneRef(map.SceneName);
                if (!sceneRef.IsValid) throw new InvalidOperationException("Mapa fuera de Build Settings.");
                await WaitForScene(runner.LoadScene(sceneRef, LoadSceneMode.Additive), deadline);
                EnsureCurrentSession();
                PrepareArena(SceneManager.GetSceneByName(map.SceneName));
                completedSceneVersion = match.SceneVersion;
                local.ShowOnlineMap(map, true, 1);
                while (!match.AllScenesReady || Time.realtimeSinceStartup - loadingStarted < local.MinimumLoadingSeconds)
                {
                    EnsureCurrentSession();
                    if (Time.realtimeSinceStartup >= deadline) throw new TimeoutException("Algún jugador no terminó de cargar el mapa.");
                    await Task.Yield();
                    EnsureCurrentSession();
                }
                if (!HasBothTeams()) { EndMatch(WinnerByForfeit()); return; }
                foreach (var player in seats.Keys.ToArray()) Spawn(player);
                SyncEnvironment();
                match.Deadline = TickTimer.CreateFromSeconds(runner, rules.RoundSeconds);
                match.Phase = VersusPhase.Playing;
                match.TeamsLocked = false;
                local.ShowOnlineMap(map, false, 1);
            }
            catch (Exception error)
            {
                if (runner != roundRunner || generation != connectionGeneration || leaving) return;
                status = "Error de mapa: " + error.Message;
                if (runner != null) await runner.Shutdown();
            }
            finally { if (generation == connectionGeneration) busy = false; }
        }

        async Task WaitForScene(NetworkSceneAsyncOp operation, float deadline)
        {
            int generation = connectionGeneration;
            while (!operation.IsDone)
            {
                if (leaving || generation != connectionGeneration) throw new OperationCanceledException();
                if (runner == null || Time.realtimeSinceStartup >= deadline)
                    throw new TimeoutException("Tiempo de carga agotado.");
                await Task.Yield();
            }
            if (operation.Error != null) throw operation.Error;
        }

        void PrepareArena(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded || (scene == arena && template != null)) return;
            arena = scene;
            SceneManager.SetActiveScene(scene);
            var roots = scene.GetRootGameObjects();
            var bodies = roots.SelectMany(root => root.GetComponentsInChildren<PlayerLife>(true)).ToArray();
            template = bodies.FirstOrDefault()?.gameObject;
            if (template != null)
            {
                theme = template.GetComponent<CombatHud>().Theme;
                var inventory = template.GetComponent<WeaponController>();
                weaponDefinitions = new WeaponDefinition[5];
                for (int i = 0; i < inventory.SlotCount; i++) RegisterWeapon(inventory.DefinitionAt(i));
                var effects = template.GetComponent<CombatEffects>();
                if (worldEffects != null && effects != null) worldEffects.Configure(effects.SparkMaterial, effects.ExplosionSound);
            }
            foreach (var body in bodies) body.gameObject.SetActive(false);
            foreach (var target in roots.SelectMany(root => root.GetComponentsInChildren<HealthComponent>(true)))
                if (target.GetComponent<PlayerLife>() == null && target.GetComponent<ExplosiveBarrel>() == null) target.gameObject.SetActive(false);
            pickups = roots.SelectMany(root => root.GetComponentsInChildren<PickupController>(true)).ToArray();
            barrels = roots.SelectMany(root => root.GetComponentsInChildren<ExplosiveBarrel>(true)).ToArray();
            foreach (var item in pickups) RegisterWeapon(item.Definition != null ? item.Definition.Weapon : null);
            gates = roots.SelectMany(root => root.GetComponentsInChildren<KeyGate>(true)).ToArray();
            routeKeys = roots.SelectMany(root => root.GetComponentsInChildren<RouteKey>(true)).ToArray();
            if (pickups.Length > match.Pickups.Length || gates.Length > match.Gates.Length || routeKeys.Length > match.Keys.Length || barrels.Length > match.DestroyedBarrels.Length)
                throw new InvalidOperationException("El mapa excede la capacidad de réplica de ítems o puertas.");
            foreach (var item in pickups)
            {
                item.Replica = !runner.IsServer;
                if (runner.IsServer) item.PickedUp += ConfirmPickup;
            }
            foreach (var key in routeKeys) key.Replica = !runner.IsServer;
            foreach (var gate in gates)
            {
                gate.Replicated = !runner.IsServer;
                if (runner.IsServer) gate.OnlineExitReached += ExitReached;
            }
            if (!runner.IsServer) return;
            spawns = new LocalSpawnPoints[2];
            for (int role = 0; role < 2; role++)
            {
                string prefix = role == 0 ? "Spawn_Human_" : "Spawn_Monster_";
                var markers = roots.SelectMany(root => root.GetComponentsInChildren<Transform>(true))
                    .Where(marker => marker.name.StartsWith(prefix, StringComparison.Ordinal)).OrderBy(marker => marker.name).ToArray();
                if (markers.Length == 0) throw new InvalidOperationException("Faltan spawns " + prefix);
                var group = new GameObject(prefix + "Network");
                SceneManager.MoveGameObjectToScene(group, scene);
                spawns[role] = group.AddComponent<LocalSpawnPoints>();
                spawns[role].SetPoints(ExpandSpawnPoints(group.transform, markers));
            }
        }

        void RegisterWeapon(WeaponDefinition definition)
        {
            if (definition == null || weaponDefinitions == null) return;
            int slot = WeaponController.SlotForWeapon(definition.WeaponId);
            if (slot > 0 && slot <= weaponDefinitions.Length) weaponDefinitions[slot - 1] = definition;
        }

        static Transform[] ExpandSpawnPoints(Transform group, Transform[] markers)
        {
            var points = new List<Transform>(markers);
            // M01–M04 author two starts per role. Sample nearby grounded spots for larger rosters.
            foreach (var marker in markers)
            for (int direction = 0; direction < 8; direction++)
            {
                var offset = Quaternion.Euler(0, direction * 45, 0) * marker.right * 1.6f;
                if (!Physics.Raycast(marker.position + offset + Vector3.up * .6f, Vector3.down, out var floor, 1.2f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || floor.normal.y < .75f) continue;
                if (points.Any(point => (point.position - floor.point).sqrMagnitude < 1.3f * 1.3f) ||
                    !LocalSpawnPoints.IsClear(floor.point, null, 2.12f, .55f)) continue;
                var extra = new GameObject("AlternateSpawn").transform;
                extra.SetParent(group, false);
                extra.SetPositionAndRotation(floor.point, marker.rotation);
                points.Add(extra);
            }
            return points.ToArray();
        }

        void SyncEnvironment()
        {
            for (int i = 0; i < barrels.Length && i < match.DestroyedBarrels.Length; i++)
            {
                if (runner.IsServer) match.DestroyedBarrels.Set(i, barrels[i].Destroyed);
                else if (match.DestroyedBarrels[i]) barrels[i].ShowDestroyedReplica();
            }
            for (int i = 0; i < routeKeys.Length && i < match.Keys.Length; i++)
            {
                if (runner.IsServer) match.Keys.Set(i, routeKeys[i].gameObject.activeSelf);
                else if (routeKeys[i].gameObject.activeSelf != (bool)match.Keys[i])
                    routeKeys[i].gameObject.SetActive(match.Keys[i]);
            }
            for (int i = 0; i < pickups.Length && i < match.Pickups.Length; i++)
            {
                if (runner.IsServer) match.Pickups.Set(i, pickups[i].IsAvailable);
                else pickups[i].ShowReplica(match.Pickups[i]);
            }
            for (int i = 0; i < gates.Length && i < match.Gates.Length; i++)
            {
                if (runner.IsServer) match.Gates.Set(i, gates[i].Unlocked);
                else gates[i].RemoteUnlocked = match.Gates[i];
            }
        }

        void Spawn(PlayerRef player)
        {
            if (template == null) throw new InvalidOperationException("El mapa no tiene plantilla de jugador.");
            if (!match.TeamByPlayer.TryGet(player, out var assigned))
                throw new InvalidOperationException("El jugador no tiene equipo.");
            int team = (int)assigned;
            int role = team ^ match.Half;
            var kind = role == 1 ? ChoiceFor(player) : MonsterKind.None;
            var definition = MonsterDefinition.Get(kind);
            var movement = definition != null ? definition.Movement : template.GetComponent<Meatgrinder.Movement.PlayerMovement>().Tuning;
            var point = spawns[role].ChooseInitial(null, team + 1, movement.Height, movement.Radius);
            if (point == null) throw new InvalidOperationException("No hay una aparición despejada para el equipo " + team);
            var body = CreateBody(point.position, point.rotation);
            SceneManager.MoveGameObjectToScene(body, arena);
            body.name = "VersusPlayer-" + player.PlayerId;
            body.GetComponent<PlayerInputReader>().ExternalInput = true;
            body.GetComponent<PlayerLook>().MenuControlsCursor = true;
            var vitality = body.GetComponent<HealthComponent>();
            // The scene template has already run Awake and can carry a generated serialized ID.
            vitality.SetStableId(++nextCombatantId);
            vitality.SetTeam(team + 1);
            vitality.AllowWeapons = role == 0;
            definition?.Apply(body);
            var resolver = body.GetComponent<DamageResolverHost>().Resolver;
            resolver.FriendlyFire = friendlyFire;
            resolver.Confirmed += RecordAssistDamage;
            resolver.Killed += AwardKill;
            foreach (var camera in body.GetComponentsInChildren<Camera>(true)) camera.enabled = false;
            foreach (var listener in body.GetComponentsInChildren<AudioListener>(true)) listener.enabled = false;
            foreach (var renderer in body.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
            body.GetComponent<CombatHud>().enabled = false;
            // Replicated confirmations produce the owning client's audio; server bodies stay silent.
            body.GetComponent<CombatAudio>().enabled = false;
            body.GetComponent<CombatEffects>().enabled = false;
            body.GetComponent<CameraFeedback>().enabled = false;
            body.GetComponent<PlayerImpactFeedback>().RenderWorldMarks = false;
            body.GetComponent<PlayerLife>().SetSpawnContext(null, spawns[role]);
            body.SetActive(true);
            body.GetComponent<PlayerLook>().ResetLook(point.rotation);
            HideBodyPresentation(body);
            Physics.SyncTransforms();
            body.GetComponent<WeaponController>().ClearInventory();
            body.GetComponent<LocalProjectileSpawner>().Spawned += ReplicateProjectile;
            var avatar = runner.Spawn(StatePrefab, point.position, point.rotation, player, (_, obj) =>
            {
                var state = obj.GetComponent<VersusState>();
                state.Team = team;
                state.Monster = role == 1;
                state.Archetype = kind;
                state.MarineIndex = match.MarineChoices.TryGet(player, out var marine) ? marine : 0;
            });
            var avatarState = avatar.GetComponent<VersusState>();
            avatarState.BindBody(body);
            body.GetComponent<PlayerCombat>().HitscanHistory = new HitscanHistory(this, avatarState);
            if (role == 1)
                body.GetComponent<PlayerLife>().PreparingRespawn += () =>
                {
                    var next = ChoiceFor(player);
                    if (next == avatarState.Archetype) return;
                    MonsterDefinition.Get(next).Apply(body);
                    avatarState.Archetype = next;
                };
            runner.SetPlayerObject(player, avatar);
        }

        void ConfirmPickup(PickupDefinition definition, GameObject collector)
        {
            foreach (var player in seats.Keys)
                if (runner.TryGetPlayerObject(player, out var obj) && obj != null && obj.GetComponent<VersusState>().Body == collector)
                { obj.GetComponent<VersusState>().ConfirmPickup(definition); break; }
        }

        public GameObject CreatePredictedBody(VersusState player)
        {
            if (runner == null || player.Runner != runner || !player.HasInputAuthority || runner.IsServer || template == null) return null;
            var body = CreateBody(player.Position, Quaternion.identity);
            body.name = "PredictedLocalBody";
            SceneManager.MoveGameObjectToScene(body, arena);
            foreach (var behaviour in body.GetComponentsInChildren<MonoBehaviour>(true)) behaviour.enabled = false;
            foreach (var camera in body.GetComponentsInChildren<Camera>(true)) camera.enabled = false;
            foreach (var listener in body.GetComponentsInChildren<AudioListener>(true)) listener.enabled = false;
            foreach (var renderer in body.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
            foreach (var audio in body.GetComponentsInChildren<AudioSource>(true)) { audio.playOnAwake = false; audio.Stop(); }
            var input = body.GetComponent<PlayerInputReader>();
            input.ExternalInput = true;
            var move = body.GetComponent<Meatgrinder.Movement.PlayerMovement>();
            move.ExternalSimulation = true;
            move.enabled = true;
            body.GetComponent<PlayerLook>().MenuControlsCursor = true;
            MonsterDefinition.Get(player.Archetype)?.Apply(body);
            body.SetActive(true);
            HideBodyPresentation(body);
            return body;
        }

        GameObject CreateBody(Vector3 position, Quaternion rotation)
        {
            if (bodyFactory == null)
            {
                bodyFactory = new GameObject("InactiveBodyFactory").transform;
                bodyFactory.SetParent(transform, false);
                bodyFactory.gameObject.SetActive(false);
            }
            var source = rules.CombatantPrefab != null ? rules.CombatantPrefab : template;
            var body = Instantiate(source, bodyFactory, false);
            body.SetActive(false);
            body.transform.SetParent(null, false);
            body.transform.SetPositionAndRotation(position, rotation);
            return body;
        }

        static void HideBodyPresentation(GameObject body)
        {
            // Authoritative host bodies and predicted client bodies must never render
            // their local/debug HUDs on top of the shared online presentation.
            foreach (var hud in body.GetComponentsInChildren<CombatHud>(true)) hud.enabled = false;
            foreach (var readout in body.GetComponentsInChildren<CombatReadout>(true)) readout.enabled = false;
            foreach (var readout in body.GetComponentsInChildren<MovementProbeReadout>(true)) readout.enabled = false;
            foreach (var canvas in body.GetComponentsInChildren<Canvas>(true)) canvas.enabled = false;
            foreach (var renderer in body.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
            foreach (var audio in body.GetComponentsInChildren<AudioSource>(true)) audio.Stop();
        }

        MonsterKind ChoiceFor(PlayerRef player) =>
            match.MonsterChoices.TryGet(player, out var choice) ? choice : MonsterKind.Light;

        void ReplicateProjectile(RocketProjectile rocket)
        {
            if (match == null || match.Phase != VersusPhase.Playing) return;
            var obj = runner.Spawn(StatePrefab, rocket.transform.position, rocket.transform.rotation, onBeforeSpawned: (_, spawned) =>
            {
                var state = spawned.GetComponent<VersusState>();
                state.IsProjectile = true;
                state.Position = rocket.transform.position;
            });
            if (obj != null) obj.GetComponent<VersusState>().BindProjectile(rocket);
            if (obj != null) rocket.Exploded += point =>
            {
                if (obj != null && obj.IsValid) obj.GetComponent<VersusState>().RPC_Explosion(point);
            };
        }

        void ReplicateLoot(DeathLoot loot)
        {
            if (runner == null || !runner.IsServer || match == null || match.Phase != VersusPhase.Playing) return;
            var obj = runner.Spawn(StatePrefab, loot.transform.position, Quaternion.identity, onBeforeSpawned: (_, spawned) =>
            {
                var state = spawned.GetComponent<VersusState>();
                state.IsLoot = true;
                state.Position = loot.transform.position;
            });
            obj.GetComponent<VersusState>().BindLoot(loot);
        }

        void ConfirmLoot(GameObject collector)
        {
            if (runner == null || !runner.IsServer) return;
            foreach (var player in seats.Keys)
                if (runner.TryGetPlayerObject(player, out var obj) && obj != null && obj.GetComponent<VersusState>().Body == collector)
                { obj.GetComponent<VersusState>().ConfirmLoot(); break; }
        }

        void OnDestroy()
        {
            DeathLoot.Dropped -= ReplicateLoot;
            DeathLoot.Collected -= ConfirmLoot;
            if (confirmedAudio != null) Destroy(confirmedAudio);
            if (bodyFactory != null) Destroy(bodyFactory.gameObject);
        }

        void Despawn(PlayerRef player)
        {
            if (runner.TryGetPlayerObject(player, out var obj) && obj != null)
            {
                runner.SetPlayerObject(player, null);
                runner.Despawn(obj);
                foreach (var stale in hitHistory.Keys.Where(state => state == null || state.Object == obj).ToArray()) hitHistory.Remove(stale);
            }
        }

        void RecordAssistDamage(DamageInfo hit, float applied)
        {
            if (runner == null || !runner.IsServer || match == null || match.Phase != VersusPhase.Playing ||
                (hit.Target is HealthComponent target && target.GetComponent<IConfirmedDeathReaction>() != null) ||
                hit.Type == DamageType.Void || hit.AttackerId == hit.Target.StableId || hit.AttackerTeam == hit.Target.TeamId) return;
            assistTracker.Record(hit.Target.StableId, hit.AttackerId, applied, Time.time, rules.AssistWindowSeconds);
        }

        void AwardKill(DamageInfo hit)
        {
            if (match.Phase != VersusPhase.Playing) return;
            if (hit.Target is HealthComponent environmental && environmental.GetComponent<IConfirmedDeathReaction>() != null) return;
            var assists = assistTracker.Consume(hit.Target.StableId, hit.AttackerId, Time.time,
                rules.AssistWindowSeconds, rules.AssistMinimumDamage);
            if (hit.AttackerId > 0 && hit.AttackerId != hit.Target.StableId && hit.Type != DamageType.Void &&
                hit.AttackerTeam != 0 && hit.AttackerTeam != hit.Target.TeamId)
            {
                foreach (var owner in seats.Keys)
                {
                    if (!runner.TryGetPlayerObject(owner, out var stateObject) || stateObject == null) continue;
                    var state = stateObject.GetComponent<VersusState>();
                    if (state == null || state.Vitality == null || !assists.Contains(state.Vitality.StableId)) continue;
                    int total = match.MatchAssists.TryGet(owner, out var count) ? count : 0;
                    match.MatchAssists.Set(owner, total + 1);
                }
            }
            string attackerName = "VACÍO", victimName = "JUGADOR";
            foreach (var owner in seats.Keys)
            {
                if (!runner.TryGetPlayerObject(owner, out var stateObject) || stateObject == null) continue;
                var state = stateObject.GetComponent<VersusState>();
                if (state.Vitality.StableId == hit.AttackerId) attackerName = "P" + owner.PlayerId;
                if (state.Vitality.StableId == hit.Target.StableId) victimName = "P" + owner.PlayerId;
            }
            string message = hit.AttackerId == hit.Target.StableId ? victimName + " / SUICIDIO" : attackerName + " → " + victimName;
            match.KillFeed = string.Join("\n", (message + "\n" + match.KillFeed).Split('\n').Take(4));
            if (hit.AttackerId == hit.Target.StableId) return;
            foreach (var player in seats.Keys)
            {
                if (!runner.TryGetPlayerObject(player, out var obj) || obj == null) continue;
                var attacker = obj.GetComponent<VersusState>();
                if (attacker.Vitality.StableId != hit.AttackerId || attacker.Vitality.TeamId == hit.Target.TeamId) continue;
                attacker.Kills++;
                int total = match.MatchKills.TryGet(player, out var kills) ? kills : 0;
                match.MatchKills.Set(player, total + 1);
                if (match.Mode == VersusMode.Campaign) return;
                if (attacker.Team == 0) { match.ScoreA++; roundScoreA++; }
                else { match.ScoreB++; roundScoreB++; }
                killLimitReached = Mathf.Max(roundScoreA, roundScoreB) >= rules.ContinuousKillLimit;
                return;
            }
        }

        void ExitReached(HealthComponent body)
        {
            if (!busy && match.Mode == VersusMode.Campaign && match.Phase == VersusPhase.Playing && body.AllowWeapons)
                routeCompleted = true;
        }

        async Task Advance(bool completedRoute)
        {
            if (match.Mode == VersusMode.Campaign && completedRoute)
            {
                if (match.Half == 0) match.ScoreA++;
                else match.ScoreB++;
            }
            if (match.Mode == VersusMode.Private)
            {
                EndMatch();
                return;
            }
            if (match.Mode == VersusMode.Continuous)
            {
                if (++roundsPlayed < local.Maps.Length)
                    await LoadRound((match.Map + 1) % local.Maps.Length);
                else EndMatch();
                return;
            }
            if (match.Map + 1 < local.Maps.Length)
                await LoadRound(match.Map + 1);
            else if (match.Mode == VersusMode.Campaign && match.Half == 0)
            {
                match.Half = 1;
                await LoadRound(0);
            }
            else EndMatch();
        }

        void EndMatch(int forfeitWinner = 0)
        {
            match.FinalScoreboard = BuildScoreboard();
            match.ForfeitWinner = forfeitWinner;
            match.Phase = VersusPhase.Results;
            match.Deadline = TickTimer.None;
            foreach (var player in seats.Keys.ToArray()) Despawn(player);
        }

        void StartMatch()
        {
            if (runner == null || !runner.IsServer || match == null || busy ||
                (match.Phase != VersusPhase.Lobby && match.Phase != VersusPhase.Results) || !match.FullRosterReady) return;
            runner.SessionInfo.IsOpen = false;
            match.MatchRoster.Clear();
            match.MatchKills.Clear();
            match.MatchDeaths.Clear();
            match.MatchAssists.Clear();
            match.FinalScoreboard = "";
            match.KillFeed = "";
            foreach (var assignment in match.TeamByPlayer)
            {
                match.MatchRoster.Set(assignment.Key, assignment.Value);
                match.MatchKills.Set(assignment.Key, 0);
                match.MatchDeaths.Set(assignment.Key, 0);
                match.MatchAssists.Set(assignment.Key, 0);
            }
            match.Half = match.ScoreA = match.ScoreB = 0;
            match.ForfeitWinner = roundsPlayed = 0;
            paused = false;
            _ = LoadRound(match.Mode == VersusMode.Campaign ? 0 : firstMap);
        }

        bool HasBothTeams() => match != null &&
            match.CountTeam(VersusTeam.Marines) > 0 && match.CountTeam(VersusTeam.Demons) > 0;

        int WinnerByForfeit() => match.CountTeam(VersusTeam.Marines) > 0 ? 1 : 2;

        public void RecordDeath(VersusState player)
        {
            if (runner == null || !runner.IsServer || match == null || match.Phase != VersusPhase.Playing) return;
            var owner = player.Object.InputAuthority;
            int total = match.MatchDeaths.TryGet(owner, out var deaths) ? deaths : 0;
            match.MatchDeaths.Set(owner, total + 1);
        }

        void BuildRoomMenu()
        {
            roomCanvas = GameUi.Canvas(transform, "VersusMenu", 110);
            roomCanvas.GetComponent<UnityEngine.UI.CanvasScaler>().screenMatchMode = UnityEngine.UI.CanvasScaler.ScreenMatchMode.Expand;
            roomCanvas.gameObject.AddComponent<UnityEngine.UI.GraphicRaycaster>();
            var root = roomCanvas.transform;
            GameUi.Image(GameUi.Fill(root, "Base"), GameUi.Ink);
            var menu = GetComponent<SessionMenu>();
            ScreenBackground.Create(root, menu != null ? menu.MenuBackground : null);
            GameUi.Image(GameUi.Rect(root, "Rule", Vector2.up, Vector2.up, new Vector2(64, -70), new Vector2(1470, 7)), GameUi.Accent);
            GameUi.Text(root, "Brand", "MEATGRINDER", Vector2.up, Vector2.up, new Vector2(64, -83),
                new Vector2(1460, 150), 100, GameUi.Paper, role: UiFontRole.Display);
            roomTitle = RoomText(root, "Heading", "MULTIJUGADOR", 68, -218, 1250, 44, 23, UiFontRole.System);

            var panel = GameUi.Rect(root, "RoomPanel", Vector2.up, Vector2.up, new Vector2(48, -295), new Vector2(1488, 520));
            GameUi.Panel(panel).color = GameUi.Ink;
            roomSetup = GameUi.Fill(panel, "CreateOrJoin");
            roomSummary = GameUi.Fill(panel, "RoomSummary");
            RoomText(roomSetup, "RoomCodeLabel", "CÓDIGO DE SALA", 32, -20, 550, 30, 19, UiFontRole.System);
            var entry = GameUi.Rect(roomSetup, "RoomCode", Vector2.up, Vector2.up, new Vector2(32, -54), new Vector2(610, 56));
            var plate = GameUi.Panel(entry, false);
            plate.raycastTarget = true;
            roomCode = entry.gameObject.AddComponent<UnityEngine.UI.InputField>();
            roomCode.targetGraphic = plate;
            roomCode.characterLimit = 24;
            roomCode.textComponent = RoomText(entry, "Value", "", 18, 0, 570, 56, 24, UiFontRole.System);
            roomCode.textComponent.supportRichText = false;
            var placeholder = RoomText(entry, "Placeholder", "4–24 LETRAS, NÚMEROS O GUIONES", 18, 0, 570, 56, 19, UiFontRole.System);
            placeholder.color = GameUi.Muted;
            roomCode.placeholder = placeholder;
            roomCode.onValueChanged.AddListener(value => room = value);

            RoomText(roomSetup, "ModeLabel", "MODALIDAD", 32, -132, 610, 32, 19, UiFontRole.System);
            var names = new[] { "Versus Campaign", "Versus Continuous", "Private Match" };
            modeMarkers = new UnityEngine.UI.Image[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                var option = (VersusMode)i;
                modeMarkers[i] = ChoiceMarker(RoomButton(roomSetup, option.ToString(), names[i], 32, -170 - i * 64, 610,
                    () => { mode = option; if (mode != VersusMode.Private) friendlyFire = false; }));
            }
            RoomText(roomSetup, "TeamSizeLabel", "TAMAÑO DE EQUIPOS", 700, -20, 650, 30, 19, UiFontRole.System);
            sizeMarkers = new[]
            {
                ChoiceMarker(RoomButton(roomSetup, "TwoPerTeam", "2 CONTRA 2", 700, -54, 270, () => teamSize = 2)),
                ChoiceMarker(RoomButton(roomSetup, "FourPerTeam", "4 CONTRA 4", 982, -54, 270, () => teamSize = 4))
            };
            regionButton = RoomButton(roomSetup, "Region", "REGIÓN " + selectedRegion.ToUpperInvariant(), 1280, -54, 160, () =>
            {
                int index = Array.IndexOf(regionChoices, selectedRegion);
                selectedRegion = regionChoices[(index + 1) % regionChoices.Length];
                SetCaption(regionButton, "REGIÓN " + selectedRegion.ToUpperInvariant());
            });
            mapOptions = GameUi.Fill(roomSetup, "MapOptions");
            RoomText(mapOptions, "MapLabel", "MAPA INICIAL", 700, -132, 650, 32, 19, UiFontRole.System);
            mapMarkers = new UnityEngine.UI.Image[local.Maps.Length];
            for (int i = 0; i < mapMarkers.Length; i++)
            {
                int index = i;
                mapMarkers[i] = ChoiceMarker(RoomButton(mapOptions, local.Maps[i].MapId, local.Maps[i].MapId,
                    700 + i * 135, -170, 124, () => firstMap = index));
            }
            mapName = RoomText(mapOptions, "MapName", "", 700, -232, 650, 34, 22, UiFontRole.Industrial);
            fireOption = RoomButton(roomSetup, "FriendlyFire", "FUEGO AMIGO", 700, -280, 380, () => friendlyFire = !friendlyFire);
            fireMarker = ChoiceMarker(fireOption);
            RoomButton(roomSetup, "CreateRoom", "CREAR SALA", 32, -380, 310, () => _ = Connect(true));
            RoomButton(roomSetup, "JoinRoom", "UNIRSE POR CÓDIGO", 356, -380, 310, () => _ = Connect(false));
            roomDetails = RoomText(roomSummary, "RoomDetails", "", 32, -18, 740, 100, 24, UiFontRole.Industrial);
            rosterText = RoomText(roomSummary, "Roster", "", 32, -110, 740, 136, 15, UiFontRole.System);
            teamOptions = GameUi.Fill(roomSummary, "TeamSelection");
            RoomText(teamOptions, "TeamLabel", "ELIGE EQUIPO", 810, -28, 630, 34, 20, UiFontRole.System);
            teamButtons[0] = RoomButton(teamOptions, "Marines", "MARINES", 810, -72, 560, () => match.RPC_ChooseTeam(VersusTeam.Marines));
            teamButtons[1] = RoomButton(teamOptions, "Demons", "DEMONIOS", 810, -140, 560, () => match.RPC_ChooseTeam(VersusTeam.Demons));
            RoomButton(teamOptions, "ReleaseSlot", "LIBERAR PLAZA", 810, -208, 270, () => match.RPC_ChooseTeam(VersusTeam.Unassigned));
            for (int i = 0; i < teamButtons.Length; i++) teamMarkers[i] = ChoiceMarker(teamButtons[i]);
            monsterOptions = GameUi.Fill(roomSummary, "MonsterSelection");
            RoomText(monsterOptions, "MonsterLabel", "DEMONIO PARA LA SIGUIENTE APARICIÓN", 32, -230, 900, 35, 20, UiFontRole.System);
            lightMarker = MonsterButton(MonsterKind.Light, 32);
            heavyMarker = MonsterButton(MonsterKind.Heavy, 500);
            marineOptions = GameUi.Fill(roomSummary, "MarineSelection");
            RoomText(marineOptions, "MarineLabel", "ELIGE MARINE / MODELO", 32, -230, 740, 35, 20, UiFontRole.System);
            for (int i = 0; i < marineButtons.Length; i++)
            {
                int index = i;
                var definition = MarineDefinition.Get(i);
                marineButtons[i] = RoomButton(marineOptions, "Marine" + (i + 1), definition != null ? definition.DisplayName : "MARINE " + (i + 1),
                    32 + (i % 2) * 360, -268 - (i / 2) * 50, 340, () => match.RPC_ChooseMarine(index), height: 44);
                marineMarkers[i] = ChoiceMarker(marineButtons[i]);
            }
            var preview = GameUi.Rect(roomSummary, "CharacterPreview", Vector2.up, Vector2.up, new Vector2(1110, -210), new Vector2(160, 160));
            characterPreview = preview.gameObject.AddComponent<CharacterPreview>();
            characterPreview.Initialize(preview.gameObject.AddComponent<UnityEngine.UI.RawImage>());
            primaryAction = RoomButton(roomSummary, "RoomAction", "", 32, -380, 310,
                () =>
                {
                    if (paused && match.Phase == VersusPhase.Playing) paused = false;
                    else if (match.Phase == VersusPhase.Results) ReopenLobby();
                    else StartMatch();
                });
            readyAction = RoomButton(roomSummary, "Ready", "PREPARADO", 365, -380, 330, () =>
            {
                bool ready = match.ReadyPlayers.TryGet(runner.LocalPlayer, out var value) && value;
                match.RPC_SetReady(!ready);
            });
            roomStatus = RoomText(panel, "RoomStatus", "", 32, -450, 1390, 48, 22, UiFontRole.System);
            leaveAction = RoomButton(panel, "LeaveRoom", "VOLVER", 1115, -380, 325, () => _ = Leave());
            optionsAction = RoomButton(panel, "OnlineOptions", "OPCIONES", 720, -380, 360,
                () => GetComponent<SessionMenu>().OpenOnlineOptions());
            RefreshRoomMenu();
        }

        UnityEngine.UI.Image MonsterButton(MonsterKind kind, int x)
        {
            var definition = MonsterDefinition.Get(kind);
            var label = $"{definition.DisplayName}   /   {definition.Health.MaxHealth:0} PS   ·   {definition.Melee.Damage:0} DAÑO";
            return ChoiceMarker(RoomButton(monsterOptions, kind.ToString(), label, x, -270, 450,
                () => match.RPC_ChooseMonster(kind)));
        }

        UnityEngine.UI.Button RoomButton(Transform parent, string name, string label, int x, int y, int width,
            UnityEngine.Events.UnityAction action, int height = 56) =>
            GameUi.Button(parent, name, label, new Vector2(x, y), new Vector2(width, height), action, () => local.ReduceMotion);

        static UnityEngine.UI.Text RoomText(Transform parent, string name, string label, int x, int y, int width, int height,
            int size, UiFontRole font) =>
            GameUi.Text(parent, name, label, Vector2.up, Vector2.up, new Vector2(x, y), new Vector2(width, height), size,
                GameUi.Paper, role: font);

        static UnityEngine.UI.Image ChoiceMarker(UnityEngine.UI.Button button)
        {
            var strip = GameUi.Rect(button.transform, "CurrentChoice", Vector2.zero, Vector2.zero, new Vector2(16, 4),
                new Vector2(((RectTransform)button.transform).sizeDelta.x - 32, 3));
            return GameUi.Image(strip, GameUi.Accent);
        }

        void RefreshRoomMenu()
        {
            if (roomCanvas == null) return;
            bool visible = PanelVisible && !leaving && !GetComponent<SessionMenu>().OnlineOptionsOpen;
            if (!visible) characterPreview.Show(null, false);
            roomCanvas.gameObject.SetActive(visible);
            if (!visible) return;
            bool setup = match == null && runner == null && !busy;
            roomSetup.gameObject.SetActive(setup);
            roomSummary.gameObject.SetActive(!setup);
            roomTitle.text = setup ? "MULTIJUGADOR / CREAR O UNIRSE" : "MULTIJUGADOR";
            leaveAction.interactable = !busy;
            optionsAction.interactable = !busy;
            SetCaption(leaveAction, runner == null ? "VOLVER" : "SALIR DE SALA");
            roomStatus.text = status;
            var selectedTeam = VersusTeam.Marines;
            bool lobby = match != null && match.Phase == VersusPhase.Lobby;
            if (!lobby && !(paused && viewedPlayer != null && viewedPlayer.Monster)) characterPreview.Show(null, false);
            readyAction.gameObject.SetActive(lobby);
            bool assigned = lobby && match.TeamByPlayer.TryGet(runner.LocalPlayer, out selectedTeam) && selectedTeam != VersusTeam.Unassigned;
            if (setup)
            {
                for (int i = 0; i < modeMarkers.Length; i++) modeMarkers[i].enabled = i == (int)mode;
                for (int i = 0; i < mapMarkers.Length; i++) mapMarkers[i].enabled = i == firstMap;
                sizeMarkers[0].enabled = teamSize == 2;
                sizeMarkers[1].enabled = teamSize == 4;
                mapOptions.gameObject.SetActive(mode != VersusMode.Campaign);
                mapName.text = local.Maps[firstMap].DisplayName;
                fireOption.gameObject.SetActive(mode == VersusMode.Private);
                fireMarker.enabled = friendlyFire;
                SetCaption(fireOption, friendlyFire ? "FUEGO AMIGO  /  SÍ" : "FUEGO AMIGO  /  NO");
            }
            else
            {
                string action = "";
                roomDetails.text = "";
                teamOptions.gameObject.SetActive(lobby);
                monsterOptions.gameObject.SetActive((assigned && selectedTeam == VersusTeam.Demons) ||
                    (paused && viewedPlayer != null && viewedPlayer.Monster));
                marineOptions.gameObject.SetActive(assigned && selectedTeam == VersusTeam.Marines);
                if (assigned)
                    for (int i = 0; i < marineButtons.Length; i++)
                    {
                        int index = i;
                        bool occupied = match.MarineChoices.Any(entry => entry.Key != runner.LocalPlayer && entry.Value == index &&
                            match.TeamByPlayer.TryGet(entry.Key, out var team) && team == selectedTeam);
                        marineButtons[i].interactable = !occupied && MarineDefinition.Get(i) != null;
                        marineMarkers[i].enabled = match.MarineChoices.TryGet(runner.LocalPlayer, out var selected) && selected == i;
                    }
                if (lobby)
                {
                    for (int i = 0; i < teamButtons.Length; i++)
                    {
                        var team = (VersusTeam)i;
                        int count = match.CountTeam(team);
                        bool selected = assigned && team == selectedTeam;
                        teamMarkers[i].enabled = selected;
                        teamButtons[i].interactable = selected || count < match.TeamCapacity;
                        SetCaption(teamButtons[i], $"{(team == VersusTeam.Marines ? "MARINES" : "DEMONIOS")}   {count}/{match.TeamCapacity}");
                    }
                }
                if (match != null)
                {
                    rosterText.text = RosterLabel();
                    readyAction.gameObject.SetActive(lobby && assigned);
                    bool ready = match.ReadyPlayers.TryGet(runner.LocalPlayer, out var value) && value;
                    SetCaption(readyAction, ready ? "CANCELAR PREPARADO" : "CONFIRMAR PREPARADO");
                    var choice = ChoiceFor(runner.LocalPlayer);
                    var previewPrefab = assigned && selectedTeam == VersusTeam.Marines && match.MarineChoices.TryGet(runner.LocalPlayer, out var previewMarine) ?
                        MarineDefinition.Get(previewMarine)?.VisualPrefab : MonsterDefinition.Get(choice)?.VisualPrefab;
                    characterPreview.Show(previewPrefab, (lobby && assigned) || (paused && viewedPlayer != null && viewedPlayer.Monster));
                    lightMarker.enabled = choice == MonsterKind.Light;
                    heavyMarker.enabled = choice == MonsterKind.Heavy;
                    string map = local.Maps[match.Map].DisplayName;
                    string detail = match.Phase switch
                    {
                        VersusPhase.Lobby => $"SALA DE ESPERA   /   {runner.ActivePlayers.Count()} JUGADORES",
                        VersusPhase.Loading => $"CARGANDO  {map}",
                        VersusPhase.Results => $"{WinnerLabel()}   /   {match.ScoreA} – {match.ScoreB}",
                        _ => $"PAUSA   /   {map}"
                    };
                    roomDetails.text = $"{match.Mode}   /   {room}   /   {selectedRegion.ToUpperInvariant()}\n\n{detail}";
                    if (paused && match.Phase == VersusPhase.Playing) action = "CONTINUAR";
                    else if (runner.IsServer && !busy)
                        action = match.Phase == VersusPhase.Lobby ? "INICIAR PARTIDA" :
                            match.Phase == VersusPhase.Results ? "VOLVER AL LOBBY" : "";
                }
                primaryAction.gameObject.SetActive(action.Length > 0);
                primaryAction.interactable = paused || (match != null && (match.Phase == VersusPhase.Results || match.FullRosterReady));
                if (lobby && !match.FullRosterReady && string.IsNullOrEmpty(status))
                    roomStatus.text = $"Se necesitan {match.TeamCapacity} Marines y {match.TeamCapacity} Demonios, todos preparados.";
                SetCaption(primaryAction, action);
            }
            var events = EventSystem.current;
            if (events != null && (events.currentSelectedGameObject == null || !events.currentSelectedGameObject.activeInHierarchy))
                events.SetSelectedGameObject(setup ? roomCode.gameObject :
                    teamOptions.gameObject.activeInHierarchy ? (assigned ? teamButtons[(int)selectedTeam] : teamButtons.FirstOrDefault(button => button.interactable) ?? leaveAction).gameObject :
                    primaryAction.gameObject.activeInHierarchy ? primaryAction.gameObject : leaveAction.gameObject);
        }

        static void SetCaption(UnityEngine.UI.Button button, string value) =>
            button.GetComponentInChildren<UnityEngine.UI.Text>(true).text = value;

        void ReopenLobby()
        {
            if (runner == null || !runner.IsServer || match == null || match.Phase != VersusPhase.Results) return;
            foreach (var entry in match.TeamByPlayer) match.ReadyPlayers.Set(entry.Key, false);
            match.TeamsLocked = false;
            match.Phase = VersusPhase.Lobby;
            runner.SessionInfo.IsOpen = true;
        }

        string WinnerLabel() => match.ForfeitWinner == 1 ? "GANA A POR ABANDONO" :
            match.ForfeitWinner == 2 ? "GANA B POR ABANDONO" :
            match.ScoreA == match.ScoreB ? "EMPATE" : match.ScoreA > match.ScoreB ? "GANA A" : "GANA B";

        public void OnPlayerJoined(NetworkRunner current, PlayerRef player)
        {
            if (!current.IsServer || seats.ContainsKey(player)) return;
            int seat = Enumerable.Range(0, teamSize * 2).First(value => !seats.ContainsValue(value));
            seats.Add(player, seat);
            if (match != null && match.Object.IsValid)
            {
                match.TeamByPlayer.Set(player, VersusTeam.Unassigned);
                match.MarineChoices.Set(player, seat / 2);
            }
        }

        public void OnPlayerLeft(NetworkRunner current, PlayerRef player)
        {
            if (!current.IsServer) return;
            Despawn(player);
            seats.Remove(player);
            if (match != null)
            {
                match.MonsterChoices.Remove(player);
                match.TeamByPlayer.Remove(player);
                match.ReadyPlayers.Remove(player);
                match.MarineChoices.Remove(player);
                match.LoadedScenes.Remove(player);
            }
            if (!busy && match != null && match.Phase == VersusPhase.Playing && !HasBothTeams())
                EndMatch(WinnerByForfeit());
        }

        public void OnSceneLoadDone(NetworkRunner current)
        {
            if (current.IsServer) return;
            foreach (var map in local.Maps)
            {
                var scene = SceneManager.GetSceneByName(map.SceneName);
                if (scene.IsValid() && scene.isLoaded) PrepareArena(scene);
            }
            if (match != null && arena.IsValid() && arena.isLoaded && arena.name == local.Maps[match.Map].SceneName)
            {
                completedSceneVersion = match.SceneVersion;
                local.ShowOnlineMap(local.Maps[match.Map], true, 1);
            }
        }

        public void OnSceneLoadStart(NetworkRunner current)
        {
            completedSceneVersion = 0;
            onlineLoadStarted = Time.realtimeSinceStartup;
            if (match != null) local.ShowOnlineMap(local.Maps[match.Map], true, 0);
            if (view != null) return;
            var boot = SceneManager.GetSceneByName("Boot");
            if (boot.IsValid() && boot.isLoaded)
            {
                menuCamera = boot.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Camera>()).FirstOrDefault();
                if (menuCamera != null)
                {
                    menuCamera.enabled = false;
                    menuListener = menuCamera.GetComponent<AudioListener>();
                    if (menuListener != null) menuListener.enabled = false;
                }
            }
            var camera = new GameObject("VersusView", typeof(Camera), typeof(AudioListener));
            camera.transform.SetParent(transform, false);
            view = camera.GetComponent<Camera>();
            view.fieldOfView = local.FieldOfView;
            view.nearClipPlane = .05f;
            worldEffects = camera.AddComponent<CombatEffects>();
        }

        public void OnShutdown(NetworkRunner current, ShutdownReason reason)
        {
            // A late callback from a retired runner must not tear down its replacement.
            if (current != runner) return;
            GetComponent<SessionMenu>().CloseOnlineOptions();
            local.ShowOnlineMap(null, false, 0);
            if (view != null) Destroy(view.gameObject);
            if (menuCamera != null) menuCamera.enabled = true;
            if (menuListener != null) menuListener.enabled = true;
            runner = null;
            busy = false;
            buffered = default;
            match = viewedPlayer = null;
            seats.Clear();
            hitHistory.Clear();
            presentedPlayer = null;
            presentedPhase = null;
            presentedMap = -1;
            paused = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (!leaving && string.IsNullOrEmpty(status)) status = "Sala cerrada: " + reason;
            sceneCleanup = CleanupArena();
            Destroy(current.gameObject);
        }

        async Task CleanupArena()
        {
            var previous = arena;
            arena = default;
            template = null;
            var boot = SceneManager.GetSceneByName("Boot");
            if (boot.IsValid() && boot.isLoaded) SceneManager.SetActiveScene(boot);
            if (previous.IsValid() && previous.isLoaded) await SceneManager.UnloadSceneAsync(previous);
        }

        public void OnConnectRequest(NetworkRunner current, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token)
        {
            if (current != runner || leaving || (match != null && (match.Phase != VersusPhase.Lobby || seats.Count >= match.TeamCapacity * 2))) request.Refuse();
            else request.Accept();
        }
        public void OnConnectedToServer(NetworkRunner current) { }
        public void OnDisconnectedFromServer(NetworkRunner current, NetDisconnectReason reason)
        {
            if (current == runner && !leaving) status = "Conexión perdida: " + reason + ". Vuelve a crear o unirte a una sala.";
        }
        public void OnConnectFailed(NetworkRunner current, NetAddress address, NetConnectFailedReason reason)
        {
            if (current == runner && !leaving) status = "No se pudo conectar: " + reason + ". Comprueba región y código de sala.";
        }
        public void OnInputMissing(NetworkRunner current, PlayerRef player, NetworkInput input) { }
        public void OnSessionListUpdated(NetworkRunner current, List<SessionInfo> sessions) { }
        public void OnCustomAuthenticationResponse(NetworkRunner current, Dictionary<string, object> data) { }
        public void OnHostMigration(NetworkRunner current, HostMigrationToken token)
        {
            if (current != runner || leaving) return;
            // No silent state loss: recovery of an authoritative match is still pending.
            status = "El host abandonó la sala. La partida no puede recuperarse; crea una sala nueva.";
            _ = current.Shutdown();
        }
        public void OnObjectEnterAOI(NetworkRunner current, NetworkObject obj, PlayerRef player) { }
        public void OnObjectExitAOI(NetworkRunner current, NetworkObject obj, PlayerRef player) { }
        public void OnReliableDataReceived(NetworkRunner current, PlayerRef player, ReliableKey key, ReadOnlySpan<byte> data)
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            ReceiveProbeAck(current, player, key, data);
#endif
        }
        public void OnReliableDataProgress(NetworkRunner current, PlayerRef player, ReliableKey key, float progress) { }
        public void OnUserSimulationMessage(NetworkRunner current, SimulationMessagePtr message) { }
    }
}
