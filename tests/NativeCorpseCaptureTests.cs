using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2 { }
    public struct Vector3 { }
    public struct Quaternion { }
    public static class Time { public static float unscaledTime; }
    public class GameObject
    {
        private static int next;
        private readonly int id = ++next;
        public readonly Dictionary<Type, object> components = new Dictionary<Type, object>();
        public bool failRead;
        public int GetInstanceID() { return id; }
        public T GetComponent<T>() where T : class
        {
            if (failRead) throw new InvalidOperationException("simulated component read");
            object value;
            return components.TryGetValue(typeof(T), out value) ? (T)value : null;
        }
    }
}
namespace HarmonyLib
{
    public sealed class HarmonyMethod { public HarmonyMethod(Type t, string method) { } }
    public static class AccessTools
    {
        public static object Method(Type t, string name, Type[] args) { return new object(); }
    }
    public sealed class Harmony
    {
        public int patches;
        public void Patch(object method, HarmonyMethod prefix = null, HarmonyMethod postfix = null,
            HarmonyMethod finalizer = null) { patches++; }
    }
}
public class CompanionController { }
public class GatlingGullOutroDoer { }
public class DebrisObject { }
public class SpawnManager { }
public static class BraveTime { public static float ScaledTimeSinceStartup; }
public class AIActor : GameObject
{
    public GameObject CorpseObject = new GameObject();
    public object CompanionOwner;
}
public static class StaticReferenceManager
{
    public static readonly List<GameObject> AllCorpses = new List<GameObject>();
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient, hosting = true, sessionStarted = true, canCreate = true;
        private int hostFloorCounter = 2;
        private sealed class EnemyState { public AIActor actor; public int floor = 2; }
        private sealed class CorpseClaim { public ushort entityId; public Vector2 at; public float expireAt; }
        private const float CorpseClaimSeconds = 8f;
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<int, ushort> corpseEntityByInstance = new Dictionary<int, ushort>();
        private readonly Dictionary<int, GameObject> corpseBoundObjects = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, GameObject> corpseObjectByEntity = new Dictionary<int, GameObject>();
        private readonly List<CorpseClaim> corpseClaims = new List<CorpseClaim>();
        private long corpseClaimsBound;
        private readonly List<string> logs = new List<string>();
        private bool CanCreateEnemyDummies() { return canCreate; }
        private bool RegisterGullOutroSource(int id, GameObject corpse) { return corpse.GetComponent<GatlingGullOutroDoer>() != null; }
        private void LogBoth(string s) { logs.Add(s); }
        private static int checks, failures;
        private static void Check(bool ok, string label)
        {
            checks++;
            if (!ok) { failures++; Console.WriteLine("FAIL " + label); }
        }
        private static EtgMultiplayerPlugin Fresh()
        {
            StaticReferenceManager.AllCorpses.Clear();
            nativeCorpseScope = null;
            Time.unscaledTime = 0;
            BraveTime.ScaledTimeSinceStartup = 0;
            Instance = new EtgMultiplayerPlugin();
            HarmonyLib.Harmony harmony = new HarmonyLib.Harmony();
            Instance.InstallNativeCorpseHooks(harmony);
            Check(harmony.patches == 2, "both native hooks installed");
            return Instance;
        }
        private AIActor Add(int id)
        {
            AIActor actor = new AIActor();
            enemyStates[id] = new EnemyState { actor = actor };
            return actor;
        }
        private static GameObject Spawn(AIActor actor, bool registered)
        {
            GameObject corpse = new GameObject();
            NativeCorpseSpawnPostfix(actor.CorpseObject, corpse);
            if (registered) StaticReferenceManager.AllCorpses.Add(corpse);
            return corpse;
        }
        private static GameObject Death(AIActor actor, bool registered, Exception error)
        {
            NativeCorpseScope state;
            NativeCorpseDeathPrefix(actor, out state);
            GameObject corpse = Spawn(actor, registered);
            Check(ReferenceEquals(NativeCorpseDeathFinalizer(error, state), error),
                "native exception identity preserved");
            return corpse;
        }

