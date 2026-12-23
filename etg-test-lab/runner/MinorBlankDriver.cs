using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

public sealed partial class EtgLabDriver
{
    static EtgLabDriver minorObserver;
    int minorBlanks;
    static int MinorId(MinorBreakable target)
    {
        return (int)AccessTools.Method(typeof(EtgMultiplayerPlugin), "EnvironmentId").Invoke(null, new object[] { (byte)1, target });
    }

    static IEnumerable<CodeInstruction> TraceMinorRoll(IEnumerable<CodeInstruction> instructions)
    {
        var sample = AccessTools.PropertyGetter(typeof(UnityEngine.Random), "value");
        foreach (var instruction in instructions)
        {
            yield return instruction;
            if (!instruction.Calls(sample)) continue;
            yield return new CodeInstruction(OpCodes.Ldarg_0);
            yield return new CodeInstruction(OpCodes.Ldloc_0);
            yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgLabDriver), "ObserveMinorRoll"));
        }
    }

    static float ObserveMinorRoll(float value, MinorBreakable target, int count)
    {
        minorObserver.EmitEvent("minor_roll", "{\"id\":" + MinorId(target) + ",\"count\":" + count
            + ",\"value\":" + value.ToString("R", Invariant) + "}");
        return value;
    }

    static void ObserveMinorForce(Vector2? __4, bool __5)
    {
        minorObserver.EmitEvent("minor_blank", "{\"center\":" + Quote(__4.ToString()) + ",\"breaksObjects\":" + SynBool(__5) + "}");
    }

    static void ObserveMinorSilencer(Vector2 __0, float __2, PlayerController __11, bool __12)
    {
        minorObserver.minorBlanks++;
        minorObserver.EmitEvent("minor_silencer", "{\"center\":" + Quote(SSPosition(__0)) + ",\"radius\":" + PickupNum(__2)
            + ",\"player\":" + SynBool(__11 != null) + ",\"walls\":" + SynBool(__12) + "}");
    }

    static void ObserveMinorRequest(byte[] __0, int __1, uint __2, byte __result)
    {
        if (__0[25] == 1)
            minorObserver.EmitEvent("minor_request", "{\"id\":" + BitConverter.ToInt32(__0, 8) + ",\"slot\":" + __1
                + ",\"transaction\":" + __2 + ",\"answer\":" + __result + "}");
    }

    IEnumerator ObserveMinorBlank(EtgMultiplayerPlugin mod, PlayerController player)
    {
        foreach (object tick in WalkSplitRoute(player, "host")) yield return null;
        bool host = role == "host";
        var center = SSParsePosition(PickupRead("bat-pos-client"));
        var template = UnityEngine.Object.FindObjectsOfType<MinorBreakable>().Where(item => !item.IsBroken
            && !item.IgnoredForPotShotsModifier && !item.OnlyBrokenByCode && !item.OnlyBreaksOnScreen
            && !item.IsDecorativeOnly && !item.explodesOnBreak && !item.goopsOnBreak && item.specRigidbody != null
            && item.GetComponent<KickableObject>() == null && item.name.ToLowerInvariant().Contains("pot"))
            .OrderBy(item => item.name, StringComparer.Ordinal).First();
        var original = player.CurrentGun;
        var aim = player.forceAimPoint;
        var kiln = player.inventory.AddGunToInventory((Gun)PickupObjectDatabase.GetById(152), false);
        var observer = new Harmony("etg.testlab.driver.minor-blank");
        minorObserver = this;
        try
        {
            observer.Patch(AccessTools.Method(typeof(MinorBreakable), "HandleSynergies"),
                transpiler: new HarmonyMethod(typeof(EtgLabDriver), "TraceMinorRoll"));
            observer.Patch(AccessTools.Method(typeof(PlayerController), "ForceBlank"),
                postfix: new HarmonyMethod(typeof(EtgLabDriver), "ObserveMinorForce"));
            observer.Patch(AccessTools.Method(typeof(SilencerInstance), "TriggerSilencer"),
                postfix: new HarmonyMethod(typeof(EtgLabDriver), "ObserveMinorSilencer"));
            if (host) observer.Patch(AccessTools.Method(mod.GetType(), "ApplyEnvironmentRequest"),
                postfix: new HarmonyMethod(typeof(EtgLabDriver), "ObserveMinorRequest"));
            sweepDeadline = SynNow + 55;
            int offset = -2;
            foreach (string test in new[] { "none", "client", "both", "host" })
            {
                bool held = test == "both" || test == role;
                if (held && !player.HasPassiveItem(321)) LootEngine.GivePrefabToPlayer(PickupObjectDatabase.GetById(321).gameObject, player);
                if (!held && player.HasPassiveItem(321)) player.RemovePassiveItem(321);
                player.stats.RecalculateStats(player, false, false);
                var point = center + new Vector2(3, offset++);
                var pot = UnityEngine.Object.Instantiate(template, point, Quaternion.identity);
                pot.specRigidbody.Reinitialize();
                bool broken = false;
                pot.OnBreakContext += delegate(MinorBreakable source) {
                    broken = true;
                    EmitEvent("minor_broken", "{\"test\":" + Quote(test) + ",\"id\":" + MinorId(source) + "}");
                };
                if (!host) player.forceAimPoint = pot.specRigidbody.UnitCenter;
                double settle = SynNow + 1.5;
                while (SynNow < settle) yield return null;
                int count = player.CountActiveBonusSynergies(CustomSynergyType.MINOR_BLANKABLES);
                int id = MinorId(pot);
                EmitEvent("minor_ready", "{\"test\":" + Quote(test) + ",\"id\":" + id + ",\"name\":" + Quote(pot.name)
                    + ",\"count\":" + count + ",\"aim\":" + Quote(pot.specRigidbody.UnitCenter.ToString()) + "}");
                CheckSyn(count == (held ? 1 : 0) && id > 0 && !broken, "Unexpected minor fixture or synergy");
                foreach (object tick in RegressionBarrier("minor-" + test + "-" + id)) yield return null;
                if (!host) EmitEvent("minor_shot", "{\"id\":" + id + ",\"result\":" + Quote(original.Attack().ToString()) + "}");
                double until = SynNow + 4;
                while (!broken && SynNow < until) yield return null;
                CheckSyn(broken, "No projectile break: " + test);
                foreach (object tick in RegressionBarrier("broken-" + test)) yield return null;
            }
            string burst = Env("MINOR_BLANK_BURST");
            if (burst != "both" && burst != "down") yield break;
            if (!host) LootEngine.GivePrefabToPlayer(PickupObjectDatabase.GetById(321).gameObject, player);
            player.stats.RecalculateStats(player, false, false);
            if (burst == "down")
            {
                var lives = (IDictionary)Member(mod, "coopLives");
                double next = SynNow;
                while (!(bool)Member(lives[0], "downed"))
                {
                    CheckSyn(SynNow < sweepDeadline, "Missing host down");
                    if (host && SynNow >= next && player.healthHaver.IsVulnerable)
                    {
                        player.healthHaver.ApplyDamage(.5f, Vector2.right, "Lab minor blank", CoreDamageTypes.None, DamageCategory.Normal);
                        next = SynNow + 1;
                    }
                    yield return null;
                }
            }
            double stable = SynNow + 2;
            while (SynNow < stable) yield return null;
            minorBlanks = 0;
            EmitEvent("minor_burst", "{\"mode\":" + Quote(burst) + ",\"count\":" + player.CountActiveBonusSynergies(CustomSynergyType.MINOR_BLANKABLES)
                + ",\"down\":" + SynBool((bool)Member(mod, "localDowned")) + "}");
            sweepDeadline = SynNow + 50;
            for (int batch = 0; batch < 32; batch++)
            {
                var pots = new List<MinorBreakable>();
                for (int index = 0; index < 12; index++)
                {
                    var point = center + new Vector2(index - 6, (batch % 16) - 8 + (batch / 16) * .5f);
                    var pot = UnityEngine.Object.Instantiate(template, point, Quaternion.identity);
                    pot.specRigidbody.Reinitialize();
                    pots.Add(pot);
                }
                yield return null;
                foreach (object tick in RegressionBarrier("pot-" + batch)) yield return null;
                if (host)
                {
                    foreach (var pot in pots) if (pot != null && !pot.IsBroken) pot.Break();
                    OwnFile("rolled-" + batch, minorBlanks.ToString(Invariant));
                }
                while (!PeerFile("rolled-" + batch)) yield return null;
                double wait = SynNow + .35;
                while (SynNow < wait) yield return null;
                if (PickupRead("rolled-" + batch) != "0") break;
            }
            double finish = SynNow + 2;
            while (SynNow < finish) yield return null;
            EmitEvent("minor_end", "{\"silencers\":" + minorBlanks + ",\"replays\":" + Member(mod, "blankReplays") + "}");
            foreach (object tick in RegressionBarrier("minor-finished")) yield return null;
        }
        finally
        {
            observer.UnpatchSelf();
            minorObserver = null;
            player.forceAimPoint = aim;
            if (player.HasPassiveItem(321)) player.RemovePassiveItem(321);
            if (kiln != null) player.inventory.DestroyGun(kiln);
        }
    }
}
