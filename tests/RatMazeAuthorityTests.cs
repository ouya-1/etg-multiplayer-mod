using System;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class MazeWorld
        {
            internal EtgMultiplayerPlugin Plugin;
            internal GameManager Game;
            internal ResourcefulRatMazeSystemController Controller;
            internal Pixelator Pixels = new Pixelator();
            internal RoomHandler[] Central = new RoomHandler[8];
            internal RoomHandler Fail, Waiting;
            internal void Use() { Instance = Plugin; GameManager.Instance = Game; Pixelator.Instance = Pixels; }
            internal void Update()
            {
                Use();
                AccessTools.Method(typeof(ResourcefulRatMazeSystemController), "Update").Invoke(Controller, null);
            }
            internal void Enter()
            {
                Game.PrimaryPlayer.CurrentRoom = Central[0];
                Game.PrimaryPlayer.transform.position = Central[0].Epicenter.ToVector2();
                Update();
            }
            internal void Exit(DungeonData.Direction direction)
            {
                RoomHandler current = Game.PrimaryPlayer.CurrentRoom;
                IntVector2 delta = direction == DungeonData.Direction.NORTH ? new IntVector2(0, 30)
                    : direction == DungeonData.Direction.EAST ? new IntVector2(30, 0)
                    : direction == DungeonData.Direction.SOUTH ? new IntVector2(0, -30) : new IntVector2(-30, 0);
                RoomHandler side = Room("side", current.area.basePosition + delta);
                Game.Dungeon.data.rooms.Add(side);
                Game.PrimaryPlayer.CurrentRoom = side;
                Game.PrimaryPlayer.transform.position = side.Epicenter.ToVector2();
                Update();
            }
            internal void Receive(byte[] packet)
            {
                Use(); Plugin.HandleRatMazeState(packet); Plugin.TickRatMaze(1f);
            }
        }

        private static int checks;
        private static void Check(bool condition, string description)
        {
            checks++;
            if (!condition) throw new Exception(description);
        }
        private static RoomHandler Room(string name, IntVector2 origin)
        {
            return new RoomHandler { area = new CellArea { PrototypeRoomName = name, basePosition = origin } };
        }
        private static MazeWorld Create(bool client)
        {
            MazeWorld world = new MazeWorld { Plugin = new EtgMultiplayerPlugin { IsClient = client }, Game = new GameManager() };
            world.Plugin.currentFloorDescriptor = new FloorDescriptor { ratSolution = new byte[6] };
            for (int index = 0; index < 8; index++)
            {
                world.Central[index] = Room("central" + index, new IntVector2(100 + 100 * index, 100));
                if (index != 0) world.Central[index].area.PrototypeRoomSpecialSubcategory = PrototypeDungeonRoom.RoomSpecialSubCategory.NPC_STORY;
                world.Game.Dungeon.data.rooms.Add(world.Central[index]);
            }
            world.Game.Dungeon.data.Entrance = Room("entrance", new IntVector2(10, 10));
            world.Fail = Room("RAT_FailRoom_Elevator", new IntVector2(1000, 100));
            world.Waiting = Room("waiting", new IntVector2(1100, 100));
            world.Waiting.distanceFromEntrance = 10;
            RoomHandler approach = Room("approach", new IntVector2(1200, 100));
            approach.distanceFromEntrance = 11; approach.connectedRooms.Add(world.Waiting);
            RoomHandler boss = Room("boss", new IntVector2(1300, 100));
            boss.area.PrototypeRoomCategory = PrototypeDungeonRoom.RoomCategory.BOSS;
            boss.distanceFromEntrance = 12; boss.connectedRooms.Add(approach);
            world.Game.Dungeon.data.rooms.AddRange(new[] { world.Game.Dungeon.data.Entrance, world.Fail, world.Waiting, approach, boss });
            world.Game.PrimaryPlayer.CurrentRoom = world.Game.Dungeon.data.Entrance;
            world.Game.PrimaryPlayer.transform.position = world.Game.PrimaryPlayer.CurrentRoom.Epicenter.ToVector2();
            world.Game.PrimaryPlayer.specRigidbody.offset = client ? new Vector2(1, 2) : new Vector2(2, 3);
            world.Controller = new ResourcefulRatMazeSystemController();
            world.Use(); world.Controller.Initialize();
            world.Update();
            return world;
        }

        private static void Authority()
        {
            MazeWorld host = Create(false), client = Create(true);
            Check(!client.Plugin.RatMazeBaselineReady, "missing initial snapshot never completes maze baseline");
            host.Enter(); client.Receive(host.Plugin.sent);
            client.Exit(DungeonData.Direction.EAST);
            Check(client.Game.PrimaryPlayer.CurrentRoom.area.PrototypeRoomName == "side", "client must not settle its independent wrong turn");
            for (int step = 0; step < 6; step++)
            {
                host.Exit(DungeonData.Direction.NORTH);
                if (step == 5)
                {
                    host.Plugin.sent = null;
                    Check((bool)RatMazeActive.GetValue(client.Controller), "lost victory snapshot does not invent client success");
                    host.Plugin.TickRatMaze(1f);
                    Check(host.Plugin.sent != null, "inactive victory state continues periodic publication");
                }
                client.Receive(host.Plugin.sent);
                Check(client.Game.PrimaryPlayer.CurrentRoom.area.basePosition.x == host.Game.PrimaryPlayer.CurrentRoom.area.basePosition.x,
                    "every native continuation and victory carries the remote participant");
                Check(client.Game.PrimaryPlayer.specRigidbody.UnitBottomLeft.x == host.Game.PrimaryPlayer.specRigidbody.UnitBottomLeft.x,
                    "native foot offset survives different characters");
            }
            Check(host.Game.PrimaryPlayer.CurrentRoom == host.Waiting && client.Game.PrimaryPlayer.CurrentRoom == client.Waiting,
                "native six-step success reaches the actual pre-boss room");
            Check(!(bool)RatMazeActive.GetValue(client.Controller), "client applies native success terminal");
            Check((int)RatMazeErrors.GetValue(client.Controller) == 0, "client wrong turn never increments team errors");
            int terminalWarps = client.Game.PrimaryPlayer.warps;
            client.Receive(host.Plugin.sent);
            Check(client.Game.PrimaryPlayer.warps == terminalWarps, "repeated victory snapshot does not repeat terminal movement");
            host.Use();
            host.Game.PrimaryPlayer.CurrentRoom = host.Game.Dungeon.data.rooms[host.Game.Dungeon.data.rooms.Count - 1];
            host.Plugin.TickRatMaze(1f);
            Check(!host.Plugin.ratMazeFrame.Value.Move && !host.Plugin.ratMazeFrame.Value.Occlusion
                && host.Plugin.ratMazeFrame.Value.Room == NetworkRoomKey(host.Waiting.area.basePosition),
                "post-maze boss room heartbeat clears Move and Occlusion without pulling peers into boss room");
            host.Game.PrimaryPlayer.CurrentRoom = host.Game.Dungeon.data.Entrance;
            host.Game.PrimaryPlayer.transform.position = host.Game.PrimaryPlayer.CurrentRoom.Epicenter.ToVector2();
            host.Update(); client.Receive(host.Plugin.sent);
            Check(!(bool)RatMazeEntered.GetValue(client.Controller) && (bool)RatMazeActive.GetValue(client.Controller)
                && (int)RatMazeStep.GetValue(client.Controller) == 0, "native entrance reset is shared after terminal");
            MazeWorld uninitClient = Create(true);
            uninitClient.Plugin.ratMazeController = null;
            ResourcefulRatMazeSystemController freshController = new ResourcefulRatMazeSystemController();
            uninitClient.Controller = freshController;
            uninitClient.Update();
            Check(ReferenceEquals(uninitClient.Plugin.ratMazeController, freshController)
                && (bool)RatMazeInitialized.GetValue(freshController),
                "client update binds and initializes maze controller when returning false");
        }

        private static void Failure()
        {
            MazeWorld host = Create(false), client = Create(true);
            host.Enter();
            host.Exit(DungeonData.Direction.EAST); client.Receive(host.Plugin.sent);
            Check((int)RatMazeErrors.GetValue(client.Controller) == 1 && (int)RatMazeLivingRoom.GetValue(client.Controller) == 6,
                "first error preserves native temporary failure room and counter");
            host.Exit(DungeonData.Direction.EAST); client.Receive(host.Plugin.sent);
            Check((int)RatMazeErrors.GetValue(client.Controller) == 2 && (int)RatMazeLivingRoom.GetValue(client.Controller) == 7,
                "second error preserves native temporary failure, not premature final failure");
            host.Exit(DungeonData.Direction.NORTH);
            host.Plugin.sent = null;
            Check((bool)RatMazeActive.GetValue(client.Controller), "lost failure snapshot leaves the old client state pending");
            host.Plugin.TickRatMaze(1f);
            Check(host.Plugin.sent != null, "inactive failure state continues periodic publication");
            client.Receive(host.Plugin.sent);
            Check(host.Game.PrimaryPlayer.CurrentRoom == host.Fail && client.Game.PrimaryPlayer.CurrentRoom == client.Fail,
                "next exit after two mistakes reaches native fail room on both ends");
            Check(!(bool)RatMazeActive.GetValue(client.Controller), "failure terminal stops the client maze");
        }

        private static void Replay()
        {
            MazeWorld host = Create(false), client = Create(true);
            host.Enter(); byte[] old = host.Plugin.sent;
            host.Exit(DungeonData.Direction.NORTH); host.Exit(DungeonData.Direction.EAST);
            byte[] latest = host.Plugin.sent;
            client.Plugin.clientRecoveryRequired = true;
            client.Receive(latest);
            Check(client.Game.PrimaryPlayer.warps == 0, "personal recovery precedes rat baseline movement");
            client.Game.PrimaryPlayer.WarpToPoint(client.Central[4].Epicenter.ToVector2());
            client.Game.PrimaryPlayer.ForceChangeRoom(client.Central[4]);
            client.Plugin.clientRecoveryApplied = true;
            client.Receive(latest);
            client.Plugin.ApplyRatMazeBaseline();
            client.Plugin.clientRecoveryRequired = false;
            Check(client.Game.PrimaryPlayer.CurrentRoom == client.Central[6]
                && (int)RatMazeErrors.GetValue(client.Controller) == 1
                && (bool)RatMazeEntered.GetValue(client.Controller), "restarted controller inherits maze state and replaces journal coordinate");
            Check(client.Plugin.RatMazeBaselineReady, "applied current snapshot completes maze baseline");
            int warps = client.Game.PrimaryPlayer.warps;
            client.Receive(latest); client.Receive(old);
            Check(client.Game.PrimaryPlayer.warps == warps, "duplicates and reordered snapshots never repeat a transition");
            host.Use(); host.Game.PrimaryPlayer.transform.position = new Vector2(717, 112);
            host.Plugin.TickRatMaze(1f); client.Receive(host.Plugin.sent);
            Check(client.Game.PrimaryPlayer.warps == warps, "periodic current rendezvous does not tether online clients");
            MazeWorld late = Create(true); late.Receive(host.Plugin.sent);
            Check(late.Game.PrimaryPlayer.warps == 1 && late.Game.PrimaryPlayer.transform.position.x == 718,
                "late join uses current host rendezvous once, without replaying old turns");
            late.Use(); late.Plugin.ClearRatMaze();
            Check(!late.Plugin.RatMazeBaselineReady, "new floor clears the applied rat baseline");
        }

        private sealed class ValueEqualNote : JournalEntry
        {
            public override bool Equals(object obj) { return obj is JournalEntry; }
            public override int GetHashCode() { return 101; }
        }

        private static void Notes()
        {
            MazeWorld client = Create(true); client.Use();
            client.Plugin.currentFloorDescriptor = new FloorDescriptor { scene = "tt_mines" };
            GameManager.Hash = 9821;
            DungeonData.Direction local = GameManager.GetResourcefulRatSolution()[0];
            byte shared = (byte)(local == DungeonData.Direction.NORTH ? DungeonData.Direction.EAST : DungeonData.Direction.NORTH);
            JournalEntry note = new JournalEntry { SpecialIdentifier = JournalEntry.CustomJournalEntryType.RAT_NOTE_01 };
            string localText = note.GetAmmonomiconFullEntry(false, false);
            client.Plugin.currentFloorDescriptor = new FloorDescriptor { ratSolution = new byte[] { shared, 0, 0, 0, 0, 0 } };
            string sharedText = note.GetAmmonomiconFullEntry(false, false);
            Check(sharedText != localText && sharedText.EndsWith(((DungeonData.Direction)shared).ToString()),
                "cached pre-floor note changes to shared answer");
            ValueEqualNote firstNote = new ValueEqualNote { SpecialIdentifier = JournalEntry.CustomJournalEntryType.RAT_NOTE_01 };
            ValueEqualNote clonedNote = new ValueEqualNote { SpecialIdentifier = JournalEntry.CustomJournalEntryType.RAT_NOTE_01 };
            client.Plugin.currentFloorDescriptor = new FloorDescriptor { scene = "tt_mines" };
            string firstLocal = firstNote.GetAmmonomiconFullEntry(false, false);
            string clonedLocal = clonedNote.GetAmmonomiconFullEntry(false, false);
            client.Plugin.currentFloorDescriptor = new FloorDescriptor { ratSolution = new byte[] { shared, 0, 0, 0, 0, 0 } };
            Check(clonedLocal == firstLocal && clonedNote.GetAmmonomiconFullEntry(false, false) == sharedText,
                "cloned value-equal JournalEntry keeps independent cache invalidation context");
            client.Plugin.currentFloorDescriptor = null;
            Check(note.GetAmmonomiconFullEntry(false, false) == localText, "leaving rat floor restores the local note");
        }

        private static void Resume()
        {
            MazeWorld host = Create(false); host.Use();
            host.Plugin.currentFloorDescriptor = null;
            FloorDescriptor saved = new FloorDescriptor { ratSolution = new byte[] { 4, 6, 2, 0, 6, 2 } };
            host.Plugin.continuingHostCheckpoint = new HostCheckpoint { floor = saved };
            host.Plugin.hostContinuationPending = true;
            bool entered = false;
            Check(LoadCustomLevelHook(ResourcefulRatScene, ref entered) && entered, "resume invokes normal native floor load");
            Check(ReferenceEquals(host.Plugin.currentFloorDescriptor, saved) && host.Plugin.fixtureDescriptions == 0,
                "resume uses the saved descriptor instead of reconstructing its answer");
            Check(GameManager.GetResourcefulRatSolution()[0] == DungeonData.Direction.SOUTH,
                "host native controller also consumes saved shared answer");
        }

        private static void Shape()
        {
            RatMazeFrame source = new RatMazeFrame { Sequence = 4, Room = 100, Step = 3, LivingRoom = 6,
                Errors = 1, Entered = true, Active = true, X = 120, Y = 40, FootOffsetX = 1, FootOffsetY = 2 };
            byte[] packet = RatMazeWire.Write(source, Magic, ProtocolRevision);
            RatMazeFrame read;
            Check(RatMazeWire.TryRead(packet, Magic, ProtocolRevision, out read) && read.SameProgress(source)
                && read.Sequence == 4 && read.X == 120, "40-byte existing environment channel carries full progress");
            packet[26] = 6;
            Check(!RatMazeWire.TryRead(packet, Magic, ProtocolRevision, out read), "invalid step rejected at wire boundary");
            packet[26] = 3; BitConverter.GetBytes(float.NaN).CopyTo(packet, 16);
            Check(!RatMazeWire.TryRead(packet, Magic, ProtocolRevision, out read), "nonfinite landing rejected at wire boundary");
            byte[] scene = System.Text.Encoding.ASCII.GetBytes(ResourcefulRatScene);
            byte[] floor = new byte[28 + scene.Length + 6]; floor[6] = (byte)scene.Length; scene.CopyTo(floor, 28);
            Check(IsFloorDescriptorPacket(floor), "complete rat descriptor remains legal");
            for (int length = 0; length < floor.Length; length++)
            {
                byte[] shortPacket = new byte[length]; Array.Copy(floor, shortPacket, length);
                Check(!IsFloorDescriptorPacket(shortPacket), "every truncation rejects without throwing: " + length);
            }
            byte[] ordinary = new byte[36]; ordinary[6] = 8;
            System.Text.Encoding.ASCII.GetBytes("tt_mines").CopyTo(ordinary, 28);
            Check(IsFloorDescriptorPacket(ordinary), "ordinary descriptor retains original length");
        }

        public static int Main(string[] args)
        {
            string selected = args.Length == 0 ? "all" : args[0];
            try
            {
                Harmony harmony = new Harmony("etgm.rat-maze.offline");
                new EtgMultiplayerPlugin().InstallRatMazeHooks(harmony);
                harmony.Patch(AccessTools.Method(typeof(GameManager), "GetResourcefulRatSolution"),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ResourcefulRatSolutionPrefix"));
                var cases = new[] { new Action(Authority), Failure, Replay, Notes, Resume, Shape,
                    GhostHost, EntryOrder, InputShape, SameProcessRecovery, Occlusion, ShortReconnect, SlotBaselineReset };
                foreach (Action test in cases)
                    if (selected == "all" || string.Equals(test.Method.Name, selected, StringComparison.OrdinalIgnoreCase)) test();
                Console.WriteLine("RAT-MAZE checks=" + checks + " failures=0 case=" + selected);
                return 0;
            }
            catch (Exception error)
            {
                Console.WriteLine("RAT-MAZE checks=" + checks + " failure=" + error);
                return 1;
            }
        }
    }
}
