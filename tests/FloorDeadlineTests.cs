using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Native loading and menu completion remain explicit boundary fixtures.
        private bool fixtureLeaveResets;

        private static void Clock(float time)
        {
            Time.realtimeSinceStartup = time;
            Time.unscaledTime = time;
        }

        private static EtgMultiplayerPlugin LoadingFloor(FloorDescriptor floor)
        {
            EtgMultiplayerPlugin p = New();
            p.Accept(floor); p.Snapshot(floor.generation); p.TickExplicitFloor(2f);
            Check(p.clientLoadingFloor != null && GameManager.Instance.nativeLoads == 1,
                "deadline setup native invoke " + floor.scene + "/" + floor.bossRushMode);
            return p;
        }

        private static void FloorDeadlines()
        {
            foreach (float time in new[] { -1f, float.NaN, float.PositiveInfinity })
            {
                EtgMultiplayerPlugin p = LoadingFloor(D());
                Clock(time); p.TickExplicitFloor(0);
                Check(p.menuReturns == 1 && p.sent.Count == 0, "deadline invalid clock fails closed " + time);
            }
            {
                EtgMultiplayerPlugin p = LoadingFloor(D());
                Time.realtimeSinceStartup = 180; Time.unscaledTime = 1;
                p.TickExplicitFloor(0);
                Check(p.menuReturns == 1 && p.sent.Count == 0,
                    "deadline realtime expiry independent of frame delta and scaled clock");
            }
            foreach (string scene in new[] { "tt5", "tt_sewer", "tt_tutorial", "fs_pilot", "fs_coop", "tt_bullethell" })
            {
                int next = scene == "tt_tutorial" ? 0 : scene == "tt_bullethell" ? 7 : 3;
                EtgMultiplayerPlugin p = LoadingFloor(D(2, scene, next));
                Clock(179.99f); p.TickExplicitFloor(0);
                Check(p.menuReturns == 0 && p.sent.Count == 0, "deadline still waiting before limit " + scene);
                Clock(180); p.TickExplicitFloor(0);
                Check(p.menuReturns == 1 && p.sent.Count == 0 && p.lastFollowedFloor == 0,
                    "deadline finite native failure " + scene);
                GameManager.Instance.FinishLoad(); Clock(181); p.TickExplicitFloor(1);
                Check(p.menuReturns == 1 && p.sent.Count == 0, "deadline late native completion cannot become ready " + scene);
#if RECOVERY_FLOOR_INTEGRATION
                Check(!p.RecoveryBaselineReady(new RecoveryBaseline()), "deadline failed load blocks recovery " + scene);
#endif
            }
            foreach (byte mode in new byte[] { 2, 3 })
            {
                FloorDescriptor floor = D(3, "tt5", mode == 2 ? 3 : 4); floor.bossRushMode = mode;
                EtgMultiplayerPlugin p = LoadingFloor(floor);
                Clock(180); p.TickExplicitFloor(1);
                Check(p.menuReturns == 1 && p.sent.Count == 0, "deadline finite boss-rush failure " + mode);
            }
            foreach (string blocker in new[] { "old-room", "missing-player", "foreign-lock", "generating", "layout", "continuation", "recovery" })
            {
                EtgMultiplayerPlugin p = New(); FloorDescriptor floor = D();
                p.Accept(floor); p.Snapshot(2);
                GameManager gm = GameManager.Instance; PlayerController owner = gm.PrimaryPlayer;
                if (blocker == "continuation") p.fixtureContinuationReady = false;
                if (blocker == "recovery") p.fixtureRecoveryReady = false;
                p.TickExplicitFloor(2);
                if (p.clientLoadingFloor != null) gm.FinishLoad();
                if (blocker == "old-room") gm.Dungeon.data.rooms.Clear();
                if (blocker == "missing-player") gm.PrimaryPlayer = null;
                if (blocker == "foreign-lock") owner.SetInputOverride("native foreign lock");
                if (blocker == "generating") Dungeonator.Dungeon.IsGenerating = true;
                if (blocker == "layout") p.fixtureLayoutHash = 0;
                Clock(180); p.TickExplicitFloor(0);
                Check(p.menuReturns == 1 && p.sent.Count == 0, "deadline blocker finite " + blocker);
                Check(blocker != "foreign-lock" || owner.Locks.Contains("native foreign lock"),
                    "deadline preserves foreign lock " + blocker);
            }
            {
                EtgMultiplayerPlugin p = New(); p.Accept(D()); p.Snapshot(2);
                // A late snapshot gets its own native phase, not just the residual admission time.
                Clock(100); p.TickExplicitFloor(2); Clock(180); p.TickExplicitFloor(0);
                Check(p.menuReturns == 0 && p.clientLoadingFloor != null, "deadline native phase receives full budget");
                Clock(279.99f); p.TickExplicitFloor(0); Check(p.menuReturns == 0, "deadline native boundary before expiry");
                Clock(280); p.TickExplicitFloor(0); Check(p.menuReturns == 1, "deadline native phase expires at fixed boundary");
            }
            {
                EtgMultiplayerPlugin p = New(); p.Accept(D()); p.Snapshot(2);
                for (int i = 0; i < 6; i++)
                {
                    Clock(i * 30); GameManager.Instance.ThrowNextLoad = true; p.TickExplicitFloor(2);
                }
                Clock(180); p.TickExplicitFloor(2);
                Check(p.menuReturns == 1 && GameManager.Instance.nativeLoads == 0 && p.sent.Count == 0,
                    "deadline repeated native exceptions do not renew attempt");
            }
            {
                EtgMultiplayerPlugin p = LoadingFloor(D());
                Clock(170); p.Accept(D()); FloorDescriptor conflict = D(); conflict.seed++;
                p.Accept(conflict); p.Accept(D(1, "tt_castle", 2)); p.Accept(D(3, "tt_mines", 4, 41));
                Clock(180); p.TickExplicitFloor(0);
                Check(p.menuReturns == 1 && p.myFloor == 2, "deadline duplicate conflict stale descriptor cannot renew");
            }
            foreach (bool epoch in new[] { false, true })
            {
                EtgMultiplayerPlugin p = LoadingFloor(D());
                Clock(170); FloorDescriptor next = epoch ? D(2, "tt5", 3, 43) : D(3, "tt_mines", 4);
                p.Accept(next); p.Snapshot(next.generation); Clock(180); p.TickExplicitFloor(2);
                Check(p.menuReturns == 0 && p.currentFloorDescriptor.generation == next.generation,
                    "deadline replacement owns new budget epoch=" + epoch);
                Clock(350); p.TickExplicitFloor(0);
                Check(p.menuReturns == 1 && p.sent.Count == 0, "deadline superseded coroutine remains finite epoch=" + epoch);
            }
            foreach (string identity in new[] { "wire", "host", "slot", "epoch", "floor" })
            {
                EtgMultiplayerPlugin p = LoadingFloor(D());
                if (identity == "wire") p.wireSessionId = Guid.NewGuid();
                if (identity == "host") p.manualPeer = new PeerHandle { id = 3 };
                if (identity == "slot") p.mySlot = 2;
                if (identity == "epoch") p.sessionEpoch++;
                if (identity == "floor") p.myFloor++;
                GameManager.Instance.FinishLoad(); Clock(180); p.TickExplicitFloor(1);
                Check(p.menuReturns == 0 && p.sent.Count == 0, "deadline stale owner cannot settle or ready " + identity);
            }
            {
                EtgMultiplayerPlugin p = New(); p.sessionEpoch = uint.MaxValue;
                p.Accept(D(2, "tt5", 3, uint.MaxValue)); p.Snapshot(2); p.TickExplicitFloor(2);
                // Set up the actual wrap admission rather than bypass its serial comparison.
                Clock(170); p.Accept(D(1, "tt_castle", 2, 1));
                Clock(180); p.TickExplicitFloor(0);
                Check(p.sessionEpoch == 1 && p.menuReturns == 0, "deadline epoch wrap supersedes old attempt");
            }
            {
                EtgMultiplayerPlugin p = New(); FloorDescriptor old = D();
                p.Accept(old); p.Stand(old); p.lastFollowedFloor = 2;
                FloorDescriptor resume = D(2, "tt5", 3, 43); resume.resume = true;
                GameManager.Instance.PrimaryPlayer.SetInputOverride("elevator arrival");
                p.Accept(resume); p.TickExplicitFloor(2); Clock(180); p.TickExplicitFloor(0);
                Check(p.menuReturns == 1 && p.sent.Count == 0 && GameManager.Instance.nativeLoads == 0
                    && GameManager.Instance.PrimaryPlayer.Locks.Contains("elevator arrival"),
                    "deadline warm resume with foreign arrival lock fails without reload or lock theft");
            }
            {
                EtgMultiplayerPlugin p = LoadingFloor(D()); GameManager.Instance.FinishLoad();
                Clock(179.99f); p.TickExplicitFloor(1); int ready = p.sent.Count;
                Clock(1000); p.TickExplicitFloor(1);
                Check(ready == 1 && p.menuReturns == 0 && p.sent.Count == 2, "deadline successful attempt disarms timer");
            }
            {
                EtgMultiplayerPlugin p = LoadingFloor(D()); GameManager.Instance.FinishLoad();
                Clock(180);
#if RECOVERY_FLOOR_INTEGRATION
                p.clientLoadingFloor = null; p.lastFollowedFloor = 2;
                p.followLoadTimer = -1; p.pendingStartSeen = false;
                Check(!p.RecoveryBaselineReady(new RecoveryBaseline()), "deadline recovery cannot bypass expiry before tick");
#endif
                p.TickExplicitFloor(1);
                Check(p.menuReturns == 1 && p.sent.Count == 0, "deadline equality cannot publish late ready");
            }
            {
                EtgMultiplayerPlugin p = LoadingFloor(D()); p.ResetFloorDescriptors();
                Clock(180); p.TickExplicitFloor(1);
                Check(p.menuReturns == 0 && p.currentFloorDescriptor == null, "deadline reset cancels old attempt");
            }
            {
                EtgMultiplayerPlugin p = LobbyClient(); p.fixtureLeaveResets = true;
                bool threw = false; Clock(121);
                try { p.TickExplicitFloor(1); } catch (NullReferenceException) { threw = true; }
                Check(!threw && p.menuReturns == 1 && p.currentFloorDescriptor == null && p.sent.Count == 0,
                    "deadline lobby teardown cannot fall through into cleared descriptor");
            }
            {
                EtgMultiplayerPlugin p = LoadingFloor(D()); PlayerController owner = GameManager.Instance.PrimaryPlayer;
                owner.SetInputOverride("native original lock"); GameManager.Instance.PrimaryPlayer = new PlayerController();
                GameManager.Instance.PrimaryPlayer.SetInputOverride("native replacement lock");
                p.fixtureLeaveResets = true; Clock(180); p.TickExplicitFloor(0);
                Check(p.menuReturns == 1 && !p.sessionStarted && p.currentFloorDescriptor == null
                    && owner.Locks.Contains("native original lock")
                    && GameManager.Instance.PrimaryPlayer.Locks.Contains("native replacement lock"),
                    "deadline failure uses teardown and preserves both native owners");
            }
        }
    }
}
