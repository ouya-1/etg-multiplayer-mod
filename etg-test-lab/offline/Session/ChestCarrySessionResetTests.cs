using System;
using System.Collections.Generic;
using UnityEngine;

public partial class GameManager
{
    public enum GameMode { NORMAL }
    public GameMode CurrentGameMode;
    public int CurrentRunSeed = 12345, LastShortcutFloorLoaded;
    public bool IsLoadingFirstShortcutFloor;
    public void SetNextLevelIndex(int level) { }
    public void InitializeForRunWithSeed(int seed) { }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private enum LinkState { Idle, Listening }
        private int hostSeed;
        private Guid runId, runBranchId;
        private byte lobbyMembers = 3, lobbyLoadMembers;
        private float lobbyLoadDeadline, lobbyLoadStartedAt, followLoadTimer, startLoadTimer;
        private bool foyerRushFrozen, pendingStartSeen, listenFailed;
        private bool localSessionLeftNatively, nativeSessionExitTeardownPending;
        private LinkState link;
        private object crestConversation;
        private void EndHostCheckpoint() { }
        private void EnsureHostDeathHooks() { }
        private byte LobbySeatReservationMask() { return lobbyMembers; }
        private void EnsureWireSession() { }
        private void BeginRecoveryBarrier(string reason, int floor) { }
        private void TickRecoveryBarrier() { }
        private void ResetParticipantRun() { }
        private void ResetCombatSession() { }
        private void ResetFloorDescriptors() { }
        private void ResetIncomeState() { }
        private void InstallLocalIncomeBaseline(ulong epoch, long sequence) { }
        private int DerivedSeed(int seed, int floor) { return seed + floor; }
        private void RetireSessionRecovery() { }
        private void CloseCrestConversation(object conversation) { }
        private void TickNpcResponses(bool force) { }
        private void TickNpcConversationLocks(bool force) { }
        private void ResetNpcContributions() { }
        private void ResetNpcGunActions() { }
        private void ResetNpcShopRecovery() { }
        private void ResetNpcWinchesterGames() { }
        private void ResetRoomCapacityState() { }
        private void ClearPeerState() { peers.Clear(); }
        private void ClearManualPeer() { HasManualPeer = false; }
        private void RefreshHuntProgressRun() { }
        private void RefreshEnemyKillProgressRun() { }
        private void RefreshBossFlagProgressRun() { }

        private static byte[] SessionCarryPacket(uint token, Chest source = null)
        {
            ChestCarryWire.Record record = new ChestCarryWire.Record { quality = ChestCarryWire.QualityB };
            if (source != null)
            {
                record.sourceId = EnvironmentId(EnvironmentChest, source);
                record.sourceFloor = 5;
                record.x = source.transform.position.x;
                record.y = source.transform.position.y;
            }
            return ChestCarryWire.BuildCarry(token, 1, new List<ChestCarryWire.Record> { record });
        }

        private static EtgMultiplayerPlugin SessionCarryHost()
        {
            Time.unscaledTime = 0f;
            CachedChestData.Spawned.Clear();
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(0);
            Peer peer = new Peer { assignedSlot = 1, handle = new PeerHandle(1), loadedFloor = 5 };
            host.peers.Add(peer.handle, peer);
            host.HandleChestCarry(SessionCarryPacket(41), peer);
            host.TickChestCarryPlan();
            Time.unscaledTime = 2f;
            host.TickChestCarryPlan();
            Check(CachedChestData.Spawned.Count == 1 && host.hostCarryResolvedTokens.Count == 1
                && host.hostCarryResolvedOrder.Count == 1 && host.hostCarryResolvePackets.Count == 1
                && host.hostCarryResolvePacketOrder.Count == 1,
                "session fixture creates actual resolved-token and packet histories");

            Chest localSource = host.AddChest(10f, 12f);
            host.room.Selected = localSource;
            ChestCarryEffectPrefix(host.item, host.player);
            Chest remoteSource = host.AddChest(20f, 22f);
            host.HandleChestCarry(SessionCarryPacket(42, remoteSource), peer);
            Check(host.hostChestCarries.Count == 2 && host.hostChestCarryOrder.Count == 2
                && host.item.Cache.Count == 1 && localSource.gameObject.DestroyCalls == 1
                && remoteSource.gameObject.DestroyCalls == 1,
                "session fixture registers actual local and remote source carries");
            return host;
        }

