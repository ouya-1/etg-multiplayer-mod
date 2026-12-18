// etg-test-lab/offline/Gameplay/RealPlayMethodAllocSweep.cs  (#272 T2sweep, tests-only; ETGM_PROBE_METHOD_ALLOC=1, default OFF)
// 运行时枚举 + depth0 GC 净增桶。C4：枚举 >=3 波（开场 / 每次 BOSS 房入场 / 换层后），每波重扫并补装新类型。
// C5：期望清单两栏（half1 仅 PlayParticleSystemDuringBossIntro.Update 必须在场；half2 该类型不应在场；
//     tk2dBaseSprite.Update / AdditionalBraveLight 不入 Update 清单）。Projectile.Update 实测排除。
// 关闭时：不枚举、不 patch、不建桶、不打日志。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;

public sealed class RealPlayMethodAllocSweep
{
    internal static bool On;
    private const int MaxTypes = 40, MaxMethods = 120, MaxBuckets = 260;
    private static readonly List<string> bucketName = new List<string>(MaxBuckets);
    private static readonly List<long> bucketBytes = new List<long>(MaxBuckets);
    private static readonly List<long> bucketCalls = new List<long>(MaxBuckets);
    private static readonly Dictionary<MethodBase, int> index = new Dictionary<MethodBase, int>();
    private static readonly HashSet<Type> patchedTypes = new HashSet<Type>();
    private static Harmony harmony;
    private static int depth;
    private static long mark;
    private static long outerCalls, extraReads;
    private static int waveNo, lastFloor = -1;
    private static bool bossRoomSeen;
    private static int wavesDone;
    internal static int Installed, Failed, Skipped, Truncated, Candidates;
    private static float reportAt = -100f;
    private static int framesWindow;
    private static bool reportOn;

    internal static void Install()
    {
        bool methodOn = Environment.GetEnvironmentVariable("ETGM_PROBE_METHOD_ALLOC") == "1";
        bool coroOn = Environment.GetEnvironmentVariable("ETGM_PROBE_CORO_ALLOC") == "1";
        if (!methodOn && !coroOn) return;
        On = true; reportOn = methodOn;
        harmony = new Harmony("com.local.etg.realplay.methodalloc");
        Wave("open");
    }

    // 每帧由 probe 调用：换层与 BOSS 房入场各触发一次重扫（C4）
    internal static void Tick()
    {
        if (!On) return;
        framesWindow++;
        int floor = CurrentFloor();
        if (floor >= 0 && floor != lastFloor)
        {
            lastFloor = floor;
            Wave(wavesDone == 1 ? "floor-change" : "floor" + floor.ToString(CultureInfo.InvariantCulture));
        }
        if (!bossRoomSeen && BossRoomPresent())
        {
            bossRoomSeen = true;
            Wave("boss-room");
        }
        if (Time.unscaledTime - reportAt >= 2f) Report();
    }

    private static int CurrentFloor()
    {
        try { return GameManager.HasInstance ? GameManager.Instance.CurrentFloor : -1; }
        catch (Exception) { return -1; }
    }

    private static bool BossRoomPresent()
    {
        try
        {
            AIActor[] actors = UnityEngine.Object.FindObjectsOfType<AIActor>();
            for (int i = 0; i < actors.Length; i++)
            {
                AIActor a = actors[i];
                if (a == null || a.healthHaver == null) continue;
                if (a.healthHaver.IsBoss) return true;
            }
        }
        catch (Exception) { }
        return false;
    }

    private static void Wave(string reason)
    {
        waveNo++; wavesDone++;
        int before = Installed;
        List<Type> types = new List<Type>();
        try
        {
            AddFromActors(types);
            AddFromCameras(types);
            AddFromUi(types);
            AddFromPlayers(types);
        }
        catch (Exception) { }
        Candidates = types.Count;
        for (int i = 0; i < types.Count && Installed < MaxMethods; i++)
        {
            if (reportOn)
            {
                PatchIfPresent(types[i], "Update");
                PatchIfPresent(types[i], "LateUpdate");
                PatchIfPresent(types[i], "FixedUpdate");
            }
            if (RealPlayCoroAllocSweep.On) RealPlayCoroAllocSweep.PatchOwner(types[i]);
        }
        if (reportOn)
            RealPlayProbe.LogPublic("PROBE-METHOD-ALLOC wave=" + waveNo + " reason=" + reason
                + " candidates=" + Candidates + " types=" + patchedTypes.Count
                + " patched+" + (Installed - before) + " patched=" + Installed
                + " failed=" + Failed + " skipped=" + Skipped + " truncated=" + Truncated
                + " enumerator=" + (types.Count > 0 ? "ok" : "empty"));
    }

