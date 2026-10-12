using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // Floor-receipt fixture (#7 review rework).
    //
    // It drives the REAL floor consumer (AcceptFloorDescriptor / BuildFloorDescriptor, extracted verbatim
    // from src/EtgMultiplayerFloors.cs by tests/test_recovery_floor_receipt.ps1) and the REAL receipt
    // consumers (TickClientRecovery plus the whole EtgMultiplayerRecoveryCommit.cs). The Unity load
    // boundary cannot run offline, so the native coroutine's world swap is modelled here and the
    // readiness gate is fixture-controlled through EquipmentNative.FloorReady - never assumed true.
    public partial class EtgMultiplayerPlugin
    {
        // Satellite state the extracted AcceptFloorDescriptor touches. Values are inert models of the
        // product's own fields; the product method itself is unmodified and extracted byte-for-byte.
        private PlayerController networkRestartLockedPlayer;
        private bool networkRestartInputHeld;
        private byte lobbyLoadMembers;
        private bool lobbyGameplayBegun, lobbyGameplayBeginSeen;
        private float lobbyLoadDeadline, lobbyLoadStartedAt;
        private int sessionSeedCache;
        private float floorReadySendTimer;
        private bool hasPendingRoomSeal;
        private int floorTraceCount, floorLoadWaits;
        // Product values for the extracted BuildFloorDescriptor; the read-only sources that declare them
        // are outside this compile set (src/EtgMultiplayerMod.cs:49, src/EtgMultiplayerFloors.cs:12).
        private const uint Magic = 0x4D475445;
        private const byte MsgFloorDescriptor = 0x0B;

        private void TraceFloorTransition(string stage, bool terminal) { floorTraceCount++; }
        private void BeginBlankFloorNamespace(int oldFloor, int newFloor) { }
        private void ReleaseClientCheckpoint() { }
        private void ResetRemotePoseState(string reason) { }
        private void ResetCombatSession() { }
        private void ResetFloorDescriptors() { currentFloorDescriptor = null; }
        private void ClearEnemies() { }
        private void HoldLobbyLoadInput() { }
        private void InvalidateRemoteFloorPosition() { }
        private void BeginFloorTransitionTrace(FloorDescriptor floor) { floorTraceCount++; }
        private void BeginClientFloorWait(FloorDescriptor floor) { floorLoadWaits++; }
        private static bool FloorDestinationAvailable(FloorDescriptor floor, GameManager gm) { return true; }
        // Mirrors the product epoch reset (src/EtgMultiplayerReconnect.cs:310-323): a real epoch change
        // clears the client recovery flags, so a completed receipt can never survive into a new session.
        // Satellite resets outside this compile set (npc contributions, host continuation, protection)
        // are represented by clearing the flags this fixture owns.
        private void ResetClientRecoveryForEpoch(uint epoch)
        {
            if (!((sessionStarted && epoch != sessionEpoch)
                || (pendingClientJournal != null && pendingClientJournal.epoch != epoch))) return;
            clientRecoveryRequired = clientRecoveryApplied = false;
            ClearClientInventoryPreparation();
            clientHostResumeRequired = false;
            pendingClientJournal = null;
        }
        private static class BossRushRoutes
        {
            public static bool ValidDestination(byte mode, int nextIndex, string scene) { return true; }
        }
        private static class FoyerLobbyRules
        {
            public static int Count(byte members) { return members & 0x0F; }
        }

        private static void FloorRequire(bool ok, string message)
        { if (!ok) throw new InvalidOperationException(message); }

        private static string FloorState(EtgMultiplayerPlugin p)
        {
            return PostState(p) + " myFloor=" + p.myFloor + " loading=" + (p.clientLoadingFloor != null)
                + " nativeReady=" + EquipmentNative.FloorReady + " traces=" + p.floorTraceCount
                + " waits=" + p.floorLoadWaits;
        }

        // A ready client scene whose recovery already completed (one pending drop, grants {77}).
        private static EtgMultiplayerPlugin FloorScene()
        {
            EtgMultiplayerPlugin p = PostScene(1, false);
            p.TickClientRecovery(0.1f);
            FloorRequire(p.clientRecoveryApplied && p.handshakes == 1 && EquipmentNative.Mounts == 1,
                "The floor-receipt scene did not start from a completed restore. " + FloorState(p));
            return p;
        }

        // Drives the real consumer with a real descriptor packet for one later generation.
        private static void FloorAccept(EtgMultiplayerPlugin p, int generation)
        {
            FloorDescriptor floor = new FloorDescriptor();
            floor.epoch = p.sessionEpoch; floor.generation = generation; floor.seed = 4242;
            floor.nextIndex = 0; floor.scene = "tt_mines";
            byte[] packet = BuildFloorDescriptor(floor);
            int before = p.myFloor;
            p.AcceptFloorDescriptor(packet);
            FloorDescriptor accepted = p.currentFloorDescriptor as FloorDescriptor;
            FloorRequire(accepted != null && accepted.generation == generation && accepted.epoch == floor.epoch
                && accepted.scene == floor.scene && accepted.seed == floor.seed && p.myFloor == generation
                && p.clientLoadingFloor == null && p.myFloor > before,
                "The real floor consumer did not accept the descriptor. " + FloorState(p));
        }

        // The anchored receipt for the live player; null when no attempt is stored (or its owner was
        // replaced). Renewal swaps the dictionary entry for a fresh object, so reference identity is the
        // direct observation that no renewal happened.
        private static ClientJournalRestore FloorReceipt(EtgMultiplayerPlugin p)
        {
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            ClientJournalRestore receipt;
            if (player == null || !p.clientJournalRestores.TryGetValue(player, out receipt)) return null;
            return receipt;
        }

        // The native floor load cannot run here: this models the Unity coroutine's world swap (a new
        // Dungeon and data, exactly what a real floor transition produces) and then sets the readiness
        // gate explicitly, so the load gate is exercised instead of assumed.
        private static void FloorWorldLoaded(EtgMultiplayerPlugin p, bool ready)
        {
            GameManager.Instance.Dungeon = new Dungeon();
            GameManager.Instance.Dungeon.data = new Dungeonator.DungeonData();
            // The native load coroutine cannot run offline; its completion is modelled exactly as the
            // product records it (src/EtgMultiplayerFloors.cs:697 lastFollowedFloor = clientLoadingFloor.generation,
            // src/EtgMultiplayerMod.cs:3028): the followed floor reaches the accepted generation. The
            // readiness gate itself is then controlled through EquipmentNative.FloorReady.
            p.lastFollowedFloor = p.myFloor;
            EquipmentNative.FloorReady = ready;
        }

        private static List<KeyValuePair<string, Action>> FloorReceiptCases()
        {
            List<KeyValuePair<string, Action>> cases = new List<KeyValuePair<string, Action>>();
            cases.Add(new KeyValuePair<string, Action>("floor-receipt-real-accept-renews-completed-receipt", () => {
                EtgMultiplayerPlugin p = FloorScene();
                int mounts = EquipmentNative.Mounts, commands = EquipmentNative.Commands;
                int attempts = EquipmentNative.DropAttempts;
                FloorAccept(p, p.myFloor + 1);
                FloorWorldLoaded(p, true);
                p.TickClientRecovery(0.1f);
                p.TickClientRecovery(0.1f);
                FloorRequire(p.clientRecoveryApplied && p.handshakes == 2
                    && EquipmentNative.Mounts == mounts && EquipmentNative.Commands == commands
                    && EquipmentNative.DropAttempts == attempts && p.pendingDrops.Count == 1
                    && p.completedPickupGrants.SetEquals(new[] { 77 }),
                    "A completed receipt was not renewed after a real floor acceptance. " + FloorState(p));
                p.TickClientRecovery(0.1f);
                p.TickClientRecovery(0.3f);
                FloorRequire(p.clientRecoveryApplied && p.handshakes == 3 && EquipmentNative.Mounts == mounts
                    && p.pendingDrops.Count == 1,
                    "The renewed receipt did not stay committed on the new world. " + FloorState(p));
            }));
            cases.Add(new KeyValuePair<string, Action>("floor-receipt-holds-then-renews-on-load-gate", () => {
                EtgMultiplayerPlugin p = FloorScene();
                int mounts = EquipmentNative.Mounts, commands = EquipmentNative.Commands;
                ClientJournalRestore anchored = FloorReceipt(p);
                FloorAccept(p, p.myFloor + 1);
                FloorWorldLoaded(p, false);
                p.TickClientRecovery(0.1f);
                p.TickClientRecovery(0.1f);
                // The accepted generation is settled, but the native load gate is closed: no renewal, no
                // acknowledgement, and the anchored receipt must be the very same object.
                FloorRequire(p.handshakes == 1 && EquipmentNative.Mounts == mounts
                    && EquipmentNative.Commands == commands && p.pendingDrops.Count == 1
                    && ReferenceEquals(FloorReceipt(p), anchored),
                    "A receipt was renewed while the native floor was not ready. " + FloorState(p));
                // Opening the gate on that same world must let the very same attempt resume, so the gate is
                // proven to be a gate instead of a permanent refusal.
                EquipmentNative.FloorReady = true;
                p.TickClientRecovery(0.1f);
                p.TickClientRecovery(0.1f);
                FloorRequire(p.clientRecoveryApplied && p.handshakes == 2 && EquipmentNative.Mounts == mounts
                    && EquipmentNative.Commands == commands && !ReferenceEquals(FloorReceipt(p), anchored)
                    && FloorReceipt(p) != null && FloorReceipt(p).floor == p.myFloor,
                    "Opening the load gate did not resume the anchored receipt. " + FloorState(p));
            }));
            cases.Add(new KeyValuePair<string, Action>("floor-receipt-rejects-descriptor-swap-without-generation", () => {
                EtgMultiplayerPlugin p = FloorScene();
                int mounts = EquipmentNative.Mounts, commands = EquipmentNative.Commands;
                p.currentFloorDescriptor = new FloorDescriptor();
                FloorWorldLoaded(p, true);
                p.TickClientRecovery(0.1f);
                p.TickClientRecovery(0.1f);
                FloorRequire(!p.clientRecoveryApplied && p.handshakes == 1 && EquipmentNative.Mounts == mounts
                    && EquipmentNative.Commands == commands && p.pendingDrops.Count == 1,
                    "A same-generation descriptor swap was mistaken for a floor advance. " + FloorState(p));
            }));
            cases.Add(new KeyValuePair<string, Action>("floor-receipt-rejects-rollback-to-older-generation", () => {
                EtgMultiplayerPlugin p = FloorScene();
                int mounts = EquipmentNative.Mounts, commands = EquipmentNative.Commands;
                ClientJournalRestore anchored = FloorReceipt(p);
                p.myFloor = p.myFloor - 1;
                p.lastFollowedFloor = p.myFloor;
                p.currentFloorDescriptor = new FloorDescriptor();
                FloorWorldLoaded(p, true);
                p.TickClientRecovery(0.1f);
                p.TickClientRecovery(0.1f);
                // A rolled back generation stops the tick path before it can re-anchor anything: the
                // stored receipt must be the very same object, still anchored to the accepted floor.
                FloorRequire(p.handshakes == 1 && EquipmentNative.Mounts == mounts
                    && EquipmentNative.Commands == commands && p.pendingDrops.Count == 1
                    && anchored != null && anchored.completed && !anchored.failed
                    && ReferenceEquals(FloorReceipt(p), anchored) && anchored.floor == 1,
                    "A receipt was renewed onto a rolled back floor generation. " + FloorState(p));
            }));
            cases.Add(new KeyValuePair<string, Action>("floor-receipt-rejects-changed-admitted-identity", () => {
                EtgMultiplayerPlugin p = FloorScene();
                int mounts = EquipmentNative.Mounts, commands = EquipmentNative.Commands;
                FloorAccept(p, p.myFloor + 1);
                FloorWorldLoaded(p, true);
                p.remotePlayers[0].participantId = Guid.NewGuid();
                p.TickClientRecovery(0.1f);
                p.TickClientRecovery(0.1f);
                FloorRequire(!p.clientRecoveryApplied && p.handshakes == 1 && EquipmentNative.Mounts == mounts
                    && EquipmentNative.Commands == commands && p.pendingDrops.Count == 1,
                    "A receipt was renewed onto a replaced admitted host identity. " + FloorState(p));
            }));
            cases.Add(new KeyValuePair<string, Action>("floor-receipt-rejects-changed-origin-binding", () => {
                EtgMultiplayerPlugin p = FloorScene();
                int mounts = EquipmentNative.Mounts, commands = EquipmentNative.Commands;
                FloorAccept(p, p.myFloor + 1);
                FloorWorldLoaded(p, true);
                p.localOriginBinding++;
                p.TickClientRecovery(0.1f);
                p.TickClientRecovery(0.1f);
                FloorRequire(!p.clientRecoveryApplied && p.handshakes == 1 && EquipmentNative.Mounts == mounts
                    && EquipmentNative.Commands == commands && p.pendingDrops.Count == 1,
                    "A receipt was renewed into a new client origin binding. " + FloorState(p));
            }));
            cases.Add(new KeyValuePair<string, Action>("floor-receipt-rejects-changed-player", () => {
                EtgMultiplayerPlugin p = FloorScene();
                int mounts = EquipmentNative.Mounts, commands = EquipmentNative.Commands;
                FloorAccept(p, p.myFloor + 1);
                FloorWorldLoaded(p, true);
                GameManager.Instance.PrimaryPlayer = new PlayerController();
                p.TickClientRecovery(0.1f);
                p.TickClientRecovery(0.1f);
                FloorRequire(!p.clientRecoveryApplied && EquipmentNative.Mounts == mounts
                    && EquipmentNative.Commands == commands && p.pendingDrops.Count == 1
                    && p.clientJournalRestores.Count == 1,
                    "A receipt was renewed onto a fresh player instance. " + FloorState(p));
            }));
            cases.Add(new KeyValuePair<string, Action>("floor-receipt-rejects-new-session-epoch", () => {
                EtgMultiplayerPlugin p = FloorScene();
                int mounts = EquipmentNative.Mounts, commands = EquipmentNative.Commands;
                FloorDescriptor floor = new FloorDescriptor();
                floor.epoch = p.sessionEpoch + 1; floor.generation = 1; floor.seed = 99;
                floor.nextIndex = 0; floor.scene = "tt_castle";
                p.AcceptFloorDescriptor(BuildFloorDescriptor(floor));
                FloorWorldLoaded(p, true);
                p.TickClientRecovery(0.1f);
                p.TickClientRecovery(0.1f);
                FloorRequire(!p.clientRecoveryApplied && p.handshakes == 1 && EquipmentNative.Mounts == mounts
                    && EquipmentNative.Commands == commands,
                    "A receipt survived into a new session epoch. " + FloorState(p));
            }));
            cases.Add(new KeyValuePair<string, Action>("floor-receipt-keeps-failed-attempt-refused", () => {
                EtgMultiplayerPlugin p = PostScene(1, false);
                EquipmentNative.Fault = "drop-state";
                p.TickClientRecovery(0.1f);
                EquipmentNative.Fault = null;
                FloorRequire(!p.clientRecoveryApplied && EquipmentNative.Mounts == 1 && p.handshakes == 0,
                    "The quarantined control did not fail closed. " + FloorState(p));
                FloorAccept(p, p.myFloor + 1);
                FloorWorldLoaded(p, true);
                p.TickClientRecovery(0.1f);
                p.TickClientRecovery(0.1f);
                FloorRequire(!p.clientRecoveryApplied && EquipmentNative.Mounts == 1 && p.handshakes == 0,
                    "A failed native attempt became renewable after a floor advance. " + FloorState(p));
            }));
            cases.Add(new KeyValuePair<string, Action>("floor-receipt-ignores-same-generation-packet", () => {
                EtgMultiplayerPlugin p = FloorScene();
                FloorDescriptor before = (FloorDescriptor)p.currentFloorDescriptor;
                int floorBefore = p.myFloor;
                int mounts = EquipmentNative.Mounts;
                FloorDescriptor replay = new FloorDescriptor();
                replay.epoch = p.sessionEpoch; replay.generation = p.myFloor; replay.seed = 7;
                replay.nextIndex = 0; replay.scene = "tt_castle";
                p.AcceptFloorDescriptor(BuildFloorDescriptor(replay));
                FloorRequire(ReferenceEquals(p.currentFloorDescriptor, before) && p.myFloor == floorBefore
                    && p.clientRecoveryApplied && EquipmentNative.Mounts == mounts,
                    "A replayed same-generation packet disturbed the live floor receipt. " + FloorState(p));
            }));
            return cases;
        }

        public static int RunFloorReceiptCases()
        {
            int checks = 0, failures = 0;
            foreach (KeyValuePair<string, Action> test in FloorReceiptCases())
            {
                checks++;
                try { test.Value(); Console.WriteLine("PASS " + test.Key); }
                catch (Exception error)
                {
                    failures++;
                    Console.WriteLine("FAIL " + test.Key + " :: " + error.GetType().Name + ": " + error.Message);
                }
            }
            Console.WriteLine("RECOVERY-FLOOR-RECEIPT checks=" + checks + " failures=" + failures
                + " native=fixture unity=0 floors=product dropWire=fixture");
            return failures == 0 ? 0 : 1;
        }
    }

    // csc -main entry point. The plugin partial class already declares the shared RecoveryPluginTests
    // Main fixture entry, so this suite gets its own namespace-level class like the other recovery fixtures.
    public static class RecoveryFloorReceiptTests
    { public static int Main() { return EtgMultiplayerPlugin.RunFloorReceiptCases(); } }
}

public sealed partial class GameManager
{
    // The extracted AcceptFloorDescriptor consults gm.dungeonFloors before its destination gate; the
    // offline fixture models a populated floor list so that gate is executed instead of skipped.
    public List<string> dungeonFloors = new List<string> { "tt_foyer", "tt_castle", "tt_mines" };
}
