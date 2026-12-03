using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace UnityEngine { public class GameObject { public string name; public int GetInstanceID() { return GetHashCode(); } } }
public class BraveBehaviour { public UnityEngine.GameObject gameObject = new UnityEngine.GameObject(); }
public class ExplosionDebrisLauncher : BraveBehaviour { }
public class DebrisObject : BraveBehaviour { }
public class Projectile { }
public class MatterAntimatterProjectileModifier { public Projectile projectile = new Projectile(); }
public class PlayerController
{
    public IEnumerator FixtureIterator() { yield return 42; }
}
public class AIActor
{
    private IEnumerator HandleReinforcementFall_CR(float delay) { yield return delay; }
}
public static class StaticReferenceManager { public static readonly List<DebrisObject> AllDebris = new List<DebrisObject>(); }
public static class Time { public static int frameCount; }
public class ZeldaChargeBehavior { public void BeginState() { } }
public class DashBehavior { }
public class GameActor { }
public class RuntimeGameActorEffectData { }
public class GameActorFreezeEffect { }
public class GameActorCharmEffect { public void OnEffectApplied(GameActor actor, RuntimeGameActorEffectData data, float delta) { } }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly InvalidOperationException nativeFault = new InvalidOperationException("fixture native fault");
        private static readonly MethodInfo AuthoredAudioNativePost = AccessTools.Method(typeof(EtgMultiplayerPlugin), "NativeAudio");
        private static EtgMultiplayerPlugin Instance;
        private static bool deathDropHooksReady = true;
        private static bool transportThrows;
        private static int checks, failures;
        private readonly List<string> logs = new List<string>();
        private readonly List<int> bossRewardRooms = new List<int>(), adoptedSecretRooms = new List<int>(),
            clientSecretRoomSpawns = new List<int>(), clientSweptSecretRooms = new List<int>(),
            convertedBossPedestals = new List<int>(), personalRewardRolls = new List<int>(), personalLootTemplates = new List<int>();
        private float clientSecretRoomSweepTimer;
        private int personalLootSequence;
        private bool hosting = true;
        private object manualPeer;
        private const byte EnemyHitNativePlayerExplosion = 4;
        private sealed class Pending { public byte[] packet; }
        private struct DevolverHit { public object effects; public Pending pending; }
        private static void NativeAudio() { }
        private void LogBoth(string text) { logs.Add(text); }
        private static bool CanEnterFault(Action action)
        {
            try { action(); }
            catch (Exception error) { return ReferenceEquals(nativeFault, error); }
            return false;
        }
        private static void Check(bool success, string label)
        {
            checks++;
            if (!success) failures++;
            Console.WriteLine((success ? "PASS " : "FAIL ") + label);
        }
        private bool CanTraceDeathDrop() { return false; }
        private void DeathDropTrace(string text) { }
        private static int DeathDropClock() { return 0; }
        private void EndDebrisCapture(ExplosionDebrisLauncher launcher) { deathDropCaptureDepth--; }
        private void EndSpawnBonesCapture(BraveBehaviour controller) { deathDropCaptureDepth--; }
        private static PlayerExplosionSource CapturePlayerExplosionSource(Projectile projectile) { return new PlayerExplosionSource(); }
        private byte[] WrapWorldPacket(byte[] packet) { return packet; }
        private static byte[] BuildFreezeHitPacket(DevolverHit hit, byte kind) { return new byte[0]; }
        private void SendTo(byte[] packet, object peer) { if (transportThrows) throw new InvalidOperationException("fixture send fault"); }
        public static void EnemyScriptAudioPrefix() { }
        public static void EnemyScriptAudioZeldaPrefix() { }
        public static IEnumerable<CodeInstruction> CharmEffectAudioTranspiler(IEnumerable<CodeInstruction> source) { return source; }
        public static IEnumerable<CodeInstruction> FixtureIteratorTranspiler(IEnumerable<CodeInstruction> source) { return source; }
        public static IEnumerable<CodeInstruction> ObserveReinforcementVfxTranspiler(IEnumerable<CodeInstruction> source) { return source; }

        [MethodImpl(MethodImplOptions.NoInlining)] private static void NativeCurrency(bool fail)
        {
            if (fail) throw nativeFault;
        }
        [MethodImpl(MethodImplOptions.NoInlining)] private static void NativeLauncher(ExplosionDebrisLauncher __instance, bool fail)
        {
            if (fail) throw nativeFault;
        }
        [MethodImpl(MethodImplOptions.NoInlining)] private static void NativeMatter(MatterAntimatterProjectileModifier __instance, bool fail)
        {
            if (fail) throw nativeFault;
        }
        [MethodImpl(MethodImplOptions.NoInlining)] private static void NativeBurn(PlayerController __instance, bool fail)
        {
            if (fail) throw nativeFault;
        }
        private sealed class LauncherTarget : ExplosionDebrisLauncher
        {
            [MethodImpl(MethodImplOptions.NoInlining)] public void Call(bool fail) { NativeLauncher(this, fail); }
        }
        private sealed class BonesTarget : BraveBehaviour
        {
            [MethodImpl(MethodImplOptions.NoInlining)] public void Call(bool fail) { if (fail) throw nativeFault; }
        }
        private sealed class MatterTarget : MatterAntimatterProjectileModifier
        {
            [MethodImpl(MethodImplOptions.NoInlining)] public void Call(bool fail) { NativeMatter(this, fail); }
        }
        private sealed class BurnTarget : PlayerController
        {
            [MethodImpl(MethodImplOptions.NoInlining)] public void Call(bool fail) { NativeBurn(this, fail); }
        }

        private static void Hook(Harmony harmony, Type target, string targetName, Type scope,
            string prefix, string postfix, string finalizer)
        {
            harmony.Patch(AccessTools.Method(target, targetName),
                prefix: new HarmonyMethod(scope, prefix), postfix: postfix == null ? null : new HarmonyMethod(scope, postfix),
                finalizer: finalizer == null ? null : new HarmonyMethod(scope, finalizer), ilmanipulator: null);
        }

        public static int Run(string mutant)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Instance = plugin;
            Harmony harmony = new Harmony("etgm.redteam.scope." + mutant);
            Type self = typeof(EtgMultiplayerPlugin);
            Hook(harmony, self, "NativeCurrency", self, "CurrencySpawnPrefix", null, mutant == "currency" ? null : "CurrencySpawnFinalizer");
            PersonalCurrencySpawnPrefix();
            Check(CanEnterFault(delegate { NativeCurrency(true); }), "currency exception identity");
            Check(currencySpawnDepth == 1 && personalWalletCoinDepth == 1, "currency cleanup");
            PersonalCurrencySpawnFinalizer(null);
            currencySpawnDepth = 2;
            plugin.ClearWorldLootState();
            Check(currencySpawnDepth == 0, "currency floor reset");

            Hook(harmony, typeof(LauncherTarget), "Call", typeof(DeathDropScope), "LauncherPrefix", "LauncherPostfix",
                mutant == "death-drop" ? null : "Finalizer");
            Hook(harmony, typeof(BonesTarget), "Call", typeof(DeathDropScope), "BonesPrefix", "BonesPostfix", "Finalizer");
            StaticReferenceManager.AllDebris.Add(new DebrisObject());
            LauncherTarget launcher = new LauncherTarget();
            Check(CanEnterFault(delegate { launcher.Call(true); }), "death-drop exception identity");
            Check(plugin.deathDropCaptureDepth == 0 && plugin.deathDropBeforeIds.Count == 0, "death-drop cleanup");
            plugin.deathDropCaptureDepth = 0;
            launcher.Call(false);
            plugin.BeginDebrisCapture();
            Check(CanEnterFault(delegate { new BonesTarget().Call(true); }) && plugin.deathDropCaptureDepth == 1,
                "death-drop success then nested fault restores outer capture");

            Hook(harmony, typeof(MatterTarget), "Call", typeof(MatterAntimatterScope), "Prefix", null,
                mutant == "matter" ? null : "Finalizer");
            PlayerExplosionSource pending = new PlayerExplosionSource();
            pendingPlayerExplosionSource = pending;
            Check(CanEnterFault(delegate { new MatterTarget().Call(true); }), "matter exception identity");
            Check(ReferenceEquals(pendingPlayerExplosionSource, pending), "matter cleanup");

            Hook(harmony, typeof(BurnTarget), "Call", typeof(PlayerBurnBurstScope), "Prefix", null,
                mutant == "burn" ? null : "Finalizer");
            PlayerController outer = new PlayerController();
            playerBurnBurstScope = outer;
            Check(CanEnterFault(delegate { new BurnTarget().Call(true); }), "burn exception identity");
            Check(ReferenceEquals(playerBurnBurstScope, outer), "burn cleanup");

            activePlayerExplosionSource = new PlayerExplosionSource { hits = new List<DevolverHit> {
                new DevolverHit { pending = new Pending() } } };
            transportThrows = true;
            if (mutant != "explosion") harmony.Patch(AccessTools.Method(self, "NativeExplosion"),
                finalizer: new HarmonyMethod(self, "PlayerExplosionMoveNextFinalizer"));
            Check(CanEnterFault(NativeExplosion), "explosion exception identity despite send fault");
            Check(activePlayerExplosionSource.hits == null, "explosion cleanup");

            plugin.PatchCoopIterator(harmony, null, "fixture-missing-nested", "FixtureIteratorTranspiler");
            MethodInfo factory = AccessTools.Method(typeof(PlayerController), "FixtureIterator");
            MethodInfo moveNext = AccessTools.EnumeratorMoveNext(factory);
            plugin.PatchCoopIterator(harmony, factory, "fixture-unused-fallback", "FixtureIteratorTranspiler");
            Check(Harmony.GetPatchInfo(moveNext).Owners.Contains(harmony.Id)
                && plugin.logs.Count == 1, "iterator missing target does not disable valid resolution");
            harmony.Unpatch(moveNext, HarmonyPatchType.Transpiler, harmony.Id);
            plugin.PatchCoopIterator(harmony, null, moveNext.DeclaringType.Name, "FixtureIteratorTranspiler");
            Check(Harmony.GetPatchInfo(moveNext).Owners.Contains(harmony.Id)
                && plugin.logs.Count == 1, "iterator fallback binds the legacy MoveNext");
            plugin.InstallReinforcementVfx(harmony);
            MethodInfo reinforcement = AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(AIActor), "HandleReinforcementFall_CR"));
            Check(Harmony.GetPatchInfo(reinforcement).Owners.Contains(harmony.Id), "reinforcement iterator lookup binds MoveNext");
            plugin.InstallEnemyScriptAudio(harmony);
            Check(plugin.enemyScriptAudioHookInstalled && Harmony.GetPatchInfo(AccessTools.Method(typeof(GameActorCharmEffect),
                "OnEffectApplied")).Owners.Contains(harmony.Id), "missing dash hook does not disable charm hook");

            Console.WriteLine("SCOPE_FINALIZERS checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }

        [MethodImpl(MethodImplOptions.NoInlining)] private static void NativeExplosion() { throw nativeFault; }
    }

    public static class RedteamScopeFinalizersEntry
    {
        public static int Main(string[] arguments)
        {
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
                string path = Path.Combine(arguments[0], new AssemblyName(request.Name).Name + ".dll");
                return File.Exists(path) ? Assembly.LoadFrom(path) : null;
            };
            return EtgMultiplayerPlugin.Run(arguments[1]);
        }
    }
}
