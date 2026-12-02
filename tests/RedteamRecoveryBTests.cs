using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPeers = 3;
        private const byte MsgActiveItemUse = 0x5B, MsgPlayerViewport = 0xF0;
        private uint currentEnvelopeBinding;
        private const int ActiveItemHealKeyCapacity = 64;
        private bool hosting, IsClient, sessionStarted, verboseLogs;
        private uint rosterRevision;
        private Guid participantId = Guid.NewGuid();
        private float damageCreditLedgerTotal;
        private long damageCreditLedgerEvents, damageCreditLogged, activeItemDamageCreditEvents;
        private int releases, rosters, rosterWaitSlot, logs;
        private readonly ReconnectWait reconnectWait = new ReconnectWait();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private readonly List<int> activeItemPending = new List<int>();
        private bool victorySettlementRequested, settlementFinalized, settlementPending, controlsClearOnOpen;
        private bool pastCameraLease;
        private object finalSettlementPacket;
        private int pageOpens, finalApplies, guideEndingCompleted, convictEndingCompleted;
        private Replay guideEndingReplay, convictEndingReplay;
        private Floor currentFloorDescriptor;
        private sealed class Floor { public string scene; }
        private sealed class Replay
        {
            public bool Finished, NativeVictoryReached;
            public readonly BossNativePresentationDriver Driver = new BossNativePresentationDriver();
        }
        private sealed class BossNativePresentationDriver
        {
            public enum Exit { Running, Completed }
            public Exit Result;
        }
        private sealed class GameManager
        {
            public static GameManager Instance;
            public static bool HasInstance { get { return Instance != null; } }
            public readonly PlayerController[] AllPlayers = { new PlayerController() };
            public readonly CameraController MainCameraController = new CameraController();
        }
        private sealed class PlayerController
        {
            public readonly HashSet<string> input = new HashSet<string> { "past", "time tube", "other" };
            public void ClearInputOverride(string reason) { input.Remove(reason); }
        }
        private sealed class CameraController
        {
            public bool ManualControl = true;
            public void SetManualControl(bool manual, bool interpolate) { ManualControl = manual; }
            public void StartTrackingPlayer() { }
        }
        private struct PeerHandle
        {
            private int id;
            public static implicit operator PeerHandle(int id) { return new PeerHandle { id = id }; }
        }
        private sealed class Peer { public Guid participantId; public int assignedSlot; public bool hostResumeRequired; public uint originBinding; public float lastRx; }
        private void ViewportGateRejected(string reason, string shape) { throw new InvalidOperationException(reason); }
        private sealed class ReconnectWait
        {
            public int Slot;
            public void Clear(EtgMultiplayerPlugin plugin) { Slot = 0; plugin.rosterRevision++; }
        }

        private void ReleaseDepartedSeat(Peer seat, string reason)
        {
            if (reason != "host-release-missing") throw new InvalidOperationException("wrong release reason");
            participants.Remove(seat.participantId);
            releases++;
        }

        private void BroadcastRoster() { rosters++; rosterWaitSlot = reconnectWait.Slot; }
        private void LogBoth(string message) { logs++; }
        private void ClearBossDeathView() { }
        private void ClearPastScene()
        {
            if (!pastCameraLease) return;
            pastCameraLease = false;
            GameManager.Instance.MainCameraController.ManualControl = true;
        }
        private void OpenClientPastVictoryPage()
        {
            ClearPastScene();
            GameManager manager = GameManager.Instance;
            controlsClearOnOpen = !manager.MainCameraController.ManualControl && manager.AllPlayers[0].input.SetEquals(new[] { "other" });
            victorySettlementRequested = true;
            pageOpens++;
        }
        private void ApplyReceivedSettlement() { finalApplies++; settlementFinalized = true; }

        private static int checks;
        private static void Check(bool condition, string label)
        {
            checks++;
            if (!condition) throw new InvalidOperationException(label);
        }

        private static void TestSeats()
        {
            var plugin = new EtgMultiplayerPlugin { hosting = true, sessionStarted = true };
            var absent = new Peer { assignedSlot = 1, participantId = Guid.NewGuid() };
            var other = new Peer { assignedSlot = 2, participantId = Guid.NewGuid(), hostResumeRequired = true };
            plugin.participants.Add(absent.participantId, absent);
            plugin.participants.Add(other.participantId, other);
            plugin.IsClient = true;
            Check(!plugin.ReleaseAbsentHostSeat(1), "a client cannot release a seat");
            plugin.IsClient = false;
            Check(!plugin.ReleaseAbsentHostSeat(1), "ordinary absent teammate keeps the reserved seat");
            absent.hostResumeRequired = true;
            plugin.peers.Add(99, new Peer { assignedSlot = 1, participantId = absent.participantId });
            Check(!plugin.ReleaseAbsentHostSeat(1), "a reattached transport protects its retained seat");
            plugin.peers.Clear();
            plugin.reconnectWait.Slot = 1;
            Check(plugin.ReleaseAbsentHostSeat(1) && plugin.releases == 1 && plugin.rosters == 1
                && plugin.rosterWaitSlot == 0 && plugin.rosterRevision == 1 && plugin.participants.ContainsKey(other.participantId),
                "selected absence releases once, ends its wait and broadcasts before touching another seat");
            Check(!plugin.ReleaseAbsentHostSeat(1) && plugin.rosters == 1, "a second click does not broadcast a phantom release");
            Check(plugin.ReleaseAbsentHostSeat(2) && plugin.rosterRevision == 2 && plugin.rosters == 2,
                "release with no active wait still publishes a new roster revision");
        }

        private static void TestReceipts()
        {
            var plugin = new EtgMultiplayerPlugin { activeItemUseOrdinal = 17 };
            plugin.MarkActiveItemHealApplied(1, 1);
            plugin.MarkActiveItemHealApplied(2, 1);
            plugin.activeItemAckPackets[1] = new Dictionary<uint, byte[]>();
            plugin.activeItemAckPackets[2] = new Dictionary<uint, byte[]>();
            plugin.activeItemAckOrder[1] = new Queue<uint>();
            plugin.activeItemAckOrder[2] = new Queue<uint>();
            plugin.ClearActiveItemSlotReceipts(1);
            Check(!plugin.activeItemHealAppliedKeys.Contains(ActiveItemHealKey(1, 1))
                && !plugin.activeItemAckPackets.ContainsKey(1) && !plugin.activeItemAckOrder.ContainsKey(1),
                "retired owner cannot suppress new heal or replay old ACK");
            Check(plugin.activeItemHealAppliedKeys.Contains(ActiveItemHealKey(2, 1)) && plugin.activeItemAckPackets.ContainsKey(2),
                "owner rebind leaves another slot intact");
            plugin.MarkActiveItemHealApplied(1, 1);
            plugin.MarkActiveItemHealApplied(3, 1);
            plugin.activeItemPending.Add(17);
            plugin.ClearLocalActiveItemBinding(1, 1, false);
            plugin.ClearLocalActiveItemBinding(0, 1, false);
            Check(plugin.activeItemHealAppliedKeys.Contains(ActiveItemHealKey(1, 1)) && plugin.activeItemAckPackets.Count == 0,
                "same-seat reconnect after mySlot reset keeps applied heals but drops local ACK bytes");
            plugin.ClearLocalActiveItemBinding(0, 3, false);
            Check(plugin.activeItemPending.Count == 0 && plugin.activeItemAckPackets.Count == 0
                && plugin.activeItemAckOrder.Count == 0 && plugin.activeItemUseOrdinal == 17
                && plugin.activeItemHealAppliedKeys.Count == 1 && plugin.activeItemHealAppliedKeys[0] == ActiveItemHealKey(2, 1),
                "local rebind retires old receipts and local slots without rolling back ordinal or unrelated heals");
            plugin.ClearLocalActiveItemBinding(3, 3, true);
            Check(plugin.activeItemHealAppliedKeys.Count == 0 && plugin.activeItemUseOrdinal == 17,
                "wire session change clears all old heal keys but preserves the ordinal");
        }

        private static void TestIngressBinding()
        {
            var plugin = new EtgMultiplayerPlugin { hosting = true, currentEnvelopeBinding = 30u };
            var replacement = new Peer { assignedSlot = 2, originBinding = 31u, lastRx = 4f };
            plugin.peers[91] = replacement;
            Peer current;
            Check(!plugin.TryGetClientWorldSender(91, MsgActiveItemUse, out current) && replacement.lastRx == 4f,
                "reused handle rejects the old active-item uplink binding without renewing liveness");
            plugin.currentEnvelopeBinding = 31u;
            Check(plugin.TryGetClientWorldSender(91, MsgActiveItemUse, out current) && current == replacement && replacement.lastRx == 0f,
                "new binding on the same handle admits the active-item uplink");
            replacement.originBinding = plugin.currentEnvelopeBinding = 0u;
            Check(!plugin.TryGetClientWorldSender(91, MsgActiveItemUse, out current), "zero binding cannot admit an active-item request or ACK");
        }

        private static void TestDamageCredit()
        {
            var plugin = new EtgMultiplayerPlugin();
            var bytes = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread"));
            plugin.RecordDamageCredit(1f, false);
            bytes();
            long before = bytes();
            for (int count = 0; count < 100000; count++) plugin.RecordDamageCredit(1f, false);
            long allocated = bytes() - before;
            Check(allocated == 0 && plugin.logs == 0 && plugin.activeItemDamageCreditEvents == 100001,
                "disabled diagnostics allocate nothing and preserve the ledger");
            Check(plugin.ActiveItemDamageCreditLast.Contains("events=100001") && plugin.ActiveItemDamageCreditLast.Contains("fatal=False"),
                "last damage diagnostic is formatted on demand");
            Console.WriteLine("REDTEAM-B DAMAGE-CREDIT events=100000 bytes=" + allocated);
        }

        private static void TestTerminal()
        {
            foreach (string scene in new[] { "fs_guide", "fs_convict" })
            {
                GameManager.Instance = new GameManager();
                var plugin = new EtgMultiplayerPlugin { IsClient = true, pastCameraLease = true,
                    currentFloorDescriptor = new Floor { scene = scene } };
                Time.unscaledTime = 20f;
                plugin.TickTerminalCoordination();
                Check(!plugin.victorySettlementRequested, scene + " never falls back without authority");
                plugin.finalSettlementPacket = new object();
                plugin.ReceiveHostVictoryOutcome();
                Time.unscaledTime = 24.9f;
                plugin.ReceiveHostVictoryOutcome();
                Check(!plugin.victorySettlementRequested && plugin.finalApplies == 0
                    && GameManager.Instance.MainCameraController.ManualControl, scene + " waits without touching controls before deadline");
                Time.unscaledTime = 25f;
                plugin.TickTerminalCoordination();
                Check(plugin.controlsClearOnOpen && plugin.pageOpens == 1 && plugin.finalApplies == 1,
                    scene + " cleans controls before showing final at the first authority deadline");
                plugin.ReceiveHostVictoryOutcome();
                Check(plugin.pageOpens == 1 && plugin.finalApplies == 1, scene + " duplicate authority does not reopen");
                plugin.ResetTerminalCoordination();
                plugin.victorySettlementRequested = false;
                Replay replay = new Replay();
                if (scene == "fs_guide") plugin.guideEndingReplay = replay; else plugin.convictEndingReplay = replay;
                plugin.ReceiveHostVictoryOutcome();
                Time.unscaledTime = 31f;
                plugin.TickTerminalCoordination();
                Check(plugin.pageOpens == 1 && !plugin.clientEndingReplayAborted, scene + " start timeout never aborts a running lease");
                replay.Finished = replay.NativeVictoryReached = true;
                replay.Driver.Result = BossNativePresentationDriver.Exit.Completed;
                plugin.TickTerminalCoordination();
                Check(plugin.pageOpens == 2, scene + " real completion still opens normally");
            }
        }

        public static void RunRedteamRecoveryB()
        {
            TestSeats();
            TestReceipts();
            TestIngressBinding();
            TestDamageCredit();
            TestTerminal();
            Console.WriteLine("REDTEAM-B checks=" + checks + " failures=0");
        }
    }
}