        private static void TestSessionCarryReset(string entry)
        {
            EtgMultiplayerPlugin host = SessionCarryHost();
            if (entry == "leave") host.ResetLocalSessionState();
            else host.StartSession(entry == "native-start");
            Check(host.hostChestCarries.Count == 0, entry + " clears host registry");
            Check(host.hostChestCarryOrder.Count == 0, entry + " clears host registry order");
            Check(host.hostCarryResolvedTokens.Count == 0, entry + " clears resolved tokens");
            Check(host.hostCarryResolvedOrder.Count == 0, entry + " clears resolved token order");
            Check(host.hostCarryResolvePackets.Count == 0, entry + " clears resolve packets");
            Check(host.hostCarryResolvePacketOrder.Count == 0, entry + " clears resolve packet order");
            int sentBefore = host.sent.Count;
            host.ResendHostCarryResolve(new PeerHandle(1), 41, 1);
            Check(host.sent.Count == sentBefore, entry + " cannot resend previous run placement");

            host.hosting = host.sessionStarted = true;
            host.hostFloorCounter = 8;
            host.ClearEnemies();
            host.scene.Clear();
            foreach (Peer peer in host.peers.Values) peer.loadedFloor = 8;
            host.TickChestCarryPlan();
            Time.unscaledTime = 4f;
            host.TickChestCarryPlan();
            Check(CachedChestData.Spawned.Count == 1,
                entry + " higher new-run floor cannot consume previous carries");

            Peer freshPeer = new Peer { assignedSlot = 1, handle = new PeerHandle(2), loadedFloor = 8 };
            host.HandleChestCarry(SessionCarryPacket(41), freshPeer);
            uint token;
            byte status, reason;
            List<ChestCarryWire.Record> records;
            Check(ChestCarryWire.ReadAck(host.LastPacket(ChestCarryWire.MsgChestCarryAck),
                out token, out status, out reason, out records) && token == 41
                && status == ChestCarryWire.AckRegistered,
                entry + " new run admits reused remote token after floor clear");
            Time.unscaledTime = 6f;
            host.TickChestCarryPlan();
            Check(CachedChestData.Spawned.Count == 2,
                entry + " new run places only the newly registered carry");
        }

        private static void TestSessionCarryFloorRetention()
        {
            EtgMultiplayerPlugin host = SessionCarryHost();
            long resolvedKey = ChestCarryKey(1, 41);
            byte[] resolvedPacket;
            host.hostCarryResolvePackets.TryGetValue(resolvedKey, out resolvedPacket);
            host.ClearEnemies();
            Check(host.hostChestCarries.Count == 2 && host.hostChestCarryOrder.Count == 2,
                "ordinary floor clear retains local and remote registrations");
            Check(host.hostCarryResolvedTokens.Contains(resolvedKey) && host.hostCarryResolvedOrder.Count == 1
                && host.hostCarryResolvePackets.ContainsKey(resolvedKey)
                && host.hostCarryResolvePacketOrder.Count == 1,
                "ordinary floor clear retains host placement histories");
            int sentBefore = host.sent.Count;
            host.ResendHostCarryResolve(new PeerHandle(1), 41, 1);
            Check(host.sent.Count == sentBefore + 1
                && ReferenceEquals(host.LastPacket(ChestCarryWire.MsgChestCarryRemove), resolvedPacket),
                "ordinary floor clear replays the original placement packet");
            host.hostFloorCounter = 6;
            foreach (Peer peer in host.peers.Values) peer.loadedFloor = 6;
            host.TickChestCarryPlan();
            Time.unscaledTime = 4f;
            host.TickChestCarryPlan();
            Check(CachedChestData.Spawned.Count == 3 && host.item.Cache.Count == 0
                && host.hostChestCarries.Count == 0 && host.hostChestCarryOrder.Count == 0,
                "ordinary next floor consumes both retained registrations once");
            host.TickChestCarryPlan();
            Check(CachedChestData.Spawned.Count == 3,
                "ordinary next floor does not repeat completed placements");
        }

        public static int RunChestCarrySessionResetTests()
        {
            TestSessionCarryReset("leave");
            TestSessionCarryReset("start");
            TestSessionCarryReset("native-start");
            TestSessionCarryFloorRetention();
            Console.WriteLine("CHEST_SESSION checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }

    public static class ChestCarrySessionResetEntry
    {
        public static int Main() { return EtgMultiplayerPlugin.RunChestCarrySessionResetTests(); }
    }
}
