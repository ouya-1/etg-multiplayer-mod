using System;
using System.Collections;
using System.Linq;
using EtgMultiplayer;

public sealed partial class EtgLabDriver
{
    IEnumerator goopRun;

    partial void RunGunGoop(EtgMultiplayerPlugin mod, PlayerController player)
    {
        if (goopRun == null) goopRun = GoopRounds(mod, player);
        CheckSyn(Floor() == 1 && player != null && player.CurrentRoom != null
            && (bool)Member(mod, "sessionStarted") && (bool)Member(mod, "IsClient") == (role == "client"), "lost goop session");
        if (!goopRun.MoveNext()) Done();
    }

    IEnumerator GoopRounds(EtgMultiplayerPlugin mod, PlayerController p)
    {
        foreach (object tick in ReadClientSlot(mod)) yield return null;
        InstallSweepGuard();
        foreach (int test in new int[] {384, 132, 333, 608, 196})
        foreach (string actor in new string[] {"host","client"})
        {
            sweepDeadline = SynNow + 30;
            bool local = actor == role;
            int id = test == 132 ? 384 : test;
            string tag = "goop_" + test + "_" + actor;
            string head = "{\"caseId\":" + Quote(tag) + ",\"gun\":" + id + ",\"actor\":" + Quote(actor)
                + ",\"slot\":" + (actor == "host" ? 0 : clientLabSlot) + ",\"roomKey\":" + Quote(SSRoomKey(p.CurrentRoom));
            var inv = p.inventory;
            var original = p.CurrentGun;
            var before = inv.AllGuns.ToArray();
            Gun gun = null, partner = null;
            if (local)
            {
                CheckSyn(!p.HasPickupID(id) && !p.HasPickupID(196) && original != null &&
                    (inv.maxGuns <= 0 || inv.GunCountModified + (test == 132 ? 2 : 1) <= inv.maxGuns), "inventory prerequisite");
                gun = inv.AddGunToInventory((Gun)PickupObjectDatabase.GetById(id), true);
                if (test == 132) partner = inv.AddGunToInventory((Gun)PickupObjectDatabase.GetById(196), false);
                p.stats.RecalculateStats(p,false,false);
            }
            double due = SynNow + .65;
            while (SynNow < due) yield return null;
            bool valid = !local || (gun != null && gun == p.CurrentGun && !before.Contains(gun)
                && (int)EffectiveMethod.Invoke(mod,new object[]{gun}) == id
                && p.ActiveExtraSynergies.Contains(132) == (test == 132));
            EmitEvent("goop_begin",head + ",\"valid\":" + SynBool(valid) + "}");
            PickupProbe("GroundSample",tag,"base");
            foreach (object tick in RegressionBarrier(tag+".ready")) yield return null;
            if (local && valid)
            {
                sweepHoldGun = gun;
                try
                {
                    Gun.AttackResult ar = gun.Attack();
                    due = SynNow + .65;
                    while (SynNow < due) { gun.ContinueAttack(); yield return null; }
                    gun.CeaseAttack(true);
                    EmitEvent("goop_fire",head + ",\"fired\":" + SynBool(ar == Gun.AttackResult.Success) + "}");
                }
                finally { sweepHoldGun = null; }
            }
            foreach (object tick in RegressionBarrier(tag+".stop")) yield return null;
            due = SynNow + .60;
            while (SynNow < due) yield return null;
            PickupProbe("GroundSample",tag,"laid");
            foreach (object tick in RegressionBarrier(tag+".laid")) yield return null;
            if (test == 196 && local && valid)
            {
                // #196 is clipless. Follow PlayerController's key path even on a rejected reload.
                bool full = gun.ClipShotsRemaining == gun.CurrentAmmo;
                bool reload = gun.Reload();
                bool dispatch = gun.OnReloadPressed != null;
                if (dispatch) gun.OnReloadPressed(p, gun, true);
                EmitEvent("goop_key",head + ",\"full\":" + SynBool(full) + ",\"reload\":" + SynBool(reload)
                    + ",\"pressed\":" + SynBool(dispatch) + "}");
            }
            foreach (object tick in RegressionBarrier(tag+".press")) yield return null;
            float until = BraveTime.ScaledTimeSinceStartup + .85f;
            while (BraveTime.ScaledTimeSinceStartup < until) yield return null;
            PickupProbe("GroundSample",tag,"after");
            if (partner != null && !before.Contains(partner)) inv.DestroyGun(partner);
            if (gun != null && !before.Contains(gun)) inv.DestroyGun(gun);
            if (original != null && inv.AllGuns.Contains(original) && p.CurrentGun != original)
                inv.ChangeGun(inv.AllGuns.IndexOf(original) - inv.AllGuns.IndexOf(p.CurrentGun));
            p.stats.RecalculateStats(p,false,false);
            EmitEvent("goop_end",head + ",\"cleaned\":" + SynBool(inv.AllGuns.SequenceEqual(before)) + "}");
            foreach (object tick in RegressionBarrier(tag+".end")) yield return null;
        }
    }
}