    private static void Add(List<Type> types, Component c)
    {
        if (c == null) return;
        Type t = c.GetType();
        if (t == typeof(RealPlayProbe) || t == typeof(FrameLedgerFirst) || t == typeof(FrameLedgerLast)) return;
        if (types.Contains(t)) return;
        if (types.Count >= MaxTypes) { Truncated++; return; }
        types.Add(t);
    }

    private static void AddFromActors(List<Type> types)
    {
        AIActor[] actors = UnityEngine.Object.FindObjectsOfType<AIActor>();
        for (int i = 0; i < actors.Length && types.Count < MaxTypes; i++)
        {
            AIActor a = actors[i];
            if (a == null || a.gameObject == null) continue;
            MonoBehaviour[] comps = a.gameObject.GetComponentsInChildren<MonoBehaviour>(true);
            for (int j = 0; j < comps.Length; j++) Add(types, comps[j]);
        }
    }

    private static void AddFromCameras(List<Type> types)
    {
        Camera[] cams = Camera.allCameras;
        for (int i = 0; i < cams.Length && types.Count < MaxTypes; i++)
        {
            if (cams[i] == null) continue;
            MonoBehaviour[] comps = cams[i].gameObject.GetComponents<MonoBehaviour>();
            for (int j = 0; j < comps.Length; j++) Add(types, comps[j]);
        }
    }

    private static void AddFromPlayers(List<Type> types)
    {
        try
        {
            if (!GameManager.HasInstance || GameManager.Instance.AllPlayers == null) return;
            PlayerController[] players = GameManager.Instance.AllPlayers;
            for (int i = 0; i < players.Length && types.Count < MaxTypes; i++)
            {
                if (players[i] == null) continue;
                MonoBehaviour[] comps = players[i].gameObject.GetComponentsInChildren<MonoBehaviour>(true);
                for (int j = 0; j < comps.Length && types.Count < MaxTypes; j++) Add(types, comps[j]);
            }
        }
        catch (Exception) { }
    }

    private static void AddFromUi(List<Type> types)
    {
        try
        {
            if (GameUIRoot.Instance != null && GameUIRoot.Instance.gameObject != null)
            {
                MonoBehaviour[] comps = GameUIRoot.Instance.gameObject.GetComponentsInChildren<MonoBehaviour>(true);
                for (int j = 0; j < comps.Length && types.Count < MaxTypes; j++) Add(types, comps[j]);
            }
        }
        catch (Exception) { }
        try
        {
            dfGUIManager[] managers = UnityEngine.Object.FindObjectsOfType<dfGUIManager>();
            for (int i = 0; i < managers.Length && types.Count < MaxTypes; i++)
            {
                if (managers[i] == null) continue;
                MonoBehaviour[] comps = managers[i].gameObject.GetComponentsInChildren<MonoBehaviour>(true);
                for (int j = 0; j < comps.Length && types.Count < MaxTypes; j++) Add(types, comps[j]);
            }
        }
        catch (Exception) { }
    }

