using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo PlayerOnDealtDamageField =
            AccessTools.Field(typeof(PlayerController), "OnDealtDamage");

        private static readonly FieldInfo PlayerOnDealtDamageContextField =
            AccessTools.Field(typeof(PlayerController), "OnDealtDamageContext");

        private static readonly FieldInfo PlayerOnKilledEnemyField =
            AccessTools.Field(typeof(PlayerController), "OnKilledEnemy");

        private static readonly FieldInfo PlayerOnKilledEnemyContextField =
            AccessTools.Field(typeof(PlayerController), "OnKilledEnemyContext");

        private static readonly FieldInfo PlayerEnemiesKilledField =
            AccessTools.Field(typeof(PlayerController), "m_enemiesKilled");

        private static readonly FieldInfo PlayerGunGameThresholdField =
            AccessTools.Field(typeof(PlayerController), "m_gunGameDamageThreshold");

        private static readonly FieldInfo MagazineRackInstanceField =
            AccessTools.Field(typeof(MagazineRackItem), "m_instanceRack");

        private static GameObject cachedMagazineRackPrefab;

        private const byte MagazineRackSpawnTrapAction = 0xF7;

        private readonly ClientHitCallbackAckHistory clientHitCallbackAckHistory = new ClientHitCallbackAckHistory();

        private readonly Dictionary<int, float> localMagazineRackIds = new Dictionary<int, float>();

        private int replayedMagazineRackFloor = int.MinValue;

        private readonly HashSet<int> replayedMagazineRackIds = new HashSet<int>();

        private static void ClientConfirmedHitCallbacksPrefix(EtgMultiplayerPlugin __instance, byte[] data)
        {
            if (__instance == null || !__instance.IsClient || !__instance.sessionStarted || data == null || data.Length < 22)
                return;
            uint sequence = BitConverter.ToUInt32(data, 8);
            float applied = BitConverter.ToSingle(data, 12);
            float remaining = BitConverter.ToSingle(data, 16);
            int id = BitConverter.ToUInt16(data, 20);
            PendingEnemyHit pending;
            bool hasPending = __instance.TryGetAckHit(sequence, out pending);
            if (hasPending && pending.confirmedCallbacksObserved) return;
            if (!MasteryHiddenFloorRules.ShouldDispatchClientConfirmedHitCallbacks(
                __instance.IsClient, __instance.sessionStarted, hasPending,
                applied, IsFinite(applied), IsFinite(remaining),
                hasPending && applied > 0f && __instance.clientHitCallbackAckHistory.SeenOrRecord(__instance.sessionEpoch, sequence)))
            {
                return;
            }
            pending.confirmedCallbacksObserved = true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController local = gm != null ? gm.PrimaryPlayer : null;
            if (local == null || local.IsGhost) return;

            HealthHaver target = null;
            EnemyState enemy;
            if (__instance.enemyStates.TryGetValue(id, out enemy) && enemy != null && enemy.actor != null)
            {
                target = enemy.actor.healthHaver;
            }
            bool fatal = remaining <= 0f;

            try
            {
                Action<PlayerController, float> onDealt = PlayerOnDealtDamageField != null
                    ? PlayerOnDealtDamageField.GetValue(local) as Action<PlayerController, float> : null;
                if (onDealt != null) onDealt(local, applied);
            }
            catch (Exception) { }

            try
            {
                Action<PlayerController, float, bool, HealthHaver> onDealtCtx = PlayerOnDealtDamageContextField != null
                    ? PlayerOnDealtDamageContextField.GetValue(local)
                        as Action<PlayerController, float, bool, HealthHaver> : null;
                if (MasteryHiddenFloorRules.ShouldInvokeClientDealtDamageContextCallback(
                    target != null, onDealtCtx != null))
                {
                    onDealtCtx(local, applied, fatal, target);
                }
            }
            catch (Exception) { }

            try
            {
                if (MasteryHiddenFloorRules.ShouldInvokeClientAnyEnemyDamagedCallback(
                    target != null, local.OnAnyEnemyReceivedDamage != null))
                {
                    local.OnAnyEnemyReceivedDamage(applied, fatal, target);
                }
            }
            catch (Exception) { }

            int kills = local.KillsThisRun;
            if (fatal)
            {
                kills++;
                if (PlayerEnemiesKilledField != null) PlayerEnemiesKilledField.SetValue(local, kills);
            }
            if (local.CharacterUsesRandomGuns)
            {
                float thresholdBefore = PlayerGunGameThresholdField != null
                    ? (float)PlayerGunGameThresholdField.GetValue(local) : 200f;
                float thresholdAfter;
                int swaps = MasteryHiddenFloorRules.CountClientBlessedRunGunSwaps(
                    true, fatal, kills, thresholdBefore, applied, out thresholdAfter);
                for (int i = 0; i < swaps; i++)
                {
                    try { local.ChangeToRandomGun(); }
                    catch (Exception) { }
                }
                if (PlayerGunGameThresholdField != null)
                {
                    PlayerGunGameThresholdField.SetValue(local, thresholdAfter);
                }
            }

            if (fatal)
            {
                __instance.TryCreditClientBloodthirstKill(local, id);
                __instance.TryTriggerClientKatanaChainExplosion(local, target);
                __instance.TryTriggerClientOnKilledSynergy(local, target, id);
                try
                {
                    Action<PlayerController> onKilled = PlayerOnKilledEnemyField != null
                        ? PlayerOnKilledEnemyField.GetValue(local) as Action<PlayerController> : null;
                    if (onKilled != null) onKilled(local);
                }
                catch (Exception) { }
                try
                {
                    Action<PlayerController, HealthHaver> onKilledCtx = PlayerOnKilledEnemyContextField != null
                        ? PlayerOnKilledEnemyContextField.GetValue(local) as Action<PlayerController, HealthHaver> : null;
                    if (onKilledCtx != null) onKilledCtx(local, target);
                }
                catch (Exception) { }
            }
        }

        private static GameObject ResolveMagazineRackPrefab()
        {
            if (cachedMagazineRackPrefab != null) return cachedMagazineRackPrefab;
            PickupObjectDatabase db = PickupObjectDatabase.Instance;
            if (db != null && db.Objects != null)
            {
                for (int i = 0; i < db.Objects.Count; i++)
                {
                    MagazineRackItem item = db.Objects[i] as MagazineRackItem;
                    if (item != null && item.MagazineRackPrefab != null)
                    {
                        cachedMagazineRackPrefab = item.MagazineRackPrefab;
                        return cachedMagazineRackPrefab;
                    }
                }
            }
            MagazineRackItem[] loaded = Resources.FindObjectsOfTypeAll<MagazineRackItem>();
            for (int i = 0; i < loaded.Length; i++)
            {
                if (loaded[i] != null && loaded[i].MagazineRackPrefab != null)
                {
                    cachedMagazineRackPrefab = loaded[i].MagazineRackPrefab;
                    return cachedMagazineRackPrefab;
                }
            }
            return null;
        }

        private void PruneLocalMagazineRackIds(float now)
        {
            if (localMagazineRackIds.Count == 0) return;
            List<int> expired = null;
            foreach (KeyValuePair<int, float> kv in localMagazineRackIds)
            {
                if (now - kv.Value > 15f)
                {
                    if (expired == null) expired = new List<int>();
                    expired.Add(kv.Key);
                }
            }
            if (expired != null)
            {
                for (int i = 0; i < expired.Count; i++) localMagazineRackIds.Remove(expired[i]);
            }
        }

        private void PublishTransientMagazineRack(Vector2 position, int id)
        {
            if (id <= 0 || !sessionStarted || IsClient) return;
            EnvironmentState transient = new EnvironmentState
            {
                id = id,
                kind = EnvironmentTrap,
                revision = 1,
                position = position,
                switchDirection = MagazineRackSpawnTrapAction
            };
            PublishEnvironmentState(transient, EnvironmentTriggered, MagazineRackSpawnTrapAction);
        }

        private static void MagazineRackDoEffectPostfix(MagazineRackItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null) return;
            GameObject rack = MagazineRackInstanceField != null
                ? MagazineRackInstanceField.GetValue(__instance) as GameObject : null;
            if (!MasteryHiddenFloorRules.ShouldSyncMagazineRackUse(
                plugin.sessionStarted, plugin.environmentState.replayingTrap, rack != null))
            {
                return;
            }
            int id = EnvironmentId(EnvironmentTrap, rack.transform);
            if (id <= 0) return;
            if (plugin.IsClient)
            {
                float now = Time.unscaledTime;
                plugin.PruneLocalMagazineRackIds(now);
                plugin.localMagazineRackIds[id] = now;
                plugin.SendEnvironmentTrapRequest(rack.transform, MagazineRackSpawnTrapAction);
            }
            else if (plugin.hosting)
            {
                plugin.PublishTransientMagazineRack(rack.transform.position, id);
            }
        }

        private static bool ApplyMagazineRackTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsMagazineRackTrapAction(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, MagazineRackSpawnTrapAction))
            {
                return true;
            }
            Peer remote;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            GameObject prefab = ResolveMagazineRackPrefab();
            if (prefab != null)
            {
                GameObject spawned = UnityEngine.Object.Instantiate(prefab, position.ToVector3ZisY(), Quaternion.identity, null);
                int spawnedId = spawned != null ? EnvironmentId(EnvironmentTrap, spawned.transform) : id;
                __instance.PublishTransientMagazineRack(position, spawnedId > 0 ? spawnedId : id);
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool TryReplayMagazineRackTrapPrefix(EtgMultiplayerPlugin __instance, byte[] packet, ref bool __result)
        {
            if (__instance == null || packet == null || packet.Length < EnvironmentPacketSize
                || packet[25] != EnvironmentTrap || packet[EnvironmentFlipDirectionOffset] != MagazineRackSpawnTrapAction)
            {
                return true;
            }
            int id = BitConverter.ToInt32(packet, 8);
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            if (__instance.replayedMagazineRackFloor != __instance.myFloor)
            {
                __instance.replayedMagazineRackFloor = __instance.myFloor;
                __instance.replayedMagazineRackIds.Clear();
            }
            float now = Time.unscaledTime;
            __instance.PruneLocalMagazineRackIds(now);
            float localAt;
            bool isLocalEcho = __instance.localMagazineRackIds.TryGetValue(id, out localAt) && (now - localAt) <= 15f;
            bool alreadyReplayed = __instance.replayedMagazineRackIds.Contains(id);
            if (!MasteryHiddenFloorRules.ShouldReplayMagazineRackTrap(
                __instance.IsClient, __instance.sessionStarted,
                packet[EnvironmentFlipDirectionOffset], MagazineRackSpawnTrapAction,
                isLocalEcho, alreadyReplayed))
            {
                __result = true;
                return false;
            }
            GameObject prefab = ResolveMagazineRackPrefab();
            if (prefab == null)
            {
                __result = false;
                return false;
            }
            __instance.replayedMagazineRackIds.Add(id);
            UnityEngine.Object.Instantiate(prefab, position.ToVector3ZisY(), Quaternion.identity, null);
            __result = true;
            return false;
        }
    }
}
