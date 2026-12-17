using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;
using U = UnityEngine.Object;

namespace UnityEngine
{
    public class WaitForEndOfFrame { }
    public class Coroutine { public IEnumerator body; public bool stopped; }
    public class MonoBehaviour : Component
    {
        public int started, stopped;
        public Coroutine StartCoroutine(IEnumerator body) {
            started++; body.MoveNext(); return new Coroutine { body = body };
        }
        public void StopCoroutine(Coroutine routine) { stopped++; routine.stopped = true; }
    }
    public static class Time {
        public static float unscaledTime, readStep;
        private static float realtime;
        public static float realtimeSinceStartup {
            get { float value = realtime; realtime += readStep; return value; }
            set { realtime = value; }
        }
    }
}
namespace Dungeonator { public class Dungeon : U { public DungeonData data = new DungeonData(); } }
public class GameManager : U {
    public static GameManager Instance;
    public Dungeonator.Dungeon Dungeon;
    public bool IsLoadingLevel;
    public PlayerController PrimaryPlayer;
}
namespace HarmonyLib
{
    public class HarmonyMethod {
        public readonly MethodInfo method;
        public HarmonyMethod(Type type, string name) { method = AccessTools.Method(type, name); }
    }
    public static class AccessTools {
        public static MethodInfo Method(Type type, string name) {
            return type.GetMethod(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        }
    }
    public class Harmony {
        public MethodInfo original;
        public HarmonyMethod prefix, finalizer;
        public void Patch(MethodInfo original, HarmonyMethod prefix = null, HarmonyMethod finalizer = null) {
            this.original = original; this.prefix = prefix; this.finalizer = finalizer;
        }
    }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private DemonWallDeathCapture testCapture;
        public void Enroll(int id, AIActor actor, int floor = 1) {
            enemyStates[id] = new EnemyState { actor = actor, floor = floor, net = new Vector3(1,1,0) };
        }
        public void Forget(int id) { enemyStates.Remove(id); }
        public void Begin(DemonWallDeathController controller) {
            Instance = this; ObserveDemonWallDeath(controller, out testCapture);
        }
        public Exception Finish(Exception error) { return FinishDemonWallDeathObservation(error, testCapture); }
        public HarmonyLib.Harmony Hooks() { var h = new HarmonyLib.Harmony(); InstallDemonWallDeathCapture(h); return h; }
        public void Tick() { TickDemonWallDeathCaptures(); }
        public void Clear() { ClearDemonWallDeathCaptures(); }
        public IEnumerator Routine { get { return demonWallDeathCaptureState.demonWallCaptureRoutine == null ? null : demonWallDeathCaptureState.demonWallCaptureRoutine.body; } }
        public bool Frame(float now) { Time.unscaledTime = now; var r = Routine; return r != null && r.MoveNext(); }
        public int Count { get { return demonWallDeathCaptures.Count; } }
        public int Errors { get { return demonWallDeathCaptureState.demonWallCaptureErrors; } }
        public object Generation { get { return demonWallDeathCaptureState.demonWallCaptureGeneration; } }
        public object World { get { return demonWallDeathCaptureState.demonWallCaptureWorld; } }
        public float Clock { get { return demonWallDeathCaptureState.demonWallCaptureClock; } }
        public DemonWallDeathSampler.Frame Snapshot(int id) {
            DemonWallDeathCapture c; return demonWallDeathCaptures.TryGetValue(id, out c) ? c.frame : null;
        }
        public uint Sequence(int id) {
            DemonWallDeathCapture c; return demonWallDeathCaptures.TryGetValue(id, out c) ? c.sequence : 0;
        }
        public void SetSequence(int id, uint sequence) { demonWallDeathCaptures[id].sequence = sequence; }
        public bool Released(int id) {
            DemonWallDeathCapture c;
            return demonWallDeathCaptures.TryGetValue(id, out c) && c.closed && object.ReferenceEquals(c.root,null)
                && object.ReferenceEquals(c.actorIdentity,null) && c.sampler == null;
        }
    }
}
public static partial class DemonWallDeathTests
{
    private static EtgMultiplayerPlugin Host() {
        Time.unscaledTime = 0;
        GameManager.Instance = new GameManager { Dungeon = new Dungeonator.Dungeon() };
        return new EtgMultiplayerPlugin();
    }
    private static bool Present(EtgMultiplayerPlugin host, int id) {
        var f = host.Snapshot(id); return f != null && !f.Ended && f.Parts[0].Present;
    }
    private static void CaptureCases()
    {
        var h = Host(); var f = new Fixture(); h.Enroll(7, f.actor);
        var hook = h.Hooks();
        Check(hook.original != null && hook.original.DeclaringType == typeof(DemonWallDeathController)
            && hook.original.Name == "OnBossDeath" && hook.prefix.method.Name == "ObserveDemonWallDeath"
            && hook.finalizer.method.Name == "FinishDemonWallDeathObservation", "capture exact hook");
        h.Tick(); Check(h.started == 0, "capture idle no routine");
        h.Begin(f.death);
        Check(h.Count == 1 && h.started == 1 && h.Snapshot(7) == null
            && h.Routine.Current is WaitForEndOfFrame, "capture waits for native frame");
        h.Tick(); h.Begin(f.death);
        Check(h.Count == 1 && h.started == 1, "capture duplicate once");
        f.sprites[1].spriteId = 17; h.Frame(1);
        Check(Present(h, 7) && h.Snapshot(7).Parts[1].SpriteId == 17 && h.Sequence(7) == 1, "capture post native pose");
        h.Frame(1.01f); Check(h.Sequence(7) == 1, "capture cadence");
        h.Frame(1.06f); Check(h.Sequence(7) == 2, "capture cadence resumes");
        h.SetSequence(7, uint.MaxValue); h.Frame(1.12f); Check(h.Sequence(7) == 1, "capture nonzero wrap");
        h.Forget(7); U.Destroy(f.actor); U.Destroy(f.death); f.sprites[0].spriteId = 42; h.Frame(10);
        Check(Present(h,7) && h.Snapshot(7).Parts[0].SpriteId == 42, "capture retains native corpse");
        h.Frame(500); Check(Present(h,7) && h.Sequence(7) == 3, "capture no artificial corpse deadline");
        U.Destroy(f.root); h.Frame(501);
        Check(h.Released(7) && h.Snapshot(7).Ended && h.Sequence(7) == 4 && h.Routine == null,
            "capture root terminal releases");
        uint terminal = h.Sequence(7); h.Tick(); h.Frame(502);
        Check(h.Sequence(7) == terminal && h.started == 1, "capture terminal once");
        var replacement = new Fixture(); h.Enroll(7,replacement.actor); h.Begin(replacement.death);
        Check(h.Released(7) && h.Sequence(7) == terminal, "capture closed id never reopens");
        h.Clear(); h.Begin(replacement.death); h.Frame(1);
        Check(Present(h,7) && h.Sequence(7) == 1, "capture clear permits new world");

        Action<EtgMultiplayerPlugin,Fixture>[] reject = {
            (p,x) => p.IsClient = true, (p,x) => p.hosting = false,
            (p,x) => p.sessionStarted = false, (p,x) => p.ready = false,
            (p,x) => p.sessionEpoch = 0, (p,x) => p.wireSessionId = Guid.Empty,
            (p,x) => GameManager.Instance.IsLoadingLevel = true,
            (p,x) => GameManager.Instance.Dungeon = null, (p,x) => GameManager.Instance = null,
            (p,x) => x.actor.EnemyGuid = "other", (p,x) => x.actor.CompanionOwner = new Component(),
            (p,x) => p.Enroll(7,x.actor,2), (p,x) => p.tombstones.Add(7),
            (p,x) => p.Enroll(7,new Fixture().actor), (p,x) => p.Forget(7)
        };
        for (int i=0;i<reject.Length;i++) {
            h = Host(); f = new Fixture(); h.Enroll(7,f.actor); reject[i](h,f); h.Begin(f.death);
            Check(h.Count == 0 && h.started == 0 && h.Errors == 0, "capture admission " + i);
        }
        foreach (int id in new int[] {-1,65536}) {
            h = Host(); f = new Fixture(); h.Enroll(id,f.actor); h.Begin(f.death);
            Check(h.Count == 0, "capture id bound " + id);
        }
        foreach (int id in new int[] {0,65535}) {
            h = Host(); f = new Fixture(); h.Enroll(id,f.actor); h.Begin(f.death); h.Frame(1);
            Check(Present(h,id), "capture id endpoint " + id);
        }

        Action<EtgMultiplayerPlugin>[] invalidate = {
            p => p.IsClient = true, p => p.hosting = false, p => p.sessionStarted = false,
            p => p.ready = false, p => p.sessionEpoch++, p => p.wireSessionId = Guid.NewGuid(),
            p => p.hostFloorCounter++, p => GameManager.Instance.Dungeon = new Dungeonator.Dungeon(),
            p => GameManager.Instance.IsLoadingLevel = true, p => GameManager.Instance = null
        };
        for (int i=0;i<invalidate.Length;i++) {
            h = Host(); f = new Fixture(); h.Enroll(7,f.actor); h.Begin(f.death); h.Frame(1);
            var before = h.Routine; invalidate[i](h); h.Frame(2);
            Check(h.Count == 0 && h.World == null && h.Routine == null && !before.MoveNext(),
                "capture scope closes " + i);
        }
        h = Host(); f = new Fixture(); h.Enroll(7,f.actor); h.Begin(f.death); h.Frame(1);
        var old = h.Routine; h.Clear(); h.Begin(f.death); var fresh = h.Routine;
        Time.unscaledTime = 2;
        Check(!old.MoveNext() && ReferenceEquals(h.Routine,fresh) && h.stopped == 1
            && h.Snapshot(7) == null && h.Sequence(7) == 0, "capture generation cannot resume");
        h.Tick(); h.Frame(2); Check(Present(h,7), "capture new generation samples");
        h.Enroll(7,new Fixture().actor); h.Frame(3);
        Check(h.Released(7) && h.Snapshot(7).Ended, "capture live replacement closes");
        h = Host(); f = new Fixture(); h.Enroll(7,f.actor); h.Begin(f.death); h.Frame(1);
        h.hostFloorCounter = 2; h.Enroll(7,f.actor,2); h.Tick();
        Check(h.Count == 0 && h.stopped == 1, "capture update scope clears before reuse");
        h.Begin(f.death); h.Frame(2); Check(Present(h,7), "capture new floor enrolls");

        foreach (float invalid in new float[] {-1, float.NaN, float.PositiveInfinity, float.NegativeInfinity, .5f}) {
            h = Host(); f = new Fixture(); h.Enroll(7,f.actor); h.Begin(f.death); h.Frame(1);
            uint sequence = h.Sequence(7); h.Frame(invalid);
            Check(h.Sequence(7) == sequence && h.Clock == 1 && h.Errors == 0, "capture invalid clock " + invalid);
        }
        h = Host(); f = new Fixture(); h.Enroll(7,f.actor); h.Begin(f.death); h.Frame(1);
        f.sprites[5].renderer.sharedMaterial = null; h.Frame(2);
        Check(h.Released(7) && h.Snapshot(7).Ended && h.Errors == 1 && h.messages.Count == 1,
            "capture sample failure releases");
        h.Tick(); Check(h.Errors == 1, "capture failed no retry");
        h = Host(); f = new Fixture(); h.Enroll(7,f.actor); h.Begin(f.death);
        var failure = new InvalidOperationException("native failure");
        Check(ReferenceEquals(failure,h.Finish(failure)) && h.Released(7) && h.Errors == 1, "capture native exception preserved");
        uint closedSequence = h.Sequence(7); h.Finish(failure);
        Check(h.Sequence(7) == closedSequence, "capture exception terminal once");
        Check(h.Finish(null) == null, "capture successful finalizer unchanged");

        h = Host();
        for (int i=0;i<33;i++) {
            f = new Fixture(); h.Enroll(i,f.actor); h.Begin(f.death); h.Finish(new Exception("native"));
        }
        Check(h.Count == 32 && h.messages.Count == 8, "capture bounded closed owners and errors");
        h.Clear(); Check(h.Count == 0 && h.Errors == 0 && h.World == null, "capture clear releases scope");
        h = Host(); f = new Fixture(); h.Enroll(7,f.actor); f.collection.name = "invalid";
        h.Begin(f.death);
        Check(h.Released(7) && h.Errors == 1 && h.started == 0, "capture resource failure reserved");
        f.collection.name = DemonWallDeathSampler.CollectionName; h.Begin(f.death);
        Check(h.Released(7) && h.Errors == 1, "capture bad identity not retried");
        h = Host(); h.IsClient = true; object generation = h.Generation; h.Tick(); h.Tick();
        Check(ReferenceEquals(generation,h.Generation), "capture idle client no allocations");
        h = Host(); h.Tick(); U.Destroy(GameManager.Instance.Dungeon); h.Tick();
        Check(ReferenceEquals(h.World,null), "capture destroyed idle world releases");
        h = Host(); f = new Fixture(); h.Enroll(7,f.actor); h.Begin(f.death); h.Frame(1);
        U.Destroy(f.actor); var newActor = f.root.Add<AIActor>(); newActor.EnemyGuid = DemonWallDeathSampler.Guid;
        h.Enroll(7,newActor); h.Frame(2);
        Check(h.Released(7) && h.Snapshot(7).Ended, "capture same root actor replacement closes");
    }
}
