using System;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void SubmitMazeInput(MazeWorld host, MazeWorld client)
        {
            RoomHandler clientRoom = client.Game.PrimaryPlayer.CurrentRoom;
            if (!host.Game.Dungeon.data.rooms.Exists(room => NetworkRoomKey(room.area.basePosition)
                == NetworkRoomKey(clientRoom.area.basePosition)))
                host.Game.Dungeon.data.rooms.Add(Room(clientRoom.area.PrototypeRoomName, clientRoom.area.basePosition));
            client.Use(); client.Plugin.SendRatMazeInput(1f);
            byte[] packet = client.Plugin.uplink;
            host.Use();
            if (!host.Plugin.playerVitals.ContainsKey(1)) host.Plugin.playerVitals[1] = new PlayerVitals();
            host.Plugin.HandleRatMazeInput(packet, new Peer { assignedSlot = 1 });
        }

        private static void GhostHost()
        {
            MazeWorld host = Create(false), client = Create(true);
            host.Enter(); client.Receive(host.Plugin.sent);
            host.Use();
            host.Game.PrimaryPlayer.IsGhost = true;
            host.Game.PrimaryPlayer.healthHaver.IsDead = true;
            Check(host.Game.BestActivePlayer == null, "actual native BestActivePlayer has no local living partner");
            SubmitMazeInput(host, client); host.Update();
            Check(host.Plugin.ratMazeDriver == 1, "living remote takes over when host becomes a ghost");
            for (int step = 0; step < 6; step++)
            {
                client.Exit(DungeonData.Direction.NORTH);
                if (step == 0)
                {
                    client.Game.PrimaryPlayer.InExitCell = true;
                    SubmitMazeInput(host, client); host.Update();
                    Check((int)RatMazeStep.GetValue(host.Controller) == 0, "native exit-cell hold uses the remote sample");
                    client.Game.PrimaryPlayer.InExitCell = false;
                }
                SubmitMazeInput(host, client); host.Update();
                uint sequence = host.Plugin.ratMazeFrame.Value.Sequence;
                int errors = (int)RatMazeErrors.GetValue(host.Controller);
                host.Update();
                Check(host.Plugin.ratMazeFrame.Value.Sequence == sequence
                    && (int)RatMazeErrors.GetValue(host.Controller) == errors,
                    "old pre-warp sample cannot advance or fail a second time");
                client.Receive(host.Plugin.sent);
                Check(client.Game.PrimaryPlayer.CurrentRoom.area.basePosition.x == host.Game.PrimaryPlayer.CurrentRoom.area.basePosition.x,
                    "ghost host and live remote share the native target");
                float relative = step == 5 ? 13 : 10;
                Check(client.Game.PrimaryPlayer.transform.position.x == client.Game.PrimaryPlayer.CurrentRoom.area.basePosition.x + relative
                    && client.Game.PrimaryPlayer.transform.position.y == client.Game.PrimaryPlayer.CurrentRoom.area.basePosition.y + relative,
                    "native landing uses remote source-room offset and character feet");
                Check(host.Game.PrimaryPlayer.IsGhost && host.Game.PrimaryPlayer.healthHaver.IsDead,
                    "routing the live input never revives or unghosts the host");
            }
            Check(host.Game.PrimaryPlayer.CurrentRoom == host.Waiting && client.Game.PrimaryPlayer.CurrentRoom == client.Waiting
                && !(bool)RatMazeActive.GetValue(host.Controller), "live client completes native six-step victory with ghost host");
        }

        private static void EntryOrder()
        {
            MazeWorld host = Create(false), client = Create(true);
            client.Enter();
            client.Receive(host.Plugin.sent);
            Check(client.Game.PrimaryPlayer.CurrentRoom == client.Central[0] && client.Game.PrimaryPlayer.warps == 0,
                "initial non-entered baseline cannot drag a client out of RAT_BASE");
            Check(client.Plugin.RatMazeBaselineReady, "initial state can install without a forced rendezvous");
            SubmitMazeInput(host, client); host.Update(); client.Receive(host.Plugin.sent);
            Check(host.Plugin.ratMazeDriver == 1 && host.Game.PrimaryPlayer.CurrentRoom == host.Central[0]
                && (bool)RatMazeEntered.GetValue(host.Controller), "first eligible live entrant leads and brings the waiting host");
            host.Update();
            Check(host.Plugin.ratMazeDriver == 1, "living host does not steal the established remote leader");
            client.Exit(DungeonData.Direction.EAST);
            SubmitMazeInput(host, client); host.Update(); client.Receive(host.Plugin.sent);
            Check((int)RatMazeErrors.GetValue(host.Controller) == 1 && (int)RatMazeLivingRoom.GetValue(host.Controller) == 6,
                "remote first entrant still suffers the native temporary failure");
            host.Use(); host.Plugin.playerVitals[1].down = true; host.Update();
            Check(host.Plugin.ratMazeDriver == 0, "downed remote leader yields to the living host");
        }

        private static void InputShape()
        {
            RatMazeInputFrame value = new RatMazeInputFrame { Slot = 1, Sequence = 3, Room = 44,
                X = 10, Y = 12, FootOffsetX = .5f, FootOffsetY = 1, InExit = true };
            byte[] packet = RatMazeInputWire.Write(value, Magic, ProtocolRevision);
            RatMazeInputFrame read;
            Check(packet.Length == 40 && packet[25] == 20 && packet[24] == 6
                && RatMazeInputWire.TryRead(packet, Magic, ProtocolRevision, out read)
                && read.InExit && read.Sequence == 3 && read.FootOffsetX == .5f,
                "maze input shares kind 20 with a distinct request direction");
            packet[5] = 0;
            Check(!RatMazeInputWire.TryRead(packet, Magic, ProtocolRevision, out read), "host slot is not a remote input");
        }

        private static void SameProcessRecovery()
        {
            MazeWorld host = Create(false), client = Create(true);
            host.Enter(); host.Exit(DungeonData.Direction.NORTH); client.Receive(host.Plugin.sent);
            uint sequence = client.Plugin.ratMazeAppliedSequence;
            int warps = client.Game.PrimaryPlayer.warps;
            host.Use(); host.Game.PrimaryPlayer.transform.position = new Vector2(217, 112);
            host.Plugin.TickRatMaze(1f); client.Receive(host.Plugin.sent);
            Check(client.Plugin.ratMazeFrame.Value.Sequence == sequence && client.Game.PrimaryPlayer.warps == warps,
                "same-sequence live rendezvous update does not pull an online client");
            client.Plugin.clientRecoveryRequired = true;
            client.Plugin.clientRecoveryApplied = false;
            client.Game.PrimaryPlayer.transform.position = client.Central[4].Epicenter.ToVector2();
            client.Game.PrimaryPlayer.ForceChangeRoom(client.Central[4]);
            client.Plugin.ResetRatMazeRecoveryBaseline();
            Check(!client.Plugin.RatMazeBaselineReady && !client.Plugin.ApplyRatMazeBaseline()
                && client.Game.PrimaryPlayer.warps == warps, "recovery reset still waits for the personal journal");
            client.Plugin.clientRecoveryApplied = true;
            client.Plugin.TickRatMaze(1f);
            Check(!client.Plugin.RatMazeBaselineReady && client.Game.PrimaryPlayer.warps == warps,
                "environment tick cannot consume recovery apply before the world position restore");
            Check(!client.Plugin.ApplyRatMazeBaseline() && !client.Plugin.ratMazeFrame.HasValue,
                "personal restore discards the old target and waits for a new host snapshot");
            client.Receive(host.Plugin.sent);
            Check(client.Plugin.ApplyRatMazeBaseline() && client.Plugin.ratMazeAppliedSequence == sequence
                && client.Game.PrimaryPlayer.CurrentRoom == client.Central[1]
                && client.Game.PrimaryPlayer.transform.position.x == 218
                && client.Game.PrimaryPlayer.warps == warps + 1,
                "same-process same-floor recovery applies the newer target at the same sequence once");
            client.Plugin.ApplyRatMazeBaseline(); client.Receive(host.Plugin.sent);
            Check(client.Game.PrimaryPlayer.warps == warps + 1, "recovery handshake retries do not repeat the forced apply");
            client.Plugin.clientRecoveryRequired = false;
            client.Receive(host.Plugin.sent);
            Check(client.Game.PrimaryPlayer.warps == warps + 1, "online duplicates stay deduplicated after recovery");
            host.Use(); host.Game.PrimaryPlayer.transform.position = new Vector2(225, 119);
            host.Plugin.TickRatMaze(1f); client.Receive(host.Plugin.sent);
            client.Plugin.clientHostResumeRequired = true;
            client.Plugin.clientHostResumeApplied = false;
            client.Plugin.ResetRatMazeRecoveryBaseline();
            Check(!client.Plugin.ApplyRatMazeBaseline(), "host continuation still waits for personal restore");
            client.Plugin.clientHostResumeApplied = true;
            client.Plugin.TickRatMaze(1f);
            Check(!client.Plugin.RatMazeBaselineReady, "environment tick leaves continuation apply to the restore path");
            Check(!client.Plugin.ApplyRatMazeBaseline() && !client.Plugin.ratMazeFrame.HasValue,
                "host continuation also waits for a new snapshot after resetting the baseline");
            client.Receive(host.Plugin.sent);
            Check(client.Plugin.ApplyRatMazeBaseline() && client.Game.PrimaryPlayer.transform.position.x == 226,
                "host continuation can reapply the same sequence after its personal restore");
        }

        private static void AddMazeExit(RoomHandler room)
        {
            object key = new object();
            RuntimeRoomExitData exit = new RuntimeRoomExitData { ExitOrigin = new IntVector2(1, 1) };
            IntVector2 cell = room.area.basePosition + new IntVector2(1, 1);
            RuntimeExitDefinition definition = new RuntimeExitDefinition { downstreamRoom = room, upstreamRoom = room };
            definition.IntermediaryCells.Add(cell);
            room.area.instanceUsedExits.Add(key);
            room.area.exitToLocalDataMap.Add(key, exit);
            room.exitDefinitionsByExit.Add(exit, definition);
        }

        private static void Occlusion()
        {
            MazeWorld host = Create(false), client = Create(true);
            foreach (RoomHandler room in host.Game.Dungeon.data.rooms) AddMazeExit(room);
            foreach (RoomHandler room in client.Game.Dungeon.data.rooms) AddMazeExit(room);
            IntVector2 firstCell = client.Central[0].area.basePosition + new IntVector2(1, 1);
            host.Enter(); client.Receive(host.Plugin.sent);
            Check(!host.Plugin.ratMazeFrame.Value.Occlusion && !client.Plugin.ratMazeFrame.Value.Occlusion
                && host.Pixels.modifiedRanges == 0 && client.Pixels.modifiedRanges == 0
                && !client.Game.Dungeon.data[firstCell].occlusionData.overrideOcclusion,
                "native first entry and client rendezvous leave the nonempty exit unrevealed");
            for (int step = 0; step < 6; step++)
            {
                host.Exit(DungeonData.Direction.NORTH); client.Receive(host.Plugin.sent);
                int reveals = step < 5 ? step + 1 : 5;
                Check(host.Pixels.modifiedRanges == reveals && client.Pixels.modifiedRanges == reveals,
                    "client replays actual native continuation occlusion but not victory occlusion");
                Check(client.Plugin.ratMazeFrame.Value.Occlusion == (step < 5),
                    "wire preserves the actual native transition occlusion marker");
                client.Receive(host.Plugin.sent);
                Check(client.Pixels.modifiedRanges == reveals, "duplicate snapshots do not reveal another exit");
            }
            IntVector2 continuedCell = client.Central[1].area.basePosition + new IntVector2(1, 1);
            IntVector2 victoryCell = client.Waiting.area.basePosition + new IntVector2(1, 1);
            Check(client.Game.Dungeon.data[continuedCell].occlusionData.overrideOcclusion
                && !client.Game.Dungeon.data[victoryCell].occlusionData.overrideOcclusion,
                "nonempty exit cells expose continuation changes and remain untouched on victory");
            host.Game.PrimaryPlayer.CurrentRoom = host.Game.Dungeon.data.Entrance;
            host.Game.PrimaryPlayer.transform.position = host.Game.PrimaryPlayer.CurrentRoom.Epicenter.ToVector2();
            host.Update(); client.Receive(host.Plugin.sent);
            Check(!client.Plugin.ratMazeFrame.Value.Occlusion && host.Pixels.modifiedRanges == 5
                && client.Pixels.modifiedRanges == 5, "entrance reset does not retain the old occlusion marker");
            host.Enter(); client.Receive(host.Plugin.sent);
            for (int mistake = 0; mistake < 3; mistake++)
            {
                host.Exit(DungeonData.Direction.EAST); client.Receive(host.Plugin.sent);
                Check(client.Plugin.ratMazeFrame.Value.Occlusion && host.Pixels.modifiedRanges == 6 + mistake
                    && client.Pixels.modifiedRanges == 6 + mistake,
                    "temporary and final failures retain their actual native exit occlusion");
            }
            MazeWorld waitingHost = Create(false), firstClient = Create(true);
            AddMazeExit(waitingHost.Central[0]); AddMazeExit(firstClient.Central[0]);
            firstClient.Enter(); firstClient.Receive(waitingHost.Plugin.sent);
            SubmitMazeInput(waitingHost, firstClient); waitingHost.Update(); firstClient.Receive(waitingHost.Plugin.sent);
            Check(waitingHost.Pixels.modifiedRanges == 0 && firstClient.Pixels.modifiedRanges == 0,
                "remote first-entry gathering also leaves both nonempty exits unrevealed");
        }
    }
}
