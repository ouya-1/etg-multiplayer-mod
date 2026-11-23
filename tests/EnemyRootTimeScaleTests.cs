using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine { public class MonoBehaviour { } }
public sealed class PositionSampleHistory
{
    public void Add(float horizontal, float vertical, float received, uint sequence) { }
}

namespace EtgMultiplayer
{
    public static class WireProtocol
    {
        public const uint Magic = 0x4D475445;
        public const int MaxInnerPayload = 1164;
    }

    public partial class EtgMultiplayerPlugin
    {
        private sealed partial class EnemyState
        {
            public bool hasSampleSeq, hasPositionSeq, hasPublishedPosition;
            public uint positionSeq;
            public Vector3 publishedPosition;
            public float positionReceivedAt = -99f;
        }

        private const uint Magic = WireProtocol.Magic;
        private const byte ProtocolRevision = 255;
        private const int MaxPendingEnemyPoses = 128, MaxMissingEnemyIds = 128;
        private int snapRxCount, snapInvalidCount, snapUndefinedFlagCount, enemyPoseRejects,
            enemyMissingClears, enemyStaleRejects, unseenSnapWarnings, snapChunksSent;
        private bool listenFailed;
        private byte[] capturedPacket;
        private readonly List<EnemySample> enemySamplePool = new List<EnemySample>();
        private readonly Dictionary<int, PendingEnemyPose> pendingEnemyPoses = new Dictionary<int, PendingEnemyPose>();
        private readonly Dictionary<int, object> pendingEnemySpawns = new Dictionary<int, object>();
        private readonly HashSet<int> missingEnemyIds = new HashSet<int>();
        private bool IsEnemyTombstoned(int id) { return false; }
        private float SampleArrivalTime() { return Time.unscaledTime; }
        private void ProfileEntityRecords(int count) { }
        private void ProfileInvalidPacket(byte message) { }
        private void ProfileMergedSample() { }
        private void ProfileStaleSample(int count) { }
        private void BroadcastWorldPacket(byte[] packet) { capturedPacket = packet; }
        private static bool SampleEnemyBeamHoldActive(EnemyState state) { return state.beamHoldActive; }
        private static EnemyGunPose SampleAuthorityWeaponRenderBits(AIActor actor, out bool gun, out bool hand)
        {
            gun = hand = true;
            return new EnemyGunPose();
        }
        private void ApplyEnemyPresence(EnemyState state) { }
        private void ApplyEnemyVisibility(EnemyState state) { }

        private byte[] RootPacket(EnemyState authority, int id, float multiplier)
        {
            authority.actor.LocalTimeScale = multiplier;
            BroadcastEnemySnapshotChunk(new List<KeyValuePair<int, EnemyState>> {
                new KeyValuePair<int, EnemyState>(id, authority) }, 0, 1);
            return capturedPacket;
        }

        private static float RootDelta(tk2dSpriteAnimator animator)
        {
            float delta = -1f;
            return ReplicaRootDeltaTimePrefix(animator, ref delta) ? animator.NativeDelta() : delta;
        }

