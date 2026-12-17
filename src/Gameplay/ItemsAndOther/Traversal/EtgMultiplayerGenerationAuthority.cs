using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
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
        // 布局：[0..3]magic [4]0xAE [5]0(host) [6]flags [7]ProtocolRevision [8..11]floor
        //       [12..15]epoch [16..19]totalSize [20..23]offset [24..55]digest(SHA256,32B) [56..]payload。
        private const byte MsgGenAuthority = 0xAE;
        private const int GenAuthorityHeaderSize = 56;
        private const int GenAuthorityChunkBytes = 1100; // floor envelope inner 上限 1164 - 56 header，留余量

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
            snapshot[GenerationSpiceKey] = generationSpiceStage.ToString(CultureInfo.InvariantCulture);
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
                    state.cursor += GenAuthorityChunkBytes;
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
            int chunks = (hostGenAuthorityBytes.Length + GenAuthorityChunkBytes - 1) / GenAuthorityChunkBytes;
            int budget = Math.Min(24, chunks);
            for (int i = 0; i < budget; i++)
            {
                BroadcastWorldPacket(BuildGenAuthorityPacket(generationAuthorityTailState.hostGenAuthorityCursor));
                generationAuthorityTailState.hostGenAuthorityCursor += GenAuthorityChunkBytes;
                if (generationAuthorityTailState.hostGenAuthorityCursor >= hostGenAuthorityBytes.Length) generationAuthorityTailState.hostGenAuthorityCursor = 0;
            }
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct GenAuthorityPacketBytes
        {
            [FieldOffset(0)] internal uint U;
            [FieldOffset(0)] internal int I;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            internal void Write4(byte[] packet, int offset)
            {
                packet[offset] = b0;
                packet[offset + 1] = b1;
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }
        }

        private byte[] BuildGenAuthorityPacket(int offset)
        {
            int count = Math.Min(GenAuthorityChunkBytes, hostGenAuthorityBytes.Length - offset);
            byte[] packet = new byte[GenAuthorityHeaderSize + count];
            new GenAuthorityPacketBytes { U = Magic }.Write4(packet, 0);
            packet[4] = MsgGenAuthority;
            packet[5] = 0;
            packet[6] = 0;
            packet[7] = ProtocolRevision;
            new GenAuthorityPacketBytes { I = hostGenAuthorityFloor }.Write4(packet, 8);
            new GenAuthorityPacketBytes { U = hostGenAuthorityEpoch }.Write4(packet, 12);
            new GenAuthorityPacketBytes { I = hostGenAuthorityBytes.Length }.Write4(packet, 16);
            new GenAuthorityPacketBytes { I = offset }.Write4(packet, 20);
            Array.Copy(hostGenAuthorityDigest, 0, packet, 24, 32);
            Array.Copy(hostGenAuthorityBytes, offset, packet, GenAuthorityHeaderSize, count);
            return packet;
        }

        private static bool IsCompleteGenAuthorityPacket(byte[] packet)
        {
            return IsCompleteGenAuthorityPacketRange(packet, 0, packet == null ? 0 : packet.Length);
        }

        private static bool IsCompleteGenAuthorityPacketRange(byte[] packet, int packetOffset, int packetLength)
        {
            if (packet == null || packetLength < GenAuthorityHeaderSize
                || BitConverter.ToUInt32(packet, packetOffset + 0) != Magic || packet[packetOffset + 4] != MsgGenAuthority
                || packet[packetOffset + 5] != 0 || packet[packetOffset + 6] != 0 || packet[packetOffset + 7] != ProtocolRevision) return false;
            int floor = BitConverter.ToInt32(packet, packetOffset + 8);
            uint epoch = BitConverter.ToUInt32(packet, packetOffset + 12);
            int total = BitConverter.ToInt32(packet, packetOffset + 16);
            int offset = BitConverter.ToInt32(packet, packetOffset + 20);
            return floor > 0 && floor <= ushort.MaxValue && epoch != 0u
                && total > 0 && total <= (1 << 20) && offset >= 0 && offset < total
                && offset % GenAuthorityChunkBytes == 0
                && packetLength == GenAuthorityHeaderSize + Math.Min(GenAuthorityChunkBytes, total - offset);
        }

        // 客户端收到一片：按 offset+位图重组，收齐并校验 digest 后装入覆盖表。
        private void HandleGenAuthorityChunk(byte[] packet)
        {
            if (!IsClient || !IsCompleteGenAuthorityPacket(packet)) return;
            int floor = BitConverter.ToInt32(packet, 8);
            uint epoch = BitConverter.ToUInt32(packet, 12);
            int total = BitConverter.ToInt32(packet, 16);
            int offset = BitConverter.ToInt32(packet, 20);
            if (epoch != sessionEpoch || currentFloorDescriptor == null
                || floor != currentFloorDescriptor.generation) return;
            if (clientGenAuthFloor != floor || clientGenAuthBytes == null || clientGenAuthBytes.Length != total
                || clientGenAuthEpoch != epoch)
            {
                clientGenAuthBytes = new byte[total];
                clientGenAuthDigest = new byte[32];
                clientGenAuthChunks = new bool[(total + GenAuthorityChunkBytes - 1) / GenAuthorityChunkBytes];
                clientGenAuthReceived = 0;
                clientGenAuthFloor = floor;
                clientGenAuthEpoch = epoch;
                clientGenAuthComplete = false;
                clientGenAuthFirstChunkAt = Time.unscaledTime;
                Array.Copy(packet, 24, clientGenAuthDigest, 0, 32);
                LogBoth("GENAUTH-RECEIVE floor=" + floor + " bytes=" + total);
            }
            for (int i = 0; i < 32; i++) if (clientGenAuthDigest[i] != packet[24 + i]) return;
            int index = offset / GenAuthorityChunkBytes;
            if (!clientGenAuthChunks[index])
            {
                Array.Copy(packet, GenAuthorityHeaderSize, clientGenAuthBytes, offset, packet.Length - GenAuthorityHeaderSize);
                clientGenAuthChunks[index] = true;
                clientGenAuthReceived++;
            }
            else
            {
                for (int i = 0; i < packet.Length - GenAuthorityHeaderSize; i++)
                    if (clientGenAuthBytes[offset + i] != packet[GenAuthorityHeaderSize + i]) return;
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
            string layout, spice;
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
                || !clientGenAuthority.TryGetValue(GenerationSpiceKey, out spice)
                || !byte.TryParse(spice, NumberStyles.None, CultureInfo.InvariantCulture, out generationSpiceStage)
                || generationSpiceStage > 4)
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
            clientGenAuthorityFloor = floor;
            clientGenAuthorityEpoch = epoch;
            genAuthorityMissLogged = 0;
            LogBoth("GENAUTH-APPLY floor=" + floor + " keys=" + clientGenAuthority.Count);
        }

        // ---- 快照键：与 EtgMultiplayerLayoutBarrier 的 GenDiagXxx 记录键形完全一致 ----
        private static string GenAuthorityKeyFlag(GungeonFlags flag) { return "F:" + flag; }
        private static string GenAuthorityKeyStat(TrackedStats stat) { return "S:" + stat; }
        private static string GenAuthorityKeyMax(TrackedMaximums stat) { return "M:" + stat; }
        private static string GenAuthorityKeyEncounter(string guid) { return "E:" + guid; }
        private static string GenAuthorityKeyRoom(string guid) { return "R:" + guid; }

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
            PatchGenAuth(harmony, AccessTools.Method(stats, "QueryRoomEncountered", new Type[] { typeof(string) }), self, "GenAuthOverrideRoomGuid");
            PatchGenAuth(harmony, AccessTools.Method(stats, "QueryRoomEncountered", new Type[] { typeof(PrototypeDungeonRoom) }), self, "GenAuthOverrideRoomProto");
        }

        private void PatchGenAuth(Harmony harmony, MethodInfo target, Type self, string hook)
        {
            if (target == null) { LogBoth("GENAUTH hook target missing for " + hook); return; }
            harmony.Patch(target, prefix: new HarmonyMethod(self.GetMethod(hook, BindingFlags.Public | BindingFlags.Static)));
        }
    }
}
