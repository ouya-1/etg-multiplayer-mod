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
    }
}
