using System;
using System.Collections.Generic;
using UnityEngine;

// Offline boundaries only: the runner inserts the complete product TickEnemyGhosts
// and the actual grace fields/methods. Replay is observed at its call boundary;
// native animation, the terminal packet handler and the nonempty tick are not tested.
namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
    public class Object
    {
        public static void Destroy(Object value) { throw new InvalidOperationException("Unexpected native destruction"); }
    }
    public sealed class GameObject : Object { }
    public sealed class Transform { public Vector3 position; }
    public struct Rect { }
    public struct Vector2
    {
        public float x, y;
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static implicit operator Vector2(Vector3 value) { return new Vector2 { x = value.x, y = value.y }; }
        public static Vector2 operator +(Vector2 a, Vector2 b) { throw new InvalidOperationException(); }
        public static Vector2 operator -(Vector2 a, Vector2 b) { throw new InvalidOperationException(); }
        public static Vector2 operator *(Vector2 value, float scale) { throw new InvalidOperationException(); }
        public static Vector2 operator /(Vector2 value, float scale) { throw new InvalidOperationException(); }
        public static Vector2 Lerp(Vector2 a, Vector2 b, float t) { throw new InvalidOperationException(); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public float sqrMagnitude { get { return x * x + y * y + z * z; } }
        public static Vector3 operator -(Vector3 a, Vector3 b)
        { return new Vector3 { x = a.x - b.x, y = a.y - b.y, z = a.z - b.z }; }
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t)
        { throw new InvalidOperationException("Unexpected nonempty tick interpolation"); }
    }
    public static class Mathf
    {
        public static float Exp(float value) { return (float)Math.Exp(value); }
        public static float Abs(float value) { return Math.Abs(value); }
        public static float Max(float left, float right) { return Math.Max(left, right); }
    }
}
public sealed class AIActor
{
    public GameObject gameObject = new GameObject();
    public readonly Transform transform = new Transform();
    public SpeculativeRigidbody specRigidbody;
    public tk2dBaseSprite sprite;
    public float BeamStatusAmount;
}
public static class BraveTime { public static float DeltaTime; }
public static class DrawSmoothing
{
    public static void Clear(AIActor actor) { throw new InvalidOperationException(); }
    public static void Corrected(AIActor actor, Vector2 before, Vector2 after) { throw new InvalidOperationException(); }
}
public sealed class tk2dBaseSprite { public bool FlipX; }
public sealed class SpeculativeRigidbody
{
    public bool enabled, CollideWithOthers, ForceAlwaysUpdate;
    public Vector2 Velocity;
    public readonly BodyPosition Position = new BodyPosition();
    public void Reinitialize() { throw new InvalidOperationException("Unexpected nonempty tick collision"); }
}
public sealed class BodyPosition { public Vector2 UnitPosition; }
public static class SpawnManager
{
    public static bool Despawn(GameObject value) { throw new InvalidOperationException("Unexpected native despawn"); }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class EnemyState
        {
            public AIActor actor;
            public float lastPacket, createdAt;
            public bool hittable, flip, collisionPrimed, collideWithOthers;
            public Vector2 smoothVel;
        }
        private struct EnemyDeathDescriptor { }
        private bool IsClient = true;
        private bool verboseLogs = false;
        private const float EnemySnapInterval = .1f, EnemySnapshotTimeout = 3f, ReplicaBodyResyncEpsilon = 1f / 32f;
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<int, float> replicaDiscardDeadlines = new Dictionary<int, float>();
        private readonly List<int> scratchGoneIds = new List<int>(), scratchEnemyIds = new List<int>();
        private int enemyTickLog, bodyPartTicks, replayCalls, nullReplayCalls;
        private long enemyReplicasHeldInOutage, replicaForceUpdateCleared, replicaReinitializes,
            replicaBodyResyncs, replicaDiscardFallbacks, enemyReplicasDiscarded;
        private EnemyState replayedState;
        private void TickReplicaBodyParts() { bodyPartTicks++; }
        private void TickReplicaDiscards() { }
        private void TickClientMimicSources() { }
        private void QueueEnemyDeathVisuals(EnemyState state, EnemyDeathDescriptor? descriptor)
        {
            replayCalls++;
            if (!descriptor.HasValue) nullReplayCalls++;
            replayedState = state;
        }
        private void LogBoth(string text) { throw new InvalidOperationException("Unexpected nonempty tick"); }
        private bool LocalGameplayViewport(out Rect bounds) { bounds = new Rect(); return false; }
        private bool EnemyReplicaParked(EnemyState state, Rect local, bool hasViewport) { throw new InvalidOperationException(); }
        private void DropClientSpecialEnemyReplica(int id) { throw new InvalidOperationException(); }
        private bool EnemyReplicaHeldByOutage(float age) { throw new InvalidOperationException(); }
        private void ApplyEnemyPresence(EnemyState state) { throw new InvalidOperationException(); }
        private Vector3 InterpEnemyHistory(EnemyState state, float interval) { throw new InvalidOperationException(); }
        private void ApplyEnemyBodyFrame(int id, EnemyState state, tk2dBaseSprite sprite) { throw new InvalidOperationException(); }
        private void ApplyEnemyVisibility(EnemyState state) { throw new InvalidOperationException(); }
        private void MeasureReplicaPresentation(tk2dBaseSprite sprite, EnemyState state) { throw new InvalidOperationException(); }
        private void DropReplicaBodyPartsFor(AIActor actor) { throw new InvalidOperationException(); }
        private void DropReplicaBodyParts(int id) { throw new InvalidOperationException(); }

