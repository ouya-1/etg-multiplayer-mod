public sealed partial class LocalLifecycle2419
{
    internal class CameraController { internal void ForceToPlayerPosition(PlayerController player) {} }
    internal class GameObject {}
    int lastFollowedFloor = 3;
    static float ComputeLocalGhostSpeed(PlayerController player) { return 7f; }
    static Vector2 SafeHotJoinWarpPosition(Vector2 anchor) { return anchor; }
    void ShowGhostRoom(RoomHandler room, PlayerController player, bool restoring) {}

    sealed class WaitInput : ReconnectWait.IHost
    {
        public int floor;
        public bool WaitClient { get { return true; } }
        public int ActiveWaitFloor() { return floor; }
        public PlayerController PrepareWaitInput(ref GameObject clock) { return Player; }
        public void LockWaitInput(GameObject clock, PlayerController player) { player.waitLocked = true; }
        public void UnlockWaitInput(GameObject clock, PlayerController player) { player.ClearInputOverride(ReconnectWait.InputKey); }
        public bool WaitTargetDone(object seat, int generation) { throw new NotSupportedException(); }
        public void AdvanceWaitRevision() { throw new NotSupportedException(); }
        public void BroadcastWaitDecision() { throw new NotSupportedException(); }
        public bool DrawWaitOverlay(ReconnectWait wait) { throw new NotSupportedException(); }
    }
    void WaitFor(byte slot, int generation = 3)
    {
        var roster = new byte[40];
        roster[16] = slot;
        BitConverter.GetBytes((ushort)generation).CopyTo(roster, 22);
        reconnectWait.Accept(new WaitInput { floor=myFloor }, roster);
    }

    static void GhostWaitRelease()
    {
        foreach (string scenario in new[] { "paused", "pause before ghost", "released first", "wrong floor", "other seat", "leave" })
        {
            GameManager.Instance = new GameManager();
            Player.healthHaver.IsDead = false;
            Player.healthHaver.hp = 2f;
            var host = new LocalLifecycle2419 { joiner=RowOwner(3) };
            var client = new LocalLifecycle2419 { IsClient=true, hosting=false, mySlot=3, participantId=host.joiner };
            CoopLife life = host.GetCoopLife(3);
            life.anchor = new Vector2(4f, 6f);
            life.anchorFloor = 3;
            SetLifePhase(life, LifePhaseDowned, LifeReasonMidRunWait);
            bool pausedFirst = scenario == "pause before ghost";
            if (pausedFirst) client.WaitFor(2);
            byte[] ghost = host.BuildCoopLifePacket();
            client.HandleCoopLife(ghost);
            Check(client.localMidRunGhostWaiting && client.localDowned && Player.IsGhost && Player.gunHidden
                && Player.DeathsThisRun == 0 && Player.CenterPosition == life.anchor, scenario + " zero-death ghost");
            if (pausedFirst)
            {
                Check(Player.waitLocked && client.coopLives[3].downed && client.coopLives[3].identity == client.participantId
                    && client.coopLives[3].reason == LifeReasonMidRunWait, "pause allows initial ghost receipt and keeps wait input");
                client.HandleCoopLife(ghost);
                client.HandleCoopLife(host.BuildCoopLifePacket());
                client.TickCoopLifecycle(0.1f);
                Check(Player.IsGhost && Player.warps == 1 && Player.downClears == 1 && client.releases == 0,
                    "repeated paused ghost command enters once");
            }
            Player.transform.position = new Vector2(12f, 8f);
            Vector2 away = Player.CenterPosition;
            int clears = Player.downClears, warps = Player.warps, resets = Player.specRigidbody.resets;
            if (scenario == "other seat") host.joiner = RowOwner(2);
            host.ReleaseMidRunGhostWait(3, scenario == "wrong floor" ? 2 : 3);
            byte[] release = host.sent;
            bool early = scenario == "released first";
            if (!early && !pausedFirst) client.WaitFor(2);
            client.HandleCoopLife(release);
            Check(!client.coopLives[3].downed && client.coopLives[3].phase == LifePhaseReviveCommitted
                && client.coopLives[3].deaths == 0, scenario + " committed receipt installed");
            if (early) client.WaitFor(2);
            client.HandleCoopLife(ghost);
            client.HandleCoopLife(release);
            client.HandleCoopLife(host.BuildCoopLifePacket());
            client.WaitFor(0, 2);
            client.TickCoopLifecycle(0.1f);
            Check(Player.waitLocked && client.reconnectWait.Slot == 2, scenario + " independent wait key");
            if (!early)
            {
                Check(client.localDowned && client.localMidRunGhostWaiting && Player.IsGhost && Player.gunHidden
                    && Player.healthHaver.PreventAllDamage && client.releases == 0, scenario + " no restore during pause");
                Check(Player.CenterPosition == away && Player.warps == warps && Player.specRigidbody.resets == resets,
                    scenario + " no warp or collision reset during pause");
                Check(Player.downClears == clears, scenario + " down key untouched during pause");
            }
            else Check(client.releases == 1 && !Player.IsGhost, "earlier release is immediate");
            if (scenario == "leave")
            {
                client.sessionStarted = false;
                client.ResetCoopSession();
                client.WaitFor(0);
                int restored = client.releases;
                client.TickCoopLifecycle(0.1f);
                Check(client.coopLives.Count == 0 && client.releases == restored && Player.warps == warps, "leave discards deferred release");
                continue;
            }
            client.WaitFor(0);
            client.TickCoopLifecycle(0.1f);
            if (pausedFirst) Check(client.releases == 1 && !Player.IsGhost && Player.warps == warps + 1
                && Player.downClears == clears + 1 && !Player.waitLocked, "first resumed tick consumes the deferred release");
            client.HandleCoopLife(release);
            client.TickCoopLifecycle(0.1f);
            if (scenario == "wrong floor" || scenario == "other seat")
                Check(client.localDowned && Player.IsGhost && client.releases == 0 && Player.warps == warps
                    && Player.downClears == clears, scenario + " invalid release not consumed");
            else
            {
                Check(!client.localDowned && !client.localMidRunGhostWaiting && !Player.IsGhost && !Player.gunHidden
                    && !Player.waitLocked && !Player.healthHaver.PreventAllDamage && Player.healthHaver.hp == 2f
                    && Player.DeathsThisRun == 0 && client.releases == 1, scenario + " restored once without healing");
                Check(Player.downClears == clears + 1 && Player.warps == warps + 1 && Player.CenterPosition == life.anchor,
                    scenario + " one warp and one down-key clear");
            }
        }
    }
}
