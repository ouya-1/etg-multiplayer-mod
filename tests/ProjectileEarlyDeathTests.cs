using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void DeliverEarlyDeathContact(Pair pair, byte[] request, bool killedEarly, byte effects)
        {
            Instance = pair.host;
            pair.host.HandleProjectileContact(request, pair.peer.handle);
            pair.host.HandleProjectileContact(request, pair.peer.handle);
            RequireBlankArguments(pair.projectile, killedEarly);
            List<byte[]> removals = pair.host.worldPackets.FindAll(packet => packet[4] == MsgProjectileRemove);
            Require(removals.Count == 1 && removals[0][7] == effects
                && BitConverter.ToUInt32(removals[0], 8) == pair.id,
                "Contact retirement lost terminal effects or repeated removal.");
            Require(pair.host.projectileContactsAccepted == 1 && pair.host.contactPackets.Count == 2,
                "Duplicate contact repeated native death or lost ACK.");
            byte[] ack = ContactPayload(pair.host, 1, MsgProjectileContactAck, pair.id);
            pair.client.HandleMeleeContactAck(ack);
            pair.client.HandleMeleeContactAck(ack);
            Require(pair.client.pendingProjectileContacts.Count == 0, "Early contact ACK did not retire retry state.");
        }

        private static void RunEarlyDeathCases()
        {
            Harmony harmony = new Harmony("etgm.tests.early-death-1330");
            try
            {
                AccessTools.DeclaredMethod(typeof(EtgMultiplayerPlugin), "InstallMeleeBlankHooks")
                    .Invoke(new EtgMultiplayerPlugin(), new object[] { harmony });
                harmony.Patch(AccessTools.DeclaredMethod(typeof(Projectile), "DieInAir"),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveRemoteProjectileAirDeath"));
                Case("early-sword-wire", delegate {
                    Pair pair = new Pair();
                    Projectile replica = PrepareMeleePair(pair);
                    SlashReplica(pair, false, 80);
                    RequireMeleeRequest(pair, replica, "Sword did not queue a contact.");
                    byte[] request = ContactPayload(pair.client, 0, MsgProjectileContact, pair.id);
                    Require(request[6] == 1, "Sword contact lost byte6 bit0.");
                    DeliverEarlyDeathContact(pair, request, true, 130);
                });
                Case("early-reload-wire", delegate {
                    Pair pair = new Pair();
                    Projectile replica = PrepareMeleePair(pair);
                    new Gun { m_owner = GameManager.Instance.PrimaryPlayer }.Reload();
                    RequireMeleeRequest(pair, replica, "Reload did not queue a contact.");
                    byte[] request = ContactPayload(pair.client, 0, MsgProjectileContact, pair.id);
                    Require(request[6] == 1, "Reload contact lost byte6 bit0.");
                    DeliverEarlyDeathContact(pair, request, true, 130);
                });
                Case("early-knife-ordinary", delegate {
                    Pair pair = new Pair();
                    Projectile replica = PrepareMeleePair(pair);
                    new KnifeShieldEffect(false).Contact(replica, true);
                    RequireMeleeRequest(pair, replica, "Knife did not queue a contact.");
                    RequireBlankArguments(replica, false);
                    byte[] request = ContactPayload(pair.client, 0, MsgProjectileContact, pair.id);
                    Require(request[6] == 0, "Knife contact incorrectly requested early death.");
                    DeliverEarlyDeathContact(pair, request, false, 2);
                });
                Case("early-contact-ordinary", delegate {
                    Pair pair = new Pair();
                    Projectile replica = PrepareMeleePair(pair);
                    pair.client.localProjectileContacts.Add(pair.id);
                    replica.DieInAir();
                    RequireMeleeRequest(pair, replica, "Ordinary contact did not queue.");
                    Require(pair.client.localProjectileContacts.Count == 0, "Ordinary contact marker survived death.");
                    byte[] request = ContactPayload(pair.client, 0, MsgProjectileContact, pair.id);
                    Require(request[6] == 0, "Ordinary contact incorrectly requested early death.");
                    DeliverEarlyDeathContact(pair, request, false, 2);
                });
                Case("early-contact-high-bit-ordinary", delegate {
                    Pair pair = new Pair();
                    PrepareMeleePair(pair);
                    pair.client.QueueProjectileContact(pair.id);
                    byte[] request = ContactPayload(pair.client, 0, MsgProjectileContact, pair.id);
                    request[6] = 128;
                    DeliverEarlyDeathContact(pair, request, false, 2);
                });
                Case("early-host-request-bit", delegate {
                    Pair pair = new Pair();
                    PrepareMeleePair(pair);
                    pair.client.QueueProjectileContact(pair.id);
                    byte[] request = ContactPayload(pair.client, 0, MsgProjectileContact, pair.id);
                    request[6] = 129;
                    Instance = pair.host;
                    pair.host.HandleProjectileContact(request, pair.peer.handle);
                    Require(pair.projectile.blankArguments[3], "Host ignored byte6 bit0.");
                });
                Case("early-retry-preserves-bit", delegate {
                    Pair pair = new Pair();
                    PrepareMeleePair(pair);
                    SlashReplica(pair, false, 81);
                    Time.unscaledTime = 10.16f;
                    pair.client.TickMeleeContactRetry();
                    Require(pair.client.contactPackets.Count == 2, "Early contact did not retry.");
                    byte[] first = ContactPayload(pair.client, 0, MsgProjectileContact, pair.id);
                    byte[] retry = ContactPayload(pair.client, 1, MsgProjectileContact, pair.id);
                    Require(first[6] == 1 && retry[6] == 1, "Retry lost the early death bit.");
                    DeliverEarlyDeathContact(pair, retry, true, 130);
                    Time.unscaledTime = 11f;
                    pair.client.TickMeleeContactRetry();
                    Require(pair.client.contactPackets.Count == 2, "Early contact retried after ACK.");
                });
                foreach (string route in new[] { "sword", "reload", "knife" })
                {
                    Case("early-prior-" + route, delegate {
                        Pair pair = new Pair();
                        Projectile replica = PrepareMeleePair(pair);
                        NetworkProjectile state = pair.Remote;
                        if (route == "knife") state.terminalEffects = 128;
                        pair.client.localProjectileContacts.Add(pair.id);
                        if (route == "sword") SlashReplica(pair, false, 82);
                        else if (route == "reload") new Gun { m_owner = GameManager.Instance.PrimaryPlayer }.Reload();
                        else new KnifeShieldEffect(false).Contact(replica, true);
                        RequireMeleeRequest(pair, replica, "Prior contact did not deduplicate the blank.");
                        Require(pair.client.localProjectileContacts.Count == 0, "Prior marker was not consumed.");
                        bool early = route != "knife";
                        byte[] request = ContactPayload(pair.client, 0, MsgProjectileContact, pair.id);
                        Require(request[6] == (early ? 1 : 0), "Prior contact queued the wrong early death bit.");
                        Require(state.terminalEffects == (early ? 128 : 0), "Client observer retained stale early state.");
                        DeliverEarlyDeathContact(pair, request, early, (byte)(early ? 130 : 2));
                    });
                }
                foreach (bool early in new[] { true, false })
                {
                    Case("early-client-observer-" + (early ? "set" : "clear"), delegate {
                        Pair pair = new Pair();
                        Projectile replica = PrepareMeleePair(pair);
                        replica.completeBlank = false;
                        pair.Remote.terminalEffects = (byte)(early ? 0 : 128);
                        replica.DieInAir(true, true, true, early);
                        Require(pair.Remote.terminalEffects == (early ? 128 : 0),
                            "Client death prefix did not record the native early state.");
                        Require(pair.client.contactPackets.Count == 0, "Observer queued a surviving projectile.");
                    });
                }
                foreach (string mode in new[] { "early", "early-suppressed-override", "ordinary",
                    "ordinary-suppressed", "early-no-override-suppressed", "air-suppressed", "no-effects", "offline" })
                {
                    Case("early-host-observer-" + mode, delegate {
                        Pair pair = new Pair();
                        Instance = pair.host;
                        Projectile projectile = pair.projectile;
                        projectile.completeBlank = false;
                        NetworkProjectile state = pair.host.hostProjectiles[pair.id];
                        state.terminalEffects = 4;
                        bool early = mode != "ordinary" && mode != "ordinary-suppressed";
                        bool visible = mode == "early" || mode == "early-suppressed-override" || mode == "ordinary";
                        projectile.hitEffects.suppressMidairDeathVfx = mode.Contains("suppressed");
                        if (mode == "early-suppressed-override") projectile.hitEffects.overrideEarlyDeathVfx = new GameObject();
                        if (mode == "no-effects") projectile.hitEffects = null;
                        if (mode == "offline") pair.host.hosting = false;
                        projectile.DieInAir(mode == "air-suppressed", true, true, early);
                        byte expected = (byte)(4 | (visible ? (early ? 130 : 2) : 0));
                        Require(state.terminalEffects == expected, "Host observer selected the wrong terminal flags.");
                    });
                }
                Case("early-terminal-byte7", delegate {
                    Pair pair = new Pair();
                    Instance = pair.host;
                    pair.projectile.hitEffects.overrideEarlyDeathVfx = new GameObject();
                    pair.projectile.hitEffects.suppressMidairDeathVfx = true;
                    pair.projectile.DieInAir(false, true, true, true);
                    List<byte[]> removals = pair.host.worldPackets.FindAll(packet => packet[4] == MsgProjectileRemove);
                    Require(removals.Count == 1 && removals[0][7] == 130,
                        "Removal byte7 lost the early override despite midair suppression.");
                });
            }
            finally { harmony.UnpatchSelf(); }
        }
    }
}
