using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void PostCase(string name, Action test)
        {
            checks++;
            try { test(); Console.WriteLine("PASS " + name); }
            catch (Exception error)
            {
                failures++;
                Console.WriteLine("FAIL " + name + " :: " + error.GetType().Name + ": " + error.Message);
            }
        }

        private static void PostRequire(bool ok, string message)
        { if (!ok) throw new InvalidOperationException(message); }

        // Observed receipt state for the floor-generation renewal cases; diagnostics only.
        private static string PostState(EtgMultiplayerPlugin p)
        {
            List<string> grants = new List<string>();
            foreach (int grant in p.completedPickupGrants) grants.Add(grant.ToString());
            grants.Sort();
            string markers = "receipt=none";
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            ClientJournalRestore restore;
            if (player != null && p.clientJournalRestores.TryGetValue(player, out restore))
            {
                markers = "completed=" + restore.completed + " failed=" + restore.failed
                    + " settled=" + (p.clientLoadingFloor == null && p.lastFollowedFloor == p.myFloor)
                    + " forward=" + (p.myFloor >= restore.floor && p.currentFloorDescriptor != null
                        && !ReferenceEquals(p.currentFloorDescriptor, restore.descriptor))
                    + " income=" + p.incomeBaselineInstalled + "/" + p.incomeWalletRestored
                    + " walletRef=" + ReferenceEquals(p.LocalWallet(), restore.wallet)
                    + " vitalsRef=" + ReferenceEquals(p.localVitals,
                        restore.vitals == null ? restore.vitalsOwner : restore.vitals)
                    + " receiptFloor=" + restore.floor;
            }
            return "applied=" + p.clientRecoveryApplied + " handshakes=" + p.handshakes
                + " mounts=" + EquipmentNative.Mounts + " commands=" + EquipmentNative.Commands
                + " dropAttempts=" + EquipmentNative.DropAttempts + " pendingDrops=" + p.pendingDrops.Count
                + " grants=[" + string.Join(",", grants.ToArray()) + "] " + markers;
        }

        private static EtgMultiplayerPlugin PostScene(int drops, bool prepared)
        {
            EtgMultiplayerPlugin p = EquipmentScene(2, prepared ? "preload" : "client");
            p.pendingClientJournal.nextDrop = drops + 1;
            for (int i = 1; i <= drops; i++)
            {
                byte[] packet = new byte[WorldEnvelopeSize + 45];
                packet[4] = MsgWorldEnvelope; packet[WorldEnvelopeSize + 4] = MsgPickupDrop;
                Array.Copy(BitConverter.GetBytes(p.sessionEpoch), 0, packet, 8, 4);
                Array.Copy(BitConverter.GetBytes((ushort)p.pendingClientJournal.floor), 0, packet, WorldEnvelopeSize + 5, 2);
                Array.Copy(BitConverter.GetBytes(i), 0, packet, WorldEnvelopeSize + 8, 4);
                Array.Copy(p.participantId.ToByteArray(), 0, packet, WorldEnvelopeSize + 24, 16);
                packet[WorldEnvelopeSize + 40] = 1;
                Array.Copy(BitConverter.GetBytes(1), 0, packet, WorldEnvelopeSize + 41, 4);
                p.pendingClientJournal.drops.Add(new RecoveryDrop { operation = i, packet = packet });
            }
            p.completedPickupGrants.Add(99);
            p.lastFollowedFloor = p.myFloor;
            EquipmentNative.FloorCell = true;
            return p;
        }

        private static void TryPostRestore(EtgMultiplayerPlugin p)
        { try { p.RestoreClientJournal(p.pendingClientJournal); } catch (Exception) { } }

        private static void PostFault(string step)
        {
            EtgMultiplayerPlugin p = PostScene(2, false);
            EquipmentNative.Fault = step;
            p.TickClientRecovery(0.1f);
            int mounts = EquipmentNative.Mounts, drops = EquipmentNative.DropAttempts;
            EquipmentNative.Fault = null;
            p.TickClientRecovery(0.1f);
            PostRequire(mounts == 1 && EquipmentNative.Mounts == mounts
                && EquipmentNative.DropAttempts == drops && !p.clientRecoveryApplied && p.handshakes == 0,
                "A post-inventory failure was replayed or acknowledged.");
        }

        private static void PostPreflightFault(string step)
        {
            EtgMultiplayerPlugin p = PostScene(1, false);
            EquipmentNative.Fault = step;
            p.TickClientRecovery(0.1f);
            PostRequire(EquipmentNative.Mounts == 0 && EquipmentNative.DropAttempts == 0
                && !p.clientRecoveryApplied && p.handshakes == 0 && p.completedPickupGrants.Contains(99),
                "NPC validation happened after native mutation or published the new journal.");
            EquipmentNative.Fault = null;
            p.TickClientRecovery(0.1f);
            PostRequire(p.clientRecoveryApplied && p.handshakes == 1 && EquipmentNative.Mounts == 1,
                "A pre-native validation failure consumed the native attempt.");
        }

        private static void PostRetirement(string field)
        {
            EtgMultiplayerPlugin p = PostScene(1, false);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            EquipmentNative.OnStep = step => {
                if (step != "drop-state") return;
                EquipmentNative.OnStep = null;
                if (field == "player") GameManager.Instance.PrimaryPlayer = new PlayerController();
                else if (field == "inventory") player.inventory = new Inventory();
                else if (field == "consumables") player.carriedConsumables = new Consumables();
                else if (field == "health") player.healthHaver = new HealthHaver();
                else if (field == "dungeon") GameManager.Instance.Dungeon = new Dungeon();
                else if (field == "descriptor") p.currentFloorDescriptor = new FloorDescriptor();
                else if (field == "floor") p.myFloor++;
                else if (field == "wire") p.wireSessionId = Guid.NewGuid();
                else if (field == "run") p.runId = Guid.NewGuid();
                else if (field == "participant") p.participantId = Guid.NewGuid();
                else if (field == "host")
                {
                    p.fixtureHost = Guid.NewGuid();
                    p.remotePlayers[0].participantId = p.fixtureHost;
                }
                else if (field == "binding") p.localOriginBinding++;
                else if (field == "epoch") p.sessionEpoch++;
                else if (field == "slot") p.mySlot++;
                else if (field == "journal") p.pendingClientJournal = DecodeClientJournal(EncodeClientJournal(p.pendingClientJournal));
                else if (field == "content") p.pendingClientJournal.grants.Add(88);
                else if (field == "stopped") p.sessionStarted = false;
            };
            p.TickClientRecovery(0.1f);
            PostRequire(!p.clientRecoveryApplied && p.handshakes == 0 && p.pendingDrops.Count == 0,
                "Native callback retirement was committed into the new recovery context.");
        }

        private static void PostHostRetirement(bool physical, string field)
        {
            EtgMultiplayerPlugin p = PostScene(1, false);
            EquipmentNative.OnStep = step => {
                if (step != "drop-state") return;
                EquipmentNative.OnStep = null;
                Peer peer = physical ? p.peers[p.manualPeer] : p.remotePlayers[0];
                if (field == "generation") peer.connectionGeneration++;
                else if (field == "binding") peer.originBinding++;
                else if (field == "participant") peer.participantId = Guid.NewGuid();
                else if (field == "handle") peer.handle = 21;
                else if (field == "slot") peer.assignedSlot = 2;
                else if (physical) p.peers[p.manualPeer] = new Peer {
                    handle = peer.handle, assignedSlot = peer.assignedSlot,
                    originBinding = peer.originBinding, connectionGeneration = peer.connectionGeneration,
                    participantId = peer.participantId };
                else p.remotePlayers[0] = new Peer {
                    handle = peer.handle, assignedSlot = peer.assignedSlot,
                    originBinding = peer.originBinding, connectionGeneration = peer.connectionGeneration,
                    participantId = peer.participantId };
            };
            p.TickClientRecovery(0.1f);
            PostRequire(!p.clientRecoveryApplied && p.handshakes == 0 && p.pendingDrops.Count == 0,
                "A changed physical host or admitted host identity received the old restore.");
        }

        private static void PostManagedMutation(string field)
        {
            EtgMultiplayerPlugin p = PostScene(1, false);
            bool changed = false;
            EquipmentNative.OnStep = step => {
                if (step != "drop-state") return;
                EquipmentNative.OnStep = null; changed = true;
                if (field == "wallet") p.LocalWallet().WalletRevision++;
                else if (field == "npc") p.npcHostJournalGeneration++;
                else if (field == "trade") p.npcTradeGeneration++;
                else if (field == "grants") p.completedPickupGrants.Add(123);
                else if (field == "next-drop") p.nextDropId += 100;
                else if (field == "next-hit") p.nextHitSequence += 100;
                else if (field == "income-installed") p.incomeBaselineInstalled = !p.incomeBaselineInstalled;
                else if (field == "income-restored") p.incomeWalletRestored = !p.incomeWalletRestored;
                else if (field == "income-id") p.incomeBaselineId = Guid.NewGuid();
                else if (field == "income-branch") p.incomeBranchAuthority = Guid.NewGuid();
                else if (field == "loading") p.clientLoadingFloor = new object();
                else if (field == "followed-floor") p.lastFollowedFloor++;
                else if (field == "resume") p.clientHostResumeRequired = true;
            };
            p.TickClientRecovery(0.1f);
            int mounts = EquipmentNative.Mounts;
            p.TickClientRecovery(0.1f);
            PostRequire(changed && !p.clientRecoveryApplied && p.handshakes == 0
                && p.pendingDrops.Count == 0 && p.completedPickupGrants.Contains(99)
                && EquipmentNative.Mounts == mounts,
                "A native callback's managed state was overwritten or the attempt was replayed.");
        }

        private static PendingDrop PostExistingEscrow(EtgMultiplayerPlugin p)
        {
            RecoveryDrop saved = p.pendingClientJournal.drops[0];
            byte[] inner = new byte[saved.packet.Length - WorldEnvelopeSize];
            Array.Copy(saved.packet, WorldEnvelopeSize, inner, 0, inner.Length);
            int id; Vector2 position;
            PickupState state = ReadPickupMessage(inner, out id, out position);
            PickupObject pickup = new Gun { Id = state.pickupId };
            pickup.gameObject.activeSelf = false;
            PendingDrop existing = new PendingDrop {
                packet = (byte[])saved.packet.Clone(), state = state, durable = true,
                escrow = new LocalDrop { pickup = pickup,
                    debris = new DebrisObject { gameObject = pickup.gameObject },
                    epoch = p.sessionEpoch, floor = p.pendingClientJournal.floor } };
            p.pendingDrops[id] = existing;
            return existing;
        }

        private static void PostEscrowMutation(string field)
        {
            EtgMultiplayerPlugin p = PostScene(2, false);
            PendingDrop existing = PostExistingEscrow(p);
            GameObject original = existing.escrow.debris.gameObject;
            bool changed = false;
            EquipmentNative.OnStep = step => {
                if (step != "drop-state") return;
                EquipmentNative.OnStep = null; changed = true;
                if (field == "rejected") existing.rejected = true;
                else if (field == "durable") existing.durable = false;
                else if (field == "pickup") existing.escrow.pickup = new Gun { Id = 1 };
                else if (field == "debris") existing.escrow.debris = new DebrisObject { gameObject = original };
                else if (field == "floor") existing.escrow.floor++;
                else if (field == "state") existing.state.pickupId++;
                else if (field == "retract") existing.retractNetId = 42;
                else if (field == "active") original.activeSelf = true;
            };
            p.TickClientRecovery(0.1f);
            PostRequire(changed && !p.clientRecoveryApplied && p.handshakes == 0
                && p.pendingDrops.Count == 1 && ReferenceEquals(p.pendingDrops[1], existing)
                && !original.destroyed && p.completedPickupGrants.Contains(99),
                "Changed escrow internals were accepted or the unrelated original was destroyed.");
            foreach (DebrisObject drop in EquipmentNative.Drops)
                PostRequire(drop.gameObject.destroyed, "Failed staging leaked a newly created escrow.");
        }

        private static void PostVitalsMutation(string field)
        {
            EtgMultiplayerPlugin p = PostScene(1, false);
            PlayerVitals original = p.localVitals;
            EquipmentNative.OnStep = step => {
                if (step != "drop-state") return;
                EquipmentNative.OnStep = null;
                if (field == "owner") p.localVitals = new PlayerVitals();
                else if (field == "health") original.health += 1;
                else if (field == "damage") original.damageTaken += 1;
                else if (field == "hitbox") original.hitboxOffset = new Vector2(2, 3);
                else if (field == "equipment") original.equipText = "1,2";
                else if (field == "meters") original.statusBits = 3;
                else if (field == "clock") original.lastPacket += 1;
            };
            p.TickClientRecovery(0.1f);
            PostRequire(!p.clientRecoveryApplied && p.handshakes == 0 && p.pendingDrops.Count == 0
                && (field == "owner" || ReferenceEquals(p.localVitals, original)),
                "A current life-stat observation was overwritten by the frozen recovery snapshot.");
        }

        private static void PostStagedMutation(string field)
        {
            EtgMultiplayerPlugin p = PostScene(1, false);
            GameObject replacement = null, original = null;
            bool changed = false;
            EquipmentNative.OnStep = step => {
                if (step != "warp") return;
                EquipmentNative.OnStep = null; changed = true;
                DebrisObject drop = EquipmentNative.Drops[0];
                original = drop.gameObject;
                if (field == "destroyed") UnityEngine.Object.Destroy(original);
                else if (field == "root") { replacement = new GameObject(); drop.gameObject = replacement; }
                else if (field == "pickup") { replacement = new GameObject(); original.pickup.gameObject = replacement; }
                else if (field == "active") original.activeSelf = true;
            };
            p.TickClientRecovery(0.1f);
            PostRequire(changed && !p.clientRecoveryApplied && p.handshakes == 0 && p.pendingDrops.Count == 0
                && p.completedPickupGrants.Contains(99) && original.destroyed
                && (replacement == null || !replacement.destroyed),
                "A retired staged escrow was published or cleanup destroyed a foreign replacement.");
        }

        private static void PostNativeWorldRetirement(string field)
        {
            EtgMultiplayerPlugin p = PostScene(1, false);
            EquipmentNative.OnStep = step => {
                if (step != "warp") return;
                EquipmentNative.OnStep = null;
                if (field == "loading") GameManager.Instance.IsLoadingLevel = true;
                else if (field == "foyer") GameManager.Instance.IsFoyer = true;
                else if (field == "data") GameManager.Instance.Dungeon.data = new Dungeonator.DungeonData();
                else if (field == "required") p.clientRecoveryRequired = false;
            };
            p.TickClientRecovery(0.1f);
            PostRequire(!p.clientRecoveryApplied && p.handshakes == 0 && p.pendingDrops.Count == 0,
                "A retired native world or recovery phase accepted staged journal work.");
        }

        // EtgMultiplayerFloors.cs:282 clears the loading anchor, :312 replaces the live floor
        // descriptor and :322 advances myFloor whenever a newer world descriptor is accepted.
        // That path deliberately keeps clientRecoveryRequired and pendingClientJournal, so a
        // completed recovery receipt has to survive its world generation moving on. The fixture
        // models the anchors this product path moves; it does not model the native dungeon swap.
        private static void PostAdvanceFloor(EtgMultiplayerPlugin p)
        {
            p.clientLoadingFloor = null;
            p.currentFloorDescriptor = new FloorDescriptor();
            p.myFloor++;
            p.lastFollowedFloor = p.myFloor;
        }

        public static int PostInventoryCases()
        {
            checks = failures = 0;
            PostCase("post-success-control", () => {
                EtgMultiplayerPlugin p = PostScene(2, false);
                p.TickClientRecovery(0.1f);
                PostRequire(p.clientRecoveryApplied && p.handshakes == 1 && EquipmentNative.Mounts == 1
                    && p.pendingDrops.Count == 2 && p.completedPickupGrants.SetEquals(new[] { 77 }),
                    "The admitted complete restore did not publish once.");
            });
            PostCase("post-client-empty-run-id", () => {
                EtgMultiplayerPlugin p = PostScene(2, false);
                p.runId = Guid.Empty;
                p.TickClientRecovery(0.1f);
                PostRequire(p.clientRecoveryApplied && p.handshakes == 1 && EquipmentNative.Mounts == 1
                    && p.pendingDrops.Count == 2 && p.completedPickupGrants.SetEquals(new[] { 77 }),
                    "A client without a host-local run ID could not restore its journal.");
            });
            PostCase("post-direct-duplicate-does-not-remount", () => {
                EtgMultiplayerPlugin p = PostScene(1, false);
                p.RestoreClientJournal(p.pendingClientJournal);
                int commands = EquipmentNative.Commands;
                p.RestoreClientJournal(p.pendingClientJournal);
                PostRequire(EquipmentNative.Commands == commands && EquipmentNative.Mounts == 1,
                    "A completed direct restore re-entered native work.");
            });
            PostCase("post-npc-contribution-validation-before-native", () => PostPreflightFault("npc-contributions"));
            PostCase("post-npc-trade-validation-before-native", () => PostPreflightFault("npc-trades"));
            PostCase("post-spawn-failure-quarantined", () => PostFault("drop-spawn"));
            PostCase("post-null-spawn-quarantined", () => PostFault("drop-null"));
            PostCase("post-state-failure-quarantined", () => PostFault("drop-state"));
            PostCase("post-detach-failure-quarantined", () => PostFault("drop-detach"));
            PostCase("post-deactivate-failure-quarantined", () => PostFault("drop-active"));
            PostCase("post-warp-failure-quarantined", () => PostFault("warp"));
            PostCase("post-failed-stage-preserves-managed-ledgers", () => {
                EtgMultiplayerPlugin p = PostScene(2, false);
                EquipmentNative.Fault = "drop-state";
                p.TickClientRecovery(0.1f);
                PostRequire(p.completedPickupGrants.SetEquals(new[] { 99 }) && p.pendingDrops.Count == 0,
                    "Partial native staging published the new managed ledger.");
            });
            PostCase("post-failed-stage-cleans-owned-objects", () => {
                EtgMultiplayerPlugin p = PostScene(2, false);
                EquipmentNative.OnStep = step => {
                    if (step == "drop-state" && EquipmentNative.DropStates == 2)
                        throw new InvalidOperationException("second-escrow");
                };
                p.TickClientRecovery(0.1f);
                PostRequire(EquipmentNative.Drops.Count == 2 && p.pendingDrops.Count == 0,
                    "The second native fault exposed a partial drop ledger.");
                foreach (DebrisObject drop in EquipmentNative.Drops)
                    PostRequire(drop.gameObject.destroyed, "An uncommitted native escrow was leaked.");
            });
            PostCase("post-old-escrow-is-not-silently-discarded", () => {
                EtgMultiplayerPlugin p = PostScene(0, false);
                PendingDrop old = new PendingDrop { packet = new byte[1] };
                p.pendingDrops[222] = old;
                p.TickClientRecovery(0.1f);
                PostRequire(!p.clientRecoveryApplied && p.pendingDrops.ContainsKey(222)
                    && ReferenceEquals(p.pendingDrops[222], old) && EquipmentNative.Mounts == 0,
                    "An unrelated live escrow was erased by recovery.");
            });
            PostCase("post-player-retired", () => PostRetirement("player"));
            PostCase("post-inventory-retired", () => PostRetirement("inventory"));
            PostCase("post-consumables-retired", () => PostRetirement("consumables"));
            PostCase("post-health-retired", () => PostRetirement("health"));
            PostCase("post-dungeon-retired", () => PostRetirement("dungeon"));
            PostCase("post-floor-descriptor-retired", () => PostRetirement("descriptor"));
            PostCase("post-floor-retired", () => PostRetirement("floor"));
            PostCase("post-wire-retired", () => PostRetirement("wire"));
            PostCase("post-run-retired", () => PostRetirement("run"));
            PostCase("post-participant-retired", () => PostRetirement("participant"));
            PostCase("post-host-retired", () => PostRetirement("host"));
            PostCase("post-binding-retired", () => PostRetirement("binding"));
            PostCase("post-epoch-retired", () => PostRetirement("epoch"));
            PostCase("post-slot-retired", () => PostRetirement("slot"));
            PostCase("post-journal-object-retired", () => PostRetirement("journal"));
            PostCase("post-journal-content-retired", () => PostRetirement("content"));
            PostCase("post-session-stopped", () => PostRetirement("stopped"));
            PostCase("post-reentry-cannot-remount", () => {
                EtgMultiplayerPlugin p = PostScene(1, false);
                bool nestedObserved = false, nestedApplied = false, nestedRejected = false;
                int nestedHandshakes = -1;
                EquipmentNative.OnStep = step => {
                    if (step != "npc-contributions") return;
                    EquipmentNative.OnStep = null; p.TickClientRecovery(0.1f);
                    nestedObserved = true; nestedApplied = p.clientRecoveryApplied;
                    nestedHandshakes = p.handshakes;
                    try { p.RestoreClientJournal(p.pendingClientJournal); }
                    catch (System.IO.InvalidDataException error)
                    {
                        nestedRejected = error.Message == "Client journal restoration is already in progress.";
                    }
                };
                p.TickClientRecovery(0.1f);
                // Tick catches callback exceptions, so assert observations after it returns.
                PostRequire(nestedObserved && !nestedApplied && nestedHandshakes == 0,
                    "A nested Tick acknowledged an incomplete outer restore.");
                PostRequire(nestedRejected, "A nested direct restore passed its in-progress guard.");
                PostRequire(p.clientRecoveryApplied && EquipmentNative.Mounts == 1
                    && EquipmentNative.DropAttempts == 1 && p.handshakes == 1,
                    "Nested recovery repeated native work.");
            });
            PostCase("post-restored-bytes-cannot-rearm-failed-attempt", () => {
                EtgMultiplayerPlugin p = PostScene(1, false);
                ClientRecoveryJournal original = p.pendingClientJournal;
                EquipmentNative.OnStep = step => {
                    if (step != "drop-state") return;
                    EquipmentNative.OnStep = null; original.grants.Add(88);
                    throw new InvalidOperationException("mutated-journal");
                };
                p.TickClientRecovery(0.1f); original.grants.Remove(88);
                int mounts = EquipmentNative.Mounts;
                p.TickClientRecovery(0.1f);
                PostRequire(EquipmentNative.Mounts == mounts && !p.clientRecoveryApplied,
                    "Restoring old bytes rearmed a partially applied transaction.");
            });
            PostCase("post-prepared-inventory-not-remounted", () => {
                EtgMultiplayerPlugin p = PostScene(1, true);
                PostRequire(p.PrepareRecoveryForFloorLoad(), "Pre-load control failed.");
                GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency = 73;
                EquipmentNative.Fault = "drop-state"; p.TickClientRecovery(0.1f);
                int mounts = EquipmentNative.Mounts;
                EquipmentNative.Fault = null; p.TickClientRecovery(0.1f);
                PostRequire(!p.clientRecoveryApplied && p.handshakes == 0 && EquipmentNative.Mounts == mounts
                    && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 73,
                    "A failed post-load phase reset native floor callback state.");
            });
            PostCase("post-warp-callback-cannot-handshake", () => {
                EtgMultiplayerPlugin p = PostScene(0, false);
                EquipmentNative.OnStep = step => {
                    if (step == "warp") { EquipmentNative.OnStep = null; p.fixtureHost = Guid.NewGuid(); }
                };
                p.TickClientRecovery(0.1f);
                PostRequire(!p.clientRecoveryApplied && p.handshakes == 0,
                    "Warp retirement was acknowledged by the outer Tick.");
            });
            PostCase("post-host-connection-object", () => PostHostRetirement(true, "object"));
            PostCase("post-host-connection-generation", () => PostHostRetirement(true, "generation"));
            PostCase("post-host-connection-binding", () => PostHostRetirement(true, "binding"));
            PostCase("post-host-connection-participant", () => PostHostRetirement(true, "participant"));
            PostCase("post-host-connection-handle", () => PostHostRetirement(true, "handle"));
            PostCase("post-host-connection-slot", () => PostHostRetirement(true, "slot"));
            PostCase("post-host-identity-object", () => PostHostRetirement(false, "object"));
            PostCase("post-host-identity-generation", () => PostHostRetirement(false, "generation"));
            PostCase("post-host-identity-binding", () => PostHostRetirement(false, "binding"));
            PostCase("post-host-identity-participant", () => PostHostRetirement(false, "participant"));
            PostCase("post-host-identity-handle", () => PostHostRetirement(false, "handle"));
            PostCase("post-host-identity-slot", () => PostHostRetirement(false, "slot"));
            PostCase("post-wallet-callback-preserved", () => PostManagedMutation("wallet"));
            PostCase("post-npc-generation-callback-preserved", () => PostManagedMutation("npc"));
            PostCase("post-trade-generation-callback-preserved", () => PostManagedMutation("trade"));
            PostCase("post-grants-callback-preserved", () => PostManagedMutation("grants"));
            PostCase("post-drop-counter-callback-preserved", () => PostManagedMutation("next-drop"));
            PostCase("post-hit-counter-callback-preserved", () => PostManagedMutation("next-hit"));
            PostCase("post-income-installed-callback-preserved", () => PostManagedMutation("income-installed"));
            PostCase("post-income-restored-callback-preserved", () => PostManagedMutation("income-restored"));
            PostCase("post-income-baseline-callback-preserved", () => PostManagedMutation("income-id"));
            PostCase("post-income-branch-callback-preserved", () => PostManagedMutation("income-branch"));
            PostCase("post-loading-callback-retired", () => PostManagedMutation("loading"));
            PostCase("post-followed-floor-callback-retired", () => PostManagedMutation("followed-floor"));
            PostCase("post-host-resume-callback-retired", () => PostManagedMutation("resume"));
            PostCase("post-escrow-rejection-callback-preserved", () => PostEscrowMutation("rejected"));
            PostCase("post-escrow-durability-callback-preserved", () => PostEscrowMutation("durable"));
            PostCase("post-escrow-pickup-callback-preserved", () => PostEscrowMutation("pickup"));
            PostCase("post-escrow-debris-callback-preserved", () => PostEscrowMutation("debris"));
            PostCase("post-escrow-floor-callback-preserved", () => PostEscrowMutation("floor"));
            PostCase("post-escrow-state-callback-preserved", () => PostEscrowMutation("state"));
            PostCase("post-escrow-retraction-callback-preserved", () => PostEscrowMutation("retract"));
            PostCase("post-escrow-activation-callback-preserved", () => PostEscrowMutation("active"));
            PostCase("post-vitals-owner-callback-preserved", () => PostVitalsMutation("owner"));
            PostCase("post-vitals-health-callback-preserved", () => PostVitalsMutation("health"));
            PostCase("post-vitals-damage-callback-preserved", () => PostVitalsMutation("damage"));
            PostCase("post-vitals-hitbox-callback-preserved", () => PostVitalsMutation("hitbox"));
            PostCase("post-vitals-equipment-callback-preserved", () => PostVitalsMutation("equipment"));
            PostCase("post-vitals-meters-callback-preserved", () => PostVitalsMutation("meters"));
            PostCase("post-vitals-clock-callback-preserved", () => PostVitalsMutation("clock"));
            PostCase("post-matching-escrow-reused-once", () => {
                EtgMultiplayerPlugin p = PostScene(2, false);
                PendingDrop existing = PostExistingEscrow(p);
                p.TickClientRecovery(0.1f);
                PostRequire(p.clientRecoveryApplied && p.handshakes == 1
                    && ReferenceEquals(p.pendingDrops[1], existing) && p.pendingDrops.Count == 2
                    && EquipmentNative.DropAttempts == 1 && !existing.escrow.debris.gameObject.destroyed,
                    "An admitted existing escrow was recreated or lost.");
            });
            PostCase("post-existing-escrow-survives-new-stage-failure", () => {
                EtgMultiplayerPlugin p = PostScene(2, false);
                PendingDrop existing = PostExistingEscrow(p);
                EquipmentNative.Fault = "drop-state"; p.TickClientRecovery(0.1f);
                PostRequire(!p.clientRecoveryApplied && p.pendingDrops.Count == 1
                    && ReferenceEquals(p.pendingDrops[1], existing) && !existing.escrow.debris.gameObject.destroyed,
                    "Cleanup took ownership of a previously committed native escrow.");
            });
            PostCase("post-malformed-completed-journal-fails-closed", () => {
                EtgMultiplayerPlugin p = PostScene(1, false);
                p.TickClientRecovery(0.1f);
                PostRequire(p.clientRecoveryApplied && p.handshakes == 1, "Positive restore control failed.");
                p.pendingClientJournal.grants.Add(-1);
                p.TickClientRecovery(0.4f);
                PostRequire(!p.clientRecoveryApplied && p.handshakes == 1 && EquipmentNative.Mounts == 1,
                    "A malformed completed journal escaped the receipt guard.");
            });
            PostCase("post-floor-advance-renewal-control", () => {
                EtgMultiplayerPlugin p = PostScene(1, false);
                p.TickClientRecovery(0.1f);
                PostRequire(p.clientRecoveryApplied && p.handshakes == 1 && EquipmentNative.Mounts == 1,
                    "The floor-advance control did not start from a completed restore.");
                int mounts = EquipmentNative.Mounts, commands = EquipmentNative.Commands;
                int attempts = EquipmentNative.DropAttempts;
                PostAdvanceFloor(p);
                p.TickClientRecovery(0.1f);
                p.TickClientRecovery(0.1f);
                PostRequire(p.clientRecoveryApplied && p.handshakes == 2
                    && EquipmentNative.Mounts == mounts && EquipmentNative.Commands == commands
                    && EquipmentNative.DropAttempts == attempts && p.pendingDrops.Count == 1
                    && p.completedPickupGrants.SetEquals(new[] { 77 }),
                    "A completed receipt could not be renewed for the accepted floor generation. " + PostState(p));
                p.TickClientRecovery(0.1f);
                PostRequire(p.clientRecoveryApplied && EquipmentNative.Mounts == mounts
                    && p.completedPickupGrants.SetEquals(new[] { 77 }),
                    "The renewed receipt replayed native recovery work. " + PostState(p));
                PostAdvanceFloor(p);
                p.TickClientRecovery(0.1f);
                p.TickClientRecovery(0.1f);
                PostRequire(p.clientRecoveryApplied && p.handshakes == 3
                    && EquipmentNative.Mounts == mounts && EquipmentNative.Commands == commands
                    && p.pendingDrops.Count == 1 && p.completedPickupGrants.SetEquals(new[] { 77 }),
                    "A second accepted floor generation could not reuse the completed receipt. " + PostState(p));
            });
            PostCase("post-floor-advance-rejects-changed-identity", () => {
                EtgMultiplayerPlugin p = PostScene(1, false);
                p.TickClientRecovery(0.1f);
                PostRequire(p.clientRecoveryApplied && p.handshakes == 1,
                    "The identity control did not start from a completed restore.");
                int mounts = EquipmentNative.Mounts, commands = EquipmentNative.Commands;
                PostAdvanceFloor(p);
                p.localOriginBinding++;
                p.TickClientRecovery(0.1f);
                p.TickClientRecovery(0.1f);
                PostRequire(!p.clientRecoveryApplied && p.handshakes == 1 && EquipmentNative.Mounts == mounts
                    && EquipmentNative.Commands == commands && p.pendingDrops.Count == 1,
                    "A receipt was renewed into a different client origin binding. " + PostState(p));
            });
            PostCase("post-floor-advance-rejects-changed-host", () => {
                EtgMultiplayerPlugin p = PostScene(1, false);
                p.TickClientRecovery(0.1f);
                PostRequire(p.clientRecoveryApplied && p.handshakes == 1,
                    "The host control did not start from a completed restore.");
                int mounts = EquipmentNative.Mounts, commands = EquipmentNative.Commands;
                PostAdvanceFloor(p);
                Guid previousHost = p.fixtureHost;
                p.fixtureHost = Guid.NewGuid();
                p.remotePlayers[0].participantId = p.fixtureHost;
                p.TickClientRecovery(0.1f);
                p.TickClientRecovery(0.1f);
                // The product refuses a changed host before the receipt guard (Reconnect: "The recovery
                // file belongs to a different host"), so the observable contract is that the receipt is
                // never extended: no fresh handshake and no new native work.
                PostRequire(p.handshakes == 1 && EquipmentNative.Mounts == mounts
                    && EquipmentNative.Commands == commands && p.pendingDrops.Count == 1,
                    "A receipt was extended across a fresh host identity: " + previousHost + " :: " + PostState(p));
            });
            PostCase("post-floor-advance-rejects-changed-host-identity", () => {
                EtgMultiplayerPlugin p = PostScene(1, false);
                p.TickClientRecovery(0.1f);
                PostRequire(p.clientRecoveryApplied && p.handshakes == 1,
                    "The host identity control did not start from a completed restore.");
                int mounts = EquipmentNative.Mounts, commands = EquipmentNative.Commands;
                PostAdvanceFloor(p);
                p.remotePlayers[0].participantId = Guid.NewGuid();
                p.TickClientRecovery(0.1f);
                p.TickClientRecovery(0.1f);
                PostRequire(!p.clientRecoveryApplied && p.handshakes == 1 && EquipmentNative.Mounts == mounts
                    && EquipmentNative.Commands == commands && p.pendingDrops.Count == 1,
                    "A receipt was renewed onto a replaced admitted host identity. " + PostState(p));
            });
            PostCase("post-floor-advance-rejects-changed-journal-content", () => {
                EtgMultiplayerPlugin p = PostScene(1, false);
                p.TickClientRecovery(0.1f);
                PostRequire(p.clientRecoveryApplied && p.handshakes == 1,
                    "The journal control did not start from a completed restore.");
                int mounts = EquipmentNative.Mounts, commands = EquipmentNative.Commands;
                PostAdvanceFloor(p);
                p.pendingClientJournal.grants.Add(88);
                p.TickClientRecovery(0.1f);
                p.TickClientRecovery(0.1f);
                p.TickClientRecovery(0.1f);
                PostRequire(!p.clientRecoveryApplied && p.handshakes == 1 && EquipmentNative.Mounts == mounts
                    && EquipmentNative.Commands == commands && !p.completedPickupGrants.Contains(88),
                    "A mutated journal was laundered through floor-generation renewal. " + PostState(p));
            });
            PostCase("post-floor-advance-rejects-replaced-published-escrow", () => {
                EtgMultiplayerPlugin p = PostScene(1, false);
                p.TickClientRecovery(0.1f);
                PostRequire(p.clientRecoveryApplied && p.handshakes == 1,
                    "The escrow control did not start from a completed restore.");
                int mounts = EquipmentNative.Mounts, commands = EquipmentNative.Commands;
                int id = 0;
                foreach (int key in p.pendingDrops.Keys) id = key;
                PendingDrop replaced = new PendingDrop();
                PostAdvanceFloor(p);
                p.pendingDrops[id] = replaced;
                p.TickClientRecovery(0.1f);
                p.TickClientRecovery(0.1f);
                PostRequire(!p.clientRecoveryApplied && p.handshakes == 1 && EquipmentNative.Mounts == mounts
                    && EquipmentNative.Commands == commands && ReferenceEquals(p.pendingDrops[id], replaced),
                    "A replaced published escrow was renewed into the recovery receipt. " + PostState(p));
            });
            PostCase("post-fresh-player-after-partial-failure", () => {
                EtgMultiplayerPlugin p = PostScene(1, false);
                EquipmentNative.Fault = "drop-state"; p.TickClientRecovery(0.1f);
                EquipmentNative.Fault = null; GameManager.Instance.PrimaryPlayer = new PlayerController();
                p.TickClientRecovery(0.1f);
                PostRequire(p.clientRecoveryApplied && p.handshakes == 1 && EquipmentNative.Mounts == 2,
                    "A quarantined old native owner prevented a genuinely fresh player restore.");
            });
            PostCase("post-attempt-capacity-bounds-native-work", () => {
                EtgMultiplayerPlugin p = PostScene(1, false);
                EquipmentNative.Fault = "drop-state";
                for (int i = 0; i < 9; i++)
                {
                    if (i != 0) GameManager.Instance.PrimaryPlayer = new PlayerController();
                    p.TickClientRecovery(0.1f);
                }
                PostRequire(EquipmentNative.Mounts == 8 && !p.clientRecoveryApplied && p.handshakes == 0,
                    "Distinct live failed native owners exceeded the bounded attempt capacity.");
            });
            PostCase("post-staged-drop-destroyed-on-warp", () => PostStagedMutation("destroyed"));
            PostCase("post-staged-root-replaced-on-warp", () => PostStagedMutation("root"));
            PostCase("post-staged-pickup-replaced-on-warp", () => PostStagedMutation("pickup"));
            PostCase("post-staged-escrow-activated-on-warp", () => PostStagedMutation("active"));
            PostCase("post-existing-state-conflict-before-native", () => {
                EtgMultiplayerPlugin p = PostScene(1, false);
                PendingDrop existing = PostExistingEscrow(p); existing.state.pickupId = 2;
                p.TickClientRecovery(0.1f);
                PostRequire(!p.clientRecoveryApplied && p.handshakes == 0 && EquipmentNative.Mounts == 0
                    && ReferenceEquals(p.pendingDrops[1], existing) && !existing.escrow.debris.gameObject.destroyed,
                    "Existing escrow state conflicted with its saved packet before native admission.");
            });
            PostCase("post-existing-active-conflict-before-native", () => {
                EtgMultiplayerPlugin p = PostScene(1, false);
                PendingDrop existing = PostExistingEscrow(p); existing.escrow.debris.gameObject.activeSelf = true;
                p.TickClientRecovery(0.1f);
                PostRequire(!p.clientRecoveryApplied && p.handshakes == 0 && EquipmentNative.Mounts == 0
                    && ReferenceEquals(p.pendingDrops[1], existing) && !existing.escrow.debris.gameObject.destroyed,
                    "A visible existing pickup was accepted as hidden recovery escrow.");
            });
            PostCase("post-level-loading-during-native", () => PostNativeWorldRetirement("loading"));
            PostCase("post-foyer-during-native", () => PostNativeWorldRetirement("foyer"));
            PostCase("post-dungeon-data-retired-during-native", () => PostNativeWorldRetirement("data"));
            PostCase("post-recovery-phase-retired-during-native", () => PostNativeWorldRetirement("required"));
            Console.WriteLine("RECOVERY-POST-INVENTORY checks=" + checks + " failures=" + failures
                + " native=fixture unity=0 npc=boundary dropWire=fixture");
            return failures == 0 ? 0 : 1;
        }
    }
    public static class RecoveryPostInventoryTests
    { public static int Main() { return EtgMultiplayerPlugin.PostInventoryCases(); } }
}
