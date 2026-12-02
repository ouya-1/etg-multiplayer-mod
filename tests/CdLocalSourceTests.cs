namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private struct Vector3 { public float x; public static Vector3 zero { get { return new Vector3(); } } }
        private static class Mathf
        {
            public static float Clamp(float value, float min, float max) { return Math.Max(min, Math.Min(value, max)); }
            public static float Round(float value) { return (float)Math.Round(value); }
        }
        private sealed class Transform { public Vector3 localPosition; }
        private sealed class Renderer { public bool enabled = true; }
        private class MonoBehaviour { public bool enabled = true; }
        private sealed class PlayParticleSystemDuringBossIntro : MonoBehaviour { }
        private sealed class AdditionalBraveLight : MonoBehaviour { }
        private sealed class tk2dSpriteAttachPoint : MonoBehaviour { }
        private sealed class PowderSkullParticleController : MonoBehaviour { }
        private sealed class Collider { public bool enabled = true; }
        private sealed class GameObject
        {
            public string name = "replica";
            public MonoBehaviour[] behaviours;
            public Collider[] colliders;
            public object behaviourDestination, colliderDestination;
            public void GetComponentsInChildren<T>(bool includeInactive, List<T> components)
            {
                if (!includeInactive) throw new Exception("spawn must include inactive children");
                if (components.Count != 0) throw new Exception("spawn kept components from previous replica");
                if (typeof(T) == typeof(Collider)) colliderDestination = components;
                else behaviourDestination = components;
                components.AddRange((T[])(typeof(T) == typeof(Collider) ? (object)colliders : behaviours));
            }
        }

        private sealed class tk2dBaseSprite : MonoBehaviour
        {
            public tk2dSpriteAnimator animator;
            public int animatorLookups;
            public readonly Renderer renderer = new Renderer();
            public readonly Transform transform = new Transform();
            public bool FlipX;
            public T GetComponent<T>() where T : class { animatorLookups++; return animator as T; }
        }
        private sealed class tk2dSpriteAnimationClip { public string name; }
        private sealed class tk2dSpriteAnimation
        {
            public tk2dSpriteAnimationClip[] clips;
            public int lookups;
            public int GetClipIdByName(string name)
            {
                lookups++;
                for (int index = 0; index < clips.Length; index++) if (clips[index].name == name) return index;
                return -1;
            }
        }
        private sealed class tk2dSpriteAnimator
        { public tk2dSpriteAnimation Library; public tk2dSpriteAnimationClip CurrentClip; public int CurrentFrame; }
        private sealed class HealthHaver { public bool IsVulnerable; }
        private sealed class RoomHandler { }
        private sealed class DungeonData { public readonly List<RoomHandler> rooms = new List<RoomHandler>(); }
        private static class Dungeonator { public sealed class Dungeon { public static bool IsGenerating; public DungeonData data; } }
        private static class Time { public static int frameCount; }
        private sealed class PlayerController
        {
            public RoomHandler CurrentRoom;
            public int characterIdentity;
            public bool IsFalling, IsStealthed, IsUsingAlternateCostume, IsPetting;
            public tk2dBaseSprite sprite;
            public HealthHaver healthHaver;
        }
        private sealed class GameManager
        {
            public static GameManager Instance;
            public PlayerController PrimaryPlayer;
            public Dungeonator.Dungeon Dungeon;
            public bool IsLoadingLevel, IsFoyer;
        }
        private static class CompatShadowCharacter { public static bool IsCustomIdentity(int id) { return id == 43; } }
        private sealed class AIActor
        {
            public enum ActorState { Inactive, Normal }
            public ActorState State;
            public bool IsGone = true;
        }
        private sealed class BossFrame { public byte flags; }
        private sealed class EnemyState
        {
            public AIActor actor;
            public bool clientTerminal;
            public byte hostSnapShadow = 255, hostSnapFlags, hostSnapClip, hostSnapFrame, hostSnapBeamHold;
            public short hostSnapQuantX, hostSnapQuantY;
            public float hostSnapHeight, hostSnapClipFps, hostSnapTimeScale = 1f;
            public EnemyGunPose hostSnapGunPose;
            public uint sampleSeq;
        }

        private int replicaStrictOffCount, bossReplicaAwakened, bossReplicaGoneCleared;
        private bool replicaStrictOff, pendingStartSeen, sessionStarted = true, lastLocalValid;
        private float followLoadTimer = -1f;
        private Vector3 lastLocalPos;
        private int bodyHiddenSamples, bodyHiddenInvulnSamples;
        private readonly tk2dSpriteAnimation PilotPoseLibrary = new tk2dSpriteAnimation();
        private byte[] captured;
        private void BroadcastWorldPacket(byte[] packet) { captured = packet; }
        private void LogBoth(string message) { }
        private bool TryGetLocalPlayerPosition(out Vector3 position) { position = Vector3.zero; return true; }
        private bool GhostWantsShip() { return false; }
        private static bool LocalMetalSkinActive(PlayerController player) { return false; }

        private static int checks, failures;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
        }

        private void CheckSnapshots()
        {
            var records = new List<KeyValuePair<int, EnemyState>>();
            var state = new EnemyState { hostSnapShadow = 12, hostSnapHeight = -2.5f, hostSnapClipFps = 11.5f,
                hostSnapFlags = 67, hostSnapQuantY = -64, hostSnapClip = 9, hostSnapFrame = 5 };
            var baseline = new EtgMultiplayerPlugin();
            byte[] first = null;
            for (int sample = 0; sample < 3; sample++)
            {
                records.Clear();
                records.Add(new KeyValuePair<int, EnemyState>(100 + sample, state));
                BroadcastEnemySnapshotChunk(records, 0, 1);
                baseline.BroadcastBaselineChunk(records, 0, 1);
                byte[] expected = baseline.captured;
                bool equal = captured.Length == expected.Length;
                for (int index = 0; equal && index < expected.Length; index++) equal = captured[index] == expected[index];
                Check(equal && EnemySnapWire.IsCompletePacket(captured, ProtocolRevision), "EnemySnap baseline byte parity " + sample);
                if (sample == 0)
                {
                    first = captured;
                    state.hostSnapShadow = 255; state.hostSnapHeight = 3.25f; state.hostSnapClipFps = 0f;
                    state.hostSnapBeamHold = 1; state.hostSnapTimeScale = 0.5f; state.hostSnapQuantX = -178;
                }
                else if (sample == 1)
                {
                    Check(ReferenceEquals(first, captured), "different optional masks reuse equal-length EnemySnap buffer");
                    state.hostSnapGunPose = new EnemyGunPose { flags = EnemyGunPose.Present, rotation = 170 };
                }
                else Check(first.Length != captured.Length, "different EnemySnap length uses exact-sized buffer");
            }
            for (int warmup = 0; warmup < 4096; warmup++) BroadcastEnemySnapshotChunk(records, 0, 1);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int sample = 0; sample < 20000; sample++) BroadcastEnemySnapshotChunk(records, 0, 1);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Check(allocated == 0, "warmed EnemySnap encoder allocates zero bytes");
            Console.WriteLine("CD_LOCAL_ENEMYSNAP allocations={0} samples=20000", allocated);
        }

        private void CheckPoseAndRoomCaches()
        {
            var idle = new tk2dSpriteAnimationClip { name = "idle" };
            var walk = new tk2dSpriteAnimationClip { name = "walk" };
            var animator = new tk2dSpriteAnimator { CurrentClip = idle,
                Library = new tk2dSpriteAnimation { clips = new[] { idle, walk } } };
            var originalSprite = new tk2dBaseSprite { animator = animator };
            var player = new PlayerController { sprite = originalSprite, CurrentRoom = new RoomHandler() };
            var data = new DungeonData();
            data.rooms.Add(player.CurrentRoom);
            GameManager.Instance = new GameManager { PrimaryPlayer = player, Dungeon = new Dungeonator.Dungeon { data = data } };
            PilotPoseLibrary.clips = new[] { walk, idle };
            byte flags;
            Check(SampleClip(out flags) == 0 && (flags & FlagPilotPose) == 0, "native initial clip index");
            player.characterIdentity = 43;
            Check(SampleClip(out flags) == 1 && (flags & FlagPilotPose) != 0, "same clip switches to Pilot indexing");
            Check(SampleClip(out flags) == 1 && PilotPoseLibrary.lookups == 1 && originalSprite.animatorLookups == 1,
                "stable Pilot pose reuses the animator and clip lookup");
            PilotPoseLibrary.clips = new[] { idle, walk };
            Check(SampleClip(out flags) == 0 && PilotPoseLibrary.lookups == 2, "Pilot clips array change refreshes index");
            animator.CurrentClip = new tk2dSpriteAnimationClip { name = "custom-only" };
            Check(SampleClip(out flags) == 255, "unmapped custom clip retains sentinel");
            animator.CurrentClip = walk;
            player.characterIdentity = 0;
            Check(SampleClip(out flags) == 1 && (flags & FlagPilotPose) == 0, "return to native indexing");
            animator.Library = new tk2dSpriteAnimation { clips = new[] { walk, idle } };
            Check(SampleClip(out flags) == 0, "native library change refreshes identical clip");
            animator.CurrentClip = idle;
            Check(SampleClip(out flags) == 1, "native clip change refreshes same library");
            player.sprite = new tk2dBaseSprite { animator = new tk2dSpriteAnimator { Library = animator.Library, CurrentClip = walk } };
            Check(SampleClip(out flags) == 0 && player.sprite.animatorLookups == 1, "sprite switch reads its own animator");

            Check(CanCreateEnemyDummies() && ReferenceEquals(enemyDummiesRooms, data.rooms), "live room populates readiness cache");
            GameManager.Instance.IsFoyer = true;
            Check(!CanCreateEnemyDummies() && RoomCacheReleased(), "Foyer releases room cache in session");
            GameManager.Instance.IsFoyer = false;
            Check(CanCreateEnemyDummies() && ReferenceEquals(enemyDummiesRoom, player.CurrentRoom), "reentering floor reacquires same-frame room");
            GameManager.Instance.IsFoyer = true; sessionStarted = false;
            Check(CanCreateEnemyDummies() && RoomCacheReleased(), "Foyer releases room cache before lobby early return");
            GameManager.Instance.IsFoyer = false; sessionStarted = true;
            CanCreateEnemyDummies();
            ClearEnemies();
            Check(RoomCacheReleased() && localPoseSprite == null && localPoseAnimator == null && localPoseClip == null && localPoseClips == null,
                "ClearEnemies releases all room and pose references");
            Check(SampleClip(out flags) == 0 && player.sprite.animatorLookups == 2, "first pose after clear reacquires animator");
        }

        private bool RoomCacheReleased() { return enemyDummiesFrame == -1 && enemyDummiesRoom == null && enemyDummiesRooms == null; }

        private void CheckBossAndSpawn()
        {
            for (byte flags = 0; flags < 8; flags++)
            {
                var frame = new BossFrame { flags = flags };
                var live = new EnemyState { actor = new AIActor() };
                ApplyBossAwake(live, frame);
                bool awakens = (flags & 3) != 0;
                Check((live.actor.State == AIActor.ActorState.Normal) == awakens && live.actor.IsGone != awakens,
                    "live boss flags " + flags);
                var terminal = new EnemyState { actor = new AIActor(), clientTerminal = true };
                ApplyBossAwake(terminal, frame);
                Check(terminal.actor.State == AIActor.ActorState.Inactive && terminal.actor.IsGone, "terminal boss flags " + flags);
            }
            Check(bossReplicaAwakened == 6 && bossReplicaGoneCleared == 6, "terminal Boss contributes no wake counters");

            var replica = new GameObject { behaviours = new MonoBehaviour[] { new MonoBehaviour(), new tk2dBaseSprite(),
                new PlayParticleSystemDuringBossIntro(), new AdditionalBraveLight(), new tk2dSpriteAttachPoint(),
                new PowderSkullParticleController() }, colliders = new[] { new Collider(), new Collider() } };
            PrepareSpawn(replica);
            for (int component = 0; component < replica.behaviours.Length; component++)
                Check(replica.behaviours[component].enabled == (component != 0), "normal replica behaviour " + component);
            Check(!replica.colliders[0].enabled && !replica.colliders[1].enabled, "normal replica disables both colliders");
            var strict = new GameObject { behaviours = new MonoBehaviour[] { replica.behaviours[1], replica.behaviours[2] },
                colliders = new[] { new Collider() } };
            replicaStrictOff = true;
            PrepareSpawn(strict);
            Check(replicaStrictOffCount == 2 && !strict.behaviours[0].enabled && !strict.behaviours[1].enabled
                && !strict.colliders[0].enabled, "strict-off disables exempt behaviours and collider");
            Check(ReferenceEquals(replica.behaviourDestination, strict.behaviourDestination) && enemySpawnBehaviours.Count == 0,
                "spawn reuses and clears behaviour list");
            Check(ReferenceEquals(replica.colliderDestination, strict.colliderDestination) && enemySpawnColliders.Count == 0,
                "spawn reuses and clears collider list");
        }

        public static void RunCdLocal()
        {
            var plugin = new EtgMultiplayerPlugin();
            plugin.CheckSnapshots();
            plugin.CheckPoseAndRoomCaches();
            plugin.CheckBossAndSpawn();
            Console.WriteLine("CD_LOCAL_SOURCE checks={0} failures={1} native=false", checks, failures);
            if (failures != 0) throw new Exception("C local source regression");
        }
    }
}
