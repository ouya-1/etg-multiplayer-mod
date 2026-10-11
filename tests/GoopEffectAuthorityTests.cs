using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using HarmonyLib;

namespace UnityEngine { public struct Vector2 { } }
public struct IntVector2 { }
public class GameActor { public int Damage, Status, Contacts; }
public sealed class AIActor : GameActor { }
public sealed class PlayerController : GameActor { }
public sealed class GameManager
{
    public static GameManager Instance;
    public PlayerController PrimaryPlayer;
    public bool IsFoyer, IsLoadingLevel;
}
public sealed class GoopDefinition { public bool Harmful; }
public sealed class DeadlyDeadlyGoopManager
{
    public GoopDefinition goopDefinition = new GoopDefinition { Harmful = true };
    public void AddGoopCircle() { }
    public void AddGoopRing() { }
    public void AddGoopLine() { }
    public void AddGoopRect() { }
    public void RemoveGoopCircle() { }
    public void IgniteGoopCircle(Vector2 a, float b) { }
    public void FreezeGoopCircle(Vector2 a, float b) { }
    public void ElectrifyGoopCircle(Vector2 a, float b) { }
    public void IgniteGoopLine(Vector2 a, Vector2 b, float c) { }
    public void FreezeGoopLine(Vector2 a, Vector2 b, float c) { }
    public void ElectrifyGoopLine(Vector2 a, Vector2 b, float c) { }
    public void IgniteCell(IntVector2 a) { }
    // Native boundaries count whether the original entry was reached, not Unity behavior.
    public void DoGoopEffect(GameActor actor, IntVector2 point) { if (goopDefinition.Harmful) actor.Damage++; }
    public void DoTimelessGoopEffect(GameActor actor, IntVector2 point) { if (goopDefinition.Harmful) actor.Status++; }
    public bool ProcessGameActor(GameActor actor) { actor.Contacts++; return true; }
}
namespace HarmonyLib
{
    public sealed class HarmonyMethod
    {
        public readonly MethodInfo method;
        public HarmonyMethod(MethodInfo method) { this.method = method; }
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name, Type[] types = null)
        { return types == null ? type.GetMethod(name) : type.GetMethod(name, types); }
    }
    public sealed class Harmony
    {
        public readonly Dictionary<string, HarmonyMethod> Prefixes = new Dictionary<string, HarmonyMethod>();
        public void Patch(MethodBase method, HarmonyMethod prefix = null, HarmonyMethod postfix = null,
            HarmonyMethod transpiler = null)
        {
            if (prefix != null && prefix.method == null) throw new Exception("Unresolved prefix");
            Prefixes[method.Name] = prefix;
        }
        public bool Invoke(DeadlyDeadlyGoopManager manager, string name, GameActor actor)
        {
            HarmonyMethod prefix;
            bool run = true;
            bool result = false;
            if (Prefixes.TryGetValue(name, out prefix) && prefix != null)
            {
                ParameterInfo[] parameters = prefix.method.GetParameters();
                object[] arguments = new object[parameters.Length];
                for (int i = 0; i < parameters.Length; i++)
                    arguments[i] = parameters[i].Name == "__result" ? (object)false
                        : parameters[i].Name == "__instance" ? (object)manager : actor;
                run = (bool)prefix.method.Invoke(null, arguments);
                for (int i = 0; i < parameters.Length; i++)
                    if (parameters[i].Name == "__result") result = (bool)arguments[i];
            }
            if (run)
            {
                MethodInfo method = typeof(DeadlyDeadlyGoopManager).GetMethod(name);
                object value = method.Invoke(manager, name == "ProcessGameActor"
                    ? new object[] { actor } : new object[] { actor, new IntVector2() });
                if (value is bool) result = (bool)value;
            }
            return name == "ProcessGameActor" ? result : run;
        }
    }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, hosting, goopNativeInstalling, applyingNetworkGoop;
        private int mySlot = 1;
        private const int MaxPeers = 3;
        private long goopNativeEffectsDuringInstall, goopNativeIgnitions, goopNativeIgnitionsDuringInstall;
        private void ProbeGoopNativeAdapter() { }
        private void LogBoth(string value) { }
        public static void GoopCirclePostfix() { }
        public static void GoopRingPostfix() { }
        public static void GoopLinePostfix() { }
        public static void GoopRectPostfix() { }
        public static void GoopRemoveCirclePostfix() { }
        public static void GoopTransformPostfix() { }
        public static void GoopTransformLinePostfix() { }
        private static int checks, failures;
        private static void Check(bool value, string name)
        { checks++; if (!value) failures++; Console.WriteLine((value ? "PASS " : "FAIL ") + name); }
        private static bool Reached(Harmony hooks, DeadlyDeadlyGoopManager manager, string entry, GameActor actor)
        { return hooks.Invoke(manager, entry, actor); }
        public static int Main()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            Instance = p;
            Harmony hooks = new Harmony();
            p.InstallGoopHooks(hooks);
            DeadlyDeadlyGoopManager manager = new DeadlyDeadlyGoopManager();
            PlayerController local = new PlayerController();
            GameManager.Instance = new GameManager { PrimaryPlayer = local };
            foreach (string entry in new[] { "DoGoopEffect", "DoTimelessGoopEffect", "ProcessGameActor" })
            {
                AIActor enemy = new AIActor();
                Check(!Reached(hooks, manager, entry, enemy) && enemy.Damage == 0
                    && enemy.Status == 0 && enemy.Contacts == 0, entry + "-client-enemy-no-native-side-effect");
                manager.goopDefinition.Harmful = false;
                Check(!Reached(hooks, manager, entry, enemy), entry + "-harmless-client-enemy-still-no-authority");
                manager.goopDefinition.Harmful = true;
                Check(Reached(hooks, manager, entry, local), entry + "-existing-local-victim-exception");
                Check(!Reached(hooks, manager, entry, new PlayerController()), entry + "-nonowned-player-rejected");
                p.hosting = true;
                Check(Reached(hooks, manager, entry, enemy), entry + "-host-native-authority");
                p.goopNativeInstalling = true;
                Check(!Reached(hooks, manager, entry, enemy), entry + "-host-install-is-not-gameplay");
                p.hosting = false;
                Check(!Reached(hooks, manager, entry, local), entry + "-client-install-is-not-gameplay");
                p.goopNativeInstalling = false;
                p.applyingNetworkGoop = true;
                Check(!Reached(hooks, manager, entry, local), entry + "-replay-is-not-gameplay");
                p.applyingNetworkGoop = false;
                GameManager.Instance.IsLoadingLevel = true;
                Check(!Reached(hooks, manager, entry, local), entry + "-loading-has-no-victim-authority");
                GameManager.Instance.IsLoadingLevel = false;
                p.mySlot = 0;
                Check(!Reached(hooks, manager, entry, local), entry + "-unbound-client-rejected");
                p.mySlot = 1;
                GameManager.Instance.PrimaryPlayer = new PlayerController();
                Check(!Reached(hooks, manager, entry, local), entry + "-old-pooled-owner-rejected");
                GameManager.Instance.PrimaryPlayer = local;
                p.sessionStarted = false;
                Check(Reached(hooks, manager, entry, enemy), entry + "-offline-exception");
                p.sessionStarted = true;
                Instance = null;
                Check(Reached(hooks, manager, entry, enemy), entry + "-no-plugin-exception");
                Instance = p;
            }
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures
                + " nativeUnityExecution=false harmonyStandInExecution=true");
            return failures == 0 ? 0 : 1;
        }
    }
}
