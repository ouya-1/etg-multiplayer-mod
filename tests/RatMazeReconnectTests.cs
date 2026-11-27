using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private byte[] MazeSlotPacket(Guid wire, uint binding)
        {
            byte[] packet = new byte[52]; // compat 380 assignment, no checkpoint capability selected
            BitConverter.GetBytes(0x4D475445u).CopyTo(packet, 0);
            packet[4] = MsgSlotAssign; packet[5] = 1; packet[6] = 1; packet[7] = 255;
            BitConverter.GetBytes(380).CopyTo(packet, 48);
            participantId.ToByteArray().CopyTo(packet, 8);
            wire.ToByteArray().CopyTo(packet, 24);
            BitConverter.GetBytes(binding).CopyTo(packet, 40);
            packet[44] = 1;
            return packet;
        }

        private static void ShortReconnect()
        {
            MazeWorld host = Create(false), client = Create(true);
            host.Enter(); host.Exit(Dungeonator.DungeonData.Direction.NORTH); client.Receive(host.Plugin.sent);
            EtgMultiplayerPlugin plugin = client.Plugin;
            plugin.clientRecoveryCompletedEpoch = plugin.sessionEpoch;
            plugin.clientRecoveryApplied = true;
            uint sequence = plugin.ratMazeAppliedSequence;
            byte[] slot = plugin.MazeSlotPacket(plugin.wireSessionId, plugin.localOriginBinding);
            for (int reconnect = 0; reconnect < 2; reconnect++)
            {
                int warps = client.Game.PrimaryPlayer.warps;
                host.Use(); host.Game.PrimaryPlayer.transform.position = new Vector2(217 + reconnect * 10, 112);
                host.Plugin.TickRatMaze(1f); client.Receive(host.Plugin.sent);
                Check(plugin.ratMazeFrame.Value.Sequence == sequence && client.Game.PrimaryPlayer.warps == warps,
                    "online same-sequence target update stays deduplicated before reconnect " + reconnect);
                client.Use(); plugin.ResetCurrentClientForReconnect();
                Check(plugin.mySlot == 0 && plugin.fixtureRecoveryProtected
                    && plugin.clientRecoveryCompletedEpoch == plugin.sessionEpoch
                    && plugin.clientRecoveryApplied && !plugin.clientRecoveryRequired,
                    "actual reconnect reset preserves completed epoch and does not request a journal restore " + reconnect);
                Check(plugin.ratMazeAppliedSequence == 0 && !plugin.ratMazeFrame.HasValue
                    && !plugin.ApplyRatMazeBaseline() && client.Game.PrimaryPlayer.warps == warps,
                    "actual connection reset discards the applied and pending maze baseline " + reconnect);
                plugin.sinceLastRx = 0f;
                client.Receive(host.Plugin.sent);
                Check(plugin.ratMazeFrame.HasValue && plugin.ClientRecoveryBlocked
                    && client.Game.PrimaryPlayer.warps == warps && plugin.ratMazeAppliedSequence == 0,
                    "packets received before reassignment cannot move the unassigned client " + reconnect);
                plugin.AcceptMazeSlotAssignment(slot);
                Check(plugin.mySlot == 1 && !plugin.clientRecoveryRequired
                    && plugin.clientRecoveryCompletedEpoch == plugin.sessionEpoch
                    && !plugin.ratMazeFrame.HasValue && plugin.ratMazeAppliedSequence == 0,
                    "actual first-slot branch clears preassignment state even when completed epoch skips journal " + reconnect);
                plugin.TickRatMaze(1f);
                Check(!plugin.ApplyRatMazeBaseline() && client.Game.PrimaryPlayer.warps == warps,
                    "reassigned client waits for a fresh host snapshot before applying " + reconnect);
                host.Use(); host.Game.PrimaryPlayer.transform.position = new Vector2(221 + reconnect * 10, 114);
                host.Plugin.TickRatMaze(1f); client.Receive(host.Plugin.sent);
                Check(plugin.RatMazeBaselineReady && plugin.ratMazeAppliedSequence == sequence
                    && client.Game.PrimaryPlayer.warps == warps + 1
                    && client.Game.PrimaryPlayer.transform.position.x == 222 + reconnect * 10,
                    "new same-sequence snapshot converges the short reconnect exactly once " + reconnect);
                plugin.AcceptMazeSlotAssignment(slot);
                client.Receive(host.Plugin.sent); plugin.TickRatMaze(1f);
                Check(plugin.ratMazeFrame.HasValue && plugin.ratMazeAppliedSequence == sequence
                    && client.Game.PrimaryPlayer.warps == warps + 1,
                    "ordinary duplicate assignment and snapshots do not reset or repeat movement " + reconnect);
            }
        }

        private static void SlotBaselineReset()
        {
            MazeWorld host = Create(false), client = Create(true);
            host.Enter(); client.Receive(host.Plugin.sent);
            EtgMultiplayerPlugin plugin = client.Plugin;
            plugin.clientRecoveryCompletedEpoch = plugin.sessionEpoch;
            uint sequence = plugin.ratMazeAppliedSequence;
            for (int change = 0; change < 2; change++)
            {
                int warps = client.Game.PrimaryPlayer.warps;
                Guid wire = change == 0 ? plugin.wireSessionId : new Guid("bbbbbbbb-cccc-dddd-eeee-ffffffffffff");
                uint binding = change == 0 ? plugin.localOriginBinding + 1 : plugin.localOriginBinding;
                client.Use(); plugin.AcceptMazeSlotAssignment(plugin.MazeSlotPacket(wire, binding));
                Check(!plugin.ratMazeFrame.HasValue && plugin.ratMazeAppliedSequence == 0
                    && plugin.mySlot == 1 && !plugin.clientRecoveryRequired,
                    "actual binding or wire change invalidates the baseline without a first-slot assignment " + change);
                plugin.HasManualPeer = false;
                client.Receive(host.Plugin.sent);
                Check(client.Game.PrimaryPlayer.warps == warps && plugin.ratMazeAppliedSequence == 0,
                    "missing manual peer blocks automatic maze apply " + change);
                plugin.HasManualPeer = true;
                plugin.gunSoulWorldRecovering = true;
                plugin.TickRatMaze(1f);
                Check(client.Game.PrimaryPlayer.warps == warps && plugin.ratMazeAppliedSequence == 0,
                    "existing world recovery gate blocks automatic maze apply " + change);
                plugin.gunSoulWorldRecovering = false;
                plugin.TickRatMaze(1f);
                Check(plugin.RatMazeBaselineReady && plugin.ratMazeAppliedSequence == sequence
                    && client.Game.PrimaryPlayer.warps == warps + 1,
                    "baseline applies once when the existing connection and recovery gates reopen " + change);
                plugin.AcceptMazeSlotAssignment(plugin.MazeSlotPacket(wire, binding));
                client.Receive(host.Plugin.sent);
                Check(client.Game.PrimaryPlayer.warps == warps + 1 && plugin.RatMazeBaselineReady,
                    "repeated assignment with unchanged binding keeps the applied baseline " + change);
            }
        }
    }
}
