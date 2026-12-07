using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public float destroyDelay;
        public static void Destroy(Object value) { }
        public static void Destroy(Object value, float delay) { value.destroyDelay = delay; }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 one { get { return new Vector2(1, 1); } }
        public static bool operator ==(Vector2 left, Vector2 right) { return left.x == right.x && left.y == right.y; }
        public static bool operator !=(Vector2 left, Vector2 right) { return !(left == right); }
        public override bool Equals(object value) { return value is Vector2 && this == (Vector2)value; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
        public Vector3 ToVector3ZUp(float height = 0f) { return new Vector3(x, y, height); }
        public float ToAngle() { return (float)(Math.Atan2(y, x) * 180 / Math.PI); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
    public struct Quaternion
    {
        public float angle;
        public static Quaternion identity { get { return new Quaternion(); } }
        public static Quaternion Euler(float pitch, float yaw, float roll) { return new Quaternion { angle = roll }; }
    }
    public class Transform
    {
        public GameObject gameObject;
        public Vector3 position;
        public Quaternion rotation;
        public readonly Dictionary<string, Transform> children = new Dictionary<string, Transform>();
        public Transform Find(string name) { Transform child; return children.TryGetValue(name, out child) ? child : null; }
    }
    public class GameObject : Object
    {
        public int layer;
        public Transform transform;
        public object behaviour;
        public ExplosionDebrisLauncher[] launchers = new ExplosionDebrisLauncher[0];
        public GameObject(string name = "fixture") { transform = new Transform { gameObject = this }; }
        public T GetComponent<T>() where T : class { return behaviour as T; }
        public T[] GetComponentsInChildren<T>() where T : class
        { return launchers.Cast<T>().ToArray(); }
        public void SetLayerRecursively(int value) { layer = value; }
    }
    public class MonoBehaviour : Object
    {
        public bool enabled;
        public GameObject gameObject = new GameObject();
        public Transform transform { get { return gameObject.transform; } }
    }
    public static class Mathf
    {
        public static float Atan2(float y, float x) { return (float)Math.Atan2(y, x); }
        public static float Abs(float value) { return Math.Abs(value); }
    }
    public static class Time { public static float unscaledTime; public static int frameCount; }
    public static class Random { public static float value { get { return 0.5f; } } }
    public static class LayerMask { public static int NameToLayer(string name) { return 12; } }
}

public enum CoreDamageTypes { None }
public class SourceSampleClock { }
public class ProjectileReflectionReplicaState { }
public class ProjectileReflectionObservation { }
public class ProjectileReflectionAgunimState { }
public class ProjectileReflectionLeaseLookup { }
public class ProjectileReflectionMessageDelivery { }
public class ProjectileMotionHistory { }
public static class DrawSmoothing { public static void Clear(Projectile projectile) { } }
public class SpeculativeRigidbody { public Vector2 UnitCenter, Velocity; }
public class CollisionData { public Vector2 Contact, Normal; }
public class tk2dBaseSprite { public bool FlipX, FlipY; public float HeightOffGround; }
public class DebrisObject { public void Trigger(Vector3 force, float height) { } }
public class BraveBehaviour { public tk2dBaseSprite sprite; public DebrisObject debris; }
public class Trail { public bool enabled; public void Clear() { } }
public class ProjectileSpawnedTrailModifier : MonoBehaviour { }
public class ProjectileTrailRendererController : MonoBehaviour { }
public class TrailController : MonoBehaviour { }
public static class BraveUtility { public static void EnableEmission(object trail, bool enabled) { } }
public class ProjectileImpactVFXPool
{
    public bool alwaysUseMidair, suppressHitEffectsIfOffscreen, HasProjectileDeathVFX, suppressMidairDeathVfx;
    public bool midairInheritsRotation, midairInheritsFlip, midairInheritsVelocity;
    public int overrideMidairZHeight = -1;
    public GameObject overrideMidairDeathVFX, overrideEarlyDeathVfx;
    public readonly List<Vector3> contacts = new List<Vector3>();
    public readonly List<Vector2> normals = new List<Vector2>();
    public int deathCalls;
    public void HandleTileMapImpactVertical(Vector3 point, float height, float rotation, Vector2 normal, Vector2 velocity, bool death)
    { contacts.Add(point); normals.Add(normal); }
    public void HandleTileMapImpactHorizontal(Vector3 point, float rotation, Vector2 normal, Vector2 velocity, bool death)
    { contacts.Add(point); normals.Add(normal); }
    public void HandleEnemyImpact(Vector3 point, float rotation, object parent, Vector2 normal, Vector2 velocity, bool death)
    { contacts.Add(point); normals.Add(normal); }
    public void HandleProjectileDeathVFX(Vector3 point, float rotation, object parent, Vector2 normal, Vector2 velocity)
    { deathCalls++; }
}
public class Projectile : MonoBehaviour
{
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public ExplosiveModifier explosive;
    public ProjectileImpactVFXPool hitEffects = new ProjectileImpactVFXPool();
    public bool SuppressHitEffects;
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public object ParticleTrail;
    public Trail TrailRenderer, CustomTrailRenderer;
    public Action<Projectile> OnDestruction;
    public T GetComponent<T>() where T : class { return explosive as T; }
    public void OnDespawned() { }
}
public class ArcProjectile : Projectile { }
public class ExplosiveModifier
{
    public bool doExplosion = true;
    public Projectile projectile;
    public SpeculativeRigidbody specRigidbody { get { return projectile.specRigidbody; } }
    public ExplosionData explosionData;
}
public class ExplosionData
{
    public GameObject effect;
    public bool rotateEffectToNormal, playDefaultSFX, useDefaultExplosion;
}
public class SharedSettings { public ExplosionData DefaultExplosionData; }
public class Dungeon { public SharedSettings sharedSettingsPrefab = new SharedSettings(); }
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public Dungeon Dungeon = new Dungeon();
}
public class ExplosionDebrisLauncher
{
    public int radial, directed;
    public Vector2 normal;
    public void Launch() { radial++; }
    public void Launch(Vector2 value) { directed++; normal = value; }
}
public static class Exploder
{
    public static int calls;
    public static void Explode(Vector3 position, ExplosionData data, Vector2 normal) { calls++; }
}
public static class AkSoundEngine
{
    public static int calls;
    public static GameObject emitter;
    public static void PostEvent(string name, GameObject source) { calls++; emitter = source; }
}
public static class SpawnManager
{
    public sealed class Call
    {
        public GameObject prefab, visual;
        public Vector3 position;
        public Quaternion rotation;
    }
    public static readonly List<Call> calls = new List<Call>();
    public static bool returnNull;
    public static GameObject SpawnVFX(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        GameObject visual = returnNull ? null : new GameObject();
        if (visual != null)
        {
            visual.transform.position = position;
            visual.transform.rotation = rotation;
            visual.launchers = new[] { new ExplosionDebrisLauncher() };
            visual.transform.children["scorch"] = new GameObject().transform;
        }
        calls.Add(new Call { prefab = prefab, visual = visual, position = position, rotation = rotation });
        return visual;
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = 0x4D475445;
        private const byte MsgProjectileRemove = 0x31;
        private static EtgMultiplayerPlugin Instance;
        private bool hosting, IsClient, sessionStarted = true;
        private readonly Dictionary<uint, NetworkProjectile> hostProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<Projectile, uint> hostProjectileIds = new Dictionary<Projectile, uint>();
        private readonly Dictionary<uint, NetworkProjectile> remoteProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<Projectile, uint> remoteProjectileIds = new Dictionary<Projectile, uint>();
        private readonly Dictionary<uint, NetworkProjectile> pendingProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<uint, NetworkProjectile> preparedProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly HashSet<Projectile> watchedProjectiles = new HashSet<Projectile>();
        private readonly HashSet<uint> removedProjectileIds = new HashSet<uint>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly byte[] perfArmsProjectileRemove = new byte[12];
        private readonly byte[] projectileRemovePacket = new byte[12], projectileImpactPacket = new byte[28], projectileExplosionPacket = new byte[44];
        private void BroadcastProjectilePacket(byte[] packet) { BroadcastWorldPacket(packet); }
        private long projectileUnknownRemovals;
        private int abandoned, restores, returns;
        private readonly Ledger birthGroupLedger = new Ledger();
        private sealed class Ledger
        {
            public int released, tombstoned;
            public void NoteReleased(uint group, uint id, float time) { released++; }
            public void NoteCommitTombstoned(uint group, uint id, float time) { tombstoned++; }
        }
        private static class PerfArms
        {
            public static bool enabled;
            public static bool Candidate(string name) { return enabled && name == "B"; }
        }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private void RetireHostProjectileReflection(Projectile projectile) { }
        private void RemoveMineFlayerTrailCapture(uint id) { }
        private void ForgetMeduziProjectileVisual(uint id) { }
        private void RetireMineFlayerTrail(uint id) { }
        private void OnNetworkProjectileDestroyed(Projectile projectile) { }
        private void PerfDangerTerminal(double time) { }
        private void RememberClientReflectionProjection(Projectile projectile, uint id) { }
        private void RestoreReusedComponentState(Projectile projectile) { restores++; }
        private bool TryReturnProjectileToPool(Projectile projectile) { returns++; return true; }
        private void AbandonPreparedProjectile(NetworkProjectile state, bool unused)
        { preparedProjectiles.Remove(state.id); abandoned++; }
        private void BroadcastWorldPacket(byte[] packet) { sent.Add((byte[])packet.Clone()); }
        private static int checks, failures, cases, crashed;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }
        private static void Case(string name, Action run)
        {
            cases++;
            int before = failures;
            try { run(); }
            catch (Exception error)
            {
                failures++;
                crashed++;
                Console.WriteLine("ERROR " + name + " " + error.GetType().Name + " " + error.Message);
            }
            Console.WriteLine("CASE " + name + " failures=" + (failures - before));
        }
        private static void Reset()
        {
            Instance = null;
            PerfArms.enabled = false;
            SpawnManager.calls.Clear();
            SpawnManager.returnNull = false;
            AkSoundEngine.calls = 0;
            AkSoundEngine.emitter = null;
            Exploder.calls = 0;
            Time.unscaledTime = 1f;
        }
        private static Projectile MakeProjectile(Vector2 center)
        {
            Projectile projectile = new Projectile();
            projectile.specRigidbody.UnitCenter = center;
            projectile.explosive = new ExplosiveModifier { projectile = projectile,
                explosionData = new ExplosionData { effect = new GameObject(), rotateEffectToNormal = true, playDefaultSFX = true } };
            return projectile;
        }
        private static EtgMultiplayerPlugin Host(Projectile projectile, uint id)
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true };
            host.hostProjectiles[id] = new NetworkProjectile { id = id, projectile = projectile };
            host.hostProjectileIds[projectile] = id;
            Instance = host;
            return host;
        }
        private static EtgMultiplayerPlugin Receiver(uint id, string mode, out Projectile projectile)
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true };
            projectile = MakeProjectile(new Vector2(-20, -30));
            NetworkProjectile state = new NetworkProjectile { id = id, projectile = projectile, birthGroupKey = 3 };
            if (mode == "live")
            {
                client.remoteProjectiles[id] = state;
                client.remoteProjectileIds[projectile] = id;
                client.remoteProjectilePresentationIds[projectile] = id;
                RemoteProjectilePresentation presentation = new RemoteProjectilePresentation { projectile = projectile };
                FieldInfo[] presFields = typeof(RemoteProjectilePresentation).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                for (int i = 0; i < presFields.Length; i++)
                    if (presFields[i].FieldType.IsArray && presFields[i].GetValue(presentation) == null)
                        presFields[i].SetValue(presentation, Array.CreateInstance(presFields[i].FieldType.GetElementType(), 0));
                client.remoteProjectilePresentation[projectile] = presentation;
            }
            else if (mode == "prepared") client.preparedProjectiles[id] = state;
            else if (mode == "pending") { state.projectile = null; client.pendingProjectiles[id] = state; }
            return client;
        }
        private static void ObserveExplosion(ExplosiveModifier explosive, Vector2 normal, CollisionData collision)
        {
            MethodInfo observe = typeof(EtgMultiplayerPlugin).GetMethod("ObserveRemoteProjectileExplosion", BindingFlags.Static | BindingFlags.NonPublic);
            object[] arguments = observe.GetParameters().Length == 1
                ? new object[] { explosive } : new object[] { explosive, normal, collision };
            observe.Invoke(null, arguments);
        }
        private static bool Receive(EtgMultiplayerPlugin client, byte[] packet)
        {
            bool valid = IsCompletePacket(packet);
            if (valid) client.HandleProjectileRemove(packet);
            return valid;
        }
        private static void Geometry(string mode)
        {
            Reset();
            Vector2 center = new Vector2(10.25f, 11.5f);
            Vector2 contact = new Vector2(14.75f, 15.25f);
            Vector2 normal = new Vector2(0, -1);
            Projectile projectile = MakeProjectile(center);
            projectile.SuppressHitEffects = mode == "suppressed-wall";
            EtgMultiplayerPlugin host = Host(projectile, 91);
            CollisionData collision = new CollisionData { Contact = contact, Normal = normal };
            Vector2 expectedPosition = center, expectedNormal = Vector2.zero;
            bool body = mode == "body" || mode == "object";
            if (mode == "bounce-body")
            {
                ObserveRemoteProjectileTileImpact(projectile,
                    new CollisionData { Contact = new Vector2(1, 2), Normal = new Vector2(1, 0) }, false);
                body = true;
            }
            if (body)
            {
                if (mode == "object") ObserveRemoteProjectileObjectImpact(projectile, collision, true);
                else ObserveRemoteProjectileEnemyImpact(projectile, collision, true);
                ObserveExplosion(projectile.explosive, Vector2.zero, collision);
                expectedPosition = contact;
            }
            else if (mode == "wall" || mode == "diagonal" || mode == "suppressed-wall")
            {
                if (mode == "diagonal") normal = new Vector2(0.6f, 0.8f);
                ObserveExplosion(projectile.explosive, normal, null);
                expectedNormal = normal;
                if (mode != "suppressed-wall")
                {
                    collision.Normal = mode == "diagonal" ? new Vector2(0, 1) : normal;
                    ObserveRemoteProjectileTileImpact(projectile, collision, true);
                }
            }
            else
            {
                ObserveExplosion(projectile.explosive, Vector2.zero, null);
                MethodInfo death = typeof(EtgMultiplayerPlugin).GetMethod("ObserveRemoteProjectileAirDeath", BindingFlags.Static | BindingFlags.NonPublic);
                death.Invoke(null, death.GetParameters().Length == 3
                    ? new object[] { projectile, mode == "suppressed-air", false }
                    : new object[] { projectile, mode == "suppressed-air" });
            }
            collision.Contact = new Vector2(90, 90);
            projectile.specRigidbody.UnitCenter = new Vector2(80, 80);
            host.RemoveHostProjectile(91);
            byte[] packet = host.sent.Single();
            Check(packet.Length == 44 && packet[6] == 1 && (packet[7] & 1) != 0, mode + " emits 44B explosion fact");
            if (packet.Length == 44)
            {
                Check(BitConverter.ToSingle(packet, 28) == expectedPosition.x
                    && BitConverter.ToSingle(packet, 32) == expectedPosition.y
                    && BitConverter.ToSingle(packet, 36) == expectedNormal.x
                    && BitConverter.ToSingle(packet, 40) == expectedNormal.y, mode + " encodes captured geometry");
                if ((packet[7] & 56) == 0)
                    Check(packet.Skip(12).Take(16).All(value => value == 0), mode + " absent collision bytes stay zero");
            }
            Projectile replica;
            EtgMultiplayerPlugin client = Receiver(91, "live", out replica);
            replica.SuppressHitEffects = mode == "suppressed-wall";
            Check(Receive(client, packet), mode + " terminal admitted");
            Check(SpawnManager.calls.Count == 1, mode + " spawns once");
            if (SpawnManager.calls.Count == 1)
            {
                SpawnManager.Call call = SpawnManager.calls[0];
                Check(call.position.x == expectedPosition.x && call.position.y == expectedPosition.y && call.position.z == 0,
                    mode + " uses authoritative explosion position");
                Check(Math.Abs(call.rotation.angle - expectedNormal.ToAngle()) < 0.001f,
                    mode + " rotates by explosion normal");
                ExplosionDebrisLauncher launcher = call.visual.launchers.Single();
                Check(expectedNormal == Vector2.zero ? launcher.radial == 1 && launcher.directed == 0
                    : launcher.radial == 0 && launcher.directed == 1 && launcher.normal == expectedNormal,
                    mode + " selects native debris overload");
                Check(AkSoundEngine.calls == 1 && AkSoundEngine.emitter.transform.position.z == call.position.y
                    && AkSoundEngine.emitter.destroyDelay == 5f && call.visual.transform.Find("scorch").gameObject.layer == 12,
                    mode + " retains sound and scorch");
            }
            if (mode == "diagonal")
                Check(replica.hitEffects.normals.Single() == new Vector2(0, 1), "diagonal preserves separate HitEffects normal");
            if (mode == "bounce-body")
                Check(replica.hitEffects.contacts.Single().x == 1f, "bounce-body preserves existing HitEffects record");
            Receive(client, packet);
            Check(client.removedProjectileIds.Contains(91) && client.remoteProjectiles.Count == 0
                && SpawnManager.calls.Count == 1 && client.restores == 1 && client.returns == 1 && Exploder.calls == 0,
                mode + " retires once without gameplay explosion");
        }
        private static byte[] ExtendedPacket(uint id, byte effects)
        {
            byte[] packet = new byte[44];
            Array.Copy(BitConverter.GetBytes(Magic), packet, 4);
            packet[4] = MsgProjectileRemove; packet[6] = 1; packet[7] = effects;
            ProjectileWire.WriteUInt32(packet, 8, id);
            ProjectileWire.WriteSingle(packet, 28, 21.25f);
            ProjectileWire.WriteSingle(packet, 32, 22.5f);
            ProjectileWire.WriteSingle(packet, 36, 0.6f);
            ProjectileWire.WriteSingle(packet, 40, 0.8f);
            return packet;
        }
        private static void Lifecycle(string mode)
        {
            Reset();
            Projectile projectile;
            EtgMultiplayerPlugin client = Receiver(31, mode, out projectile);
            byte[] packet = ExtendedPacket(31, 1);
            Check(Receive(client, packet), mode + " accepts 44B terminal");
            Receive(client, packet);
            Check(client.removedProjectileIds.Contains(31) && client.preparedProjectiles.Count == 0
                && client.pendingProjectiles.Count == 0 && client.remoteProjectiles.Count == 0,
                mode + " clears state and keeps tombstone");
            Check(SpawnManager.calls.Count == (mode == "prepared" ? 1 : 0), mode + " terminal visual count");
            if (mode == "prepared")
                Check(client.abandoned == 1 && client.birthGroupLedger.tombstoned == 1
                    && SpawnManager.calls.Single().position.x == 21.25f, "prepared consumes geometry before abandon");
            if (mode == "pending") Check(client.birthGroupLedger.released == 1, "pending releases birth group without creation");
        }
        private static void Boundary()
        {
            Reset();
            byte[] valid = ExtendedPacket(31, 9);
            Check(IsCompletePacket(valid), "boundary admits finite 44B");
            foreach (int offset in new[] { 12, 16, 20, 24, 28, 32, 36, 40 })
                foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                {
                    byte[] packet = (byte[])valid.Clone();
                    ProjectileWire.WriteSingle(packet, offset, invalid);
                    Check(!IsCompletePacket(packet), "boundary rejects nonfinite at " + offset + " value=" + invalid);
                }
            byte[] nonzeroCollision = ExtendedPacket(31, 1);
            ProjectileWire.WriteSingle(nonzeroCollision, 12, 1f);
            Check(!IsCompletePacket(nonzeroCollision), "boundary rejects nonzero absent collision bytes");
            byte[] noBit = ExtendedPacket(31, 0);
            Check(!IsCompletePacket(noBit), "boundary rejects single 44B without explosion bit");
            byte[] two = (byte[])valid.Clone(); two[6] = 2;
            Check(!IsCompletePacket(two), "boundary rejects extended effects on batch");
            foreach (int length in new[] { 13, 27, 29, 43, 45 })
            {
                byte[] packet = new byte[length]; Array.Copy(valid, packet, Math.Min(length, valid.Length));
                Check(!IsCompletePacket(packet), "boundary rejects truncated or padded single length=" + length);
            }
            byte[] collision = new byte[28]; Array.Copy(valid, collision, 28); collision[7] = 8;
            Check(IsCompletePacket(collision), "boundary retains finite legacy collision");
            ProjectileWire.WriteSingle(collision, 20, float.NaN);
            Check(!IsCompletePacket(collision), "boundary rejects nonfinite legacy collision");
            Projectile replica;
            EtgMultiplayerPlugin client = Receiver(31, "live", out replica);
            byte[] invalidExplosion = ExtendedPacket(31, 1);
            ProjectileWire.WriteSingle(invalidExplosion, 40, float.NaN);
            Check(!Receive(client, invalidExplosion) && client.remoteProjectiles.Count == 1
                && client.removedProjectileIds.Count == 0 && SpawnManager.calls.Count == 0,
                "boundary rejects before lifecycle mutation");
        }
        private static void Batch(int count)
        {
            Reset();
            byte[] packet = new byte[8 + count * 4];
            Array.Copy(BitConverter.GetBytes(Magic), packet, 4);
            packet[4] = MsgProjectileRemove; packet[6] = (byte)count;
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true };
            for (int index = 0; index < count; index++) ProjectileWire.WriteUInt32(packet, 8 + index * 4, (uint)(index + 1));
            Check(Receive(client, packet) && client.removedProjectileIds.Count == count && SpawnManager.calls.Count == 0,
                "legacy batch count=" + count + " removes ids without geometry");
            byte[] padded = new byte[packet.Length + 4]; Array.Copy(packet, padded, packet.Length);
            Check(!IsCompletePacket(padded), "boundary rejects padded batch count=" + count);
        }
        private static void Gates()
        {
            Reset();
            Projectile projectile = MakeProjectile(new Vector2(1, 2));
            projectile.explosive.doExplosion = false;
            EtgMultiplayerPlugin host = Host(projectile, 51);
            ObserveExplosion(projectile.explosive, Vector2.zero, null);
            host.RemoveHostProjectile(51);
            Check(host.sent.Single().Length == 12 && host.sent.Single()[7] == 0, "disabled explosion emits no explosion fact");
            foreach (string mode in new[] { "no-bit", "legacy-bit", "disabled", "null-effect", "null-visual", "no-rotation", "default" })
            {
                Reset();
                Projectile replica;
                EtgMultiplayerPlugin client = Receiver(61, "live", out replica);
                byte[] packet = ExtendedPacket(61, 1);
                if (mode == "no-bit" || mode == "legacy-bit") { Array.Resize(ref packet, 12); packet[7] = mode == "no-bit" ? (byte)0 : (byte)1; }
                if (mode == "disabled") replica.explosive.doExplosion = false;
                if (mode == "null-effect") replica.explosive.explosionData.effect = null;
                if (mode == "null-visual") SpawnManager.returnNull = true;
                if (mode == "no-rotation") replica.explosive.explosionData.rotateEffectToNormal = false;
                GameObject defaultEffect = new GameObject();
                if (mode == "default")
                {
                    replica.explosive.explosionData.useDefaultExplosion = true;
                    GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData = new ExplosionData { effect = defaultEffect };
                }
                bool accepted = Receive(client, packet);
                Check(accepted == (mode != "legacy-bit"), mode + " gate packet admission");
                if (mode == "no-bit" || mode == "legacy-bit" || mode == "disabled" || mode == "null-effect")
                    Check(SpawnManager.calls.Count == 0 && AkSoundEngine.calls == 0, mode + " does not fabricate explosion");
                else if (mode == "null-visual")
                    Check(SpawnManager.calls.Count == 1 && AkSoundEngine.calls == 0, "null visual has no sound or debris");
                else if (SpawnManager.calls.Count == 1)
                {
                    SpawnManager.Call call = SpawnManager.calls.Single();
                    Check(call.rotation.angle == 0 && call.visual.launchers.Single().directed == 1,
                        mode + " keeps directed debris without rotating effect");
                    if (mode == "default") Check(call.prefab == defaultEffect && AkSoundEngine.calls == 0, "default resource and sound flag respected");
                }
                else Check(false, mode + " required explosion missing");
                Check(Exploder.calls == 0, mode + " never invokes combat explosion");
            }
        }
        private static void ArmB()
        {
            Reset();
            PerfArms.enabled = true;
            Projectile projectile = MakeProjectile(new Vector2(4, 5));
            EtgMultiplayerPlugin host = Host(projectile, 71);
            host.RemoveHostProjectile(71);
            Check(host.sent.Single().Length == 12, "arm B retains exact 12B remove");
            host = Host(projectile, 72);
            ObserveRemoteProjectileTileImpact(projectile, new CollisionData { Contact = new Vector2(6, 7), Normal = new Vector2(1, 0) }, true);
            bool overflow = false;
            try { host.RemoveHostProjectile(72); }
            catch (IndexOutOfRangeException) { overflow = true; }
            Check(!overflow && host.sent.Count == 1 && host.sent.Single().Length == 28 && IsCompletePacket(host.sent.Single()),
                "arm B sends exact 28B collision without overflow");
            host = Host(projectile, 73);
            ObserveExplosion(projectile.explosive, new Vector2(0, 1), null);
            host.RemoveHostProjectile(73);
            Check(host.sent.Single().Length == 44 && host.sent.Single().Skip(12).Take(16).All(value => value == 0),
                "arm B sends exact 44B with zero absent collision");
        }
        public static int RunExplosionGeometry()
        {
            Console.WriteLine("BOUNDARY actual product observation/wire/admission/terminal/lifecycle slices; Unity, assets, audio, transport and pool are stubs; no native or pixel result");
            foreach (string mode in new[] { "body", "object", "wall", "air", "suppressed-wall", "suppressed-air", "diagonal", "bounce-body" })
            {
                string selected = mode;
                Case(mode, delegate { Geometry(selected); });
            }
            foreach (string mode in new[] { "prepared", "pending", "unknown" })
            {
                string selected = mode;
                Case(mode, delegate { Lifecycle(selected); });
            }
            Case("boundary", Boundary);
            Case("batch-five", delegate { Batch(5); });
            Case("batch-nine", delegate { Batch(9); });
            Case("gates", Gates);
            Case("arm-b", ArmB);
            Case("compat", delegate { Check(WireProtocol.Revision == 255
                && PluginVersion.StartsWith("0." + WireProtocol.CompatibilityRevision + "."),
                "compatibility generation matches wire255"); });
            Console.WriteLine("EXPLOSION1007 SUMMARY cases=" + cases + " checks=" + checks + " failures=" + failures + " errors=" + crashed);
            return failures == 0 ? 0 : 1;
        }
    }
    public static class ExplosionTerminalGeometryTests
    {
        public static int Main() { return EtgMultiplayerPlugin.RunExplosionGeometry(); }
    }
}
