using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace EtgMultiplayer
{
    // The rule for a rebuild: occupancy/neighbors/dirty bins come back through the
    // *native* entry (AddGoopedPosition, with splashes suppressed), and the status
    // is then written onto the record that entry produced.  An ignite is never
    // re-executed to fake "has been burning for 9 s" - the residual timers are
    // restored as values, which is exactly what the native rules read next frame.
    public partial class EtgMultiplayerPlugin
    {
        private struct GoopNativeCell
        {
            public bool occupied;
            public string definitionName;
            public ulong definitionFingerprint;

            // transport projection (GoopCellRecord)
            public byte definitionIndex;
            public byte stateFlags;
            public byte strength;
            public ushort remainingLife;
            public ushort fireTimer;
            public ushort electrifiedTime;
            public ushort freezeTimer;
            public int sourceId;
            public uint frameGooped;

            // native-only values the rules read
            public int baseIndex;
            public int updateBin;
            public int neighborsInt;
            public int neighborsNoDiagonals;
            public int hasBeenFrozen;
            public uint elecTriggerSemaphore;
            public float remainingLifespan;
            public float remainingFireTimer;
            public float remainingFreezeTimer;
            public float remainingElecTimer;
            public float remainingElectrifiedTime;
            public float remainingTimeTilSelfIgnition;
            public float totalOnFireTime;
            public float totalFrozenTime;
            public bool unfrozeLastFrame;
            public bool hasPlayedFireOutro;
            public bool friendlySource;
            public bool hasFireIntro;
            public bool isOnFire;
            public bool isElectrified;
            public bool isFrozen;
            public bool eternal;
            public bool selfIgnites;
            public bool lifespanOverridden;
        }

        internal static readonly IntVector2EqualityComparer GoopCellComparer = new IntVector2EqualityComparer();
        private static bool goopNativeAdapterReady;
        private long goopNativeInstalls, goopNativeInstallCells;
        // #254: host-side native entry counts for the four per-cell classes, plus the AddGoopPoints
        // invocation count (the ④ class publishes per cell, so its call count is exclusion evidence,
        // not a target count).  They are incremented by the capture hooks in EtgMultiplayerGoop.cs.
        private long goopNativeCellAdds, goopNativeCellRemoves, goopNativeCellIgnites,
            goopNativeCellForceClears, goopNativeCellAddPointsCalls;
        private long goopNativeReads, goopNativeRestores, goopNativeRestoreFails;
        private long goopNativeBlockCells, goopNativeBlockExtras;
        // R2 (plan §3.2): cells removed by the sliceable sweep API (the legacy per-batch
        // authoritative scan reports its removals through goopNativeBlockExtras).
        private long goopNativeSweepRemoves;
        // Round 2: replay ageing (cells whose residual life a replayed op corrected) and the ops/skips
        // that bounded it.
        private sealed class GoopReplayAgedCellCountCore
        {
            private long replayAgedCellTotal;
            internal long Count { get { return replayAgedCellTotal; } }
            internal void AddCells(int cells) { replayAgedCellTotal += cells; }
        }

        private readonly GoopReplayAgedCellCountCore goopReplayAgedCellCount = new GoopReplayAgedCellCountCore();
        private long goopReplayAgedCells { get { return goopReplayAgedCellCount.Count; } }
        private long goopReplayAgedOps;
        private long goopNativeAgeBoxSkips;
        private const int GoopNativeAgeBoxCap = 4096;
        private float goopNativeInstallMsPeak;
        private double goopNativeInstallMsTotal;
        private bool goopNativeInstalling;
        private long goopNativeEffectsDuringInstall;
        private long goopNativeIgnitions, goopNativeIgnitionsDuringInstall;

        internal struct GoopNativeAddRefresh
        {
            public float remainingLifespan;
            public bool lifespanOverridden, hasPlayedFireOutro;
            public int hasBeenFrozen, sourceId;

            public bool SameAs(ref GoopNativeAddRefresh other)
            {
                return remainingLifespan == other.remainingLifespan && lifespanOverridden == other.lifespanOverridden
                    && hasPlayedFireOutro == other.hasPlayedFireOutro && hasBeenFrozen == other.hasBeenFrozen
                    && sourceId == other.sourceId;
            }
        }

        private static bool GoopReadAddRefresh(DeadlyDeadlyGoopManager.GoopPositionData data,
            out GoopNativeAddRefresh record)
        {
            record = default(GoopNativeAddRefresh);
            if (data == null || !goopNativeAdapterReady) return false;
            record.remainingLifespan = data.remainingLifespan;
            record.lifespanOverridden = data.lifespanOverridden;
            record.hasPlayedFireOutro = data.HasPlayedFireOutro;
            record.hasBeenFrozen = data.hasBeenFrozen;
            record.sourceId = data.lastSourceID;
            return true;
        }

        private static Dictionary<IntVector2, DeadlyDeadlyGoopManager.GoopPositionData> GoopNativeCells(
            DeadlyDeadlyGoopManager manager)
        {
            return goopNativeAdapterReady && manager != null ? manager.m_goopedCells : null;
        }

        internal static DeadlyDeadlyGoopManager.GoopPositionData GoopNativeCellData(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            var map = GoopNativeCells(manager);
            DeadlyDeadlyGoopManager.GoopPositionData data;
            return map != null && map.TryGetValue(cell, out data) ? data : null;
        }

        private bool GoopNativeTryRead(DeadlyDeadlyGoopManager manager, IntVector2 cell, out GoopNativeCell record)
        {
            record = new GoopNativeCell();
            var cells = GoopNativeCells(manager);
            DeadlyDeadlyGoopManager.GoopPositionData data;
            if (cells == null || !cells.TryGetValue(cell, out data) || data == null) return false;
            record.occupied = true;
            // R2 (plan §4.4): definitionName/definitionFingerprint had no reader on any path
            // (the wire projection uses definitionIndex; the adapter write uses the flags and
            // timers below), so the per-cell name copy and fingerprint are gone.
            record.baseIndex = data.baseIndex;
            record.updateBin = data.GoopUpdateBin;
            record.isOnFire = data.IsOnFire;
            record.isElectrified = data.IsElectrified;
            record.isFrozen = data.IsFrozen;
            record.eternal = data.eternal;
            record.selfIgnites = data.selfIgnites;
            record.lifespanOverridden = data.lifespanOverridden;
            record.unfrozeLastFrame = data.unfrozeLastFrame;
            record.hasPlayedFireOutro = data.HasPlayedFireOutro;
            record.hasBeenFrozen = data.hasBeenFrozen;
            record.remainingLifespan = data.remainingLifespan;
            record.remainingFireTimer = data.remainingFireTimer;
            record.remainingFreezeTimer = data.remainingFreezeTimer;
            record.remainingElecTimer = data.remainingElecTimer;
            record.remainingElectrifiedTime = data.remainingElectrifiedTime;
            record.remainingTimeTilSelfIgnition = data.remainingTimeTilSelfIgnition;
            record.totalOnFireTime = data.totalOnFireTime;
            record.totalFrozenTime = data.totalFrozenTime;
            record.elecTriggerSemaphore = data.elecTriggerSemaphore;
            record.sourceId = data.lastSourceID;
            record.frameGooped = unchecked((uint)data.frameGooped);
            record.neighborsInt = data.NeighborsAsInt;
            record.neighborsNoDiagonals = data.NeighborsAsIntFuckDiagonals;
            record.hasFireIntro = data.HasPlayedFireIntro;
            goopNativeReads++;
            return true;
        }

        private struct GoopNativeLightCell
        {
            public bool occupied;
            public bool isOnFire;
            public bool isElectrified;
            public bool isFrozen;
            public bool eternal;
            public bool selfIgnites;
            public bool hasFireIntro;
            public bool hasPlayedFireOutro;
            public bool friendlySource;
            public bool lifespanOverridden;
            public float remainingLifespan;
            public float remainingFireTimer;
            public float remainingElectrifiedTime;
            public float remainingFreezeTimer;
            public float remainingTimeTilSelfIgnition;
            public float totalOnFireTime;
            public int sourceId;
            public uint frameGooped;
            public int hasBeenFrozen;
            public bool unfrozeLastFrame;
        }

        private bool GoopNativeTryReadLight(DeadlyDeadlyGoopManager manager, IntVector2 cell,
            out GoopNativeLightCell record)
        {
            return GoopNativeTryReadLight(GoopNativeCells(manager), cell, out record);
        }

        // R3 (plan §4.4 ③): the cut already holds the manager's map for the whole batch, so the
        // per-cell light read takes it instead of fetching the field again on every cell.
        private bool GoopNativeTryReadLight(Dictionary<IntVector2, DeadlyDeadlyGoopManager.GoopPositionData> cells,
            IntVector2 cell, out GoopNativeLightCell record)
        {
            record = new GoopNativeLightCell();
            DeadlyDeadlyGoopManager.GoopPositionData data;
            if (cells == null || !cells.TryGetValue(cell, out data) || data == null) return false;
            record.occupied = true;
            record.isOnFire = data.IsOnFire;
            record.isElectrified = data.IsElectrified;
            record.isFrozen = data.IsFrozen;
            record.eternal = data.eternal;
            record.selfIgnites = data.selfIgnites;
            record.hasFireIntro = data.HasPlayedFireIntro;
            record.lifespanOverridden = data.lifespanOverridden;
            record.hasPlayedFireOutro = data.HasPlayedFireOutro;
            record.remainingLifespan = data.remainingLifespan;
            record.remainingFireTimer = data.remainingFireTimer;
            record.remainingElectrifiedTime = data.remainingElectrifiedTime;
            record.remainingFreezeTimer = data.remainingFreezeTimer;
            record.sourceId = data.lastSourceID;
            record.remainingTimeTilSelfIgnition = data.remainingTimeTilSelfIgnition;
            record.frameGooped = unchecked((uint)data.frameGooped);
            record.totalOnFireTime = data.totalOnFireTime;
            record.hasBeenFrozen = data.hasBeenFrozen;
            record.unfrozeLastFrame = data.unfrozeLastFrame;
            goopNativeReads++;
            return true;
        }

        private GoopCellRecord GoopNativeLightToWire(GoopNativeLightCell cell, ushort definitionIndex)
        {
            GoopCellRecord wire = new GoopCellRecord();
            wire.definitionIndex = (byte)(definitionIndex > 255 ? 255 : definitionIndex);
            byte flags = 0;
            if (cell.isOnFire) flags |= GoopCellFlags.OnFire;
            if (cell.isElectrified) flags |= GoopCellFlags.Electrified;
            if (cell.isFrozen) flags |= GoopCellFlags.Frozen;
            if (cell.eternal) flags |= GoopCellFlags.Eternal;
            if (cell.selfIgnites) flags |= GoopCellFlags.SelfIgnites;
            if (cell.hasFireIntro) flags |= GoopCellFlags.HasFireIntro;
            if (cell.lifespanOverridden) flags |= GoopCellFlags.LifespanOverridden;
            wire.stateFlags = flags;
            wire.strength = 255;
            wire.remainingLife = QuantizeSeconds(cell.remainingLifespan, cell.isElectrified);
            wire.fireTimer = QuantizeSeconds(cell.remainingFireTimer);
            wire.electrifiedTime = QuantizeSeconds(cell.remainingElectrifiedTime, cell.isElectrified);
            wire.freezeTimer = QuantizeSeconds(cell.remainingFreezeTimer, cell.isFrozen);
            wire.selfIgnitionTimer = QuantizeSeconds(cell.remainingTimeTilSelfIgnition);
            wire.totalOnFireTime = cell.totalOnFireTime;
            wire.hasPlayedFireOutro = cell.hasPlayedFireOutro;
            wire.friendlySource = cell.friendlySource;
            wire.sourceId = cell.sourceId;
            wire.frameGooped = cell.frameGooped;
            return wire;
        }

        // The wire projection of a native cell: quantized timers so two roles can
        // compare on the same host tick instead of on float wall-clock values.
        private GoopCellRecord GoopNativeToWire(GoopNativeCell cell, ushort definitionIndex)
        {
            GoopCellRecord wire = new GoopCellRecord();
            wire.definitionIndex = (byte)(definitionIndex > 255 ? 255 : definitionIndex);
            byte flags = 0;
            if (cell.isOnFire) flags |= GoopCellFlags.OnFire;
            if (cell.isElectrified) flags |= GoopCellFlags.Electrified;
            if (cell.isFrozen) flags |= GoopCellFlags.Frozen;
            if (cell.eternal) flags |= GoopCellFlags.Eternal;
            if (cell.selfIgnites) flags |= GoopCellFlags.SelfIgnites;
            if (cell.hasFireIntro) flags |= GoopCellFlags.HasFireIntro;
            if (cell.lifespanOverridden) flags |= GoopCellFlags.LifespanOverridden;
            wire.stateFlags = flags;
            wire.strength = 255;
            wire.remainingLife = QuantizeSeconds(cell.remainingLifespan, cell.isElectrified);
            wire.fireTimer = QuantizeSeconds(cell.remainingFireTimer);
            wire.electrifiedTime = QuantizeSeconds(cell.remainingElectrifiedTime, cell.isElectrified);
            wire.freezeTimer = QuantizeSeconds(cell.remainingFreezeTimer, cell.isFrozen);
            wire.selfIgnitionTimer = QuantizeSeconds(cell.remainingTimeTilSelfIgnition);
            wire.totalOnFireTime = cell.totalOnFireTime;
            wire.hasPlayedFireOutro = cell.hasPlayedFireOutro;
            wire.friendlySource = cell.friendlySource;
            wire.sourceId = cell.sourceId;
            wire.frameGooped = cell.frameGooped;
            return wire;
        }

        private static ushort QuantizeSeconds(float seconds, bool keepLiveTick = false)
        {
            if (seconds == float.MaxValue) return ushort.MaxValue;
            if (!(seconds > 0f)) return 0;
            double ticks = (double)seconds * GoopWire.TicksPerSecond;
            // A positive charge shorter than one tick must still be visible
            // on its own pin tick. One elapsed tick consumes it normally.
            if (keepLiveTick && ticks < 1.0) return 1;
            // 0xffff exclusively means eternity on all five countdowns.
            return ticks >= ushort.MaxValue ? (ushort)(ushort.MaxValue - 1) : (ushort)ticks;
        }

        // Controlled rebuild: the native entry creates the occupancy (and with it the
        // neighbor masks, dirty bins and mesh path) with splashes/sounds suppressed,
        // then the residual state is written as values.  Nothing here calls ignite,
        // freeze or electrify, so no damage, sound or spawn can happen twice.
        // One cell through the batch path: same add/sweep/write order, so the spike
        // and the baseline install exercise the same native sequence.
        private bool GoopNativeRestore(DeadlyDeadlyGoopManager manager, IntVector2 cell,
            GoopNativeCell record, float radiusFraction, int sourceId, int sourceFrameCount)
        {
            if (!goopNativeAdapterReady || manager == null || !record.occupied)
            {
                goopNativeRestoreFails++;
                return false;
            }
            List<IntVector2> cells = new List<IntVector2>();
            cells.Add(cell);
            List<GoopNativeCell> records = new List<GoopNativeCell>();
            records.Add(record);
            int restored = GoopNativeRestoreBatch(manager, cells, records, sourceId, sourceFrameCount);
            if (restored == 1) goopNativeRestores++;
            return restored == 1;
        }

        // A rebuild writes the values the rules read.  Occupancy itself, the neighbor
        // masks and the update bin belong to the native entry that created the cell;
        // overwriting them with a snapshot would freeze a cache the native path is
        // responsible for keeping consistent.
        // A cell whose fire is already running must not be re-ignited by the native
        // update: measured in the T06 rebuild (fireT 0.038 -> 1.019 at one cell), the
        // update replays the fire intro whenever IsOnFire is set while
        // HasPlayedFireIntro is false, which resets the residual timer to the
        // definition's full duration.  Restoring a running status therefore keeps the
        // intro marked as played; a cell that was *not* burning keeps it false so the
        // real intro still plays once.
        private void GoopNativeWrite(DeadlyDeadlyGoopManager.GoopPositionData data, GoopNativeCell record,
            DeadlyDeadlyGoopManager manager, IntVector2 cell, bool authoritative, float elapsed = -1f)
        {
            GoopDefinition def = manager.goopDefinition;
            // The record is a value copy. Keep the original oil cap and state
            // for host-tick comparisons, even when delivery crossed its fade.
            float originalLife = record.remainingLifespan;
            bool originallyLit = record.isOnFire;
            if (authoritative && clientGoopBaselineId != 0u)
            {
                if (elapsed < 0f) elapsed = GoopBaselineElapsed(BraveTime.ScaledTimeSinceStartup);
                float fadePeriod = SanitizeGoopFadePeriod(def);
                record.remainingLifespan = GoopAgeCountdown(originalLife, elapsed,
                    record.isFrozen, record.remainingFreezeTimer, fadePeriod,
                    record.isElectrified ? record.remainingElectrifiedTime : 0f);
                record.remainingFireTimer = GoopAgeCountdown(record.remainingFireTimer, elapsed);
                record.remainingElectrifiedTime = GoopAgeCountdown(record.remainingElectrifiedTime, elapsed);
                record.remainingFreezeTimer = GoopAgeCountdown(record.remainingFreezeTimer, elapsed);
                record.remainingTimeTilSelfIgnition = GoopAgeCountdown(record.remainingTimeTilSelfIgnition, elapsed);
                // Apply only measured age: a cold receiver can legitimately
                // install even the last few ticks of a charge.
                record.isElectrified &= record.remainingElectrifiedTime > 0f;
                if (record.isFrozen && record.remainingFreezeTimer <= 0f)
                {
                    // The timer starts the fade; the cell and its neighbors still
                    // read IsFrozen for color until the finite life runs out.
                    if (record.remainingLifespan == float.MaxValue) record.isFrozen = false;
                    record.hasBeenFrozen = 1;
                }
                // FireTimer is VFX, not a burn deadline. A zero self-ignition
                // timer is due on the next native update, unless terrain expired.
                if (record.remainingLifespan <= 0f || record.remainingLifespan < fadePeriod)
                {
                    record.isOnFire = record.hasFireIntro = record.hasPlayedFireOutro = false;
                    record.isElectrified = false;
                    record.remainingFireTimer = record.remainingElectrifiedTime = 0f;
                    if (record.remainingLifespan <= 0f)
                    {
                        record.isFrozen = false;
                        record.remainingFreezeTimer = 0f;
                        record.selfIgnites = false;
                        record.remainingTimeTilSelfIgnition = 0f;
                    }
                }
            }
            bool wasElectrified = data.IsElectrified;
            data.IsOnFire = record.isOnFire;
            data.IsElectrified = record.isElectrified;
            if (!record.isElectrified || !wasElectrified)
                data.remainingElecTimer = 0f;
            data.IsFrozen = record.isFrozen;
            data.eternal = record.eternal;
            data.selfIgnites = record.selfIgnites;
            data.lifespanOverridden = record.lifespanOverridden;
            data.HasPlayedFireIntro = record.isOnFire || record.hasFireIntro;
            data.HasPlayedFireOutro = record.hasPlayedFireOutro;
            data.unfrozeLastFrame = false;
            data.hasBeenFrozen = record.hasBeenFrozen;
            data.remainingLifespan = record.remainingLifespan;
            data.remainingFireTimer = record.remainingFireTimer;
            data.remainingFreezeTimer = record.remainingFreezeTimer;
            data.remainingElectrifiedTime = record.remainingElectrifiedTime;
            data.remainingTimeTilSelfIgnition = record.remainingTimeTilSelfIgnition;
            data.totalOnFireTime = record.totalOnFireTime;
            data.totalFrozenTime = record.totalFrozenTime;
            data.elecTriggerSemaphore = record.elecTriggerSemaphore;
            data.lastSourceID = record.sourceId;
            // Native replacement compares against this process's frame. Cross-peer
            // ordering belongs to the published op cut and per-cell creation ids.
            data.frameGooped = authoritative ? Time.frameCount : unchecked((int)record.frameGooped);

            if (data.IsFrozen && data.remainingFreezeTimer > 0f)
            {
                data.IsOnFire = false;
                data.remainingFireTimer = 0f;
            }
            if (IsFiniteGoopCell(data))
            {
                float fade = SanitizeGoopFadePeriod(def);
                if (data.IsOnFire && data.remainingLifespan < fade)
                {
                    data.IsOnFire = false;
                    data.remainingFireTimer = 0f;
                }
                else if (data.IsOnFire && data.remainingLifespan > fade + 1f)
                {
                    data.HasPlayedFireOutro = false;
                }
                // Fade clears the fire bit, not an oil cell's finite expiry.
                // Preserve the cap at snapshot time even for an unlit override.
                if (authoritative && clientGoopBaselineId != 0u && (originallyLit || data.lifespanOverridden)
                    && !def.usesLifespan && def.ignitionChangesLifetime)
                {
                    if (goopState.Capture.RestoredBurnId != clientGoopBaselineId)
                    {
                        goopState.goopRestoredBurns.Clear();
                        goopState.Capture.RestoreBurns(clientGoopBaselineId);
                    }
                    goopState.goopRestoredBurns[cell] = GoopTransformTiming.Burn.FromLife(manager, 0UL,
                        clientGoopBaselineSnapshotTick, originalLife, originallyLit);
                }
            }
        }

        // Measured in the T06 spike: one AddGoopedPosition call occupies a whole
        // disc of native cells around the position (13 cells inside a 5x5 window for
        // every radius fraction tried), so a per-cell add is not exact and the
        // fraction is visual-only.  A faithful rebuild is therefore:
        //   add every wanted cell (each add may cover extra neighbours), then remove
        //   every cell inside the restored scope that the host does not have, then
        //   write the per-cell values.
        // The scope matters: a room-scoped baseline must never delete cells of other
        // rooms, so the sweep is limited to the chunks the restored cells live in.
        // (A chunk that is empty on the host but occupied locally is not swept in
        // this revision, because the transport only carries chunks that have cells;
        // recorded as a gap for the R4-G04 clean-floor case.)
        private long GoopNativeChunkKey(int chunkX, int chunkY)
        {
            return ((long)chunkX << 32) ^ (uint)chunkY;
        }

        // `authoritative` = a full floor snapshot: everything the receiver holds that the
        // snapshot does not is stale, including chunks the snapshot has no cell in (the
        // transport cannot list an empty chunk, so a scoped sweep would leave those
        // behind - recorded as a gap before this flag existed).
        private int GoopNativeRestoreBatch(DeadlyDeadlyGoopManager manager, List<IntVector2> cells,
            List<GoopNativeCell> records, int sourceId, int sourceFrameCount)
        {
            return GoopNativeRestoreBatch(manager, cells, records, false, sourceId, sourceFrameCount, null, true);
        }

        private int GoopNativeRestoreBatch(DeadlyDeadlyGoopManager manager, List<IntVector2> cells,
            List<GoopNativeCell> records, bool authoritative, int sourceId, int sourceFrameCount)
        {
            return GoopNativeRestoreBatch(manager, cells, records, authoritative, sourceId, sourceFrameCount, null, true);
        }

        // `keep` = the cells a *whole* snapshot install will write, across all of its
        // slices.  A slice is authoritative for the snapshot, but only the union of every
        // slice is: without a keep-set, the sweep of slice 2 removes exactly what slice 1
        // just wrote (measured in the T06 baseline check: 387 cells installed, 381 removed
        // as "extras" by the following slices, leaving a handful of cells that then decayed
        // - the product counted 387 while the room's native map held almost nothing).
        private int GoopNativeRestoreBatch(DeadlyDeadlyGoopManager manager, List<IntVector2> cells,
            List<GoopNativeCell> records, bool authoritative, int sourceId, int sourceFrameCount,
            HashSet<IntVector2> keep)
        {
            return GoopNativeRestoreBatch(manager, cells, records, authoritative, sourceId, sourceFrameCount,
                keep, true);
        }

        private int GoopNativeRestoreBatch(DeadlyDeadlyGoopManager manager, List<IntVector2> cells,
            List<GoopNativeCell> records, bool authoritative, int sourceId, int sourceFrameCount,
            HashSet<IntVector2> keep, bool sweepExtras)
        {
            if (!goopNativeAdapterReady || manager == null) return 0;
            if (cells == null || records == null || cells.Count != records.Count) return 0;
            Dictionary<IntVector2, GoopNativeCell> wanted =
                new Dictionary<IntVector2, GoopNativeCell>(GoopCellComparer);
            HashSet<long> scopeChunks = sweepExtras ? new HashSet<long>() : null;
            for (int i = 0; i < cells.Count; i++)
            {
                wanted[cells[i]] = records[i];
                if (sweepExtras) scopeChunks.Add(GoopNativeChunkKey(cells[i].x >> 4, cells[i].y >> 4));
            }
            return GoopNativeRestoreBatch(manager, wanted, authoritative, sourceId, sourceFrameCount,
                null, keep, scopeChunks);
        }

        private int GoopNativeRestoreBatch(DeadlyDeadlyGoopManager manager,
            Dictionary<IntVector2, GoopNativeCell> wanted, bool authoritative, int sourceId, int sourceFrameCount,
            Dictionary<IntVector2, float> claim, HashSet<IntVector2> keep = null, HashSet<long> scopeChunks = null)
        {
            if (!goopNativeAdapterReady || manager == null) return 0;
            float started = Time.realtimeSinceStartup;
            goopNativeInstalling = true;
            int restored = 0;
            try
            {
                foreach (KeyValuePair<IntVector2, GoopNativeCell> pair in wanted)
                {
                    // The manifest leaves managers with other wanted cells
                    // intact. Native Add rejects an old eternal/newer owner,
                    // so vacate just this conflicting cell before restoring it.
                    DeadlyDeadlyGoopManager old;
                    if (claim != null && DeadlyDeadlyGoopManager.allGoopPositionMap.TryGetValue(pair.Key, out old)
                        && old != manager)
                    {
                        HashSet<IntVector2> other;
                        if (goopBaselineKeep.TryGetValue(old, out other) && other.Contains(pair.Key)) continue;
                        if (!GoopNativeRemoveCell(old, pair.Key)) continue;
                    }
                    manager.AddGoopedPosition(pair.Key, 1f, true, sourceId, sourceFrameCount);
                    goopNativeBlockCells++;
                }
                // Only the legacy path sweeps here. Full baselines retain
                // their frame-budgeted post-write sweep of unrelated extras.
                var map = manager.m_goopedCells;
                if (map != null && scopeChunks != null)
                {
                    List<IntVector2> extras = new List<IntVector2>();
                    foreach (IntVector2 cell in map.Keys)
                    {
                        if (wanted.ContainsKey(cell)) continue;
                        // A cell another slice of this same install will write is not
                        // an extra: the keep-set is the whole snapshot's cell set.
                        if (keep != null && keep.Contains(cell)) continue;
                        if (!authoritative && !scopeChunks.Contains(GoopNativeChunkKey(cell.x >> 4, cell.y >> 4)))
                            continue;
                        extras.Add(cell);
                    }
                    for (int i = 0; i < extras.Count; i++)
                    {
                        manager.RemoveGoopedPosition(extras[i]);
                        TrackFriendlyGoopCellRemove(manager, extras[i]);
                        goopNativeBlockExtras++;
                    }
                }
                // Use one scaled sample for both the native age and the claim deadline.
                float writeAt = claim == null ? 0f : BraveTime.ScaledTimeSinceStartup;
                float elapsed = claim == null ? -1f : GoopBaselineElapsed(writeAt);
                float fade = claim == null ? 0f : SanitizeGoopFadePeriod(manager.goopDefinition);
                foreach (KeyValuePair<IntVector2, GoopNativeCell> pair in wanted)
                {
                    DeadlyDeadlyGoopManager.GoopPositionData data;
                    if (map == null || !map.TryGetValue(pair.Key, out data) || data == null) continue;
                    DeadlyDeadlyGoopManager owner;
                    if (claim != null && (!DeadlyDeadlyGoopManager.allGoopPositionMap.TryGetValue(pair.Key, out owner)
                        || owner != manager)) continue;
                    GoopNativeCell record = pair.Value;
                    GoopNativeWrite(data, record, manager, pair.Key, authoritative, elapsed);
                    SetFriendlyGoopCell(manager, pair.Key, record.friendlySource);
                    MarkGoopCellDirty(manager, pair.Key);
                    if (claim != null)
                    {
                        claim[pair.Key] = GoopBaselineClaimDeadline(writeAt,
                            record.remainingLifespan, elapsed, record.isFrozen, record.remainingFreezeTimer,
                            fade, record.isElectrified ? record.remainingElectrifiedTime : 0f);
                    }
                    restored++;
                }
                goopNativeInstalls++;
                goopNativeInstallCells += restored;
                return restored;
            }
            catch (Exception exception)
            {
                goopNativeRestoreFails++;
                LogBoth("Goop native batch restore failed: " + exception.Message);
                return restored;
            }
            finally
            {
                goopNativeInstalling = false;
                float elapsed = (Time.realtimeSinceStartup - started) * 1000f;
                goopNativeInstallMsTotal += elapsed;
                if (elapsed > goopNativeInstallMsPeak) goopNativeInstallMsPeak = elapsed;
            }
        }

        // R2 (plan §3.2): the sweepable half of the old per-batch authoritative scan.  The
        // caller collects a manager's keys once, then removes the cells its claim does not hold
        // at its own pace.  The terminal map equals the legacy union-of-batches sweep.
        private int GoopNativeCollectCells(DeadlyDeadlyGoopManager manager, List<IntVector2> target)
        {
            var map = GoopNativeCells(manager);
            if (map == null) return 0;
            if (target == null) return map.Count;
            target.AddRange(map.Keys);
            return target.Count;
        }

        // Both sweep stages must pass the client write gate. The replay guard alone
        // only suppresses capture; it does not authorize a native removal.
        private bool GoopNativeRemoveCell(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            var map = GoopNativeCells(manager);
            if (map == null || !map.ContainsKey(cell)) return false;
            bool previousApplying = goopState.applyingNetworkGoop;
            bool previousInstalling = goopNativeInstalling;
            goopNativeInstalling = true;
            goopState.Capture.EnterReplay();
            goopState.goopCellReplayGuard++;
            try { manager.RemoveGoopedPosition(cell); }
            finally
            {
                if (goopState.goopCellReplayGuard > 0) goopState.goopCellReplayGuard--;
                goopNativeInstalling = previousInstalling;
                goopState.Capture.ExitReplay(previousApplying);
            }
            map = GoopNativeCells(manager);
            if (map == null || map.ContainsKey(cell)) return false;
            TrackFriendlyGoopCellRemove(manager, cell);
            goopNativeSweepRemoves++;
            return true;
        }


        // ---- #254: per-cell replay and pre-state reads ---------------------------------------------

        // Pre-state of one native cell, for the capture side's transition/nesting decisions.  False
        // means the adapter cannot read the map at all (unsupported); the caller publishes
        // conservatively then instead of silently dropping the event.
        internal bool GoopNativeCellState(DeadlyDeadlyGoopManager manager, IntVector2 cell,
            out bool exists, out bool onFire)
        {
            exists = false;
            onFire = false;
            var map = GoopNativeCells(manager);
            if (map == null) return false;
            DeadlyDeadlyGoopManager.GoopPositionData data;
            exists = map.TryGetValue(cell, out data) && data != null;
            onFire = exists && data.IsOnFire;
            return true;
        }

        internal bool GoopNativeCellExists(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            bool exists, onFire;
            return GoopNativeCellState(manager, cell, out exists, out onFire) && exists;
        }

        // The four replay entries.  Each calls the *same* native method the host called, so the
        // receiver's state is produced by the original code rather than a second implementation.
        internal bool GoopReplayCellAdd(DeadlyDeadlyGoopManager manager, IntVector2 cell, float fraction,
            bool suppressSplashes = false, int sourceId = GoopWire.SourceCauseNone)
        {
            if (!goopNativeAdapterReady || manager == null) return false;
            manager.AddGoopedPosition(cell, fraction, suppressSplashes, sourceId, GoopWire.SourceFrameCountCurrent);
            // Native SetDirty owns chunk plus neighbor invalidation. Do not scan or
            // rebuild the room's mesh here; loading is rejected before this replay.
            return true;
        }

        internal bool GoopReplayCellRemove(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            if (!goopNativeAdapterReady || manager == null) return false;
            if (!GoopNativeCellExists(manager, cell)) return true;
            manager.RemoveGoopedPosition(cell);
            return true;
        }

        internal bool GoopReplayCellIgnite(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            if (!goopNativeAdapterReady || manager == null) return false;
            // #1995: Native IgniteCell indexes m_goopedCells[cell] without ContainsKey.
            // If the cell is absent on the receiver (e.g., already decayed/cleared), treat it
            // as a benign no-op matching native IgniteGoopCircle rather than throwing
            // KeyNotFoundException and stalling the goop repair cut indefinitely.
            if (!GoopNativeCellExists(manager, cell))
                return true;
            manager.IgniteCell(cell);
            return true;
        }

        // The force-clear entry is static and carries its argument verbatim (the shipping conversion to
        // a manager-local cell happens inside it), so the replay passes the same IntVector2.
        internal bool GoopReplayCellForceClear(int x, int y)
        {
            if (!goopNativeAdapterReady) return false;
            DeadlyDeadlyGoopManager.ForceClearGoopsInCell(new IntVector2(x, y));
            return true;
        }

        private void MarkGoopCellDirty(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            manager.SetDirty(cell);
        }

        private void ClearGoopNativeCells(DeadlyDeadlyGoopManager manager)
        {
            // A reset also retires clocks for cells already removed by local decay.
            if (goopState.goopCellBurns.Count != 0)
            {
                var retired = new List<IntVector2>();
                foreach (var pair in goopState.goopCellBurns)
                    if (ReferenceEquals(pair.Value.manager, manager)) retired.Add(pair.Key);
                foreach (var cell in retired) goopState.goopCellBurns.Remove(cell);
            }
            var cells = GoopNativeCells(manager);
            if (cells == null || cells.Count == 0) return;
            List<IntVector2> keys = new List<IntVector2>(cells.Keys);
            goopState.goopCellReplayGuard++;
            try
            {
                for (int i = 0; i < keys.Count; i++)
                    manager.RemoveGoopedPosition(keys[i]);
            }
            finally { if (goopState.goopCellReplayGuard > 0) goopState.goopCellReplayGuard--; }
            friendlyGoopCells.Remove(manager);
        }

        // ---- replay ageing + the cell-set digest (2026-09-20, round 2) ----

        // A replayed op can only use its transported remainder for the expired sentinel: the native
        // entry starts every cell it creates at that cell's full lifespan.  A replay that arrives
        // `age` seconds late therefore leaves this end holding terrain the authority has already
        // spent - measured as the receiver sweeping ~25k cells as "extras" on the next snapshot
        // (`na=...:blk54870:ex25452`, all three clients alike) and as the four windows showing
        // visibly different amounts of green.  The initial life is deterministic on both ends (both
        // compute the same radial fraction), so `current - age` is the authority's own remainder for
        // that cell.  Only cells stamped in *this* frame are touched - exactly the set this apply
        // just created - so a cell a live op owns keeps its own life, and the scan is bounded by the
        // op's own box instead of the floor's whole cell map.
        internal int GoopNativeAgeCells(DeadlyDeadlyGoopManager manager, GoopOpWire op, float ageSeconds,
            float fullLifespan)
        {
            if (ageSeconds <= 0f) return 0;
            var map = GoopNativeCells(manager);
            if (map == null || map.Count == 0) return 0;
            float grid = DeadlyDeadlyGoopManager.GOOP_GRID_SIZE;
            if (grid <= 0f) return 0;
            int minX, maxX, minY, maxY;
            if (!GoopOpBox(op, grid, out minX, out maxX, out minY, out maxY)) return 0;
            long boxCells = (long)(maxX - minX + 1) * (maxY - minY + 1);
            if (boxCells > GoopNativeAgeBoxCap) { goopNativeAgeBoxSkips++; return 0; }
            int frame = Time.frameCount;
            int aged = 0;
            for (int x = minX; x <= maxX; x++)
            {
                for (int y = minY; y <= maxY; y++)
                {
                    IntVector2 cell = new IntVector2(x, y);
                    DeadlyDeadlyGoopManager.GoopPositionData data;
                    if (!map.TryGetValue(cell, out data) || data == null) continue;
                    if (goopState.Causality.HasNewerCreation(cell, op.opId)) continue;
                    if (data.frameGooped != frame) continue;
                    if (!GoopOpCoversCell(op, cell, grid)) continue;
                    if (!IsFiniteGoopCell(data)) continue;          // eternal/non-finite: nothing to age
                    float remaining = data.remainingLifespan;
                    // Never shorten a cell that is already at least as old as the authority's own
                    // remainder: the correction exists to remove the *excess* life a late replay hands
                    // out, so being unable to over-shorten makes it idempotent and safe against a
                    // cell another op in this same frame just refreshed.
                    if (remaining <= fullLifespan - ageSeconds) continue;
                    float next = remaining - ageSeconds;
                    if (next < 0f) next = 0f;
                    data.remainingLifespan = next;
                    float fade = SanitizeGoopFadePeriod(manager.goopDefinition);
                    if (data.IsOnFire && next <= fade)
                    {
                        data.IsOnFire = false;
                        data.remainingFireTimer = 0f;
                    }
                    MarkGoopCellDirty(manager, cell);
                    aged++;
                }
            }
            return aged;
        }

        // The box the native entry iterates for this shape, in grid units and rounded outward, so no
        // cell the call could have written is missed.  Removing shapes and the transformations have
        // no creation box of their own: they never stamp `frameGooped`, so they are not aged.
        private static bool GoopOpBox(GoopOpWire op, float grid, out int minX, out int maxX,
            out int minY, out int maxY)
        {
            minX = maxX = minY = maxY = 0;
            if (op.kind == GoopWire.OpAddCell)
            {
                // One cell: the record carries the m_goopedCells key in ax/ay (see the #254 wire
                // contract), so the aging scan is exactly that cell.
                minX = maxX = (int)op.ax;
                minY = maxY = (int)op.ay;
                return true;
            }
            if (op.kind == GoopWire.OpRect)
            {
                minX = Mathf.FloorToInt(Mathf.Min(op.ax, op.bx) / grid);
                maxX = Mathf.CeilToInt(Mathf.Max(op.ax, op.bx) / grid);
                minY = Mathf.FloorToInt(Mathf.Min(op.ay, op.by) / grid);
                maxY = Mathf.CeilToInt(Mathf.Max(op.ay, op.by) / grid);
                return true;
            }
            if (op.kind == GoopWire.OpLine)
            {
                float r = op.cx;
                minX = Mathf.FloorToInt((Mathf.Min(op.ax, op.bx) - r) / grid);
                maxX = Mathf.CeilToInt((Mathf.Max(op.ax, op.bx) + r) / grid) - 1;
                minY = Mathf.FloorToInt((Mathf.Min(op.ay, op.by) - r) / grid);
                maxY = Mathf.CeilToInt((Mathf.Max(op.ay, op.by) + r) / grid) - 1;
                return true;
            }
            if (op.kind == GoopWire.OpCircle || op.kind == GoopWire.OpRing)
            {
                float r = op.kind == GoopWire.OpRing ? op.by : op.bx;
                minX = Mathf.FloorToInt((op.ax - r) / grid);
                maxX = Mathf.CeilToInt((op.ax + r) / grid);
                minY = Mathf.FloorToInt((op.ay - r) / grid);
                maxY = Mathf.CeilToInt((op.ay + r) / grid);
                return true;
            }
            return false;
        }

        // #255: capture only the cell about to be written. The separate Harmony state
        // survives a native timer reset; a scan after a circle/line could not distinguish
        // that reset from a short existing timer, or follow an electric flood past yield.
        internal struct GoopTransformWrite
        {
            private GoopTransformTiming timing;
            private DeadlyDeadlyGoopManager.GoopPositionData data;
            private float priorLimit;
            private Owners owners;

            // Different effects can have different last writers at one coordinate.
            // The native cell identity prevents a replacement inheriting old owners.
            internal struct Owners
            {
                public DeadlyDeadlyGoopManager.GoopPositionData data;
                public ulong freeze, charge;
            }

            public static bool FreezePrefix(DeadlyDeadlyGoopManager __instance, IntVector2 __0,
                out GoopTransformWrite __state)
            {
                return Begin(__instance, __0, GoopWire.OpFreezeCircle, out __state);
            }

            public static bool IgnitePrefix(DeadlyDeadlyGoopManager __instance, IntVector2 __0,
                out GoopTransformWrite __state)
            {
                return Begin(__instance, __0, GoopWire.OpIgniteCircle, out __state);
            }

            public static bool ElectrifyPrefix(DeadlyDeadlyGoopManager __instance, IntVector2 __0,
                out GoopTransformWrite __state)
            {
                return Begin(__instance, __0, GoopWire.OpElectrifyCircle, out __state);
            }

            private static bool Begin(DeadlyDeadlyGoopManager manager, IntVector2 cell, byte kind,
                out GoopTransformWrite state)
            {
                state = default(GoopTransformWrite);
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null) return true;
                GoopTransformFlood flood = kind == GoopWire.OpElectrifyCircle ? plugin.goopState.goopTransformFlood : null;
                // Gate the visit before the missing-timer fast path: an eternal
                // operation has a lease but deliberately no countdown to clamp.
                if (flood != null && !flood.IsCurrent(plugin)) return false;
                GoopTransformTiming timing = flood == null ? plugin.goopState.Capture.TransformTiming : flood.timing;
                if (timing.manager == null || timing.kind != kind || !ReferenceEquals(manager, timing.manager)) return true;
                if (timing.generation != plugin.goopState.goopTransformGeneration || plugin.goopNativeInstalling) return false;
                var map = GoopNativeCells(manager);
                DeadlyDeadlyGoopManager.GoopPositionData data;
                if (map == null || !map.TryGetValue(cell, out data) || data == null) return true;
                if (flood != null)
                {
                    // Native tags the seed just before its first ElectrifyCell. A newer
                    // iterator can take ownership of a queued neighbor while we yield.
                    if (!flood.semaphore.HasValue) flood.semaphore = data.elecTriggerSemaphore;
                    else if (flood.semaphore.Value != data.elecTriggerSemaphore) return false;
                }
                if (plugin.goopState.Causality.HasNewerCreation(cell, timing.opId)) return false;
                // Mirror native rejection: an already charged but frozen/fading neighbor
                // must not have its timer changed by a call that wrote nothing.
                if (kind == GoopWire.OpElectrifyCircle && (!manager.goopDefinition.CanBeElectrified
                    || data.IsFrozen || data.remainingLifespan < manager.goopDefinition.fadePeriod)) return true;
                state.priorLimit = float.MaxValue;
                if (kind == GoopWire.OpIgniteCircle)
                {
                    GoopTransformTiming.Burn burn;
                    if (plugin.goopState.goopCellBurns.TryGetValue(cell, out burn))
                    {
                        if (burn.burnOpId >= timing.opId) return false;
                        // A snapshot can still show a longer life. Apply the owner's
                        // cap at this ignition, then charge its replay and queue age.
                        if (ReferenceEquals(burn.manager, manager))
                            state.priorLimit = burn.LifeAt(timing.opTick) - timing.opAge;
                    }
                }
                else
                {
                    if (!plugin.goopState.goopTransformOwners.TryGetValue(cell, out state.owners)
                        || !ReferenceEquals(state.owners.data, data)) state.owners = new Owners { data = data };
                    bool freeze = kind == GoopWire.OpFreezeCircle;
                    ulong previous = freeze ? state.owners.freeze : state.owners.charge;
                    if (previous > timing.opId) return false;
                    // A distinct, newer replay owns a fresh native reset. Preserve a
                    // shorter timer only for unknown provenance or a repeated visit.
                    if (previous == timing.opId || (previous == 0 && timing.preserveUnknown))
                    {
                        if (freeze && data.IsFrozen) state.priorLimit = data.remainingFreezeTimer;
                        if (!freeze && data.IsElectrified) state.priorLimit = data.remainingElectrifiedTime;
                    }
                }
                state.timing = timing;
                state.data = data;
                return true;
            }

            public static void Postfix(IntVector2 __0, GoopTransformWrite __state)
            {
                if (__state.data == null) return;
                GoopTransformTiming timing = __state.timing;
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null || timing.generation != plugin.goopState.goopTransformGeneration) return;
                var data = __state.data;
                float remaining = timing.Remaining();
                if (__state.priorLimit < remaining) remaining = Math.Max(0f, __state.priorLimit);
                if (timing.kind == GoopWire.OpFreezeCircle)
                {
                    if (!data.IsFrozen) return;
                    __state.owners.freeze = timing.opId;
                    plugin.goopState.goopTransformOwners[__0] = __state.owners;
                    if (data.remainingFreezeTimer <= remaining) return;
                    data.remainingFreezeTimer = remaining;
                    if (remaining <= 0f) data.IsFrozen = false;
                }
                else if (timing.kind == GoopWire.OpElectrifyCircle)
                {
                    if (!data.IsElectrified) return;
                    __state.owners.charge = timing.opId;
                    plugin.goopState.goopTransformOwners[__0] = __state.owners;
                    if (data.remainingElectrifiedTime <= remaining) return;
                    data.remainingElectrifiedTime = remaining;
                    if (remaining <= 0f)
                    {
                        data.IsElectrified = false;
                        data.remainingElecTimer = 0f;
                    }
                }
                else
                {
                    if (!data.IsOnFire || !data.lifespanOverridden) return;
                    // Save native's original minimum before clamping to the
                    // transport remainder, which may be zero on a delayed repair.
                    timing.RememberBurn(plugin, __0, data.remainingLifespan);
                    if (data.remainingLifespan <= remaining) return;
                    data.remainingLifespan = remaining;
                }
                plugin.MarkGoopCellDirty(timing.manager, __0);
                plugin.goopReplayAgedCellCount.AddCells(1);
                if (!timing.counted) plugin.goopState.goopFloodPool.CountAged(plugin, timing.opId);
            }
        }

        // Membership, mirroring the comparisons the native entries make (per-cell grid distance for
        // the round shapes, the point box for rect, the point-to-segment distance for line).
        // A cell this datagram created and that lies inside one of its ops is that op's own cell.
        private static bool GoopOpCoversCell(GoopOpWire op, IntVector2 cell, float grid)
        {
            if (op.kind == GoopWire.OpAddCell)
                return cell.x == (int)op.ax && cell.y == (int)op.ay;
            float x = (float)cell.x * grid, y = (float)cell.y * grid;
            if (op.kind == GoopWire.OpRect)
                return x >= Mathf.Min(op.ax, op.bx) && x <= Mathf.Max(op.ax, op.bx)
                    && y >= Mathf.Min(op.ay, op.by) && y <= Mathf.Max(op.ay, op.by);
            if (op.kind == GoopWire.OpLine)
            {
                float startX = op.ax / grid, startY = op.ay / grid;
                float segmentX = op.bx / grid - startX, segmentY = op.by / grid - startY;
                float lengthSquared = segmentX * segmentX + segmentY * segmentY;
                float progress = lengthSquared == 0f ? 0f : Mathf.Clamp01(
                    ((cell.x - startX) * segmentX + (cell.y - startY) * segmentY) / lengthSquared);
                float distanceX = cell.x - (startX + progress * segmentX);
                float distanceY = cell.y - (startY + progress * segmentY);
                float radius = op.cx / grid;
                return distanceX * distanceX + distanceY * distanceY < radius * radius;
            }
            float dx = (float)cell.x - op.ax / grid;
            float dy = (float)cell.y - op.ay / grid;
            float dist = Mathf.Sqrt(dx * dx + dy * dy);
            if (op.kind == GoopWire.OpRing) return dist >= op.bx / grid && dist <= op.by / grid;
            return op.kind == GoopWire.OpCircle && dist < op.bx / grid;
        }

        // The mechanical four-end comparison: per definition, how many cells this end really holds and
        // an order-independent digest of them.  The fixture's `goop=x/y` is a *local apply count*
        // (`window.goopOps = window.goopCells`), so it cannot see a desync at all; this number can, and
        // it compares as text across the four logs.  A cell whose remaining life is already inside the
        // fade tail is excluded, because the game itself stops treating it as goop there
        // (`IsPositionInGoop` reads `remainingLifespan > goopDefinition.fadePeriod`).
        private long goopDigestCells, goopDigestManagers;
        private uint goopDigestSum;
        // Round 3: the same pair over *every* occupied cell, fade tail included, so a four-end
        // comparison can separate "different terrain" from "same terrain at a different fade phase".
        private long goopDigestRawCells;
        private uint goopDigestRawSum;
        // #254 (plan MF5): the fire/electrified/frozen state of every occupied cell, hashed the same
        // way as the occupancy pair.  Two ends can hold the same cells while one of them is burning
        // where the other is not - exactly the divergence a per-cell ignition capture is meant to
        // remove - so the run table compares this pair next to the occupancy pair.
        private long goopDigestStateCells;
        private uint goopDigestStateSum;
        private int goopDigestSampleCount;
        private readonly StringBuilder goopDigestText = new StringBuilder(96);

        private string DescribeGoopCellDigest()
        {
            if (!goopNativeAdapterReady) return "-";
            goopDigestCells = 0; goopDigestManagers = 0; goopDigestSum = 0u; goopDigestSampleCount = 0;
            goopDigestRawCells = 0; goopDigestRawSum = 0u;
            goopDigestStateCells = 0; goopDigestStateSum = 0u;
            long burning = 0, electrified = 0, frozen = 0;
            goopDigestText.Length = 0;
            try
            {
                List<DeadlyDeadlyGoopManager> all = StaticReferenceManager.AllGoops;
                if (all == null) return "-";
                for (int i = 0; i < all.Count; i++)
                {
                    DeadlyDeadlyGoopManager manager = all[i];
                    if (manager == null || manager.goopDefinition == null) continue;
                    var map = GoopNativeCells(manager);
                    if (map == null || map.Count == 0) continue;
                    float fade = manager.goopDefinition.fadePeriod;
                    uint nameHash = GoopDigestNameHash(manager.goopDefinition.name);
                    long cells = 0, rawCells = 0, stateCells = 0;
                    uint sum = 0u, rawSum = 0u, stateSum = 0u;
                    foreach (var entry in map)
                    {
                        DeadlyDeadlyGoopManager.GoopPositionData data = entry.Value;
                        if (data == null) continue;
                        IntVector2 cell = entry.Key;
                        uint h = (uint)cell.x * 73856093u ^ (uint)cell.y * 19349663u ^ nameHash;
                        h *= 2246822519u; h ^= h >> 13; h *= 3266489917u; h ^= h >> 16;
                        // Round 3: the raw pair counts every occupied cell, so "does this end hold the
                        // same terrain" is answerable without the fade phase entering into it.  The
                        // filtered pair (life above the definition's fade period) is what the game
                        // itself calls goop (`IsPositionInGoop`), and the difference between the two is
                        // the fade tail - the earlier comparison could not tell "192 cells missing" from
                        // "192 cells further into their fade", which is exactly what the boss floor's
                        // 4077 vs 3885 plateau needed.
                        rawSum += h;
                        rawCells++;
                        byte stateBits = (byte)((data.IsOnFire ? 1 : 0)
                            | (data.IsElectrified ? 2 : 0) | (data.IsFrozen ? 4 : 0));
                        uint stateHash = h ^ ((uint)(stateBits * 2654435761u));
                        stateHash *= 2246822519u; stateHash ^= stateHash >> 13;
                        stateSum += stateHash;
                        stateCells++;
                        if ((stateBits & 1) != 0) burning++;
                        if ((stateBits & 2) != 0) electrified++;
                        if ((stateBits & 4) != 0) frozen++;
                        if (data.remainingLifespan <= fade) continue;
                        sum += h;
                        cells++;
                    }
                    goopDigestCells += cells;
                    goopDigestRawCells += rawCells;
                    goopDigestManagers++;
                    goopDigestSum += sum;
                    goopDigestRawSum += rawSum;
                    goopDigestStateCells += stateCells;
                    goopDigestStateSum += stateSum;
                    // The per-definition sample is bounded: at most four definitions, so one diag
                    // line always carries the attribution without growing with the floor.  The lifespan
                    // parameters ride along because the op-expiry arithmetic uses them (`lifespan +
                    // fadePeriod`), and whether the native cell life can exceed that bound is the
                    // question a replay sentinel turns on.
                    if (rawCells == 0 || goopDigestSampleCount >= 4) continue;
                    goopDigestSampleCount++;
                    if (goopDigestText.Length > 0) goopDigestText.Append(',');
                    GoopDefinition definition = manager.goopDefinition;
                    goopDigestText.Append(definition.name).Append('=')
                        .Append(cells).Append('/').Append(sum.ToString("X8"))
                        .Append('/').Append(rawCells).Append('/').Append(rawSum.ToString("X8"))
                        .Append("|L").Append(definition.lifespan.ToString("F1"))
                        .Append("/F").Append(definition.fadePeriod.ToString("F1"))
                        .Append("/R").Append(definition.lifespanRadialReduction.ToString("F1"))
                        .Append("/U").Append(definition.usesLifespan ? "1" : "0");
                }
            }
            catch (Exception exception)
            {
                return "err:" + exception.GetType().Name;
            }
            string sample = goopDigestText.Length == 0 ? "none" : goopDigestText.ToString();
            return goopDigestCells + "/" + goopDigestSum.ToString("X8")
                + "[raw" + goopDigestRawCells + "/" + goopDigestRawSum.ToString("X8")
                + " st" + goopDigestStateCells + "/" + goopDigestStateSum.ToString("X8")
                + " m" + goopDigestManagers + " fire=" + burning + " electric=" + electrified
                + " frozen=" + frozen + " " + sample + "]";
        }

        // Definition names are few and short; the digest runs once per diag line, so hashing the name
        // per definition (not per cell) is the whole cost.
        private static uint GoopDigestNameHash(string name)
        {
            uint hash = 2166136261u;
            if (name == null) return hash;
            for (int i = 0; i < name.Length; i++)
            {
                hash ^= (byte)(name[i] & 0xFF);
                hash *= 16777619u;
            }
            return hash;
        }


        // ---- #254 capture selftest (PREREG §7) ----------------------------------------------------

        // One injection per run on the host, and only when ETGM_GOOP_CAPTURE_SELFTEST=1.  It is the
        // positive control for the four capture classes: without it a natural count of 0 cannot be
        // told apart from a capture path that never ran.  Every sample is a real native call, so it
        // travels through the same hooks, journal and wire as any other goop change.
        // Returns true only when all four classes have injected at least once over the run (the caller
        // uses that to decide whether this run's positive control is satisfied or must keep retrying).
        // A class that already injected is not injected again: re-running ④ every attempt would open a
        // new cell each time, and ②/③ reuse the free cell ④ created (`goopCellSelfTestCell`) so they
        // retry against that same cell instead of a fresh one.
        private bool RunGoopCellCaptureSelfTest()
        {
            const string tag = " :injected";
            if (!goopNativeAdapterReady)
            {
                if (SelfTestAttemptShouldLog())
                    LogBoth("Goop capture selftest" + tag + "=0 (native adapter unsupported)");
                return false;
            }
            float grid = DeadlyDeadlyGoopManager.GOOP_GRID_SIZE;
            List<DeadlyDeadlyGoopManager> all = StaticReferenceManager.AllGoops;
            if (grid <= 0f || all == null)
            {
                if (SelfTestAttemptShouldLog())
                    LogBoth("Goop capture selftest" + tag + "=0 (no grid/managers)");
                return false;
            }
            DeadlyDeadlyGoopManager manager = null;
            IntVector2 corner = default(IntVector2);
            IntVector2 free = default(IntVector2);
            bool haveFree = false;
            for (int i = 0; i < all.Count && manager == null; i++)
            {
                DeadlyDeadlyGoopManager candidate = all[i];
                if (candidate == null || candidate.goopDefinition == null) continue;
                var map = GoopNativeCells(candidate);
                if (map == null || map.Count == 0) continue;
                bool first = true;
                IntVector2 min = default(IntVector2);
                foreach (IntVector2 cell in map.Keys)
                {
                    if (first || cell.x < min.x || (cell.x == min.x && cell.y < min.y))
                    { min = cell; first = false; }
                }
                manager = candidate;
                corner = min;
                IntVector2[] neighbours = new IntVector2[] {
                    new IntVector2(min.x + 1, min.y), new IntVector2(min.x - 1, min.y),
                    new IntVector2(min.x, min.y + 1), new IntVector2(min.x, min.y - 1) };
                for (int n = 0; n < neighbours.Length; n++)
                {
                    if (map.ContainsKey(neighbours[n])) continue;
                    free = neighbours[n];
                    haveFree = true;
                    break;
                }
            }
            if (manager == null)
            {
                if (SelfTestAttemptShouldLog())
                    LogBoth("Goop capture selftest" + tag + "=0 (no goop manager with cells)");
                return false;
            }
            if (goopState.goopCellSelfTestCellValid) free = goopState.goopCellSelfTestCell;
            // ④ AddGoopPoints: the beam's own entry, one point, a radius its bitmap turns into at least
            // the centre cell (RoundToInt(0.6) = 1).  Only while the class is missing; the cell it
            // creates is remembered so ②/③ retry against it instead of opening a new one.
            if (goopState.goopCellInjectedAdd == 0)
            {
                if (!haveFree)
                {
                    if (SelfTestAttemptShouldLog())
                        LogBoth("Goop capture selftest ④ FAIL :injNoFreeCell" + tag);
                }
                else
                {
                    List<Vector2> points = new List<Vector2>();
                    points.Add(new Vector2(free.x * grid, free.y * grid));
                    manager.AddGoopPoints(points, grid * 0.6f, Vector2.zero, 0f);
                    if (GoopNativeCellExists(manager, free))
                    {
                        goopState.goopCellInjectedAdd++;
                        goopState.goopCellInjected++;
                        goopState.goopCellSelfTestCell = free;
                        goopState.goopCellSelfTestCellValid = true;
                        LogBoth("Goop capture selftest ④ AddCell" + tag + " cell=" + free.x + "," + free.y);
                    }
                    else if (SelfTestAttemptShouldLog())
                        LogBoth("Goop capture selftest ④ FAIL :injAddMiss" + tag);
                }
            }
            // ① IgniteCell: an independent manager with an ignitable definition and the first cell
            // that is not already burning (the transition the capture de-duplicates on).  Only while
            // the class is missing; every attempt re-scans, so a later floor can still land it.
            if (goopState.goopCellInjectedIgnite == 0)
            {
                bool ignitable = false, ignited = false;
                for (int i = 0; i < all.Count && !ignited; i++)
                {
                    DeadlyDeadlyGoopManager candidate = all[i];
                    if (candidate == null || candidate.goopDefinition == null
                        || !candidate.goopDefinition.CanBeIgnited) continue;
                    var map = GoopNativeCells(candidate);
                    if (map == null || map.Count == 0) continue;
                    ignitable = true;
                    int scanned = 0;
                    foreach (var entry in map)
                    {
                        if (scanned >= 16) break;
                        scanned++;
                        IntVector2 cell = entry.Key;
                        DeadlyDeadlyGoopManager.GoopPositionData data = entry.Value;
                        if (data == null || data.IsOnFire) continue;
                        candidate.IgniteCell(cell);
                        bool exists, onFire;
                        GoopNativeCellState(candidate, cell, out exists, out onFire);
                        if (onFire)
                        {
                            goopState.goopCellInjectedIgnite++;
                            goopState.goopCellInjected++;
                            ignited = true;
                            LogBoth("Goop capture selftest ① IgniteCell" + tag + " cell=" + cell.x + "," + cell.y);
                        }
                        else if (SelfTestAttemptShouldLog())
                            LogBoth("Goop capture selftest ① FAIL :injNoIgnitableCell" + tag);
                        break;
                    }
                }
                if (!ignitable && SelfTestAttemptShouldLog())
                    LogBoth("Goop capture selftest ① FAIL :injNoIgnitable" + tag);
            }
            // ② RemoveGoopedPosition: the cell ④ created, reused across attempts (a no-op when ④ missed).
            if (goopState.goopCellInjectedRemove == 0)
            {
                if (goopState.goopCellSelfTestCellValid && GoopNativeCellExists(manager, free))
                {
                    manager.RemoveGoopedPosition(free);
                    if (!GoopNativeCellExists(manager, free))
                    {
                        goopState.goopCellInjectedRemove++;
                        goopState.goopCellInjected++;
                        LogBoth("Goop capture selftest ② RemoveCell" + tag + " cell=" + free.x + "," + free.y);
                    }
                    else if (SelfTestAttemptShouldLog())
                        LogBoth("Goop capture selftest ② FAIL :injRemoveSkipped" + tag);
                }
                else if (SelfTestAttemptShouldLog())
                    LogBoth("Goop capture selftest ② FAIL :injRemoveSkipped" + tag);
            }
            // ③ ForceClearGoopsInCell: once per run, called with the sample cell's key as its argument
            // (the op carries that argument verbatim and replays the same call).
            if (goopState.goopCellInjectedForceClear == 0)
            {
                IntVector2 target = goopState.goopCellSelfTestCellValid ? free : corner;
                DeadlyDeadlyGoopManager.ForceClearGoopsInCell(target);
                goopState.goopCellInjectedForceClear++;
                goopState.goopCellInjected++;
                LogBoth("Goop capture selftest ③ ForceClear" + tag + " cell=" + target.x + "," + target.y);
            }
            bool complete = goopState.goopCellInjectedAdd > 0 && goopState.goopCellInjectedRemove > 0
                && goopState.goopCellInjectedIgnite > 0 && goopState.goopCellInjectedForceClear > 0;
            if (complete)
                LogBoth("Goop capture selftest done" + tag + "=" + goopState.goopCellInjected
                    + " classes=" + (goopState.goopCellInjectedAdd > 0 ? 1 : 0) + (goopState.goopCellInjectedRemove > 0 ? 1 : 0)
                    + (goopState.goopCellInjectedIgnite > 0 ? 1 : 0) + (goopState.goopCellInjectedForceClear > 0 ? 1 : 0));
            return complete;
        }

        private string DescribeGoopNative()
        {
            return (goopNativeAdapterReady ? "na=ok:typed" : "na=n/a")
                + ":rd" + goopNativeReads + ":wr" + goopNativeRestores + ":wf" + goopNativeRestoreFails
                + ":ms" + goopNativeInstallMsPeak.ToString("F1") + ":eff" + goopNativeEffectsDuringInstall
                + ":blk" + goopNativeBlockCells + ":ex" + goopNativeBlockExtras
                + ":swr" + goopNativeSweepRemoves
                + ":ig" + goopNativeIgnitions + "/" + goopNativeIgnitionsDuringInstall
                // #254: the four per-cell native entry counts plus the AddGoopPoints invocation count
                // (④ publishes per cell, so its call count is exclusion evidence).
                + ":nca" + goopNativeCellAdds + ":ncr" + goopNativeCellRemoves
                + ":nci" + goopNativeCellIgnites + ":ncf" + goopNativeCellForceClears
                + ":ncp" + goopNativeCellAddPointsCalls;
        }
    }
}
