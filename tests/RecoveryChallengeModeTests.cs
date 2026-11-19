using System;
using System.Collections.Generic;
using System.Reflection;

namespace UnityEngine.SceneManagement
{
    public struct Scene { }
    public enum LoadSceneMode { Single, Additive }
    public static class SceneManager
    {
        public static event Action<Scene, LoadSceneMode> sceneLoaded;
        public static void Load(LoadSceneMode mode) { sceneLoaded(new Scene(), mode); }
    }
}

namespace HarmonyLib
{
    public sealed class HarmonyMethod
    {
        public readonly MethodInfo Method;
        public HarmonyMethod(Type type, string name)
        {
            Method = type.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
        }
    }
    public static class AccessTools
    {
        public static MethodInfo PropertySetter(Type type, string name) { return type.GetProperty(name).GetSetMethod(); }
        public static MethodInfo Method(Type type, string name) { return type.GetMethod(name); }
    }
    public sealed class Harmony
    {
        public readonly Dictionary<string, HarmonyMethod> Prefixes = new Dictionary<string, HarmonyMethod>();
        public readonly Dictionary<string, HarmonyMethod> Postfixes = new Dictionary<string, HarmonyMethod>();
        public readonly Dictionary<string, HarmonyMethod> Finalizers = new Dictionary<string, HarmonyMethod>();
        public void Patch(MethodInfo target, HarmonyMethod prefix = null, HarmonyMethod postfix = null, HarmonyMethod finalizer = null)
        {
            if (prefix != null) Prefixes.Add(target.Name, prefix);
            if (postfix != null) Postfixes.Add(target.Name, postfix);
            if (finalizer != null) Finalizers.Add(target.Name, finalizer);
        }
    }
}

public enum ChallengeModeType { None, ChallengeMode, ChallengeMegaMode, GunslingKingTemporary }

public static class ChallengeManager
{
    public static ChallengeModeType mode;
    public static int reads;
    public static bool fail;
    public static ChallengeModeType ChallengeModeType
    {
        get
        {
            reads++;
            if (fail) throw new InvalidOperationException("native-getter");
            return mode;
        }
        set { mode = value; }
    }
    public static void Start() { }
    public static void OnDestroy() { }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int checks, failures;

        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
        }

        public static int Main()
        {
            InvalidateRecoveryChallengeMode();
            Check(CaptureRecoveryChallengeMode() == 0, "first absence reads native None");
            Check(CaptureRecoveryChallengeMode() == 0 && ChallengeManager.reads == 1, "repeated absence skips getter");
            foreach (ChallengeModeType mode in new[] { ChallengeModeType.ChallengeMode, ChallengeModeType.ChallengeMegaMode,
                ChallengeModeType.GunslingKingTemporary })
            {
                RecoveryChallengeChangeBegin();
                ChallengeManager.mode = mode;
                Check(CaptureRecoveryChallengeMode() == (int)mode, "setter preStart mode " + mode);
                RecoveryChallengeChangeFinished(null);
                int before = ChallengeManager.reads;
                Check(CaptureRecoveryChallengeMode() == (int)mode, "native mode after setter " + mode);
                Check(CaptureRecoveryChallengeMode() == (int)mode && ChallengeManager.reads == before + 2,
                    "positive modes remain native " + mode);
            }
            RecoveryChallengeChangeBegin();
            ChallengeManager.mode = ChallengeModeType.None;
            Check(CaptureRecoveryChallengeMode() == 0, "absence during mutation");
            ChallengeManager.mode = ChallengeModeType.GunslingKingTemporary;
            Check(CaptureRecoveryChallengeMode() == 3, "second callback sees creation before setter finishes");
            RecoveryChallengeChangeBegin();
            Check(recoveryChallengeChangeDepth == 2, "nested setter depth");
            RecoveryChallengeChangeFinished(null);
            Check(CaptureRecoveryChallengeMode() == 3 && recoveryChallengeChangeDepth == 1, "outer mutation remains open");
            RecoveryChallengeChangeFinished(null);
            foreach (string boundary in new[] { "native Start", "OnDestroy", "QuickRestart", "scene load" })
            {
                ChallengeManager.mode = ChallengeModeType.None;
                InvalidateRecoveryChallengeMode();
                Check(CaptureRecoveryChallengeMode() == 0, "absent after " + boundary);
                ChallengeManager.mode = ChallengeModeType.ChallengeMegaMode;
                InvalidateRecoveryChallengeMode();
                Check(CaptureRecoveryChallengeMode() == 2, "refresh at " + boundary);
            }
            RecoveryChallengeChangeBegin();
            Exception error = new InvalidOperationException("setter");
            Check(ReferenceEquals(RecoveryChallengeChangeFinished(error), error), "setter exception preserved");
            Check(recoveryChallengeChangeDepth == 0 && !recoveryChallengeNoneKnown, "failed setter invalidates");
            ChallengeManager.fail = true;
            bool threw = false;
            try { CaptureRecoveryChallengeMode(); } catch (InvalidOperationException) { threw = true; }
            Check(threw && !recoveryChallengeNoneKnown, "native getter exception does not become None");
            ChallengeManager.fail = false;
            ChallengeManager.mode = ChallengeModeType.None;
            Check(CaptureRecoveryChallengeMode() == 0, "retry reads native after getter failure");
            HarmonyLib.Harmony harmony = new HarmonyLib.Harmony();
            InstallRecoveryChallengeHooks(harmony);
            Check(harmony.Prefixes.Count == 2 && harmony.Postfixes.Count == 1 && harmony.Finalizers.Count == 1,
                "actual installer registers setter Start and OnDestroy hooks");
            CaptureRecoveryChallengeMode();
            harmony.Prefixes["set_ChallengeModeType"].Method.Invoke(null, null);
            ChallengeManager.ChallengeModeType = ChallengeModeType.GunslingKingTemporary;
            Check(CaptureRecoveryChallengeMode() == 3 && recoveryChallengeChangeDepth == 1, "installed setter prefix exposes temporary mode");
            harmony.Finalizers["set_ChallengeModeType"].Method.Invoke(null, new object[] { null });
            Check(recoveryChallengeChangeDepth == 0 && !recoveryChallengeNoneKnown, "installed setter finalizer releases cache mutation");
            foreach (string callback in new[] { "Start", "OnDestroy" })
            {
                ChallengeManager.mode = ChallengeModeType.None;
                InvalidateRecoveryChallengeMode();
                CaptureRecoveryChallengeMode();
                ChallengeManager.mode = ChallengeModeType.ChallengeMegaMode;
                HarmonyLib.HarmonyMethod hook = callback == "Start" ? harmony.Prefixes[callback] : harmony.Postfixes[callback];
                hook.Method.Invoke(null, null);
                Check(CaptureRecoveryChallengeMode() == 2, "installed lifecycle hook refreshes " + callback);
            }
            foreach (UnityEngine.SceneManagement.LoadSceneMode loadMode in new[] {
                UnityEngine.SceneManagement.LoadSceneMode.Single, UnityEngine.SceneManagement.LoadSceneMode.Additive })
            {
                ChallengeManager.mode = ChallengeModeType.None;
                InvalidateRecoveryChallengeMode();
                CaptureRecoveryChallengeMode();
                ChallengeManager.mode = ChallengeModeType.ChallengeMode;
                UnityEngine.SceneManagement.SceneManager.Load(loadMode);
                Check(CaptureRecoveryChallengeMode() == 1, "installed scene callback refreshes same-floor root " + loadMode);
            }
            Console.WriteLine("checks=" + checks + " failures=" + failures);
            return failures;
        }
    }
}
