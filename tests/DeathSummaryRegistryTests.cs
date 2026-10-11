using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static readonly List<AmmonomiconDeathPageController> scene = new List<AmmonomiconDeathPageController>();
        public static int scans;
        public static T[] FindObjectsOfType<T>() where T : Object
        {
            scans++;
            List<T> result = new List<T>();
            foreach (AmmonomiconDeathPageController p in scene)
                if (p != null && p.gameObject.activeInHierarchy && p is T) result.Add(p as T);
            return result.ToArray();
        }
        public static bool operator ==(Object a, Object b)
        {
            bool an = ReferenceEquals(a, null) || a.destroyed, bn = ReferenceEquals(b, null) || b.destroyed;
            return an || bn ? an == bn : ReferenceEquals(a, b);
        }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public sealed class GameObject { public bool activeInHierarchy = true; }
    public sealed class Transform : Object
    {
        public Transform root;
        public bool fail;
        public int enumerations;
        public readonly List<AmmonomiconDeathPageController> pages = new List<AmmonomiconDeathPageController>();
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Object
        {
            enumerations++;
            if (fail) throw new InvalidOperationException("root query");
            List<T> result = new List<T>();
            foreach (AmmonomiconDeathPageController page in pages)
                if (page != null && (includeInactive || page.gameObject.activeInHierarchy)) result.Add(page as T);
            return result.ToArray();
        }
    }
    public static class Time { public static float timeScale = 1f; }
}
namespace HarmonyLib
{
    public sealed class HarmonyMethod { public MethodInfo method; public HarmonyMethod(MethodInfo method) { this.method = method; } }
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name) { return type.GetMethod(name); }
    }
    public sealed class Harmony
    {
        public sealed class Entry { public MethodInfo native; public HarmonyMethod prefix, postfix, finalizer; }
        public readonly List<Entry> entries = new List<Entry>();
        public int failAt;
        public void Patch(MethodInfo native, HarmonyMethod prefix = null, HarmonyMethod postfix = null,
            HarmonyMethod finalizer = null)
        {
            if (entries.Count + 1 == failAt) throw new InvalidOperationException("patch");
            entries.Add(new Entry { native = native, prefix = prefix, postfix = postfix, finalizer = finalizer });
        }
    }
}
public sealed class AmmonomiconDeathPageController : UnityEngine.Object
{
    public bool isRightPage;
    public Transform transform;
    public GameObject gameObject = new GameObject();
    public void DoInitialize() { }
}
public sealed class AmmonomiconPageRenderer
{
    public void InitializeDeathPageRight() { }
    public void InitializeDeathPageLeft() { }
}
public sealed class GameManager
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public static GameManager Instance;
    public GameType CurrentGameType;
    private object m_secondaryPlayer;
    public object Secondary { get { return m_secondaryPlayer; } set { m_secondaryPlayer = value; } }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool hosting = true, IsClient;
        private AmmonomiconDeathPageController deathSummaryPage, deathSummaryLeftPage, deathSummaryRightPage;
        private bool deathSummaryBound, deathSummaryFoundLogged;
        private long deathSummaryRebuilds;
        private int deathSummaryScanCount, deathSummaryNotFoundLogs, deathSummaryPagesSeen, deathSummaryPagesSeenMax;
        private string deathSummaryBoundPage = "", deathSummaryReport = "";
        private GameManager.GameType deathSummarySavedGameType;
        private bool deathSummarySavedGameTypeSet, deathSummarySecondarySet;
        private static readonly FieldInfo NativeSecondaryPlayer = typeof(GameManager).GetField(
            "m_secondaryPlayer", BindingFlags.Instance | BindingFlags.NonPublic);
        private int writes, captured, capturesSeenAtApply, prepares;
        private readonly List<string> logs = new List<string>();
        private void LogBoth(string message) { logs.Add(message); }
        private void ApplyDeathSummary() { writes++; capturesSeenAtApply = captured; }
        private void CaptureDeathSummaryEquipment(AmmonomiconPageRenderer renderer) { captured++; }
        private void EnsureDeathSummarySecondPlayer()
        {
            prepares++;
            deathSummarySavedGameType = GameManager.Instance.CurrentGameType;
            deathSummarySavedGameTypeSet = true;
            GameManager.Instance.CurrentGameType = GameManager.GameType.COOP_2_PLAYER;
            GameManager.Instance.Secondary = new object();
            deathSummarySecondarySet = true;
        }
        private static int checks, failures;
        private static void Check(bool value, string name)
        { checks++; if (!value) { failures++; Console.WriteLine("FAIL " + name); } }
        private static EtgMultiplayerPlugin Fresh()
        {
            UnityEngine.Object.scene.Clear(); UnityEngine.Object.scans = 0;
            GameManager.Instance = new GameManager();
            Instance = new EtgMultiplayerPlugin();
            Instance.InstallDeathSummaryHooks(new Harmony());
            return Instance;
        }
        private static AmmonomiconDeathPageController Page(Transform root, bool right, bool active)
        {
            if (root == null) { root = new Transform(); root.root = root; }
            AmmonomiconDeathPageController p = new AmmonomiconDeathPageController
                { isRightPage = right, transform = new Transform { root = root } };
            p.gameObject.activeInHierarchy = active;
            root.pages.Add(p); UnityEngine.Object.scene.Add(p);
            return p;
        }
        public static int Main()
        {
            EtgMultiplayerPlugin p = Fresh();
            Harmony h = new Harmony(); p.InstallDeathSummaryHooks(h);
            Check(p.deathSummaryLifecycleHooked && h.entries.Count == 3, "three native lifecycle hooks");
            Check(h.entries[0].postfix.method.Name == "DeathSummaryPagePostfix"
                && h.entries[1].postfix.method.Name == "DeathSummaryLeftPagePostfix"
                && h.entries[2].postfix.method.Name == "DeathSummaryInitPostfix"
                && h.entries[2].finalizer.method.Name == "DeathSummaryInitFinalizer", "exact lifecycle handlers");
            for (int i = 0; i < 1000; i++) p.TickDeathSummary(0.01f);
            Check(UnityEngine.Object.scans == 1 && p.deathSummaryScanCount == 1, "one bootstrap not per-frame scan");
            Check(p.writes == 0 && p.deathSummaryKnownPages.Count == 0, "empty session no writes");

            AmmonomiconDeathPageController right = Page(null, true, true);
            AmmonomiconDeathPageController left = Page(right.transform.root, false, false);
            DeathSummaryInitPostfix(right);
            Check(p.writes == 0, "registration does not precede native equipment assembly");
            DeathSummaryPagePostfix(new AmmonomiconPageRenderer());
            Check(p.writes == 1 && p.capturesSeenAtApply == 1, "short-lived page applied after equipment capture");
            Check(p.deathSummaryLeftPage == left && p.deathSummaryRightPage == right, "inactive left and active right");
            right.gameObject.activeInHierarchy = false;
            p.TickDeathSummary(0f);
            Check(!p.deathSummaryBound && p.deathSummaryPage == null && p.deathSummaryLeftPage == null
                && p.deathSummaryRightPage == null, "hidden clears all bound references");
            Check(p.deathSummaryKnownPages.Count == 2, "hidden pages retained for reuse");
            right.gameObject.activeInHierarchy = true;
            p.TickDeathSummary(0f);
            Check(p.deathSummaryBound && p.deathSummaryLeftPage == left, "reuse without initialization");
            int enumerations = right.transform.root.enumerations;
            for (int i = 0; i < 500; i++) p.TickDeathSummary(0f);
            Check(UnityEngine.Object.scans == 1 && right.transform.root.enumerations == enumerations,
                "steady bound page has no global or subtree scan");
            DeathSummaryInitPostfix(right); DeathSummaryInitPostfix(left);
            Check(p.deathSummaryKnownPages.Count == 2, "duplicate initialization deduplicated");

            AmmonomiconDeathPageController otherRight = Page(null, true, true);
            DeathSummaryInitPostfix(otherRight); DeathSummaryLeftPagePostfix();
            Check(p.deathSummaryRightPage == otherRight && p.deathSummaryLeftPage == null, "different books never mixed");
            otherRight.destroyed = true; p.TickDeathSummary(0f);
            Check(p.deathSummaryRightPage == right && p.deathSummaryKnownPages.Count == 2, "destroyed pruned and active book retained");
            left.destroyed = true; right.destroyed = true; p.TickDeathSummary(0f);
            Check(p.deathSummaryKnownPages.Count == 0 && !p.deathSummaryBound, "all destroyed leaves no stale references");

            p = Fresh();
            left = Page(null, false, true);
            p.TickDeathSummary(0f);
            Check(p.deathSummaryLeftPage == left && p.writes == 1, "bootstrap discovers pre-hook left-only page");
            p.hosting = false;
            DeathSummaryInitPrefix();
            Check(p.prepares == 0 && GameManager.Instance.CurrentGameType == GameManager.GameType.SINGLE_PLAYER,
                "offline native initialization unchanged");
            p.TickDeathSummary(0f);
            Check(!p.deathSummaryDiscoverySeeded && p.deathSummaryKnownPages.Count == 0
                && p.deathSummaryLeftPage == null, "session end clears registry and seed");
            p.IsClient = true; p.TickDeathSummary(0f);
            Check(UnityEngine.Object.scans == 2 && p.deathSummaryLeftPage == left, "client new session bootstraps");
            DeathSummaryInitPrefix();
            Check(p.prepares == 1 && GameManager.Instance.Secondary != null, "network initialization temporary setup");
            Exception original = new InvalidOperationException("native init failure");
            Check(ReferenceEquals(original, DeathSummaryInitFinalizer(original)), "finalizer preserves native exception");
            Check(GameManager.Instance.CurrentGameType == GameManager.GameType.SINGLE_PLAYER
                && GameManager.Instance.Secondary == null && !p.deathSummarySavedGameTypeSet, "finalizer restores temporary native state");
            Check(DeathSummaryInitFinalizer(null) == null, "successful finalizer does not add exception");
            DeathSummaryInitPrefix(); DeathSummaryInitPostfix(left);
            Check(GameManager.Instance.CurrentGameType == GameManager.GameType.SINGLE_PLAYER
                && GameManager.Instance.Secondary == null, "postfix restores temporary native state");
            DeathSummaryInitPrefix(); p.IsClient = false; p.TickDeathSummary(0f);
            Check(GameManager.Instance.Secondary == null
                && GameManager.Instance.CurrentGameType == GameManager.GameType.SINGLE_PLAYER, "session end restores state");

            p = Fresh();
            p.InstallDeathSummaryHooks(new Harmony { failAt = 3 });
            p.TickDeathSummary(0f);
            left = Page(null, false, true); p.TickDeathSummary(0f);
            Check(!p.deathSummaryLifecycleHooked && UnityEngine.Object.scans == 2
                && p.deathSummaryLeftPage == left, "partial hook failure preserves legacy discovery");
            p = Fresh(); p.TickDeathSummary(0f);
            right = Page(null, true, true); right.transform.root.fail = true;
            DeathSummaryInitPostfix(right);
            Check(!p.deathSummaryLifecycleHooked, "registration failure enables fallback");
            right.transform.root.fail = false; p.TickDeathSummary(0f);
            Check(p.deathSummaryRightPage == right && UnityEngine.Object.scans == 2, "registration failure recovers by scan");
            int before = p.writes;
            left = Page(null, false, true); DeathSummaryInitPostfix(left); DeathSummaryLeftPagePostfix();
            Check(p.writes == before + 1 && p.deathSummaryLeftPage == left, "left renderer applies before next frame");
            Instance = null;
            DeathSummaryInitPrefix(); DeathSummaryInitPostfix(null); DeathSummaryPagePostfix(null);
            DeathSummaryLeftPagePostfix();
            Check(ReferenceEquals(original, DeathSummaryInitFinalizer(original)), "absent plugin hooks harmless");
            Console.WriteLine("DEATH-SUMMARY-REGISTRY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
