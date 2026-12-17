using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class ProjectileCaptureLedgerCore
    {
        private AIBulletBank inspectedBank;
        private ForgeHammerController bankHammer;
        private BossStatuesController bankStatue;
        private int plainRemoveFrame = -1;
        private bool birthGroupScanCapture, birthGroupLastCreateDeferred;
        private long birthGroupLateCaptures, birthGroupPrepareFailures;
        private uint projectileSequence;
        private long projectileSnapshotShapeRejected, projectileTombstoneSkips, projectileLateCreateAttempted;
        private int trapModuleShotDepth;
        private int trapModuleShotFrame = -1;
        private float trapBulletIndexNextScanAt;
        private long trapBulletIndexEntries, trapAuthorityLogSuppressed;

        internal void InspectBank(AIBulletBank bank)
        {
            if (inspectedBank != bank)
            {
                inspectedBank = bank;
                bankHammer = bank.GetComponent<ForgeHammerController>();
                bankStatue = bank.GetComponent<BossStatuesController>();
            }
        }

        internal bool HasHammer { get { return bankHammer != null; } }
        internal bool IsStatueBank(AIBulletBank bank) { return bankStatue != null && bankStatue.bulletBank == bank; }

        internal void ClearBank()
        {
            inspectedBank = null;
            bankHammer = null;
            bankStatue = null;
        }

        internal bool NeedsRemoveFlush(int frame) { return plainRemoveFrame != frame; }
        internal bool QueuePlainRemove(int frame, uint id, List<uint> pending)
        {
            plainRemoveFrame = frame;
            pending.Add(id);
            return pending.Count == 64;
        }

        internal void ResetRemoveBatch() { plainRemoveFrame = -1; }

        internal bool Scanning { get { return birthGroupScanCapture; } }
        internal bool CreationDeferred { get { return birthGroupLastCreateDeferred; } }
        internal long LateCaptures { get { return birthGroupLateCaptures; } }
        internal long PrepareFailures { get { return birthGroupPrepareFailures; } }
        internal void BeginScan() { birthGroupScanCapture = true; }
        internal void EndScan() { birthGroupScanCapture = false; }
        internal void BeginPrepare() { birthGroupLastCreateDeferred = false; }
        internal void DeferCreation() { birthGroupLastCreateDeferred = true; }
        internal void RecordLateCapture() { birthGroupLateCaptures++; }
        internal void RecordPrepareFailure() { birthGroupPrepareFailures++; }
        internal void ResetPrepareFailures() { birthGroupPrepareFailures = 0; }
        internal void ResetLateCaptures() { birthGroupLateCaptures = 0; }

        internal void ResetBirthFlags()
        {
            birthGroupScanCapture = false;
            birthGroupLastCreateDeferred = false;
        }

        // Birth packets and snapshots share one cursor across floor and diagnostic resets.
        internal uint Sequence { get { return projectileSequence; } }
        internal uint NextSequence() { return ++projectileSequence; }
        internal long ShapeRejected { get { return projectileSnapshotShapeRejected; } }
        internal long TombstoneSkips { get { return projectileTombstoneSkips; } }
        internal long LateCreateAttempts { get { return projectileLateCreateAttempted; } }
        internal void RejectSnapshotShape() { projectileSnapshotShapeRejected++; }
        internal void RecordTombstoneSkip() { projectileTombstoneSkips++; }
        internal void RecordLateCreateAttempt() { projectileLateCreateAttempted++; }
        internal void ResetShapeRejections() { projectileSnapshotShapeRejected = 0; }
        internal void ResetTombstoneSkips() { projectileTombstoneSkips = 0; }
        internal void ResetLateCreateAttempts() { projectileLateCreateAttempted = 0; }

        internal bool TrapShotOpen { get { return trapModuleShotDepth != 0; } }
        internal bool TrapShotStale { get { return trapModuleShotDepth <= 0 || Time.frameCount != trapModuleShotFrame; } }

        internal void BeginTrapShot()
        {
            trapModuleShotDepth++;
            trapModuleShotFrame = Time.frameCount;
        }

        internal void EndTrapShot()
        {
            trapModuleShotDepth = 0;
            trapModuleShotFrame = -1;
        }

        internal bool TrapIndexCoolingDown { get { return Time.unscaledTime < trapBulletIndexNextScanAt; } }
        internal long TrapIndexEntries { get { return trapBulletIndexEntries; } }
        internal void BeginTrapIndexScan(float cooldown) { trapBulletIndexNextScanAt = Time.unscaledTime + cooldown; }
        internal void FinishTrapIndexScan(Dictionary<uint, Projectile> templates) { trapBulletIndexEntries = templates.Count; }

        internal void ResetTrapIndex()
        {
            trapBulletIndexEntries = 0;
            trapBulletIndexNextScanAt = 0f;
        }

        internal long SuppressedLogs { get { return trapAuthorityLogSuppressed; } }
        internal void SuppressTrapLog() { trapAuthorityLogSuppressed++; }
        internal void ClearSuppressedLogs() { trapAuthorityLogSuppressed = 0; }
    }
}
