using System.Linq;
using System.Text;
using Fusion;
using Meatgrinder.Combat;
using Meatgrinder.Pickups;
using Meatgrinder.Players;
using Meatgrinder.Presentation;
using Meatgrinder.Weapons;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Meatgrinder.Networking
{
    public sealed partial class VersusSession
    {
        UnityEngine.UI.Text matchReadout, inventoryReadout, powerReadout, lifeReadout, scoreboard, pickupReadout;
        UnityEngine.UI.Text killFeed, styleReadout;
        UnityEngine.UI.Image confirmedHit, damageFlash, voidShade;
        AudioSource confirmedAudio;
        PresentationTheme theme;
        CombatEffects worldEffects;
        WeaponDefinition[] weaponDefinitions;
        VersusState presentedPlayer;
        WeaponVisualRig ownerWeaponRig;
        ShotgunView ownerShotgun;
        RocketView ownerRocket;
        int seenShots, seenMelee, seenDamage, seenHits, seenPickups, seenDeaths;
        bool seenReload;
        float hitUntil, flashUntil, pickupUntil;
        float recoilPitch, deathTilt;
        int presentedMap = -1;
        float onlineLoadStarted;
        int reportedSceneVersion;
        int completedSceneVersion;
        VersusPhase? presentedPhase;

        void BuildCombatPresentation()
        {
            var root = vitalsCanvas.transform;
            var top = GameUi.Rect(root, "MatchPlate", new Vector2(.5f, 1), new Vector2(.5f, 1),
                new Vector2(0, -20), new Vector2(1000, 68));
            GameUi.Panel(top, false).color = GameUi.Ink;
            matchReadout = GameUi.Text(top, "Match", "", Vector2.zero, Vector2.zero, new Vector2(18, 6),
                new Vector2(964, 56), 20, GameUi.Paper, TextAnchor.MiddleCenter, UiFontRole.System);
            var ammo = GameUi.Rect(root, "InventoryPlate", Vector2.right, Vector2.right,
                new Vector2(-30, 30), new Vector2(460, 116));
            GameUi.Panel(ammo, false).color = GameUi.Ink;
            inventoryReadout = GameUi.Text(ammo, "Inventory", "", Vector2.zero, Vector2.zero, new Vector2(18, 10),
                new Vector2(424, 96), 24, GameUi.Paper, role: UiFontRole.System);
            powerReadout = GameUi.Text(root, "Powers", "", Vector2.one, Vector2.one, new Vector2(-30, -110),
                new Vector2(390, 290), 19, GameUi.Paper, TextAnchor.UpperRight, UiFontRole.System);
            killFeed = GameUi.Text(root, "KillFeed", "", Vector2.up, Vector2.up, new Vector2(30, -110),
                new Vector2(500, 160), 18, GameUi.Paper, TextAnchor.UpperLeft, UiFontRole.System);
            styleReadout = GameUi.Text(root, "Style", "", Vector2.up, Vector2.up, new Vector2(30, -280),
                new Vector2(300, 42), 22, GameUi.Accent, TextAnchor.MiddleLeft, UiFontRole.System);
            lifeReadout = GameUi.Text(root, "LifeState", "", new Vector2(.5f, .5f), new Vector2(.5f, .5f),
                new Vector2(0, -90), new Vector2(900, 150), 30, GameUi.Paper, TextAnchor.MiddleCenter, UiFontRole.System);
            pickupReadout = GameUi.Text(root, "Pickup", "", new Vector2(.5f, .5f), new Vector2(.5f, .5f),
                new Vector2(0, -180), new Vector2(900, 42), 22, GameUi.Paper, TextAnchor.MiddleCenter, UiFontRole.Industrial);
            GameUi.Text(root, "Aim", "+", new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero,
                new Vector2(30, 30), 24, GameUi.Paper, TextAnchor.MiddleCenter, UiFontRole.System);
            confirmedHit = GameUi.Image(GameUi.Rect(root, "ConfirmedHit", new Vector2(.5f, .5f), new Vector2(.5f, .5f),
                Vector2.zero, new Vector2(5, 5)), GameUi.Accent);
            voidShade = GameUi.Image(GameUi.Fill(root, "VoidShade"), Color.clear);
            damageFlash = GameUi.Image(GameUi.Fill(root, "DamageFlash"), Color.clear);
            // State messages and data remain readable over the combat overlays.
            lifeReadout.transform.SetAsLastSibling();
            var board = GameUi.Rect(root, "Scoreboard", new Vector2(.5f, .5f), new Vector2(.5f, .5f),
                Vector2.zero, new Vector2(1040, 460));
            GameUi.Panel(board).color = GameUi.Ink;
            scoreboard = GameUi.Text(board, "Rows", "", Vector2.zero, Vector2.zero, new Vector2(24, 24),
                new Vector2(992, 412), 22, GameUi.Paper, TextAnchor.UpperLeft, UiFontRole.System);
            board.gameObject.SetActive(false);
            confirmedAudio = gameObject.AddComponent<AudioSource>();
            confirmedAudio.playOnAwake = false;
            confirmedAudio.spatialBlend = 0;
        }

        string RosterLabel()
        {
            if (match == null) return "";
            if (match.Phase == VersusPhase.Results) return match.FinalScoreboard;
            var text = new StringBuilder();
            foreach (var assignment in match.TeamByPlayer.OrderBy(entry => (int)entry.Value).ThenBy(entry => entry.Key.PlayerId))
            {
                bool ready = match.ReadyPlayers.TryGet(assignment.Key, out var value) && value;
                text.Append(assignment.Value == VersusTeam.Marines ? "MARINE  " : assignment.Value == VersusTeam.Demons ? "DEMONIO " : "SIN EQUIPO ");
                text.Append("P").Append(assignment.Key.PlayerId);
                if (assignment.Key == runner.LocalPlayer) text.Append(" (TÚ)");
                if (assignment.Value == VersusTeam.Marines && match.MarineChoices.TryGet(assignment.Key, out var marine))
                    text.Append(" / ").Append(MarineDefinition.Get(marine)?.DisplayName ?? "MARINE");
                text.Append(ready ? "  / PREPARADO" : "  / ELIGIENDO").AppendLine();
            }
            return text.ToString();
        }

        string BuildScoreboard()
        {
            var board = new StringBuilder("EQUIPO   JUGADOR          BAJAS   ASIST.   MUERTES\n");
            if (runner == null) return board.ToString();
            foreach (var assignment in match.MatchRoster.OrderBy(entry => (int)entry.Value).ThenBy(entry => entry.Key.PlayerId))
            {
                var player = assignment.Key;
                board.Append(assignment.Value == VersusTeam.Marines ? "A        " : "B        ").Append("P").Append(player.PlayerId)
                    .Append("                ").Append(match.MatchKills.TryGet(player, out var kills) ? kills : 0)
                    .Append("       ").Append(match.MatchAssists.TryGet(player, out var assists) ? assists : 0)
                    .Append("       ").Append(match.MatchDeaths.TryGet(player, out var deaths) ? deaths : 0).AppendLine();
            }
            return board.ToString();
        }

        void UpdateOnlinePresentation()
        {
            if (match == null || runner == null) return;
            if (presentedPhase != match.Phase || presentedMap != match.Map)
            {
                if (match.Phase == VersusPhase.Playing && local.OnlineLoading && Time.realtimeSinceStartup - onlineLoadStarted < local.MinimumLoadingSeconds) return;
                if (match.Phase == VersusPhase.Loading && (presentedMap != match.Map || presentedPhase != VersusPhase.Loading))
                    onlineLoadStarted = Time.realtimeSinceStartup;
                presentedPhase = match.Phase;
                presentedMap = match.Map;
                local.ShowOnlineMap(match.Phase == VersusPhase.Lobby ? null : local.Maps[match.Map],
                    match.Phase == VersusPhase.Loading, match.Phase == VersusPhase.Loading ? 0 : 1);
            }
            if (match.Phase == VersusPhase.Loading && reportedSceneVersion != match.SceneVersion && completedSceneVersion == match.SceneVersion &&
                arena.IsValid() && arena.isLoaded && arena.name == local.Maps[match.Map].SceneName &&
                Time.realtimeSinceStartup - onlineLoadStarted >= local.MinimumLoadingSeconds)
            {
                reportedSceneVersion = match.SceneVersion;
                match.RPC_SceneReady(match.SceneVersion);
            }
            if (viewedPlayer == null) return;
            var player = viewedPlayer;
            styleReadout.text = player.StyleValue > 0 ? $"ESTILO  {StyleMeter.RankLabel(player.StyleRank)}  /  {player.StyleValue:0}" : "";
            killFeed.text = match.KillFeed;
            if (ownerWeaponRig == null && player.Body != null && view != null)
            {
                var source = player.Body.GetComponentInChildren<WeaponVisualRig>(true);
                if (source != null)
                {
                    // Copy only the existing presentation hierarchy; no Health/WeaponController clone.
                    var rigObject = Instantiate(source.gameObject, view.transform, false);
                    ownerWeaponRig = rigObject.GetComponent<WeaponVisualRig>();
                    ownerWeaponRig.NetworkPresentation = true; ownerWeaponRig.enabled = true;
                    ownerShotgun = rigObject.GetComponent<ShotgunView>();
                    ownerRocket = rigObject.GetComponent<RocketView>();
                    if (ownerShotgun != null) { ownerShotgun.enabled = false; ownerShotgun.NetworkPresentation = true; ownerShotgun.enabled = true; }
                    if (ownerRocket != null) { ownerRocket.enabled = false; ownerRocket.NetworkPresentation = true; ownerRocket.enabled = true; }
                    foreach (var renderer in rigObject.GetComponentsInChildren<Renderer>(true)) renderer.enabled = !renderer.name.Contains("Flash");
                }
            }
            if (presentedPlayer != player)
            {
                presentedPlayer = player;
                seenShots = player.ShotSerial; seenMelee = player.MeleeSerial; seenDamage = player.DamageSerial;
                seenHits = player.HitSerial; seenPickups = player.PickupSerial; seenDeaths = player.Deaths;
                seenReload = player.Reloading;
            }
            matchReadout.text = $"EQUIPO {(player.Team == 0 ? "A" : "B")}  /  {(player.Monster ? "DEMONIOS" : "MARINES")}   {match.ScoreA} – {match.ScoreB}   {Mathf.CeilToInt(match.Deadline.RemainingTime(runner) ?? 0)} s";
            var weapon = weaponDefinitions != null && player.WeaponSlot > 0 && player.WeaponSlot <= weaponDefinitions.Length ? weaponDefinitions[player.WeaponSlot - 1] : null;
            if (ownerWeaponRig != null)
            {
                ownerWeaponRig.gameObject.SetActive(!PanelVisible && player.Health > 0);
                ownerWeaponRig.NetworkAlive = player.Health > 0;
                ownerWeaponRig.NetworkWeaponId = !player.Monster && weapon != null ? weapon.WeaponId : "melee";
                ownerWeaponRig.NetworkSwing = player.Swing;
                ownerWeaponRig.NetworkSpeed = new Vector2(player.Velocity.x, player.Velocity.z).magnitude;
                if (ownerShotgun != null) ownerShotgun.NetworkReloadProgress = player.ReloadProgress;
                if (ownerRocket != null) ownerRocket.NetworkReloadProgress = player.ReloadProgress;
            }
            inventoryReadout.text = player.Monster ? $"{MonsterDefinition.Get(player.Archetype)?.DisplayName}\nMELEE" :
                weapon != null ? $"{weapon.DisplayName.ToUpperInvariant()}\n{player.Loaded} / {player.Reserve}" : "MELEE / CUCHILLA";
            if (player.Reloading) inventoryReadout.text += "  · RECARGANDO";
            var powers = new StringBuilder();
            for (int i = 0; i < player.PowerSeconds.Length; i++)
                if (player.PowerSeconds[i] > 0) powers.Append(PresentationTheme.PowerName((PowerUpType)i)).Append("  ").Append(player.PowerSeconds[i].ToString("0.0")).AppendLine(" s");
            powerReadout.text = powers.ToString();
            lifeReadout.text = player.Health <= 0 ? $"HAS MUERTO\nREAPARICIÓN EN {player.RespawnSeconds:0.0} s" :
                player.VoidProgress > 0 ? "VACÍO / DAÑO PROGRESIVO" : player.Protected ? "PROTECCIÓN DE APARICIÓN" : "";
            if (player.ShotSerial != seenShots)
            {
                seenShots = player.ShotSerial; Sound(weapon != null ? weapon.ShotSound : null);
                if (!local.ReduceMotion && weapon != null) recoilPitch = Mathf.Min(12, recoilPitch + weapon.RecoilPitch);
                if (weapon != null && weapon.WeaponId == "shotgun") ownerShotgun?.PlayShotPose();
                else if (weapon != null && weapon.WeaponId == "rocket_launcher") ownerRocket?.PlayShotPose();
            }
            if (player.MeleeSerial != seenMelee) { seenMelee = player.MeleeSerial; Sound(theme?.Sound(3)); }
            if (player.DamageSerial != seenDamage) { seenDamage = player.DamageSerial; Sound(theme?.Sound(4)); flashUntil = Time.unscaledTime + .12f; }
            if (player.HitSerial != seenHits) { seenHits = player.HitSerial; Sound(theme?.Sound(7)); hitUntil = Time.unscaledTime + .12f; }
            if (player.PickupSerial != seenPickups) { seenPickups = player.PickupSerial; Sound(theme?.Sound(6)); pickupReadout.text = "+ " + player.LastPickup; pickupUntil = Time.unscaledTime + 2; }
            if (player.Deaths != seenDeaths) { seenDeaths = player.Deaths; Sound(theme?.DeathSound); }
            if (player.Reloading && !seenReload) Sound(theme?.Sound(2));
            seenReload = player.Reloading;
            confirmedHit.enabled = Time.unscaledTime < hitUntil;
            pickupReadout.enabled = Time.unscaledTime < pickupUntil;
            damageFlash.color = new Color(.5f, .01f, .01f, !local.ReduceFlashes && Time.unscaledTime < flashUntil ? .2f : 0);
            voidShade.color = new Color(0, 0, 0, Mathf.Clamp01(player.VoidProgress) * .9f);
            bool showBoard = Keyboard.current?.tabKey.isPressed == true;
            scoreboard.transform.parent.gameObject.SetActive(showBoard);
            if (showBoard)
            {
                scoreboard.text = BuildScoreboard();
            }
        }

        void Sound(AudioClip clip) { if (clip != null && confirmedAudio != null) confirmedAudio.PlayOneShot(clip, .7f); }
        Quaternion ViewRotation(VersusState player)
        {
            recoilPitch = Mathf.MoveTowards(recoilPitch, 0, 40 * Time.unscaledDeltaTime);
            deathTilt = Mathf.MoveTowards(deathTilt, player.Health <= 0 ? 1 : 0, Time.unscaledDeltaTime);
            if (local.ReduceMotion) return Quaternion.Euler(aim.y, aim.x, 0);
            float shake = Mathf.Sin(Time.unscaledTime * 53) * player.VoidProgress * 1.2f;
            float roll = Mathf.Sin(Time.unscaledTime * 39) * player.VoidProgress * 2.5f + deathTilt * 16;
            return Quaternion.Euler(aim.y - recoilPitch + deathTilt * 12 + shake, aim.x, roll);
        }
        public void PresentImpact(Vector3 point, bool damaged) { if (worldEffects != null) worldEffects.PresentImpact(point, damaged); }
        public void PresentExplosion(Vector3 point) { if (worldEffects != null) worldEffects.PresentExplosion(point); }
        public void PresentRemoteShot(Vector3 point, int slot)
        {
            var weapon = weaponDefinitions != null && slot > 0 && slot <= weaponDefinitions.Length ? weaponDefinitions[slot - 1] : null;
            if (weapon != null && weapon.ShotSound != null) AudioSource.PlayClipAtPoint(weapon.ShotSound, point, .6f);
        }
    }
}