        private static void Binding()
        {
            foreach (int first in new[] { 0, 65535 })
            {
                int next = first;
                ushort id;
                Check(EntityIdAllocator.TryAllocate(ref next, out id) && id == first, "allocator boundary is a live identity");
                EtgMultiplayerPlugin edge = Fresh();
                AIActor edgeActor = edge.Add(id);
                Death(edgeActor, true, null);
                Check(edge.corpseObjectByEntity.ContainsKey(id), "allocated boundary corpse binds immediately");
                edge = Fresh(); edgeActor = edge.Add(id);
                edge.NoteCorpseClaim(id, new Vector2()); edge.enemyStates.Clear();
                Time.unscaledTime = 12f;
                BraveTime.ScaledTimeSinceStartup = 12f;
                Death(edgeActor, true, null);
                Check(edge.corpseObjectByEntity.ContainsKey(id), "allocated boundary corpse binds after retirement");
            }
            EtgMultiplayerPlugin p = Fresh();
            AIActor actor = p.Add(12);
            GameObject corpse = Death(actor, true, null);
            Check(p.corpseObjectByEntity.ContainsKey(12), "registered non-debris corpse bound");
            Check(p.corpseEntityByInstance.ContainsKey(corpse.GetInstanceID())
                && p.corpseBoundObjects.ContainsKey(corpse.GetInstanceID()), "all authoritative maps bound");
            p.NoteCorpseClaim(12, new Vector2());
            Check(p.corpseClaims.Count == 0 && p.nativeCorpseOwners.Count == 0, "early binding prevents later proximity claim");
            Death(actor, true, null);
            Check(p.corpseClaimsBound == 1 && ReferenceEquals(p.corpseObjectByEntity[12], corpse),
                "duplicate entity cannot rebind");

            p = Fresh(); actor = p.Add(21);
            p.NoteCorpseClaim(21, new Vector2());
            p.enemyStates.Remove(21);
            Time.unscaledTime = 12f;
            BraveTime.ScaledTimeSinceStartup = 12f;
            Death(actor, true, null);
            Check(p.corpseObjectByEntity.ContainsKey(21), "delayed native death survives enemy removal and eight seconds");
            Check(p.corpseClaims.Count == 0 && p.nativeCorpseOwners.Count == 0,
                "exact binding consumes claim and retained owner");

            p = Fresh(); actor = p.Add(22);
            p.NoteCorpseClaim(22, new Vector2()); p.enemyStates.Clear();
            Time.unscaledTime = 46f;
            BraveTime.ScaledTimeSinceStartup = 46f;
            Death(actor, true, null);
            Check(p.corpseClaimsBound == 0, "expired retained owner cannot bind");
            p.PruneNativeCorpseOwners();
            Check(p.nativeCorpseOwners.Count == 0, "expired owner released");

            p = Fresh(); actor = p.Add(23);
            p.NoteCorpseClaim(23, new Vector2()); p.enemyStates.Clear();
            actor.CompanionOwner = new object();
            Death(actor, true, null);
            Check(p.corpseClaimsBound == 0, "late companion cannot reuse retained enemy owner");

            p = Fresh();
            for (int i = 1; i <= 257; i++) { p.Add(i); p.NoteCorpseClaim((ushort)i, new Vector2()); }
            Check(p.nativeCorpseOwners.Count == 256, "retained owners bounded");
            p.ResetNativeCorpseCapture();
            Check(p.nativeCorpseOwners.Count == 0, "reset drops retained owners");
        }

