using System;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        internal sealed class GoopRepairWatermarkCore
        {
            private bool goopRepairResidualPending;
            private ulong? goopTransformBaselineCut; // null until publication; zero is a valid cut
            private uint goopWatermarkThrough;
            private float goopWatermarkAt;
            private byte[] goopWatermarkPacket;
            private long goopUnresolvedDropped;
            private bool goopRepairPending, goopBaselineTailPending;
            private float goopRepairNextAt;
            private int goopRepairNoProgress, goopRepairSnapshotWait;
            private uint goopRepairLastCut;
            private float goopRepairStallAt = -1f;
            private bool goopRepairStallLogged, goopRepairWaitLogged;
            private string goopRepairReason = "";
            private float goopDefinitionNeedAt = -1000f;
            private long goopDefinitionShapeSeen;
            private int goopRequestedFloor = -1;

            internal ulong? TransformCut { get { return goopTransformBaselineCut; } }
            internal long Dropped { get { return goopUnresolvedDropped; } }
            internal bool Pending { get { return goopRepairPending; } }
            internal bool TailPending { get { return goopBaselineTailPending; } }
            internal uint Through { get { return goopWatermarkThrough; } }
            internal float NextAt { get { return goopRepairNextAt; } }
            internal string Reason { get { return goopRepairReason; } }
            internal float StallAt { get { return goopRepairStallAt; } }
            internal bool NoProgress { get { return goopRepairNoProgress >= GoopRepairNoProgressLimit; } }

            // Residual evidence survives floor cleanup, but not a wire-session reset.
            internal void PreserveResidual() { goopRepairResidualPending = true; }
            internal void DiscardResidual() { goopRepairResidualPending = false; }

            internal bool TakeResidual(bool started, int floor, int previous)
            {
                if (!goopRepairResidualPending) return false;
                if (started && floor > 0 && floor == previous) return false;
                DiscardResidual();
                return started && floor > 0;
            }

            internal void ClearTransformCut() { goopTransformBaselineCut = null; }
            internal void PublishTransformCut(ulong cut) { goopTransformBaselineCut = cut; }

            internal void ResetWatermark()
            {
                goopWatermarkThrough = 0;
                goopWatermarkAt = 0f;
                goopWatermarkPacket = null;
            }

            internal void ResetFloorRepair()
            {
                goopUnresolvedDropped = 0;
                goopRepairPending = false;
                goopBaselineTailPending = false;
                goopRepairNextAt = 0f;
                RestartAttempts();
            }

            internal void ResetStallHistory()
            {
                goopRepairLastCut = 0u;
                goopRepairStallAt = -1f;
                goopRepairStallLogged = false;
                goopRepairWaitLogged = false;
                goopRepairReason = "";
            }

            internal void ResetDefinitions(long rejects)
            {
                goopDefinitionNeedAt = -1000f;
                goopDefinitionShapeSeen = rejects;
            }

            internal void ResetFloorRequest() { goopRequestedFloor = -1; }

            internal bool TryBeginFloorRequest(int floor)
            {
                if (floor <= 0 || goopRequestedFloor == floor) return false;
                goopRequestedFloor = floor;
                return true;
            }

            // Only the synchronous world sender sees the private cached 0x49 buffer.
            internal void BroadcastWatermark(EtgMultiplayerPlugin host, float now)
            {
                if (now < goopWatermarkAt) return;
                goopWatermarkAt = now + 1f;
                if (goopWatermarkPacket == null)
                    goopWatermarkPacket = GoopWire.BuildRequest((ushort)host.hostFloorCounter, 0,
                        GoopWire.RequestWantReplay, ProtocolRevision);
                // Operation ids span floors; an empty journal means no published ops here.
                ulong head = host.goopState.goopJournal.Count == 0 ? 0UL : host.goopState.nextGoopOpId - 1UL;
                GoopWire.WriteUInt32(goopWatermarkPacket, 8, (uint)Math.Min(head, uint.MaxValue));
                host.BroadcastWorldPacket(goopWatermarkPacket);
            }

            internal bool AcceptWatermark(uint published)
            {
                if (published < goopWatermarkThrough) return false;
                goopWatermarkThrough = published;
                return true;
            }

            internal void CheckTail(uint cut, int unresolved, float now)
            {
                if (cut < goopWatermarkThrough)
                {
                    // Give reordered packets a head start, never postpone an outstanding repair.
                    if (!goopBaselineTailPending && !goopRepairPending && unresolved == 0)
                        goopRepairNextAt = Math.Max(goopRepairNextAt, now + 0.25f);
                    goopBaselineTailPending = true;
                }
                else if (goopWatermarkThrough == 0 || !goopTransformBaselineCut.HasValue
                    || goopWatermarkThrough >= goopTransformBaselineCut.Value)
                    goopBaselineTailPending = false;
            }

            internal void AwaitBaselineTail()
            {
                RestartAttempts();
                // A new installed cut starts a fresh observation window for post-cut traffic.
                goopWatermarkThrough = 0;
                goopBaselineTailPending = true;
            }

            internal bool ObserveShapeRejects(long rejects)
            {
                if (goopDefinitionShapeSeen == rejects) return false;
                goopDefinitionShapeSeen = rejects;
                return true;
            }

            internal bool NoteDefinitionNeed(bool needed, float now)
            {
                bool episode = !needed || now - goopDefinitionNeedAt > 2f;
                goopDefinitionNeedAt = now;
                return episode;
            }

            internal void RestartAttempts()
            {
                goopRepairNoProgress = 0;
                goopRepairSnapshotWait = 0;
            }

            internal void GapNarrowed()
            {
                goopRepairNoProgress = 0;
                goopRepairPending = true;
            }

            internal void GapSettled(bool snapshotRequired) { goopRepairPending = snapshotRequired; }
            internal void DropUnresolved() { goopUnresolvedDropped++; }

            internal void RequestReplay(string reason)
            {
                goopRepairPending = true;
                if (string.IsNullOrEmpty(goopRepairReason)) goopRepairReason = reason;
            }

            internal void ResumeDeferred()
            {
                goopRepairPending = true;
                goopRepairNoProgress = 0;
                goopRepairNextAt = 0f;
            }

            internal bool BeginSnapshotPoll(float now, bool requested)
            {
                goopRepairPending = true;
                ScheduleReplay(now);
                if (goopRepairSnapshotWait >= GoopRepairSnapshotWaitCap)
                {
                    goopRepairSnapshotWait = 0;
                    goopRepairNoProgress = 0;
                    return false;
                }
                if (requested) goopRepairSnapshotWait++;
                return true;
            }

            internal void ObserveProgress(bool changed, int unresolved)
            {
                if (changed) goopRepairNoProgress = 0;
                else if (!goopBaselineTailPending || unresolved != 0) goopRepairNoProgress++;
            }

            internal bool ObserveStall(uint cut, int unresolved)
            {
                bool stalled = unresolved > 0 && cut == goopRepairLastCut;
                if (!stalled)
                {
                    goopRepairStallLogged = false;
                    goopRepairWaitLogged = false;
                }
                goopRepairLastCut = cut;
                return stalled;
            }

            internal void RestartSnapshotWait() { goopRepairSnapshotWait = 0; }

            internal bool NoteStall(float now)
            {
                goopRepairStallAt = now;
                if (goopRepairStallLogged) return false;
                goopRepairStallLogged = true;
                return true;
            }

            internal void EscalateNow(float now)
            {
                goopRepairPending = true;
                goopRepairNextAt = now;
            }

            internal void EscalationSent() { goopRepairWaitLogged = false; }

            internal bool NoteEscalationWait()
            {
                if (goopRepairWaitLogged) return false;
                goopRepairWaitLogged = true;
                return true;
            }

            internal void ScheduleReplay(float now) { goopRepairNextAt = now + GoopReplayRequestSeconds; }
            internal void ReplaySent(SendResult result)
            {
                goopRepairPending = result != SendResult.Sent && result != SendResult.BufferConsumed;
            }

            internal void AwaitNextHead(float now) { goopRepairNextAt = now + GoopBaselineRepeatSeconds; }
            internal void FinishReplay() { goopRepairReason = ""; }
        }
    }
}
