using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace UnityEngine
{
    public class Object
    {
        private static int next;
        private readonly int id = ++next;
        public int GetInstanceID() { return id; }
    }
    public struct Vector2 { public float x, y; public Vector2(float a, float b) { x = a; y = b; } }
    public struct Vector3 { public float x, y, z; public Vector3(float a, float b, float c) { x = a; y = b; z = c; } }
    public class GameObject : Object
    {
        public PickupObject pickup;
        public T GetComponent<T>() where T : class { return pickup as T; }
    }
}
public class PickupObject : UnityEngine.Object
{
    public int PickupObjectId;
    public UnityEngine.GameObject gameObject;
}
public class PlayerController : UnityEngine.Object { }
public class DebrisObject : UnityEngine.Object { public PickupObject pickup; }
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance = true;
    public bool IsLoadingLevel;
}
public class GunberMuncherController : UnityEngine.Object
{
    public UnityEngine.GameObject prefab;
    public PlayerController lastPlayer;
    public DebrisObject result;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public IEnumerator DoReward(PlayerController player)
    {
        yield return null;
        lastPlayer = player;
        result = LootEngine.SpawnItem(prefab, new UnityEngine.Vector3(1, 2, 3),
            new UnityEngine.Vector2(4, 5), 6, false, true, true);
        yield return null;
    }
}
public class WitchCauldronController : UnityEngine.Object
{
    public DebrisObject result;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public IEnumerator DelayedItemSpawn(UnityEngine.GameObject item, float delay)
    {
        yield return delay;
        result = LootEngine.SpawnItem(item, new UnityEngine.Vector3(7, 8, 9),
            new UnityEngine.Vector2(2, 3), 4, true, false, false);
    }
}
public static class LootEngine
{
    public static Action<UnityEngine.GameObject> afterClone;
    public static Action<PickupObject> duringDrop;
    public static Exception failure;
    public static int calls;
    public static bool argsMatch;
    public static UnityEngine.GameObject Prefab(int id)
    {
        UnityEngine.GameObject obj = new UnityEngine.GameObject();
        obj.pickup = new PickupObject { PickupObjectId = id, gameObject = obj };
        return obj;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static DebrisObject SpawnItem(UnityEngine.GameObject item, UnityEngine.Vector3 position,
        UnityEngine.Vector2 direction, float force, bool invalid, bool poof, bool disableHeightBoost)
    {
        if (failure != null) { Exception e = failure; failure = null; throw e; }
        UnityEngine.GameObject clone = Prefab(item.pickup.PickupObjectId == 999 ? 1000 : item.pickup.PickupObjectId);
        if (afterClone != null) afterClone(clone);
        return SpawnInternal(clone, position, direction, force, invalid, poof, false, disableHeightBoost);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static DebrisObject SpawnInternal(UnityEngine.GameObject item, UnityEngine.Vector3 position,
        UnityEngine.Vector2 direction, float force, bool invalid, bool poof, bool disablePostprocessing, bool disableHeightBoost)
    {
        calls++;
        argsMatch = position.x == 1 && position.y == 2 && position.z == 3 && direction.x == 4
            && direction.y == 5 && force == 6 && !invalid && poof && !disablePostprocessing && disableHeightBoost;
        if (duringDrop != null) duringDrop(item.pickup);
        return new DebrisObject { pickup = item.pickup };
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, IsClient = true;
        private uint sessionEpoch = 10;
        private int myFloor = 2, hostFloorCounter = 2, errors;
        private bool failLog;
        private bool failCompletion;
        private int completions;
        private NpcRewardOrigin completedOrigin;
        private DebrisObject completedDebris;
        private Exception completedFailure;
        partial void CompleteNpcContributionReward(NpcRewardOrigin origin, DebrisObject result, Exception failure)
        {
            completions++; completedOrigin = origin; completedDebris = result; completedFailure = failure;
            if (failCompletion) throw new InvalidOperationException("completion observer failure");
        }
        private readonly List<string> logs = new List<string>();
        private void LogBoth(string text) { if (failLog) throw new InvalidOperationException("log-fault"); logs.Add(text); }
        private void ReportNpcInteractionError(Exception error) { errors++; }
        private static int checks, failures;
        private static void Check(bool ok, string name)
        {
            checks++;
            Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
            if (!ok) failures++;
        }
        private bool Known(PickupObject pickup)
        {
            NpcRewardOrigin origin;
            return npcRewardOrigins.TryGetValue(pickup, out origin) && NpcRewardOriginCurrent(origin);
        }
        private NpcRewardOrigin OriginFor(PickupObject pickup)
        {
            NpcRewardOrigin origin;
            return npcRewardOrigins.TryGetValue(pickup, out origin) ? origin : new NpcRewardOrigin();
        }
        private static GunberMuncherController Muncher(int id)
        {
            return new GunberMuncherController { prefab = LootEngine.Prefab(id) };
        }
        private static void Advance(IEnumerator routine) { routine.MoveNext(); routine.MoveNext(); }
        private static DebrisObject Ordinary(int id)
        {
            return LootEngine.SpawnItem(LootEngine.Prefab(id), new UnityEngine.Vector3(),
                new UnityEngine.Vector2(), 1, true, false, false);
        }
        private static void Reject(Action action, string name)
        {
            bool rejected = false;
            try { action(); } catch (InvalidOperationException) { rejected = true; }
            Check(rejected, name);
        }
        public static int Main()
        {
            EtgMultiplayerPlugin p = Instance = new EtgMultiplayerPlugin();
            Harmony harmony = new Harmony("etgm.offline.npc-reward-origin");
            try
            {
                p.InstallNpcRewardOriginHooks(harmony);
                Check(p.npcRewardOriginReady && NpcRewardSites.Count == 2, "actual Harmony installed both iterator callsites");
                PlayerController player = new PlayerController();
                GunberMuncherController a = Muncher(478);
                IEnumerator routine = a.DoReward(player);
                int before = LootEngine.calls;
                routine.MoveNext();
                Check(LootEngine.calls == before && npcSpawnPending == null && npcSpawnFrame == null,
                    "yield suspension owns no global spawn scope");
                bool seenInside = false;
                LootEngine.duringDrop = pickup => seenInside = p.Known(pickup);
                routine.MoveNext();
                LootEngine.duringDrop = null;
                Check(seenInside && p.Known(a.result.pickup), "origin exists before synchronous drop observation");
                NpcRewardOrigin origin = p.OriginFor(a.result.pickup);
                Check(origin.owner == a && origin.player == player && origin.requestedId == 478
                    && origin.source == "GunberMuncherController.DoReward", "actual iterator owner player and prefab are retained");
                Check(LootEngine.argsMatch && LootEngine.calls == before + 1, "all native arguments and single invocation retained");
                Check(p.completions == 1 && ReferenceEquals(p.completedOrigin, origin)
                    && ReferenceEquals(p.completedDebris, a.result) && ReferenceEquals(origin.debris, a.result)
                    && p.completedFailure == null, "completion observes exact internal and external native return");
                Check(!p.Known(a.prefab.pickup) && npcSpawnFrame == null && npcSpawnPending == null,
                    "prefab is not the clone and successful calls unwind");
                npcSpawnFrame = null; npcSpawnPending = null;
                Check(!p.Known(Ordinary(478).pickup), "same-ID unrelated spawn is not a reward");

                DebrisObject nested = null;
                LootEngine.afterClone = clone => { LootEngine.afterClone = null; nested = Ordinary(600); };
                GunberMuncherController outer = Muncher(601);
                Advance(outer.DoReward(player));
                Check(!p.Known(nested.pickup) && p.Known(outer.result.pickup), "Instantiate callback nested ordinary spawn cannot consume outer origin");
                npcSpawnFrame = null; npcSpawnPending = null;
                GunberMuncherController inner = Muncher(602);
                LootEngine.afterClone = clone => { LootEngine.afterClone = null; Advance(inner.DoReward(player)); };
                outer = Muncher(603);
                Advance(outer.DoReward(player));
                Check(p.OriginFor(inner.result.pickup).owner == inner
                    && p.OriginFor(outer.result.pickup).owner == outer,
                    "nested paid callsites retain distinct owners");
                npcSpawnFrame = null; npcSpawnPending = null;
                LootEngine.duringDrop = pickup => { LootEngine.duringDrop = null; nested = Ordinary(604); };
                outer = Muncher(605);
                Advance(outer.DoReward(player));
                Check(!p.Known(nested.pickup) && p.Known(outer.result.pickup), "drop callback nested ordinary spawn is not sponsored");
                Check(npcSpawnFrame == null && npcSpawnPending == null, "nested stacks fully unwind");
                npcSpawnFrame = null; npcSpawnPending = null;

                WitchCauldronController witch = new WitchCauldronController();
                Advance(witch.DelayedItemSpawn(LootEngine.Prefab(606), 3));
                origin = p.OriginFor(witch.result.pickup);
                Check(origin.owner == witch && origin.player == null && origin.source == "WitchCauldronController.DelayedItemSpawn",
                    "Witch source captured without inventing a payer");
                npcSpawnFrame = null; npcSpawnPending = null;
                outer = Muncher(999);
                Advance(outer.DoReward(player));
                origin = p.OriginFor(outer.result.pickup);
                Check(origin.requestedId == 999 && origin.pickup != null && origin.pickup.PickupObjectId == 1000,
                    "native prefab substitution retains requested and actual identities");
                npcSpawnFrame = null; npcSpawnPending = null;

                Exception expected = new ApplicationException("native-before-clone");
                LootEngine.failure = expected;
                Exception caught = null;
                try { Advance(Muncher(607).DoReward(player)); } catch (Exception e) { caught = e; }
                Check(ReferenceEquals(expected, caught) && npcSpawnFrame == null && npcSpawnPending == null,
                    "native pre-clone exception identity and scope cleanup preserved");
                Check(ReferenceEquals(p.completedFailure, expected) && p.completedDebris == null
                    && p.completedOrigin.pickup == null, "pre-clone failure reaches result observer without fabricated clone");
                npcSpawnFrame = null; npcSpawnPending = null;
                expected = new ApplicationException("native-drop");
                LootEngine.duringDrop = pickup => { LootEngine.duringDrop = null; throw expected; };
                try { Advance(Muncher(608).DoReward(player)); } catch (Exception e) { caught = e; }
                Check(ReferenceEquals(expected, caught) && npcSpawnFrame == null && npcSpawnPending == null,
                    "native drop exception identity and scope cleanup preserved");
                Check(ReferenceEquals(p.completedFailure, expected) && p.completedOrigin.pickup != null
                    && p.completedOrigin.debris == null, "post-clone failure is distinct from a completed spawn");
                npcSpawnFrame = null; npcSpawnPending = null;
                LootEngine.afterClone = clone => {
                    LootEngine.afterClone = null;
                    LootEngine.failure = new ApplicationException("nested");
                    try { Ordinary(609); } catch (ApplicationException) { }
                };
                outer = Muncher(610);
                Advance(outer.DoReward(player));
                Check(p.Known(outer.result.pickup) && npcSpawnFrame == null, "caught nested native exception restores outer frame");
                npcSpawnFrame = null; npcSpawnPending = null;

                foreach (string change in new[] { "epoch", "floor", "reset", "loading", "instance", "session" })
                {
                    int completedBefore = p.completions;
                    LootEngine.afterClone = clone => {
                        LootEngine.afterClone = null;
                        if (change == "epoch") p.sessionEpoch++;
                        if (change == "floor") p.myFloor++;
                        if (change == "reset") p.ResetNpcRewardOrigins();
                        if (change == "loading") GameManager.Instance.IsLoadingLevel = true;
                        if (change == "instance") Instance = new EtgMultiplayerPlugin();
                        if (change == "session") p.sessionStarted = false;
                    };
                    outer = Muncher(611);
                    Advance(outer.DoReward(player));
                    Check(!p.Known(outer.result.pickup) && npcSpawnFrame == null && npcSpawnPending == null,
                        "reentrant " + change + " invalidates old origin without aborting native spawn");
                    Check(p.completions == completedBefore, "stale " + change + " cannot complete result in new context");
                    npcSpawnFrame = null; npcSpawnPending = null;
                    Instance = p;
                    p.sessionStarted = true;
                    GameManager.Instance.IsLoadingLevel = false;
                }
                p.sessionStarted = false;
                before = LootEngine.calls;
                outer = Muncher(612);
                Advance(outer.DoReward(player));
                Check(LootEngine.calls == before + 1 && !p.Known(outer.result.pickup), "offline native reward unchanged");
                p.sessionStarted = true;
                p.npcRewardOriginReady = false;
                outer = Muncher(613);
                Advance(outer.DoReward(player));
                Check(!p.Known(outer.result.pickup), "partial installer does not claim attribution");
                p.npcRewardOriginReady = true;
                p.failCompletion = true;
                outer = Muncher(614);
                caught = null;
                try { Advance(outer.DoReward(player)); } catch (Exception e) { caught = e; }
                Check(caught == null && outer.result != null && npcSpawnFrame == null && npcSpawnPending == null,
                    "completion observer failure does not alter native return or scope unwind");
                expected = new ApplicationException("native-and-observer");
                LootEngine.failure = expected;
                try { Advance(Muncher(615).DoReward(player)); } catch (Exception e) { caught = e; }
                Check(ReferenceEquals(expected, caught), "observer failure never replaces native exception");
                p.failCompletion = false;
                p.ResetNpcRewardOrigins();
                for (int i = 0; i < 256; i++) Advance(Muncher(i).DoReward(player));
                outer = Muncher(700);
                before = p.errors;
                Advance(outer.DoReward(player));
                Check(p.npcRewardOrigins.Count == 256 && !p.Known(outer.result.pickup) && p.errors == before + 1,
                    "bounded observation overflow preserves native reward and reports uncertainty");
                p.ResetNpcRewardOrigins();
                outer = Muncher(701);
                Advance(outer.DoReward(player));
                p.TraceNpcRewardOrigin(outer.result.pickup, "drop-observed", outer.result);
                Check(p.logs.Count == 1 && p.logs[0].Contains("authority=unverified") && p.logs[0].Contains("debris=" + outer.result.GetInstanceID()),
                    "trace correlates debris and explicitly denies authority proof");
                for (int i = 0; i < 1000; i++) p.TraceNpcRewardOrigin(outer.result.pickup, "grounded");
                Check(p.logs.Count == 16, "origin diagnostic output is bounded");
                p.npcRewardOriginLogs = 0;
                p.failLog = true;
                p.TraceNpcRewardOrigin(outer.result.pickup, "grounded");
                Check(p.errors > before, "diagnostic exception does not escape");
                p.failLog = false;
                p.IsClient = false;
                outer = Muncher(702);
                Advance(outer.DoReward(player));
                Check(p.Known(outer.result.pickup) && p.OriginFor(outer.result.pickup).floor == p.hostFloorCounter,
                    "host origin uses host floor");

                CodeInstruction spawn = new CodeInstruction(OpCodes.Call, NpcSpawnItemMethod);
                Reject(() => NpcRewardSiteTranspiler(new CodeInstruction[0]).ToList(), "missing reward call rejected");
                Reject(() => NpcRewardSiteTranspiler(new[] { spawn, spawn }).ToList(), "ambiguous reward calls rejected");
                Reject(() => NpcSpawnItemTranspiler(new CodeInstruction[0]).ToList(), "missing internal call rejected");
                CodeInstruction inside = new CodeInstruction(OpCodes.Call, NpcSpawnInternalMethod);
                Reject(() => NpcSpawnItemTranspiler(new[] { inside, inside }).ToList(), "ambiguous internal calls rejected");
                DynamicMethod dm = new DynamicMethod("labels", typeof(void), Type.EmptyTypes);
                Label label = dm.GetILGenerator().DefineLabel();
                spawn.labels.Add(label);
                spawn.blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
                spawn.blocks.Add(new ExceptionBlock(ExceptionBlockType.EndExceptionBlock));
                List<CodeInstruction> patched = NpcRewardSiteTranspiler(new[] { spawn }).ToList();
                Check(patched[0].opcode == OpCodes.Ldarg_0 && patched[0].labels.Contains(label)
                    && patched[0].blocks.Single().blockType == ExceptionBlockType.BeginExceptionBlock
                    && patched[1].blocks.Single().blockType == ExceptionBlockType.EndExceptionBlock,
                    "injected iterator argument retains branch and exception boundaries");
                Check(spawn.labels.Count == 1 && spawn.blocks.Count == 2 && Equals(spawn.operand, NpcSpawnItemMethod),
                    "transpiler does not mutate input instructions");
            }
            finally { harmony.UnpatchSelf(); }
            Console.WriteLine("NPC-ORIGIN checks=" + checks + " failures=" + failures
                + " realHarmony=true nativeUnityExecution=false paymentAuthority=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
