using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // 2026-09-26 真实 Steam 联机审计（docs/STEAM_REAL_PLAY_AUDIT_2026-09-26.md「地图不一致」）：
    // 两局同种子、同 tt_castle、同 22 房间，主机与客户端布局指纹不同，而双方照样发出了
    // GAMEPLAY_BEGIN。此处只提供一致性屏障和诊断，不等同于地图统一生成修复：
    //
    // 1. 布局一致性屏障。客户端 `MsgFloorReady` 的 [16..19]（原本是恒为 0 的 pos.z）携带本端
    //    该层的 `CheckpointLayoutHash`；主机拿它与自己的比。首层：不一致的席位不计入"已加载"，
    //    GAMEPLAY_BEGIN 不会发出，主机提示后把全队带回大厅（默认；Debug.AllowLayoutMismatch 可放行）。
    //    换层不一致同样回大厅；缺少哈希不能算作首层布局验证通过。
    //
    // 2. 生成期存档读数诊断。从种子初始化到该层原生就绪之间，记录每一次生成可能读取的**存档**
    //    值（GetFlag / 统计 / 最大值 / 遭遇计数 / 房间遭遇 / 已击败过去数 / DungeonPrerequisite 结果 /
    //    选中的 flow），按首次出现顺序落成 GEN-READS 行，并给出整条读序列的哈希。两端日志逐行 diff，
    //    保留首次读数及变化值；不是完整调用序列，首个不同读数不能证明唯一生成根因。
    //    注意：窗口内同一帧里别的游戏逻辑（大厅 UI 等）的读数也会混入，诊断用，不作判据。
    public partial class EtgMultiplayerPlugin
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct LayoutBarrierNative32
        {
            [FieldOffset(0)] public uint Value;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void CopyTo(byte[] target, int offset)
            {
                if (target == null) throw new ArgumentNullException("destinationArray");
                if (offset > target.Length - 4) throw new ArgumentException("Destination array was not long enough.");
                target[offset] = b0;
                target[offset + 1] = b1;
                target[offset + 2] = b2;
                target[offset + 3] = b3;
            }
        }

        private sealed class LayoutBarrierTailState
        {
            internal ConfigEntry<bool> cfgAllowLayoutMismatch;
            internal string layoutNoticeText;
            internal float layoutNoticeUntil;
            internal float layoutRestartAt = -1f;
            internal int layoutMismatchFloor = -1;
        }
        private readonly LayoutBarrierTailState layoutBarrierTailState = new LayoutBarrierTailState();

        private int localLayoutFloor = -1;
        private uint localLayoutEpoch;
        private uint localLayoutHash;
        private long layoutMismatches;

        // ---- 生成期诊断（静态：Harmony 后缀里只做一次布尔判断） ----
        private static bool genDiagOpen;
        private static int genDiagFloor;
        private static float genDiagOpenedAt;
        private static uint genDiagSeqHash;
        private static int genDiagCalls;
        private static string genDiagFlow;
        private static string genDiagInputs;
        // genDiagSeen 同时作为生成权威快照来源，不受诊断日志上限截断；GenDiagMaxDistinct 只限制 genDiagOrder。
        private static readonly Dictionary<string, string> genDiagSeen = new Dictionary<string, string>();
        private static readonly List<string> genDiagOrder = new List<string>();
        private const int GenDiagMaxDistinct = 600;
        private const int GenDiagPerLine = 24;

        private void BindLayoutBarrierConfig()
        {
            cfgBoundedGenAuthority = Config.Bind("Network", "BoundedGenerationBroadcast", true,
                "Use per-peer generation cursors and bounded repair; false restores the legacy broadcast for comparison.");
            layoutBarrierTailState.cfgAllowLayoutMismatch = Config.Bind("Debug", "AllowLayoutMismatch", false,
                "调试：布局指纹不一致时仍然放行（默认关：不一致即全队回大厅）。");
        }

        // 本端当前层的布局指纹；该层原生未就绪时返回 0。每层只算一次并缓存，避免
        // 运行期新增房间（极少）让同一层前后报出两个值。
        private uint LocalLayoutHash()
        {
            FloorDescriptor floor = currentFloorDescriptor;
            if (floor == null) return 0u;
            if (localLayoutFloor == floor.generation && localLayoutEpoch == floor.epoch && localLayoutHash != 0u)
                return localLayoutHash;
            if (!NativeFloorReady(floor)) return 0u;
            try
            {
                localLayoutHash = CheckpointLayoutHash();
                localLayoutFloor = floor.generation;
                localLayoutEpoch = floor.epoch;
            }
            catch (Exception) { return 0u; }
            return localLayoutHash;
        }

        private void WriteLayoutHashToFloorReady(byte[] ready)
        {
            uint hash = LocalLayoutHash();
            new LayoutBarrierNative32 { Value = hash }.CopyTo(ready, 16);
        }

        private void AcceptPeerLayoutHash(Peer peer, byte[] packet)
        {
            uint reported = packet.Length >= 20 ? BitConverter.ToUInt32(packet, 16) : 0u;
            peer.layoutFloor = hostFloorCounter;
            peer.layoutHash = reported;
            JudgePeerLayout(peer);
        }

        // 0：已一致或无从判断（旧端/主机未就绪）；1：一致；-1：不一致。每席位每层只记一次日志。
        private int JudgePeerLayout(Peer peer)
        {
            if (peer.layoutFloor != hostFloorCounter || peer.layoutHash == 0u) return 0;
            uint mine = hostFloorLoading ? 0u : LocalLayoutHash();
            if (mine == 0u) return 0;
            int verdict = peer.layoutHash == mine ? 1 : -1;
            if (peer.layoutJudgedFloor != hostFloorCounter)
            {
                peer.layoutJudgedFloor = hostFloorCounter;
                if (verdict > 0)
                    LogBoth("LAYOUT-MATCH floor=" + hostFloorCounter + " slot=" + peer.assignedSlot
                        + " layout=" + mine.ToString("X8"));
                else
                {
                    layoutMismatches++;
                    LogBoth("LAYOUT-MISMATCH floor=" + hostFloorCounter + " slot=" + peer.assignedSlot
                        + " host=" + mine.ToString("X8") + " peer=" + peer.layoutHash.ToString("X8")
                        + " scene=" + (currentFloorDescriptor == null ? "?" : currentFloorDescriptor.scene)
                        + " seed=" + (currentFloorDescriptor == null ? 0 : currentFloorDescriptor.seed)
                        + " total=" + layoutMismatches
                        + " (compare generation inputs and native branches; GEN-READS includes non-layout reads)");
                    if (hostFloorCounter != 1)
                        ShowLayoutNotice(MenuText("MAP MISMATCH on floor ", "地图不一致：第 ")
                            + hostFloorCounter + MenuText(" (player ", " 层（玩家 ")
                            + peer.assignedSlot + MenuText("). Logs saved.", "），已写入日志"), 12f);
                }
            }
            return verdict;
        }

        // 首层开局屏障用：该席位是否可以计入"已加载"。
        private bool PeerLayoutAllowsBegin(Peer peer)
        {
            int verdict = JudgePeerLayout(peer);
            if (verdict > 0) return true;
            return layoutBarrierTailState.cfgAllowLayoutMismatch != null && layoutBarrierTailState.cfgAllowLayoutMismatch.Value;
        }

        // 主机每拍：首层有人布局不一致且未放行 ⇒ 提示后回大厅（一次）。
        private void TickLayoutBarrier()
        {
            if (IsClient || !hosting || !sessionStarted || currentFloorDescriptor == null) return;
            if (layoutBarrierTailState.layoutRestartAt > 0f)
            {
                if (Time.unscaledTime >= layoutBarrierTailState.layoutRestartAt)
                {
                    layoutBarrierTailState.layoutRestartAt = -1f;
                    LogBoth("LAYOUT-MISMATCH: returning the whole party to the foyer (floor was not identical).");
                    RestartToFoyer();
                }
                return;
            }
            if (layoutBarrierTailState.layoutMismatchFloor == hostFloorCounter) return;
            if (layoutBarrierTailState.cfgAllowLayoutMismatch != null && layoutBarrierTailState.cfgAllowLayoutMismatch.Value) return;
            foreach (Peer peer in peers.Values)
            {
                if (peer.assignedSlot <= 0 || peer.layoutFloor != hostFloorCounter) continue;
                if (JudgePeerLayout(peer) >= 0) continue;
                layoutBarrierTailState.layoutMismatchFloor = hostFloorCounter;
                layoutBarrierTailState.layoutRestartAt = Time.unscaledTime + 4f;
                ShowLayoutNotice(MenuText("MAP MISMATCH (player ", "地图不一致（玩家 ") + peer.assignedSlot
                    + MenuText("): same seed, different layout. Returning to the Breach. Logs saved.",
                        "）：同种子但布局不同，正在返回大厅。已写入日志"), 14f);
                return;
            }
        }

        private void ShowLayoutNotice(string text, float seconds)
        {
            layoutBarrierTailState.layoutNoticeText = text;
            layoutBarrierTailState.layoutNoticeUntil = Time.unscaledTime + seconds;
        }

        private void DrawLayoutNotice()
        {
            if (seqPastOverlayPhase == SeqPastOverlayPhase.Opaque && !settlementVisible) return;
            if (string.IsNullOrEmpty(layoutBarrierTailState.layoutNoticeText) || Time.unscaledTime >= layoutBarrierTailState.layoutNoticeUntil) return;
            UiSkin.DrawBanner(UiSkin.BannerRect(Screen.width * 0.5f, Screen.height * 0.28f,
                Mathf.Min(620f, Screen.width - 32f), 54f), layoutBarrierTailState.layoutNoticeText, 15);
        }

        // 主机开始新的一层（含重开局后的又一个"第 1 层"）：丢掉上一层/上一局的席位读数。
        private void ResetLayoutForHostFloor()
        {
            layoutBarrierTailState.layoutRestartAt = -1f;
            layoutBarrierTailState.layoutMismatchFloor = -1;
            localLayoutFloor = -1;
            localLayoutHash = 0u;
            foreach (Peer peer in peers.Values)
            {
                peer.layoutFloor = 0;
                peer.layoutHash = 0u;
                peer.layoutJudgedFloor = 0;
            }
        }

        // ================= 生成期存档读数诊断 =================

        private void InstallGenerationDiagHooks(Harmony harmony)
        {
            Type stats = typeof(GameStatsManager);
            Type self = typeof(EtgMultiplayerPlugin);
            PatchDiag(harmony, AccessTools.Method(stats, "GetFlag", new Type[] { typeof(GungeonFlags) }), self, "GenDiagFlag");
            PatchDiag(harmony, AccessTools.Method(stats, "GetPlayerStatValue", new Type[] { typeof(TrackedStats) }), self, "GenDiagStat");
            PatchDiag(harmony, AccessTools.Method(stats, "GetPlayerMaximum", new Type[] { typeof(TrackedMaximums) }), self, "GenDiagMax");
            PatchDiag(harmony, AccessTools.Method(stats, "QueryEncounterable", new Type[] { typeof(string) }), self, "GenDiagEncounterGuid");
            PatchDiag(harmony, AccessTools.Method(stats, "QueryEncounterable", new Type[] { typeof(EncounterDatabaseEntry) }), self, "GenDiagEncounterEntry");
            PatchDiag(harmony, AccessTools.Method(stats, "QueryEncounterable", new Type[] { typeof(EncounterTrackable) }), self, "GenDiagEncounterTrackable");
            PatchDiag(harmony, AccessTools.Method(stats, "QueryEncounterableDifferentiator", new Type[] { typeof(string), typeof(bool) }), self, "GenDiagEncounterDiff");
            PatchDiag(harmony, AccessTools.Method(stats, "QueryRoomEncountered", new Type[] { typeof(string) }), self, "GenDiagRoomGuid");
            PatchDiag(harmony, AccessTools.Method(stats, "QueryRoomEncountered", new Type[] { typeof(PrototypeDungeonRoom) }), self, "GenDiagRoomProto");
            PatchDiag(harmony, AccessTools.Method(stats, "QueryRoomDifferentiator", new Type[] { typeof(PrototypeDungeonRoom) }), self, "GenDiagRoomDiff");
            PatchDiag(harmony, AccessTools.Method(stats, "QueryFlowDifferentiator", new Type[] { typeof(string) }), self, "GenDiagFlowDiff");
            PatchDiag(harmony, AccessTools.Method(stats, "GetNumberPastsBeaten", Type.EmptyTypes), self, "GenDiagPasts");
            PatchDiag(harmony, AccessTools.Method(stats, "EncounterFlow", new Type[] { typeof(string) }), self, "GenDiagFlowPrefix", true);
            PatchDiag(harmony, AccessTools.Method(typeof(DungeonPrerequisite), "CheckConditionsFulfilled", Type.EmptyTypes), self, "GenDiagPrereq");
            LogBoth("Generation diagnostics hooks applied (GEN-READS recorded between seed init and native floor ready).");
        }

        private void PatchDiag(Harmony harmony, MethodInfo target, Type self, string hook, bool prefix = false)
        {
            if (target == null) { LogBoth("GEN-DIAG hook target missing for " + hook); return; }
            HarmonyMethod method = new HarmonyMethod(self.GetMethod(hook, BindingFlags.Public | BindingFlags.Static));
            if (prefix) harmony.Patch(target, prefix: method);
            else harmony.Patch(target, postfix: method);
        }

        public static void GenDiagFlag(GungeonFlags flag, bool __result) { if (genDiagOpen && unlockCheckReadDepth == 0) GenDiagRecord("F:" + flag, __result ? "1" : "0"); }
        public static void GenDiagStat(TrackedStats stat, float __result) { if (genDiagOpen && unlockCheckReadDepth == 0) GenDiagRecord("S:" + stat, GenDiagNum(__result)); }
        public static void GenDiagMax(TrackedMaximums stat, float __result) { if (genDiagOpen && unlockCheckReadDepth == 0) GenDiagRecord("M:" + stat, GenDiagNum(__result)); }
        public static void GenDiagEncounterGuid(string encounterGuid, int __result) { if (genDiagOpen && unlockCheckReadDepth == 0) GenDiagRecord("E:" + encounterGuid, __result.ToString()); }
        public static void GenDiagEncounterEntry(EncounterDatabaseEntry et, int __result) { if (genDiagOpen && unlockCheckReadDepth == 0) GenDiagRecord("E:" + (et == null ? "null" : et.myGuid), __result.ToString()); }
        public static void GenDiagEncounterTrackable(EncounterTrackable et, int __result) { if (genDiagOpen && unlockCheckReadDepth == 0) GenDiagRecord("E:" + (et == null ? "null" : et.EncounterGuid), __result.ToString()); }
        public static void GenDiagEncounterDiff(string encounterGuid, bool ignoreDifferentiator, int __result) { if (genDiagOpen && unlockCheckReadDepth == 0) GenDiagRecord(GenAuthorityKeyEncounterDiff(encounterGuid, ignoreDifferentiator), __result.ToString(CultureInfo.InvariantCulture)); }
        public static void GenDiagRoomGuid(string GUID, int __result) { if (genDiagOpen && unlockCheckReadDepth == 0) GenDiagRecord("R:" + GUID, __result.ToString()); }
        public static void GenDiagRoomProto(PrototypeDungeonRoom prototype, int __result) { if (genDiagOpen && unlockCheckReadDepth == 0) GenDiagRecord("R:" + (prototype == null ? "null" : prototype.GUID), __result.ToString()); }
        public static void GenDiagRoomDiff(PrototypeDungeonRoom prototype, int __result) { if (genDiagOpen && unlockCheckReadDepth == 0) GenDiagRecord(GenAuthorityKeyRoomDiff(prototype == null ? null : prototype.GUID), __result.ToString(CultureInfo.InvariantCulture)); }
        public static void GenDiagFlowDiff(string flowName, int __result) { if (genDiagOpen && unlockCheckReadDepth == 0) GenDiagRecord(GenAuthorityKeyFlowDiff(flowName), __result.ToString(CultureInfo.InvariantCulture)); }
        public static void GenDiagPasts(int __result) { if (genDiagOpen && unlockCheckReadDepth == 0) GenDiagRecord("PB", __result.ToString()); }
        public static void GenDiagFlowPrefix(string flowName)
        {
            if (!genDiagOpen || unlockCheckReadDepth > 0) return;
            genDiagFlow = genDiagFlow == null ? flowName : genDiagFlow + "+" + flowName;
            GenDiagRecord("FLOW:" + flowName, "1");
        }
        public static void GenDiagPrereq(DungeonPrerequisite __instance, bool __result)
        {
            if (!genDiagOpen || unlockCheckReadDepth > 0 || __instance == null) return;
            DungeonPrerequisite p = __instance;
            string key;
            switch (p.prerequisiteType)
            {
                case DungeonPrerequisite.PrerequisiteType.FLAG:
                    key = "P:FLAG:" + p.saveFlagToCheck + "=" + (p.requireFlag ? 1 : 0); break;
                case DungeonPrerequisite.PrerequisiteType.ENCOUNTER:
                case DungeonPrerequisite.PrerequisiteType.ENCOUNTER_OR_FLAG:
                    key = "P:" + p.prerequisiteType + ":" + (string.IsNullOrEmpty(p.encounteredObjectGuid)
                        ? (p.encounteredRoom == null ? "-" : "room:" + p.encounteredRoom.GUID) : p.encounteredObjectGuid)
                        + ":" + p.prerequisiteOperation + ":" + p.requiredNumberOfEncounters
                        + (p.prerequisiteType == DungeonPrerequisite.PrerequisiteType.ENCOUNTER_OR_FLAG
                            ? ":" + p.saveFlagToCheck + "=" + (p.requireFlag ? 1 : 0) : ""); break;
                case DungeonPrerequisite.PrerequisiteType.COMPARISON:
                    key = "P:CMP:" + p.statToCheck + ":" + p.prerequisiteOperation + ":" + GenDiagNum(p.comparisonValue); break;
                case DungeonPrerequisite.PrerequisiteType.MAXIMUM_COMPARISON:
                    key = "P:MAX:" + p.maxToCheck + ":" + p.prerequisiteOperation + ":" + GenDiagNum(p.comparisonValue); break;
                case DungeonPrerequisite.PrerequisiteType.CHARACTER:
                    key = "P:CHAR:" + p.requiredCharacter + "=" + (p.requireCharacter ? 1 : 0); break;
                case DungeonPrerequisite.PrerequisiteType.TILESET:
                    key = "P:TILE:" + p.requiredTileset + "=" + (p.requireTileset ? 1 : 0); break;
                case DungeonPrerequisite.PrerequisiteType.NUMBER_PASTS_COMPLETED:
                    key = "P:PASTS:" + GenDiagNum(p.comparisonValue); break;
                default:
                    key = "P:" + p.prerequisiteType; break;
            }
            GenDiagRecord(key, __result ? "1" : "0");
        }

        private static string GenDiagNum(float value)
        {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        private static void GenDiagRecord(string key, string value)
        {
            if (unlockCheckReadDepth > 0) return;
            try
            {
                genDiagCalls++;
                string item = key + "=" + value;
                uint hash = genDiagSeqHash;
                for (int i = 0; i < item.Length; i++) hash = unchecked((hash ^ (uint)item[i]) * 16777619u);
                genDiagSeqHash = unchecked((hash ^ 0x7C) * 16777619);
                string previous;
                if (genDiagSeen.TryGetValue(key, out previous))
                {
                    // 同一键在窗口内读到了不同值（生成过程中存档被写过）：权威快照始终保留最新值，诊断列表受上限约束。
                    if (previous != value)
                    {
                        genDiagSeen[key] = value;
                        if (genDiagOrder.Count < GenDiagMaxDistinct)
                            genDiagOrder.Add(item + "(changed)");
                    }
                    return;
                }
                genDiagSeen[key] = value;
                if (genDiagOrder.Count < GenDiagMaxDistinct)
                    genDiagOrder.Add(item);
            }
            catch (Exception) { }
        }

        // 在 InitializeSeed 处调用：该层生成即将开始。
        private void OpenGenerationDiag()
        {
            if (!sessionStarted || currentFloorDescriptor == null) return;
            genDiagOpen = false;
            if (!IsClient) generationSpice.CaptureHost((byte)SpiceLootCount(GameManager.Instance.PrimaryPlayer, false));
            if (!IsClient)
            {
                cloverGenerationReport.OpenGenerationSnapshot(RemoteTeamHasClover());
                if (hostContinuationPending && continuingHostCheckpoint != null)
                    foreach (KeyValuePair<int, CheckpointPlayer> player in continuingHostCheckpoint.players)
                        if (player.Key != 0)
                            foreach (RecoveryEquipment item in player.Value.inventory.passives)
                                if (PickupObjectDatabase.GetById(item.state.pickupId) is SevenLeafCloverItem)
                                    cloverGenerationReport.IncludeCheckpointClover();
            }
            generationAssemblyWindow.Open();
            genDiagSeen.Clear();
            if (!IsClient)
            {
                // Resume the saved layout with its original input, including pre-team checkpoints.
                generationMastery = checkpointGenerationContext != null
                    ? checkpointGenerationContext.teamMastery : teamMasteryThisRun;
                genDiagSeen[GenerationMasteryKey] = generationMastery ? "1" : "0";
            }
            genDiagOrder.Clear();
            genDiagSeqHash = 2166136261;
            genDiagCalls = 0;
            genDiagFlow = null;
            genDiagFloor = currentFloorDescriptor.generation;
            genDiagOpenedAt = Time.unscaledTime;
            genDiagInputs = DescribeGenerationInputs();
            if (localLayoutFloor == genDiagFloor) { localLayoutFloor = -1; localLayoutHash = 0u; }
            genDiagOpen = true;
        }

        // 每拍：该层原生就绪（或超时/层号变化）⇒ 关窗并落日志。
        private void TickGenerationDiag()
        {
            if (!genDiagOpen) return;
            FloorDescriptor floor = currentFloorDescriptor;
            bool floorChanged = floor == null || floor.generation != genDiagFloor;
            bool timedOut = Time.unscaledTime - genDiagOpenedAt > 180f;
            bool ready = !floorChanged && !IsHostOrClientLoading() && NativeFloorReady(floor);
            if (!ready && !floorChanged && !timedOut) return;
            genDiagOpen = false;
            uint layout = ready ? LocalLayoutHash() : 0u;
            string end = IsClient ? "client" : "host";
            bool logDetails = verboseLogs || !ready || layout == 0u || genDiagOrder.Count >= GenDiagMaxDistinct;
            // 主机权威生成输入：本层 ready 关窗、genDiagSeen 清空之前，主机把这份键值快照存为
            // 待下发快照（CaptureHostGenAuthoritySnapshot，经可靠流广播给客户端后由客户端覆盖）。
            if (ready && !IsClient) CaptureHostGenAuthoritySnapshot(genDiagFloor, genDiagSeen, genDiagInputs);
            LogBoth("GEN-DIAG end=" + end + " floor=" + genDiagFloor
                + " scene=" + (floor == null ? "?" : floor.scene) + " seed=" + (floor == null ? 0 : floor.seed)
                + " closed=" + (ready ? "ready" : floorChanged ? "floor-changed" : "timeout")
                + " flow=" + (genDiagFlow ?? "?") + " reads=" + genDiagCalls + " distinct=" + genDiagOrder.Count
                + (genDiagOrder.Count >= GenDiagMaxDistinct ? "(capped)" : "")
                + " seq=" + genDiagSeqHash.ToString("X8") + " layout=" + layout.ToString("X8")
                + " inputs=[" + genDiagInputs + "]" + (logDetails ? "" : " detail=omitted"));
            if (logDetails)
            {
                StringBuilder line = new StringBuilder();
                for (int i = 0; i < genDiagOrder.Count; i += GenDiagPerLine)
                {
                    line.Length = 0;
                    line.Append("GEN-READS end=").Append(end).Append(" floor=").Append(genDiagFloor)
                        .Append(" #").Append(i).Append(' ');
                    int stop = Math.Min(genDiagOrder.Count, i + GenDiagPerLine);
                    for (int j = i; j < stop; j++)
                    {
                        if (j > i) line.Append("; ");
                        line.Append(genDiagOrder[j]);
                    }
                    LogBoth(line.ToString());
                }
            }
            genDiagSeen.Clear();
            genDiagOrder.Clear();
        }

        private bool IsHostOrClientLoading()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsLoadingLevel) return true;
            return IsClient ? clientLoadingFloor != null : hostFloorLoading;
        }

        // 生成代码直接读取（不经 DungeonPrerequisite）的存档输入：LoopFlowBuilder、Dungeon、
        // SemioticDungeonGenSettings 里逐个核对过的字段。窗口开启时读一次。
        private static string DescribeGenerationInputs()
        {
            try
            {
                GameStatsManager s = GameStatsManager.HasInstance ? GameStatsManager.Instance : null;
                if (s == null) return "stats=none";
                GameManager gm = GameManager.Instance;
                PlayerController player = gm == null ? null : gm.PrimaryPlayer;
                return "ignoreDiff=" + (BraveRandom.IgnoreGenerationDifferentiator ? 1 : 0)
                    + " char=" + (player == null ? "none" : player.characterIdentity.ToString())
                    + " cellNoSpawn=" + s.NumberRunsValidCellWithoutSpawn
                    + " beetle=" + GenDiagNum(s.AccumulatedBeetleMerchantChance)
                    + "/" + GenDiagNum(s.AccumulatedUsedBeetleMerchantChance)
                    + " robotArm=" + s.CurrentRobotArmFloor
                    + " chump=" + (s.isChump ? 1 : 0)
                    + " rainbow=" + (s.rainbowRunToggled ? 1 : 0)
                    + " turbo=" + (s.isTurboMode ? 1 : 0)
                    + " anyPast=" + (s.AnyPastBeaten() ? 1 : 0)
                    + " cull=" + GenDiagNum(s.NewPlayerEnemyCullFactor);
            }
            catch (Exception error) { return "error:" + error.GetType().Name; }
        }
    }
}