    private static void PatchIfPresent(Type type, string name)
    {
        if (type == null || Installed >= MaxMethods) { if (Installed >= MaxMethods) Truncated++; return; }
        MethodInfo m = null;
        try { m = type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null); }
        catch (Exception) { Failed++; return; }
        if (m == null || m.ReturnType != typeof(void) || m.IsAbstract) { Skipped++; return; }
        if (index.ContainsKey(m)) { Skipped++; return; }
        try
        {
            harmony.Patch(m,
                prefix: new HarmonyMethod(typeof(RealPlayMethodAllocSweep).GetMethod("Prefix", BindingFlags.Static | BindingFlags.NonPublic)),
                postfix: new HarmonyMethod(typeof(RealPlayMethodAllocSweep).GetMethod("Postfix", BindingFlags.Static | BindingFlags.NonPublic)));
            int slot = bucketName.Count;
            bucketName.Add(type.Name + "." + name);
            bucketBytes.Add(0L); bucketCalls.Add(0L);
            index[m] = slot; patchedTypes.Add(type); Installed++;
        }
        catch (Exception) { Failed++; }
    }

    private static void Prefix()
    {
        if (!reportOn) return;
        if (depth == 0) { mark = GC.GetTotalMemory(false); extraReads += 2; }
        depth++; outerCalls++;
    }

    private static void Postfix(MethodBase __originalMethod)
    {
        if (!reportOn) return;
        depth--;
        if (depth != 0) return;
        int slot;
        if (!index.TryGetValue(__originalMethod, out slot) || slot < 0 || slot >= bucketName.Count) return;
        long delta = GC.GetTotalMemory(false) - mark;
        if (delta > 0L) bucketBytes[slot] += delta;
        bucketCalls[slot]++;
    }

    private static void Report()
    {
        if (!reportOn) return;
        double f = framesWindow > 0 ? framesWindow : 1;
        long attributed = 0L;
        for (int i = 0; i < bucketBytes.Count; i++) attributed += bucketBytes[i];
        long postUpd = RealPlayFrameLedger.PostUpdWindowBytes();
        RealPlayProbe.LogPublic("PROBE-METHOD-ALLOC role=" + RealPlayProbe.RolePublic
            + " win=" + (Time.unscaledTime - reportAt).ToString("0.0", CultureInfo.InvariantCulture) + "s"
            + " patchedMethods=" + Installed + " types=" + patchedTypes.Count + " waves=" + wavesDone
            + " outerCalls/f=" + (outerCalls / f).ToString("0.0", CultureInfo.InvariantCulture)
            + " extraHeapReads/f=" + (extraReads / f).ToString("0.0", CultureInfo.InvariantCulture)
            + " estProbeUs/f=" + (extraReads / f * 12.0 / 1000.0).ToString("0.0", CultureInfo.InvariantCulture)
            + " estDispatchMs/f=" + (outerCalls / f * 300.0 / 1000000.0).ToString("0.00", CultureInfo.InvariantCulture)
            + " attributedMB/f=" + (attributed / 1048576.0 / f).ToString("0.000", CultureInfo.InvariantCulture)
            + " unattributedMB/f=" + ((postUpd - attributed) / 1048576.0 / f).ToString("0.000", CultureInfo.InvariantCulture)
            + " top=" + Top());
        RealPlayFrameLedger.NoteT2Bytes(attributed);
        reportAt = Time.unscaledTime; framesWindow = 0;
        outerCalls = 0; extraReads = 0;
        for (int i = 0; i < bucketBytes.Count; i++) { bucketBytes[i] = 0L; bucketCalls[i] = 0L; }
    }

    private static string Top()
    {
        StringBuilder sb = new StringBuilder(300);
        bool[] used = new bool[bucketBytes.Count];
        for (int n = 0; n < 8; n++)
        {
            int best = -1;
            for (int i = 0; i < bucketBytes.Count; i++)
            {
                if (used[i] || bucketCalls[i] == 0L) continue;
                if (best < 0 || bucketBytes[i] > bucketBytes[best]) best = i;
            }
            if (best < 0) break;
            used[best] = true;
            if (n > 0) sb.Append(',');
            sb.Append(bucketName[best]).Append(':').Append((bucketBytes[best] / 1048576.0).ToString("0.000", CultureInfo.InvariantCulture)).Append("MB");
        }
        if (sb.Length == 0) sb.Append("none");
        return sb.ToString();
    }

    // C5 期望清单两栏（回执用；由 probe 在收尾时调用）
    internal static string ExpectedListReport()
    {
        if (!On) return "";
        StringBuilder sb = new StringBuilder(400);
        sb.Append("EXPECT mustHalf1=").Append(Has("PlayParticleSystemDuringBossIntro", "Update"));
        sb.Append(" mustAlways=").Append(Has("RealPlayProbe", "LateUpdate"))
          .Append('/').Append(Has("dfControl", "Update")).Append('/').Append(Has("dfGUIManager", "LateUpdate"))
          .Append('/').Append(Has("PhysicsEngine", "LateUpdate"));
        sb.Append(" notExpected=").Append(Has("AIActor", "Update")).Append('/').Append(Has("BehaviorSpeculator", "Update"))
          .Append('/').Append(Has("AIBulletBank", "Update")).Append('/').Append(Has("HealthHaver", "Update"))
          .Append('/').Append(Has("tk2dSpriteAnimator", "LateUpdate"));
        return sb.ToString();
    }

    private static int Has(string typeName, string method)
    {
        string key = typeName + "." + method;
        for (int i = 0; i < bucketName.Count; i++) if (bucketName[i] == key) return 1;
        return 0;
    }
}
