using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace EtgMultiplayer
{
    internal struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 one { get { return new Vector2 { x = 1, y = 1 }; } }
        public static Vector2 zero { get { return default(Vector2); } }
    }
    internal struct Vector3 { public float x, y, z; }
    internal enum CoreDamageTypes { None, Fire }
    internal sealed class Projectile { }
    internal static class Time { public static int frameCount; public static float unscaledTime; }
    internal static class Mathf { public static float Repeat(float value, float period) { return value % period; } }
    internal struct SourceSampleClock { public uint sample; }
    internal struct ProjectileMotionHistory { public uint sample; }
    internal struct ProjectileReflectionObservation { public uint sample; }
    internal sealed class ProjectileReflectionReplicaState { }
    internal sealed class ProjectileReflectionAgunimState { }
    internal sealed class ProjectileReflectionLeaseLookup { }
    internal sealed class ProjectileReflectionMessageDelivery { }

    internal partial class EtgMultiplayerPlugin
    {
        private const uint Magic = 0x4d475445;
        private const byte ProtocolRevision = 255;
        private static readonly bool birthGroupOff = true;
        private bool birthGroupScanCapture, IsClient;
        private long birthGroupLateCaptures;
        private byte[] sent;
        private sealed class ResetFrame { public int phase; }
        private sealed class ResetPlan { public bool worldStarted = true; public readonly ResetFrame frame = new ResetFrame(); }
        private ResetPlan gunSoulReset;
        private static readonly Func<long> Allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
            typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread"));

        private bool BroadcastWorldPacket(byte[] packet) { sent = packet; return true; }
        private static bool NativeReflectionQuarantined(Projectile projectile) { return false; }
        private void WatchProjectile(Projectile projectile) { }
        private void ReadHostProjectile(NetworkProjectile state) { }
        private static uint SourceMillisNow() { return 19; }
        private static void MarkHostProjectileSent(NetworkProjectile state, float now) { }
        private void CaptureBirthGroupMember(NetworkProjectile state, uint captureMillis) { }
        private void RetireHostProjectileReflection(Projectile projectile) { }
        private void RemoveMineFlayerTrailCapture(uint id) { }
        private void ForgetMeduziProjectileVisual(uint id) { }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void PackParity()
        {
            int cases = 0;
            foreach (int header in new int[] { 16, 24 })
            {
                int maximum = header == 16 ? 22 : 20;
                for (int count = 1; count <= maximum; count++)
                {
                    byte[] full = new byte[header + count * 52];
                    full[4] = (byte)(header == 16 ? 0x30 : 0x77);
                    full[6] = (byte)count;
                    int maskStep = count == 4 || count == maximum ? 1 : 273;
                    for (int pattern = 0; pattern <= 0x1fff; pattern += maskStep)
                    {
                        for (int row = 0; row < count; row++)
                        for (int column = 0; column < 13; column++)
                        {
                            uint bits = column % 2 == 0 ? 0x80000000u : 0x7fc00000u;
                            if ((pattern & (1 << column)) != 0) bits += (uint)row;
                            ProjectileWire.WriteUInt32(full, header + row * 52 + column * 4, bits);
                        }
                        byte[] expected = BaselineProjectileWire.PackRecords(full, header);
                        int mask;
                        int length = ProjectileWire.GetPackedRecordsLength(full, header, out mask);
                        byte[] actual = full;
                        if (length != 0)
                        {
                            actual = new byte[length];
                            ProjectileWire.PackRecordsInto(full, header, mask, actual);
                        }
                        Check(expected.SequenceEqual(actual) && ReferenceEquals(expected, full) == ReferenceEquals(actual, full),
                            "pack parity failed for count " + count + " mask " + pattern);
                        cases++;
                    }
                }
            }
            Console.WriteLine("PACK parity_cases=" + cases + " failures=0");
        }

        private void SendChecks()
        {
            var states = new List<NetworkProjectile>();
            for (uint id = 1; id <= 22; id++) states.Add(new NetworkProjectile { id = id });
            foreach (int count in new int[] { 1, 3, 4, 22, 22 })
            {
                BroadcastProjectileChunk(states, 0, count, 17u);
                byte[] original = sent;
                bool packed = count >= 4 && states[0].damage == states[1].damage;
                long before = Allocated();
                for (int iteration = 0; iteration < 4000; iteration++) BroadcastProjectileChunk(states, 0, count, 18u);
                long allocated = Allocated() - before;
                Check(ReferenceEquals(original, sent) && allocated == 0, "snapshot scratch allocations for count " + count);
                Check(sent[6] == (packed ? count | 0x80 : count), "snapshot count flag");
                Console.WriteLine("SNAPSHOT count=" + count + " packed=" + packed + " sends=4000 allocated=" + allocated);
                gunSoulReset = new ResetPlan();
                BroadcastProjectileChunk(states, 0, count, 21u);
                byte[] deferred = sent, copy = (byte[])sent.Clone();
                BroadcastProjectileChunk(states, 0, count, 22u);
                Check(!ReferenceEquals(deferred, sent) && deferred.SequenceEqual(copy), "queued snapshot was overwritten");
                gunSoulReset = null;
                if (count == 22 && packed)
                {
                    for (int index = 0; index < states.Count; index++)
                    {
                        float value = index;
                        NetworkProjectile item = states[index];
                        item.owner = index;
                        item.template = (ushort)index;
                        item.position = new Vector3 { x = value, y = value };
                        item.velocity = new Vector2(value, value);
                        item.damage = value;
                        item.damageTypes = (CoreDamageTypes)index;
                        item.spriteId = (ushort)index;
                        item.scale = new Vector2(value, value);
                        item.stoppingTrailLifetime = value;
                    }
                }
            }

            var native = new Projectile();
            RegisterHostProjectile(native, 12, 1, 10, 2, 3);
            NetworkProjectile state = hostProjectiles[hostProjectileIds[native]];
            state.terminalEffects = 9;
            state.terminalCollision = new RemoteProjectileCollision { x = 1, y = 2, normalX = -3, normalY = 4 };
            state.terminalExplosion = new RemoteProjectileExplosion { position = new Vector2 { x = 5, y = 6 } };
            gunSoulReset = new ResetPlan();
            RemoveHostProjectile(state.id);
            byte[] first = sent;
            RegisterHostProjectile(native, 12, 1, 10, 2, 3);
            state = hostProjectiles[hostProjectileIds[native]];
            state.terminalEffects = 1;
            state.terminalExplosion = new RemoteProjectileExplosion { position = new Vector2 { x = 7, y = 8 } };
            RemoveHostProjectile(state.id);
            Check(first.Length == 44 && BitConverter.ToUInt32(first, 0) == Magic && first[4] == 0x31 && first[5] == 0
                && first[6] == 1 && first[7] == 9 && BitConverter.ToUInt32(first, 8) == 1
                && BitConverter.ToSingle(first, 12) == 1f && BitConverter.ToSingle(first, 28) == 5f,
                "queued 0x31 changed bytes");
            Check(sent.Length == 44 && sent[7] == 1 && sent.Skip(12).Take(16).All(value => value == 0)
                && BitConverter.ToSingle(sent, 28) == 7f, "0x31 explosion retained stale collision bytes");
            Console.WriteLine("PASS deferred snapshots and terminal packet bytes");
        }

        private static object Dirty(Type type)
        {
            if (type == typeof(bool) || type == typeof(bool?)) return true;
            if (type.IsEnum) return Enum.ToObject(type, 1);
            if (type.IsPrimitive) return Convert.ChangeType(17, type);
            object value = Activator.CreateInstance(type, true);
            foreach (FieldInfo field in type.GetFields()) field.SetValue(value, Dirty(field.FieldType));
            return value;
        }

        private void PoolChecks()
        {
            var native = new Projectile();
            var next = new Projectile();
            RegisterHostProjectile(native, 12, 1, 10, 2, 3);
            uint oldId = hostProjectileIds[native];
            NetworkProjectile retired = hostProjectiles[oldId];
            RemoveHostProjectile(oldId);
            RemoveHostProjectile(oldId);
            RegisterHostProjectile(next, 27, 2, 20, 4, 5);
            Check(retired.id == oldId && retired.projectile == native && retired != hostProjectiles[hostProjectileIds[next]],
                "same-frame native callback lost its state");
            Check(retiredHostProjectileStates.Count == 1 && !hostProjectileIds.ContainsKey(native), "duplicate or retained host mapping");

            FieldInfo[] fields = typeof(NetworkProjectile).GetFields();
            foreach (FieldInfo field in fields) field.SetValue(retired, Dirty(field.FieldType));
            Time.frameCount++;
            NetworkProjectile reused = RentHostNetworkProjectile();
            Check(ReferenceEquals(reused, retired), "returned state was not reused");
            NetworkProjectile fresh = new NetworkProjectile();
            foreach (FieldInfo field in fields)
                Check(Equals(field.GetValue(fresh), field.GetValue(reused)), "stale pooled field " + field.Name);

            Time.frameCount++;
            ReturnHostNetworkProjectile(reused);
            long before = Allocated();
            for (int iteration = 0; iteration < 4000; iteration++)
            {
                Time.frameCount++;
                reused = RentHostNetworkProjectile();
                ReturnHostNetworkProjectile(reused);
            }
            long allocated = Allocated() - before;
            Check(allocated == 0 && ReferenceEquals(reused, retired), "prewarmed host pool allocated");
            Console.WriteLine("POOL reset_fields=" + fields.Length + " rents=4000 allocated=" + allocated);
        }

        private static int Main()
        {
            PackParity();
            new EtgMultiplayerPlugin().SendChecks();
            new EtgMultiplayerPlugin().PoolChecks();
            return 0;
        }
    }
}
