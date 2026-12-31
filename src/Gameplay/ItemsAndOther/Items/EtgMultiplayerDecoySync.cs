using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class DecoyEntitySyncCore
    {
        public const byte DecoyEntitySpawnTrapAction = 0xAF;
        public const byte DecoyEntityBreakTrapAction = 0xAE;

        public const int DecoyIdKindMask = 0x7F000000;
        public const int DecoyIdSequenceMask = 0x00FFFFFF;
        public const int DecoyLifecycleIdBase = 0x5E000000;
        public const int DecoyMajorIdBase = 0x5F000000;

        public const byte VariantFlagSynergyPrefab = 1;
        public const byte VariantFlagGoopSprite = 2;
        public const byte VariantFlagFreezeSprite = 4;
        public const byte VariantFlagOctopus = 8;

        private sealed class HostDecoyEntry
        {
            public int LifecycleId;
            public int MajorId;
            public int MajorInstanceId;
            public byte? RemoteFlags;
            public bool Broken;
        }

        private int nextHostSequence;
        private readonly Dictionary<int, HostDecoyEntry> hostDecoysByInstance = new Dictionary<int, HostDecoyEntry>();
        private readonly Dictionary<int, int> clientMajorInstanceByLifecycleId = new Dictionary<int, int>();
        private readonly HashSet<int> clientKnownLifecycleIds = new HashSet<int>();
        private readonly HashSet<int> clientBrokenLifecycleIds = new HashSet<int>();

        public void AllocateDecoyIds(out int lifecycleId, out int majorId)
        {
            nextHostSequence++;
            if (nextHostSequence <= 0 || nextHostSequence >= DecoyIdSequenceMask) nextHostSequence = 1;
            lifecycleId = DecoyLifecycleIdBase | nextHostSequence;
            majorId = DecoyMajorIdBase | nextHostSequence;
        }

        public static bool IsDecoyLifecycleId(int id)
        {
            return (id & DecoyIdKindMask) == DecoyLifecycleIdBase && (id & DecoyIdSequenceMask) > 0;
        }

        public static bool IsDecoyMajorId(int id)
        {
            return (id & DecoyIdKindMask) == DecoyMajorIdBase && (id & DecoyIdSequenceMask) > 0;
        }

        public static int MajorIdFromLifecycleId(int lifecycleId)
        {
            if (!IsDecoyLifecycleId(lifecycleId)) return 0;
            return DecoyMajorIdBase | (lifecycleId & DecoyIdSequenceMask);
        }

        public static int LifecycleIdFromMajorId(int majorId)
        {
            if (!IsDecoyMajorId(majorId)) return 0;
            return DecoyLifecycleIdBase | (majorId & DecoyIdSequenceMask);
        }

        public static uint PackMeta(int wirePickupId, byte variantFlags, int ownerSlot)
        {
            uint wire = (uint)(wirePickupId & 0xFFFF);
            uint variant = (uint)(variantFlags & 0xFF);
            uint slot = (uint)(ownerSlot & 0x0F);
            return wire | (variant << 16) | (slot << 24);
        }

        public static void UnpackMeta(uint packed, out int wirePickupId, out byte variantFlags, out int ownerSlot)
        {
            wirePickupId = (int)(packed & 0xFFFFu);
            variantFlags = (byte)((packed >> 16) & 0xFFu);
            ownerSlot = (int)((packed >> 24) & 0x0Fu);
        }

        public void RegisterHostDecoy(int decoyInstanceId, int majorInstanceId, int lifecycleId, int majorId, byte? remoteFlags)
        {
            if (decoyInstanceId == 0 || !IsDecoyLifecycleId(lifecycleId)) return;
            hostDecoysByInstance[decoyInstanceId] = new HostDecoyEntry
            {
                LifecycleId = lifecycleId,
                MajorId = majorId,
                MajorInstanceId = majorInstanceId,
                RemoteFlags = remoteFlags
            };
        }

        public byte? RemoteVariantFlags(int decoyInstanceId)
        {
            HostDecoyEntry entry;
            return hostDecoysByInstance.TryGetValue(decoyInstanceId, out entry) ? entry.RemoteFlags : null;
        }

        public bool TryTakeHostDecoyBreak(int decoyInstanceId, out int lifecycleId, out int majorId, out int majorInstanceId)
        {
            lifecycleId = 0;
            majorId = 0;
            majorInstanceId = 0;
            HostDecoyEntry entry;
            if (!hostDecoysByInstance.TryGetValue(decoyInstanceId, out entry) || entry == null || entry.Broken)
                return false;
            entry.Broken = true;
            lifecycleId = entry.LifecycleId;
            majorId = entry.MajorId;
            majorInstanceId = entry.MajorInstanceId;
            return true;
        }

        public bool IsHostDecoyMajorInstance(int majorInstanceId)
        {
            if (majorInstanceId == 0) return false;
            foreach (HostDecoyEntry entry in hostDecoysByInstance.Values)
                if (entry != null && entry.MajorInstanceId == majorInstanceId) return true;
            return false;
        }

        public bool TryGetHostDecoyIds(int decoyInstanceId, out int majorId, out int majorInstanceId)
        {
            majorId = 0;
            majorInstanceId = 0;
            HostDecoyEntry entry;
            if (decoyInstanceId == 0 || !hostDecoysByInstance.TryGetValue(decoyInstanceId, out entry) || entry == null)
                return false;
            majorId = entry.MajorId;
            majorInstanceId = entry.MajorInstanceId;
            return true;
        }

        public void CompleteHostDecoyBreak(int decoyInstanceId)
        {
            if (decoyInstanceId != 0) hostDecoysByInstance.Remove(decoyInstanceId);
        }

        public bool IsKnownClientMajorId(int majorId)
        {
            int lifecycleId = LifecycleIdFromMajorId(majorId);
            return lifecycleId != 0 && clientKnownLifecycleIds.Contains(lifecycleId);
        }

        public bool IsClientLifecycleBroken(int lifecycleId)
        {
            return clientBrokenLifecycleIds.Contains(lifecycleId);
        }

        public bool HasClientProxy(int lifecycleId)
        {
            return clientMajorInstanceByLifecycleId.ContainsKey(lifecycleId);
        }

        public bool TryAdmitClientSpawn(int lifecycleId)
        {
            if (!IsDecoyLifecycleId(lifecycleId)) return false;
            clientKnownLifecycleIds.Add(lifecycleId);
            if (clientBrokenLifecycleIds.Contains(lifecycleId)) return false;
            if (clientMajorInstanceByLifecycleId.ContainsKey(lifecycleId)) return false;
            return true;
        }

        public void RecordClientProxy(int lifecycleId, int majorInstanceId)
        {
            if (!IsDecoyLifecycleId(lifecycleId)) return;
            clientMajorInstanceByLifecycleId[lifecycleId] = majorInstanceId;
        }

        public bool TryTerminateClientProxy(int lifecycleId, out int majorInstanceId)
        {
            majorInstanceId = 0;
            if (!IsDecoyLifecycleId(lifecycleId)) return false;
            clientBrokenLifecycleIds.Add(lifecycleId);
            if (!clientMajorInstanceByLifecycleId.TryGetValue(lifecycleId, out majorInstanceId))
                return false;
            clientMajorInstanceByLifecycleId.Remove(lifecycleId);
            return true;
        }

        public void Clear()
        {
            nextHostSequence = 0;
            hostDecoysByInstance.Clear();
            clientMajorInstanceByLifecycleId.Clear();
            clientKnownLifecycleIds.Clear();
            clientBrokenLifecycleIds.Clear();
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private readonly DecoyEntitySyncCore decoyEntitySync = new DecoyEntitySyncCore();
        private readonly Dictionary<int, GameObject> clientDecoyProxyObjects = new Dictionary<int, GameObject>();

        private static byte ResolveLocalDecoyVariantFlags(SpawnObjectPlayerItem item, Decoy decoy, PlayerController user)
        {
            byte flags = 0;
            if (item != null && user != null && item.HasOverrideSynergyItem
                && user.HasActiveBonusSynergy(item.RequiredSynergy))
                flags |= DecoyEntitySyncCore.VariantFlagSynergyPrefab;
            if (decoy != null && user != null)
            {
                if (decoy.HasGoopSynergy && user.HasActiveBonusSynergy(decoy.GoopSynergy))
                    flags |= DecoyEntitySyncCore.VariantFlagGoopSprite;
                if (decoy.HasFreezeAttackersSynergy && user.HasActiveBonusSynergy(decoy.FreezeAttackersSynergy))
                    flags |= DecoyEntitySyncCore.VariantFlagFreezeSprite;
                if (decoy.HasDecoyOctopusSynergy
                    && user.HasActiveBonusSynergy(CustomSynergyType.DECOY_OCTOPUS))
                    flags |= DecoyEntitySyncCore.VariantFlagOctopus;
            }
            return flags;
        }

        private static GameObject ResolveDecoyPrefab(SpawnObjectPlayerItem spawnPrefab, byte variantFlags)
        {
            if (spawnPrefab == null) return null;
            if ((variantFlags & DecoyEntitySyncCore.VariantFlagSynergyPrefab) != 0
                && spawnPrefab.SynergyObjectToSpawn != null
                && spawnPrefab.SynergyObjectToSpawn.GetComponent<Decoy>() != null)
                return spawnPrefab.SynergyObjectToSpawn;
            if (spawnPrefab.objectToSpawn != null && spawnPrefab.objectToSpawn.GetComponent<Decoy>() != null)
                return spawnPrefab.objectToSpawn;
            if (spawnPrefab.SynergyObjectToSpawn != null && spawnPrefab.SynergyObjectToSpawn.GetComponent<Decoy>() != null)
                return spawnPrefab.SynergyObjectToSpawn;
            return null;
        }

        private static void ApplyDecoyVariantSprite(Decoy decoy, byte variantFlags)
        {
            if (decoy == null || decoy.sprite == null) return;
            if ((variantFlags & DecoyEntitySyncCore.VariantFlagGoopSprite) != 0
                && !string.IsNullOrEmpty(decoy.GoopSynergySprite))
                decoy.sprite.SetSprite(decoy.GoopSynergySprite);
            if ((variantFlags & DecoyEntitySyncCore.VariantFlagFreezeSprite) != 0
                && !string.IsNullOrEmpty(decoy.FreezeAttackersSprite))
                decoy.sprite.SetSprite(decoy.FreezeAttackersSprite);
        }

        private PlayerController ResolveDecoySpawningPlayer(int ownerSlot)
        {
            if (!GameManager.HasInstance || GameManager.Instance == null) return null;
            int localSlot = IsClient ? mySlot : 0;
            if (ownerSlot == localSlot) return GameManager.Instance.PrimaryPlayer;
            ShadowPeerRig rig;
            if (shadowPeers.TryGetValue(ownerSlot, out rig) && rig != null && rig.pc != null)
                return rig.pc;
            return null;
        }

        private void SetDecoySpawningPlayer(Decoy decoy, int ownerSlot)
        {
            if (decoy == null) return;
            PlayerController owner = ResolveDecoySpawningPlayer(ownerSlot);
            if (owner != null) decoy.SpawningPlayer = owner;
        }

        private void RegisterAndBroadcastHostDecoy(GameObject obj, int localItemPickupId, byte variantFlags, int ownerSlot)
        {
            if (obj == null || !sessionStarted || IsClient || !hosting) return;
            Decoy decoy = obj.GetComponent<Decoy>();
            if (decoy == null) return;
            SetDecoySpawningPlayer(decoy, ownerSlot);
            int wirePickupId = EnvironmentWirePickupId(localItemPickupId);
            if (wirePickupId <= 0) return;

            int lifecycleId, majorId;
            decoyEntitySync.AllocateDecoyIds(out lifecycleId, out majorId);
            MajorBreakable major = obj.GetComponent<MajorBreakable>();
            int majorInstanceId = 0;
            float hitPoints = 0f;
            if (major != null)
            {
                majorInstanceId = major.GetInstanceID();
                hitPoints = major.HitPoints;
                environmentState.environmentFrozenIdByInstance[majorInstanceId] = new FrozenEnvironmentId
                {
                    kind = EnvironmentMajor,
                    id = majorId
                };
                environmentState.environmentIndex[majorId] = major;
                environmentState.environmentIndexMissingUntil.Remove(majorId);
            }
            decoyEntitySync.RegisterHostDecoy(decoy.GetInstanceID(), majorInstanceId, lifecycleId, majorId,
                ownerSlot == 0 ? (byte?)null : variantFlags);

            Vector2 spawnPos = decoy.sprite != null ? decoy.sprite.WorldCenter : obj.transform.position.XY();
            if (!IsFinite(spawnPos.x) || !IsFinite(spawnPos.y)) spawnPos = Vector2.zero;
            EnvironmentState state = new EnvironmentState
            {
                id = lifecycleId,
                kind = EnvironmentTrap,
                revision = 1,
                position = spawnPos,
                hitPoints = hitPoints,
                destroyed = false,
                switchDirection = DecoyEntitySyncCore.DecoyEntitySpawnTrapAction,
                moduleShotHash = DecoyEntitySyncCore.PackMeta(wirePickupId, variantFlags, ownerSlot)
            };
            environmentState.environmentStates[lifecycleId] = state;
            PublishEnvironmentState(state, EnvironmentTriggered, DecoyEntitySyncCore.DecoyEntitySpawnTrapAction);
        }

        // Each native check reads SpawningPlayer twice (Unity truth test, then synergy call).
        // Keep the Decoy on the stack instead, including when no shadow player exists.
        private static IEnumerable<CodeInstruction> DecoySynergyTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            FieldInfo owner = AccessTools.Field(typeof(Decoy), "SpawningPlayer");
            MethodInfo query = AccessTools.Method(typeof(PlayerController), "HasActiveBonusSynergy",
                new Type[] { typeof(CustomSynergyType), typeof(bool) });
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "HasDecoySynergy");
            for (int i = 0; i + 5 < code.Count; i++)
            {
                if (!code[i].LoadsField(owner) || code[i + 2].opcode.FlowControl != FlowControl.Cond_Branch
                    || code[i + 3].opcode != OpCodes.Ldarg_0 || !code[i + 4].LoadsField(owner)) continue;
                int call = code.FindIndex(i + 5, instruction => instruction.Calls(query));
                if (call < 0) continue;
                code[call].opcode = OpCodes.Call;
                code[call].operand = replacement;
                code.RemoveRange(i, 5);
            }
            return code;
        }

        private static bool HasDecoySynergy(Decoy decoy, CustomSynergyType synergy, bool recursive)
        {
            EtgMultiplayerPlugin plugin = Instance;
            byte? flags = plugin == null ? null : plugin.decoyEntitySync.RemoteVariantFlags(decoy.GetInstanceID());
            if (!flags.HasValue)
                return decoy.SpawningPlayer != null && decoy.SpawningPlayer.HasActiveBonusSynergy(synergy, recursive);
            if (synergy == CustomSynergyType.DECOY_OCTOPUS)
                return (flags.Value & DecoyEntitySyncCore.VariantFlagOctopus) != 0;
            if (synergy == decoy.FreezeAttackersSynergy)
                return (flags.Value & DecoyEntitySyncCore.VariantFlagFreezeSprite) != 0;
            return synergy == decoy.GoopSynergy && (flags.Value & DecoyEntitySyncCore.VariantFlagGoopSprite) != 0;
        }

        private static void HostDecoyOnBreakPostfix(Decoy __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || !plugin.hosting || __instance == null)
                return;
            plugin.PublishHostDecoyBreak(__instance);
        }

        private static void HostDecoyOnDestroyPrefix(Decoy __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || !plugin.hosting || __instance == null)
                return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.IsLoadingLevel) return;
            plugin.PublishHostDecoyBreak(__instance);
            plugin.CompleteHostDecoyBreak(__instance);
        }

        private void PublishHostDecoyBreak(Decoy decoy)
        {
            if (decoy == null) return;
            int lifecycleId, majorId, majorInstanceId;
            if (!decoyEntitySync.TryTakeHostDecoyBreak(decoy.GetInstanceID(), out lifecycleId, out majorId, out majorInstanceId))
                return;
            EnvironmentState state;
            if (!environmentState.environmentStates.TryGetValue(lifecycleId, out state))
            {
                state = new EnvironmentState
                {
                    id = lifecycleId,
                    kind = EnvironmentTrap,
                    position = decoy.transform != null ? (Vector2)decoy.transform.position : Vector2.zero
                };
                environmentState.environmentStates[lifecycleId] = state;
            }
            state.kind = EnvironmentTrap;
            state.destroyed = true;
            state.switchDirection = DecoyEntitySyncCore.DecoyEntityBreakTrapAction;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            PublishEnvironmentState(state, EnvironmentTriggered, DecoyEntitySyncCore.DecoyEntityBreakTrapAction);
        }

        private void CompleteHostDecoyBreak(Decoy decoy)
        {
            if (decoy == null) return;
            int majorId, majorInstanceId;
            if (!decoyEntitySync.TryGetHostDecoyIds(decoy.GetInstanceID(), out majorId, out majorInstanceId))
                return;
            if (majorId > 0) environmentState.environmentIndex.Remove(majorId);
            if (majorInstanceId != 0) environmentState.environmentFrozenIdByInstance.Remove(majorInstanceId);
            decoyEntitySync.CompleteHostDecoyBreak(decoy.GetInstanceID());
        }

        private static bool TryReplayDecoyEntityTrapPrefix(EtgMultiplayerPlugin __instance, byte[] packet, ref bool __result)
        {
            if (__instance == null || !__instance.IsClient || !__instance.sessionStarted
                || packet == null || packet.Length < EnvironmentPacketSize)
                return true;
            return __instance.ReplayDecoyEntityPacket(packet, ref __result);
        }

        private bool ReplayDecoyEntityPacket(byte[] packet, ref bool result)
        {
            byte status = packet[24];
            byte kind = packet[25];
            int id = BitConverter.ToInt32(packet, 8);

            if (kind == EnvironmentMajor && decoyEntitySync.IsKnownClientMajorId(id))
            {
                int majorLifecycleId = DecoyEntitySyncCore.LifecycleIdFromMajorId(id);
                if (status == EnvironmentBroken)
                {
                    TerminateClientDecoyProxy(majorLifecycleId);
                    result = true;
                    return false;
                }
                if (decoyEntitySync.IsClientLifecycleBroken(majorLifecycleId))
                {
                    result = true;
                    return false;
                }
                if (!decoyEntitySync.HasClientProxy(majorLifecycleId))
                {
                    result = false;
                    return false;
                }
                return true;
            }

            if (kind != EnvironmentTrap || status != EnvironmentTriggered)
                return true;

            byte action = packet[EnvironmentFlipDirectionOffset];
            if (action != DecoyEntitySyncCore.DecoyEntitySpawnTrapAction
                && action != DecoyEntitySyncCore.DecoyEntityBreakTrapAction)
                return true;

            if (!DecoyEntitySyncCore.IsDecoyLifecycleId(id))
            {
                result = true;
                return false;
            }

            if (action == DecoyEntitySyncCore.DecoyEntityBreakTrapAction)
            {
                // The terminal trap can arrive before the spawn it supersedes.
                TerminateClientDecoyProxy(id);
                result = true;
                return false;
            }

            if (!decoyEntitySync.TryAdmitClientSpawn(id))
            {
                result = true;
                return false;
            }
            uint packedMeta = BitConverter.ToUInt32(packet, 36);
            int wirePickupId, ownerSlot;
            byte variantFlags;
            DecoyEntitySyncCore.UnpackMeta(packedMeta, out wirePickupId, out variantFlags, out ownerSlot);
            SpawnObjectPlayerItem spawnPrefab = EnvironmentPickupPrefab(wirePickupId) as SpawnObjectPlayerItem;
            GameObject decoyPrefab = ResolveDecoyPrefab(spawnPrefab, variantFlags);
            if (decoyPrefab == null)
            {
                result = false;
                return false;
            }

            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            if (!IsFinite(position.x) || !IsFinite(position.y))
            {
                result = false;
                return false;
            }

            GameObject proxy = UnityEngine.Object.Instantiate(decoyPrefab, position.ToVector3ZUp(), Quaternion.identity);
            if (proxy == null)
            {
                result = false;
                return false;
            }
            tk2dBaseSprite sprite = proxy.GetComponent<tk2dBaseSprite>();
            if (sprite != null)
            {
                sprite.PlaceAtPositionByAnchor(position.ToVector3ZUp(sprite.transform.position.z),
                    tk2dBaseSprite.Anchor.MiddleCenter);
            }
            proxy.transform.position = proxy.transform.position.Quantize(0.0625f);

            Decoy decoy = proxy.GetComponent<Decoy>();
            if (decoy != null && ownerSlot != mySlot)
                remoteOwnedDecoyInstanceIds.Add(decoy.GetInstanceID());
            SetDecoySpawningPlayer(decoy, ownerSlot);
            ApplyDecoyVariantSprite(decoy, variantFlags);

            // Prevent the local player body from colliding with the proxy while keeping
            // player projectiles able to hit its MajorBreakable and forward damage to host.
            SpeculativeRigidbody proxyBody = proxy.GetComponent<SpeculativeRigidbody>();
            if (proxyBody != null)
            {
                proxyBody.Reinitialize();
                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                if (gm != null && gm.AllPlayers != null)
                {
                    for (int i = 0; i < gm.AllPlayers.Length; i++)
                        if (gm.AllPlayers[i] != null && gm.AllPlayers[i].specRigidbody != null)
                            proxyBody.RegisterSpecificCollisionException(gm.AllPlayers[i].specRigidbody);
                }
            }

            int majorId = DecoyEntitySyncCore.MajorIdFromLifecycleId(id);
            MajorBreakable major = proxy.GetComponent<MajorBreakable>();
            int majorInstanceId = 0;
            if (major != null)
            {
                float hitPoints = BitConverter.ToSingle(packet, 28);
                if (IsFinite(hitPoints) && hitPoints > 0f) major.HitPoints = hitPoints;
                majorInstanceId = major.GetInstanceID();
                environmentState.environmentFrozenIdByInstance[majorInstanceId] = new FrozenEnvironmentId
                {
                    kind = EnvironmentMajor,
                    id = majorId
                };
                environmentState.environmentIndex[majorId] = major;
                environmentState.environmentIndexMissingUntil.Remove(majorId);
            }

            decoyEntitySync.RecordClientProxy(id, majorInstanceId);
            clientDecoyProxyObjects[id] = proxy;
            result = true;
            return false;
        }

        private void TerminateClientDecoyProxy(int lifecycleId)
        {
            int majorInstanceId;
            bool hadProxy = decoyEntitySync.TryTerminateClientProxy(lifecycleId, out majorInstanceId);
            int majorId = DecoyEntitySyncCore.MajorIdFromLifecycleId(lifecycleId);
            if (hadProxy && majorId > 0)
            {
                environmentState.environmentIndex.Remove(majorId);
                ClearPendingEnvironmentReplay(majorId);
                ClearPendingEnvironmentRequestsForObject(majorId);
            }
            if (majorInstanceId != 0)
                environmentState.environmentFrozenIdByInstance.Remove(majorInstanceId);

            GameObject proxy;
            if (!clientDecoyProxyObjects.TryGetValue(lifecycleId, out proxy))
                return;
            clientDecoyProxyObjects.Remove(lifecycleId);
            if (!hadProxy || proxy == null) return;

            Decoy decoy = proxy.GetComponent<Decoy>();
            // Never invoke native Decoy.OnBreak or Exploder.Explode on client: the host
            // executes explosion damage, enemy attraction clearing, and shop steal removal once.
            if (decoy != null && !decoy.ExplodesOnDeath)
            {
                if (decoy.revealVFX != null) decoy.revealVFX.SetActive(true);
                SpeculativeRigidbody body = proxy.GetComponent<SpeculativeRigidbody>();
                if (body != null) body.enabled = false;
                if (decoy.spriteAnimator != null && !string.IsNullOrEmpty(decoy.revealAnimationName))
                {
                    decoy.spriteAnimator.PlayAndDestroyObject(decoy.revealAnimationName);
                    return;
                }
            }
            UnityEngine.Object.Destroy(proxy);
        }

        private static void HostDecoyAttractEnemiesPostfix(Decoy __instance, RoomHandler __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted) return;
            if (__instance == null || __instance.specRigidbody == null || __0 == null) return;
            List<AIActor> activeEnemies = __0.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (activeEnemies == null) return;
            for (int i = 0; i < activeEnemies.Count; i++)
            {
                AIActor enemy = activeEnemies[i];
                if (enemy != null && enemy.OverrideTarget != null && plugin.IsRemoteTargetBody(enemy.OverrideTarget))
                {
                    enemy.OverrideTarget = __instance.specRigidbody;
                }
            }
        }

        private readonly HashSet<int> remoteOwnedDecoyInstanceIds = new HashSet<int>();

        private void ClearDecoyEntities()
        {
            foreach (KeyValuePair<int, GameObject> pair in clientDecoyProxyObjects)
                if (pair.Value != null) UnityEngine.Object.Destroy(pair.Value);
            clientDecoyProxyObjects.Clear();
            remoteOwnedDecoyInstanceIds.Clear();
            decoyEntitySync.Clear();
        }
    }
}
