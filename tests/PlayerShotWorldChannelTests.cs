using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static Dictionary<Projectile, uint> WorldRegistry(EtgMultiplayerPlugin p)
        {
            return p.IsClient ? p.remoteProjectileIds : p.hostProjectileIds;
        }

        private static void RequireWorldRecord(EtgMultiplayerPlugin p, Projectile projectile)
        {
            uint id;
            Require(WorldRegistry(p).TryGetValue(projectile, out id) && id == 700,
                "The player channel changed the world projectile registration.");
            Require(projectile.Owner == GameManager.Instance.PrimaryPlayer
                && projectile.gameObject.activeInHierarchy && !projectile.gameObject.destroyed,
                "The player channel changed native ownership or destroyed the world projectile.");
        }

        private static void RequireWorldPlayerRetired(EtgMultiplayerPlugin p, Projectile projectile, uint id)
        {
            PlayerShot local;
            Require(!p.localPlayerShots.TryGetValue(projectile, out local) || local.frame.id != id,
                "The world object retained its old player capture.");
            PlayerShotProductionEntry entry;
            int slot = p.IsClient ? p.mySlot : 0;
            Require(p.playerShotProduction.TryGetValue(PlayerShotKey(slot, id), out entry)
                && entry.ended && entry.replayUntil <= Time.unscaledTime,
                "World takeover lost its player terminal or retained a replay.");
            RequireWorldRecord(p, projectile);
        }

        private static void RequireWorldPlayerTerminal(EtgMultiplayerPlugin p, uint id)
        {
            Require(!Ids(p.sent, MsgPlayerShots).Contains(id), "A world object escaped as a player pose.");
            Require(Ids(p.sent, MsgPlayerShotEnds).Contains(id), "The duplicate player ID has no terminal.");
        }

        private static void RunWorldChannelTests()
        {
            // Registries model the world channel boundary, not its native producer or reflection logic.
            foreach (bool client in new[] { false, true })
            {
                bool isClient = client;
                string role = client ? "remote" : "host";
                Case("world-" + role + "-entry", delegate {
                    EtgMultiplayerPlugin p = isClient ? Client(1) : Host();
                    Projectile projectile = Shot(2);
                    WorldRegistry(p).Add(projectile, 700);
                    p.CaptureLocalPlayerShot(projectile);
                    Require(p.localPlayerShots.Count == 0 && p.nextPlayerShotId == 0 && p.watches == 0,
                        "An already registered world object entered player capture.");
                    p.Step();
                    Require(p.attempts.Count == 0, "Rejected world capture produced player traffic.");
                    RequireWorldRecord(p, projectile);
                });
                Case("world-" + role + "-rescan", delegate {
                    EtgMultiplayerPlugin p = isClient ? Client(1) : Host();
                    Projectile projectile = Shot(2);
                    WorldRegistry(p).Add(projectile, 700);
                    StaticReferenceManager.AllProjectiles.Add(projectile);
                    p.Step();
                    Require(p.localPlayerShots.Count == 0 && p.nextPlayerShotId == 0 && p.attempts.Count == 0,
                        "Periodic player scanning recaptured a world object.");
                    RequireWorldRecord(p, projectile);
                });
                Case("world-" + role + "-capture-budget", delegate {
                    EtgMultiplayerPlugin p = isClient ? Client(1) : Host();
                    for (int i = 0; i < PlayerShotCaptureBudget; i++)
                    {
                        Projectile world = Shot(8);
                        WorldRegistry(p).Add(world, (uint)(700 + i));
                        p.CaptureLocalPlayerShot(world);
                    }
                    Projectile local = p.Capture(2);
                    Require(p.localPlayerShots.ContainsKey(local) && p.nextPlayerShotId == 1
                        && p.watches == 1 && p.queuedPlayerShotCaptures.Count == 0,
                        "Rejected world captures exhausted the local player's capture budget.");
                    p.Step();
                    Require(Ids(p.sent, MsgPlayerShots).Count == 1,
                        "World capture rejection delayed the local player's shot.");
                });
                Case("world-" + role + "-deferred", delegate {
                    EtgMultiplayerPlugin p = isClient ? Client(1) : Host();
                    Projectile projectile = Shot(2);
                    p.playerShotCaptureActive = true;
                    p.CaptureLocalPlayerShot(projectile);
                    p.playerShotCaptureActive = false;
                    Require(p.queuedPlayerShotCaptures.Count == 1, "The capture was not deferred.");
                    WorldRegistry(p).Add(projectile, 700);
                    p.Step();
                    Require(p.localPlayerShots.Count == 0 && p.nextPlayerShotId == 0
                        && p.queuedPlayerShotCaptures.Count == 0 && p.attempts.Count == 0,
                        "Deferred capture ignored the object's new world registration.");
                    RequireWorldRecord(p, projectile);
                });
                Case("world-" + role + "-describe-reentry", delegate {
                    EtgMultiplayerPlugin p = isClient ? Client(1) : Host();
                    Projectile projectile = Shot(2);
                    bool called = false;
                    PickupObjectDatabase.onGet = delegate {
                        called = true;
                        WorldRegistry(p)[projectile] = 700;
                    };
                    p.CaptureLocalPlayerShot(projectile);
                    PickupObjectDatabase.onGet = null;
                    Require(called, "Resource resolution did not exercise the reentry.");
                    Require(p.localPlayerShots.Count == 0 && p.nextPlayerShotId == 0 && p.watches == 0,
                        "World registration during description published a duplicate player birth.");
                    p.Step();
                    Require(p.attempts.Count == 0, "Description reentry exported player traffic.");
                    RequireWorldRecord(p, projectile);
                });
                Case("world-" + role + "-watch-reentry", delegate {
                    EtgMultiplayerPlugin p = isClient ? Client(1) : Host();
                    Projectile projectile = Shot(2);
                    p.onWatch = delegate { WorldRegistry(p)[projectile] = 700; };
                    p.CaptureLocalPlayerShot(projectile);
                    p.onWatch = null;
                    Require(p.watches == 1 && p.nextPlayerShotId == 1, "Watch reentry was not exercised.");
                    p.Step();
                    RequireWorldPlayerRetired(p, projectile, 1);
                    RequireWorldPlayerTerminal(p, 1);
                });
                Case("world-" + role + "-existing-entry", delegate {
                    EtgMultiplayerPlugin p = isClient ? Client(1) : Host();
                    Projectile projectile = p.Capture(2);
                    p.Step();
                    PlayerShot local = p.localPlayerShots[projectile];
                    uint id = local.frame.id;
                    Require(Ids(p.sent, MsgPlayerShots).Contains(id), "The player birth control did not send.");
                    p.sent.Clear();
                    WorldRegistry(p).Add(projectile, 700);
                    projectile.sprite.transform.position = new Vector3(77, 3, 4);
                    projectile.sprite.spriteId = 6;
                    p.Step();
                    RequireWorldPlayerRetired(p, projectile, id);
                    Require(local.frame.position.x == 2 && local.frame.spriteId == 1,
                        "A retired player ID sampled the world object's new native frame.");
                    RequireWorldPlayerTerminal(p, id);
                });
                Case("world-" + role + "-blocked-terminal", delegate {
                    EtgMultiplayerPlugin p = isClient ? Client(1) : Host();
                    Projectile projectile = p.Capture(2);
                    p.Step();
                    uint id = p.localPlayerShots[projectile].frame.id;
                    p.sent.Clear();
                    p.attempts.Clear();
                    WorldRegistry(p).Add(projectile, 700);
                    p.sendResult = SendResult.WouldBlock;
                    for (int i = 0; i < 40; i++) p.Step();
                    RequireWorldPlayerRetired(p, projectile, id);
                    Require(!Ids(p.attempts, MsgPlayerShots).Contains(id)
                        && Ids(p.attempts, MsgPlayerShotEnds).Contains(id),
                        "Backpressure retried a world pose or lost the player terminal.");
                    p.sendResult = SendResult.Sent;
                    for (int i = 0; i < 5; i++) p.Step();
                    RequireWorldPlayerTerminal(p, id);
                });
                Case("world-" + role + "-removal-reacquires-fresh-id", delegate {
                    EtgMultiplayerPlugin p = isClient ? Client(1) : Host();
                    Projectile projectile = p.Capture(2);
                    p.Step();
                    uint old = p.localPlayerShots[projectile].frame.id;
                    p.sent.Clear();
                    WorldRegistry(p).Add(projectile, 700);
                    p.Step();
                    RequireWorldPlayerRetired(p, projectile, old);
                    RequireWorldPlayerTerminal(p, old);
                    WorldRegistry(p).Remove(projectile);
                    p.sent.Clear();
                    p.CaptureLocalPlayerShot(projectile);
                    uint fresh = p.localPlayerShots[projectile].frame.id;
                    p.Step();
                    Require(fresh != old && Ids(p.sent, MsgPlayerShots).Contains(fresh)
                        && !Ids(p.sent, MsgPlayerShots).Contains(old),
                        "World registry removal revived an old player lease.");
                });
                Case("world-" + role + "-unrelated-registration-control", delegate {
                    EtgMultiplayerPlugin p = isClient ? Client(1) : Host();
                    Projectile world = Shot(8);
                    WorldRegistry(p).Add(world, 700);
                    Projectile local = p.Capture(2);
                    p.Step();
                    Require(p.localPlayerShots.ContainsKey(local) && Ids(p.sent, MsgPlayerShots).Count == 1,
                        "A different world projectile suppressed the local player's shot.");
                    RequireWorldRecord(p, world);
                });
            }
        }
    }
}