        private static void Guards()
        {
            for (int i = 0; i < 8; i++)
            {
                EtgMultiplayerPlugin p = Fresh(); AIActor actor = p.Add(7);
                if (i == 0) p.IsClient = true;
                if (i == 1) p.hosting = false;
                if (i == 2) p.sessionStarted = false;
                if (i == 3) p.canCreate = false;
                if (i == 4) p.enemyStates[7].floor = 1;
                if (i == 5) actor.CompanionOwner = new object();
                if (i == 6) actor.components[typeof(CompanionController)] = new CompanionController();
                if (i == 7) p.nativeCorpseHooksInstalled = false;
                Death(actor, true, null);
                Check(p.corpseClaimsBound == 0, "admission guard " + i);
            }
            EtgMultiplayerPlugin q = Fresh();
            Death(new AIActor(), true, null);
            Check(q.corpseClaimsBound == 0, "untracked native actor cannot claim");
            for (int i = 0; i < 9; i++)
            {
                EtgMultiplayerPlugin p = Fresh(); AIActor actor = p.Add(8);
                NativeCorpseScope state; NativeCorpseDeathPrefix(actor, out state);
                if (i == 0) p.IsClient = true;
                if (i == 1) p.hosting = false;
                if (i == 2) p.sessionStarted = false;
                if (i == 3) p.canCreate = false;
                if (i == 4) p.hostFloorCounter++;
                if (i == 5) p.ResetNativeCorpseCapture();
                if (i == 6) Time.unscaledTime = BraveTime.ScaledTimeSinceStartup = 46f;
                if (i == 7) p.nativeCorpseHooksInstalled = false;
                Spawn(actor, true);
                if (i == 8) p.hostFloorCounter++;
                NativeCorpseDeathFinalizer(null, state);
                Check(p.corpseClaimsBound == 0, "in-flight guard " + i);
                Check(nativeCorpseScope == null, "guarded scope restored");
            }
        }

        private static void ProvenanceAndExceptions()
        {
            EtgMultiplayerPlugin p = Fresh(); AIActor a = p.Add(1);
            Death(a, false, null);
            Check(p.corpseClaimsBound == 0, "unregistered spawn cannot bind");
            Death(a, true, new InvalidOperationException("native failure"));
            Check(p.corpseClaimsBound == 0 && nativeCorpseScope == null, "native exception cannot bind");

            NativeCorpseScope state; NativeCorpseDeathPrefix(a, out state);
            GameObject wrong = new GameObject();
            NativeCorpseSpawnPostfix(new GameObject(), wrong);
            StaticReferenceManager.AllCorpses.Add(wrong);
            NativeCorpseDeathFinalizer(null, state);
            Check(p.corpseClaimsBound == 0, "foreign prefab cannot claim");

            NativeCorpseDeathPrefix(a, out state);
            GameObject first = Spawn(a, true);
            Spawn(a, true);
            NativeCorpseDeathFinalizer(null, state);
            Check(p.corpseClaimsBound == 1 && ReferenceEquals(p.corpseObjectByEntity[1], first),
                "one exact spawn per native call");

            p = Fresh(); a = p.Add(1);
            AIActor b = p.Add(2);
            NativeCorpseScope outer, inner;
            NativeCorpseDeathPrefix(a, out outer);
            NativeCorpseDeathPrefix(b, out inner);
            GameObject bc = Spawn(b, true);
            NativeCorpseDeathFinalizer(null, inner);
            Check(ReferenceEquals(nativeCorpseScope, outer), "nested tracked scope restored");
            GameObject ac = Spawn(a, true);
            NativeCorpseDeathFinalizer(null, outer);
            Check(p.corpseObjectByEntity.ContainsKey(1) && p.corpseObjectByEntity.ContainsKey(2)
                && ReferenceEquals(p.corpseObjectByEntity[1], ac) && ReferenceEquals(p.corpseObjectByEntity[2], bc),
                "nested deaths keep exact owners");

            p = Fresh(); a = p.Add(1);
            NativeCorpseDeathPrefix(a, out outer);
            AIActor unrelated = new AIActor { CorpseObject = a.CorpseObject };
            NativeCorpseDeathPrefix(unrelated, out inner);
            Spawn(unrelated, true);
            NativeCorpseDeathFinalizer(null, inner);
            NativeCorpseDeathFinalizer(null, outer);
            Check(p.corpseClaimsBound == 0, "unrelated nested death cannot inherit outer ownership");

            p = Fresh(); a = p.Add(1);
            NativeCorpseDeathPrefix(a, out outer);
            AIActor throwing = new AIActor { failRead = true };
            NativeCorpseDeathPrefix(throwing, out inner);
            Check(nativeCorpseScope == null, "observation exception clears nested scope");
            NativeCorpseDeathFinalizer(null, inner);
            Check(ReferenceEquals(nativeCorpseScope, outer), "observation exception restores outer scope");
            Spawn(a, true);
            NativeCorpseDeathFinalizer(null, outer);
            Check(p.corpseClaimsBound == 1, "outer native death survives observer failure");
            for (int i = 0; i < 20; i++)
            {
                NativeCorpseDeathPrefix(throwing, out inner);
                NativeCorpseDeathFinalizer(null, inner);
            }
            Check(p.logs.FindAll(s => s.StartsWith("Native corpse observation failed:")).Count == 8,
                "observation errors bounded");
        }