        private static void RootClockPipeline(float multiplier, bool deferred)
        {
            var sender = new EtgMultiplayerPlugin();
            var receiver = new EtgMultiplayerPlugin();
            tk2dBaseSprite authoritySprite, replicaSprite;
            var authority = RootClipState(tk2dSpriteAnimationClip.WrapMode.Loop, 8, 0, 2f, 2, out authoritySprite);
            var replica = RootClipState(tk2dSpriteAnimationClip.WrapMode.Loop, 8, 0, 2f, 2, out replicaSprite);
            authority.animator.aiActor = authority.actor;
            replica.animator.aiActor = replica.actor;
            authority.animator.ClipFps = replica.animator.ClipFps = 14f;
            authority.animator.CurrentClip.fps = replica.animator.CurrentClip.fps = 14f;
            BraveTime.DeltaTime = 0.05f;
            GameManager.INVARIANT_DELTA_TIME = 0.025f;
            if (!deferred) receiver.enemyStates[1] = replica;
            byte[] packet = sender.RootPacket(authority, 1, multiplier);
            receiver.HandleEnemySnap(packet);
            if (deferred)
            {
                receiver.enemyStates[1] = replica;
                receiver.ApplyPendingEnemyPoseAfterSpawn(1, replica, replica.actor.gameObject);
            }
            receiver.ApplyEnemyBodyFrame(1, replica, replicaSprite);
            replica.actor.LocalTimeScale = 0.73f;
            float expected = authority.animator.NativeDelta();
            Check(Math.Abs(RootDelta(replica.animator) - expected) < 0.000001f,
                "sample/wire/" + (deferred ? "pending" : "live") + "/root clock uses host multiplier=" + multiplier + " despite later coroutine write");
            replica.actor.LocalTimeScale = multiplier;
            Check(Math.Abs(RootDelta(replica.animator) - expected) < 0.000001f,
                "InstantSlow matching actor multiplier is not applied twice=" + multiplier);
            float before = replica.animator.clipTime;
            replica.animator.UpdateAnimation(RootDelta(replica.animator));
            Check(Math.Abs(replica.animator.clipTime - before - expected * 14f) < 0.000001f,
                "eight-frame Met loop progresses by authoritative game time=" + multiplier);
            byte[] recovered = sender.RootPacket(authority, 1, 1f);
            receiver.HandleEnemySnap(recovered);
            receiver.ApplyEnemyBodyFrame(1, replica, replicaSprite);
            replica.actor.LocalTimeScale = 0f;
            Check(Math.Abs(RootDelta(replica.animator) - BraveTime.DeltaTime) < 0.000001f,
                "new snapshot restores normal clock despite a stale local slow coroutine");
            receiver.HandleEnemySnap(packet);
            receiver.ApplyEnemyBodyFrame(1, replica, replicaSprite);
            Check(Math.Abs(RootDelta(replica.animator) - BraveTime.DeltaTime) < 0.000001f,
                "old snapshot cannot roll restored clock backward");
            replica.replica.rootPlayback.Restore();
        }

        private static void RootNativeRules()
        {
            var sender = new EtgMultiplayerPlugin();
            var receiver = new EtgMultiplayerPlugin();
            tk2dBaseSprite authoritySprite, replicaSprite;
            var authority = State(false, 4, out authoritySprite);
            var replica = State(false, 4, out replicaSprite);
            authority.animator.aiActor = authority.actor;
            replica.animator.aiActor = replica.actor;
            receiver.enemyStates[2] = replica;
            foreach (float multiplier in new[] { 0f, 0.25f, 1f, 1.25f })
            foreach (bool phantom in new[] { false, true })
            foreach (bool invariant in new[] { false, true })
            foreach (bool cap in new[] { false, true })
            {
                BraveTime.DeltaTime = 0.8f;
                GameManager.INVARIANT_DELTA_TIME = 0.3f;
                GameManager.IsBossIntro = true;
                authority.actor.IsBlackPhantom = replica.actor.IsBlackPhantom = phantom;
                authority.actor.BlackPhantomProperties.LocalTimeScaleMultiplier = replica.actor.BlackPhantomProperties.LocalTimeScaleMultiplier = 1.5f;
                authority.animator.AnimateDuringBossIntros = replica.animator.AnimateDuringBossIntros = true;
                authority.animator.OverrideTimeScale = replica.animator.OverrideTimeScale = 0.6f;
                authority.animator.ignoreTimeScale = replica.animator.ignoreTimeScale = invariant;
                authority.animator.maximumDeltaOneFrame = replica.animator.maximumDeltaOneFrame = cap;
                receiver.HandleEnemySnap(sender.RootPacket(authority, 2, multiplier));
                receiver.ApplyEnemyBodyFrame(2, replica, replicaSprite);
                replica.actor.LocalTimeScale = 0.79f;
                Check(Math.Abs(RootDelta(replica.animator) - authority.animator.NativeDelta()) < 0.000001f,
                    "native clock precedence scale=" + multiplier + " phantom=" + phantom + " invariant=" + invariant + " cap=" + cap);
            }
            GameManager.IsBossIntro = false;
            replica.replica.rootPlayback.Restore();
        }

