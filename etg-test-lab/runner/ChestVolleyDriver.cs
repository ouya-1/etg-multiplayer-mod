using System;
using System.Collections;
using System.Linq;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

// Two endpoints, one native trigger per barrier. No fabricated projectiles or wire events.
public sealed partial class EtgLabDriver
{
    IEnumerator cvRounds;
    const int CvGun = 38; // single-module, semi-automatic; verify against the live instance
    int cvBirths;

    partial void RunVolley(EtgMultiplayerPlugin mod, PlayerController player)
    {
        if (cvRounds == null) cvRounds = CvSuite(mod, player).GetEnumerator();
        if (!cvRounds.MoveNext()) Done();
    }

    void CvBirth(Projectile p)
    {
        if (p != null) cvBirths++;
    }

    IEnumerable CvSuite(EtgMultiplayerPlugin mod, PlayerController player)
    {
        var room = player.CurrentRoom;
        double warm = SynNow + 2.5;
        while (SynNow < warm) yield return null;
        SSSafeRoom(player, room);
        foreach (object tick in ReadClientSlot(mod)) yield return tick;
        object connection = role == "host" ? AccessTools.Method(typeof(EtgMultiplayerPlugin), "FindPeerBySlot")
            .Invoke(mod, new object[] { clientLabSlot }) : mod;
        CheckSyn(connection != null && clientLabSlot <= 3, "Missing client connection");
        string bindingField = role == "host" ? "originBinding" : "localOriginBinding";
        uint binding = (uint)Member(connection, bindingField);
        uint epoch = (uint)Member(mod, "sessionEpoch");
        CheckSyn(binding != 0 && epoch != 0 && !player.HasPickupID(287) && !player.HasPickupID(241),
            "Volley needs fresh equipment and a bound session");
        InstallSweepGuard();
        string session = ",\"run\":" + Quote(Env("RUN_ID")) + ",\"floor\":" + Floor()
            + ",\"roomKey\":" + Quote(SSRoomKey(room)) + ",\"epoch\":" + epoch
            + ",\"clientSlot\":" + clientLabSlot + ",\"clientBinding\":" + binding;
        int op = 0;
        foreach (string actor in new[] { "host", "client" })
        foreach (int passiveId in new[] { 287, 241 })
        {
            bool local = actor == role;
            int slot = actor == "host" ? 0 : clientLabSlot;
            var inv = player.inventory;
            var guns = inv.AllGuns.ToArray();
            var saved = player.passiveItems.ToArray();
            Gun original = player.CurrentGun, gun = null;
            Vector2? savedAim = player.forceAimPoint;
            PassiveItem added = null;
            try
            {
                if (local)
                {
                    Gun prefab = PickupObjectDatabase.GetById(CvGun) as Gun;
                    CheckSyn(prefab != null && !inv.ContainsGun(CvGun)
                        && (inv.maxGuns <= 0 || inv.GunCountModified < inv.maxGuns), "Need free #38 slot");
                    gun = inv.AddGunToInventory(prefab, true);
                    CheckSyn(gun != null && gun != prefab && !guns.Contains(gun) && player.CurrentGun == gun
                        && gun.DefaultModule.shootStyle == ProjectileModule.ShootStyle.SemiAutomatic,
                        "Expected equipped native semi-automatic #38");
                    gun.PostProcessProjectile += CvBirth;
                    player.forceAimPoint = player.CenterPosition + Vector2.right * 16f;
                }
                foreach (string phaseName in new[] { "without", "with", "removed" })
                {
                    string tag = actor + "_" + passiveId + "_" + phaseName;
                    string fields = "{\"caseId\":" + Quote(tag) + session + ",\"operation\":" + (++op)
                        + ",\"actor\":" + Quote(actor) + ",\"slot\":" + slot + ",\"gunId\":" + CvGun
                        + ",\"passiveId\":" + passiveId + ",\"phase\":" + Quote(phaseName);
                    sweepDeadline = SynNow + 20;
                    if (local && phaseName == "with")
                    {
                        PassiveItem prefab = PickupObjectDatabase.GetById(passiveId) as PassiveItem;
                        CheckSyn(prefab != null && !player.HasPickupID(passiveId), "Missing or duplicate passive");
                        LootEngine.GivePrefabToPlayer(prefab.gameObject, player);
                        added = player.passiveItems.Except(saved).Single(x => x != null && x.PickupObjectId == passiveId);
                        CheckSyn(added != prefab, "Not a live passive instance");
                    }
                    if (local && phaseName == "removed")
                    {
                        CheckSyn(added != null && player.passiveItems.Contains(added), "Lost passive before removal");
                        player.RemovePassiveItem(passiveId);
                        added = null;
                    }
                    if (local) player.stats.RecalculateStats(player, false, false);
                    double readyAt = SynNow + .8;
                    while (SynNow < readyAt || (local && gun.IsReloading)) yield return null;
                    SSSafeRoom(player, room);
                    bool held = phaseName == "with";
                    CheckSyn((uint)Member(mod, "sessionEpoch") == epoch && (uint)Member(connection, bindingField) == binding
                        && Floor() == 1 && (bool)Member(mod, "sessionStarted"), "Volley session changed");
                    if (local)
                        CheckSyn(player.CurrentGun == gun && gun.CurrentOwner == player && gun.PickupObjectId == CvGun
                            && player.HasPassiveItem(passiveId) == held && !player.HasPassiveItem(passiveId == 287 ? 241 : 287)
                            && (held ? player.passiveItems.Contains(added) : player.passiveItems.SequenceEqual(saved)),
                            "Wrong volley ownership/phase");
                    EmitEvent("volley_begin", fields + "}");
                    while (!(bool)PickupProbe("CvArm", fields, slot, local, gun, CvGun))
                    {
                        CheckSyn(SynNow < sweepDeadline, "Unbound volley observer " + tag);
                        yield return null;
                    }
                    foreach (object t in NpcBarrier("cv-arm-" + op, fields)) yield return t;
                    if (local)
                    {
                        cvBirths = 0;
                        int modules = gun.Volley == null ? 1 : gun.Volley.projectiles.Count;
                        EmitEvent("volley_fire", fields + ",\"held\":" + SynBool(player.HasPassiveItem(passiveId))
                            + ",\"modules\":" + modules + ",\"aim\":" + gun.CurrentAngle.ToString("R", Invariant) + "}");
                        sweepHoldGun = gun;
                        Gun.AttackResult result = gun.Attack(); // one press, no retry or ContinueAttack
                        yield return null;
                        sweepHoldGun = null;
                        gun.CeaseAttack();
                        EmitEvent("volley_trigger", fields + ",\"success\":" + SynBool(result == Gun.AttackResult.Success)
                            + ",\"births\":" + cvBirths + "}");
                    }
                    foreach (object t in NpcBarrier("cv-fired-" + op, tag)) yield return t;
                    // Keep the gun and equipment fixed until both endpoints have observed the tail.
                    double until = SynNow + 3.5;
                    while (SynNow < until) yield return null;
                    foreach (object t in NpcBarrier("cv-tail-" + op, tag)) yield return t;
                    SSSafeRoom(player, room);
                    CheckSyn((uint)Member(mod, "sessionEpoch") == epoch && (uint)Member(connection, bindingField) == binding,
                        "Volley epoch/binding changed in flight");
                    PickupProbe("CvClose");
                    EmitEvent("volley_end", fields + ",\"ok\":true}");
                    foreach (object t in NpcBarrier("cv-end-" + op, tag)) yield return t;
                }
            }
            finally
            {
                sweepHoldGun = null;
                if (local)
                {
                    player.forceAimPoint = savedAim;
                    if (added != null && player.passiveItems.Contains(added)) player.RemovePassiveItem(passiveId);
                    if (gun != null && !guns.Contains(gun) && inv.AllGuns.Contains(gun))
                    {
                        gun.PostProcessProjectile -= CvBirth;
                        inv.DestroyGun(gun);
                        if (original != null && player.CurrentGun != original && inv.AllGuns.Contains(original)
                            && inv.AllGuns.Contains(player.CurrentGun))
                            inv.ChangeGun(inv.AllGuns.IndexOf(original) - inv.AllGuns.IndexOf(player.CurrentGun));
                    }
                }
            }
            yield return null;
            CheckSyn(inv.AllGuns.SequenceEqual(guns) && player.passiveItems.SequenceEqual(saved)
                && original == player.CurrentGun, "Volley cleanup incomplete");
        }
    }
}
