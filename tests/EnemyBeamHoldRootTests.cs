using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
    }
    public class Transform { public Vector3 position; }
    public partial class GameObject
    {
        public bool activeInHierarchy = true;
        public Transform transform = new Transform();
        public T GetComponent<T>() where T : class { return null; }
    }
    public static class Mathf
    {
        public static float Round(float value) { return (float)Math.Round(value); }
        public static float Clamp(float value, float minimum, float maximum) { return Math.Max(minimum, Math.Min(maximum, value)); }
    }
}
public class Renderer { public bool enabled = true; }
public class tk2dBaseSprite
{
    public bool FlipX;
    public float HeightOffGround;
    public int spriteId;
    public Renderer renderer = new Renderer();
    public GameObject gameObject = new GameObject();
}
public class tk2dSpriteAnimationClip { }
public class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public class tk2dSpriteAnimator
{
    public tk2dSpriteAnimationClip CurrentClip;
    public tk2dSpriteAnimation Library;
    public int CurrentFrame;
    public float ClipFps;
}
public class SpeculativeRigidbody { public bool enabled = true, CollideWithOthers = true; }
public class NetworkEnemyReplica { public bool engaged; }
public class PositionSampleHistory
{
    public PositionSampleHistory(float interval) { }
    public void Add(float horizontal, float vertical, float time, uint sequence) { }
}
public partial class AIActor
{
    public float LocalTimeScale = 1f;
    public bool IsGone, HasBeenEngaged;
    public GameObject gameObject = new GameObject(), ShadowObject;
    public Transform transform { get { return gameObject.transform; } }
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public T GetComponent<T>() where T : class { return null; }
    public T GetComponentInChildren<T>() where T : class { return null; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        __ROOT_PRODUCT__

        private const byte ProtocolRevision = 255;
        private const int MaxPendingEnemyPoses = 4096, MaxMissingEnemyIds = 1024;
        private bool listenFailed;
        private int snapChunksSent, snapRxCount, snapInvalidCount, snapUndefinedFlagCount,
            enemyPoseRejects, enemyMissingClears, enemyStaleRejects, unseenSnapWarnings;
        private double currentDatagramQueueDelay;
        private byte[] emittedRoot;
        private readonly Dictionary<int, PendingEnemyPose> pendingEnemyPoses = new Dictionary<int, PendingEnemyPose>();
        private readonly Dictionary<int, object> pendingEnemySpawns = new Dictionary<int, object>();
        private readonly HashSet<int> missingEnemyIds = new HashSet<int>();
        private readonly List<EnemySample> enemySamplePool = new List<EnemySample>();
        private bool IsEnemyTombstoned(int id) { return false; }
        private void ProfileEntityRecords(int count) { }
        private void ProfileInvalidPacket(byte message) { }
        private void ProfileMergedSample() { }
        private void ProfileStaleSample(int count) { }
        private void LogBoth(string text) { }
        private void BroadcastWorldPacket(byte[] packet) { emittedRoot = packet; }
        private void ApplyEnemyPresence(EnemyState state) { }
        private void ApplyEnemyVisibility(EnemyState state) { }
        private static EnemyGunPose SampleAuthorityWeaponRenderBits(AIActor actor, out bool gunDrawn, out bool handDrawn)
        { gunDrawn = handDrawn = true; return new EnemyGunPose(); }

        private void AdoptRoot(int id, EnemyState st)
        {
            GameObject go = st.actor.gameObject;
            PendingEnemyPose pose;
            __ROOT_ADOPT__
        }

        private byte[] EmitRoot(bool active)
        {
            EnemyState state = enemyStates[7];
            MetalGearRatBeamsBehavior behavior = FindEnemyBeamHoldBehavior(state.actor);
            behavior.specificBeamShooters[2].IsFiringLaser = active;
            BroadcastEnemySnapshotChunk(new List<KeyValuePair<int, EnemyState>> {
                new KeyValuePair<int, EnemyState>(7, state) }, 0, 1);
            return emittedRoot;
        }

        private static void RootWiringCases()
        {
            EtgMultiplayerPlugin sender = NewCase(false);
            MetalGearRatBeamsBehavior behavior = new MetalGearRatBeamsBehavior();
            for (int slotIndex = 0; slotIndex < 4; slotIndex++) behavior.specificBeamShooters.Add(new AIBeamShooter());
            sender.enemyStates[7].actor.behaviors.AttackBehaviors.Add(behavior);
            byte[] active = sender.EmitRoot(true);
            byte[] inactive = sender.EmitRoot(false);
            byte[] activeAgain = sender.EmitRoot(true);
            Expect("root-sender-encodes-actual-active-bit", active[8 + 22] == 1 && inactive[8 + 22] == 0
                && active[8 + 23] == 0 && active.Length == 8 + EnemySnapshotRecordSize);

            EtgMultiplayerPlugin live = NewCase(false);
            live.Tip(1);
            SetClock(20);
            live.currentDatagramQueueDelay = 0.25;
            live.HandleEnemySnap(active);
            EnemyState received = live.enemyStates[7];
            Expect("root-live-reads-and-applies-active-bit", received.beamHoldActive && received.sampleSeq == 1);
            Expect("root-live-preserves-arrival-freshness", received.lastPacket == Time.unscaledTime - 0.25f);
            live.AdvanceEnemyBeamHold(live.enemyBeamHolds[7]);
            Expect("root-live-activity-reaches-actual-Advance", live.enemyBeamHolds[7].armed);
            live.HandleEnemySnap(inactive);
            Expect("root-live-new-false-clears-active", !received.beamHoldActive && received.sampleSeq == 2);
            float acceptedAt = received.lastPacket;
            SetClock(20.5);
            live.HandleEnemySnap(active);
            Expect("root-live-old-true-cannot-refresh-or-restore", !received.beamHoldActive
                && received.sampleSeq == 2 && received.lastPacket == acceptedAt);

            EtgMultiplayerPlugin pending = NewCase(false);
            pending.Tip(1);
            EnemyState lateState = pending.enemyStates[7];
            pending.enemyStates.Remove(7);
            SetClock(20);
            pending.currentDatagramQueueDelay = 0.5;
            pending.HandleEnemySnap(active);
            Expect("root-pending-stores-active-bit", pending.pendingEnemyPoses[7].beamHoldActive);
            pending.HandleEnemySnap(inactive);
            pending.HandleEnemySnap(active);
            Expect("root-pending-new-false-survives-old-true", !pending.pendingEnemyPoses[7].beamHoldActive
                && pending.pendingEnemyPoses[7].seq == 2);
            pending.HandleEnemySnap(activeAgain);
            SetClock(20.25);
            pending.AdoptRoot(7, lateState);
            pending.enemyStates[7] = lateState;
            Expect("root-late-spawn-adopts-activity", lateState.beamHoldActive && lateState.sampleSeq == 3);
            Expect("root-late-spawn-preserves-original-arrival", lateState.lastPacket == 119.5f
                && lateState.lastPoseAt == 0 && !pending.pendingEnemyPoses.ContainsKey(7));
            pending.AdvanceEnemyBeamHold(pending.enemyBeamHolds[7]);
            Expect("root-pending-activity-reaches-actual-Advance", pending.enemyBeamHolds[7].armed);
            SetClock(22.5);
            pending.AdvanceEnemyBeamHold(pending.enemyBeamHolds[7]);
            Expect("root-pending-arrival-expires-at-three-seconds", !pending.enemyBeamHolds[7].armed);

            byte[] invalid = (byte[])activeAgain.Clone();
            invalid[8 + 22] |= 2;
            int rejected = live.snapInvalidCount;
            live.HandleEnemySnap(invalid);
            Expect("root-reader-rejects-other-reserved-bits", live.snapInvalidCount == rejected + 1
                && received.sampleSeq == 2 && !received.beamHoldActive);
            sender.enemyStates[7].guid = "other-enemy";
            byte[] other = sender.EmitRoot(true);
            Expect("root-sender-other-guid-remains-zero", other[8 + 22] == 0);
        }
    }
}
