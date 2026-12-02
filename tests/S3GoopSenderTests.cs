using System;
using System.Collections;
using System.Collections.Generic;

namespace UnityEngine
{
    internal static class Object
    {
        // R3 (plan 4.4/A9): the cut's manager cache must hit without enumerating the scene.
        internal static int FindObjectsOfTypeCalls;
        internal static T[] FindObjectsOfType<T>()
        {
            FindObjectsOfTypeCalls++;
            List<T> result = new List<T>();
            foreach (EtgMultiplayer.DeadlyDeadlyGoopManager manager in
                EtgMultiplayer.DeadlyDeadlyGoopManager.Managers.Values)
                result.Add((T)(object)manager);
            return result.ToArray();
        }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Native catalog/map and transport admission are boundaries. Snapshot selection,
        // rasterization, encoding, declaration, receiving and installation are product code.
        private bool hosting, senderCredit = true;
        private uint goopSequence, goopHostTick;
        private ulong nextGoopOpId = 1;
        private long goopFreshBaselineThrottled;
        private readonly FrameWorkGovernor workGovernor = new FrameWorkGovernor();
        private readonly List<byte[]> openedSnapshot = new List<byte[]>();
        private BaselineTransferTracker BaselineTransfers()
        {
            if (baselineTransfers == null) baselineTransfers = new BaselineTransferTracker(workGovernor);
            return baselineTransfers;
        }
        private bool CanOpenBaselineTransfers(Peer peer) { return senderCredit; }
        private int OpenBaselineTransfers(Peer peer, uint id, int floor, List<byte[]> data)
        {
            if (!senderCredit) return 0;
            openedSnapshot.Clear();
            openedSnapshot.AddRange(data);
            return 1;
        }
        // R3 (plan 4.4): boundary counters for A8/A9 - the light read is used once per cell,
        // while the map and the definition index are resolved once per manager per cut.
        private int goopCutIndexCalls, goopCutMapCalls, goopCutLightReadCalls;
        private IDictionary GoopNativeCellMap(DeadlyDeadlyGoopManager manager)
        { goopCutMapCalls++; return manager.Cells; }
        private ushort GoopDefinitionIndexFor(GoopDefinition definition)
        { goopCutIndexCalls++; return (ushort)goopDefinitions.IndexOf(definition); }
        private ulong GoopDefinitionTableFingerprint() { return 1; }
        private struct GoopNativeLightCell
        {
            public bool occupied;
            public bool isOnFire;
            public bool isElectrified;
            public bool isFrozen;
            public bool eternal;
            public bool selfIgnites;
            public bool hasFireIntro;
            public bool lifespanOverridden;
            public float remainingLifespan;
            public float remainingFireTimer;
            public float remainingElectrifiedTime;
            public float remainingFreezeTimer;
            public int sourceId;
            public uint frameGooped;
            public int hasBeenFrozen;
            public bool unfrozeLastFrame;
        }
        private bool GoopNativeTryReadLight(IDictionary map, IntVector2 cell, out GoopNativeLightCell record)
        {
            return GoopNativeTryReadLight((Dictionary<IntVector2, object>)map, cell, out record);
        }
        private bool GoopNativeTryReadLight(Dictionary<IntVector2, object> map, IntVector2 cell, out GoopNativeLightCell record)
        {
            record = new GoopNativeLightCell();
            object data;
            if (map == null || !map.TryGetValue(cell, out data) || data == null) return false;
            GoopNativeCell full = (GoopNativeCell)data;
            goopCutLightReadCalls++;
            record.occupied = true;
            record.isOnFire = full.isOnFire;
            record.isElectrified = full.isElectrified;
            record.isFrozen = full.isFrozen;
            record.eternal = full.eternal;
            record.selfIgnites = full.selfIgnites;
            record.hasFireIntro = full.hasFireIntro;
            record.lifespanOverridden = full.lifespanOverridden;
            record.remainingLifespan = full.remainingLifespan;
            record.remainingFireTimer = full.remainingFireTimer;
            record.remainingElectrifiedTime = full.remainingElectrifiedTime;
            record.remainingFreezeTimer = full.remainingFreezeTimer;
            record.sourceId = full.sourceId;
            record.frameGooped = full.frameGooped;
            record.hasBeenFrozen = full.hasBeenFrozen;
            record.unfrozeLastFrame = full.unfrozeLastFrame;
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
            wire.remainingLife = QuantizeSeconds(cell.remainingLifespan);
            wire.fireTimer = QuantizeSeconds(cell.remainingFireTimer);
            wire.electrifiedTime = QuantizeSeconds(cell.remainingElectrifiedTime);
            wire.freezeTimer = QuantizeSeconds(cell.remainingFreezeTimer);
            wire.sourceId = cell.sourceId;
            wire.frameGooped = cell.frameGooped;
            return wire;
        }

