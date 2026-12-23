using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using EtgMultiplayer;

// A focused P4 fixture driver. The generic gate/trace records are raw evidence;
// they do not attest any complete P4 presentation or melee ledger.
public sealed partial class EtgLabDriver
{
    IEnumerator p4Run;
    string p4Case;

    void StopGunP4()
    {
        var d = p4Run as IDisposable;
        p4Run = null;
        if (d != null) d.Dispose();
    }

    void RunGunP4(EtgMultiplayerPlugin mod, PlayerController player)
    {
        try
        {
            if (p4Run == null)
            {
                p4Case = Env("P4_CASE");
                CheckSyn(p4Case == "non_tk2d" || p4Case == "charged_melee" || p4Case == "lifecycle",
                    "Invalid P4 case");
                InitGunSweep(); // parses ordered fixture IDs only
                p4Run = P4Rounds(mod, player).GetEnumerator();
            }
            CheckSyn(player != null && player.inventory != null && player.CurrentRoom != null
                && Floor() == 1 && (bool)Member(mod, "sessionStarted"), "Lost P4 session");
            if (!p4Run.MoveNext()) { StopGunP4(); Done(); }
        }
        catch (Exception e)
        {
            try { StopGunP4(); }
            finally { Failed(e); }
        }
    }

    string P4Fields(string tag, string actor, int slot, int id)
    {
        return "{\"caseId\":" + Quote(tag) + ",\"actor\":" + Quote(actor)
            + ",\"actorSlot\":" + slot + ",\"fixtureIndex\":" + sweepIndex
            + ",\"fixtureId\":" + id + ",\"run\":" + Quote(Env("RUN_ID"))
            + ",\"p4Case\":" + Quote(p4Case);
    }

    IEnumerable P4Rounds(EtgMultiplayerPlugin mod, PlayerController p)
    {
        foreach (object tick in ReadClientSlot(mod)) yield return tick;
        InstallSweepGuard();
        for (sweepIndex = 0; sweepIndex < sweepIds.Length; ++sweepIndex)
        foreach (string actor in new[] { "host", "client" })
        {
            int id = sweepIds[sweepIndex];
            int slot = actor == "host" ? 0 : clientLabSlot;
            string tag = "gun_" + id + "_" + actor;
            string fields = P4Fields(tag, actor, slot, id);
            sweepDeadline = SynNow + 45;
            if (p4Case == "lifecycle")
            {
                // Observe real equipment only. LifecycleOperation needs the
                // actually bound audio emitter and observer rig as arguments,
                // even with null hooks; neither can be inferred from a fixture ID.
                // Without these no invocation or attack is permitted.
                if (role == actor)
                {
                    Gun equipped = p.CurrentGun;
                    if (equipped == null || equipped.CurrentOwner != p || equipped.PickupObjectId != id)
                        EmitEvent("p4_prereq_missing", fields
                            + ",\"reason\":\"requested fixture not actually equipped by actor\"}");
                    else
                    {
                        bool minigame = equipped.GetComponent<ArtfulDodgerGunController>() != null;
                        bool slash = equipped.IsHeroSword && equipped.HeroSwordDoesntBlank;
                        string mechanism = minigame ? "native_minigame_controller" : slash ? "native_hero_sword" : null;
                        EmitEvent("p4_lifecycle_preflight", fields
                            + ",\"gunInstance\":" + equipped.GetInstanceID()
                            + ",\"roomKey\":" + Quote(SSRoomKey(p.CurrentRoom))
                            + ",\"mechanism\":" + Quote(mechanism)
                            + ",\"ammo\":" + equipped.CurrentAmmo + "}");
                        EmitEvent("p4_prereq_missing", fields + ",\"reason\":"
                            + Quote(P4MechanismPrerequisite(p, equipped)) + "}");
                    }
                }
                else EmitEvent("p4_prereq_missing", fields
                    + ",\"reason\":\"actual observer rig, emitter and remote-tail adapter not verified\"}");
                foreach (object t in NpcBarrier(tag + "-p4-prereq", tag)) yield return t;
            }
            else
            {
                foreach (object t in P4Attack(mod, p, actor, tag, fields, id, slot)) yield return t;
            }
        }
    }

