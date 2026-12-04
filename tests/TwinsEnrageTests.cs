using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = 255;
        private sealed class EnemyState { public AIActor actor; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private bool HasLiveBosses { get { return enemyStates.Count != 0; } }
        private Dictionary<int, EnemyState> hostBossCandidates { get { return enemyStates; } }
        private readonly HashSet<int> tombstones = new HashSet<int>();
        private readonly List<byte[]> packets = new List<byte[]>();
        private bool IsClient;
        private static int checks, failures;
        private void LogBoth(string message) { }
        private bool BroadcastWorldPacket(byte[] data) { packets.Add(data); return true; }
        private bool IsEnemyTombstoned(int id) { return tombstones.Contains(id); }

        internal static GameObject FacePrefab()
        {
            var prefab = new GameObject("VFX_Bullet_Bro_Rage 2");
            var hold = new tk2dSpriteAnimationClip { name = "rage_face_vfx", fps = 11f,
                frames = new object[11], loopStart = 9, wrapMode = tk2dSpriteAnimationClip.WrapMode.LoopSection };
            var exit = new tk2dSpriteAnimationClip { name = "rage_face_vfx_out", fps = 12f,
                frames = new object[5], wrapMode = tk2dSpriteAnimationClip.WrapMode.Once };
            prefab.Add(new tk2dSpriteAnimator { Library = new tk2dSpriteAnimation { clips = new[] { hold, exit } },
                CurrentClip = hold, ClipTimeSeconds = 0f });
            return prefab;
        }

        private static AIActor Actor()
        {
            var root = new GameObject("BulletBrosSmiley");
            var actor = root.Add(new AIActor());
            actor.sprite = root.Add(new tk2dBaseSprite());
            root.Add(new BroController { enrageVfx = new GameObject("aura"), overheadVfx = FacePrefab(), enrageVfxTransform = root.transform });
            return actor;
        }

        private static EtgMultiplayerPlugin Host(float elapsed, float clipTime, bool face)
        {
            var host = new EtgMultiplayerPlugin();
            var actor = Actor();
            host.enemyStates[0] = new EnemyState { actor = actor };
            var bro = actor.GetComponent<BroController>();
            bro.m_isEnraged = true;
            bro.m_overheadVfxTimer = elapsed;
            if (face)
            {
                bro.m_overheadVfxInstance = actor.PlayEffectOnActor(bro.overheadVfx, new Vector3(), true, true);
                bro.m_overheadVfxInstance.GetComponent<tk2dSpriteAnimator>().ClipTimeSeconds = clipTime;
            }
            Time.unscaledTime = 10f;
            BraveTime.DeltaTime = 0f;
            return host;
        }

        private static EtgMultiplayerPlugin Client(bool bind)
        {
            var client = new EtgMultiplayerPlugin { IsClient = true };
            if (bind) client.enemyStates[0] = new EnemyState { actor = Actor() };
            return client;
        }

        private byte[] Sample(float wallAdvance)
        {
            Time.unscaledTime += wallAdvance;
            TickBossActorVisuals(0f);
            return packets[packets.Count - 1];
        }

        private void Deliver(byte[] packet)
        {
            HandleBossActorVisual(packet);
            Advance(0f, 0f);
        }

        private void Advance(float wall, float game)
        {
            Time.unscaledTime += wall;
            BraveTime.DeltaTime = game;
            TickClientBossActorVisuals();
        }

        private GameObject Face { get { return enemyStates[0].actor.lastEffect; } }
        private static void Check(bool value, string label)
        { checks++; if (!value) { failures++; Console.WriteLine("FAIL: " + label); } }
        private static bool Near(float left, float right) { return Math.Abs(left - right) < .0001f; }
        private static void Run(string name, Action test)
        {
            try { test(); }
            catch (Exception error) { failures++; Console.WriteLine("FAIL: " + name + " threw " + error); }
        }

        private static void MidClip()
        {
            foreach (float phase in new[] { .5f, 1.2f })
            {
                var host = Host(phase, phase, true);
                var client = Client(true);
                client.Deliver(host.Sample(0f));
                var source = host.enemyStates[0].actor.GetComponent<BroController>().m_overheadVfxInstance.GetComponent<tk2dSpriteAnimator>();
                Check(client.Face != null, "mid-clip snapshot creates the visible face");
                Check(client.Face.GetComponent<tk2dSpriteAnimator>().CurrentFrame == source.CurrentFrame, "mid-clip snapshot seeks actual prefix or loop-section frame: " + phase);
                Check(client.Face.GetComponent<tk2dSpriteAnimator>().VisibleFrame == source.CurrentFrame, "mid-clip snapshot immediately displays actual loop-section sprite: " + phase);
                Check(Near(client.bossActorVisuals[0].overheadElapsed, phase), "mid-clip snapshot preserves native elapsed time: " + phase);
                Check(client.bossActorVisualBodySpawned == 1, "mid-clip snapshot preserves persistent aura");
            }
        }

        private static void FinishedFirstPacket()
        {
            var host = Host(4f, 0f, false);
            var client = Client(true);
            byte[] first = host.Sample(0f);
            client.Deliver(first);
            Check(client.enemyStates[0].actor.effectCalls == 0, "first snapshot after face end does not recreate it");
            Check(client.bossActorVisualBodySpawned == 1 && client.bossActorVisuals[0].body != null, "completed face leaves the persistent aura active");
            client.Deliver(host.Sample(.6f));
            Check(client.enemyStates[0].actor.effectCalls == 0, "same-sequence persistent heartbeat never creates a finished face");
            Check(client.bossActorVisualBodySpawned == 1, "same-sequence heartbeat does not duplicate aura");
        }

        private static void ExitAndRetirement()
        {
            var host = Host(1.4f, 1.4f, true);
            var client = Client(true);
            byte[] hold = host.Sample(0f);
            var bro = host.enemyStates[0].actor.GetComponent<BroController>();
            GameObject nativeFace = bro.m_overheadVfxInstance;
            var nativeAnimator = nativeFace.GetComponent<tk2dSpriteAnimator>();
            nativeAnimator.PlayAndDestroyObject("rage_face_vfx_out");
            nativeAnimator.ClipTimeSeconds = .25f;
            bro.m_overheadVfxInstance = null;
            bro.m_overheadVfxTimer = 1.8f;
            byte[] exit = host.Sample(.3f);
            Check(BossActorVisualWire.ReadSequence(exit) != BossActorVisualWire.ReadSequence(hold), "native out phase creates a new ordered state");
            client.Deliver(exit);
            Check(client.Face != null && client.Face.GetComponent<tk2dSpriteAnimator>().CurrentClip.name == "rage_face_vfx_out", "first snapshot during out selects out clip despite cleared native field");
            Check(client.Face.GetComponent<tk2dSpriteAnimator>().CurrentFrame == 3, "first out snapshot seeks frame three");
            Check(client.Face.GetComponent<tk2dSpriteAnimator>().VisibleFrame == 3, "first out snapshot displays frame three immediately");
            client.Face.GetComponent<tk2dSpriteAnimator>().Start();
            Check(client.Face.GetComponent<tk2dSpriteAnimator>().CurrentClip.name == "rage_face_vfx_out", "late Unity Start does not restart default hold clip");
            Check(client.Face.GetComponent<tk2dSpriteAnimator>().endCalls == 1, "out snapshot installs destruction once");
            client.Deliver(exit);
            Check(client.Face.GetComponent<tk2dSpriteAnimator>().endCalls == 1, "same out snapshot does not duplicate destruction callback");
            GameObject clientFace = client.Face;
            client.Deliver(hold);
            Check(clientFace.GetComponent<tk2dSpriteAnimator>().CurrentClip.name == "rage_face_vfx_out", "late pre-out snapshot cannot rewind phase");
            UnityEngine.Object.Destroy(nativeFace);
            bro.m_overheadVfxTimer = 2.1f;
            byte[] gone = host.Sample(.3f);
            client.Deliver(gone);
            Check(clientFace == null, "authoritative destruction retires client out object");
            Check(client.bossActorVisuals[0].body != null, "authoritative face destruction preserves aura");
            var late = Client(true);
            late.Deliver(gone);
            Check(late.enemyStates[0].actor.effectCalls == 0, "first packet after native out destruction has no face");
        }

        private static void RefreshAndClock()
        {
            var host = Host(.5f, .5f, true);
            var client = Client(true);
            byte[] initial = host.Sample(0f);
            client.Deliver(initial);
            client.Advance(20f, 0f);
            Check(client.Face.GetComponent<tk2dSpriteAnimator>().endCalls == 0, "pause keeps face after twenty wall seconds");
            client.Advance(1f, .25f);
            float elapsed = client.bossActorVisuals[0].overheadElapsed;
            client.Deliver(initial);
            Check(Near(client.bossActorVisuals[0].overheadElapsed, elapsed), "same sequence never rewinds elapsed time");
            var bro = host.enemyStates[0].actor.GetComponent<BroController>();
            bro.m_overheadVfxTimer = 1f;
            bro.m_overheadVfxInstance.GetComponent<tk2dSpriteAnimator>().ClipTimeSeconds = 1f;
            byte[] refresh = host.Sample(.6f);
            Check(BossActorVisualWire.ReadSequence(refresh) != BossActorVisualWire.ReadSequence(initial), "advanced face sample receives a new sequence");
            client.Deliver(refresh);
            Check(Near(client.bossActorVisuals[0].overheadElapsed, 1f), "fresh face sample corrects local elapsed drift");
            client.Advance(1f, .25f); client.Advance(1f, .25f);
            Check(client.Face.GetComponent<tk2dSpriteAnimator>().endCalls == 0, "slow motion retains strict 1.5 game-second threshold");
            client.Advance(.1f, .01f);
            Check(client.Face.GetComponent<tk2dSpriteAnimator>().endCalls == 1, "crossing threshold plays native out clip once");
            GameObject face = client.Face;
            client.ClearBossActorVisuals();
            Check(face == null && client.bossActorVisuals.Count == 0, "clear during out destroys retained exit object");
            Check(bro.m_isEnraged && Near(bro.m_overheadVfxTimer, 1f), "sampling leaves native controller state unchanged");
            host.ClearBossActorVisuals();
            Check(bro.m_overheadVfxInstance != null, "host clear never destroys native sampled face");
        }

        private static void StateBeforeActor()
        {
            var host = Host(.5f, .5f, true);
            var client = Client(false);
            byte[] initial = host.Sample(0f);
            client.Deliver(initial);
            Check(!client.IsEnemyTombstoned(0) && client.bossActorVisuals.ContainsKey(0)
                && !client.bossActorVisuals[0].actorBound, "unburied state before actor remains available for binding");
            client.Advance(1f, .25f);
            client.enemyStates[0] = new EnemyState { actor = Actor() };
            client.Deliver(initial);
            Check(client.Face != null && client.Face.GetComponent<tk2dSpriteAnimator>().CurrentFrame == 8, "state before actor retains and advances face playback for later binding");
            Check(client.bossActorVisualBodySpawned == 1, "state before actor later creates aura");
            var ended = Client(false);
            ended.Deliver(initial);
            ended.Advance(1f, 1.01f);
            ended.Advance(.5f, .5f);
            ended.enemyStates[0] = new EnemyState { actor = Actor() };
            ended.Advance(0f, 0f);
            Check(ended.enemyStates[0].actor.effectCalls == 0 && ended.bossActorVisualBodySpawned == 1, "late actor binding after predicted out end creates only aura");
            var removed = Client(false);
            removed.Deliver(initial);
            removed.DropBossActorVisual(0);
            Check(removed.bossActorVisuals.Count == 0, "explicit entity removal clears unbound state");
            GameObject face = client.Face;
            client.enemyStates.Clear();
            client.Advance(0f, 0f);
            Check(face == null && client.bossActorVisuals.Count == 0, "bound actor removal clears objects and state");
        }

        private static void TombstonedRemovalRejectsLateState()
        {
            foreach (bool bound in new[] { false, true })
            {
                var host = Host(.5f, .5f, true);
                var client = Client(bound);
                byte[] initial = host.Sample(0f);
                client.Deliver(initial);
                var state = client.bossActorVisuals[0];
                GameObject body = state.body;
                GameObject face = state.overhead;
                Check(state.actorBound == bound, "terminal fixture starts with expected actor binding: " + bound);
                client.tombstones.Add(0);
                client.DropBossActorVisual(0);
                client.enemyStates.Remove(0);
                Check(client.IsEnemyTombstoned(0) && !client.enemyStates.ContainsKey(0)
                    && client.bossActorVisuals.Count == 0 && body == null && face == null,
                    "terminal removes actor and visuals while retaining tombstone: " + bound);
                long received = client.bossActorVisualReceived;
                long bodySpawns = client.bossActorVisualBodySpawned;
                long faceSpawns = client.bossActorVisualOverheadSpawned;
                byte[] newer = BossActorVisualWire.Build(BossActorVisualWire.BroEnrage,
                    true, 0, BossActorVisualWire.ReadSequence(initial) + 1, ProtocolRevision,
                    BossActorVisualWire.FaceHold, .75f, .75f);
                foreach (byte[] late in new[] { initial, newer })
                {
                    client.HandleBossActorVisual(late);
                    Check(client.bossActorVisuals.Count == 0,
                        "late D0 cannot rebuild unbound active entry after terminal: " + bound);
                }
                for (int tick = 0; tick < 600; tick++) client.Advance(1f / 60f, 1f / 60f);
                Check(client.bossActorVisuals.Count == 0,
                    "terminal entry stays absent after 600 client ticks: " + bound);
                Check(client.bossActorVisualReceived == received
                    && client.bossActorVisualBodySpawned == bodySpawns
                    && client.bossActorVisualOverheadSpawned == faceSpawns,
                    "rejected terminal packets do not count as received or spawn visuals: " + bound);
            }
        }

        private static void NaturalExitAndOff()
        {
            var host = Host(1.5f, 1.5f, true);
            var client = Client(true);
            byte[] hold = host.Sample(0f);
            client.Deliver(hold);
            client.Advance(.1f, .01f);
            var face = client.Face;
            var animator = face.GetComponent<tk2dSpriteAnimator>();
            Check(animator.endCalls == 1, "local game clock arms natural out destruction");
            animator.UpdateAnimation(.25f);
            Check(face != null && animator.CurrentFrame == 3, "out remains visible through its actual middle frame");
            animator.UpdateAnimation(.25f);
            client.Advance(.5f, .5f);
            Check(face == null && client.bossActorVisualBodySpawned == 1, "native once completion destroys face and preserves aura");
            Check(ReferenceEquals(client.bossActorVisuals[0].overhead, null), "out completion releases object reference before native pool return");
            client.Deliver(hold);
            Check(client.bossActorVisualOverheadSpawned == 1, "same-sequence hold heartbeat cannot replay completed local out");
            host.enemyStates[0].actor.GetComponent<BroController>().m_isEnraged = false;
            client.Deliver(host.Sample(.1f));
            Check(client.bossActorVisuals[0].body == null && !client.bossActorVisuals[0].active, "deactivation removes aura after face already ended");
            var outClient = Client(true);
            host.enemyStates[0].actor.GetComponent<BroController>().m_isEnraged = true;
            outClient.Deliver(host.Sample(.1f));
            outClient.Advance(.1f, .01f);
            var outFace = outClient.Face;
            outClient.DropBossActorVisual(0);
            Check(outFace == null && outClient.bossActorVisuals.Count == 0, "entity removal during out destroys the retained exit object");
        }

        private static void NewerOutCorrectsLocalCompletion()
        {
            var host = Host(1.5f, 1.5f, true);
            var client = Client(true);
            client.Deliver(host.Sample(0f));
            client.Advance(.1f, .01f);
            client.Face.GetComponent<tk2dSpriteAnimator>().UpdateAnimation(.5f);
            var bro = host.enemyStates[0].actor.GetComponent<BroController>();
            var nativeAnimator = bro.m_overheadVfxInstance.GetComponent<tk2dSpriteAnimator>();
            nativeAnimator.PlayAndDestroyObject("rage_face_vfx_out");
            nativeAnimator.ClipTimeSeconds = .25f;
            bro.m_overheadVfxInstance = null;
            bro.m_overheadVfxTimer = 1.8f;
            client.Deliver(host.Sample(.3f));
            Check(client.Face != null && client.enemyStates[0].actor.effectCalls == 2, "newer actual out snapshot repairs premature local completion");
            Check(client.Face.GetComponent<tk2dSpriteAnimator>().VisibleFrame == 3, "repaired out seeks current authoritative sprite");
        }

        private static void PooledFaceReusedBeforeNextTick()
        {
            foreach (bool observeOut in new[] { false, true })
            foreach (bool otherClip in new[] { false, true })
            {
                var host = Host(1.5f, 1.5f, true);
                var client = Client(true);
                client.Deliver(host.Sample(0f));
                var bro = host.enemyStates[0].actor.GetComponent<BroController>();
                var pooledFace = bro.m_overheadVfxInstance;
                pooledFace.pooled = true;
                var animator = pooledFace.GetComponent<tk2dSpriteAnimator>();
                animator.PlayAndDestroyObject("rage_face_vfx_out");
                bro.m_overheadVfxInstance = null;
                bro.m_overheadVfxTimer = 1.6f;
                if (observeOut)
                {
                    byte[] exit = host.Sample(.01f);
                    Check(BossActorVisualWire.ReadFacePhase(exit) == 2, "live out is observed before send cadence expires");
                    client.Deliver(exit);
                }
                GameObject oldClientFace = client.Face;
                animator.UpdateAnimation(.5f);
                Check(pooledFace != null && !pooledFace.activeInHierarchy && !animator.Playing,
                    "actual once completion returns reusable object to pool");
                pooledFace.activeInHierarchy = true;
                animator.Start();
                if (otherClip)
                    animator.Play(new tk2dSpriteAnimationClip { name = "other_vfx", frames = new object[3], fps = 10f }, .1f, 10f);
                tk2dSpriteAnimationClip reusedClip = animator.CurrentClip;
                int sent = host.packets.Count;
                byte[] retired = host.Sample(.01f);
                string label = " observedOut=" + observeOut + " otherClip=" + otherClip;
                Check(host.packets.Count == sent + 1 && BossActorVisualWire.ReadFacePhase(retired) == 0,
                    "pool reuse ends old face immediately before cadence" + label);
                Check(ReferenceEquals(host.bossActorVisuals[0].sampledOverhead, null),
                    "pool reuse releases old sampled reference" + label);
                client.Deliver(retired);
                Check(oldClientFace == null && client.bossActorVisuals[0].body != null,
                    "pool reuse retires old client face while retaining aura" + label);
                Check(pooledFace.activeInHierarchy && animator.Playing && animator.CurrentClip == reusedClip,
                    "old host sampling does not stop or destroy new pool borrower" + label);
                var late = Client(true);
                late.Deliver(retired);
                Check(late.enemyStates[0].actor.effectCalls == 0 && late.bossActorVisualBodySpawned == 1,
                    "late client never replays another pool borrower's face" + label);
                byte[] heartbeat = host.Sample(.6f);
                Check(BossActorVisualWire.ReadFacePhase(heartbeat) == 0
                    && BossActorVisualWire.ReadSequence(heartbeat) == BossActorVisualWire.ReadSequence(retired),
                    "released pool borrower cannot reenter later heartbeat" + label);
            }
        }

        private static void OutEndpointBeforeCadence()
        {
            foreach (string endpoint in new[] { "stopped", "inactive", "different-clip" })
            {
                var host = Host(1.5f, 1.5f, true);
                host.Sample(0f);
                var bro = host.enemyStates[0].actor.GetComponent<BroController>();
                var face = bro.m_overheadVfxInstance;
                face.pooled = true;
                var animator = face.GetComponent<tk2dSpriteAnimator>();
                animator.PlayAndDestroyObject("rage_face_vfx_out");
                bro.m_overheadVfxInstance = null;
                host.Sample(.01f);
                if (endpoint == "stopped") animator.Stop();
                else if (endpoint == "inactive") SpawnManager.Despawn(face);
                else animator.Play(new tk2dSpriteAnimationClip { name = "other_vfx", frames = new object[3], fps = 10f }, .1f, 10f);
                int sent = host.packets.Count;
                byte[] retired = host.Sample(.01f);
                Check(host.packets.Count == sent + 1 && BossActorVisualWire.ReadFacePhase(retired) == 0,
                    "observed endpoint sends None before half-second cadence: " + endpoint);
                Check(ReferenceEquals(host.bossActorVisuals[0].sampledOverhead, null),
                    "observed endpoint releases reference: " + endpoint);
                face.activeInHierarchy = true;
                animator.PlayAndDestroyObject("rage_face_vfx_out");
                Check(BossActorVisualWire.ReadFacePhase(host.Sample(.6f)) == 0,
                    "released reference cannot attach to a subsequent out playback: " + endpoint);
            }
        }

        public static int Main()
        {
            Run("mid-clip", MidClip);
            Run("finished first packet", FinishedFirstPacket);
            Run("exit and retirement", ExitAndRetirement);
            Run("refresh and clock", RefreshAndClock);
            Run("state before actor", StateBeforeActor);
            Run("tombstoned removal rejects late state", TombstonedRemovalRejectsLateState);
            Run("natural exit and off", NaturalExitAndOff);
            Run("newer out correction", NewerOutCorrectsLocalCompletion);
            Run("pooled face reuse", PooledFaceReusedBeforeNextTick);
            Run("out endpoint before cadence", OutEndpointBeforeCadence);
            Console.WriteLine("Twins enrage: " + checks + " checks, " + failures + " failures.");
            return failures == 0 ? 0 : 1;
        }
    }
}