        private static void DelayedGunNutCorpse()
        {
            foreach (float gameOrigin in new[] { 0f, 1700f })
            {
                EtgMultiplayerPlugin plugin = Fresh();
                Time.unscaledTime = 5000f;
                BraveTime.ScaledTimeSinceStartup = gameOrigin;
                AIActor actor = plugin.Add(31);
                plugin.NoteCorpseClaim(31, new Vector2());
                plugin.enemyStates.Remove(31);
                Time.unscaledTime += 46f;
                BraveTime.ScaledTimeSinceStartup += .46f;
                plugin.PruneNativeCorpseOwners();
                Check(plugin.nativeCorpseOwners.Count == 1,
                    "GunNut slow death retains exact owner before seven-frame clip completes " + gameOrigin);
                Time.unscaledTime += 120f;
                plugin.PruneNativeCorpseOwners();
                Check(plugin.nativeCorpseOwners.Count == 1,
                    "pause during GunNut death retains exact owner " + gameOrigin);
                Time.unscaledTime += 24f;
                BraveTime.ScaledTimeSinceStartup = gameOrigin + .7f;
                GameObject corpse = Death(actor, true, null);
                GameObject bound;
                Check(plugin.corpseObjectByEntity.TryGetValue(31, out bound) && ReferenceEquals(bound, corpse),
                    "GunNut resumed native terminal binds its exact corpse after seventy active wall seconds " + gameOrigin);
                Check(plugin.nativeCorpseOwners.Count == 0 && plugin.corpseClaims.Count == 0,
                    "delayed native terminal consumes owner and obsolete fallback claim " + gameOrigin);
            }

            EtgMultiplayerPlugin expiry = Fresh();
            Time.unscaledTime = 5000f;
            BraveTime.ScaledTimeSinceStartup = 100f;
            AIActor expiring = expiry.Add(32);
            expiry.NoteCorpseClaim(32, new Vector2());
            expiry.enemyStates.Clear();
            BraveTime.ScaledTimeSinceStartup = 145f;
            expiry.PruneNativeCorpseOwners();
            Check(expiry.nativeCorpseOwners.Count == 1, "exact forty-five game second boundary retained");
            BraveTime.ScaledTimeSinceStartup += .01f;
            expiry.PruneNativeCorpseOwners();
            Death(expiring, true, null);
            Check(expiry.nativeCorpseOwners.Count == 0 && expiry.corpseClaimsBound == 0,
                "game-time expiry retires owner even without wall-time advancement");

            EtgMultiplayerPlugin reset = Fresh();
            AIActor resetting = reset.Add(33);
            reset.NoteCorpseClaim(33, new Vector2());
            reset.enemyStates.Clear();
            Time.unscaledTime = 120f;
            reset.ResetNativeCorpseCapture();
            Death(resetting, true, null);
            Check(reset.nativeCorpseOwners.Count == 0 && reset.corpseClaimsBound == 0,
                "clear during pause still retires delayed ownership");
        }

        public static int Main()
        {
            Binding(); Guards(); ProvenanceAndExceptions();
            DelayedGunNutCorpse();
            Console.WriteLine("Native corpse capture: " + checks + " checks, " + failures + " failures.");
            return failures == 0 ? 0 : 1;
        }
    }
}