    void P4HeldSample(string fields, string stage, PlayerController p)
    {
        if (!OwnsSweepGun(p) || p.CurrentGun != sweepGun) return;
        var anim = sweepGun.spriteAnimator;
        var clip = anim == null ? null : anim.CurrentClip;
        int frame = clip == null || clip.frames == null || clip.frames.Length == 0 ? -1 : anim.CurrentFrame;
        var sprite = sweepGun.sprite;
        bool drawing = sprite != null && sprite.renderer != null && sprite.renderer.enabled
            && sprite.gameObject.activeInHierarchy;
        bool charged = sweepGun.DefaultModule != null
            && sweepGun.DefaultModule.shootStyle == ProjectileModule.ShootStyle.Charged;
        if (p4Case == "charged_melee" && drawing && anim != null && anim.Playing && clip != null && clip.frames != null
            && frame >= 0 && frame < clip.frames.Length && clip.frames[frame] != null
            && clip.frames[frame].spriteCollection == sprite.Collection && clip.frames[frame].spriteId == sprite.spriteId)
            PickupProbe("P4HeldSwing", clip.name, frame, 0);
        EmitEvent("p4_held_sample", fields + ",\"stage\":" + Quote(stage)
            + ",\"gunInstance\":" + sweepGun.GetInstanceID() + ",\"clip\":" + Quote(clip == null ? null : clip.name)
            + ",\"clipFrame\":" + frame + ",\"drawing\":" + SynBool(drawing)
            + ",\"playing\":" + SynBool(anim != null && anim.Playing)
            + ",\"chargeReady\":" + (charged ? SynBool(sweepGun.HasChargedProjectileReady) : "null")
            + ",\"chargeFraction\":" + (charged ? PickupNum(sweepGun.GetChargeFraction()) : "null") + "}");
    }

    void P4Birth(Projectile shot)
    {
        // The real Gun.PostProcessProjectile callback also drives the existing
        // immutable pool-borrow ledger. No template or attack-result substitute.
        if (shot == null || sweepGun == null) return;
        localBirths++;
        PickupProbe("GunGateBirth", shot);
        PickupProbe("P4OwnerBirth", shot);
    }

