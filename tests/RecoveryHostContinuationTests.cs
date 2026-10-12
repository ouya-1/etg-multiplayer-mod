using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static int HostContinuationCases()
        {
            foreach (string fault in new[] { "checkpoint-stats", "checkpoint-context", "next-level", "floor-load" })
            {
                EtgMultiplayerPlugin p = EquipmentScene(2, "host");
                EquipmentNative.Fault = fault;
                p.TickHostContinuation();
                int clears = EquipmentNative.Clears, mounts = EquipmentNative.Mounts;
                int commands = EquipmentNative.Commands;
                Check(clears == 1 && mounts == 1 && p.hostContinuationPending
                    && p.hostContinuationRestores == 0 && p.recoveryError.Contains("native-fault:" + fault),
                    "host-continuation-" + fault + "-observed-after-real-inventory");
                EquipmentNative.Fault = null;
                for (int i = 0; i < 3; i++) p.TickHostContinuation();
                Check(EquipmentNative.Clears == clears && EquipmentNative.Mounts == mounts
                    && EquipmentNative.Commands == commands && p.hostContinuationPending
                    && p.hostContinuationRestores == 0 && p.protection > 0,
                    "host-continuation-" + fault + "-failed-attempt-cannot-replay-or-release");
            }
            {
                EtgMultiplayerPlugin p = EquipmentScene(2, "host");
                int nestedCommands = -1;
                EquipmentNative.OnStep = step => {
                    if (step != "checkpoint-context") return;
                    EquipmentNative.OnStep = null;
                    int commands = EquipmentNative.Commands;
                    p.TickHostContinuation();
                    nestedCommands = EquipmentNative.Commands - commands;
                };
                p.TickHostContinuation();
                Check(nestedCommands == 0 && EquipmentNative.Clears == 1 && EquipmentNative.Mounts == 1,
                    "host-continuation-native-callback-reentry-is-inert");
            }
            foreach (string boundary in new[] { "player", "epoch", "participant", "checkpoint", "stopped" })
            {
                EtgMultiplayerPlugin p = EquipmentScene(2, "host");
                int commandsAtRetirement = -1;
                EquipmentNative.OnStep = step => {
                    if (step != "checkpoint-context") return;
                    EquipmentNative.OnStep = null;
                    if (boundary == "player") GameManager.Instance.PrimaryPlayer = new PlayerController();
                    if (boundary == "epoch") p.sessionEpoch++;
                    if (boundary == "participant") p.participantId = Guid.NewGuid();
                    if (boundary == "checkpoint") p.continuingHostCheckpoint = new HostCheckpoint();
                    if (boundary == "stopped") p.sessionStarted = false;
                    commandsAtRetirement = EquipmentNative.Commands;
                };
                p.TickHostContinuation();
                Check(commandsAtRetirement >= 0 && EquipmentNative.Commands == commandsAtRetirement
                    && !p.hostContinuationPrepared && p.hostContinuationRestores == 0,
                    "host-continuation-retired-" + boundary + "-stops-native-work");
            }
            {
                EtgMultiplayerPlugin p = EquipmentScene(2, "host");
                p.TickHostContinuation();
                int commands = EquipmentNative.Commands;
                p.TickHostContinuation();
                p.TickHostContinuation();
                Check(EquipmentNative.Clears == 1 && EquipmentNative.Mounts == 1
                    && EquipmentNative.Commands == commands + 2 && !p.hostContinuationPending
                    && p.hostContinuationRestores == 1,
                    "host-continuation-success-publishes-once");
            }
            {
                EtgMultiplayerPlugin p = EquipmentScene(2, "host");
                p.TickHostContinuation();
                EquipmentNative.Fault = "release-protection";
                bool escaped = false;
                try { p.TickHostContinuation(); } catch { escaped = true; }
                int commands = EquipmentNative.Commands;
                EquipmentNative.Fault = null;
                p.TickHostContinuation();
                p.TickHostContinuation();
                Check(!escaped && p.hostContinuationPending && p.hostContinuationRestores == 0
                    && p.recoveryError.Contains("native-fault:release-protection")
                    && p.protection > 0 && EquipmentNative.Commands == commands,
                    "host-continuation-release-failure-is-protected-unpublished-and-inert");
            }
            {
                EtgMultiplayerPlugin p = EquipmentScene(2, "host");
                p.TickHostContinuation();
                bool staged = false;
                EquipmentNative.OnStep = step => {
                    if (step != "release-protection") return;
                    EquipmentNative.OnStep = null;
                    int commands = EquipmentNative.Commands;
                    staged = p.hostContinuationPending && p.hostContinuationRestores == 0;
                    p.TickHostContinuation();
                    staged &= commands == EquipmentNative.Commands && p.hostContinuationPending
                        && p.hostContinuationRestores == 0;
                };
                p.TickHostContinuation();
                Check(staged && !p.hostContinuationPending && p.hostContinuationRestores == 1,
                    "host-continuation-release-callback-reentry-sees-staged-state");
            }
            foreach (string boundary in new[] { "player", "epoch", "participant", "checkpoint", "stopped" })
            {
                EtgMultiplayerPlugin p = EquipmentScene(2, "host");
                p.TickHostContinuation();
                int commandsAtRetirement = -1;
                EquipmentNative.OnStep = step => {
                    if (step != "release-protection") return;
                    EquipmentNative.OnStep = null;
                    if (boundary == "player") GameManager.Instance.PrimaryPlayer = new PlayerController();
                    if (boundary == "epoch") p.sessionEpoch++;
                    if (boundary == "participant") p.participantId = Guid.NewGuid();
                    if (boundary == "checkpoint") p.continuingHostCheckpoint = new HostCheckpoint();
                    if (boundary == "stopped") p.sessionStarted = false;
                    commandsAtRetirement = EquipmentNative.Commands;
                };
                p.TickHostContinuation();
                Check(commandsAtRetirement >= 0 && EquipmentNative.Commands == commandsAtRetirement
                    && p.hostContinuationPending && p.hostContinuationRestores == 0,
                    "host-continuation-release-retired-" + boundary + "-cannot-publish");
            }
            foreach (bool nativeLoadFollows in new[] { false, true })
            {
                foreach (string fault in new[] { "checkpoint-stats", "checkpoint-context", "floor-entry", "coop-floor" })
                {
                    if (nativeLoadFollows && fault == "floor-entry") continue;
                    EtgMultiplayerPlugin p = CheckpointClientScene();
                    EquipmentNative.Fault = fault;
                    bool prepared = p.PrepareHostContinuationForFloorLoad(nativeLoadFollows);
                    int commands = EquipmentNative.Commands;
                    EquipmentNative.Fault = null;
                    bool retry = p.PrepareHostContinuationForFloorLoad(nativeLoadFollows);
                    Check(!prepared && !retry && !p.clientHostResumePrepared && p.clientHostResumeRestores == 0
                        && EquipmentNative.Clears == 1 && EquipmentNative.Mounts == 1
                        && EquipmentNative.Commands == commands,
                        "client-checkpoint-" + nativeLoadFollows + "-" + fault + "-cannot-replay");
                }
                {
                    EtgMultiplayerPlugin p = CheckpointClientScene();
                    bool prepared = p.PrepareHostContinuationForFloorLoad(nativeLoadFollows);
                    int commands = EquipmentNative.Commands;
                    bool repeated = p.PrepareHostContinuationForFloorLoad(nativeLoadFollows);
                    Check(prepared && repeated && p.clientHostResumePrepared && p.clientHostResumeRestores == 1
                        && EquipmentNative.Clears == 1 && EquipmentNative.Mounts == 1
                        && EquipmentNative.Commands == commands,
                        "client-checkpoint-" + nativeLoadFollows + "-success-publishes-once");
                }
            }
            foreach (string boundary in new[] { "wire", "run", "binding", "role", "inventory", "consumables",
                "health", "dungeon", "data", "descriptor", "loading", "floor", "host-floor", "followed-floor",
                "checkpoint-bytes", "saved-owner", "saved-slot", "transport", "transport-binding",
                "transport-generation", "identity", "identity-binding", "identity-generation", "manual-peer" })
            {
                EtgMultiplayerPlugin p = CheckpointClientScene();
                int commandsAtRetirement = -1;
                EquipmentNative.OnStep = step => {
                    if (step != "checkpoint-context") return;
                    EquipmentNative.OnStep = null;
                    PlayerController owner = GameManager.Instance.PrimaryPlayer;
                    if (boundary == "wire") p.wireSessionId = Guid.NewGuid();
                    if (boundary == "run") p.runId = Guid.NewGuid();
                    if (boundary == "binding") p.localOriginBinding++;
                    if (boundary == "role") p.hosting = true;
                    if (boundary == "inventory") owner.inventory = new Inventory();
                    if (boundary == "consumables") owner.carriedConsumables = new Consumables();
                    if (boundary == "health") owner.healthHaver = new HealthHaver();
                    if (boundary == "dungeon") GameManager.Instance.Dungeon =
                        new Dungeon { data = GameManager.Instance.Dungeon.data };
                    if (boundary == "data") GameManager.Instance.Dungeon.data = new Dungeonator.DungeonData();
                    if (boundary == "descriptor") p.currentFloorDescriptor = new FloorDescriptor();
                    if (boundary == "loading") p.clientLoadingFloor = new object();
                    if (boundary == "floor") p.myFloor++;
                    if (boundary == "host-floor") p.hostFloorCounter++;
                    if (boundary == "followed-floor") p.lastFollowedFloor++;
                    if (boundary == "checkpoint-bytes") p.clientHostCheckpoint.layout++;
                    if (boundary == "saved-owner") p.clientHostCheckpoint.players[p.mySlot].identity = Guid.NewGuid();
                    if (boundary == "saved-slot") p.clientHostCheckpoint.players[p.mySlot].slot++;
                    if (boundary == "transport") p.peers[p.manualPeer] = new Peer();
                    if (boundary == "transport-binding") p.peers[p.manualPeer].originBinding++;
                    if (boundary == "transport-generation") p.peers[p.manualPeer].connectionGeneration++;
                    if (boundary == "identity") p.remotePlayers[0] = new Peer();
                    if (boundary == "identity-binding") p.remotePlayers[0].originBinding++;
                    if (boundary == "identity-generation") p.remotePlayers[0].connectionGeneration++;
                    if (boundary == "manual-peer") p.manualPeer = 20;
                    commandsAtRetirement = EquipmentNative.Commands;
                };
                bool prepared = p.PrepareHostContinuationForFloorLoad(false);
                Check(!prepared && !p.clientHostResumePrepared && p.clientHostResumeRestores == 0
                    && commandsAtRetirement >= 0 && EquipmentNative.Commands == commandsAtRetirement,
                    "client-checkpoint-retired-" + boundary + "-stops-native-work");
            }
            {
                EtgMultiplayerPlugin p = CheckpointClientScene();
                p.runId = Guid.Empty;
                Check(p.PrepareHostContinuationForFloorLoad(false) && p.clientHostResumeRestores == 1,
                    "client-checkpoint-empty-client-run-id-remains-supported");
            }
            {
                EtgMultiplayerPlugin p = CheckpointClientScene();
                bool first = p.PrepareHostContinuationForFloorLoad(false);
                int commands = EquipmentNative.Commands;
                HostCheckpoint original = p.clientHostCheckpoint;
                p.clientHostCheckpoint = new HostCheckpoint {
                    id = original.id, host = original.host, epoch = original.epoch, layout = original.layout
                };
                p.clientHostCheckpoint.players[p.mySlot] = original.players[p.mySlot];
                p.clientHostResumePrepared = false;
                bool duplicate = p.PrepareHostContinuationForFloorLoad(false);
                Check(first && !duplicate && p.clientHostResumeRestores == 1 && EquipmentNative.Commands == commands,
                    "client-checkpoint-decoded-duplicate-cannot-replay-completed-native-restore");
            }
            {
                EtgMultiplayerPlugin p = CheckpointClientScene();
                bool first = p.PrepareHostContinuationForFloorLoad(false);
                p.clientHostCheckpoint = new HostCheckpoint { host = p.ParticipantForSlot(0), epoch = p.sessionEpoch };
                p.clientHostCheckpoint.players[p.mySlot] = new CheckpointPlayer {
                    inventory = p.pendingClientJournal.inventory, identity = p.participantId, slot = p.mySlot
                };
                p.clientHostResumePrepared = false;
                bool next = p.PrepareHostContinuationForFloorLoad(false);
                Check(first && next && p.clientHostResumeRestores == 2 && EquipmentNative.Clears == 2,
                    "client-checkpoint-distinct-completed-checkpoint-remains-restorable");
            }
            foreach (string replacement in new[] { "conflicting-duplicate", "mutated-old-id", "new-epoch" })
            {
                EtgMultiplayerPlugin p = CheckpointClientScene();
                bool first = p.PrepareHostContinuationForFloorLoad(false);
                HostCheckpoint original = p.clientHostCheckpoint;
                Guid id = original.id;
                if (replacement == "mutated-old-id") original.id = Guid.NewGuid();
                if (replacement == "new-epoch") p.sessionEpoch++;
                p.clientHostCheckpoint = new HostCheckpoint {
                    id = id, host = original.host, epoch = p.sessionEpoch,
                    layout = replacement == "conflicting-duplicate" ? original.layout + 1 : original.layout
                };
                p.clientHostCheckpoint.players[p.mySlot] = original.players[p.mySlot];
                p.clientHostResumePrepared = false;
                bool next = p.PrepareHostContinuationForFloorLoad(false);
                bool newEpoch = replacement == "new-epoch";
                Check(first && next == newEpoch && p.clientHostResumeRestores == (newEpoch ? 2 : 1)
                    && EquipmentNative.Clears == (newEpoch ? 2 : 1),
                    "client-checkpoint-" + replacement + "-uses-captured-semantic-identity");
            }
            {
                EtgMultiplayerPlugin p = EquipmentScene(2, "host");
                PlayerController first = GameManager.Instance.PrimaryPlayer;
                bool bounded = true;
                EquipmentNative.Fault = "checkpoint-context";
                for (int i = 0; i < 9; i++)
                {
                    if (i > 0) GameManager.Instance.PrimaryPlayer = new PlayerController();
                    p.TickHostContinuation();
                    bounded &= EquipmentNative.Clears == Math.Min(i + 1, 8) && p.hostContinuationRestores == 0;
                }
                Check(bounded && p.recoveryError.Contains("Too many incomplete native checkpoint restores."),
                    "host-continuation-failed-actor-capacity-is-bounded-before-native-work");
                first.destroyed = true;
                p.TickHostContinuation();
                Check(EquipmentNative.Clears == 9 && p.hostContinuationRestores == 0,
                    "host-continuation-destroyed-actor-reclaims-capacity-without-replaying-live-owner");
            }
            Console.WriteLine("CHECKS " + checks + " FAILURES " + failures);
            return failures == 0 ? 0 : 1;
        }

        private static EtgMultiplayerPlugin CheckpointClientScene()
        {
            EtgMultiplayerPlugin p = EquipmentScene(2, "client");
            p.clientHostResumeRequired = true;
            p.clientHostCheckpoint = new HostCheckpoint { host = p.ParticipantForSlot(0), epoch = p.sessionEpoch };
            p.clientHostCheckpoint.players[p.mySlot] = new CheckpointPlayer {
                inventory = p.pendingClientJournal.inventory, identity = p.participantId, slot = p.mySlot
            };
            return p;
        }
    }
    public static class RecoveryHostContinuationTests
    {
        public static int Main() { return EtgMultiplayerPlugin.HostContinuationCases(); }
    }
}