        private static void RootOwnershipLifetime()
        {
            var plugin = new EtgMultiplayerPlugin();
            tk2dBaseSprite sprite;
            var state = State(false, 4, out sprite);
            state.animator.aiActor = state.actor;
            int onPlay = 0;
            state.animator.OnPlayAnimationCalled = delegate { onPlay++; };
            plugin.ApplyEnemyBodyFrame(3, state, sprite);
            float delta = -1f;
            Check(!ReplicaRootDeltaTimePrefix(state.animator, ref delta), "ordinary root owns delta hook after takeover");
            state.replica.rootPlayback.Restore();
            Check(ReplicaRootDeltaTimePrefix(state.animator, ref delta), "native handoff immediately releases delta hook");
            typeof(NetworkEnemyReplica).GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(state.replica, new object[0]);
            state.animator.Play(state.animator.CurrentClip, 0f, 0f);
            Check(onPlay == 1, "handoff then destruction restores original delegate exactly once");
            var cleared = State(false, 4, out sprite);
            plugin.ApplyEnemyBodyFrame(4, cleared, sprite);
            Check(ReferenceEquals(cleared.animator.aiActor, cleared.actor)
                && !ReplicaRootDeltaTimePrefix(cleared.animator, ref delta),
                "direct destruction case has an actual actor binding and active clock ownership first");
            typeof(NetworkEnemyReplica).GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(cleared.replica, new object[0]);
            Check(ReplicaRootDeltaTimePrefix(cleared.animator, ref delta), "destruction without handoff releases root mapping");
            foreach (string kind in new[] { "boss", "secret-boss", "companion", "unmarked", "child" })
            {
                var other = State(kind == "boss", 4, out sprite);
                other.actor.healthHaver.IsBoss = kind == "secret-boss";
                other.actor.companion = kind == "companion";
                if (kind == "unmarked") other.replica = null;
                if (kind == "child") other.actor.gameObject = new GameSurface();
                Check(ReferenceEquals(other.animator.aiActor, other.actor), kind + " exclusion is tested with an actual actor binding");
                plugin.ApplyEnemyBodyFrame(5, other, sprite);
                Check(ReplicaRootDeltaTimePrefix(other.animator, ref delta), kind + " retains native GetDeltaTime");
            }
        }

        private static void RootTimeStopPhase()
        {
            var sender = new EtgMultiplayerPlugin();
            var receiver = new EtgMultiplayerPlugin();
            tk2dBaseSprite authoritySprite, replicaSprite;
            var authority = RootClipState(tk2dSpriteAnimationClip.WrapMode.Once, 16, 0, 4f, 4, out authoritySprite);
            var replica = RootClipState(tk2dSpriteAnimationClip.WrapMode.Once, 16, 0, 5f, 4, out replicaSprite);
            authority.animator.aiActor = authority.actor;
            replica.animator.aiActor = replica.actor;
            receiver.enemyStates[8] = replica;
            receiver.HandleEnemySnap(sender.RootPacket(authority, 8, 1f));
            receiver.ApplyEnemyBodyFrame(8, replica, replicaSprite);
            replica.animator.Stop();
            replica.animator.clipTime = 16f;
            replica.replicaFrameNudgeAt = Time.unscaledTime;
            receiver.HandleEnemySnap(sender.RootPacket(authority, 8, 0f));
            receiver.ApplyEnemyBodyFrame(8, replica, replicaSprite);
            Check(replica.animator.Playing && replica.animator.CurrentFrame == 4,
                "entering time stop aligns and reopens a locally completed Once despite nudge cooldown");
            replica.animator.UpdateAnimation(RootDelta(replica.animator));
            Check(replica.animator.CurrentFrame == 4, "zero authoritative clock holds the restored Once frame");
            BraveTime.DeltaTime = 0.11f;
            receiver.HandleEnemySnap(sender.RootPacket(authority, 8, 1f));
            receiver.ApplyEnemyBodyFrame(8, replica, replicaSprite);
            replica.animator.UpdateAnimation(RootDelta(replica.animator));
            Check(replica.animator.CurrentFrame == 5, "time stop release continues the same Once from its held frame");
            replica.replica.rootPlayback.Restore();
        }