    IEnumerable P4Attack(EtgMultiplayerPlugin mod, PlayerController p, string actor, string tag, string fields, int id, int slot)
    {
        bool local = role == actor, gate = false;
        sweepGun = null;
        localBirths = 0;
        string ready = "ready";
        int? funds = null;
        try
        {
            if (local)
            {
                Gun prefab = PickupObjectDatabase.GetById(id) as Gun;
                sweepInventory = p.inventory;
                sweepOriginal = sweepInventory.AllGuns.ToArray();
                if (prefab == null || sweepInventory.ContainsGun(id)
                    || (sweepInventory.maxGuns > 0 && sweepInventory.GunCountModified >= sweepInventory.maxGuns))
                    ready = "missing";
                else if (p4Case == "charged_melee" && (prefab.DefaultModule == null
                    || prefab.DefaultModule.shootStyle != ProjectileModule.ShootStyle.Charged))
                    ready = "missing";
                else
                {
                    sweepGun = sweepInventory.AddGunToInventory(prefab, true);
                    CheckSyn(sweepGun != null && sweepGun != prefab && OwnsSweepGun(p)
                        && p.CurrentGun == sweepGun && sweepGun.PickupObjectId == id, "Unverified P4 gun clone");
                    ready = sweepGun.GetInstanceID().ToString(Invariant);
                    if (sweepGun.RequiresFundsToShoot)
                    {
                        funds = p.carriedConsumables.Currency;
                        p.carriedConsumables.Currency = sweepGun.CurrencyCostPerShot;
                    }
                    sweepGun.PostProcessProjectile += P4Birth;
                }
                OwnFile(tag + ".p4fixture", ready);
            }
            else while ((ready = PickupRead(tag + ".p4fixture")) == null) yield return null;
            int instance;
            if (!Int32.TryParse(ready, out instance) || instance == 0)
            {
                EmitEvent("p4_prereq_missing", fields + ",\"reason\":\"unavailable fixture or required charged module\"}");
                foreach (object t in NpcBarrier(tag + "-p4-missing", tag)) yield return t;
                yield break;
            }
            fields += ",\"fixtureGunInstance\":" + instance;
            if (local) fields += ",\"observedGunId\":" + sweepGun.PickupObjectId;
            PickupProbe("BeginGunGate", tag, id, slot, local, sweepGun);
            gate = true;
            PickupProbe("P4Fixture", fields, p4Case);
            EmitEvent("p4_fixture_begin", fields + ",\"roomKey\":" + Quote(SSRoomKey(p.CurrentRoom)) + "}");
            foreach (object t in NpcBarrier(tag + "-p4-room", SSRoomKey(p.CurrentRoom))) yield return t;
            double until = SynNow + 1.5;
            // Sample both ends before arming; a partially bound replica is not
            // proof of absence. No P4 complete flag is emitted by this driver.
            while (SynNow < until) { Census("base", 0, true); yield return null; }
            PickupProbe("GunGateFire");
            foreach (object t in NpcBarrier(tag + "-p4-arm", tag)) yield return t;
            bool capture = PeerFile("capture.test");
            if (local)
            {
                CheckSyn(OwnsSweepGun(p) && p.CurrentGun == sweepGun, "P4 owner not equipped");
                var module = sweepGun.DefaultModule;
                bool charged = module != null && module.shootStyle == ProjectileModule.ShootStyle.Charged;
                double hold = .5;
                if (charged && module.chargeProjectiles != null)
                    hold = Math.Max(.6, Math.Min(9, module.chargeProjectiles.Where(x => x != null && x.Projectile != null)
                        .Select(x => (double)x.ChargeTime).DefaultIfEmpty(1).Max() + .35));
                sweepHoldGun = sweepGun;
                sweepGun.Attack();
                until = SynNow + hold;
                while (SynNow < until)
                {
                    CheckSyn(OwnsSweepGun(p) && p.CurrentGun == sweepGun, "P4 gun switched while held");
                    sweepGun.ContinueAttack();
                    int[] firing = Census("fire", 0, true);
                    if (capture && firing[8] > 0) { StartCoroutine(CaptureView(tag)); capture = false; }
                    if (charged) P4HeldSample(fields, "hold", p);
                    yield return null;
                }
                bool chargeReady = !charged || sweepGun.HasChargedProjectileReady;
                int before = localBirths;
                bool released;
                PickupProbe("P4ReleaseScope", charged);
                try { released = sweepGun.CeaseAttack(chargeReady); }
                finally { PickupProbe("P4ReleaseScope", false); }
                P4HeldSample(fields, "release", p);
                EmitEvent("p4_native_release", fields + ",\"charged\":" + SynBool(charged)
                    + ",\"chargeReady\":" + SynBool(chargeReady) + ",\"released\":" + SynBool(released)
                    + ",\"birthsBefore\":" + before + ",\"birthsAfter\":" + localBirths + "}");
                // CanShadowDirectShot rejects Charged before ShadowShotHand.Begin.
                // The authoritative relay's wire is not a per-release operation ID.
                if (p4Case == "charged_melee" && charged)
                    EmitEvent("p4_unproven", fields + ",\"reason\":"
                        + Quote("Charged 主模块无可用释放 op 接口") + "}");
                sweepHoldGun = null;
                OwnFile(tag + ".p4release", tag);
            }
            else
                while (!SweepSignal(tag + ".p4release", tag))
                {
                    int[] firing = Census("fire", 0, true);
                    if (p4Case == "charged_melee") P4PeerHeld(mod, fields, slot, id);
                    if (capture && firing[8] > 0) { StartCoroutine(CaptureView(tag)); capture = false; }
                    yield return null;
                }
            // Post-release observation is deliberately finite. Even if this tail
            // happens to be clear, the specialized analyzer needs complete evidence.
            until = SynNow + 4;
            while (SynNow < until)
            {
                var sample = Census("tail", 1, true);
                if (local) P4HeldSample(fields, "tail", p);
                else if (p4Case == "charged_melee") P4PeerHeld(mod, fields, slot, id);
                if (capture && sample[8] > 0) { StartCoroutine(CaptureView(tag)); capture = false; }
                yield return null;
            }
            foreach (object t in NpcBarrier(tag + "-p4-tail", tag)) yield return t;
            string bindingKeys = null;
            if (local)
            {
                bindingKeys = (string)PickupProbe("P4BorrowKeys");
                OwnFile(tag + ".p4keys", bindingKeys);
            }
            else while ((bindingKeys = PickupRead(tag + ".p4keys")) == null) yield return null;
            PickupProbe("P4CloseBorrows", bindingKeys);
            EmitEvent("p4_fixture_end", fields + (local && p4Case == "non_tk2d"
                ? ",\"nativeBirthCount\":" + localBirths.ToString(Invariant) : "") + ",\"reason\":\"raw observations only; specialized coverage not attested\"}");
        }
        finally
        {
            sweepHoldGun = null;
            try { if (gate) { PickupProbe("P4Fixture", null, null); PickupProbe("EndGunGate"); } }
            finally
            {
                if (funds.HasValue) p.carriedConsumables.Currency = funds.Value;
                if (local && sweepGun != null)
                {
                    CheckSyn(OwnsSweepGun(p), "Refusing unverified P4 cleanup");
                    sweepGun.PostProcessProjectile -= P4Birth;
                    sweepInventory.DestroyGun(sweepGun);
                }
            }
        }
        yield return null;
        if (local) CheckSyn(sweepGun == null && p.inventory == sweepInventory
            && sweepInventory.AllGuns.SequenceEqual(sweepOriginal), "Contaminated P4 inventory");
        EmitEvent("p4_fixture_cleanup", fields + ",\"localFixtureClean\":" +
            (local ? "true" : "null") + "}");
        foreach (object t in NpcBarrier(tag + "-p4-end", tag)) yield return t;
    }
}
