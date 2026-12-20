using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using Pathfinding;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo quarantineBlockerCells =
            AccessTools.Field(typeof(PlacedBlockerConfigurable), "m_allOccupiedCells");
        private static readonly FieldInfo quarantineCellRoom =
            AccessTools.Field(typeof(OccupiedCells), "m_cachedRoom");
        private static readonly List<PlacedBlockerConfigurable> quarantineBlockers = new List<PlacedBlockerConfigurable>();

        private void InstallNativeEnemyObstacleHooks(Harmony harmony)
        {
            if (quarantineBlockerCells == null || quarantineCellRoom == null)
                throw new MissingFieldException("Native quarantine obstacle fields unavailable");
            harmony.Patch(AccessTools.Method(typeof(PlacedBlockerConfigurable), "ConfigureOnPlacement"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NativeQuarantineBlockerPrefix"));
        }

        public static bool NativeQuarantineBlockerPrefix(PlacedBlockerConfigurable __instance)
        {
            if (__instance == null) return true;
            // Placement invokes disabled behaviours directly, after the actor's OnEnable.
            for (Transform owner = __instance.transform; owner != null; owner = owner.parent)
                if (owner.GetComponent<NativeEnemyQuarantine>() != null) return false;
            return true;
        }

        internal static void ReleaseNativeQuarantineObstacles(NativeEnemyQuarantine quarantine)
        {
            if (quarantine == null) return;
            NativeQuarantineObstacleRelease.Release(quarantine, quarantineBlockers, quarantineBlockerCells, quarantineCellRoom);
        }
    }

    internal static class NativeQuarantineObstacleRelease
    {
        internal static void Release(NativeEnemyQuarantine quarantine, List<PlacedBlockerConfigurable> quarantineBlockers,
            FieldInfo quarantineBlockerCells, FieldInfo quarantineCellRoom)
        {
            quarantine.GetComponentsInChildren<PlacedBlockerConfigurable>(true, quarantineBlockers);
            for (int i = 0; i < quarantineBlockers.Count; i++)
            {
                PlacedBlockerConfigurable blocker = quarantineBlockers[i];
                if (blocker == null) continue;
                List<OccupiedCells> cells = (List<OccupiedCells>)quarantineBlockerCells.GetValue(blocker);
                if (cells == null) continue;
                for (int j = 0; j < cells.Count; j++)
                {
                    if (cells[j] == null) continue;
                    RoomHandler room = (RoomHandler)quarantineCellRoom.GetValue(cells[j]);
                    // Clear() resolves the moved body's room; only the registration room owns this entry.
                    if (Pathfinder.HasInstance && room != null)
                        Pathfinder.Instance.DeregisterObstacle(cells[j], room);
                }
                cells.Clear();
                quarantineBlockerCells.SetValue(blocker, null);
            }
            quarantineBlockers.Clear();
        }
    }
}