        private static int checks, failures;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }

        public static int Main()
        {
            EtgMultiplayerPlugin expiry = new EtgMultiplayerPlugin();
            EnemyState last = new EnemyState { actor = new AIActor() };
            Time.unscaledTime = 10f;
            expiry.enemyStates.Add(7, last);
            // Establish the normal terminal handoff without modeling packet handling:
            // Begin is real product code; the live state has already been removed at tick time.
            expiry.BeginCorpseGrace(7, last);
            expiry.enemyStates.Remove(7);
            Check(expiry.enemyStates.Count == 0 && expiry.HasCorpseGrace(7) && expiry.corpseGraceOpened == 1,
                "last enemy leaves a grace and an empty state table");

            Time.unscaledTime = 11.49f;
            expiry.TickEnemyGhosts(.016f);
            Check(expiry.HasCorpseGrace(7) && expiry.corpseGraceExpired == 0 && expiry.replayCalls == 0,
                "empty tick retains grace before its 1.5 second deadline");
            Check(expiry.bodyPartTicks == 1 && expiry.enemyTickLog == 0,
                "empty tick still follows the body parts early return");

            Time.unscaledTime = 11.5f;
            expiry.TickEnemyGhosts(.016f);
            Check(!expiry.HasCorpseGrace(7) && expiry.corpseGraces.Count == 0 && expiry.corpseGraceExpired == 1,
                "empty tick expires grace exactly at its deadline");
            Check(expiry.replayCalls == 1 && expiry.nullReplayCalls == 1 && ReferenceEquals(expiry.replayedState, last),
                "deadline invokes Replay with the held state and null descriptor once");
            Check(expiry.enemyReplicasDiscarded == 1 && expiry.corpseGraceResolved == 0,
                "expiry retains existing discard and resolution accounting");
            Check(expiry.bodyPartTicks == 2 && expiry.enemyTickLog == 0 && expiry.enemyStates.Count == 0,
                "expiry does not repopulate the state table or skip body parts");

            Time.unscaledTime = 20f;
            expiry.TickEnemyGhosts(.016f);
            Check(expiry.replayCalls == 1 && expiry.nullReplayCalls == 1 && expiry.corpseGraceExpired == 1,
                "later empty tick does not repeat expiry replay");
            Check(expiry.TakeCorpseGrace(7) == null, "expired grace cannot subsequently be taken");

            EtgMultiplayerPlugin late = new EtgMultiplayerPlugin();
            EnemyState lateState = new EnemyState { actor = new AIActor() };
            Time.unscaledTime = 30f;
            late.BeginCorpseGrace(8, lateState);
            Time.unscaledTime = 31f;
            late.TickEnemyGhosts(.016f);
            Check(late.HasCorpseGrace(8) && late.replayCalls == 0, "late descriptor still has its grace window");
            EnemyState taken = late.TakeCorpseGrace(8);
            Check(ReferenceEquals(taken, lateState) && !late.HasCorpseGrace(8) && late.corpseGraceResolved == 1,
                "late Take returns the real held state and consumes its grace");
            // Model only the caller's replay handoff, not descriptor decoding or native animation.
            if (taken != null) late.QueueEnemyDeathVisuals(taken, (EnemyDeathDescriptor?)new EnemyDeathDescriptor());
            Check(late.replayCalls == 1 && late.nullReplayCalls == 0 && ReferenceEquals(late.replayedState, lateState),
                "late descriptor caller replays the state returned by Take");
            Check(late.TakeCorpseGrace(8) == null && late.corpseGraceResolved == 1,
                "a consumed grace cannot resolve twice");
            Time.unscaledTime = 31.5f;
            late.TickEnemyGhosts(.016f);
            Time.unscaledTime = 40f;
            late.TickEnemyGhosts(.016f);
            Check(late.replayCalls == 1 && late.nullReplayCalls == 0 && late.corpseGraceExpired == 0
                && late.enemyReplicasDiscarded == 0,
                "empty ticks after late Take never perform fallback replay");
            Check(late.bodyPartTicks == 3 && late.enemyTickLog == 0 && late.enemyStates.Count == 0,
                "late Take case runs the real empty tick on every sample");

            Console.WriteLine("CORPSE-GRACE checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
