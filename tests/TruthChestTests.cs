using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using HutongGames.PlayMaker.Actions;
using UnityEngine;
using Dungeonator;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly GameManager world = new GameManager();
        private readonly List<Chest> chests = new List<Chest>();
        private static int checks, failures;

        private void Activate()
        {
            Instance = this;
            GameManager.Instance = world;
            StaticReferenceManager.AllChests = chests;
            world.Dungeon.room.chests = chests;
            environmentReplaysThisFrame = 0;
        }

        private Chest AddChest(string name = "TruthChest", float horizontal = 6)
        {
            Activate();
            Chest chest = new Chest(name, horizontal);
            chests.Add(chest);
            FreezeEnvironmentId(EnvironmentChest, chest);
            FreezeEnvironmentId(EnvironmentMajor, chest.majorBreakable);
            return chest;
        }

        private OpenTruthChest Action(float delay = 3, bool early = true)
        {
            Activate();
            OpenTruthChest action = new OpenTruthChest();
            action.Reset();
            action.delay = delay;
            action.openOnEarlyFinish = early;
            action.Owner = new GameObject("NPC_Truth_Knower");
            action.Owner.transform.position = new Vector3(4, 7, 0);
            return action;
        }

        private static void Check(bool condition, string name)
        {
            checks++;
            if (condition) return;
            failures++;
            Console.WriteLine("FAIL: " + name);
        }

        private static byte[] Last(List<byte[]> packets) { return packets[packets.Count - 1]; }

        private byte[] State(int id, byte status, uint revision, byte kind = EnvironmentChest, bool truth = true)
        {
            byte[] packet = BuildEnvironmentRequestPacket(id, kind, 0, new Vector2(6, 7), revision);
            packet[24] = status;
            packet[27] = truth ? (byte)4 : (byte)0;
            return packet;
        }

        private void Receive(byte[] packet) { Activate(); HandleEnvironmentState(packet); }

        private static void TestTiming()
        {
            foreach (string answer in new string[] { "redSelected", "blueSelected" })
            {
                Time.unscaledTime = 0;
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
                Chest chest = host.AddChest();
                Chest unrelated = host.AddChest("ordinary_chest", 8);
                OpenTruthChest action = host.Action();
                action.OnEnter();
                BraveTime.DeltaTime = 2.9f;
                action.OnUpdate();
                Check(chest.IsSealed && host.broadcasts.Count == 0, answer + " waits through 2.9s");
                BraveTime.DeltaTime = .11f;
                action.OnUpdate();
                Check(!chest.IsSealed && !chest.IsLocked && host.broadcasts.Count == 1,
                    answer + " native timer calls hooked common operation");
                action.OnExit();
                Check(host.broadcasts.Count == 1 && action.finishes == 1, "timer followed by exit applies once");
                Check(chest.nativeOpens == 0 && chest.nativeBreaks == 0 && !chest.IsOpen && unrelated.IsSealed,
                    "unseal neither opens nor breaks nor changes other chest");
                Check(chest.LockAnimator.unsealAnimations == 1 && chest.LockAnimator.played == "truth_lock_open",
                    "native named lock animation requested once");
                uint revision = BitConverter.ToUInt32(Last(host.broadcasts), 12);
                action.OnEnter();
                action.OnExit();
                Check(host.broadcasts.Count == 2 && BitConverter.ToUInt32(Last(host.broadcasts), 12) == revision
                    && chest.LockAnimator.unsealAnimations == 1, "reentry resets action but repeats same world revision");
            }
            EtgMultiplayerPlugin earlyHost = new EtgMultiplayerPlugin();
            Chest earlyChest = earlyHost.AddChest();
            OpenTruthChest earlyAction = earlyHost.Action();
            earlyAction.OnEnter();
            earlyAction.OnExit();
            Check(!earlyChest.IsSealed && earlyHost.broadcasts.Count == 1, "early exit uses same operation");
            EtgMultiplayerPlugin zeroHost = new EtgMultiplayerPlugin();
            Chest zeroChest = zeroHost.AddChest();
            zeroHost.Action(0).OnEnter();
            Check(!zeroChest.IsSealed && zeroHost.broadcasts.Count == 1, "zero delay remains immediate");
            EtgMultiplayerPlugin disabled = new EtgMultiplayerPlugin();
            Chest disabledChest = disabled.AddChest();
            OpenTruthChest disabledAction = disabled.Action(3, false);
            disabledAction.OnEnter();
            disabledAction.OnExit();
            Check(disabledChest.IsSealed, "early finish false preserves native behavior");
            disabled.sessionStarted = false;
            disabled.Action(0).OnEnter();
            Check(!disabledChest.IsSealed && disabled.broadcasts.Count == 0, "single player runs original action");
        }

        private static void TestTransaction()
        {
            Time.unscaledTime = 0;
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true };
            Chest local = client.AddChest();
            OpenTruthChest action = client.Action();
            action.OnEnter();
            action.OnExit();
            Check(local.IsSealed && client.sends.Count == 1 && client.pendingEnvironmentRequests.Count == 1,
                "client common operation requests authority without local unlock");
            if (client.sends.Count == 0) return;
            byte[] request = Last(client.sends);
            int id = BitConverter.ToInt32(request, 8);
            uint txn = BitConverter.ToUInt32(request, 12);
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            Peer peer = new Peer();
            host.Activate();
            host.HandleEnvironmentRequest(request, peer);
            Check(host.pendingHostEnvironmentCount == 1 && peer.environmentLedger.StatusOf(txn) == EnvironmentAckBusy,
                "admission is Busy before application");
            host.HandleEnvironmentRequest(request, peer);
            Check(host.pendingHostEnvironmentCount == 1 && Last(host.sends)[6] == EnvironmentAckBusy,
                "duplicate queued request receives Busy");
            host.TickHostEnvironmentRequests();
            Check(host.pendingHostEnvironmentCount == 1 && host.broadcasts.Count == 0,
                "unresolved host chest stays queued");
            Chest remote = host.AddChest();
            Check(EnvironmentId(EnvironmentChest, remote) == id, "static host and client entities share identity");
            host.TickHostEnvironmentRequests();
            Check(!remote.IsSealed && peer.environmentLedger.StatusOf(txn) == EnvironmentAckApplied
                && host.pendingHostEnvironmentCount == 0 && peer.environmentInFlight == 0,
                "late host entity completes queued transaction");
            byte[] unsealed = Last(host.broadcasts);
            client.Activate();
            Time.unscaledTime = .4f;
            client.TickEnvironmentRequests();
            Check(client.sends.Count == 2 && BitConverter.ToUInt32(Last(client.sends), 12) == txn,
                "lost ACK retries original transaction");
            host.Activate();
            host.HandleEnvironmentRequest(Last(client.sends), peer);
            Check(host.broadcasts.Count == 1 && Last(host.sends)[6] == EnvironmentAckApplied,
                "ledger answers retry without repeating animation or publication");
            client.HandleEnvironmentAck(Last(host.sends));
            Check(client.pendingEnvironmentRequests.Count == 0, "precise ACK completes request");
            client.Receive(unsealed);
            Check(!local.IsSealed && !local.IsLocked && !local.IsOpen, "authoritative unseal reaches requester");
            client.Receive(unsealed);
            Check(local.LockAnimator.unsealAnimations == 1, "duplicate revision does not restart animation");
            host.Activate();
            Time.unscaledTime = 2;
            host.FxRepeatEnvironmentStates();
            Check(host.broadcasts.Count == 2 && BitConverter.ToUInt32(Last(host.broadcasts), 12) == 1,
                "periodic snapshot retains unseal after lost state");
            EtgMultiplayerPlugin late = new EtgMultiplayerPlugin { IsClient = true };
            Chest lateChest = late.AddChest();
            late.Receive(Last(host.broadcasts));
            Check(!lateChest.IsSealed, "late client observes unseal without local NPC action");
            host.Activate();
            host.ApplyTruthChestRequest(id);
            Check(BitConverter.ToUInt32(Last(host.broadcasts), 12) == 1 && remote.LockAnimator.unsealAnimations == 1,
                "repeat answer is idempotent world result");
            client.Activate();
            action.Owner = null;
            Check(!local.IsSealed, "world result has no NPC owner dependency after completion");
        }

        private static void TestPendingKinds()
        {
            Time.unscaledTime = 0;
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true };
            Chest chest = client.AddChest();
            int id = EnvironmentId(EnvironmentChest, chest);
            byte[] open = client.BuildEnvironmentRequestPacket(id, EnvironmentChest, 1, chest.transform.position, 1);
            byte[] unseal = (byte[])open.Clone();
            unseal[24] = EnvironmentTruthChestUnsealed;
            BitConverter.GetBytes(2u).CopyTo(unseal, 12);
            client.RegisterEnvironmentRequest(open, id, 1, 0);
            client.RegisterEnvironmentRequest(unseal, id, 2, 0);
            client.pendingEnvironmentSends.Add(open);
            client.pendingEnvironmentSends.Add(unseal);
            client.Receive(client.State(id, EnvironmentTruthChestUnsealed, 1));
            Check(client.pendingEnvironmentRequests.Count == 1 && client.pendingEnvironmentRequests.ContainsKey(1),
                "unseal state preserves in-flight Open");
            Check(client.pendingEnvironmentSends.Count == 1 && client.pendingEnvironmentSends[0][24] == EnvironmentDamaged,
                "unseal state preserves paced Open and removes paced unseal");
        }

        private static void TestOpenBreakCarry()
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true };
            Chest chest = client.AddChest();
            int id = EnvironmentId(EnvironmentChest, chest);
            client.Receive(client.State(id, EnvironmentOpened, 2));
            Check(chest.IsOpen && !chest.IsLocked && !chest.IsSealed && chest.nativeOpens == 0,
                "Opened arriving first clears truth lock without native loot");
            client.Receive(client.State(id, EnvironmentTruthChestUnsealed, 1));
            Check(chest.IsOpen && chest.LockAnimator.unsealAnimations == 1, "old unseal cannot regress Opened");
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            Chest broken = host.AddChest();
            int brokenId = EnvironmentId(EnvironmentChest, broken);
            OpenTruthChest action = host.Action();
            action.OnEnter();
            broken.majorBreakable.Break(Vector2.zero);
            Check(host.environmentStates.ContainsKey(brokenId)
                && host.environmentStates[brokenId].lastStatus == EnvironmentBroken,
                "native break hook mirrors terminal into Chest identity");
            action.OnExit();
            Check(Last(host.broadcasts)[24] == EnvironmentBroken && broken.LockAnimator.unsealAnimations == 0,
                "break then Doubt exit cannot reopen destroyed lock");
            Check(host.ApplyTruthChestRequest(brokenId) == EnvironmentAckTerminal && broken.nativeBreaks == 1,
                "late answer after break returns terminal without another break");
            EtgMultiplayerPlugin receiver = new EtgMultiplayerPlugin { IsClient = true };
            Chest replica = receiver.AddChest();
            receiver.Receive(Last(host.broadcasts));
            Check(!replica.IsBroken && replica.nativeBreaks == 0, "Chest terminal does not execute second native break");
            int majorId = EnvironmentId(EnvironmentMajor, replica.majorBreakable);
            byte[] major = receiver.State(majorId, EnvironmentBroken, 1, EnvironmentMajor, false);
            receiver.Receive(major);
            receiver.Receive(major);
            Check(replica.IsBroken && replica.nativeBreaks == 1, "Major channel remains sole break executor");
            receiver.Receive(receiver.State(brokenId, EnvironmentTruthChestUnsealed, 1));
            Check(replica.LockAnimator.unsealAnimations == 0, "unseal after actual Major break never animates lock");
            EtgMultiplayerPlugin majorFirst = new EtgMultiplayerPlugin { IsClient = true };
            Chest majorFirstChest = majorFirst.AddChest();
            majorFirst.Receive(major);
            majorFirst.Receive(majorFirst.State(brokenId, EnvironmentTruthChestUnsealed, 1));
            Check(majorFirstChest.IsBroken && majorFirstChest.LockAnimator.unsealAnimations == 0,
                "Major first prevents old unseal even before Chest terminal arrives");
            EtgMultiplayerPlugin openHost = new EtgMultiplayerPlugin();
            Chest openChest = openHost.AddChest();
            openHost.Action(0).OnEnter();
            int openId = EnvironmentId(EnvironmentChest, openChest);
            openHost.ChangeCoopChest(openChest, true);
            openHost.world.Dungeon.Drain();
            Check(openHost.OpenChestForClient(openId, new Vector2(6, 7)) == EnvironmentAckApplied,
                "host Open resolves frozen truth identity despite coop displacement");
            Check(Last(openHost.broadcasts)[24] == EnvironmentOpened && (Last(openHost.broadcasts)[27] & 4) != 0
                && openChest.nativeOpens == 1, "existing Open postfix marks truth snapshot");
            Check(openHost.ApplyTruthChestRequest(openId) == EnvironmentAckTerminal && Last(openHost.broadcasts)[24] == EnvironmentOpened,
                "answer after Open preserves Opened terminal");
            EtgMultiplayerPlugin queueHost = new EtgMultiplayerPlugin();
            Chest queueChest = queueHost.AddChest();
            queueHost.Action(0).OnEnter();
            Peer queuePeer = new Peer();
            byte[] queued = queueHost.State(EnvironmentId(EnvironmentChest, queueChest), EnvironmentTruthChestUnsealed, 9);
            queueHost.HandleEnvironmentRequest(queued, queuePeer);
            queueChest.majorBreakable.Break(Vector2.zero);
            queueHost.TickHostEnvironmentRequests();
            Check(queuePeer.environmentLedger.StatusOf(9) == EnvironmentAckTerminal && queueChest.nativeBreaks == 1
                && Last(queueHost.broadcasts)[24] == EnvironmentBroken,
                "break after unseal supersedes queued repeat answer");
            EtgMultiplayerPlugin carried = new EtgMultiplayerPlugin { IsClient = true };
            Chest carriedChest = carried.AddChest();
            int carriedId = EnvironmentId(EnvironmentChest, carriedChest);
            byte[] carry = carried.State(carriedId, EnvironmentChestCarried, 3, EnvironmentChest, false);
            BitConverter.GetBytes(1u).CopyTo(carry, 32);
            carried.Receive(carry);
            carried.Receive(carried.State(carriedId, EnvironmentTruthChestUnsealed, 4));
            Check(carriedChest.IsSealed && carried.environmentStates[carriedId].lastStatus == EnvironmentChestCarried,
                "carried source remains terminal");
            EtgMultiplayerPlugin pending = new EtgMultiplayerPlugin { IsClient = true };
            pending.Receive(pending.State(brokenId, EnvironmentTruthChestUnsealed, 1));
            pending.Receive(pending.State(brokenId, EnvironmentBroken, 2));
            Check(!pending.pendingEnvironmentReplays.ContainsKey(brokenId), "new break retires pending unseal");
        }

        private static void TestLateEntityAndScope()
        {
            Time.unscaledTime = 0;
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            Chest authored = host.AddChest();
            int id = EnvironmentId(EnvironmentChest, authored);
            host.Action(0).OnEnter();
            foreach (byte status in new byte[] { EnvironmentTruthChestUnsealed, EnvironmentOpened })
            {
                Time.unscaledTime = 0;
                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true };
                Chest neighbor = client.AddChest("TruthChest", 7);
                byte[] packet = client.State(id, status, 1);
                client.Receive(packet);
                for (int attempt = 1; attempt <= 8; attempt++)
                {
                    Time.unscaledTime = attempt * .25f;
                    client.DrainEnvironmentReplays(1);
                }
                Check(client.pendingEnvironmentReplays.ContainsKey(id) && neighbor.IsSealed,
                    "missing truth entity retains status " + status + " beyond hot retry budget");
                client.Receive(packet);
                Chest appeared = client.AddChest();
                Time.unscaledTime = 8;
                client.DrainEnvironmentReplays(1);
                Check(!appeared.IsSealed && !client.pendingEnvironmentReplays.ContainsKey(id)
                    && neighbor.IsSealed, "same revision settles exact late entity status " + status);
            }
            EtgMultiplayerPlugin stale = new EtgMultiplayerPlugin { IsClient = true };
            stale.Receive(Last(host.broadcasts));
            stale.myFloor++;
            Chest nextFloor = stale.AddChest();
            Time.unscaledTime += 1;
            stale.DrainEnvironmentReplays(1);
            Check(nextFloor.IsSealed && stale.pendingEnvironmentReplays.Count == 0,
                "deferred old-floor result cannot unlock new floor entity");
            EtgMultiplayerPlugin timeout = new EtgMultiplayerPlugin();
            timeout.Activate();
            Peer peer = new Peer();
            byte[] request = timeout.State(id, EnvironmentTruthChestUnsealed, 1);
            timeout.HandleEnvironmentRequest(request, peer);
            Time.unscaledTime += EnvironmentRequestTotalTimeout;
            timeout.TickHostEnvironmentRequests();
            Check(peer.environmentLedger.StatusOf(1) == EnvironmentAckUnknown && timeout.broadcasts.Count == 0,
                "missing host entity expires without fabricated application");
            timeout.HandleEnvironmentRequest(timeout.State(id, EnvironmentTruthChestUnsealed, 2), peer);
            timeout.hostFloorCounter++;
            timeout.TickHostEnvironmentRequests();
            Check(peer.environmentLedger.StatusOf(2) == EnvironmentAckUnknown,
                "queued request changing floor cannot retain Busy or apply");
            EtgMultiplayerPlugin expired = new EtgMultiplayerPlugin { IsClient = true };
            expired.AddChest();
            expired.Action(0).OnEnter();
            Time.unscaledTime += EnvironmentRequestTotalTimeout;
            expired.TickEnvironmentRequests();
            Check(expired.pendingEnvironmentRequests.Count == 0 && expired.environmentRequestExpired == 1,
                "request deadline remains failure without durable journal");
        }

        private static void TestCoop()
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            Chest chest = host.AddChest();
            int id = EnvironmentId(EnvironmentChest, chest);
            host.ChangeCoopChest(chest, true);
            host.world.Dungeon.Drain();
            Check(!chest.IsLocked && chest.IsSealed && EnvironmentId(EnvironmentChest, chest) == id,
                "native coop transform preserves frozen identity while moving geometry");
            host.Action(0).OnEnter();
            host.ChangeCoopChest(chest, false);
            host.world.Dungeon.Drain();
            Check(!chest.IsLocked && !chest.IsSealed, "native cached lock restore retains authoritative unseal");
            Chest ordinary = host.AddChest("ordinary_chest", 10);
            host.ChangeCoopChest(ordinary, true);
            host.world.Dungeon.Drain();
            host.ChangeCoopChest(ordinary, false);
            host.world.Dungeon.Drain();
            Check(ordinary.IsLocked && ordinary.IsSealed, "ordinary chest keeps native cached lock rule");
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true };
            Chest replica = client.AddChest();
            client.ChangeCoopChest(replica, true);
            client.world.Dungeon.Drain();
            client.Receive(client.State(id, EnvironmentOpened, 2));
            client.world.Dungeon.Drain();
            Time.unscaledTime += 1;
            client.DrainEnvironmentReplays(1);
            Check(replica.IsOpen && !replica.IsLocked && !replica.IsSealed,
                "Opened replay waits for native coop restore then opens visually");
            EtgMultiplayerPlugin interrupted = new EtgMultiplayerPlugin();
            Chest waiting = interrupted.AddChest();
            int waitingId = EnvironmentId(EnvironmentChest, waiting);
            interrupted.environmentStates[waitingId] = new EnvironmentState { id = waitingId, kind = EnvironmentChest,
                revision = 1, lastStatus = EnvironmentTruthChestUnsealed, truthChest = true };
            waiting.spriteAnimator.block = true;
            CoopChestTransform pending = interrupted.ChangeCoopChest(waiting, true);
            interrupted.world.Dungeon.Drain();
            IEnumerator stopped = pending.routine;
            interrupted.world.Dungeon.StopCoroutine(stopped);
            ((IDisposable)stopped).Dispose();
            Check(waiting.IsSealed && pending.routine == null,
                "disposing incomplete native transform does not pretend restoration completed");
        }

        private static void TestChestKeyEscrow()
        {
            Time.unscaledTime = 100f;
            var client = new EtgMultiplayerPlugin { IsClient = true };
            Chest chest = client.AddChest("normal_chest");
            chest.IsSealed = false;
            var player = new PlayerController();
            PlayerConsumables keys = player.carriedConsumables;
            keys.KeyBullets = keys.ResourcefulRatKeys = 4;
            int id = EnvironmentId(EnvironmentChest, chest);
            bool allowNative = ChestKeyInteractPrefix(chest, player);
            if (allowNative) chest.Unlock();
            Check(!allowNative && chest.IsLocked, "paid interaction cannot call native Unlock");
            Check(keys.KeyBullets == 3 && client.pendingEnvironmentSends.Count == 1 && client.sends.Count == 0,
                "successful enqueue precedes one normal debit");
            Check(!ChestKeyInteractPrefix(chest, player) && keys.KeyBullets == 3
                && client.pendingEnvironmentSends.Count == 1, "duplicate same chest cannot queue or debit twice");
            client.ClearPendingEnvironmentRequestsForObject(id, EnvironmentDamaged);
            Check(client.pendingEnvironmentSends.Count == 1, "object clear keeps queued escrow");
            client.TickEnvironmentRequests();
            uint txn = BitConverter.ToUInt32(Last(client.sends), 12);
            client.Receive(client.State(id, EnvironmentOpened, 1, EnvironmentChest, false));
            Check(client.pendingEnvironmentRequests.ContainsKey(txn) && keys.KeyBullets == 3,
                "Opened before ACK keeps sent escrow");
            DeliverChestAck(client, txn, EnvironmentAckBusy);
            DeliverChestAck(client, txn, EnvironmentLedgerRetryable);
            Check(client.pendingEnvironmentRequests.ContainsKey(txn) && keys.KeyBullets == 3,
                "Busy and invalid wire status do not settle escrow");
            DeliverChestAck(client, txn, EnvironmentAckTerminal);
            DeliverChestAck(client, txn, EnvironmentAckTerminal);
            Check(keys.KeyBullets == 4 && !client.HasChestKeyEscrow(txn), "Terminal restores exactly one normal key");

            Chest rat = client.AddChest("rat_chest", 8);
            rat.ChestIdentifier = Chest.SpecialChestIdentifier.RAT;
            rat.IsSealed = false;
            Check(!ChestKeyInteractPrefix(rat, player) && keys.ResourcefulRatKeys == 3 && keys.KeyBullets == 4,
                "rat lock draws only from the rat key balance");
            client.TickEnvironmentRequests();
            txn = BitConverter.ToUInt32(Last(client.sends), 12);
            DeliverChestAck(client, txn, EnvironmentAckApplied);
            DeliverChestAck(client, txn, EnvironmentAckUnknown);
            Check(keys.ResourcefulRatKeys == 3 && !client.HasChestKeyEscrow(txn), "Applied commits rat key once");
            ChestKeyInteractPrefix(rat, player);
            client.TickEnvironmentRequests();
            txn = BitConverter.ToUInt32(Last(client.sends), 12);
            DeliverChestAck(client, txn, EnvironmentAckUnknown);
            Check(keys.ResourcefulRatKeys == 3 && !client.HasChestKeyEscrow(txn), "Unknown refunds rat key");

            ChestKeyInteractPrefix(rat, player);
            client.TickEnvironmentRequests();
            Time.unscaledTime = 104.99f;
            client.TickEnvironmentRequests();
            Check(keys.ResourcefulRatKeys == 2 && client.chestKeyEscrows.Count == 1, "retries do not release escrow early");
            Time.unscaledTime = 105f;
            client.TickEnvironmentRequests();
            Check(keys.ResourcefulRatKeys == 3 && client.chestKeyEscrows.Count == 0,
                "5s from first send refunds despite retries");

            ChestKeyInteractPrefix(rat, player);
            client.link = LinkState.Connecting;
            client.TickEnvironmentRequests();
            Check(keys.ResourcefulRatKeys == 3 && client.pendingEnvironmentSends.Count == 0,
                "disconnect cancels and refunds unsent keys before dequeue");
            client.link = LinkState.Connected;
            ChestKeyInteractPrefix(rat, player);
            client.chestSendBlocked = true;
            client.TickEnvironmentRequests();
            Check(client.pendingEnvironmentSends.Count == 1 && client.pendingEnvironmentRequests.Count == 0,
                "refused handoff remains queued, not sent");
            Time.unscaledTime = 110f;
            client.TickEnvironmentRequests();
            Check(keys.ResourcefulRatKeys == 3 && client.pendingEnvironmentSends.Count == 0,
                "5s unsent expiry refunds without sending the stale open");
            client.chestSendBlocked = false;
            ChestKeyInteractPrefix(rat, player);
            client.FxResetChestRequests();
            Check(keys.ResourcefulRatKeys == 3 && client.pendingEnvironmentSends.Count == 0,
                "floor clear refunds unsent key and drops its packet");

            chest = client.AddChest("another_normal", 10);
            chest.IsSealed = false;
            byte[] filler = client.BuildEnvironmentRequestPacket(1, EnvironmentMinor, 1f, Vector2.zero, 99);
            for (int index = 0; index < PendingEnvironmentSendsCapacity; index++) client.pendingEnvironmentSends.Add(filler);
            Check(!ChestKeyInteractPrefix(chest, player) && keys.KeyBullets == 4 && client.chestKeyEscrows.Count == 0,
                "full queue cannot debit a key");
            client.pendingEnvironmentSends.Clear();
            drillOwnsChest = true;
            Check(!ChestKeyInteractPrefix(chest, player) && keys.KeyBullets == 4, "drill lock refuses ordinary escrow");
            drillOwnsChest = false;
            keys.InfiniteKeys = true;
            Check(ChestKeyInteractPrefix(chest, player), "infinite normal keys stay on native path");
            keys.InfiniteKeys = false;
            chest.LockAnimator.renderer.enabled = false;
            Check(ChestKeyInteractPrefix(chest, player), "free lock stays on native path");
            chest.LockAnimator.renderer.enabled = true;
            chest.IsSealed = true;
            Check(ChestKeyInteractPrefix(chest, player), "sealed chest stays on native path");
            chest.IsSealed = false;
            chest.IsLockBroken = true;
            Check(ChestKeyInteractPrefix(chest, player), "broken lock stays on native path");
            chest.IsLockBroken = false;
            chest.IsLocked = false;
            Check(ChestKeyInteractPrefix(chest, player) && keys.KeyBullets == 4 && client.chestKeyEscrows.Count == 0,
                "unlocked chest does not reserve a key");
            chest.IsLocked = true;
            client.TransportReady = false;
            Check(!ChestKeyInteractPrefix(chest, player) && keys.KeyBullets == 4 && client.chestKeyEscrows.Count == 0,
                "unavailable transport does not reserve a key");
            client.TransportReady = true;
            float keyOpens = GameStatsManager.Instance.keyOpens;
            ChestKeyInteractPrefix(chest, player);
            client.TickEnvironmentRequests();
            txn = BitConverter.ToUInt32(Last(client.sends), 12);
            DeliverChestAck(client, txn, EnvironmentAckApplied);
            DeliverChestAck(client, txn, EnvironmentAckApplied);
            Check(keys.KeyBullets == 3 && GameStatsManager.Instance.keyOpens == keyOpens + 1f,
                "Applied commits normal key and registers one native stat");
        }

        private static void DeliverChestAck(EtgMultiplayerPlugin client, uint txn, byte status)
        {
            byte[] ack = new byte[EnvironmentPacketSize];
            ack[6] = status;
            ack[7] = ProtocolRevision;
            BitConverter.GetBytes(txn).CopyTo(ack, 8);
            client.HandleEnvironmentAck(ack);
        }

        public static int Main()
        {
            Harmony harmony = new Harmony("etgm.truth-chest.offline");
            try
            {
                new EtgMultiplayerPlugin().InstallTruthChestHooks(harmony);
                harmony.Patch(AccessTools.Method(typeof(Chest), "Open"),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ChestOpenPostfix"));
                TestTiming();
                TestTransaction();
                TestPendingKinds();
                TestOpenBreakCarry();
                TestLateEntityAndScope();
                TestCoop();
                TestChestKeyEscrow();
            }
            catch (Exception error)
            {
                Console.WriteLine(error);
                Console.WriteLine("TRUTH-CHEST checks=" + checks + " failures=" + failures);
                return 2;
            }
            Console.WriteLine("TRUTH-CHEST checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
