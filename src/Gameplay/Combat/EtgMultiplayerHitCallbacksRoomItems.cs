using System;
using System.Reflection;
using OpCodes = Mono.Cecil.Cil.OpCodes;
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
        private readonly EnemyDamageEvents clientEnemyDamageEvents = new EnemyDamageEvents();

        private sealed class EnemyDamageEvents
        {
            private readonly uint[] seen = new uint[2048];
            private uint epoch, highest;
            private Action<float, bool, HealthHaver> subscribed, localEffects;

            internal bool SeenOrRecord(uint currentEpoch, uint sequence)
            {
                if (epoch != currentEpoch)
                {
                    Array.Clear(seen, 0, seen.Length);
                    epoch = currentEpoch;
                    highest = 0;
                }
                if (highest == 0 || unchecked((int)(sequence - highest)) > 0) highest = sequence;
                else if (unchecked(highest - sequence) >= seen.Length) return true;
                int index = (int)(sequence % seen.Length);
                if (seen[index] == sequence) return true;
                seen[index] = sequence;
                return false;
            }

            internal void Notify(PlayerController player, HealthHaver target, float damage, bool fatal)
            {
                if (player == null || player.IsGhost || target == null) return;
                Action<float, bool, HealthHaver> current = player.OnAnyEnemyReceivedDamage;
                if (!ReferenceEquals(current, subscribed))
                {
                    subscribed = current;
                    localEffects = current;
                    if (current != null)
                        foreach (Action<float, bool, HealthHaver> listener in current.GetInvocationList())
                            if (listener.Target is ChallengeModifier) localEffects -= listener;
                }
                if (localEffects == null) return;
                try { localEffects(damage, fatal, target); }
                catch (Exception) { }
            }
        }

        private readonly MagazineRackReplayFloorCore magazineRackReplay = new MagazineRackReplayFloorCore();

        private static void ClientConfirmedHitCallbacksPrefix(EtgMultiplayerPlugin __instance, byte[] data)
        {
            if (__instance == null || !__instance.IsClient || !__instance.sessionStarted || data == null) return;
            if (data.Length == EnemyHitBatchAckWire.ObserverSize)
            {
                if (BitConverter.ToInt32(data, 26) != __instance.myFloor
                    || __instance.clientEnemyDamageEvents.SeenOrRecord(__instance.sessionEpoch, BitConverter.ToUInt32(data, 16))) return;
                EnemyState observed;
                if (!__instance.enemyStates.TryGetValue(BitConverter.ToUInt16(data, 20), out observed) || observed.actor == null) return;
                uint origin = BitConverter.ToUInt32(data, 22);
                if (origin != 0 && origin == __instance.LocalOriginBinding())
                {
                    PendingEnemyHit own;
                    if (!__instance.pendingEnemyHits.TryGetValue(BitConverter.ToUInt32(data, 30), out own)
                        || own.anyDamageObserved || !__instance.HitSessionMatches(own)) return;
                    own.anyDamageObserved = true;
                }
                __instance.clientEnemyDamageEvents.Notify(GameManager.Instance.PrimaryPlayer, observed.actor.healthHaver,
                    BitConverter.ToSingle(data, 12), data[6] != 0);
                return;
            }
            if (data.Length != EnemyHitBatchAckWire.SingleSize) return;
            uint sequence = BitConverter.ToUInt32(data, 8);
            float applied = BitConverter.ToSingle(data, 12);
            float remaining = BitConverter.ToSingle(data, 16);
            int id = BitConverter.ToUInt16(data, 20);
            float personal = BitConverter.ToSingle(data, 22);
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
            HitTicket sourceHit = new HitTicket(pending);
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
            if (!pending.anyDamageObserved)
            {
                pending.anyDamageObserved = true;
                __instance.clientEnemyDamageEvents.Notify(local, target, applied, fatal);
            }

            try
            {
                Action<PlayerController, float> onDealt = PlayerOnDealtDamageField != null
                    ? PlayerOnDealtDamageField.GetValue(local) as Action<PlayerController, float> : null;
                if (onDealt != null) onDealt(local, personal);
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
                    onDealtCtx(local, personal, fatal, target);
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
                    true, fatal, kills, thresholdBefore, personal, out thresholdAfter);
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
                __instance.TryTriggerClientOnKilledSynergy(local, target, id, sourceHit);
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

        // The native methods all use one override literal. Keep their radius,
        // ammo snapshots and restoration logic, but give each online rack its own key.
        private static readonly System.Collections.Generic.Dictionary<int, string> rackOverrideKeys =
            new System.Collections.Generic.Dictionary<int, string>();

        private static string MagazineRackOverrideKey(MagazineRack rack)
        {
            int id = rack.GetInstanceID();
            string key;
            if (!rackOverrideKeys.TryGetValue(id, out key))
            {
                key = Instance != null && Instance.sessionStarted
                    ? "MagazineRack:" + id.ToString(System.Globalization.CultureInfo.InvariantCulture) : "MagazineRack";
                rackOverrideKeys.Add(id, key);
            }
            return key;
        }

        private static void MagazineRackDestroyedPostfix(MagazineRack __instance)
        {
            rackOverrideKeys.Remove(__instance.GetInstanceID());
        }

        private static void MagazineRackKeyILManipulator(MonoMod.Cil.ILContext il, MethodBase original)
        {
            string name = original.Name;
            int expected = name == "Update" ? 4 : name == "LateUpdate" ? 1 : name == "OnDestroy" ? 2 : 0;
            if (original.DeclaringType != typeof(MagazineRack) || expected == 0)
                throw new InvalidOperationException("Unexpected MagazineRack target: " + original);

            var sites = new System.Collections.Generic.List<Mono.Cecil.Cil.Instruction>(expected);
            foreach (var ins in il.Instrs)
                if (ins.OpCode == OpCodes.Ldstr && Equals(ins.Operand, "MagazineRack"))
                    sites.Add(ins);
            if (sites.Count != expected)
                throw new InvalidOperationException("MagazineRack." + name + " override sites: expected "
                    + expected + ", found " + sites.Count);

            var key = il.Import(AccessTools.Method(typeof(EtgMultiplayerPlugin), "MagazineRackOverrideKey"));
            var processor = il.Body.GetILProcessor();
            foreach (var site in sites)
            {
                // Keep the original instruction object for incoming labels and EH boundaries.
                site.OpCode = OpCodes.Ldarg_0;
                site.Operand = null;
                processor.InsertAfter(site, processor.Create(OpCodes.Call, key));
            }
        }

        private static void InstallMagazineRackOverrideHooks(Harmony harmony)
        {
            var key = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MagazineRackKeyILManipulator");
            foreach (string name in new[] { "Update", "LateUpdate", "OnDestroy" })
                harmony.Patch(AccessTools.Method(typeof(MagazineRack), name, Type.EmptyTypes), ilmanipulator: key,
                    postfix: name == "OnDestroy"
                        ? new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MagazineRackDestroyedPostfix") : null);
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
                plugin.magazineRackReplay.RecordLocalUse(id, now);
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
            if (!MatchesHostTrapAction(__instance, direction, MagazineRackSpawnTrapAction)) return true;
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
            __instance.magazineRackReplay.EnterReplayFloor(__instance.myFloor);
            float now = Time.unscaledTime;
            bool isLocalEcho = __instance.magazineRackReplay.IsLocalEcho(id, now);
            bool alreadyReplayed = __instance.magazineRackReplay.HasReplayed(id);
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
            __instance.magazineRackReplay.MarkReplayed(id);
            UnityEngine.Object.Instantiate(prefab, position.ToVector3ZisY(), Quaternion.identity, null);
            __result = true;
            return false;
        }
    }
}