        private static void RootWireBoundary()
        {
            var sender = new EtgMultiplayerPlugin();
            var receiver = new EtgMultiplayerPlugin();
            tk2dBaseSprite sprite;
            var authority = State(false, 4, out sprite);
            byte[] valid = sender.RootPacket(authority, 7, 0.125f);
            Check(EnemySnapshotRecordSize == 32 && valid.Length == 40 && CompleteRootPacket(valid),
                "root clock extends records to 32 bytes and real admission accepts them");
            Check(BitConverter.ToSingle(valid, 36) == 0.125f, "host raw LocalTimeScale occupies offset 28");
            Check(EnemySnapshotChunkSize == 36 && 8 + 36 * EnemySnapshotRecordSize <= WireProtocol.MaxInnerPayload,
                "root batch capacity remains within actual datagram budget");
            foreach (int length in new[] { 36, 39, 41 })
            {
                byte[] malformed = new byte[length];
                Array.Copy(valid, malformed, Math.Min(valid.Length, malformed.Length));
                Check(!CompleteRootPacket(malformed), "packet admission rejects previous or mismatched length=" + length);
            }
            receiver.enemyStates[7] = State(false, 4, out sprite);
            receiver.HandleEnemySnap(valid);
            uint accepted = receiver.enemyStates[7].sampleSeq;
            foreach (float invalid in new[] { -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                byte[] packet = sender.RootPacket(authority, 7, invalid);
                receiver.HandleEnemySnap(packet);
                Check(receiver.enemyStates[7].sampleSeq == accepted, "invalid root multiplier does not consume accepted sequence=" + invalid);
            }
        }

        private static void BoundChildClocks()
        {
            var sender = new EtgMultiplayerPlugin();
            var receiver = new EtgMultiplayerPlugin();
            tk2dBaseSprite authoritySprite, replicaSprite;
            var authority = State(false, 4, out authoritySprite);
            var replica = State(false, 4, out replicaSprite);
            receiver.enemyStates[9] = replica;
            string[] slots = { "PhaseSpider/thorax", "Tarnisher/vfx", "DynamiteGuy/vfx" };
            int[] lengths = { 6, 12, 4 };
            float[] rates = { 7f, 10f, 6f };
            var children = new List<tk2dSpriteAnimator>();
            BraveTime.DeltaTime = 0.1f;
            for (int index = 0; index < slots.Length; index++)
            {
                var clip = new tk2dSpriteAnimationClip { fps = rates[index],
                    wrapMode = index == 1 ? tk2dSpriteAnimationClip.WrapMode.Once : tk2dSpriteAnimationClip.WrapMode.Loop,
                    frames = new tk2dSpriteAnimationFrame[lengths[index]] };
                var child = new tk2dSpriteAnimator { aiActor = replica.actor, CurrentClip = clip, ClipFps = rates[index] };
                children.Add(child);
                foreach (float scale in new[] { 0.25f, 0f, 1f })
                {
                    receiver.HandleEnemySnap(sender.RootPacket(authority, 9, scale));
                    receiver.ApplyEnemyBodyFrame(9, replica, replicaSprite);
                    replica.actor.LocalTimeScale = 0.67f;
                    float delta = RootDelta(child);
                    Check(Math.Abs(delta - authority.animator.NativeDelta()) < 0.000001f,
                        slots[index] + " bound native actor uses authoritative multiplier=" + scale);
                    float start = child.clipTime;
                    child.UpdateAnimation(delta);
                    Check(Math.Abs(child.clipTime - start - delta * rates[index]) < 0.000001f,
                        slots[index] + " retains its authored rate on the shared actor clock");
                }
            }
            var independent = new tk2dSpriteAnimator { CurrentClip = children[0].CurrentClip };
            float value = -1f;
            Check(ReplicaRootDeltaTimePrefix(independent, ref value), "Coal eyes and unattached Toadie scepter without actor retain native clock");
            independent.aiActor = new AIActor { LocalTimeScale = 0.8f };
            Check(ReplicaRootDeltaTimePrefix(independent, ref value), "different actor retains native clock");
            replica.replica.rootPlayback.Restore();
            foreach (var child in children)
                Check(ReplicaRootDeltaTimePrefix(child, ref value), "root handoff releases every animator bound to the same actor");
        }

        public static int RunRootTimeScaleTests()
        {
            foreach (float multiplier in new[] { 0f, 0.25f, 1f, 1.25f })
            foreach (bool deferred in new[] { false, true })
            {
                float selected = multiplier;
                bool pending = deferred;
                Run("clock " + selected + " pending=" + pending, delegate { RootClockPipeline(selected, pending); });
            }
            Run("native clock precedence", RootNativeRules);
            Run("root ownership lifetime", RootOwnershipLifetime);
            Run("time stop Once phase", RootTimeStopPhase);
            Run("wire boundary", RootWireBoundary);
            Run("native bound child clocks", BoundChildClocks);
            Console.WriteLine("ROOT_TIME_SCALE cases=" + cases + " checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}

public static class EnemyRootTimeScaleRunner
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunRootTimeScaleTests(); }
}
