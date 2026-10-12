using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const string OwnerFixtureHarmonyId = "etg.tests.player-shot-owner-transition";

        private static EtgMultiplayerPlugin OwnerClient()
        {
            EtgMultiplayerPlugin p = Client(1);
            Instance = p;
            return p;
        }

        private static void RequireOwnerRetired(EtgMultiplayerPlugin p, Projectile projectile, uint id)
        {
            PlayerShot local;
            Require(!p.localPlayerShots.TryGetValue(projectile, out local) || local.frame.id != id,
                "The old native object capture still owns the player ID.");
            PlayerShotProductionEntry entry;
            Require(p.playerShotProduction.TryGetValue(PlayerShotKey(1, id), out entry)
                && entry.ended && entry.replayUntil <= Time.unscaledTime,
                "The original-target terminal was not retained without replay.");
        }

        private static void RequireOwnerTerminal(EtgMultiplayerPlugin p, uint id)
        {
            Require(!Ids(p.sent, MsgPlayerShots).Contains(id), "An old-owner pose or birth escaped.");
            Require(Ids(p.sent, MsgPlayerShotEnds).Contains(id), "The old player ID has no terminal.");
        }

        private static List<byte[]> OwnerPackets(EtgMultiplayerPlugin p, byte type)
        {
            List<byte[]> packets = new List<byte[]>();
            foreach (Transmission transmission in p.sent)
            {
                byte[] packet = Inner(transmission.data);
                if (packet[4] == type) packets.Add(packet);
            }
            return packets;
        }

        private static bool OwnerPrefixInstalled(MethodBase method)
        {
            Patches patches = Harmony.GetPatchInfo(method);
            if (patches == null) return false;
            foreach (Patch prefix in patches.Prefixes)
                if (prefix.owner == OwnerFixtureHarmonyId
                    && prefix.PatchMethod.DeclaringType == typeof(EtgMultiplayerPlugin)) return true;
            return false;
        }

        private static void RunOwnerTransitionTests()
        {
            // Harmony runs against CLR fixture methods, not the Unity game assembly.
            Harmony harmony = new Harmony(OwnerFixtureHarmonyId);
            Case("owner-install-fixture-hooks", delegate {
                new EtgMultiplayerPlugin().InstallPlayerShotHooks(harmony);
            });
            try
            {
                Case("owner-property-hook-registered", delegate {
                    Require(OwnerPrefixInstalled(AccessTools.PropertySetter(typeof(Projectile), "Owner")),
                        "The native Owner setter has no product prefix.");
                });
                Case("owner-safe-hook-registered", delegate {
                    Require(OwnerPrefixInstalled(AccessTools.Method(typeof(Projectile), "SetOwnerSafe")),
                        "SetOwnerSafe bypasses the Owner setter and has no product prefix.");
                });
                Case("owner-no-plugin-control", delegate {
                    Projectile shot = Shot(2); AIActor foreign = new AIActor();
                    shot.Owner = foreign; shot.SetOwnerSafe(null, "none");
                    Require(shot.Owner == null, "The ownership hooks changed native assignment without a plugin.");
                });
                Case("owner-untracked-control", delegate {
                    EtgMultiplayerPlugin p = OwnerClient(); Projectile shot = Shot(2);
                    AIActor foreign = new AIActor(); shot.Owner = foreign; p.Step();
                    Require(shot.Owner == foreign && p.sent.Count == 0, "Untracked assignment created network work.");
                });
                Case("owner-same-player-control", delegate {
                    EtgMultiplayerPlugin p = OwnerClient(); Projectile shot = p.Capture(2);
                    uint id = p.localPlayerShots[shot].frame.id;
                    shot.Owner = GameManager.Instance.PrimaryPlayer;
                    shot.SetOwnerSafe(GameManager.Instance.PrimaryPlayer, "same");
                    p.Step();
                    Require(p.localPlayerShots[shot].frame.id == id && Ids(p.sent, MsgPlayerShots).Contains(id)
                        && !Ids(p.sent, MsgPlayerShotEnds).Contains(id), "An idempotent owner assignment ended a live shot.");
                });
                foreach (string kind in new string[] { "ai", "null", "other-player" })
                {
                    string ownerKind = kind;
                    Case("owner-sample-fallback-" + ownerKind, delegate {
                        EtgMultiplayerPlugin p = OwnerClient(); Projectile shot = p.Capture(2);
                        uint id = p.localPlayerShots[shot].frame.id;
                        GameActor foreign = ownerKind == "ai" ? (GameActor)new AIActor()
                            : ownerKind == "other-player" ? new PlayerController() : null;
                        shot.SetOwnerWithoutNotification(foreign);
                        shot.sprite.spriteId = 6; p.Step();
                        RequireOwnerRetired(p, shot, id); RequireOwnerTerminal(p, id);
                        Require(shot.Owner == foreign && shot.sprite.spriteId == 6,
                            "The sample guard changed the native owner or resource frame.");
                    });
                }
                foreach (bool safe in new bool[] { false, true })
                {
                    bool useSafe = safe;
                    string path = safe ? "safe" : "property";
                    Case("owner-" + path + "-before-first-flush", delegate {
                        EtgMultiplayerPlugin p = OwnerClient(); Projectile shot = p.Capture(2);
                        uint id = p.localPlayerShots[shot].frame.id; AIActor foreign = new AIActor();
                        if (useSafe) shot.SetOwnerSafe(foreign, "caught"); else shot.Owner = foreign;
                        RequireOwnerRetired(p, shot, id);
                        shot.sprite.spriteId = 6; shot.sprite.scale = new Vector3(2, 3, 1);
                        p.Step(); RequireOwnerTerminal(p, id);
                        Require(shot.Owner == foreign && shot.sprite.spriteId == 6
                            && shot.sprite.scale.x == 2 && shot.gameObject.activeInHierarchy,
                            "Retirement modified native gameplay or presentation.");
                    });
                    Case("owner-" + path + "-away-back-between-samples", delegate {
                        EtgMultiplayerPlugin p = OwnerClient(); Projectile shot = p.Capture(2);
                        uint old = p.localPlayerShots[shot].frame.id; p.Step(); p.sent.Clear();
                        if (useSafe) shot.SetOwnerSafe(new AIActor(), "caught"); else shot.Owner = new AIActor();
                        if (useSafe) shot.SetOwnerSafe(GameManager.Instance.PrimaryPlayer, "returned");
                        else shot.Owner = GameManager.Instance.PrimaryPlayer;
                        RequireOwnerRetired(p, shot, old);
                        p.CaptureLocalPlayerShot(shot);
                        uint fresh = p.localPlayerShots[shot].frame.id;
                        p.Step(); RequireOwnerTerminal(p, old);
                        Require(fresh > old && Ids(p.sent, MsgPlayerShots).Contains(fresh),
                            "A same-object return inherited the previous player ID.");
                    });
                }
                Case("owner-normal-death-keeps-frozen-replay", delegate {
                    EtgMultiplayerPlugin p = OwnerClient(); Projectile shot = p.Capture(2);
                    uint id = p.localPlayerShots[shot].frame.id;
                    p.ForgetLocalPlayerShot(shot);
                    shot.Owner = null; shot.sprite.spriteId = 6; p.Step();
                    Require(Ids(p.sent, MsgPlayerShots).Contains(id) && !Ids(p.sent, MsgPlayerShotEnds).Contains(id),
                        "Pool cleanup truncated the accepted short-lived-shot replay.");
                    foreach (byte[] packet in OwnerPackets(p, MsgPlayerShots))
                        Require(BitConverter.ToUInt16(packet, PlayerShotHeaderSize + 10) == 1,
                            "Frozen death replay sampled a reused native sprite.");
                });
                Case("owner-existing-pool-boundary-fresh-id", delegate {
                    EtgMultiplayerPlugin p = OwnerClient(); Projectile shot = p.Capture(2);
                    uint old = p.localPlayerShots[shot].frame.id;
                    // Models the existing NetworkProjectileReused call, not native pool execution.
                    p.ForgetLocalPlayerShot(shot); shot.Owner = null;
                    shot.Owner = GameManager.Instance.PrimaryPlayer; p.CaptureLocalPlayerShot(shot);
                    Require(p.localPlayerShots[shot].frame.id > old, "A pooled capture reused a wire ID.");
                });
                Case("owner-after-birth-receiver-and-late-frame", delegate {
                    EtgMultiplayerPlugin p = OwnerClient(), receiver = Host();
                    Projectile shot = p.Capture(2); uint id = p.localPlayerShots[shot].frame.id;
                    p.Step(); List<byte[]> oldFrames = OwnerPackets(p, MsgPlayerShots);
                    receiver.currentEnvelopeBinding = p.localBinding;
                    foreach (byte[] packet in oldFrames) Require(receiver.HandlePlayerShots(packet), "Receiver control rejected.");
                    receiver.TickTeammateShots(0.01f);
                    PlayerShot remote = receiver.teammateShots[PlayerShotKey(1, id)];
                    Require(remote.visual != null, "Receiver control has no visual.");
                    GameObject visual = remote.visual.gameObject;
                    p.sent.Clear(); shot.Owner = new AIActor(); shot.sprite.spriteId = 6; p.Step();
                    RequireOwnerTerminal(p, id);
                    foreach (byte[] packet in OwnerPackets(p, MsgPlayerShotEnds)) receiver.HandlePlayerShotEnds(packet);
                    foreach (byte[] packet in oldFrames) receiver.HandlePlayerShots(packet);
                    Require(visual.destroyed && remote.visual == null
                        && !receiver.teammateShots.ContainsKey(PlayerShotKey(1, id)),
                        "An old-owner visual survived or was revived by a late frame.");
                });
                Case("owner-mixed-batch-retains-unrelated-shot", delegate {
                    EtgMultiplayerPlugin p = OwnerClient(); Projectile caught = p.Capture(2), live = p.Capture(3);
                    uint old = p.localPlayerShots[caught].frame.id, other = p.localPlayerShots[live].frame.id;
                    caught.Owner = new AIActor(); p.Step();
                    RequireOwnerTerminal(p, old);
                    Require(Ids(p.sent, MsgPlayerShots).Contains(other) && !Ids(p.sent, MsgPlayerShotEnds).Contains(other),
                        "Retirement cancelled an unrelated projectile.");
                });
                Case("owner-blocked-terminal-reservation", delegate {
                    EtgMultiplayerPlugin p = OwnerClient(); Projectile shot = p.Capture(2);
                    uint id = p.localPlayerShots[shot].frame.id;
                    shot.Owner = new AIActor(); p.sendResult = SendResult.WouldBlock;
                    for (int i = 0; i < 40; i++) p.Step();
                    RequireOwnerRetired(p, shot, id);
                    Require(p.playerShotLocalReserved == 1 && Frames(p.attempts) == 0,
                        "Blocked terminal expired its reservation or replayed a foreign pose.");
                    p.sendResult = SendResult.Sent; p.sent.Clear(); p.Step(); RequireOwnerTerminal(p, id);
                });
                Case("owner-first-terminal-loss-retries", delegate {
                    EtgMultiplayerPlugin p = OwnerClient(); Projectile shot = p.Capture(2);
                    uint id = p.localPlayerShots[shot].frame.id; shot.Owner = new AIActor();
                    p.Step(); RequireOwnerTerminal(p, id); p.sent.Clear();
                    p.Step(0.2f); RequireOwnerTerminal(p, id);
                });
                Case("owner-end-does-not-poison-fresh-object-life", delegate {
                    EtgMultiplayerPlugin p = OwnerClient(), receiver = Host();
                    Projectile shot = p.Capture(2); uint old = p.localPlayerShots[shot].frame.id;
                    shot.Owner = new AIActor(); shot.Owner = GameManager.Instance.PrimaryPlayer;
                    p.CaptureLocalPlayerShot(shot); uint fresh = p.localPlayerShots[shot].frame.id; p.Step();
                    Require(fresh > old, "Reacquisition did not allocate a fresh ID.");
                    receiver.currentEnvelopeBinding = p.localBinding;
                    foreach (byte[] packet in OwnerPackets(p, MsgPlayerShots)) receiver.HandlePlayerShots(packet);
                    foreach (byte[] packet in OwnerPackets(p, MsgPlayerShotEnds)) receiver.HandlePlayerShotEnds(packet);
                    Require(receiver.teammateShots.ContainsKey(PlayerShotKey(1, fresh))
                        && !receiver.teammateShots.ContainsKey(PlayerShotKey(1, old)),
                        "The retired ID's terminal affected a fresh life.");
                });
                Case("owner-sequence-wrap-terminal", delegate {
                    EtgMultiplayerPlugin p = OwnerClient(); p.playerShotSequence = uint.MaxValue - 1;
                    Projectile shot = p.Capture(2); uint id = p.localPlayerShots[shot].frame.id;
                    p.Step(); p.sent.Clear(); shot.Owner = new AIActor(); p.Step();
                    RequireOwnerTerminal(p, id);
                    foreach (byte[] packet in OwnerPackets(p, MsgPlayerShotEnds))
                        Require(BitConverter.ToUInt32(packet, 8) == 1 && IsCompletePlayerShotPacket(packet, true),
                            "Terminal sequence did not skip zero on wrap or is not a valid packet.");
                });
                foreach (string retired in new string[] { "floor", "recovery", "binding", "player" })
                {
                    string changed = retired;
                    Case("owner-stale-" + changed + "-does-not-export", delegate {
                        EtgMultiplayerPlugin p = OwnerClient(); Projectile shot = p.Capture(2);
                        if (changed == "floor") p.myFloor++;
                        if (changed == "recovery") p.ClientRecoveryBlocked = true;
                        if (changed == "binding") p.localBinding++;
                        if (changed == "player") GameManager.Instance.PrimaryPlayer = new PlayerController { CurrentGun = gun };
                        shot.Owner = new AIActor(); p.Step();
                        Require(p.sent.Count == 0, "A retired namespace exported an old-owner terminal.");
                    });
                }
                Case("owner-watch-reentry-away-back", delegate {
                    EtgMultiplayerPlugin p = OwnerClient(); Projectile shot = Shot(2);
                    p.onWatch = delegate { shot.Owner = new AIActor(); shot.Owner = GameManager.Instance.PrimaryPlayer; };
                    p.CaptureLocalPlayerShot(shot); p.onWatch = null;
                    uint old = p.nextPlayerShotId;
                    RequireOwnerRetired(p, shot, old); p.Step(); RequireOwnerTerminal(p, old);
                });
                Case("owner-wire-protocol-bound-to-product", delegate {
                    Require(ProtocolRevision == WireProtocol.Revision, "Fixture substituted its own protocol revision.");
                });
            }
            finally
            {
                Instance = null;
                harmony.UnpatchSelf();
            }
        }
    }
}
