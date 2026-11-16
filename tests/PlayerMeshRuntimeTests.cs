using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class RuntimeSmokeTests
{
    private IEnumerator TestNativeTrailMeshCapture()
    {
        Dictionary<FieldInfo, object> fields = SaveLifeFields();
        Dictionary<string, Hashtable> maps = SaveLifeMaps();
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        Projectile projectile = null;
        TrailController trail = null;
        Gun gun = null;
        Action<Projectile, float> observed = delegate(Projectile shot, float scalar)
        {
            projectile = shot;
            trail = shot.GetComponentInChildren<TrailController>(true);
            shot.specRigidbody.CollideWithTileMap = false;
            shot.specRigidbody.CollideWithOthers = false;
        };
        using (UdpClient transport = NewTestSocket())
        using (UdpClient receiver = NewTestSocket())
        {
            try
            {
                PrepareLifeFixture(transport);
                Invoke("ClearPlayerShotState");
                AddLifePeer((IPEndPoint)receiver.Client.LocalEndPoint, 1, Guid.NewGuid(), player.CenterPosition);
                gun = player.inventory.AddGunToInventory(PickupObjectDatabase.GetById(5) as Gun, true);
                player.PostProcessProjectile += observed;
                Vector2 aim = player.CenterPosition + Vector2.right * 15f;
                player.forceAimPoint = aim;
                gun.HandleAimRotation(aim);
                yield return null;
                ProjectileData data = new ProjectileData();
                data.SetAll(gun.DefaultModule.projectiles[0].baseData);
                data.speed = 3f; data.range = 40f;
                gun.ClearCooldowns(); gun.ClearReloadData();
                Check(gun.Attack(data) == Gun.AttackResult.Success, "native AWP source fires for detached-trail capture");
                float deadline = Time.unscaledTime + 1.5f;
                while (Time.unscaledTime < deadline) yield return null;
                Check(trail != null && projectile != null && !trail.transform.IsChildOf(projectile.transform),
                    "native TrailController actually detaches from its projectile");
                bool watched = trail != null && PickupMap("localPlayerTrails").Contains(trail);
                Check(watched, "detached native trail retains its original local shooter and template");
                MeshFilter filter = trail != null ? trail.GetComponent<MeshFilter>() : null;
                bool captured = filter != null && PickupMap("localPlayerMeshes").Contains(filter);
                if (filter != null)
                {
                    Mesh mesh = filter.sharedMesh;
                    object[] pattern = new object[] { mesh, (ushort)0, 0 };
                    bool valid = (bool)typeof(EtgMultiplayerPlugin).GetMethod("ReadQuadPattern", PickupStatic).Invoke(null, pattern);
                    Vector2 min = new Vector2(999f, 999f), max = new Vector2(-999f, -999f);
                    foreach (Vector2 uv in mesh.uv) { min = Vector2.Min(min, uv); max = Vector2.Max(max, uv); }
                    Write("NATIVE TRAIL watched=" + watched + " captured=" + captured + " vertices=" + mesh.vertexCount
                        + " indices=" + mesh.triangles.Length + " active=" + pattern[2] + " pattern=" + valid + " uv=" + min + ".." + max
                        + " layer=" + trail.gameObject.layer + " renderer=" + trail.renderer.enabled
                        + " collection=" + trail.sprite.Collection + " owner=" + trail.specRigidbody.projectile.Owner);
                    if (watched)
                    {
                        object description = GateValue<object>(PickupMap("localPlayerTrails")[trail], "description");
                        Write("NATIVE TRAIL source gun=" + GateValue<ushort>(description, "template")
                            + " kind=" + GateValue<byte>(description, "kind"));
                    }
                }
                Check(captured, "native detached trail enters the same mesh capture path as beams");
                uint id = captured ? GateValue<uint>(GateValue<object>(GateValue<object>(
                    PickupMap("localPlayerMeshes")[filter], "frame"), "shot"), "id") : 0u;
                ReadDatagrams(receiver);
                deadline = Time.unscaledTime + 0.3f;
                while (Time.unscaledTime < deadline) yield return null;
                HashSet<uint> frames = new HashSet<uint>();
                foreach (byte[] packet in ReadDatagrams(receiver))
                    if (packet.Length >= 68 && packet[4] == 0x0F && packet[16] == 0x79
                        && id != 0 && BitConverter.ToUInt32(packet, 20) == id && BitConverter.ToUInt16(packet, 38) > 4)
                        frames.Add(BitConverter.ToUInt32(packet, 24));
                Check(frames.Count >= 2, "mature native trail keeps emitting its actual geometry over UDP");
            }
            finally
            {
                player.PostProcessProjectile -= observed;
                if (projectile != null) UnityEngine.Object.Destroy(projectile.gameObject);
                if (trail != null) UnityEngine.Object.Destroy(trail.gameObject);
                if (gun != null)
                {
                    player.inventory.RemoveGunFromInventory(gun);
                    UnityEngine.Object.Destroy(gun.gameObject);
                }
                Invoke("ClearPlayerShotState");
                RestoreLifeFixture(fields, maps);
            }
        }
    }

    // R5-M01/M02 evidence readers.  The two byte counters are private plugin
    // fields that only exist once the two-slot accounting is implemented, so a
    // missing field is reported as -1 instead of aborting the fixture.
    private long MeshSlotBytes(string name)
    {
        FieldInfo field = typeof(EtgMultiplayerPlugin).GetField(name, Hidden);
        return field == null ? -1L : Convert.ToInt64(field.GetValue(mod));
    }

    private static uint MeshSequence(object remote)
    {
        return GateValue<uint>(GateValue<object>(GateValue<object>(remote, "frame"), "shot"), "sequence");
    }

    private static Vector3 MeshVisualOrigin(object remote)
    {
        MeshRenderer renderer = GateValue<MeshRenderer>(remote, "renderer");
        return renderer == null ? new Vector3(float.NaN, 0f, 0f) : renderer.transform.position;
    }

    private static byte[] PlayerMeshEnding(byte slot, uint id, byte revision)
    {
        byte[] ending = Packet(0x7A, 12);
        ending[5] = slot; ending[6] = 1; ending[7] = revision;
        Put(ending, 8, BitConverter.GetBytes(id));
        return ending;
    }

    // R5-M01 (plan 8.4/8.6): N fragment 1 -> N+1 fragment 1 -> N fragment 2 ->
    // N+1 fragment 2.  The frame a newer sequence displaced keeps its own
    // in-flight slot, so its remaining fragment must still complete it and the
    // display must then advance monotonically instead of losing the older beam.
    private void TestPlayerMeshTwoSlotInterleave()
    {
        Dictionary<FieldInfo, object> fields = SaveLifeFields();
        Dictionary<string, Hashtable> maps = SaveLifeMaps();
        using (UdpClient transport = NewTestSocket())
        {
            try
            {
                PrepareLifeFixture(transport);
                Invoke("ClearPlayerMeshState");
                Vector3 origin = GameManager.Instance.PrimaryPlayer.CenterPosition;
                AddLifePeer((IPEndPoint)transport.Client.LocalEndPoint, 1, Guid.NewGuid(), origin);
                const int total = 80;
                const long frameBytes = total * 24L;
                ulong key = (1ul << 32) | 71u;
                Vector3 older = origin, newer = origin + Vector3.right * 4f;
                byte[] n1 = PlayerMeshMessage(1, 71u, 10u, 0, older);
                byte[] n2 = PlayerMeshMessage(1, 71u, 10u, 72, older);
                byte[] m1 = PlayerMeshMessage(1, 71u, 11u, 0, newer);
                byte[] m2 = PlayerMeshMessage(1, 71u, 11u, 72, newer);
                Check((bool)Invoke("HandlePlayerMesh", n1) && (bool)Invoke("HandlePlayerMesh", m1),
                    "both in-flight mesh sequences open a slot in the directed interleave");
                IDictionary pending = PickupMap("pendingPlayerMeshes");
                IDictionary superseded = PickupMap("supersededPlayerMeshes");
                Check(pending.Count == 1 && superseded.Count == 1
                    && MeshSequence(pending[key]) == 11u && MeshSequence(superseded[key]) == 10u,
                    "the newer sequence takes the pending slot and the displaced frame keeps its own slot");
                Check(MeshSlotBytes("pendingPlayerMeshBytes") == frameBytes && MeshSlotBytes("supersededPlayerMeshBytes") == frameBytes,
                    "each in-flight slot accounts exactly one frame of bytes (pending=" + MeshSlotBytes("pendingPlayerMeshBytes")
                    + " superseded=" + MeshSlotBytes("supersededPlayerMeshBytes") + ")");
                long evictions = MeshSlotBytes("supersededMeshEvictions");
                Check((bool)Invoke("HandlePlayerMesh", n1) && MeshSlotBytes("pendingPlayerMeshBytes") == frameBytes
                    && MeshSlotBytes("supersededPlayerMeshBytes") == frameBytes
                    && MeshSlotBytes("supersededMeshEvictions") == evictions,
                    "a retransmitted fragment is counted once and cannot evict or re-time either slot");
                Check((bool)Invoke("HandlePlayerMesh", n2), "the displaced frame's second fragment is accepted from its own slot");
                IDictionary meshes = PickupMap("teammateMeshes");
                Check(meshes.Count == 1 && MeshSequence(meshes[key]) == 10u && MeshVisualOrigin(meshes[key]) == older,
                    "the completed older frame renders at its own native origin while the newer frame is still partial");
                Check(MeshSlotBytes("pendingPlayerMeshBytes") == frameBytes && MeshSlotBytes("supersededPlayerMeshBytes") == 0,
                    "publishing the older frame releases exactly the slot it occupied");
                Check(MeshSlotBytes("supersededMeshCompletions") >= 1,
                    "the completed displaced frame is counted as a two-slot recovery, not as a drop");
                Check((bool)Invoke("HandlePlayerMesh", m2) && MeshSequence(meshes[key]) == 11u
                    && MeshVisualOrigin(meshes[key]) == newer,
                    "the newer frame then advances the display forward, never backwards");
                Check(MeshSlotBytes("pendingPlayerMeshBytes") == 0 && MeshSlotBytes("supersededPlayerMeshBytes") == 0
                    && pending.Count == 0 && superseded.Count == 0,
                    "both mesh slots and both byte counters return to exactly zero after the newer frame commits");
                Check((bool)Invoke("HandlePlayerMesh", n2) && MeshSequence(meshes[key]) == 11u
                    && MeshVisualOrigin(meshes[key]) == newer && pending.Count == 0 && superseded.Count == 0,
                    "a late fragment of the displayed-over frame cannot rewind the committed geometry");
                Check(MeshSlotBytes("pendingPlayerMeshBytes") <= 4L * 1024 * 1024
                    && MeshSlotBytes("supersededPlayerMeshBytes") <= 4L * 1024 * 1024,
                    "mesh reassembly bytes stay inside the four megabyte cap on both slots");
            }
            catch (Exception e) { Check(false, "two-slot mesh interleave fixture: " + e); }
            finally
            {
                Invoke("ClearPlayerMeshState");
                RestoreLifeFixture(fields, maps);
            }
        }
    }

    // R5-M02 (plan 8.4/8.6): a third newer frame evicts the oldest incomplete
    // slot with exact bytes, a same-index conflicting fragment rejects the
    // frame it belongs to, retransmits cannot slide the fixed 250ms window, and
    // an ending releases both slots so no late fragment resurrects a beam.
    private void TestPlayerMeshTwoSlotBounds()
    {
        Dictionary<FieldInfo, object> fields = SaveLifeFields();
        Dictionary<string, Hashtable> maps = SaveLifeMaps();
        using (UdpClient transport = NewTestSocket())
        {
            try
            {
                PrepareLifeFixture(transport);
                Invoke("ClearPlayerMeshState");
                Vector3 origin = GameManager.Instance.PrimaryPlayer.CenterPosition;
                AddLifePeer((IPEndPoint)transport.Client.LocalEndPoint, 1, Guid.NewGuid(), origin);
                const long frameBytes = 80 * 24L;
                ulong key = (1ul << 32) | 72u;
                byte[] f10 = PlayerMeshMessage(1, 72u, 10u, 0, origin);
                byte[] f10b = PlayerMeshMessage(1, 72u, 10u, 72, origin);
                byte[] f11 = PlayerMeshMessage(1, 72u, 11u, 0, origin + Vector3.right);
                byte[] f11b = PlayerMeshMessage(1, 72u, 11u, 72, origin + Vector3.right);
                byte[] f12 = PlayerMeshMessage(1, 72u, 12u, 0, origin + Vector3.right * 2f);
                Check(IsComplete(f10) && IsComplete(f10b) && IsComplete(f11) && IsComplete(f11b) && IsComplete(f12),
                    "directed two-slot fragments use complete bounded mesh layouts");
                Invoke("HandlePlayerMesh", f10);
                Invoke("HandlePlayerMesh", f11);
                long evictions = MeshSlotBytes("supersededMeshEvictions");
                Check((bool)Invoke("HandlePlayerMesh", f12),
                    "a third newer sequence is accepted while the oldest incomplete slot is evicted");
                IDictionary pending = PickupMap("pendingPlayerMeshes");
                IDictionary superseded = PickupMap("supersededPlayerMeshes");
                Check(pending.Count == 1 && superseded.Count == 1 && MeshSequence(pending[key]) == 12u
                    && MeshSequence(superseded[key]) == 11u && MeshSlotBytes("pendingPlayerMeshBytes") == frameBytes
                    && MeshSlotBytes("supersededPlayerMeshBytes") == frameBytes,
                    "the third frame keeps exactly two bounded slots with exact byte accounting");
                Check(MeshSlotBytes("supersededMeshEvictions") == evictions + 1,
                    "the eviction of the oldest incomplete slot is counted with its byte release");
                Invoke("HandlePlayerMesh", f10b);
                Check(PickupMap("teammateMeshes").Count == 0 && pending.Count == 1 && superseded.Count == 1
                    && MeshSequence(superseded[key]) == 11u,
                    "a fragment of the evicted frame cannot open a third slot or resurrect it");

                Invoke("ClearPlayerMeshState");
                Invoke("HandlePlayerMesh", f10);
                byte[] conflict = (byte[])f10.Clone();
                Put(conflict, 64, BitConverter.GetBytes((short)1234));
                Check(!(bool)Invoke("HandlePlayerMesh", conflict) && PickupMap("pendingPlayerMeshes").Count == 0
                    && MeshSlotBytes("pendingPlayerMeshBytes") == 0 && MeshSlotBytes("meshConflictRejects") == 1,
                    "a same-index conflicting fragment rejects its frame instead of being counted twice");
                Invoke("HandlePlayerMesh", f10b);
                Check(PickupMap("teammateMeshes").Count == 0 && PickupMap("pendingPlayerMeshes").Count == 0,
                    "no partial visual survives a rejected frame");

                Invoke("ClearPlayerMeshState");
                Invoke("HandlePlayerMesh", f10);
                object slotFrame = PickupMap("pendingPlayerMeshes")[key];
                SetField(slotFrame, "pendingSince", Time.unscaledTime - 0.4f);
                Invoke("HandlePlayerMesh", f10);
                Check(slotFrame != null && PickupMap("pendingPlayerMeshes").Count == 1
                    && GateValue<float>(PickupMap("pendingPlayerMeshes")[key], "pendingSince") <= Time.unscaledTime - 0.39f,
                    "a retransmitted fragment cannot slide the fixed reassembly window forward");
                Invoke("TickPlayerMeshes", 0.01f);
                Check(PickupMap("pendingPlayerMeshes").Count == 0 && MeshSlotBytes("pendingPlayerMeshBytes") == 0
                    && MeshSlotBytes("supersededPlayerMeshBytes") == 0,
                    "the fixed first-fragment deadline expires the incomplete frame without leaving bytes behind");

                Invoke("ClearPlayerMeshState");
                Invoke("HandlePlayerMesh", f10);
                Invoke("HandlePlayerMesh", f11);
                Check(PickupMap("pendingPlayerMeshes").Count == 1 && PickupMap("supersededPlayerMeshes").Count == 1,
                    "both slots are held before the timeout evidence");
                object held = PickupMap("pendingPlayerMeshes")[key], displaced = PickupMap("supersededPlayerMeshes")[key];
                SetField(held, "pendingSince", Time.unscaledTime - 0.4f);
                SetField(displaced, "pendingSince", Time.unscaledTime - 0.4f);
                Invoke("TickPlayerMeshes", 0.01f);
                Check(PickupMap("pendingPlayerMeshes").Count == 0 && PickupMap("supersededPlayerMeshes").Count == 0
                    && MeshSlotBytes("pendingPlayerMeshBytes") == 0 && MeshSlotBytes("supersededPlayerMeshBytes") == 0,
                    "the 250ms deadline releases both in-flight slots with non-negative counters");

                Invoke("ClearPlayerMeshState");
                Invoke("HandlePlayerMesh", f10);
                Invoke("HandlePlayerMesh", f11);
                Invoke("HandlePlayerMeshEnds", PlayerMeshEnding(1, 72u, f10[7]));
                Check(PickupMap("pendingPlayerMeshes").Count == 0 && PickupMap("supersededPlayerMeshes").Count == 0
                    && MeshSlotBytes("pendingPlayerMeshBytes") == 0 && MeshSlotBytes("supersededPlayerMeshBytes") == 0,
                    "a reliable mesh ending releases both in-flight slots, not just the pending one");
                Invoke("HandlePlayerMesh", f11b);
                Check(PickupMap("teammateMeshes").Count == 0 && PickupMap("pendingPlayerMeshes").Count == 0
                    && PickupMap("supersededPlayerMeshes").Count == 0,
                    "fragments arriving after an ending cannot resurrect the beam from either slot");
            }
            catch (Exception e) { Check(false, "two-slot mesh bounds fixture: " + e); }
            finally
            {
                Invoke("ClearPlayerMeshState");
                RestoreLifeFixture(fields, maps);
            }
        }
    }

    private static byte[] PlayerMeshMessage(byte slot, uint id, uint sequence, int start, Vector3 origin)
    {
        const int total = 80;
        int count = Math.Min(72, total - start);
        byte[] packet = Packet(0x79, 64 + count * 14);
        packet[5] = slot; packet[6] = (byte)count;
        packet[7] = (byte)typeof(EtgMultiplayerPlugin).GetField("ProtocolRevision", PickupStatic).GetRawConstantValue();
        Put(packet, 8, BitConverter.GetBytes(id));
        Put(packet, 12, BitConverter.GetBytes(sequence));
        Put(packet, 16, BitConverter.GetBytes((ushort)38));
        packet[20] = 1; packet[22] = 3;
        tk2dBaseSprite source = (tk2dBaseSprite)PickupStaticCall("PlayerShotSprite",
            ((Gun)PickupObjectDatabase.GetById(38)).DefaultModule.projectiles[0]);
        Put(packet, 24, BitConverter.GetBytes((ushort)source.spriteId));
        Put(packet, 26, BitConverter.GetBytes((ushort)total));
        Put(packet, 28, BitConverter.GetBytes((ushort)start));
        Put(packet, 30, BitConverter.GetBytes((ushort)924));
        Put(packet, 32, BitConverter.GetBytes(origin.x));
        Put(packet, 36, BitConverter.GetBytes(origin.y));
        Put(packet, 40, BitConverter.GetBytes(origin.z));
        packet[48] = packet[49] = packet[50] = packet[51] = 255;
        packet[54] = (byte)source.gameObject.layer;
        Vector2[] uv = source.GetCurrentSpriteDef().uvs;
        for (int i = 0; i < count; i++)
        {
            int index = start + i, offset = 64 + i * 14;
            Put(packet, offset, BitConverter.GetBytes((short)(index / 4 * 16 + (index % 2 == 1 ? 16 : 0))));
            Put(packet, offset + 2, BitConverter.GetBytes((short)(index % 4 >= 2 ? 16 : 0)));
            Put(packet, offset + 6, BitConverter.GetBytes((ushort)Mathf.RoundToInt(uv[index % 4].x * 65535f)));
            Put(packet, offset + 8, BitConverter.GetBytes((ushort)Mathf.RoundToInt(uv[index % 4].y * 65535f)));
            packet[offset + 10] = packet[offset + 11] = packet[offset + 12] = packet[offset + 13] = 255;
        }
        return packet;
    }

    private void TestPlayerMeshProtocol()
    {
        Dictionary<FieldInfo, object> fields = SaveLifeFields();
        Dictionary<string, Hashtable> maps = SaveLifeMaps();
        using (UdpClient transport = NewTestSocket())
        using (UdpClient shooter = NewTestSocket())
        using (UdpClient observer = NewTestSocket())
        {
            try
            {
                PrepareLifeFixture(transport);
                Invoke("ClearPlayerMeshState");
                Mesh padded = new Mesh();
                padded.vertices = new Vector3[8];
                padded.triangles = new int[] { 0, 3, 1, 2, 3, 0, 0, 0, 0, 0, 0, 0 };
                object[] geometry = new object[] { padded, (ushort)0, 0 };
                MethodInfo readGeometry = typeof(EtgMultiplayerPlugin).GetMethod("ReadQuadPattern", PickupStatic);
                Check((bool)readGeometry.Invoke(null, geometry) && (int)geometry[2] == 4 && (ushort)geometry[1] == 924,
                    "native tiled mesh capacity padding is excluded from the actual drawn geometry");
                padded.triangles = new int[] { 0, 3, 1, 2, 3, 0, 0, 0, 0, 0, 0, 7 };
                Check(!(bool)readGeometry.Invoke(null, geometry),
                    "nonzero malformed tail indices are still rejected instead of silently discarded");
                padded.vertices = new Vector3[100];
                int[] independent = new int[102];
                Array.Copy(new int[] { 0, 3, 1, 2, 3, 0, 4, 7, 5, 6, 7, 4 }, independent, 12);
                padded.triangles = independent;
                Check((bool)readGeometry.Invoke(null, geometry) && (int)geometry[2] == 8 && (ushort)geometry[1] == 924,
                    "native trail vertex and index capacities can grow independently without hiding its drawn quads");
                independent[101] = 7;
                padded.triangles = independent;
                Check(!(bool)readGeometry.Invoke(null, geometry),
                    "independently grown buffers still reject nonzero malformed index tails");
                UnityEngine.Object.Destroy(padded);
                IPEndPoint endpoint = (IPEndPoint)shooter.Client.LocalEndPoint;
                Vector3 origin = GameManager.Instance.PrimaryPlayer.CenterPosition;
                AddLifePeer(endpoint, 1, Guid.NewGuid(), origin);
                AddLifePeer((IPEndPoint)observer.Client.LocalEndPoint, 2, Guid.NewGuid(), origin);
                byte[] first = PlayerMeshMessage(3, 61u, 1u, 0, origin);
                byte[] second = PlayerMeshMessage(3, 61u, 1u, 72, origin);
                Check(IsComplete(first) && IsComplete(second) && first.Length + 12 < 1200,
                    "player mesh fragments have exact bounded layouts below the UDP fragmentation threshold");
                byte[] bad = (byte[])first.Clone();
                Put(bad, 26, BitConverter.GetBytes((ushort)65532));
                Check(!IsComplete(bad) && !IsComplete(Packet(0x79, 55)) && !IsComplete(Packet(0x79, 63)),
                    "oversized and truncated mesh frames are rejected before allocation");
                bad = (byte[])first.Clone();
                bad[55] = 1;
                Check(!IsComplete(bad), "player mesh header keeps byte 55 reserved");
                bad = (byte[])first.Clone();
                bad[21] = 34;
                Check(!(bool)Invoke("HandlePlayerMesh", bad),
                    "player mesh parts above 33 are rejected before allocation");
                int nativeProjectiles = StaticReferenceManager.AllProjectiles.Count;
                float health = GameManager.Instance.PrimaryPlayer.healthHaver.GetCurrentHealth();
                int ammo = GameManager.Instance.PrimaryPlayer.CurrentGun.CurrentAmmo;
                Invoke("RelayPlayerMeshPacket", second, endpoint, false);
                Check(PickupMap("teammateMeshes").Count == 0 && PickupMap("pendingPlayerMeshes").Count == 1,
                    "out-of-order final mesh fragment is retained without rendering a partial beam");
                Invoke("RelayPlayerMeshPacket", first, endpoint, false);
                ulong key = (1ul << 32) | 61u;
                IDictionary meshes = PickupMap("teammateMeshes");
                object remote = meshes[key];
                MeshRenderer renderer = GateValue<MeshRenderer>(remote, "renderer");
                Mesh mesh = GateValue<Mesh>(remote, "mesh");
                Check(remote != null && !meshes.Contains((3ul << 32) | 61u)
                    && ContainsWorldType(ReadDatagrams(observer), 0x79) && ReadDatagrams(shooter).Count == 0,
                    "mesh shooter identity comes from the connection and relay excludes the shooter");
                Check(renderer != null && mesh.vertexCount == 80 && renderer.GetComponent<Projectile>() == null
                    && renderer.GetComponent<BeamController>() == null && renderer.GetComponent<SpeculativeRigidbody>() == null
                    && renderer.GetComponents<Collider>().Length == 0,
                    "assembled teammate mesh has only visual components and the complete native quad geometry");
                tk2dBaseSprite source = (tk2dBaseSprite)PickupStaticCall("PlayerShotSprite",
                    ((Gun)PickupObjectDatabase.GetById(38)).DefaultModule.projectiles[0]);
                Check(renderer.sharedMaterial.mainTexture == source.GetCurrentSpriteDef().material.mainTexture
                    && (mesh.uv[0] - source.GetCurrentSpriteDef().uvs[0]).sqrMagnitude < 1e-8f,
                    "mesh visual uses the actual native texture and precise atlas UV coordinates");
                byte[] layered = PlayerMeshMessage(1, 64u, 1u, 0, origin);
                byte[] layeredEnd = PlayerMeshMessage(1, 64u, 1u, 72, origin);
                layered[54] = layeredEnd[54] = (byte)LayerMask.NameToLayer("FG_Critical");
                Invoke("HandlePlayerMesh", layered);
                Invoke("HandlePlayerMesh", layeredEnd);
                object layeredMesh = meshes[(1ul << 32) | 64u];
                Check(GateValue<MeshRenderer>(layeredMesh, "renderer").gameObject.layer == LayerMask.NameToLayer("FG_Critical"),
                    "detached trail visuals preserve the native runtime foreground layer");
                Invoke("DestroyPlayerMesh", (1ul << 32) | 64u);
                layered[54] = 32;
                Check(!(bool)Invoke("HandlePlayerMesh", layered), "invalid Unity layers are rejected before rendering");
                Check(StaticReferenceManager.AllProjectiles.Count == nativeProjectiles
                    && GameManager.Instance.PrimaryPlayer.healthHaver.GetCurrentHealth() == health
                    && GameManager.Instance.PrimaryPlayer.CurrentGun.CurrentAmmo == ammo,
                    "mesh rendering cannot create projectiles, deal damage or consume ammunition");
                object previous = GateValue<object>(remote, "frame");
                Vector3 moved = origin + Vector3.up;
                first = PlayerMeshMessage(1, 61u, 2u, 0, moved);
                second = PlayerMeshMessage(1, 61u, 2u, 72, moved);
                Invoke("HandlePlayerMesh", first);
                Check(ReferenceEquals(GateValue<object>(remote, "frame"), previous),
                    "a new incomplete mesh frame leaves the last complete visual unchanged");
                bad = (byte[])second.Clone();
                Put(bad, 32, BitConverter.GetBytes(float.NaN));
                Check(!(bool)Invoke("HandlePlayerMesh", bad) && ReferenceEquals(GateValue<object>(remote, "frame"), previous),
                    "non-finite mesh origins cannot partially replace the previous frame");
                bad = (byte[])second.Clone();
                Put(bad, 44, BitConverter.GetBytes(float.PositiveInfinity));
                Check(!(bool)Invoke("HandlePlayerMesh", bad),
                    "non-finite player mesh emission is rejected");
                bad = (byte[])second.Clone();
                Put(bad, 56, BitConverter.GetBytes(float.NaN));
                Check(!(bool)Invoke("HandlePlayerMesh", bad),
                    "non-finite part33 black-bullet material values are rejected");
                bad = (byte[])second.Clone();
                Put(bad, 60, BitConverter.GetBytes(float.NegativeInfinity));
                Check(!(bool)Invoke("HandlePlayerMesh", bad),
                    "non-finite part33 emissive-color material values are rejected");
                bad = (byte[])second.Clone();
                Put(bad, 56, BitConverter.GetBytes(50001f));
                Check(!(bool)Invoke("HandlePlayerMesh", bad),
                    "part33 black-bullet material values are bounded");
                bad = (byte[])second.Clone();
                Put(bad, 60, BitConverter.GetBytes(-50001f));
                Check(!(bool)Invoke("HandlePlayerMesh", bad),
                    "part33 emissive-color material values are bounded");
                bad = (byte[])second.Clone();
                Put(bad, 36, BitConverter.GetBytes(moved.y + 3f));
                Check(!(bool)Invoke("HandlePlayerMesh", bad),
                    "fragments with conflicting metadata cannot be assembled into one frame");
                Invoke("HandlePlayerMesh", second);
                Invoke("HandlePlayerMesh", PlayerMeshMessage(1, 61u, 1u, 0, origin));
                Check(renderer.transform.position == moved
                    && GateValue<uint>(GateValue<object>(GateValue<object>(remote, "frame"), "shot"), "sequence") == 2u,
                    "complete newer geometry commits once and old fragments cannot rewind it");
                Check(!(bool)Invoke("HandlePlayerMesh", PlayerMeshMessage(0, 62u, 3u, 0, origin)),
                    "a local shooter never renders a second copy of its own native beam");
                byte[] ending = Packet(0x7A, 12);
                ending[5] = 1; ending[6] = 1; ending[7] = first[7];
                Put(ending, 8, BitConverter.GetBytes(61u));
                Check(IsComplete(ending) && !IsComplete(Packet(0x7A, 11)), "mesh endings reject truncated id lists");
                Invoke("HandlePlayerMeshEnds", ending);
                Invoke("HandlePlayerMesh", first);
                Invoke("HandlePlayerMesh", second);
                Check(meshes.Count == 0 && PickupMap("pendingPlayerMeshes").Count == 0,
                    "a reliable mesh ending clears incomplete frames and blocks delayed visual resurrection");
                Put(ending, 8, BitConverter.GetBytes(62u));
                Invoke("HandlePlayerMeshEnds", ending);
                Invoke("HandlePlayerMesh", PlayerMeshMessage(1, 62u, 4u, 72, origin));
                Check(PickupMap("pendingPlayerMeshes").Count == 0,
                    "an ending received before all mesh fragments still prevents a late beam");
                Invoke("HandlePlayerMesh", PlayerMeshMessage(1, 63u, 5u, 0, origin));
                Invoke("HandlePlayerMesh", PlayerMeshMessage(1, 63u, 5u, 72, origin));
                object expiring = meshes[(1ul << 32) | 63u];
                object shot = GateValue<object>(GateValue<object>(expiring, "frame"), "shot");
                SetField(shot, "lastPacket", Time.unscaledTime - 1f);
                Invoke("TickPlayerMeshes", 0.01f);
                Check(meshes.Count == 0, "a missing mesh ending still expires the stale visual");
                Check((bool)PickupStaticCall("IsWorldPayload", (byte)0x79)
                    && (bool)PickupStaticCall("IsWorldPayload", (byte)0x7A),
                    "beam and trail geometry is isolated by session and floor");
                foreach (PickupObject item in PickupObjectDatabase.Instance.Objects)
                {
                    Gun gun = item as Gun;
                    if (gun == null || gun.DefaultModule == null || gun.DefaultModule.projectiles.Count == 0
                        || gun.DefaultModule.projectiles[0] == null) continue;
                    BeamController beam = gun.DefaultModule.projectiles[0].GetComponent<BeamController>();
                    if (beam != null) Write("BEAM ASSET id=" + gun.PickupObjectId + " name=" + gun.name + " type="
                        + beam.GetType().Name + (beam is BasicBeamController ? " bones=" + ((BasicBeamController)beam).boneType : ""));
                }
            }
            catch (Exception e) { Check(false, "player mesh fixture: " + e); }
            finally
            {
                Invoke("ClearPlayerMeshState");
                RestoreLifeFixture(fields, maps);
            }
        }
    }
}
