using System;
using System.Collections.Generic;
using System.Linq;
using Dungeonator;
using HutongGames.PlayMaker;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class Delivery { public byte[] Packet; public int Target; }
        private readonly List<Delivery> sent = new List<Delivery>();
        private bool hosting = true, sessionStarted = true, HasManualPeer;
        private bool IsClient { get { return ReferenceEquals(EtgMultiplayerPlugin.Instance, this) && HasManualPeer; } }
        private static EtgMultiplayerPlugin fixtureInstance;
        private PlayerController managerPlayer = FixtureObjects.Body<PlayerController>();

        private void Use()
        {
            fixtureInstance = this;
            EtgMultiplayerPlugin.Instance = this;
            if (GameManager.Instance == null) GameManager.Instance = new GameManager { InTutorial = true };
            GameManager.Instance.InTutorial = true;
            GameManager.Instance.BestActivePlayer = managerPlayer;
        }

        private void BroadcastWorldPacket(byte[] packet)
        {
            if (!sessionStarted) return;
            sent.Add(new Delivery { Packet = (byte[])packet.Clone(), Target = -1 });
        }

        private void FixtureTick()
        {
            Use();
            Time.unscaledTime += 2f;
            TickNpcTutorial();
        }

        private void FixtureClear()
        {
            Use();
            ClearNpcTutorial();
        }

        private static bool IsClientApplyWithoutStateGate(EtgMultiplayerPlugin client, TalkDoerLite knight)
        {
            NpcTutorialBinding binding;
            if (!client.npcTutorialBindings.TryGetValue(NetworkRoomKey(new IntVector2(100, 200)), out binding))
                return false;
            return ReferenceEquals(binding.Npc, knight)
                && binding.Machine.Fsm.ActiveState.Name == "Begin Fight"
                && binding.AppliedSequence == 0;
        }

        private void FixtureReceive(byte[] packet)
        {
            Use();
            if (IsClient) HandleNpcTutorialKill(packet);
        }

        private void FixtureFinalizeDeath(HealthHaver health)
        {
            Use();
            HealthHaverFinalizeDeathPostfix(health);
        }

        private static bool IsNpcTutorialComplete(byte[] data)
        {
            if (data == null || data.Length < 8 || BitConverter.ToUInt32(data, 0) != WireProtocol.Magic) return false;
            if (data[4] != NpcTutorialWire.Message) return false;
            NpcTutorialKill value;
            return NpcTutorialWire.TryRead(data, ProtocolRevision, out value);
        }


        private static RoomHandler FixtureRoom(int x, int y)
        {
            RoomHandler room = new RoomHandler();
            room.area.basePosition = new IntVector2(x, y);
            return room;
        }

        private static HealthHaver FixtureEnemy(RoomHandler room)
        {
            AIActor actor = FixtureObjects.Actor("tutorial-enemy", room);
            return FixtureObjects.Health(actor);
        }

        private static byte[] OnlyKillPacket(EtgMultiplayerPlugin world)
        {
            return world.sent.Single(delivery => delivery.Packet[4] == NpcTutorialWire.Message).Packet;
        }

        private static int checks, failures, errors, cases;
        private static string selected;
        private sealed class CasePrerequisiteFailed : Exception { }

        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL: " + name); }
        }

        private static void Require(bool condition, string name)
        {
            Check(condition, name);
            if (!condition) throw new CasePrerequisiteFailed();
        }

        private static void Case(string name, Action body)
        {
            if (selected != "All" && selected != name) return;
            cases++;
            UnityEngine.Object.pendingDestroy.Clear();
            StaticReferenceManager.AllNpcs.Clear();
            GameManager.Instance = new GameManager { InTutorial = true };
            try { body(); }
            catch (CasePrerequisiteFailed) { }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + ": " + error); }
            Console.WriteLine("CASE " + name);
        }

        private static void HostOnlyFinalization()
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true, HasManualPeer = false, sessionStarted = false };
            EtgMultiplayerPlugin.Instance = host;
            RoomHandler noSessionRoom = FixtureRoom(500, 600);
            TalkDoerLite noSessionKnight = FixtureObjects.TutorialKnight(noSessionRoom, "Wait For Fight End");
            HealthHaver noSessionFight = FixtureEnemy(noSessionRoom);
            noSessionKnight.HostileObject = noSessionFight.aiActor;
            host.Use();
            StaticReferenceManager.AllNpcs.Add(noSessionKnight);
            host.FixtureFinalizeDeath(noSessionFight);
            Check(host.sent.Count == 0, "non-session host emits no tutorial packet");
            Check(host.npcTutorialSequence == 0, "non-session finalization does not consume a sequence");
            host.sent.Clear();

            host = new EtgMultiplayerPlugin { hosting = true, HasManualPeer = false };
            EtgMultiplayerPlugin.Instance = host;
            host.FixtureClear();
            RoomHandler room = FixtureRoom(100, 200);
            TalkDoerLite knight = FixtureObjects.TutorialKnight(room, "Wait For Fight End");
            HealthHaver fight = FixtureEnemy(room);
            knight.HostileObject = fight.aiActor;
            host.Use();
            StaticReferenceManager.AllNpcs.Add(knight);
            host.FixtureTick();
            host.FixtureFinalizeDeath(fight);
            Check(host.sent.Count == 1, "host emits one tutorial packet");
            if (host.sent.Count == 1)
            {
                NpcTutorialKill value;
                Require(NpcTutorialWire.TryRead(OnlyKillPacket(host), ProtocolRevision, out value), "host packet is valid 0x6D");
                Check(value.RoomX == 100 && value.RoomY == 200, "host packet carries actual room origin");
                Check(value.Sequence != 0, "host packet sequence is nonzero");
            }
            Check(knight.GetComponents<PlayMakerFSM>()[0].Fsm.ActiveState.Name == "Wait For Fight End",
                "host FSM state unchanged by capture");
            host.FixtureFinalizeDeath(fight);
            Check(host.sent.Count == 1, "same finalized HealthHaver emits at most once");
            host.FixtureClear();
            Check(host.npcTutorialBindings.Count == 0 && host.npcTutorialPending.Count == 0
                && host.npcTutorialFinalized.Count == 0 && host.npcTutorialSequence == 0,
                "floor clear releases tutorial bindings, pending, dedup and sequence");
        }

        private static void ClientOnlyApply()
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { hosting = false, HasManualPeer = true };
            EtgMultiplayerPlugin.Instance = client;
            RoomHandler room = FixtureRoom(100, 200);
            TalkDoerLite knight = FixtureObjects.TutorialKnight(room, "Wait For Fight End");
            client.Use();
            StaticReferenceManager.AllNpcs.Add(knight);
            client.FixtureTick();
            NpcTutorialKill kill = new NpcTutorialKill { Sequence = 7, RoomX = 100, RoomY = 200 };
            client.FixtureReceive(NpcTutorialWire.Write(kill, ProtocolRevision));
            Check(knight.GetComponents<PlayMakerFSM>()[0].Fsm.ActiveState.Name == "Success", "client applies enemyKilled once");
            Check(knight.GetComponents<PlayMakerFSM>()[0].Fsm.EnemyKilledEdges == 1, "client sends the named event once");
            Check(client.sent.Count == 0, "client does not replay enemy death or emit a packet");
        }

        private static void DuplicateAndOldSequence()
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { hosting = false, HasManualPeer = true };
            EtgMultiplayerPlugin.Instance = client;
            RoomHandler room = FixtureRoom(100, 200);
            TalkDoerLite knight = FixtureObjects.TutorialKnight(room, "Wait For Fight End");
            client.Use();
            StaticReferenceManager.AllNpcs.Add(knight);
            client.FixtureTick();
            byte[] first = NpcTutorialWire.Write(new NpcTutorialKill { Sequence = 7, RoomX = 100, RoomY = 200 }, ProtocolRevision);
            client.FixtureReceive(first);
            client.FixtureReceive(first);
            Check(knight.GetComponents<PlayMakerFSM>()[0].Fsm.EnemyKilledEdges == 1, "duplicate sequence is ignored");
            Check(knight.GetComponents<PlayMakerFSM>()[0].Fsm.EnemyKilledRequests == 1,
                "duplicate sequence never calls the FSM event");
            client.FixtureReceive(NpcTutorialWire.Write(new NpcTutorialKill { Sequence = 8, RoomX = 100, RoomY = 200 }, ProtocolRevision));
            Check(knight.GetComponents<PlayMakerFSM>()[0].Fsm.EnemyKilledEdges == 1, "newer sequence cannot re-enter Success");
            client.FixtureReceive(NpcTutorialWire.Write(new NpcTutorialKill { Sequence = 6, RoomX = 100, RoomY = 200 }, ProtocolRevision));
            Check(knight.GetComponents<PlayMakerFSM>()[0].Fsm.EnemyKilledEdges == 1, "older sequence is ignored");
        }

        private static void PacketBeforeBinding()
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { hosting = false, HasManualPeer = true };
            EtgMultiplayerPlugin.Instance = client;
            RoomHandler room = FixtureRoom(100, 200);
            client.Use();
            client.FixtureReceive(NpcTutorialWire.Write(new NpcTutorialKill { Sequence = 9, RoomX = 100, RoomY = 200 }, ProtocolRevision));
            TalkDoerLite knight = FixtureObjects.TutorialKnight(room, "Wait For Fight End");
            StaticReferenceManager.AllNpcs.Add(knight);
            client.Use();
            client.BindNpcTutorial(knight);
            Check(knight.GetComponents<PlayMakerFSM>()[0].Fsm.EnemyKilledEdges == 1, "held packet applies once on binding");
            Check(client.npcTutorialPending.Count == 0, "held packet is consumed from pending on binding");
            client.FixtureTick();
            Check(knight.GetComponents<PlayMakerFSM>()[0].Fsm.EnemyKilledEdges == 1, "binding scan does not repeat held packet");
        }

        private static void WrongIdentityStateAndOrigin()
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { hosting = false, HasManualPeer = true };
            EtgMultiplayerPlugin.Instance = client;
            RoomHandler room = FixtureRoom(100, 200);
            TalkDoerLite knight = FixtureObjects.TutorialKnight(room, "Wait For Fight End");
            knight.name = "NPC_Tutorial_Knight_005_gun";
            client.Use();
            StaticReferenceManager.AllNpcs.Add(knight);
            client.FixtureTick();
            client.FixtureReceive(NpcTutorialWire.Write(new NpcTutorialKill { Sequence = 10, RoomX = 100, RoomY = 200 }, ProtocolRevision));
            Check(knight.GetComponents<PlayMakerFSM>()[0].Fsm.EnemyKilledEdges == 0, "different NPC name is not bound");
            knight.name = "NPC_Tutorial_Knight_007_boss";
            knight.GetComponents<PlayMakerFSM>()[0].Fsm.Name = "Roll Watcher";
            StaticReferenceManager.AllNpcs.Clear();
            StaticReferenceManager.AllNpcs.Add(knight);
            client.FixtureTick();
            client.FixtureReceive(NpcTutorialWire.Write(new NpcTutorialKill { Sequence = 11, RoomX = 100, RoomY = 200 }, ProtocolRevision));
            Check(knight.GetComponents<PlayMakerFSM>()[0].Fsm.EnemyKilledEdges == 0, "different FSM name is not bound");

            EtgMultiplayerPlugin originClient = new EtgMultiplayerPlugin { hosting = false, HasManualPeer = true };
            EtgMultiplayerPlugin.Instance = originClient;
            RoomHandler originRoom = FixtureRoom(100, 200);
            TalkDoerLite originKnight = FixtureObjects.TutorialKnight(originRoom, "Wait For Fight End");
            StaticReferenceManager.AllNpcs.Clear();
            originClient.Use();
            StaticReferenceManager.AllNpcs.Add(originKnight);
            originClient.FixtureTick();
            originClient.FixtureReceive(NpcTutorialWire.Write(new NpcTutorialKill { Sequence = 12, RoomX = 300, RoomY = 200 }, ProtocolRevision));
            Check(originKnight.GetComponents<PlayMakerFSM>()[0].Fsm.EnemyKilledEdges == 0, "different room origin does not apply");
        }

        private static void NonWaitState()
        {
            EtgMultiplayerPlugin stateClient = new EtgMultiplayerPlugin { hosting = false, HasManualPeer = true };
            EtgMultiplayerPlugin.Instance = stateClient;
            RoomHandler stateRoom = FixtureRoom(100, 200);
            TalkDoerLite stateKnight = FixtureObjects.TutorialKnight(stateRoom, "Begin Fight");
            stateClient.Use();
            StaticReferenceManager.AllNpcs.Add(stateKnight);
            stateClient.FixtureTick();
            stateClient.FixtureReceive(NpcTutorialWire.Write(new NpcTutorialKill { Sequence = 13, RoomX = 100, RoomY = 200 }, ProtocolRevision));
            Check(stateKnight.GetComponents<PlayMakerFSM>()[0].Fsm.EnemyKilledEdges == 0, "non-wait state does not apply");
            Check(stateKnight.GetComponents<PlayMakerFSM>()[0].Fsm.EnemyKilledRequests == 0,
                "non-wait state never calls the FSM event");
            Check(IsClientApplyWithoutStateGate(stateClient, stateKnight), "state-gated apply stays distinguishable");
            Check(!stateClient.npcTutorialBindings.ContainsKey(NetworkRoomKey(new IntVector2(100, 200)))
                || stateClient.npcTutorialBindings[NetworkRoomKey(new IntVector2(100, 200))].AppliedSequence == 0,
                "non-wait packet leaves the applied sequence unset");
        }

        private static void PendingUntilWait()
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { hosting = false, HasManualPeer = true };
            EtgMultiplayerPlugin.Instance = client;
            RoomHandler room = FixtureRoom(100, 200);
            TalkDoerLite knight = FixtureObjects.TutorialKnight(room, "Begin Fight");
            client.Use();
            StaticReferenceManager.AllNpcs.Add(knight);
            client.FixtureTick();
            client.FixtureReceive(NpcTutorialWire.Write(new NpcTutorialKill { Sequence = 21, RoomX = 100, RoomY = 200 }, ProtocolRevision));
            PlayMakerFSM machine = knight.GetComponents<PlayMakerFSM>()[0];
            Check(machine.Fsm.EnemyKilledRequests == 0, "pending packet waits while FSM is not in Wait For Fight End");
            Check(client.npcTutorialPending.Count == 1, "pending packet survives a non-wait receive");
            machine.Fsm.SetState("Wait For Fight End");
            client.FixtureTick();
            Check(machine.Fsm.EnemyKilledRequests == 1 && machine.Fsm.ActiveState.Name == "Success",
                "pending packet applies once after FSM reaches Wait For Fight End");
            Check(client.npcTutorialPending.Count == 0, "applied pending packet is consumed");
            client.FixtureTick();
            Check(machine.Fsm.EnemyKilledRequests == 1, "later ticks do not repeat the consumed packet");
            client.FixtureReceive(NpcTutorialWire.Write(new NpcTutorialKill { Sequence = 20, RoomX = 100, RoomY = 200 }, ProtocolRevision));
            Check(machine.Fsm.EnemyKilledRequests == 1 && client.npcTutorialPending.Count == 0,
                "older sequence does not override an applied pending kill");
        }

        private static void PendingOrdering()
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { hosting = false, HasManualPeer = true };
            EtgMultiplayerPlugin.Instance = client;
            RoomHandler room = FixtureRoom(100, 200);
            client.Use();
            client.FixtureReceive(NpcTutorialWire.Write(new NpcTutorialKill { Sequence = 9, RoomX = 100, RoomY = 200 }, ProtocolRevision));
            client.FixtureReceive(NpcTutorialWire.Write(new NpcTutorialKill { Sequence = 5, RoomX = 100, RoomY = 200 }, ProtocolRevision));
            Check(client.npcTutorialPending.ContainsKey(NetworkRoomKey(new IntVector2(100, 200)))
                && client.npcTutorialPending[NetworkRoomKey(new IntVector2(100, 200))].Sequence == 9,
                "pre-bind packets retain only the newest sequence");
            TalkDoerLite knight = FixtureObjects.TutorialKnight(room, "Wait For Fight End");
            StaticReferenceManager.AllNpcs.Add(knight);
            client.BindNpcTutorial(knight);
            Check(knight.GetComponents<PlayMakerFSM>()[0].Fsm.EnemyKilledRequests == 1
                && client.npcTutorialBindings[NetworkRoomKey(new IntVector2(100, 200))].AppliedSequence == 9,
                "stale pre-bind duplicate must not override newer pending");
            Check(client.npcTutorialPending.Count == 0, "applied pre-bind packet leaves no pending");

            EtgMultiplayerPlugin appliedClient = new EtgMultiplayerPlugin { hosting = false, HasManualPeer = true };
            EtgMultiplayerPlugin.Instance = appliedClient;
            RoomHandler appliedRoom = FixtureRoom(300, 400);
            TalkDoerLite appliedKnight = FixtureObjects.TutorialKnight(appliedRoom, "Wait For Fight End");
            appliedClient.Use();
            StaticReferenceManager.AllNpcs.Add(appliedKnight);
            appliedClient.FixtureTick();
            appliedClient.FixtureReceive(NpcTutorialWire.Write(new NpcTutorialKill { Sequence = 31, RoomX = 300, RoomY = 400 }, ProtocolRevision));
            appliedClient.FixtureReceive(NpcTutorialWire.Write(new NpcTutorialKill { Sequence = 32, RoomX = 300, RoomY = 400 }, ProtocolRevision));
            appliedClient.FixtureTick();
            Check(appliedKnight.GetComponents<PlayMakerFSM>()[0].Fsm.EnemyKilledEdges == 1,
                "successful apply remains terminal for the attempt");
            Check(appliedClient.npcTutorialPending.Count == 1,
                "newer packet after successful apply is held until Wait");
            PlayMakerFSM appliedMachine = appliedKnight.GetComponents<PlayMakerFSM>()[0];
            appliedMachine.Fsm.SetState("Wait For Fight End");
            appliedClient.FixtureTick();
            Check(appliedMachine.Fsm.EnemyKilledEdges == 2 && appliedClient.npcTutorialPending.Count == 0,
                "held newer packet applies once after FSM returns to Wait");

            EtgMultiplayerPlugin staleClient = new EtgMultiplayerPlugin { hosting = false, HasManualPeer = true };
            EtgMultiplayerPlugin.Instance = staleClient;
            RoomHandler staleRoom = FixtureRoom(600, 700);
            TalkDoerLite staleKnight = FixtureObjects.TutorialKnight(staleRoom, "Wait For Fight End");
            staleClient.Use();
            StaticReferenceManager.AllNpcs.Add(staleKnight);
            staleClient.FixtureTick();
            PlayMakerFSM staleMachine = staleKnight.GetComponents<PlayMakerFSM>()[0];
            staleClient.FixtureReceive(NpcTutorialWire.Write(new NpcTutorialKill { Sequence = 41, RoomX = 600, RoomY = 700 }, ProtocolRevision));
            Check(staleMachine.Fsm.ActiveState.Name == "Success", "stale duplicate setup applies the first kill");
            staleMachine.Fsm.SetState("Wait For Fight End");
            staleClient.FixtureReceive(NpcTutorialWire.Write(new NpcTutorialKill { Sequence = 42, RoomX = 600, RoomY = 700 }, ProtocolRevision));
            Check(staleMachine.Fsm.EnemyKilledRequests == 2 && staleMachine.Fsm.ActiveState.Name == "Success",
                "stale duplicate setup applies the newer kill while in Wait");
            staleClient.FixtureReceive(NpcTutorialWire.Write(new NpcTutorialKill { Sequence = 43, RoomX = 600, RoomY = 700 }, ProtocolRevision));
            Check(staleClient.npcTutorialPending.Count == 1
                && staleClient.npcTutorialPending[NetworkRoomKey(new IntVector2(600, 700))].Sequence == 43,
                "newer packet is held while the reused FSM is in Success");
            staleMachine.Fsm.SetState("Wait For Fight End");
            staleClient.FixtureReceive(NpcTutorialWire.Write(new NpcTutorialKill { Sequence = 41, RoomX = 600, RoomY = 700 }, ProtocolRevision));
            Check(staleClient.npcTutorialPending.Count == 1
                && staleClient.npcTutorialPending[NetworkRoomKey(new IntVector2(600, 700))].Sequence == 43,
                "stale duplicate must not discard newer pending");
            Check(staleMachine.Fsm.EnemyKilledRequests == 2 && staleMachine.Fsm.ActiveState.Name == "Wait For Fight End",
                "stale duplicate cannot re-enter Success or clear newer pending");
            staleClient.FixtureTick();
            Check(staleMachine.Fsm.EnemyKilledRequests == 3 && staleMachine.Fsm.ActiveState.Name == "Success"
                && staleClient.npcTutorialPending.Count == 0,
                "newer pending applies once after stale duplicate");

            EtgMultiplayerPlugin pendingClient = new EtgMultiplayerPlugin { hosting = false, HasManualPeer = true };
            EtgMultiplayerPlugin.Instance = pendingClient;
            RoomHandler pendingRoom = FixtureRoom(500, 600);
            TalkDoerLite pendingKnight = FixtureObjects.TutorialKnight(pendingRoom, "Begin Fight");
            pendingClient.Use();
            StaticReferenceManager.AllNpcs.Add(pendingKnight);
            pendingClient.FixtureTick();
            pendingClient.FixtureReceive(NpcTutorialWire.Write(new NpcTutorialKill { Sequence = 7, RoomX = 500, RoomY = 600 }, ProtocolRevision));
            pendingClient.FixtureReceive(NpcTutorialWire.Write(new NpcTutorialKill { Sequence = 8, RoomX = 500, RoomY = 600 }, ProtocolRevision));
            pendingKnight.GetComponents<PlayMakerFSM>()[0].Fsm.SetState("Wait For Fight End");
            pendingClient.FixtureTick();
            Check(pendingKnight.GetComponents<PlayMakerFSM>()[0].Fsm.EnemyKilledRequests == 1
                && pendingClient.npcTutorialPending.Count == 0,
                "pending keeps only the newest legitimate sequence");

            EtgMultiplayerPlugin reentryClient = new EtgMultiplayerPlugin { hosting = false, HasManualPeer = true };
            EtgMultiplayerPlugin.Instance = reentryClient;
            RoomHandler reentryRoom = FixtureRoom(800, 900);
            TalkDoerLite reentryKnight = FixtureObjects.TutorialKnight(reentryRoom, "Wait For Fight End");
            reentryClient.Use();
            StaticReferenceManager.AllNpcs.Add(reentryKnight);
            reentryClient.FixtureTick();
            PlayMakerFSM reentryMachine = reentryKnight.GetComponents<PlayMakerFSM>()[0];
            reentryClient.FixtureReceive(NpcTutorialWire.Write(new NpcTutorialKill { Sequence = 51, RoomX = 800, RoomY = 900 }, ProtocolRevision));
            Check(reentryMachine.Fsm.EnemyKilledRequests == 1 && reentryMachine.Fsm.ActiveState.Name == "Success",
                "reentry setup applies the first kill exactly once");
            reentryMachine.Fsm.SetState("Wait For Fight End");
            reentryClient.FixtureReceive(NpcTutorialWire.Write(new NpcTutorialKill { Sequence = 52, RoomX = 800, RoomY = 900 }, ProtocolRevision));
            Check(reentryMachine.Fsm.EnemyKilledRequests == 2 && reentryMachine.Fsm.ActiveState.Name == "Success"
                && reentryClient.npcTutorialPending.Count == 0,
                "newer packet after applied sequence reenters Wait once");
            reentryMachine.Fsm.SetState("Wait For Fight End");
            reentryClient.FixtureReceive(NpcTutorialWire.Write(new NpcTutorialKill { Sequence = 51, RoomX = 800, RoomY = 900 }, ProtocolRevision));
            reentryClient.FixtureTick();
            Check(reentryMachine.Fsm.EnemyKilledRequests == 2 && reentryMachine.Fsm.ActiveState.Name == "Wait For Fight End"
                && reentryClient.npcTutorialPending.Count == 0,
                "older sequence after applied/reentry stays retired");
        }

        private static void ReplicaDeathAndNonTutorial()
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { hosting = false, HasManualPeer = true };
            EtgMultiplayerPlugin.Instance = client;
            RoomHandler room = FixtureRoom(100, 200);
            TalkDoerLite clientKnight = FixtureObjects.TutorialKnight(room, "Wait For Fight End");
            HealthHaver replica = FixtureEnemy(room);
            clientKnight.HostileObject = replica.aiActor;
            client.Use();
            StaticReferenceManager.AllNpcs.Add(clientKnight);
            client.FixtureTick();
            replica.FinalizeDeath();
            Check(client.sent.Count == 0, "client replica finalization emits nothing");
            Check(clientKnight.GetComponents<PlayMakerFSM>()[0].Fsm.EnemyKilledEdges == 0,
                "client replica finalization does not locally re-enter Success");
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true, HasManualPeer = false };
            host.Use();
            StaticReferenceManager.AllNpcs.Clear();
            GameManager.Instance.InTutorial = false;
            host.FixtureFinalizeDeath(FixtureEnemy(room));
            Check(host.sent.Count == 0, "non-tutorial death emits nothing");
            GameManager.Instance.InTutorial = true;
            HealthHaver player = FixtureEnemy(room);
            player.isPlayerCharacter = true;
            host.FixtureFinalizeDeath(player);
            Check(host.sent.Count == 0, "player finalization emits nothing");
        }

        private static void NormalRoomClear()
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true, HasManualPeer = false };
            EtgMultiplayerPlugin.Instance = host;
            RoomHandler room = FixtureRoom(100, 200);
            TalkDoerLite knight = FixtureObjects.TutorialKnight(room, "Wait For Fight End");
            host.Use();
            StaticReferenceManager.AllNpcs.Add(knight);
            host.FixtureTick();
            room.ClearedCalls++;
            knight.GetComponents<PlayMakerFSM>()[0].SendEvent("roomCleared");
            Check(knight.GetComponents<PlayMakerFSM>()[0].Fsm.ActiveState.Name == "Wait For Fight End",
                "ordinary roomCleared has no tutorial FSM edge");
            knight.SendPlaymakerEvent("roomCleared");
            Check(host.sent.Count == 0, "ordinary room clear does not synthesize tutorial packet");
            Check(knight.GetComponents<PlayMakerFSM>()[0].Fsm.EnemyKilledEdges == 0, "ordinary room clear does not synthesize enemyKilled");
        }

        private static void SameRoomUnrelatedDeath()
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true, HasManualPeer = false };
            EtgMultiplayerPlugin.Instance = host;
            RoomHandler room = FixtureRoom(100, 200);
            TalkDoerLite knight = FixtureObjects.TutorialKnight(room, "Wait For Fight End");
            HealthHaver fight = FixtureEnemy(room);
            HealthHaver unrelated = FixtureEnemy(room);
            knight.HostileObject = fight.aiActor;
            host.Use();
            StaticReferenceManager.AllNpcs.Add(knight);
            host.FixtureTick();
            host.FixtureFinalizeDeath(unrelated);
            Check(host.sent.Count == 0, "same-room unrelated death does not emit tutorial packet");
            host.FixtureFinalizeDeath(fight);
            Check(host.sent.Any(delivery => delivery.Packet[4] == NpcTutorialWire.Message),
                "actual tutorial HostileObject death still emits once");
        }

        private static void WireShapeAndRejections()
        {
            NpcTutorialKill value = new NpcTutorialKill { Sequence = 1, RoomX = 100, RoomY = 200 };
            byte[] packet = NpcTutorialWire.Write(value, ProtocolRevision);
            Check(packet.Length == 20, "packet is exactly 20 bytes");
            Check(packet[4] == 0x6D && packet[5] == 0 && packet[6] == 0 && packet[7] == ProtocolRevision, "header opcode/reserved/revision");
            NpcTutorialKill round;
            Check(NpcTutorialWire.TryRead(packet, ProtocolRevision, out round) && round.Sequence == 1
                && round.RoomX == 100 && round.RoomY == 200, "roundtrip preserves fields");
            Check(!NpcTutorialWire.TryRead(null, ProtocolRevision, out round), "null is rejected");
            Check(!NpcTutorialWire.TryRead(new byte[19], ProtocolRevision, out round), "wrong length is rejected");
            Check(!NpcTutorialWire.TryRead(new byte[21], ProtocolRevision, out round), "trailing byte is rejected");
            byte[] bad = (byte[])packet.Clone(); bad[0] ^= 1; Check(!NpcTutorialWire.TryRead(bad, ProtocolRevision, out round), "wrong magic is rejected");
            bad = (byte[])packet.Clone(); bad[4] = 0x6E; Check(!NpcTutorialWire.TryRead(bad, ProtocolRevision, out round), "wrong opcode is rejected");
            bad = (byte[])packet.Clone(); bad[5] = 1; Check(!NpcTutorialWire.TryRead(bad, ProtocolRevision, out round), "reserved byte 5 is rejected");
            bad = (byte[])packet.Clone(); bad[6] = 1; Check(!NpcTutorialWire.TryRead(bad, ProtocolRevision, out round), "reserved byte 6 is rejected");
            bad = (byte[])packet.Clone(); bad[7] ^= 1; Check(!NpcTutorialWire.TryRead(bad, ProtocolRevision, out round), "wrong revision is rejected");
            bad = (byte[])packet.Clone(); bad[8] = bad[9] = bad[10] = bad[11] = 0;
            Check(!NpcTutorialWire.TryRead(bad, ProtocolRevision, out round), "zero sequence is rejected");
            Check(IsNpcTutorialComplete(packet), "receive boundary accepts the exact tutorial packet");
            Check(!IsNpcTutorialComplete(null), "receive boundary rejects null");
            Check(!IsNpcTutorialComplete(new byte[19]), "receive boundary rejects truncation");
            Check(!IsNpcTutorialComplete(new byte[21]), "receive boundary rejects trailing bytes");
            bad = (byte[])packet.Clone(); bad[7] ^= 1;
            Check(!IsNpcTutorialComplete(bad), "receive boundary rejects wrong revision");
            bad = (byte[])packet.Clone(); bad[8] = bad[9] = bad[10] = bad[11] = 0;
            Check(!IsNpcTutorialComplete(bad), "receive boundary rejects zero sequence");
            Check(WireProtocol.ScopeOf(NpcTutorialWire.Message) == WireProtocol.ScopeFloor, "tutorial opcode is floor scoped");
            TransportOpcodePolicy policy;
            Check(EtgMultiplayerTransportPolicy.TryGet(NpcTutorialWire.Message, out policy)
                && policy.Channel == ChannelId.Event && policy.Delivery == DeliveryKind.ReliableNoNagle,
                "tutorial opcode policy is Event/ReliableNoNagle");
        }

        public static int Main(string[] arguments)
        {
            selected = arguments.Length == 0 ? "All" : arguments[0];
            try
            {
                Case("host-only", HostOnlyFinalization);
                Case("client-only", ClientOnlyApply);
                Case("duplicate-old", DuplicateAndOldSequence);
                Case("late-binding", PacketBeforeBinding);
                Case("wrong-identity", WrongIdentityStateAndOrigin);
                Case("non-wait-state", NonWaitState);
                Case("pending-until-wait", PendingUntilWait);
                Case("pending-ordering", PendingOrdering);
                Case("replica-and-nontutorial", ReplicaDeathAndNonTutorial);
                Case("normal-room-clear", NormalRoomClear);
                Case("same-room-unrelated", SameRoomUnrelatedDeath);
                Case("wire", WireShapeAndRejections);
                if (cases == 0) throw new ArgumentException("Unknown case " + selected);
            }
            catch (Exception error) { errors++; Console.WriteLine("ERROR setup: " + error); }
            Console.WriteLine("NPC-TUTORIAL cases=" + cases + " checks=" + checks + " failures=" + failures
                + " errors=" + errors + " nativeUnity=false");
            return errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}
