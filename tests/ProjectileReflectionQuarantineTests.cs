using System;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void FailReflection(Projectile p)
        {
            p.reflected = delegate { throw new InvalidOperationException("fixture-quarantined-reflection"); };
            bool propagated = false;
            try { Reflect(p, new PlayerController()); }
            catch (InvalidOperationException e) { propagated = e.Message == "fixture-quarantined-reflection"; }
            finally { p.reflected = null; }
            Require(propagated && p.calls == 1 && !p.enabled && !p.specRigidbody.enabled,
                "Fixture did not enter the existing indeterminate reflection path.");
        }

        private static void RequireStillQuarantined(Projectile p)
        {
            p.enabled = p.specRigidbody.enabled = true;
            p.Update();
            Require(p.updates == 0 && !p.enabled && !p.specRigidbody.enabled,
                "An indeterminate object's Update or rigidbody resumed after lifecycle cleanup.");
        }

        public static Exception SuppressPoolSpawnException(Exception __exception) { return null; }
        public static Exception FailPoolSpawnFinalizer(Exception __exception)
        { return new InvalidOperationException("fixture-pool-finalizer"); }
        public static bool EnableThenVetoPoolSpawn(Projectile __instance)
        { __instance.enabled = __instance.specRigidbody.enabled = true; return false; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference UnrootedQuarantinedProjectile(EtgMultiplayerPlugin plugin)
        {
            Projectile p = Shot(); FailReflection(p); plugin.ClearProjectileState();
            return new WeakReference(p);
        }

        private static void RunReflectionQuarantineTests()
        {
            Case("quarantine-remove-keeps-update-stopped", delegate {
                EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); FailReflection(p);
                plugin.RemoveHostProjectile(plugin.hostProjectileIds[p]);
                RequireStillQuarantined(p);
            });
            Case("quarantine-remove-prevents-reflection-retry", delegate {
                EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); FailReflection(p);
                plugin.RemoveHostProjectile(plugin.hostProjectileIds[p]);
                p.Owner = new AIActor(); Reflect(p, new PlayerController());
                Require(p.calls == 1 && plugin.hostProjectiles.Count == 0 && plugin.nativeReflectionApplied == 0,
                    "An indeterminate object acquired another native reflection after removal.");
            });
            Case("quarantine-remove-prevents-world-reregistration", delegate {
                EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); FailReflection(p);
                plugin.RemoveHostProjectile(plugin.hostProjectileIds[p]);
                p.enabled = p.specRigidbody.enabled = true; p.Owner = new AIActor();
                plugin.RegisterHostProjectile(p, 42, 0, 0, 0, 0);
                Require(plugin.hostProjectiles.Count == 0 && !plugin.hostProjectileIds.ContainsKey(p)
                    && plugin.published.Count == 1 && !p.enabled && !p.specRigidbody.enabled,
                    "An indeterminate object was published under a new world id.");
            });
            Case("quarantine-clear-keeps-update-stopped", delegate {
                EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); FailReflection(p);
                plugin.ClearProjectileState(); RequireStillQuarantined(p);
            });
            Case("quarantine-clear-prevents-reflection-retry", delegate {
                EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); FailReflection(p);
                plugin.ClearProjectileState(); p.Owner = new AIActor(); Reflect(p, new PlayerController());
                Require(p.calls == 1 && plugin.hostProjectiles.Count == 0 && plugin.nativeReflectionApplied == 0,
                    "Clearing the world forgot the failed native execution.");
            });
            foreach (string fieldName in new string[] { "epoch", "floor", "binding", "session", "role", "branch", "incarnation", "inactive" })
            {
                string field = fieldName;
                Case("quarantine-survives-namespace-" + field, delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); FailReflection(p);
                    plugin.ClearProjectileState();
                    if (field == "epoch") plugin.sessionEpoch++;
                    if (field == "floor") plugin.hostFloorCounter++;
                    if (field == "binding") plugin.binding++;
                    if (field == "session") plugin.wireSessionId = Guid.NewGuid();
                    if (field == "role") { plugin.hosting = false; plugin.IsClient = true; }
                    if (field == "branch") plugin.branch = Guid.NewGuid();
                    if (field == "incarnation") plugin.incarnation = Guid.NewGuid();
                    if (field == "inactive") plugin.sessionStarted = false;
                    p.Owner = new AIActor(); Reflect(p, new PlayerController());
                    Require(p.calls == 1, "A namespace or role change retried indeterminate native work.");
                    RequireStillQuarantined(p);
                });
            }
            Case("quarantine-despawn-is-not-a-new-birth", delegate {
                Plugin(); Projectile p = Shot(); FailReflection(p); p.OnDespawned();
                Require(p.despawned == 1, "Despawn fixture did not run.");
                Reflect(p, new PlayerController());
                Require(p.calls == 1, "Despawn alone permitted a second reflection.");
                RequireStillQuarantined(p);
            });
            Case("quarantine-invalid-prestate-cannot-retry-after-remove", delegate {
                EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); p.Speed = float.NaN;
                Reflect(p, new PlayerController());
                Require(p.calls == 0, "Invalid prestate entered the native body.");
                plugin.RemoveHostProjectile(plugin.hostProjectileIds[p]); p.Speed = 10f;
                Reflect(p, new PlayerController());
                Require(p.calls == 0 && plugin.hostProjectiles.Count == 0,
                    "Removing a failed stopped snapshot allowed a fresh native request.");
            });
            foreach (bool clear in new bool[] { false, true })
            {
                bool clearWorld = clear;
                Case("quarantine-retirement-during-native-" + (clearWorld ? "clear" : "remove"), delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot();
                    p.reflected = delegate {
                        if (clearWorld) plugin.ClearProjectileState();
                        else plugin.RemoveHostProjectile(plugin.hostProjectileIds[p]);
                    };
                    Reflect(p, new PlayerController()); p.reflected = null;
                    Require(plugin.nativeReflectionApplied == 0, "A retired native call committed.");
                    RequireStillQuarantined(p);
                });
            }
            Case("quarantine-normal-removal-does-not-disable-object", delegate {
                EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); Reflect(p, new PlayerController());
                plugin.RemoveHostProjectile(plugin.hostProjectileIds[p]); p.Update();
                Require(p.enabled && p.specRigidbody.enabled && p.updates == 1,
                    "Ordinary lifecycle removal became a blanket simulation stop.");
                p.Owner = new AIActor(); Reflect(p, new PlayerController());
                Require(p.calls == 2 && Applied(plugin, p).endpoint.CanSimulate,
                    "Ordinary removal permanently prohibited re-registration.");
            });
            Case("quarantine-successful-spawn-allows-new-birth", delegate {
                EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); FailReflection(p);
                p.OnSpawned(); p.Owner = new AIActor(); Reflect(p, new PlayerController()); p.Update();
                Require(p.spawned == 1 && p.spawnInitializations == 1 && p.calls == 2 && p.updates == 1 && p.enabled
                    && p.specRigidbody.enabled && Applied(plugin, p).endpoint.CanSimulate,
                    "Successful native spawn retained the previous birth's quarantine.");
            });
            Case("quarantine-spawn-preserves-originally-disabled-projectile", delegate {
                Plugin(); Projectile p = Shot(); p.enabled = p.specRigidbody.enabled = false;
                FailReflection(p); p.OnSpawned();
                Require(p.spawned == 1 && p.spawnInitializations == 0 && !p.enabled && !p.specRigidbody.enabled,
                    "Rebirth unconditionally enabled a projectile that was disabled before reflection.");
            });
            Case("quarantine-spawn-restores-enabled-before-invalid-invocation", delegate {
                EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot();
                PassiveReflectItem.ReflectBullet(p, false, new PlayerController(), float.NaN);
                Require(p.calls == 0 && !p.enabled, "Invalid invocation entered the native body.");
                plugin.RemoveHostProjectile(plugin.hostProjectileIds[p]); p.OnSpawned();
                Require(p.spawnInitializations == 1 && p.enabled && p.specRigidbody.enabled,
                    "Failure before the stop callback lost the pre-quarantine enabled state.");
            });
            Case("quarantine-spawn-original-throw-is-not-a-new-birth", delegate {
                Plugin(); Projectile p = Shot(); FailReflection(p);
                p.spawnInitializing = delegate { throw new InvalidOperationException("fixture-pool-native"); };
                bool propagated = false;
                try { p.OnSpawned(); }
                catch (InvalidOperationException e) { propagated = e.Message == "fixture-pool-native"; }
                p.spawnInitializing = null;
                Require(propagated && p.spawnInitializations == 1 && !p.enabled && !p.specRigidbody.enabled,
                    "Failed native initialization cleared quarantine or left the object enabled.");
                Reflect(p, new PlayerController());
                Require(p.calls == 1, "Failed native initialization authorized another reflection.");
            });
            Case("quarantine-record-does-not-root-cleared-projectile", delegate {
                EtgMultiplayerPlugin plugin = Plugin();
                WeakReference weak = UnrootedQuarantinedProjectile(plugin);
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                Require(!weak.IsAlive, "Quarantine retained a projectile after the world released its references.");
                Projectile fresh = Shot(); fresh.Update();
                Require(fresh.updates == 1, "Collecting an old birth blocked a fresh object.");
                GC.KeepAlive(plugin);
            });
            foreach (string scenarioName in new string[] { "veto", "enable-veto", "postfix-throw", "suppressed-throw", "late-finalizer" })
            {
                string scenario = scenarioName;
                Case("quarantine-spawn-" + scenario + "-is-not-a-new-birth", delegate {
                    Harmony other = new Harmony("etgm.tests.quarantine-spawn-" + scenario);
                    try
                    {
                        var method = AccessTools.Method(typeof(Projectile), "OnSpawned");
                        if (scenario == "veto" || scenario == "enable-veto")
                            other.Patch(method, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin)
                                .GetMethod(scenario == "veto" ? "OtherReflectionVeto" : "EnableThenVetoPoolSpawn"))
                                { priority = Priority.First });
                        else if (scenario == "late-finalizer")
                            other.Patch(method, finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin)
                                .GetMethod("FailPoolSpawnFinalizer")));
                        else
                        {
                            other.Patch(method, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin)
                                .GetMethod("OtherReflectionFailingPostfix")));
                            if (scenario == "suppressed-throw")
                                other.Patch(method, finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin)
                                    .GetMethod("SuppressPoolSpawnException")));
                        }
                        Plugin(); Projectile p = Shot(); FailReflection(p);
                        bool propagated = false;
                        try { p.OnSpawned(); } catch (InvalidOperationException) { propagated = true; }
                        Require(p.spawned == (scenario == "veto" || scenario == "enable-veto" ? 0 : 1)
                            && propagated == (scenario == "postfix-throw" || scenario == "late-finalizer"),
                            "Spawn interoperation fixture did not take the intended path.");
                        Require(!p.enabled && !p.specRigidbody.enabled,
                            "Skipped or failed spawn left an indeterminate object enabled.");
                        Reflect(p, new PlayerController());
                        Require(p.calls == 1, "Skipped or failed native spawn cleared quarantine.");
                        RequireStillQuarantined(p);
                    }
                    finally { other.UnpatchSelf(); }
                });
            }
        }
    }
}
