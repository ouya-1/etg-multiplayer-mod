using System;
using System.Text;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class RevivalTraversalState
        {
            public int revivalTraversalSamples;
            public float revivalTraversalNextAt;
            public float revivalTraversalUntil;
        }

        private readonly RevivalTraversalState revivalTraversal = new RevivalTraversalState();

        private void BeginRevivalTraversalTrace()
        {
            revivalTraversal.revivalTraversalSamples = 20;
            revivalTraversal.revivalTraversalNextAt = Time.unscaledTime;
            revivalTraversal.revivalTraversalUntil = Time.unscaledTime + 40f;
        }

        private void ClearRevivalTraversalTrace()
        {
            revivalTraversal.revivalTraversalSamples = 0;
            revivalTraversal.revivalTraversalNextAt = revivalTraversal.revivalTraversalUntil = 0f;
        }

        private void TickRevivalTraversalTrace()
        {
            if (revivalTraversal.revivalTraversalSamples <= 0) return;
            GameManager gm = GameManager.Instance;
            float now = Time.unscaledTime;
            if (!sessionStarted || localDowned || gm == null || gm.IsLoadingLevel
                || gm.IsFoyer || now >= revivalTraversal.revivalTraversalUntil)
            {
                ClearRevivalTraversalTrace();
                return;
            }
            if (now < revivalTraversal.revivalTraversalNextAt) return;
            revivalTraversal.revivalTraversalNextAt = now + 2f;
            revivalTraversal.revivalTraversalSamples--;
            // Diagnostics must not interrupt recovery, including during scene teardown.
            try
            {
                PlayerController player = gm.PrimaryPlayer;
                RoomHandler room = player != null ? player.CurrentRoom : null;
                StringBuilder text = new StringBuilder("REVIVE-TRAVERSAL");
                text.Append(" slot=").Append(mySlot).Append(" floor=").Append(myFloor)
                    .Append(" client=").Append(IsClient).Append(" phase=").Append(localLifePhase)
                    .Append(" paused=").Append(gm.IsPaused);
                if (player == null || room == null)
                {
                    LogBoth(text.Append(" missingPlayerOrRoom=true").ToString());
                    return;
                }
                NetworkRoom state;
                bool known = networkRooms.TryGetValue(NetworkRoomKey(room.area.basePosition), out state);
                text.Append(" room=").Append(room.GetRoomName()).Append(" origin=").Append(room.area.basePosition)
                    .Append(" position=").Append(player.transform.position)
                    .Append(" ghost=").Append(player.IsGhost)
                    .Append(" dead=").Append(player.healthHaver == null || player.healthHaver.IsDead)
                    .Append(" input=").Append(player.CurrentInputState)
                    // #413：坑致死复活后「有血不能动」的判据是 `m_isFalling` 没清（`PlayerController.cs:1623`
                    // 的 `if (m_isFalling) return;`）。这三项让下次复现能直接读出来，不必再靠代码路径推断。
                    .Append(" falling=").Append(player.IsFalling)
                    .Append(" collideTileMap=").Append(player.specRigidbody != null
                        ? player.specRigidbody.CollideWithTileMap : false)
                    .Append(" rollState=").Append(player.CurrentRollState)
                    .Append(" roomSealed=").Append(room.IsSealed)
                    .Append(" nativeUnseal=").Append(room.UnsealConditionsMet())
                    .Append(" localEnemies=").Append(room.GetActiveEnemiesCount(RoomHandler.ActiveEnemyType.RoomClear))
                    .Append(" netKnown=").Append(known)
                    .Append(" netFlags=").Append(known ? (int)state.flags : -1)
                    .Append(" netEnemies=").Append(known ? (int)state.enemies : -1)
                    .Append(" assemblyHeld=").Append(BossAssemblyHolding(room));
                if (room.connectedDoors != null)
                {
                    text.Append(" doorCount=").Append(room.connectedDoors.Count);
                    for (int i = 0; i < room.connectedDoors.Count && i < 16; i++)
                    {
                        DungeonDoorController door = room.connectedDoors[i];
                        if (door == null) continue;
                        text.Append(" door[").Append(i).Append("]=").Append(door.transform.position)
                            .Append(",mode:").Append(door.Mode).Append(",sealed:").Append(door.IsSealed)
                            .Append(",locked:").Append(door.isLocked)
                            .Append(",keepBoss:").Append(door.KeepBossDoorSealed)
                            .Append(",subDoor:").Append(door.subsidiaryDoor != null && door.subsidiaryDoor.IsSealed)
                            .Append(",subBlocker:").Append(door.subsidiaryBlocker != null && door.subsidiaryBlocker.isSealed);
                        foreach (BossAssembly gate in bossAssemblies.Values)
                            if (gate.door == door)
                                text.Append(",assemblyPhase:").Append(gate.phase)
                                    .Append(",clientProximityHeld:").Append(IsClient && ClientBossDoorProximityHeld(gate));
                    }
                }
                LogBoth(text.ToString());
            }
            catch (Exception error)
            {
                LogBoth("REVIVE-TRAVERSAL unavailable: " + error.Message);
            }
        }
    }
}
