using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2 { public static Vector2 zero { get { return new Vector2(); } } }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 one { get { return new Vector3(1f, 1f, 1f); } }
        public static Vector3 operator -(Vector3 left, Vector3 right)
        { return new Vector3(left.x - right.x, left.y - right.y, left.z - right.z); }
    }
    public class Transform
    {
        public Vector3 position, localEulerAngles, localScale;
        public static implicit operator bool(Transform value) { return value != null; }
    }
    public struct Quaternion { }
    public class GameObject
    {
        public Transform transform = new Transform();
        public T GetComponent<T>() where T : class { return null; }
    }
    public static class Time { public static float unscaledTime; }
}

public class tk2dBaseSprite { }
public enum VFXPoolType { None, All, SequentialGroups, RandomGroups, Single }
public enum VFXAlignment { Fixed, NormalAligned, VelocityAligned }
public class VFXObject
{
    public GameObject effect;
    public bool orphaned, attached = true, persistsOnDeath, usesZHeight, destructible;
    public float zHeight;
    public VFXAlignment alignment;
}
public class VFXComplex
{
    public delegate GameObject SpawnMethod(GameObject prefab, Vector3 position, Quaternion rotation, bool ignoresPools);
    public VFXObject[] effects;
}
public class VFXPool
{
    public VFXPoolType type = VFXPoolType.All;
    public VFXComplex[] effects = { new VFXComplex { effects = new VFXObject[0] } };
    public string label;
    public List<string> spawns;
    public Transform lastParent;
    public float lastAngle;
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public void SpawnAtPosition(Vector3 position, float angle, Transform anchor, Vector2? velocity,
        Vector2? normal, float? height, bool keepReferences, VFXComplex.SpawnMethod spawnMethod = null,
        tk2dBaseSprite spriteParent = null, bool ignoresPools = false)
    { lastParent = anchor; lastAngle = angle; if (spawns != null) spawns.Add(label); }
    public void RemoveDespawnedVfx() { }
}
public partial class Gun
{
    public int PickupObjectId = 550;
    public bool IsFiring, preventRotation;
    public VFXPool muzzleFlashEffects, finalMuzzleFlashEffects, CriticalMuzzleFlashEffects, reloadEffects, emptyReloadEffects;
    public Transform reloadOffset = new Transform();
    public bool usesContinuousMuzzleFlash;
    public ProjectileModule DefaultModule, singleModule;
    public ProjectileVolleyData Volley, RawSourceVolley, alternateVolley;
    public List<int> DuctTapeMergedGunIDs;
    public readonly SpawnObjectOnReloadPressed sceneSpawn = new SpawnObjectOnReloadPressed();
    public readonly ShovelGunModifier sceneDig = new ShovelGunModifier();
    public T GetComponent<T>() where T : class
    {
        if (typeof(T) == typeof(SpawnObjectOnReloadPressed)) return sceneSpawn as T;
        if (typeof(T) == typeof(ShovelGunModifier)) return sceneDig as T;
        return null;
    }
}
public partial class ProjectileModule
{
    public enum ShootStyle { Projectile, SemiAutomatic, Beam, Charged }
    public ShootStyle shootStyle;
    public ProjectileVolleyData finalVolley;
    public List<ChargeProjectile> chargeProjectiles = new List<ChargeProjectile>();
    public partial class ChargeProjectile
    {
        public float ChargeTime;
        public bool UsesOverrideMuzzleFlashVfxPool;
        public VFXPool OverrideMuzzleFlashVfxPool;
    }
}
public class ProjectileVolleyData { public List<ProjectileModule> projectiles = new List<ProjectileModule>(); }
public static class PickupObjectDatabase
{
    public static readonly Dictionary<int, Gun> Guns = new Dictionary<int, Gun>();
    public static object GetById(int id) { Gun gun; return Guns.TryGetValue(id, out gun) ? gun : null; }
}
public partial class PlayerController { public Gun CurrentGun, CurrentSecondaryGun; }
public partial class GameManager { public static GameManager Instance; public static bool HasInstance { get { return Instance != null; } } public PlayerController PrimaryPlayer; }
public class Projectile { }
public class SpawnObjectOnReloadPressed
{
    public GameObject SpawnObject = new GameObject();
    public float tossForce, DelayTime;
    public bool preventRotation;
}
public class ShovelGunModifier { public GameObject HoleVFX = new GameObject(); }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private class RemoteWeaponDescriptor { }
        private class Peer
        {
            public ushort remoteGunId;
            public ushort remoteOperationId;
            public byte remotePhase, remoteOperationFlags;
            public uint remoteMuzzleOverrideAddress;
            public readonly RemotePoseGate poseGate = new RemotePoseGate();
            public Gun gun;
        }
        private readonly Dictionary<int, RemoteGunVisual> remoteGunVisuals = new Dictionary<int, RemoteGunVisual>();
        private readonly Dictionary<int, RemoteGunVfxLease> remoteGunVfxLeases = new Dictionary<int, RemoteGunVfxLease>();
        private Peer currentPeer;
        private sealed class StockGunMap
        {
            public Gun ShadowGun(int id) { return PickupObjectDatabase.GetById(id) as Gun; }
        }
        private readonly StockGunMap pickupWireMap = new StockGunMap();
        private static ushort FromWireGunId(int id) { return (ushort)id; }
        private static ushort ToWireGunId(int id) { return (ushort)id; }
        private bool sessionStarted = true;
        private static EtgMultiplayerPlugin Instance;
        private Action<int> remoteGunVfxReplay;
        private int sceneSpawns, sceneDigs, scenePlaced;
        private Peer WeaponOwnerForSlot(int slot) { return currentPeer; }
        private void TickRemoteGunChildPresentation(int slot) { }
        private RemoteGunVfxLease RemoteGunVfxLeaseFor(int slot, GameObject go) { return remoteGunVfxLeases[slot]; }
        private Gun GunTemplateFor(Peer peer) { return peer.gun; }
        private Transform RemoteGunVfxMuzzleAnchor(RemoteGunVfxLease lease, Gun gun, bool mirrored) { return lease.go.transform; }
        private Transform RemoteGunVfxReloadAnchor(RemoteGunVfxLease lease, Transform anchor, bool mirrored) { return anchor; }
        private void ReplayRemoteLifeOrb(int slot, Peer peer, RemoteGunVisual visual) { }
        private void LogGunVfxFailure(string stage, Exception error) { throw new InvalidOperationException(stage, error); }
        private ReloadSceneSnapshot CaptureReloadSceneSnapshot(RemoteGunVfxLease lease, Gun template, RemoteGunVisual visual)
        { return new ReloadSceneSnapshot { valid = true }; }
        private void StartCoroutine(IEnumerator routine) { routine.MoveNext(); }
        private void LogReloadScene(string side, int slot, int gunId, string kind, string anchor, GameObject prefab) { }
        private IEnumerator ReplayRemoteReloadSceneSpawnRoutine(int slot, ushort gunId,
            GameObject prefab, ReloadSceneSnapshot snapshot, GameObject ghost, float delay, bool preventRotation)
        {
            sceneSpawns++;
            yield break;
        }
        private IEnumerator ReplayRemoteReloadSceneDigRoutine(int slot, ushort gunId,
            GameObject holeVfx, ReloadSceneSnapshot snapshot, GameObject ghost)
        {
            sceneDigs++;
            yield break;
        }
        private void ReplayRemoteReloadScenePlacedObject(Peer peer, int slot, RemoteGunVisual visual) { scenePlaced++; }

        private sealed class Sample
        {
            public uint sequence, payloadMarker;
            public ushort operation;
            public byte phase, flags;
        }

        private sealed class Rig
        {
            public readonly EtgMultiplayerPlugin sender = new EtgMultiplayerPlugin();
            public readonly EtgMultiplayerPlugin receiver = new EtgMultiplayerPlugin();
            public readonly List<string> spawns = new List<string>();
            public readonly Gun gun;
            private readonly Guid incarnation = Guid.NewGuid();
            private readonly WireSessionKey session = new WireSessionKey(Guid.NewGuid(), 1);
            private byte lastPhase;
            private float phaseStartedAt;
            private uint sequence;

            public Rig()
            {
                Time.unscaledTime = 10f;
                gun = new Gun {
                    muzzleFlashEffects = Pool("normal"), finalMuzzleFlashEffects = Pool("final"),
                    CriticalMuzzleFlashEffects = Pool("critical"), reloadEffects = Pool("reload"), emptyReloadEffects = Pool("empty")
                };
                receiver.currentPeer = new Peer { gun = gun };
                receiver.currentPeer.poseGate.Watermark.Reset("fixture", incarnation, session);
                GameObject visual = new GameObject();
                receiver.remoteGunVisuals[1] = new RemoteGunVisual { go = visual, body = new GameObject() };
                receiver.remoteGunVfxLeases[1] = new RemoteGunVfxLease { go = visual };
                receiver.remoteGunVfxReplay = receiver.ReplayRemoteGunVfx;
            }

            private VFXPool Pool(string label) { return new VFXPool { label = label, spawns = spawns }; }

            public void Enqueue(params byte[] kinds)
            { foreach (byte kind in kinds) sender.QueueGunVfxEvent(gun, kind); }

            public Sample Next(byte phase)
            {
                Time.unscaledTime += 0.05f;
                byte flags = sender.UpdateOperation(phase, gun, ref sender.localOperationId,
                    ref lastPhase, ref phaseStartedAt);
                flags |= sender.DrainGunVfxEvents(gun, phase);
                return new Sample { sequence = ++sequence, payloadMarker = sequence,
                    phase = phase, flags = flags, operation = sender.localOperationId };
            }

            public bool Receive(Sample sample)
            {
                Peer peer = receiver.currentPeer;
                float renderTime;
                PoseAcceptResult result = peer.poseGate.Ingest(session, incarnation, 1, 1,
                    sample.sequence, 0, false, sample.payloadMarker, 1, Time.unscaledTime, out renderTime);
                if (!result.Accepted) return false;
                peer.remoteOperationId = sample.operation;
                peer.remoteOperationFlags = sample.flags;
                peer.remotePhase = sample.phase;
                return true;
            }

            public void Draw()
            {
                RemoteGunVisual visual = receiver.remoteGunVisuals[1];
                receiver.PublishPlacedGunForFixture(1, receiver.currentPeer, visual);
            }

            public Sample Deliver(byte phase)
            {
                Sample sample = Next(phase);
                Check(Receive(sample), "new-sample-admitted");
                Draw(); Draw(); Draw();
                return sample;
            }

            public int Count(string label)
            {
                int count = 0;
                foreach (string spawn in spawns) if (spawn == label) count++;
                return count;
            }

            public string FireOrder()
            {
                List<string> fire = new List<string>();
                foreach (string spawn in spawns)
                    if (spawn == "normal" || spawn == "final" || spawn == "critical") fire.Add(spawn);
                return string.Join(",", fire.ToArray());
            }
        }

        private static int checks, failures;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }

        private static int FireCount(byte flags)
        { return (flags & FlagFireCaptured) != 0 ? ((flags & FlagShotCountMask) >> 6) + 1 : 0; }

        private static void MixedFireKinds()
        {
            byte[][] batches = {
                new byte[] { GunVfxFireNormal, GunVfxFireCritical },
                new byte[] { GunVfxFireCritical, GunVfxFireNormal },
                new byte[] { GunVfxFireNormal, GunVfxFireFinal },
                new byte[] { GunVfxFireFinal, GunVfxFireCritical },
                new byte[] { GunVfxFireCritical, GunVfxFireFinal, GunVfxFireNormal }
            };
            string[] expected = { "normal,critical", "critical,normal", "normal,final", "final,critical", "critical,final,normal" };
            for (int index = 0; index < batches.Length; index++)
            {
                Rig rig = new Rig();
                rig.Enqueue(batches[index]);
                Sample first = rig.Deliver(PhaseIdle);
                Check(FireCount(first.flags) == 1 && rig.sender.gunVfxEvents.Count == batches[index].Length - 1,
                    "mixed-first-batch-" + index);
                for (int remaining = 1; remaining < batches[index].Length; remaining++) rig.Deliver(PhaseIdle);
                Check(rig.FireOrder() == expected[index] && rig.sender.gunVfxEvents.Count == 0, "mixed-pool-order-" + index);
            }
            Rig grouped = new Rig();
            grouped.Enqueue(GunVfxFireNormal, GunVfxFireNormal, GunVfxFireCritical, GunVfxFireCritical,
                GunVfxFireCritical, GunVfxFireFinal, GunVfxFireNormal);
            int[] counts = { 2, 3, 1, 1 };
            for (int index = 0; index < counts.Length; index++)
                Check(FireCount(grouped.Deliver(PhaseFire).flags) == counts[index], "group-count-" + index);
            Check(grouped.FireOrder() == "normal,normal,critical,critical,critical,final,normal", "group-order-preserved");
        }

        private static void BudgetAndOperations()
        {
            Rig rig = new Rig();
            rig.Enqueue(GunVfxFireFinal, GunVfxFireFinal, GunVfxFireFinal, GunVfxFireFinal, GunVfxFireFinal, GunVfxFireFinal);
            Sample first = rig.Deliver(PhaseIdle), second = rig.Deliver(PhaseIdle);
            Check(FireCount(first.flags) == 4 && FireCount(second.flags) == 2 && rig.Count("final") == 6, "four-per-sample-budget");
            Check(first.operation != 0 && second.operation == first.operation + 1, "non-reload-operation-advances");
            Check((first.flags & 3) == 0 && (second.flags & 3) == 0, "drain-keeps-operation-edge-bits");
            Sample empty = rig.Deliver(PhaseIdle);
            Check(empty.flags == 0 && empty.operation == second.operation && rig.Count("final") == 6, "empty-sample-no-fire");
            rig.sender.localOperationId = ushort.MaxValue;
            rig.Enqueue(GunVfxFireNormal);
            Check(rig.Next(PhaseIdle).operation == 1, "operation-wrap-keeps-nonzero");
            Rig totalBudget = new Rig();
            totalBudget.Enqueue(GunVfxReloadNormal, GunVfxFireNormal, GunVfxFireNormal, GunVfxFireNormal, GunVfxFireNormal);
            Sample budget = totalBudget.Next(PhaseReload);
            Check(FireCount(budget.flags) == 3 && totalBudget.sender.gunVfxEvents.Count == 1, "reload-consumes-event-budget");
        }

        private static void ReloadSameFlags()
        {
            Rig rig = new Rig();
            rig.Enqueue(GunVfxFireNormal, GunVfxFireNormal, GunVfxFireNormal, GunVfxFireNormal,
                GunVfxFireNormal, GunVfxFireNormal, GunVfxFireNormal, GunVfxFireNormal);
            Sample first = rig.Deliver(PhaseReload), second = rig.Deliver(PhaseReload);
            Check(first.operation == second.operation && first.operation != 0, "reload-operation-not-bumped");
            Check(FireCount(first.flags) == 4 && FireCount(second.flags) == 4 && rig.Count("normal") == 8,
                "reload-identical-batches-both-rendered");
            Check(rig.Count("reload") == 1 && rig.receiver.scenePlaced == 1, "reload-side-effects-once");
            Check(!rig.Receive(second), "duplicate-pose-rejected");
            rig.Draw();
            Check(rig.Count("normal") == 8, "duplicate-render-no-new-fire");
            Sample revision = new Sample { sequence = second.sequence, payloadMarker = 200,
                phase = second.phase, operation = second.operation, flags = second.flags };
            Check(rig.Receive(revision), "same-sample-revision-admitted");
            rig.Draw(); rig.Draw();
            Check(rig.Count("normal") == 8 && rig.Count("reload") == 1, "same-sample-revision-no-double-fire");
            rig.Enqueue(GunVfxFireNormal);
            rig.Deliver(PhaseReload);
            Check(rig.Count("normal") == 9 && rig.Count("reload") == 1, "reload-next-batch-after-revision");
        }

        private static void ReloadMixedAndScene()
        {
            Rig rig = new Rig();
            rig.Enqueue(GunVfxFireNormal, GunVfxFireCritical, GunVfxReloadEmpty);
            rig.sender.reloadScenePendingGun = rig.gun;
            rig.sender.reloadScenePendingBits = 3;
            Sample first = rig.Deliver(PhaseReload);
            Check(FireCount(first.flags) == 1 && (first.flags & FlagEmptyReload) != 0
                && rig.sender.gunVfxEvents.Count == 1, "reload-event-not-blocked-by-fire-class");
            Check(rig.Count("empty") == 1 && rig.Count("reload") == 0 && rig.receiver.scenePlaced == 1,
                "empty-reload-pool-once");
            Check(rig.sender.reloadScenePendingBits == 3 && rig.receiver.sceneSpawns == 0 && rig.receiver.sceneDigs == 0,
                "scene-pending-not-count-bits");
            Sample second = rig.Deliver(PhaseReload);
            Check(second.operation == first.operation && rig.FireOrder() == "normal,critical", "reload-mixed-pool-order");
            Check(rig.sender.reloadScenePendingBits == 3 && rig.sender.reloadSceneDeferred == 2,
                "scene-deferred-through-both-fire-batches");
            Sample scene = rig.Deliver(PhaseReload);
            Check((scene.flags & FlagFireCaptured) == 0 && (scene.flags & FlagShotCountMask) == FlagShotCountMask
                && rig.sender.reloadScenePendingBits == 0, "scene-published-after-fire");
            Check(rig.receiver.sceneSpawns == 1 && rig.receiver.sceneDigs == 1 && rig.receiver.scenePlaced == 1
                && rig.Count("empty") == 1, "scene-and-reload-dedup-preserved");
            Rig mixedReload = new Rig();
            mixedReload.Enqueue(GunVfxReloadEmpty, GunVfxFireFinal, GunVfxReloadNormal);
            Check((mixedReload.Deliver(PhaseReload).flags & FlagEmptyReload) == 0
                && mixedReload.Count("reload") == 1, "mixed-reload-pools-retain-normal-selection");
            Rig firing = new Rig();
            firing.sender.reloadScenePendingGun = firing.gun;
            firing.sender.reloadScenePendingBits = 1;
            Check((firing.Next(PhaseFire).flags & FlagShotCountMask) == 0 && firing.sender.reloadScenePendingBits == 1,
                "native-fire-phase-keeps-scene-pending");
            Check((firing.Next(PhaseIdle).flags & (1 << GunVfxReloadSceneSpawnOnReload)) != 0,
                "idle-publishes-scene-pending");
        }

        private static void OldGunAndQueueCapacity()
        {
            Rig rig = new Rig();
            Gun old = new Gun();
            rig.sender.QueueGunVfxEvent(old, GunVfxFireCritical);
            rig.Enqueue(GunVfxFireNormal, GunVfxFireFinal);
            rig.sender.QueueGunVfxEvent(old, GunVfxReloadEmpty);
            rig.Deliver(PhaseIdle); rig.Deliver(PhaseIdle);
            Check(rig.FireOrder() == "normal,final" && rig.sender.gunVfxDropped == 2
                && rig.sender.gunVfxEvents.Count == 0, "old-gun-events-dropped");
            rig.sender.reloadScenePendingGun = old;
            rig.sender.reloadScenePendingBits = 3;
            rig.Enqueue(GunVfxFireNormal);
            Sample sample = rig.Next(PhaseIdle);
            Check(FireCount(sample.flags) == 1 && rig.sender.reloadScenePendingBits == 0
                && rig.sender.gunVfxDropped == 3, "old-gun-scene-dropped");
            rig.Enqueue(GunVfxFireNormal, GunVfxFireCritical);
            rig.sender.reloadScenePendingGun = rig.gun;
            rig.sender.reloadScenePendingBits = 1;
            Check(rig.sender.DrainGunVfxEvents(null, PhaseIdle) == 0 && rig.sender.gunVfxEvents.Count == 0
                && rig.sender.reloadScenePendingGun == null && rig.sender.reloadScenePendingBits == 0,
                "empty-hand-clears-pending");
            Rig cap = new Rig();
            for (int index = 0; index < GunVfxEventQueueCapacity + 2; index++) cap.Enqueue(GunVfxFireNormal);
            Check(cap.sender.gunVfxEvents.Count == GunVfxEventQueueCapacity && cap.sender.gunVfxOverCap == 2,
                "queue-capacity-unchanged");
        }

        private static void PoolFallback()
        {
            Rig rig = new Rig();
            rig.gun.finalMuzzleFlashEffects.type = VFXPoolType.None;
            rig.gun.CriticalMuzzleFlashEffects.effects = new VFXComplex[0];
            rig.Enqueue(GunVfxFireFinal, GunVfxFireCritical);
            rig.Deliver(PhaseIdle); rig.Deliver(PhaseIdle);
            Check(rig.Count("normal") == 2 && rig.Count("final") == 0 && rig.Count("critical") == 0,
                "consumer-unusable-pool-fallback-unchanged");
        }

        public static int Main()
        {
            Console.WriteLine("BOUNDARY actual queue/drain/operation flags, placed-visual publication slice, replay dedup, pool/count selection, reload scene dispatch, Spawn/Dig entry methods and pose gate; Unity pools/resources/anchors/lease lookup, scene coroutines and LifeOrb/child effects are stubs; scene counters measure scheduling; no native execution.");
            MixedFireKinds(); BudgetAndOperations(); ReloadSameFlags(); ReloadMixedAndScene();
            OldGunAndQueueCapacity(); PoolFallback();
            Console.WriteLine("GUN-VFX-BATCH checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
