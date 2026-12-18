namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NpcOxSnapshotRecoveryCore
        {
            private NpcOxProgress npcOxLocal;
            private float npcOxSendTimer;
            private bool npcOxAwaitingSnapshot;

            internal bool AwaitingSnapshot { get { return npcOxAwaitingSnapshot; } }
            internal byte Flags { get { return npcOxLocal.Flags; } }
            internal byte Taken { get { return npcOxLocal.Taken; } }

            // Rendering runs every frame. Return values, not the mutable source or a heap copy.
            internal struct SourceView
            {
                internal readonly byte State;
                internal readonly ushort Enemy;
                internal readonly float X, Y;

                internal SourceView(NpcOxSource source)
                {
                    State = source.State;
                    Enemy = source.Enemy;
                    X = source.X;
                    Y = source.Y;
                }
            }

            internal SourceView Source(byte bit)
            {
                return new SourceView(bit == 1 ? npcOxLocal.Arm : npcOxLocal.Balloons);
            }

            internal NpcOxProgress Capture()
            {
                return npcOxLocal.Copy();
            }

            internal void Refresh(byte stage, byte flags)
            {
                if (npcOxLocal == null) npcOxLocal = new NpcOxProgress { Stage = stage, Flags = flags };
                else
                {
                    flags |= (byte)(npcOxLocal.Flags & (NpcOxSourceWire.Completed | NpcOxSourceWire.Eligible));
                    if (npcOxLocal.Stage != stage || npcOxLocal.Flags != flags)
                    {
                        npcOxLocal.Stage = stage; npcOxLocal.Flags = flags; npcOxLocal.Revision++;
                    }
                }
            }

            private void MergeRequested(byte requested)
            {
                if ((requested | npcOxLocal.Requested) != npcOxLocal.Requested)
                {
                    npcOxLocal.Requested |= requested;
                    npcOxLocal.Revision++;
                }
            }

            internal void RequestSources(byte requested)
            {
                MergeRequested(requested);
                ScheduleReport();
            }

            internal void PrepareSameFloor(NpcOxProgress journal)
            {
                byte requested = npcOxLocal == null ? (byte)0 : npcOxLocal.Requested;
                npcOxLocal = journal.Copy();
                MergeRequested(requested);
                npcOxAwaitingSnapshot = true;
                if (GameStatsManager.Instance.CurrentRobotArmFloor < npcOxLocal.Stage)
                {
                    npcOxLocal.Flags |= NpcOxSourceWire.Completed;
                    npcOxLocal.Taken = 3;
                }
            }

            internal void RestoreHeldItems(byte held)
            {
                byte taken = (byte)(npcOxLocal.Taken | ((held & NpcOxHeldItemRecovery.ArmHeld) != 0 ? 1 : 0)
                    | ((held & NpcOxHeldItemRecovery.BalloonsHeld) != 0 ? 2 : 0));
                if (taken != npcOxLocal.Taken)
                {
                    npcOxLocal.Taken = taken;
                    npcOxLocal.Revision++;
                }
            }

            internal void RecordPickup(byte bit, NpcOxSourcesTailState tail)
            {
                npcOxLocal.Taken |= bit;
                if (bit == 1) tail.npcOxArmDrop = null; else tail.npcOxBalloonDrop = null;
                npcOxLocal.Revision++;
                ScheduleReport();
            }

            internal void RecordCombination(NpcOxSourcesTailState tail)
            {
                npcOxLocal.Flags |= NpcOxSourceWire.Completed;
                npcOxLocal.Taken = 3;
                tail.npcOxArmDrop = tail.npcOxBalloonDrop = null;
                npcOxLocal.Arm = new NpcOxSource(); npcOxLocal.Balloons = new NpcOxSource();
                npcOxLocal.Revision++;
                ScheduleReport();
            }

            internal bool TryApplySnapshot(EtgMultiplayerPlugin plugin, byte[] packet)
            {
                if (packet[5] != NpcOxSourceWire.Snapshot || npcOxLocal == null) return false;
                NpcOxProgress snapshot = NpcOxSourceWire.Read(packet);
                if (snapshot.Revision != npcOxLocal.Revision) return false;
                npcOxAwaitingSnapshot = false;
                bool changed = npcOxLocal.Stage != snapshot.Stage || npcOxLocal.Flags != snapshot.Flags
                    || npcOxLocal.Taken != snapshot.Taken
                    || (snapshot.Arm.State == NpcOxSourceWire.SourceGone && npcOxLocal.Arm.State != snapshot.Arm.State)
                    || (snapshot.Balloons.State == NpcOxSourceWire.SourceGone && npcOxLocal.Balloons.State != snapshot.Balloons.State);
                npcOxLocal.Stage = snapshot.Stage; npcOxLocal.Flags |= snapshot.Flags; npcOxLocal.Taken |= snapshot.Taken;
                npcOxLocal.Requested |= snapshot.Requested;
                if (snapshot.Arm.State >= npcOxLocal.Arm.State) npcOxLocal.Arm = snapshot.Arm;
                if (snapshot.Balloons.State >= npcOxLocal.Balloons.State) npcOxLocal.Balloons = snapshot.Balloons;
                if (changed)
                {
                    ApplyNpcOxPersonalProgress(npcOxLocal.Stage, npcOxLocal.Flags);
                    plugin.RetireNpcOxTakenSources();
                    npcOxLocal.Revision++;
                    plugin.PersistClientRecovery();
                }
                return true;
            }

            internal bool ObserveSourceLoss(NpcOxSourcesTailState tail)
            {
                bool changed = false;
                foreach (byte bit in new byte[] { 1, 2 })
                {
                    NpcOxSource source = bit == 1 ? npcOxLocal.Arm : npcOxLocal.Balloons;
                    PickupObject drop = bit == 1 ? tail.npcOxArmDrop : tail.npcOxBalloonDrop;
                    if (source.State != 3 || (npcOxLocal.Taken & bit) != 0
                        || ReferenceEquals(drop, null) || drop != null) continue;
                    source.State = NpcOxSourceWire.SourceGone;
                    if (bit == 1) tail.npcOxArmDrop = null; else tail.npcOxBalloonDrop = null;
                    changed = true;
                }
                if (changed)
                {
                    npcOxLocal.Revision++;
                    ScheduleReport();
                }
                return changed;
            }

            internal void ScheduleReport()
            {
                npcOxSendTimer = 0f;
            }

            // Only the host fans out snapshots after accepting its own report.
            internal bool TickForHostBroadcast(EtgMultiplayerPlugin plugin, float dt)
            {
                npcOxSendTimer -= dt;
                if (npcOxSendTimer > 0f) return false;
                npcOxSendTimer = 0.35f;
                if (plugin.IsClient)
                {
                    plugin.SendWorldPacket(NpcOxSourceWire.Write(npcOxLocal, NpcOxSourceWire.Report, ProtocolRevision), plugin.manualPeer);
                    return false;
                }
                plugin.AcceptNpcOxReport(plugin.participantId, plugin.connectionProcessId, npcOxLocal);
                return true;
            }

            internal void CopyHostSources(NpcOxProgress progress)
            {
                npcOxLocal.Arm = progress.Arm.Copy();
                npcOxLocal.Balloons = progress.Balloons.Copy();
            }

            internal void Clear()
            {
                npcOxLocal = null;
                npcOxSendTimer = 0f;
                npcOxAwaitingSnapshot = false;
            }
        }
    }
}