#if !ETGM_DIFFICULTY_OFFLINE_TEST
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Keep the census root and the real-play diagnostic fields on the plugin.
        internal sealed class EnemySubPartsState
        {
            internal readonly System.Collections.Generic.Dictionary<int, global::EtgMultiplayer.EnemySubParts.SubPartView> enemySubPartViews = new System.Collections.Generic.Dictionary<int, global::EtgMultiplayer.EnemySubParts.SubPartView>();
            internal readonly System.Collections.Generic.Dictionary<long, global::EtgMultiplayer.EnemySubParts.PendingSubPart> enemySubPartsPending = new System.Collections.Generic.Dictionary<long, global::EtgMultiplayer.EnemySubParts.PendingSubPart>();
            internal readonly System.Collections.Generic.Dictionary<long, uint> enemySubPartsAppliedSeq = new System.Collections.Generic.Dictionary<long, uint>();
            // #77 part 2 的三张独立表：**绝不**复用 (id<<1)|part 的既有键（part=2 会与 id+1 的 part=0 撞键）。
            internal readonly System.Collections.Generic.Dictionary<int, global::EtgMultiplayer.EnemySubParts.ToadieScepterView> toadieScepterViews =
                new System.Collections.Generic.Dictionary<int, global::EtgMultiplayer.EnemySubParts.ToadieScepterView>();
            internal readonly System.Collections.Generic.Dictionary<int, global::EtgMultiplayer.EnemySubParts.PendingSubPart> toadieScepterPending =
                new System.Collections.Generic.Dictionary<int, global::EtgMultiplayer.EnemySubParts.PendingSubPart>();
            internal readonly System.Collections.Generic.Dictionary<int, uint> toadieScepterAppliedSeq = new System.Collections.Generic.Dictionary<int, uint>();
            internal readonly System.Collections.Generic.List<EnemySubPartsWire.Record> enemySubPartsBatch = new System.Collections.Generic.List<EnemySubPartsWire.Record>();
            internal readonly EnemySubPartsWire.Record enemySubPartsScratch = new EnemySubPartsWire.Record();
            internal readonly System.Collections.Generic.List<int> enemySubPartsScratchIds = new System.Collections.Generic.List<int>();
            internal readonly System.Collections.Generic.List<long> enemySubPartsScratchKeys = new System.Collections.Generic.List<long>();
            internal readonly System.Collections.Generic.List<int> enemySubPartsScratchKeysToadie = new System.Collections.Generic.List<int>();
            internal float enemySubPartsLastSample;
            internal float enemySubPartsPendingTimer;
            internal float enemySubPartsLogTimer;
            internal int enemySubPartsQueued;
            internal long toadieSceptersSent, toadieSceptersApplied, toadieSceptersStopped;
            internal long toadieSceptersDetached, toadieSceptersStale, toadieSceptersClipMissing;
            internal long enemySubPartsLogLines;
        }

        private readonly EnemySubPartsState partsState = new EnemySubPartsState();
        private long enemySubPartsSentRecords, enemySubPartsReceived, enemySubPartsApplied;
        private long enemySubPartsInvalid, enemySubPartsStaleSeq, enemySubPartsMissing;
        private long enemySubPartsClipMissing, enemySubPartsAnimatorEnabled, enemySubPartsShadowApplied;
        private long enemySubPartsSpriteMismatch, enemySubPartsPendingDropped, enemySubPartsResolveFailed;

        private EnemySubParts enemySubParts;
        private EnemySubParts SubParts
        {
            get { return enemySubParts ?? (enemySubParts = new EnemySubParts(new EnemySubPartsPort(this), partsState)); }
        }

        private void BroadcastEnemySubParts() { SubParts.BroadcastEnemySubParts(); }
        private void HandleEnemySubParts(byte[] data) { SubParts.HandleEnemySubParts(data); }
        private void TickEnemySubParts(float dt) { SubParts.TickEnemySubParts(dt); }
        private void ClearEnemySubPartsState() { SubParts.ClearEnemySubPartsState(); }
        private static void HideTerminalMuleShadow(EnemyState state) { EnemySubParts.HideTerminalMuleShadow(state.guid, state.actor); }

        internal sealed class EnemySubPartsPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal EnemySubPartsPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal bool SessionStarted { get { return owner.sessionStarted; } }
            internal bool IsClient { get { return owner.IsClient; } }
            internal int HostFloor { get { return owner.hostFloorCounter; } }
            internal int Count { get { return owner.enemyStates.Count; } }
            internal bool Contains(int id) { return owner.enemyStates.ContainsKey(id); }
            internal bool Send(byte[] packet) { return owner.BroadcastWorldPacket(packet); }
            internal void Log(string value) { owner.LogBoth(value); }
            internal static bool Newer(uint seq, uint previous) { return IsEnemySampleNewer(seq, previous); }

            internal void SampleEnemies(EnemySubParts parts)
            {
                foreach (System.Collections.Generic.KeyValuePair<int, EnemyState> kv in owner.enemyStates)
                {
                    EnemyState state = kv.Value;
                    if (state != null && state.actor != null) parts.SampleEnemy(kv.Key, state.actor, state.guid, state.floor);
                }
            }

            internal AIActor Actor(int id, out string guid)
            {
                EnemyState state;
                if (owner.enemyStates.TryGetValue(id, out state) && state != null) { guid = state.guid; return state.actor; }
                guid = null;
                return null;
            }

            internal bool TryShadow(int id, out AIActor actor, out bool visible)
            {
                EnemyState state;
                if (owner.enemyStates.TryGetValue(id, out state))
                {
                    actor = state.actor;
                    visible = state.hasSampleSeq && !state.inactive && !state.gone && !state.clientTerminal;
                    return true;
                }
                actor = null;
                visible = false;
                return false;
            }

            internal long enemySubPartsSentRecords { get { return owner.enemySubPartsSentRecords; } set { owner.enemySubPartsSentRecords = value; } }
            internal long enemySubPartsReceived { get { return owner.enemySubPartsReceived; } set { owner.enemySubPartsReceived = value; } }
            internal long enemySubPartsApplied { get { return owner.enemySubPartsApplied; } set { owner.enemySubPartsApplied = value; } }
            internal long enemySubPartsInvalid { get { return owner.enemySubPartsInvalid; } set { owner.enemySubPartsInvalid = value; } }
            internal long enemySubPartsStaleSeq { get { return owner.enemySubPartsStaleSeq; } set { owner.enemySubPartsStaleSeq = value; } }
            internal long enemySubPartsMissing { get { return owner.enemySubPartsMissing; } set { owner.enemySubPartsMissing = value; } }
            internal long enemySubPartsClipMissing { get { return owner.enemySubPartsClipMissing; } set { owner.enemySubPartsClipMissing = value; } }
            internal long enemySubPartsAnimatorEnabled { get { return owner.enemySubPartsAnimatorEnabled; } set { owner.enemySubPartsAnimatorEnabled = value; } }
            internal long enemySubPartsShadowApplied { get { return owner.enemySubPartsShadowApplied; } set { owner.enemySubPartsShadowApplied = value; } }
            internal long enemySubPartsSpriteMismatch { get { return owner.enemySubPartsSpriteMismatch; } set { owner.enemySubPartsSpriteMismatch = value; } }
            internal long enemySubPartsPendingDropped { get { return owner.enemySubPartsPendingDropped; } set { owner.enemySubPartsPendingDropped = value; } }
            internal long enemySubPartsResolveFailed { get { return owner.enemySubPartsResolveFailed; } set { owner.enemySubPartsResolveFailed = value; } }
        }
    }
}
#endif