        internal static bool SenderContract(int scenario)
        {
            EtgMultiplayerPlugin host = Client(true);
            host.hosting = true;
            host.IsClient = false;
            host.nextGoopOpId = 43;
            DeadlyDeadlyGoopManager first = DeadlyDeadlyGoopManager.Managers[host.goopDefinitions[0]];
            if (scenario != 0)
            {
                first.Cells[new IntVector2(0, 0)] =
                    new GoopNativeCell { occupied = true, remainingLifespan = 10 };
                first.Cells[new IntVector2(16, 0)] =
                    new GoopNativeCell { occupied = true, remainingLifespan = 10 };
            }
            if (scenario == 3) host.senderCredit = false;
            if (scenario == 4) host.hosting = false;
            if (scenario == 5)
            {
                DeadlyDeadlyGoopManager second = DeadlyDeadlyGoopManager.Managers[host.goopDefinitions[1]];
                second.Cells[new IntVector2(0, 0)] =
                    new GoopNativeCell { occupied = true, remainingLifespan = 20 };
            }
            host.SendGoopBaseline(null, true);
            if (scenario == 3 || scenario == 4) return host.openedSnapshot.Count == 0;
            if (host.openedSnapshot.Count < 2) return false;
            byte[] begin = host.openedSnapshot[0];
            int declared = (int)BitConverter.ToUInt32(begin, 24);
            if (scenario == 1)
            {
                int decoded = 0;
                for (int i = 1; i < host.openedSnapshot.Count - 1; i++)
                {
                    GoopChunkWire wire;
                    GoopWireError error;
                    List<GoopCellRecord> cells;
                    if (!GoopWire.ValidateChunk(host.openedSnapshot[i], ProtocolRevision,
                        ReadGoopBaselineId(begin), 2, out wire, out cells, out error))
                        return false;
                    decoded += cells.Count;
                }
                Console.WriteLine("SENDER_UNITS declared={0} decoded={1}", declared, decoded);
                return decoded == 512 && declared == decoded;
            }
            List<byte[]> snapshot = new List<byte[]>(host.openedSnapshot);
            if (scenario == 7) Buffer.BlockCopy(BitConverter.GetBytes((uint)1), 0, snapshot[0], 24, 4);
            if (scenario == 8) Buffer.BlockCopy(BitConverter.GetBytes((ushort)1), 0, snapshot[0], 14, 2);
            if (scenario == 9) Buffer.BlockCopy(BitConverter.GetBytes((ulong)2), 0, snapshot[0], 16, 8);
            if (scenario == 10) Buffer.BlockCopy(BitConverter.GetBytes((uint)256), 0, snapshot[0], 24, 4);
            EtgMultiplayerPlugin client = Client(true);
            DeadlyDeadlyGoopManager target = DeadlyDeadlyGoopManager.Managers[client.goopDefinitions[0]];
            target.Cells[new IntVector2(88, 88)] = new GoopNativeCell { occupied = true };
            DeadlyDeadlyGoopManager other = DeadlyDeadlyGoopManager.Managers[client.goopDefinitions[1]];
            if (scenario == 6)
                other.Cells[new IntVector2(88, 88)] = new GoopNativeCell { occupied = true };
            Feed(client, snapshot, 0);
            client.TickGoopBaselineInstall();
            if (scenario == 10)
            {
                int retained = 0;
                foreach (GoopBaselineChunk chunk in client.clientGoopBaselineParts.Values)
                    foreach (List<GoopCellRecord> part in chunk.partCells)
                        if (part != null) retained += part.Count;
                return client.goopBaselineApplied == 0 && retained <= 256;
            }
            if (scenario >= 7)
                return client.goopBaselineApplied == 0 && client.GoopInstallQueued == 0
                    && target.Cells.Contains(new IntVector2(88, 88))
                    && (scenario != 8 || client.clientGoopBaselineParts.Count <= 1);
            if (scenario == 0)
                return declared == 0 && client.goopBaselineApplied == 1 && Resident() == 0;
            if (scenario == 5)
                return client.goopBaselineApplied == 1 && target.Cells.Count == 2 && other.Cells.Count == 1
                    && target.Cells.Contains(new IntVector2(0, 0))
                    && other.Cells.Contains(new IntVector2(0, 0));
            if (scenario == 6 && other.Cells.Count != 0) return false;
            return client.goopBaselineApplied == 1 && Resident() == 2
                && target.Cells.Contains(new IntVector2(0, 0))
                && target.Cells.Contains(new IntVector2(16, 0));
        }
    }

    // R3 (plan 4.4): the native goop population counter the cut's manager cache keys on.
    internal static class StaticReferenceManager
    {
        internal static readonly List<DeadlyDeadlyGoopManager> AllGoops = new List<DeadlyDeadlyGoopManager>();
    }
}
