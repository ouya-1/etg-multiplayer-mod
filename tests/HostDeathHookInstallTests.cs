using System;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;

// CLR targets and counters stand in for native gameplay. Installers and Harmony are real.
public class AIActor { }
public class SpawnEnemyOnDeath
{
    [MethodImpl(MethodImplOptions.NoInlining)] public void HandleSpawn(AIActor spawnedActor) { }
}
public class PhysicsEngine
{
    [MethodImpl(MethodImplOptions.NoInlining)] public void LateUpdate() { }
}
public class DemonWallDeathController
{
    [MethodImpl(MethodImplOptions.NoInlining)] public void OnBossDeath() { }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int spawnInstalls, wallInstalls;
        private static int spawned, physics, wall, finished;
        private static void NoteSpawnInstall() { spawnInstalls++; }
        private static void NoteWallInstall() { wallInstalls++; }
        private bool hosting;
        public static void EnemySpawnPositionPostfix() { spawned++; }
        public static void EnemySpawnPhysicsPostfix() { physics++; }
        private static void ObserveDemonWallDeath() { wall++; }
        private static Exception FinishDemonWallDeathObservation(Exception __exception) { finished++; return __exception; }
        private void LogBoth(string text) { Console.WriteLine(text); }

        private static void Probe(string stage, int expected)
        {
            spawned = physics = wall = finished = 0;
            new SpawnEnemyOnDeath().HandleSpawn(new AIActor());
            new PhysicsEngine().LateUpdate();
            new DemonWallDeathController().OnBossDeath();
            var tables = new[] { Harmony.GetPatchInfo(AccessTools.Method(typeof(SpawnEnemyOnDeath), "HandleSpawn")),
                Harmony.GetPatchInfo(AccessTools.Method(typeof(PhysicsEngine), "LateUpdate")),
                Harmony.GetPatchInfo(AccessTools.Method(typeof(DemonWallDeathController), "OnBossDeath")) };
            int targets = tables.Count(t => t != null && t.Owners.Contains(PluginGuid));
            int entries = tables.Where(t => t != null).Sum(t => t.Prefixes.Concat(t.Postfixes).Concat(t.Finalizers).Count(p => p.owner == PluginGuid));
            Console.WriteLine("{0}: installers={1}/{2}; patch table targets={3} entries={4}; callbacks spawn={5} physics={6} wall={7} finalizer={8}",
                stage, spawnInstalls, wallInstalls, targets, entries, spawned, physics, wall, finished);
            if (spawnInstalls != expected || wallInstalls != expected || targets != 3 * expected || entries != 4 * expected
                || spawned != expected || physics != expected || wall != expected || finished != expected)
                throw new Exception("Expected " + expected + " installation(s) per group and callback(s) per site at " + stage);
        }

        // Probe at the product's actual assignment, not just after the entry method returns.
        private bool sessionStarted
        {
            set { if (value) Probe("sessionStarted=true", 1); }
        }

        public static void Main(string[] args)
        {
            var plugin = new EtgMultiplayerPlugin();
            var type = typeof(EtgMultiplayerPlugin);
            var counter = new Harmony("tests.count-host-death-installs");
            counter.Patch(AccessTools.Method(type, "InstallEnemySpawnPositionHooks"), prefix: new HarmonyMethod(type, "NoteSpawnInstall"));
            counter.Patch(AccessTools.Method(type, "InstallDemonWallDeathCapture"), prefix: new HarmonyMethod(type, "NoteWallInstall"));
            plugin.Awake();
            Probe("cold Awake", int.Parse(args[0]));
            if (args[1] == "restore") plugin.BeginHostContinuation(); else plugin.StartSession();
            plugin.StartSession();
            plugin.BeginHostContinuation();
            // Already-installed process hooks must not be reattached by a new plugin instance either.
            new EtgMultiplayerPlugin().StartSession();
        }
    }
}
