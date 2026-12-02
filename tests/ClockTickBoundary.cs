using System.Collections.Generic;
using UnityEngine;

// Engine storage and unrelated visual cleanup only. Receive, sampling, smoothing,
// timeout, rigidbody resync and the complete enemy tick are unmodified product code.
namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static void Destroy(Object value) { if (value != null) value.destroyed = true; }
    }
    public sealed class Transform { public Vector3 position; }
    public sealed class GameObject : Object { public readonly Transform transform = new Transform(); }
    public struct Rect { }
    public struct Vector2
    {
        public float x, y;
        public static Vector2 zero { get { return new Vector2(); } }
    }
}
public sealed class AIActor
{
    public readonly GameObject gameObject = new GameObject();
    public Transform transform { get { return gameObject.transform; } }
    public tk2dBaseSprite sprite;
    public SpeculativeRigidbody specRigidbody;
}
public sealed class tk2dSpriteAnimator { }
public sealed class tk2dBaseSprite { public bool FlipX; }
public sealed class SpeculativeRigidbody
{
    public bool enabled, CollideWithOthers, ForceAlwaysUpdate;
    public Vector2 Velocity;
    public readonly BodyPosition Position = new BodyPosition();
    public int Reinitializations;
    public void Reinitialize() { Reinitializations++; }
}
public sealed class BodyPosition { public Vector2 UnitPosition; }
public static class SpawnManager { public static bool Despawn(GameObject value) { return false; } }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private int enemyTickLog;
        private long replicaForceUpdateCleared, replicaReinitializes, replicaBodyResyncs, replicaDiscardFallbacks;
        private readonly List<int> scratchGoneIds = new List<int>(), scratchEnemyIds = new List<int>();
        private readonly Dictionary<int, float> replicaDiscardDeadlines = new Dictionary<int, float>();
        private readonly HashSet<int> corpseGraces = new HashSet<int>();
        private bool IsClient { get { return true; } }
        private bool LocalGameplayViewport(out Rect bounds) { bounds = new Rect(); return false; }
        private bool EnemyReplicaParked(EnemyState state, Rect local, bool hasViewport) { return false; }
        private void TickReplicaBodyParts() { }
        private void ApplyEnemyPresence(EnemyState state) { }
        private void ApplyEnemyBodyFrame(int id, EnemyState state, tk2dBaseSprite sprite) { }
        private void ApplyEnemyVisibility(EnemyState state) { }
        private void MeasureReplicaPresentation(tk2dBaseSprite sprite, EnemyState state) { }
        private void DropReplicaBodyPartsFor(AIActor actor) { }
        private void DropReplicaBodyParts(int id) { }
        private void ExpireCorpseGraces() { }
    }
}
