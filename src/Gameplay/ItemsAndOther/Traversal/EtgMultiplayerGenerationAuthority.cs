using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // Layout authority is the builder's output (EtgMultiplayerDungeonLayout).
    // The existing save-read table is retained for native scene assembly only.
    // Freeze it before FloorReached updates run statistics: publishing the later
    // diagnostic values changes earlier chest predicates (attempts 10 -> 11).
    public partial class EtgMultiplayerPlugin
    {
        // ---- 客户端：当前层应套用的主机权威生成输入快照 ----
        private readonly Dictionary<string, string> clientGenAuthority = new Dictionary<string, string>();
        private int clientGenAuthorityFloor = -1;
        private uint clientGenAuthorityEpoch;
        private long genAuthorityOverrides;
        private sealed class GenerationAuthorityTailState
        {
            internal long genAuthorityMisses;
            internal string hostGenAuthorityEncoded;
            internal int hostGenAuthorityKeys;
            internal int hostGenAuthorityCursor;
            internal float hostGenAuthorityNextSend;
        }
        private readonly GenerationAuthorityTailState generationAuthorityTailState = new GenerationAuthorityTailState();
        private const int GenAuthorityMissLogCap = 32;
        private int genAuthorityMissLogged;
        private readonly GenerationAssemblyWindowCore generationAssemblyWindow = new GenerationAssemblyWindowCore();
        private bool generationAssemblyOpen { get { return generationAssemblyWindow.IsOpen; } }
        private Dungeonator.Dungeon generationAssemblyDungeon { get { return generationAssemblyWindow.Dungeon; } }

        private sealed class GenerationAssemblyWindowCore
        {
            private bool generationAssemblyOpen;
            private Dungeonator.Dungeon generationAssemblyDungeon;
            private Dictionary<string, string> hostAssemblyReads;
            private int hostAssemblyReadsFloor = -1;

            internal bool IsOpen { get { return generationAssemblyOpen; } }
            internal Dungeonator.Dungeon Dungeon { get { return generationAssemblyDungeon; } }
            internal int HostReadCount { get { return hostAssemblyReads.Count; } }

            internal void Open()
            {
                generationAssemblyOpen = true;
                generationAssemblyDungeon = null;
                ClearHostReads();
            }

            internal void ObserveDungeon(Dungeonator.Dungeon dungeon)
            {
                if (generationAssemblyOpen) generationAssemblyDungeon = dungeon;
            }

            internal void Close()
            {
                generationAssemblyOpen = false;
                generationAssemblyDungeon = null;
            }

            internal void FreezeHostReads(Dictionary<string, string> seen, int floor)
            {
                hostAssemblyReads = new Dictionary<string, string>(seen);
                hostAssemblyReadsFloor = floor;
            }

            internal bool HasHostReadsFor(int floor)
            {
                return hostAssemblyReads != null && hostAssemblyReadsFloor == floor;
            }

            internal void CopyHostReadsTo(Dictionary<string, string> snapshot)
            {
                foreach (KeyValuePair<string, string> pair in hostAssemblyReads)
                    snapshot.Add(pair.Key, pair.Value);
            }

            internal void Reset()
            {
                Close();
                ClearHostReads();
            }

            private void ClearHostReads()
            {
                hostAssemblyReads = null;
                hostAssemblyReadsFloor = -1;
            }
        }

        public static void FreezeGenerationAssemblyReads()
        {
            EtgMultiplayerPlugin p = Instance;
            if (p == null || !genDiagOpen || !p.generationAssemblyOpen) return;
            p.FreezeGeneratedEnvironmentIdentities();
            p.generationAssemblyWindow.Close();
            if (p.IsClient) return;
            p.generationAssemblyWindow.FreezeHostReads(genDiagSeen, genDiagFloor);
            p.LogBoth("GENAUTH-ASSEMBLY frozen floor=" + genDiagFloor + " keys=" + p.generationAssemblyWindow.HostReadCount);
        }

        private bool ClientHasGenAuthorityForCurrentFloor()
        {
            return IsClient && currentFloorDescriptor != null
                && clientGenAuthorityFloor == currentFloorDescriptor.generation
                && clientGenAuthorityEpoch == sessionEpoch
                && clientGenAuthority.Count > 0;
        }

        private static bool GenAuthorityCanOverrideNow(out EtgMultiplayerPlugin plugin)
        {
            plugin = Instance;
            return genDiagOpen && unlockCheckReadDepth == 0 && plugin != null
                && plugin.generationAssemblyOpen && plugin.ClientHasGenAuthorityForCurrentFloor();
        }

        // 有主机快照就用快照值；没有快照或快照缺这个键就回退本机值（缺键记一次 GENAUTH-MISS）。
        private bool GenAuthorityTryOverride(string key, out string value)
        {
            value = null;
            if (unlockCheckReadDepth > 0 || !genDiagOpen || !generationAssemblyOpen || !ClientHasGenAuthorityForCurrentFloor()) return false;
            string found;
            if (clientGenAuthority.TryGetValue(key, out found))
            {
                genAuthorityOverrides++;
                value = found;
                return true;
            }
            generationAuthorityTailState.genAuthorityMisses++;
            if (genAuthorityMissLogged < GenAuthorityMissLogCap)
            {
                genAuthorityMissLogged++;
                LogBoth("GENAUTH-MISS floor=" + clientGenAuthorityFloor + " key=" + key
                    + " (host snapshot has no value; using local)");
            }
            return false;
        }

        private void ClearGenAuthority()
        {
            generationAssemblyWindow.Reset();
            hostLayoutSnapshot.Clear();
            hostLayoutStamp.Reset();
            teamMasteryThisRun = generationMastery = false;
            clientGenAuthority.Clear();
            clientGenAuthorityFloor = -1;
            clientGenAuthorityEpoch = 0u;
            genAuthorityMissLogged = 0;
            clientGenAuthBytes = clientGenAuthDigest = null;
            clientGenAuthChunks = null;
            clientGenAuthReceived = 0;
            clientGenAuthFloor = -1;
            clientGenAuthEpoch = 0u;
            clientGenAuthComplete = false;
            clientGenAuthFirstChunkAt = -1f;
            generationWait.Reset();
            generationAuthorityTailState.hostGenAuthorityEncoded = null;
            hostGenAuthorityBytes = hostGenAuthorityDigest = null;
            hostGenAuthorityFloor = -1;
            hostGenAuthorityEpoch = 0u;
        }

        // ---- 主机侧：本层生成输入快照的捕获与待下发缓存 ----
        private int hostGenAuthorityFloor = -1;

        // ================= 快照分片下发（MsgGenAuthority 0xAE，host→all，floor scope） =================
        // floor scope 由 `WireProtocol.ScopeOf` 对未列出类型的默认分支给出，**无需改协议表**。
        // 分片/重组与 MsgCheckpoint 同款（digest 全量校验 + 位图去重 + 循环重发应对丢包）。
        // 固定分片头和线长由 GenerationAuthorityWire 定义。

        // 主机：本层快照的轮发状态。
        private byte[] hostGenAuthorityBytes;
        private byte[] hostGenAuthorityDigest;
        private uint hostGenAuthorityEpoch;
        private BepInEx.Configuration.ConfigEntry<bool> cfgBoundedGenAuthority;

        internal sealed class GenAuthoritySendState
        {
            public byte[] snapshot;
            public Guid incarnation;
            public int cursor;
            public float retryAt;
        }

        // 客户端：本层快照的重组状态。
        private byte[] clientGenAuthBytes;
        private byte[] clientGenAuthDigest;
        private bool[] clientGenAuthChunks;
        private int clientGenAuthReceived;
        private int clientGenAuthFloor = -1;
        private uint clientGenAuthEpoch;
        private bool clientGenAuthComplete;
        private float clientGenAuthFirstChunkAt = -1f;
        // 客户端"等快照再生成"的等待起点（按层记，跨层重置）。
        private readonly EtgMultiplayerGenerationWaitCore generationWait = new EtgMultiplayerGenerationWaitCore();
        // The descriptor is the pending signal; expiry must never authorize local generation.
        private const float GenAuthorityWaitSeconds = 90f;

        // 主机在本层诊断关窗（ready）时调用：把 genDiagSeen 编码存为待下发快照，并启动对该层的轮发。
        private void CaptureHostGenAuthoritySnapshot(int floor, Dictionary<string, string> seen, string inputs)
        {
            if (!hostLayoutSnapshot.HasSnapshot || hostLayoutStamp.Floor != floor
                || hostLayoutStamp.Epoch != sessionEpoch || currentFloorDescriptor == null
                || hostLayoutStamp.Seed != currentFloorDescriptor.seed)
            {
                LogBoth("DUNGEON-LAYOUT missing authority output; snapshot publication refused.");
                return;
            }
            if (!generationAssemblyWindow.HasHostReadsFor(floor))
            {
                LogBoth("GENAUTH missing completed scene assembly; snapshot publication refused.");
                return;
            }
            Dictionary<string, string> snapshot = new Dictionary<string, string>(generationAssemblyWindow.HostReadCount);
            generationAssemblyWindow.CopyHostReadsTo(snapshot);
            snapshot[DungeonLayoutKey] = hostLayoutSnapshot.EncodeForPublication();
            snapshot[GenerationSpiceKey] = generationSpice.Stage.ToString(CultureInfo.InvariantCulture);
            generationAuthorityTailState.hostGenAuthorityEncoded = EncodeGenAuthoritySnapshot(snapshot);
            hostGenAuthorityFloor = floor;
            generationAuthorityTailState.hostGenAuthorityKeys = generationAssemblyWindow.HostReadCount;
            hostGenAuthorityBytes = Encoding.UTF8.GetBytes(generationAuthorityTailState.hostGenAuthorityEncoded ?? "");
            hostGenAuthorityDigest = ComputeGenAuthSha256(hostGenAuthorityBytes);
            hostGenAuthorityEpoch = sessionEpoch;
            generationAuthorityTailState.hostGenAuthorityCursor = 0;
            generationAuthorityTailState.hostGenAuthorityNextSend = 0f;
            LogBoth("GENAUTH-CAPTURE floor=" + floor + " keys=" + generationAuthorityTailState.hostGenAuthorityKeys
                + " bytes=" + hostGenAuthorityBytes.Length + " inputs=[" + (inputs ?? "?") + "]");
        }

        // 主机每拍：对本层快照做循环轮发（丢包靠下一圈补；客户端按 offset+位图去重）。
        private void TickGenAuthorityBroadcast()
        {
            if (cfgBoundedGenAuthority != null && !cfgBoundedGenAuthority.Value)
            {
                TickGenAuthorityLegacyBroadcast();
                return;
            }
            if (IsClient || !hosting || !sessionStarted || hostGenAuthorityBytes == null
                || hostGenAuthorityBytes.Length == 0 || hostGenAuthorityFloor != hostFloorCounter
                || hostGenAuthorityEpoch != sessionEpoch) return;
            float now = Time.unscaledTime;
            if (now < generationAuthorityTailState.hostGenAuthorityNextSend) return;
            generationAuthorityTailState.hostGenAuthorityNextSend = now + 0.1f;
            int waiting = 0;
            foreach (Peer peer in peers.Values)
                if (GenAuthorityPeerWaiting(peer)) waiting++;
            if (waiting == 0) return;
            int budget = Math.Max(1, 24 / waiting);
            IPeerCongestionProbe congestion = activeTransport as IPeerCongestionProbe;
            foreach (KeyValuePair<PeerHandle, Peer> entry in peers)
            {
                Peer peer = entry.Value;
                if (!GenAuthorityPeerWaiting(peer)) continue;
                GenAuthoritySendState state = peer.genAuthoritySend;
                // Snapshot identity changes on capture, including same-floor restarts.
                // Incarnation also covers a reconnect that reuses the Peer object.
                if (state == null || state.snapshot != hostGenAuthorityBytes
                    || state.incarnation != peer.incarnationId)
                {
                    state = new GenAuthoritySendState();
                    state.snapshot = hostGenAuthorityBytes;
                    state.incarnation = peer.incarnationId;
                    peer.genAuthoritySend = state;
                }
                if (now < state.retryAt || (congestion != null && congestion.IsPeerCongested(entry.Key)))
                    continue;
                for (int i = 0; i < budget; i++)
                {
                    SendResult result = TrySendWorldPacketToPeer(BuildGenAuthorityPacket(state.cursor), entry.Key);
                    if (result != SendResult.Sent && result != SendResult.BufferConsumed) break;
                    state.cursor += GenerationAuthorityWire.ChunkBytes;
                    if (state.cursor >= hostGenAuthorityBytes.Length)
                    {
                        state.cursor = 0;
                        // Transport acceptance is not layout readiness. Keep bounded
                        // full-cycle repair for UDP loss and delayed application.
                        state.retryAt = now + 1f;
                        break;
                    }
                }
            }
        }

        private bool GenAuthorityPeerWaiting(Peer peer)
        {
            return peer.assignedSlot > 0 && peer.assignedSlot <= MaxPeers && peer.lastRx < PeerTimeout
                && (peer.layoutFloor != hostFloorCounter || peer.layoutHash == 0u);
        }

        private void TickGenAuthorityLegacyBroadcast()
        {
            if (IsClient || !hosting || !sessionStarted || hostGenAuthorityBytes == null
                || hostGenAuthorityBytes.Length == 0 || hostGenAuthorityFloor != hostFloorCounter) return;
            bool waiting = false;
            foreach (Peer peer in peers.Values)
                if (peer.assignedSlot > 0 && (peer.layoutFloor != hostFloorCounter || peer.layoutHash == 0u))
                { waiting = true; break; }
            if (!waiting) return;
            if (Time.unscaledTime < generationAuthorityTailState.hostGenAuthorityNextSend) return;
            generationAuthorityTailState.hostGenAuthorityNextSend = Time.unscaledTime + 0.1f;
            int chunks = (hostGenAuthorityBytes.Length + GenerationAuthorityWire.ChunkBytes - 1) / GenerationAuthorityWire.ChunkBytes;
            int budget = Math.Min(24, chunks);
            for (int i = 0; i < budget; i++)
            {
                BroadcastWorldPacket(BuildGenAuthorityPacket(generationAuthorityTailState.hostGenAuthorityCursor));
                generationAuthorityTailState.hostGenAuthorityCursor += GenerationAuthorityWire.ChunkBytes;
                if (generationAuthorityTailState.hostGenAuthorityCursor >= hostGenAuthorityBytes.Length) generationAuthorityTailState.hostGenAuthorityCursor = 0;
            }
        }

        private byte[] BuildGenAuthorityPacket(int offset)
        {
            int count = Math.Min(GenerationAuthorityWire.ChunkBytes, hostGenAuthorityBytes.Length - offset);
            byte[] packet = new byte[GenerationAuthorityWire.HeaderSize + count];
            GenerationAuthorityWire.WriteHeader(packet, hostGenAuthorityFloor, hostGenAuthorityEpoch,
                hostGenAuthorityBytes.Length, offset, hostGenAuthorityDigest);
            Array.Copy(hostGenAuthorityBytes, offset, packet, GenerationAuthorityWire.HeaderSize, count);
            return packet;
        }

        // 客户端收到一片：按 offset+位图重组，收齐并校验 digest 后装入覆盖表。
        private void HandleGenAuthorityChunk(byte[] packet)
        {
            GenerationAuthorityWire.Header header;
            if (!IsClient || !GenerationAuthorityWire.TryReadHeaderRange(packet, 0, packet == null ? 0 : packet.Length, out header)) return;
            int floor = header.Floor, total = header.Total, offset = header.Offset;
            uint epoch = header.Epoch;
            if (epoch != sessionEpoch || currentFloorDescriptor == null
                || floor != currentFloorDescriptor.generation) return;
            if (clientGenAuthFloor != floor || clientGenAuthBytes == null || clientGenAuthBytes.Length != total
                || clientGenAuthEpoch != epoch)
            {
                clientGenAuthBytes = new byte[total];
                clientGenAuthDigest = new byte[GenerationAuthorityWire.DigestSize];
                clientGenAuthChunks = new bool[(total + GenerationAuthorityWire.ChunkBytes - 1) / GenerationAuthorityWire.ChunkBytes];
                clientGenAuthReceived = 0;
                clientGenAuthFloor = floor;
                clientGenAuthEpoch = epoch;
                clientGenAuthComplete = false;
                clientGenAuthFirstChunkAt = Time.unscaledTime;
                Array.Copy(packet, GenerationAuthorityWire.DigestOffset, clientGenAuthDigest, 0, GenerationAuthorityWire.DigestSize);
                LogBoth("GENAUTH-RECEIVE floor=" + floor + " bytes=" + total);
            }
            for (int i = 0; i < GenerationAuthorityWire.DigestSize; i++)
                if (clientGenAuthDigest[i] != packet[GenerationAuthorityWire.DigestOffset + i]) return;
            int index = offset / GenerationAuthorityWire.ChunkBytes;
            int count = packet.Length - GenerationAuthorityWire.HeaderSize;
            if (!clientGenAuthChunks[index])
            {
                Array.Copy(packet, GenerationAuthorityWire.HeaderSize, clientGenAuthBytes, offset, count);
                clientGenAuthChunks[index] = true;
                clientGenAuthReceived++;
            }
            else
            {
                for (int i = 0; i < count; i++)
                    if (clientGenAuthBytes[offset + i] != packet[GenerationAuthorityWire.HeaderSize + i]) return;
            }
            if (clientGenAuthComplete || clientGenAuthReceived != clientGenAuthChunks.Length) return;
            byte[] digest = ComputeGenAuthSha256(clientGenAuthBytes);
            for (int i = 0; i < 32; i++)
                if (digest[i] != clientGenAuthDigest[i])
                {
                    Array.Clear(clientGenAuthChunks, 0, clientGenAuthChunks.Length);
                    clientGenAuthReceived = 0;
                    return;
                }
            clientGenAuthComplete = true;
            ApplyHostGenAuthoritySnapshot(floor, epoch, Encoding.UTF8.GetString(clientGenAuthBytes));
        }

        private static byte[] ComputeGenAuthSha256(byte[] bytes)
        {
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                return sha.ComputeHash(bytes);
        }

        // 客户端触发本层原生生成前调用：该层快照是否已收齐可用。
        private bool ClientGenAuthorityReadyForFloor(int floor)
        {
            return clientGenAuthComplete && clientGenAuthFloor == floor && clientGenAuthEpoch == sessionEpoch
                && clientGenAuthority.ContainsKey(DungeonLayoutKey);
        }

        // 客户端是否已开始接收该层快照（用于"要不要等"的判断：有片在途就等收齐）。
        private bool ClientGenAuthorityPendingForFloor(int floor)
        {
            return clientGenAuthFloor == floor && clientGenAuthEpoch == sessionEpoch
                && !clientGenAuthComplete && clientGenAuthFirstChunkAt >= 0f;
        }

        // 把主机下发的快照装进客户端覆盖表（在客户端触发生成前调用）。
        private void ApplyHostGenAuthoritySnapshot(int floor, uint epoch, string encoded)
        {
            clientGenAuthority.Clear();
            DecodeGenAuthoritySnapshot(encoded, clientGenAuthority);
            string layout, spice, mastery;
            byte[] bytes = null;
            try
            {
                if (clientGenAuthority.TryGetValue(DungeonLayoutKey, out layout))
                    bytes = Convert.FromBase64String(layout);
            }
            catch (FormatException) { }
            string failure = "missing floor descriptor";
            if (currentFloorDescriptor == null || !DungeonLayoutCodec.ValidatePayload(bytes, epoch, floor,
                currentFloorDescriptor.seed, currentFloorDescriptor.scene, out failure)
                || !clientGenAuthority.TryGetValue(GenerationMasteryKey, out mastery)
                || (mastery != "0" && mastery != "1")
                || !clientGenAuthority.TryGetValue(GenerationSpiceKey, out spice)
                || !generationSpice.TryApplyClientSnapshot(spice))
            {
                clientGenAuthority.Clear();
                clientGenAuthComplete = false;
                if (currentFloorDescriptor != null)
                    ArmTimedOutFloorGate(currentFloorDescriptor, "invalid-layout-payload");
                else
                    ArmTimedOutFloorGate(epoch, floor, "invalid-layout-payload");
                restartFlags.RequestFoyerRestart();
                LogBoth("DUNGEON-LAYOUT invalid authority payload; local generation refused: " + failure);
                return;
            }
            generationMastery = mastery == "1";
            clientGenAuthorityFloor = floor;
            clientGenAuthorityEpoch = epoch;
            genAuthorityMissLogged = 0;
            LogBoth("GENAUTH-APPLY floor=" + floor + " keys=" + clientGenAuthority.Count);
        }

        // ---- 快照键：与 EtgMultiplayerLayoutBarrier 的 GenDiagXxx 记录键形完全一致 ----
        // Both games still consume their native rolls. Use the original placement cell,
        // before A/S and synergy chests move their transforms by different amounts.
        private static int GenerationChestChoice(int local, IntVector2 position, Dungeonator.RoomHandler room, bool synergy)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !genDiagOpen || !plugin.generationAssemblyOpen) return local;
            IntVector2 cell = room.area.basePosition + position;
            string key = (synergy ? "ChestSynergy:" : "ChestQuality:") + cell.x + "," + cell.y;
            if (!plugin.IsClient)
            {
                genDiagSeen[key] = local.ToString(CultureInfo.InvariantCulture);
                return local;
            }
            string value;
            int choice;
            if (!plugin.GenAuthorityTryOverride(key, out value) || !int.TryParse(value, out choice)) return local;
            if (synergy) return choice == 0 || choice == 1 ? choice : local;
            return choice >= (int)PickupObject.ItemQuality.D && choice <= (int)PickupObject.ItemQuality.S ? choice : local;
        }

        private static void ApplyGenerationChestQuality(ref PickupObject.ItemQuality? quality, IntVector2 position,
            Dungeonator.RoomHandler room)
        {
            quality = (PickupObject.ItemQuality)GenerationChestChoice((int)quality.Value, position, room, false);
        }

        private static IEnumerable<CodeInstruction> GenerationChestTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo zero = AccessTools.PropertyGetter(typeof(Vector2), "zero");
            FieldInfo chance = AccessTools.Field(typeof(RewardManager), "GlobalSynerchestChance");
            List<CodeInstruction> code = new List<CodeInstruction>(instructions);
            for (int i = 0; i < code.Count; i++)
            {
                CodeInstruction instruction = code[i];
                yield return instruction;
                if (instruction.Calls(zero))
                {
                    // The D-to-C adjustment has finished; the native offset and prefab reads follow.
                    yield return new CodeInstruction(OpCodes.Ldarga_S, (byte)3);
                    yield return new CodeInstruction(OpCodes.Ldarg_1);
                    yield return new CodeInstruction(OpCodes.Ldarg_2);
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "ApplyGenerationChestQuality"));
                }
                if (instruction.LoadsField(chance))
                {
                    // Keep the native unlock/tileset gates and replace only roll < chance.
                    CodeInstruction skip = code[++i];
                    if (skip.opcode != OpCodes.Bge_Un && skip.opcode != OpCodes.Bge_Un_S)
                        throw new InvalidOperationException("Unexpected synergy chest comparison");
                    yield return new CodeInstruction(OpCodes.Clt);
                    yield return new CodeInstruction(OpCodes.Ldarg_1);
                    yield return new CodeInstruction(OpCodes.Ldarg_2);
                    yield return new CodeInstruction(OpCodes.Ldc_I4_1);
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "GenerationChestChoice"));
                    yield return new CodeInstruction(OpCodes.Brfalse, skip.operand);
                }
            }
        }

        // Secret rooms can place a Chest prefab directly, without ever calling RewardManager.
        // Keep the native weighted draw. The filtered list can differ, so publish the original tier.
        private static Dungeonator.DungeonPlaceableVariant GenerationChestVariant(
            Dungeonator.DungeonPlaceableVariant local, Dungeonator.DungeonPlaceable table,
            Dungeonator.RoomHandler room, IntVector2 position, bool onlyActors)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !genDiagOpen || !plugin.generationAssemblyOpen || onlyActors || room == null)
                return local;
            List<Dungeonator.DungeonPlaceableVariant> tiers = table.variantTiers;
            if (tiers.Count < 2) return local;
            foreach (Dungeonator.DungeonPlaceableVariant tier in tiers)
            {
                GameObject prefab = tier.nonDatabasePlaceable;
                if (prefab == null || prefab.GetComponent<Chest>() == null) continue;
                IntVector2 cell = room.area.basePosition + position;
                string key = "ChestTier:" + cell.x + "," + cell.y + ":" + table.name;
                if (!plugin.IsClient)
                {
                    genDiagSeen[key] = tiers.IndexOf(local).ToString(CultureInfo.InvariantCulture);
                    return local;
                }
                string value;
                int index;
                if (!plugin.GenAuthorityTryOverride(key, out value) || !int.TryParse(value, out index)) return local;
                if (index == -1) return null;
                return index >= 0 && index < tiers.Count ? tiers[index] : local;
            }
            return local;
        }

        private static IEnumerable<CodeInstruction> GenerationChestVariantTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo select = AccessTools.Method(typeof(Dungeonator.DungeonPlaceable), "SelectVariantByWeighting");
            foreach (CodeInstruction instruction in instructions)
            {
                yield return instruction;
                if (!instruction.Calls(select)) continue;
                // Before variantIndex, encounter tracking, prefab instantiation and unitOffset.
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Ldarg_1);
                yield return new CodeInstruction(OpCodes.Ldarg_2);
                yield return new CodeInstruction(OpCodes.Ldarg_S, (byte)5);
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "GenerationChestVariant"));
            }
        }

        // FloorChestPlacer may override the prefab lock AFTER RewardManager has returned.
        // Replace just the draw, keeping ForceUnlockedIfWooden and the native unlock animation.
        private static bool GenerationChestUnlock(bool local, FloorChestPlacer placer)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !genDiagOpen || !plugin.generationAssemblyOpen) return local;
            IntVector2 cell = placer.transform.position.IntXY();
            string key = "ChestUnlock:" + cell.x + "," + cell.y;
            if (!plugin.IsClient)
            {
                genDiagSeen[key] = local ? "1" : "0";
                return local;
            }
            string value;
            if (!plugin.GenAuthorityTryOverride(key, out value)) return local;
            return value == "1" || (value != "0" && local);
        }

        private static IEnumerable<CodeInstruction> GenerationChestLockTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            FieldInfo chance = AccessTools.Field(typeof(FloorChestPlacer), "LockChance");
            List<CodeInstruction> code = new List<CodeInstruction>(instructions);
            for (int i = 0; i < code.Count; i++)
            {
                yield return code[i];
                if (!code[i].LoadsField(chance)) continue;
                CodeInstruction unlock = code[++i];
                if (unlock.opcode != OpCodes.Blt && unlock.opcode != OpCodes.Blt_S)
                    throw new InvalidOperationException("Unexpected floor chest lock comparison");
                yield return new CodeInstruction(OpCodes.Clt);
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "GenerationChestUnlock"));
                yield return new CodeInstruction(OpCodes.Brtrue, unlock.operand);
            }
        }

        // ConfigureOnPlacement calls Initialize before the placer applies its own lock rule.
        // Keep the pixel offsets of large and synergy chests distinct from the original tier cell.
        private static string GeneratedChestKey(Chest chest)
        {
            Vector3 at = chest.transform.position;
            return "ChestInit:" + Mathf.RoundToInt(at.x * 16f) + "," + Mathf.RoundToInt(at.y * 16f) + ":" + chest.name;
        }

        private bool ApplyGeneratedChestInitialization(Chest chest)
        {
            if (!IsClient || !genDiagOpen || !generationAssemblyOpen || chest.IsMirrorChest) return false;
            string value;
            if (!GenAuthorityTryOverride(GeneratedChestKey(chest), out value)) return false;
            string[] fields = value.Split(',');
            byte identifier;
            ushort flags;
            if (fields.Length != 3 || !byte.TryParse(fields[0], out identifier) || !ushort.TryParse(fields[1], out flags)
                || (fields[2] != "0" && fields[2] != "1"))
                return false;
            ApplyChestInitialization(chest, (Chest.SpecialChestIdentifier)identifier, flags, fields[2] == "1");
            return true;
        }

        private static string GenAuthorityKeyFlag(GungeonFlags flag) { return "F:" + flag; }
        private static string GenAuthorityKeyStat(TrackedStats stat) { return "S:" + stat; }
        private static string GenAuthorityKeyMax(TrackedMaximums stat) { return "M:" + stat; }
        private static string GenAuthorityKeyEncounter(string guid) { return "E:" + guid; }
        private static string GenAuthorityKeyEncounterDiff(string guid, bool ignoreDifferentiator)
        {
            return "ED:" + (guid ?? "null") + ":" + (ignoreDifferentiator ? "1" : "0");
        }
        private static string GenAuthorityKeyRoom(string guid) { return "R:" + guid; }
        private static string GenAuthorityKeyRoomDiff(string guid) { return "RD:" + (guid ?? "null"); }
        private static string GenAuthorityKeyFlowDiff(string flowName) { return "FD:" + (flowName ?? "null"); }

        public static bool GenAuthOverrideClover(Type __0, ref bool __result)
        {
            if (__0 != typeof(SevenLeafCloverItem)) return true;
            EtgMultiplayerPlugin plugin;
            if (!GenAuthorityCanOverrideNow(out plugin)) return true;
            string value;
            if (!plugin.GenAuthorityTryOverride("P:SevenLeafClover", out value)) return true;
            __result = value == "1";
            return false;
        }

        public static void GenAuthRecordClover(Type __0, ref bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted
                || __0 != typeof(SevenLeafCloverItem)) return;
            if (!plugin.IsClient)
                __result |= plugin.generationAssemblyOpen ? plugin.generationRemoteClover : plugin.RemoteTeamHasClover();
            if (genDiagOpen && unlockCheckReadDepth == 0 && plugin.generationAssemblyOpen)
                genDiagSeen["P:SevenLeafClover"] = __result ? "1" : "0";
        }

        // ---- 覆盖钩子（prefix）：客户端生成窗口内返回主机快照值并跳过本机计算 ----
        // 诊断 postfix（GenDiagXxx）仍在后面跑，记录的是覆盖后的值——这正是客户端实际用于生成的值。
        // 这些方法必须是 static；通过 Instance 访问覆盖表。返回值 true=继续原方法，false=跳过。

        public static bool GenAuthOverrideFlag(GungeonFlags flag, ref bool __result)
        {
            EtgMultiplayerPlugin p = Instance;
            if (p != null && p.spawningSharedPickup && flag == GungeonFlags.ITEMSPECIFIC_AMMONOMICON_COMPLETE)
            {
                __result = false;
                return false;
            }
            if (!GenAuthorityCanOverrideNow(out p)) return true;
            string v;
            if (!p.GenAuthorityTryOverride(GenAuthorityKeyFlag(flag), out v)) return true;
            __result = v == "1";
            return false;
        }

        public static bool GenAuthOverrideStat(TrackedStats stat, ref float __result)
        {
            EtgMultiplayerPlugin p;
            if (!GenAuthorityCanOverrideNow(out p)) return true;
            string v;
            if (!p.GenAuthorityTryOverride(GenAuthorityKeyStat(stat), out v)) return true;
            float parsed;
            __result = TryParseGenAuthNum(v, out parsed) ? parsed : 0f;
            return false;
        }

        public static bool GenAuthOverrideMax(TrackedMaximums stat, ref float __result)
        {
            EtgMultiplayerPlugin p;
            if (!GenAuthorityCanOverrideNow(out p)) return true;
            string v;
            if (!p.GenAuthorityTryOverride(GenAuthorityKeyMax(stat), out v)) return true;
            float parsed;
            __result = TryParseGenAuthNum(v, out parsed) ? parsed : 0f;
            return false;
        }

        public static bool GenAuthOverrideEncounterGuid(string encounterGuid, ref int __result)
        {
            EtgMultiplayerPlugin p;
            if (!GenAuthorityCanOverrideNow(out p)) return true;
            string v;
            if (!p.GenAuthorityTryOverride(GenAuthorityKeyEncounter(encounterGuid), out v)) return true;
            int parsed;
            __result = int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) ? parsed : 0;
            return false;
        }

        public static bool GenAuthOverrideEncounterEntry(EncounterDatabaseEntry et, ref int __result)
        {
            EtgMultiplayerPlugin p;
            if (!GenAuthorityCanOverrideNow(out p)) return true;
            string v;
            if (!p.GenAuthorityTryOverride(GenAuthorityKeyEncounter(et == null ? "null" : et.myGuid), out v)) return true;
            int parsed;
            __result = int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) ? parsed : 0;
            return false;
        }

        public static bool GenAuthOverrideEncounterTrackable(EncounterTrackable et, ref int __result)
        {
            EtgMultiplayerPlugin p;
            if (!GenAuthorityCanOverrideNow(out p)) return true;
            string v;
            if (!p.GenAuthorityTryOverride(GenAuthorityKeyEncounter(et == null ? "null" : et.EncounterGuid), out v)) return true;
            int parsed;
            __result = int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) ? parsed : 0;
            return false;
        }

        public static bool GenAuthOverrideRoomGuid(string GUID, ref int __result)
        {
            EtgMultiplayerPlugin p;
            if (!GenAuthorityCanOverrideNow(out p)) return true;
            string v;
            if (!p.GenAuthorityTryOverride(GenAuthorityKeyRoom(GUID), out v)) return true;
            int parsed;
            __result = int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) ? parsed : 0;
            return false;
        }

        public static bool GenAuthOverrideRoomProto(PrototypeDungeonRoom prototype, ref int __result)
        {
            EtgMultiplayerPlugin p;
            if (!GenAuthorityCanOverrideNow(out p)) return true;
            string v;
            if (!p.GenAuthorityTryOverride(GenAuthorityKeyRoom(prototype == null ? "null" : prototype.GUID), out v)) return true;
            int parsed;
            __result = int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) ? parsed : 0;
            return false;
        }

        public static bool GenAuthOverrideEncounterDiff(string encounterGuid, bool ignoreDifferentiator, ref int __result)
        {
            EtgMultiplayerPlugin p;
            if (!GenAuthorityCanOverrideNow(out p)) return true;
            string v;
            if (!p.GenAuthorityTryOverride(GenAuthorityKeyEncounterDiff(encounterGuid, ignoreDifferentiator), out v)) return true;
            int parsed;
            __result = int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) ? parsed : 0;
            return false;
        }

        public static bool GenAuthOverrideRoomDiff(PrototypeDungeonRoom prototype, ref int __result)
        {
            EtgMultiplayerPlugin p;
            if (!GenAuthorityCanOverrideNow(out p)) return true;
            string v;
            if (!p.GenAuthorityTryOverride(GenAuthorityKeyRoomDiff(prototype == null ? null : prototype.GUID), out v)) return true;
            int parsed;
            __result = int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) ? parsed : 0;
            return false;
        }

        public static bool GenAuthOverrideFlowDiff(string flowName, ref int __result)
        {
            EtgMultiplayerPlugin p;
            if (!GenAuthorityCanOverrideNow(out p)) return true;
            string v;
            if (!p.GenAuthorityTryOverride(GenAuthorityKeyFlowDiff(flowName), out v)) return true;
            int parsed;
            __result = int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) ? parsed : 0;
            return false;
        }

        private static bool TryParseGenAuthNum(string text, out float value)
        {
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        // ---- 快照编码：key\tvalue\n 逐行；与主机诊断侧键值一一对应 ----
        private static string EncodeGenAuthoritySnapshot(Dictionary<string, string> seen)
        {
            StringBuilder sb = new StringBuilder(seen.Count * 32);
            foreach (KeyValuePair<string, string> kv in seen)
            {
                sb.Append(kv.Key.Replace("\t", " ").Replace("\n", " "));
                sb.Append('\t');
                sb.Append(kv.Value == null ? "" : kv.Value.Replace("\t", " ").Replace("\n", " "));
                sb.Append('\n');
            }
            return sb.ToString();
        }

        private static int DecodeGenAuthoritySnapshot(string text, Dictionary<string, string> target)
        {
            target.Clear();
            if (string.IsNullOrEmpty(text)) return 0;
            string[] lines = text.Split('\n');
            int count = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.Length == 0) continue;
                int tab = line.IndexOf('\t');
                if (tab < 0) continue;
                string key = line.Substring(0, tab);
                string value = line.Substring(tab + 1);
                if (key.Length == 0) continue;
                target[key] = value;
                count++;
            }
            return count;
        }

        // Only these two generation sites consume team mastery. Keep all personal reads and writes native.
        private static int HollowGenerationMastery(PlayerController player)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && plugin.currentFloorDescriptor != null
                && GameManager.Instance.BestGenerationDungeonPrefab.tileIndices.tilesetId == GlobalDungeonData.ValidTilesets.CATACOMBGEON)
                return plugin.generationMastery ? 1 : 0;
            return player.MasteryTokensCollectedThisRun;
        }

        private static IEnumerable<CodeInstruction> GenerationMasteryTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            return Transpilers.MethodReplacer(instructions,
                AccessTools.PropertyGetter(typeof(PlayerController), "MasteryTokensCollectedThisRun"),
                AccessTools.Method(typeof(EtgMultiplayerPlugin), "HollowGenerationMastery"));
        }

        // ---- 安装覆盖钩子：与诊断钩子挂在同一批 GameStatsManager 读取方法上（prefix） ----
        private void InstallGenerationAuthorityHooks(Harmony harmony)
        {
            InstallDungeonLayoutHooks(harmony);
            InstallCloverHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(Dungeonator.Dungeon), "FloorReached"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "FreezeGenerationAssemblyReads"));
            Type stats = typeof(GameStatsManager);
            Type self = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(PassiveItem), "IsFlagSetAtAll", new Type[] { typeof(Type) }),
                prefix: new HarmonyMethod(self, "GenAuthOverrideClover"),
                postfix: new HarmonyMethod(self, "GenAuthRecordClover"));
            PatchGenAuth(harmony, AccessTools.Method(stats, "GetFlag", new Type[] { typeof(GungeonFlags) }), self, "GenAuthOverrideFlag");
            PatchGenAuth(harmony, AccessTools.Method(stats, "GetPlayerStatValue", new Type[] { typeof(TrackedStats) }), self, "GenAuthOverrideStat");
            PatchGenAuth(harmony, AccessTools.Method(stats, "GetPlayerMaximum", new Type[] { typeof(TrackedMaximums) }), self, "GenAuthOverrideMax");
            PatchGenAuth(harmony, AccessTools.Method(stats, "QueryEncounterable", new Type[] { typeof(string) }), self, "GenAuthOverrideEncounterGuid");
            PatchGenAuth(harmony, AccessTools.Method(stats, "QueryEncounterable", new Type[] { typeof(EncounterDatabaseEntry) }), self, "GenAuthOverrideEncounterEntry");
            PatchGenAuth(harmony, AccessTools.Method(stats, "QueryEncounterable", new Type[] { typeof(EncounterTrackable) }), self, "GenAuthOverrideEncounterTrackable");
            PatchGenAuth(harmony, AccessTools.Method(stats, "QueryEncounterableDifferentiator", new Type[] { typeof(string), typeof(bool) }), self, "GenAuthOverrideEncounterDiff");
            PatchGenAuth(harmony, AccessTools.Method(stats, "QueryRoomEncountered", new Type[] { typeof(string) }), self, "GenAuthOverrideRoomGuid");
            PatchGenAuth(harmony, AccessTools.Method(stats, "QueryRoomEncountered", new Type[] { typeof(PrototypeDungeonRoom) }), self, "GenAuthOverrideRoomProto");
            PatchGenAuth(harmony, AccessTools.Method(stats, "QueryRoomDifferentiator", new Type[] { typeof(PrototypeDungeonRoom) }), self, "GenAuthOverrideRoomDiff");
            PatchGenAuth(harmony, AccessTools.Method(stats, "QueryFlowDifferentiator", new Type[] { typeof(string) }), self, "GenAuthOverrideFlowDiff");
            harmony.Patch(AccessTools.PropertyGetter(typeof(Dungeonator.ProceduralFlowModifierData), "PrerequisitesMet"),
                transpiler: new HarmonyMethod(self, "GenerationMasteryTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(Dungeonator.DungeonPlaceable), "SelectVariantByWeighting"),
                transpiler: new HarmonyMethod(self, "GenerationMasteryTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(RewardManager), "GenerationSpawnRewardChestAt"),
                transpiler: new HarmonyMethod(self, "GenerationChestTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(Dungeonator.DungeonPlaceable), "InstantiateObject", new Type[] {
                typeof(Dungeonator.RoomHandler), typeof(IntVector2), typeof(int).MakeByRefType(), typeof(int), typeof(bool), typeof(bool) }),
                transpiler: new HarmonyMethod(self, "GenerationChestVariantTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(FloorChestPlacer), "ConfigureOnPlacement"),
                transpiler: new HarmonyMethod(self, "GenerationChestLockTranspiler"));
        }

        private void PatchGenAuth(Harmony harmony, MethodInfo target, Type self, string hook)
        {
            if (target == null) { LogBoth("GENAUTH hook target missing for " + hook); return; }
            harmony.Patch(target, prefix: new HarmonyMethod(self.GetMethod(hook, BindingFlags.Public | BindingFlags.Static)));
        }
    }
}
