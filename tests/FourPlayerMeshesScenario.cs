using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private Gun meshTestGun;
    private bool meshTestFiring, meshTestSweep;
    private int meshFirePulseFrame = -1, meshReleasePulseFrame = -1;
    private float meshSweepStarted;
    private bool lostMeshFragment, lostMeshEnd;
    private Projectile meshTrailProjectile;
    private TrailController meshTrailNative;
    private bool meshTrailObservation;

    private void InstallPlayerMeshTestHooks()
    {
        if (Argument(Environment.GetCommandLineArgs(), "-etgm-four-scenario") != "meshes") return;
        new HarmonyLib.Harmony("com.local.etg.multiplayer.fourtest.playermeshes").Patch(
            typeof(EtgMultiplayerPlugin).GetMethod("HandleWorldPacket", Hidden),
            prefix: new HarmonyLib.HarmonyMethod(typeof(FourPlayerScenario).GetMethod("DropFirstPlayerMesh")));
        new HarmonyLib.Harmony("com.local.etg.multiplayer.fourtest.meshinput").Patch(
            HarmonyLib.AccessTools.Method(typeof(PlayerController), "Update"),
            postfix: new HarmonyLib.HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ConsumeMeshInputPulse")));
    }

    public static bool DropFirstPlayerMesh(byte[] data)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.role == "A") return true;
        if (data[4] == 0x79 && !test.lostMeshFragment)
        { test.lostMeshFragment = true; test.Log("TEST DROP first mesh fragment"); return false; }
        if (data[4] == 0x7A && !test.lostMeshEnd)
        { test.lostMeshEnd = true; test.Log("TEST DROP first mesh ending"); return false; }
        return true;
    }

    private void Update()
    {
        if (!meshTestFiring || meshTestGun == null || !GameManager.HasInstance) return;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (player == null) return;
        float angle = meshTestSweep ? Mathf.Sin((Time.unscaledTime - meshSweepStarted) * 2f) * 32f : 0f;
        Vector2 aim = player.CenterPosition + BraveMathCollege.DegreesToVector(angle, 15f);
        player.forceAimPoint = aim;
        player.ForceIdleFacePoint(aim - player.CenterPosition, false);
        meshTestGun.HandleAimRotation(aim);
    }

    public static void ConsumeMeshInputPulse(PlayerController __instance)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || !GameManager.HasInstance || __instance != GameManager.Instance.PrimaryPlayer) return;
        if (test.meshFirePulseFrame >= 0)
        { __instance.forceFireDown = false; test.meshFirePulseFrame = -1; }
        if (test.meshReleasePulseFrame >= 0)
        { __instance.forceFireUp = false; test.meshReleasePulseFrame = -1; }
    }

    private Gun FindMeshTestGun(int kind)
    {
        foreach (PickupObject item in PickupObjectDatabase.Instance.Objects)
        {
            Gun gun = item as Gun;
            if (gun == null || gun.DefaultModule == null || gun.DefaultModule.projectiles.Count == 0) continue;
            Projectile projectile = gun.DefaultModule.projectiles[0];
            if (projectile == null) continue;
            BeamController beam = projectile.GetComponent<BeamController>();
            BasicBeamController basic = beam as BasicBeamController;
            bool matches = kind == 0 ? basic != null && basic.boneType == BasicBeamController.BeamBoneType.Straight
                : kind == 1 ? basic != null && basic.boneType == BasicBeamController.BeamBoneType.Projectile
                : kind == 2 ? beam is RaidenBeamController
                : kind == 3 ? beam is ReverseBeamController
                : beam == null && gun.DefaultModule.shootStyle != ProjectileModule.ShootStyle.Charged
                    && projectile.GetComponentInChildren<TrailController>(true) != null;
            if (matches) return gun;
        }
        return null;
    }

    private BeamController LocalTestBeam()
    {
        if (meshTestGun == null) return null;
        foreach (ModuleShootData module in meshTestGun.ActiveBeams)
            if (module.beam != null) return module.beam;
        return null;
    }

    private MeshFilter MeshForSlot(int slot, bool trail)
    {
        if (slot == Field<byte>("mySlot"))
        {
            if (trail) return meshTrailNative != null ? meshTrailNative.GetComponent<MeshFilter>() : null;
            BeamController beam = LocalTestBeam();
            return beam == null ? null : beam.GetComponent<MeshFilter>();
        }
        MeshFilter result = null;
        foreach (object remote in Map("teammateMeshes").Values)
        {
            object frame = Value<object>(remote, "frame"), shot = Value<object>(frame, "shot");
            MeshRenderer renderer = Value<MeshRenderer>(remote, "renderer");
            Mesh mesh = Value<Mesh>(remote, "mesh");
            if (Value<int>(shot, "owner") != slot || renderer == null || !renderer.enabled || mesh == null) continue;
            if (result == null || mesh.vertexCount > result.sharedMesh.vertexCount) result = renderer.GetComponent<MeshFilter>();
        }
        return result;
    }

    private bool MeshVisible(int slot, bool trail)
    {
        MeshFilter filter = MeshForSlot(slot, trail);
        return filter != null && filter.sharedMesh != null && filter.sharedMesh.vertexCount > 4
            && filter.GetComponent<Renderer>().enabled && filter.GetComponent<Renderer>().bounds.size.sqrMagnitude > 0.2f;
    }

    private static uint MeshGeometryHash(MeshFilter filter)
    {
        uint hash = 2166136261;
        foreach (Vector3 vertex in filter.sharedMesh.vertices)
        {
            Vector3 point = filter.transform.TransformPoint(vertex);
            hash = unchecked((hash ^ (uint)Mathf.RoundToInt(point.x * 64f)) * 16777619);
            hash = unchecked((hash ^ (uint)Mathf.RoundToInt(point.y * 64f)) * 16777619);
        }
        return hash;
    }

    private void BeginNativeBeamFire()
    {
        meshTestSweep = false;
        meshTestFiring = true;
        Update();
        meshTestGun.ClearCooldowns();
        meshTestGun.ClearReloadData();
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.forceFireUp = false;
        player.forceFire = player.forceFireDown = true;
        meshFirePulseFrame = Time.frameCount;
        Log("BEAM INPUT gun=" + meshTestGun.PickupObjectId + " name=" + meshTestGun.name + " ammo=" + meshTestGun.CurrentAmmo);
    }

    private void EndNativeBeamFire()
    {
        meshTestFiring = false;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.forceFire = player.forceFireDown = false;
        player.forceFireUp = true;
        meshReleasePulseFrame = Time.frameCount;
    }

    private void TraceNativeBeamMesh()
    {
        BeamController beam = LocalTestBeam();
        if (beam == null) { Log("MESH SOURCE no active native beam"); return; }
        Log("MESH SOURCE projectile=" + beam.projectile + " registered="
            + StaticReferenceManager.AllProjectiles.Contains(beam.projectile) + " owner=" + beam.projectile.Owner
            + " local=" + GameManager.Instance.PrimaryPlayer + " gun=" + beam.projectile.PossibleSourceGun
            + " vitalsReady=" + mod.GetType().GetMethod("LocalVitalsReady", Hidden).Invoke(mod, null)
            + " worldReady=" + mod.GetType().GetMethod("CanCreateEnemyDummies", Hidden).Invoke(mod, null)
            + " tracked=" + Map("localPlayerMeshes").Count + " bytes=" + Field<long>("playerMeshBytesSent")
            + " activeBeams=" + meshTestGun.ActiveBeams.Count + " modules="
            + (meshTestGun.Volley != null ? meshTestGun.Volley.projectiles.Count : 1));
        foreach (tk2dBaseSprite sprite in beam.GetComponentsInChildren<tk2dBaseSprite>(true))
        {
            MeshFilter filter = sprite.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) continue;
            Mesh mesh = filter.sharedMesh;
            object[] pattern = new object[] { mesh, (ushort)0, 0 };
            bool valid = (bool)mod.GetType().GetMethod("ReadQuadPattern", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, pattern);
            Vector2 uvMin = new Vector2(999f, 999f), uvMax = new Vector2(-999f, -999f);
            foreach (Vector2 uv in mesh.uv) { uvMin = Vector2.Min(uvMin, uv); uvMax = Vector2.Max(uvMax, uv); }
            int[] triangles = mesh.triangles;
            List<string> head = new List<string>(), tail = new List<string>();
            for (int i = 0; i < Math.Min(12, triangles.Length); i++) head.Add(triangles[i].ToString());
            for (int i = Math.Max(0, triangles.Length - 12); i < triangles.Length; i++) tail.Add(triangles[i].ToString());
            Log("MESH PART " + sprite.name + " active=" + sprite.gameObject.activeInHierarchy
                + "/" + sprite.renderer.enabled + " collection=" + sprite.Collection + " vertices=" + mesh.vertexCount
                + " triangles=" + triangles.Length + " submeshes=" + mesh.subMeshCount
                + " pattern=" + valid + "/" + pattern[1] + " activeVertices=" + pattern[2]
                + " uv=" + uvMin + ".." + uvMax + " tracked=" + Map("localPlayerMeshes").Contains(filter)
                + " head=" + string.Join(",", head.ToArray()) + " tail=" + string.Join(",", tail.ToArray()));
        }
    }

    // Split out of CheckMeshPixels so another fixture can reuse the *same* pixel criterion instead
    // of re-implementing it: sample the projected centre of each quad and count the samples the mesh
    // contributes - bright pixels for the local mesh, pixels that change when the replica is hidden
    // for one frame for a remote one.
    private sealed class MeshPixelCount
    {
        public int pixels;
        public int samples;
    }

    private IEnumerator CountMeshPixels(int slot, bool trail, MeshPixelCount count)
    {
        yield return new WaitForEndOfFrame();
        MeshFilter filter = MeshForSlot(slot, trail);
        Renderer renderer = filter.GetComponent<Renderer>();
        Camera camera = GameManager.Instance.MainCameraController.Camera;
        Texture2D beforeFrame = ScreenCapture.CaptureScreenshotAsTexture(1);
        Color32[] before = beforeFrame.GetPixels32();
        int width = beforeFrame.width, height = beforeFrame.height;
        HashSet<int> samples = new HashSet<int>();
        Vector3[] vertices = filter.sharedMesh.vertices;
        for (int i = 0; i + 3 < vertices.Length; i += 4)
        {
            Vector3 center = (vertices[i] + vertices[i + 1] + vertices[i + 2] + vertices[i + 3]) * 0.25f;
            Vector3 screen = camera.WorldToScreenPoint(filter.transform.TransformPoint(center));
            if (screen.z <= 0f) continue;
            for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                {
                    int x = (int)screen.x + dx, y = (int)screen.y + dy;
                    if (x >= 0 && x < width && y >= 0 && y < height) samples.Add(y * width + x);
                }
        }
        int visible = 0;
        if (slot == Field<byte>("mySlot"))
        {
            foreach (int sample in samples)
                if (before[sample].r + before[sample].g + before[sample].b > 180) visible++;
        }
        else
        {
            List<Renderer> sameShooter = new List<Renderer>();
            foreach (object remote in Map("teammateMeshes").Values)
            {
                object shot = Value<object>(Value<object>(remote, "frame"), "shot");
                if (Value<int>(shot, "owner") == slot)
                {
                    MeshRenderer component = Value<MeshRenderer>(remote, "renderer");
                    if (component != null && component.enabled) sameShooter.Add(component);
                }
            }
            Camera.CameraCallback hide = delegate(Camera rendering)
            {
                if (rendering == camera)
                    foreach (Renderer component in sameShooter) if (component != null) component.enabled = false;
            };
            Camera.onPreCull += hide;
            yield return new WaitForEndOfFrame();
            Texture2D afterFrame = ScreenCapture.CaptureScreenshotAsTexture(1);
            Camera.onPreCull -= hide;
            foreach (Renderer component in sameShooter) if (component != null) component.enabled = true;
            Color32[] after = afterFrame.GetPixels32();
            foreach (int sample in samples)
                if (Math.Abs(before[sample].r - after[sample].r) + Math.Abs(before[sample].g - after[sample].g)
                    + Math.Abs(before[sample].b - after[sample].b) > 80) visible++;
            UnityEngine.Object.Destroy(afterFrame);
        }
        UnityEngine.Object.Destroy(beforeFrame);
        count.pixels = visible;
        count.samples = samples.Count;
    }

    private IEnumerator CheckMeshPixels(int slot, bool trail)
    {
        MeshPixelCount count = new MeshPixelCount();
        yield return CountMeshPixels(slot, trail, count);
        Check(count.pixels >= 8, "slot " + slot + " mesh contributes actual visible pixels in its projected geometry (pixels=" + count.pixels + ")");
    }

    private void WriteMeshState(string stage, int slot, Gun template)
    {
        MeshFilter filter = MeshForSlot(slot, false);
        Texture texture = filter.GetComponent<Renderer>().sharedMaterial.mainTexture;
        File.WriteAllText(Path.Combine(directory, stage + ".tsv"),
            "slot\tgun\ttype\ttexture\tvertices\n" + slot + "\t" + template.PickupObjectId + "\t"
            + template.DefaultModule.projectiles[0].GetComponent<BeamController>().GetType().Name + "\t"
            + texture.name + "\t" + filter.sharedMesh.vertexCount + "\n");
    }

    // ---- R5-M01/M02: two in-flight mesh slots (plan 8.4/8.6) --------------
    // The fragments are byte-identical in layout to BuildPlayerMeshPacket, but
    // this fixture delivers them at the receive boundary in a directed order,
    // so the plan's interleave and eviction matrix are deterministic instead of
    // depending on network timing.
    private object MeshInvoke(string name, params object[] args)
    {
        MethodInfo method = typeof(EtgMultiplayerPlugin).GetMethod(name, Hidden);
        if (name != "HandlePlayerMesh" && name != "HandlePlayerMeshEnds") return method.Invoke(mod, args);
        byte[] packet = (byte[])args[0];
        object owner = typeof(EtgMultiplayerPlugin).GetMethod("PlayerShotPeer", Hidden)
            .Invoke(mod, new object[] { (int)packet[5] });
        if (owner == null || Value<uint>(owner, "originBinding") == 0)
            throw new InvalidOperationException("Mesh receive fixture requires an admitted owner binding.");
        uint previousBinding = Field<uint>("currentEnvelopeBinding");
        SetProductField(mod, "currentEnvelopeBinding", Value<uint>(owner, "originBinding"));
        try { return method.Invoke(mod, new object[] { packet, null }); }
        finally { SetProductField(mod, "currentEnvelopeBinding", previousBinding); }
    }

    private long MeshCounter(string name)
    {
        FieldInfo field = typeof(EtgMultiplayerPlugin).GetField(name, Hidden);
        return field == null ? -1L : Convert.ToInt64(field.GetValue(mod));
    }

    private static void SetProductField(object target, string name, object value)
    {
        target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .SetValue(target, value);
    }

    private static void PutShort(byte[] packet, int offset, int value)
    {
        packet[offset] = (byte)value;
        packet[offset + 1] = (byte)(value >> 8);
    }

    private static byte[] InterleaveMeshMessage(byte slot, uint id, uint sequence, int start, Vector3 origin)
    {
        const int total = 80;
        int count = Math.Min(72, total - start);
        tk2dBaseSprite source = (tk2dBaseSprite)typeof(EtgMultiplayerPlugin)
            .GetMethod("PlayerShotSprite", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { ((Gun)PickupObjectDatabase.GetById(38)).DefaultModule.projectiles[0] });
        byte[] packet = new byte[56 + count * 14];
        Array.Copy(BitConverter.GetBytes(0x4D475445u), 0, packet, 0, 4);
        packet[4] = 0x79; packet[5] = slot; packet[6] = (byte)count;
        packet[7] = (byte)typeof(EtgMultiplayerPlugin)
            .GetField("ProtocolRevision", BindingFlags.Static | BindingFlags.NonPublic).GetRawConstantValue();
        Array.Copy(BitConverter.GetBytes(id), 0, packet, 8, 4);
        Array.Copy(BitConverter.GetBytes(sequence), 0, packet, 12, 4);
        PutShort(packet, 16, 38);
        packet[20] = 1; packet[22] = 3;
        PutShort(packet, 24, source.spriteId);
        PutShort(packet, 26, total);
        PutShort(packet, 28, start);
        PutShort(packet, 30, 924);
        Array.Copy(BitConverter.GetBytes(origin.x), 0, packet, 32, 4);
        Array.Copy(BitConverter.GetBytes(origin.y), 0, packet, 36, 4);
        Array.Copy(BitConverter.GetBytes(origin.z), 0, packet, 40, 4);
        packet[48] = packet[49] = packet[50] = packet[51] = 255;
        packet[54] = (byte)source.gameObject.layer;
        Vector2[] uv = source.GetCurrentSpriteDef().uvs;
        for (int i = 0; i < count; i++)
        {
            int index = start + i, offset = 56 + i * 14;
            PutShort(packet, offset, index / 4 * 16 + (index % 2 == 1 ? 16 : 0));
            PutShort(packet, offset + 2, index % 4 >= 2 ? 16 : 0);
            PutShort(packet, offset + 6, Mathf.RoundToInt(uv[index % 4].x * 65535f));
            PutShort(packet, offset + 8, Mathf.RoundToInt(uv[index % 4].y * 65535f));
            packet[offset + 10] = packet[offset + 11] = packet[offset + 12] = packet[offset + 13] = 255;
        }
        return packet;
    }

    private static byte[] InterleaveMeshEnding(byte slot, uint id, byte revision)
    {
        byte[] ending = new byte[12];
        Array.Copy(BitConverter.GetBytes(0x4D475445u), 0, ending, 0, 4);
        ending[4] = 0x7A; ending[5] = slot; ending[6] = 1; ending[7] = revision;
        Array.Copy(BitConverter.GetBytes(id), 0, ending, 8, 4);
        return ending;
    }

    private object MeshSlotFrame(string map, byte owner, uint id)
    {
        IDictionary slot = Map(map);
        ulong key = ((ulong)owner << 32) | id;
        return slot.Contains(key) ? slot[key] : null;
    }

    private static uint MeshFrameSequence(object frame)
    { return frame == null ? 0u : Value<uint>(Value<object>(frame, "shot"), "sequence"); }

    // teammateMeshes stores a RemotePlayerMesh wrapper around the frame.
    private uint MeshDisplaySequence(byte owner, uint id)
    {
        object remote = MeshSlotFrame("teammateMeshes", owner, id);
        return remote == null ? 0u : MeshFrameSequence(Value<object>(remote, "frame"));
    }

    private Vector3 MeshRemoteOrigin(byte owner, uint id)
    {
        object remote = MeshSlotFrame("teammateMeshes", owner, id);
        if (remote == null) return new Vector3(float.NaN, 0f, 0f);
        MeshRenderer renderer = Value<MeshRenderer>(remote, "renderer");
        return renderer == null ? new Vector3(float.NaN, 0f, 0f) : renderer.transform.position;
    }

    private int MeshRemoteVertices(byte owner, uint id)
    {
        object remote = MeshSlotFrame("teammateMeshes", owner, id);
        if (remote == null) return -1;
        Mesh mesh = Value<Mesh>(remote, "mesh");
        return mesh == null ? -1 : mesh.vertexCount;
    }

    // R5-M02 (real UDP variant, plan 8.6): the same N/N+1 interleave, but driven
    // through the product's real directed send (SendWorldPacket -> world envelope
    // -> socket) and the real receive path, so reassembly sees genuine reordering,
    // duplication and loss from the fault proxy instead of in-process delivery.
    // The host crafts datagrams for its own slot and the observer checks its
    // reassembly state at the phase barriers.
    // The crafted mesh describes slot 0 (a teammate of every other player), and the
    // observing process is slot 3: the product refuses a mesh that names the
    // receiver's own slot (`slot == mySlot`), so the two must differ.
    private const byte MeshUdpMeshSlot = 0;
    private const byte MeshUdpObserverSlot = 3;
    private const uint MeshUdpBaseId = 0x7F100000u;

    private PeerHandle MeshPeerHandle(byte slot)
    {
        foreach (DictionaryEntry entry in Map("peers"))
            if (Value<int>(entry.Value, "assignedSlot") == slot)
                return (PeerHandle)entry.Key;
        return new PeerHandle();
    }

    private void SendMeshOverUdp(PeerHandle to, byte[] packet)
    {
        // The product's own directed world send: WrapWorldPacket + SendTo, with the
        // wrap result recorded by the caller so the evidence shows whether the
        // datagram really carried the envelope the receiving client requires.
        MeshInvoke("SendWorldPacket", packet, to);
    }

    private IEnumerator RunMeshTwoSlotRealUdp(byte target, byte observer, uint id, Vector3 origin)
    {
        Vector3 older = origin, newer = origin + Vector3.up * 3f;
        bool isTarget = Field<byte>("mySlot") == observer;
        long pendingBaseline = -1, supersededBaseline = -1, conflictsBaseline = -1;
        if (isTarget)
        {
            pendingBaseline = MeshCounter("pendingPlayerMeshBytes");
            supersededBaseline = MeshCounter("supersededPlayerMeshBytes");
            conflictsBaseline = MeshCounter("meshConflictRejects");
        }
        if (role == "A")
        {
            PeerHandle peer = MeshPeerHandle(observer);
            Check(peer.IsValid, "the host knows the handle of the UDP mesh observer");
            yield return BossBarrier("mesh-udp-ready");
            if (peer.IsValid)
            {
                byte[] inner = InterleaveMeshMessage(target, id, 10u, 0, older);
                byte[] wrapped = (byte[])MeshInvoke("WrapWorldPacket", inner);
                // Evidence for the send path itself: an unwrapped mesh is a world
                // payload and a started session refuses it on the receiving client,
                // so the datagram must actually be enveloped here.
                Log("MESH-UDP-SEND role=" + role + " meshSlot=" + target + " observer=" + observer + " endpoint=" + peer
                    + " inner=" + inner.Length + " wrapped=" + wrapped.Length
                    + " enveloped=" + (wrapped.Length != inner.Length));
                SendMeshOverUdp(peer, inner);
                SendMeshOverUdp(peer, InterleaveMeshMessage(target, id, 11u, 0, newer));
            }
        }
        else yield return BossBarrier("mesh-udp-ready");
        if (isTarget)
            yield return WaitForProduct("both in-flight UDP sequences open a slot on " + role, delegate
            {
                return MeshFrameSequence(MeshSlotFrame("pendingPlayerMeshes", target, id)) == 11u
                    && MeshFrameSequence(MeshSlotFrame("supersededPlayerMeshes", target, id)) == 10u;
            }, 8f);
        yield return BossBarrier("mesh-udp-phase1");
        if (role == "A")
        {
            PeerHandle peer = MeshPeerHandle(observer);
            if (peer.IsValid)
            {
                SendMeshOverUdp(peer, InterleaveMeshMessage(target, id, 10u, 72, older));
                SendMeshOverUdp(peer, InterleaveMeshMessage(target, id, 11u, 72, newer));
                // A duplicate of the fragment just sent: over the real path it can be
                // reordered or repeated, and it must still be counted once.
                SendMeshOverUdp(peer, InterleaveMeshMessage(target, id, 10u, 72, older));
            }
        }
        if (isTarget)
            yield return WaitForProduct("the UDP-delivered newer frame advances to display on " + role,
                delegate { return MeshDisplaySequence(target, id) == 11u; }, 8f);
        yield return BossBarrier("mesh-udp-phase2");
        if (isTarget)
        {
            Check(MeshDisplaySequence(target, id) == 11u,
                "the UDP-delivered newer frame is the displayed one on " + role);
            Check(MeshRemoteVertices(target, id) == 80,
                "the UDP-reassembled frame has the full native vertex count on " + role);
            Check(MeshCounter("pendingPlayerMeshBytes") == pendingBaseline
                && MeshCounter("supersededPlayerMeshBytes") == supersededBaseline,
                "both UDP frames released exactly their own bytes on " + role);
            Check(MeshCounter("meshConflictRejects") == conflictsBaseline,
                "reordered or duplicated UDP fragments are never treated as conflicts on " + role);
        }
        // Let stragglers from the fault proxy land before the state is cleared: a
        // late duplicate must not be able to reopen a slot after the release check.
        yield return YieldUnscaled(0.7f);
        yield return BossBarrier("mesh-udp-complete");
    }

    // R5-M01: N fragment 1 -> N+1 fragment 1 -> N fragment 2 -> N+1 fragment 2.
    private void RunMeshTwoSlotInterleave(byte target, uint id, Vector3 origin)
    {
        const long frameBytes = 80 * 24L;
        Vector3 older = origin, newer = origin + Vector3.up * 3f;
        byte[] n1 = InterleaveMeshMessage(target, id, 10u, 0, older);
        byte[] n2 = InterleaveMeshMessage(target, id, 10u, 72, older);
        byte[] m1 = InterleaveMeshMessage(target, id, 11u, 0, newer);
        byte[] m2 = InterleaveMeshMessage(target, id, 11u, 72, newer);
        long pendingBefore = MeshCounter("pendingPlayerMeshBytes");
        long supersededBefore = MeshCounter("supersededPlayerMeshBytes");
        Check((bool)MeshInvoke("HandlePlayerMesh", n1) && (bool)MeshInvoke("HandlePlayerMesh", m1),
            "M01 both in-flight sequences open a slot for slot " + target);
        Check(MeshFrameSequence(MeshSlotFrame("pendingPlayerMeshes", target, id)) == 11u
            && MeshFrameSequence(MeshSlotFrame("supersededPlayerMeshes", target, id)) == 10u,
            "M01 the newest sequence takes the pending slot and the displaced frame keeps its own slot");
        Check(MeshCounter("pendingPlayerMeshBytes") == pendingBefore + frameBytes
            && MeshCounter("supersededPlayerMeshBytes") == supersededBefore + frameBytes,
            "M01 each in-flight slot accounts exactly one frame of bytes (pending+=" + (MeshCounter("pendingPlayerMeshBytes") - pendingBefore)
            + " superseded+=" + (MeshCounter("supersededPlayerMeshBytes") - supersededBefore) + ")");
        long evictions = MeshCounter("supersededMeshEvictions");
        Check((bool)MeshInvoke("HandlePlayerMesh", n1) && MeshCounter("pendingPlayerMeshBytes") == pendingBefore + frameBytes
            && MeshCounter("supersededPlayerMeshBytes") == supersededBefore + frameBytes
            && MeshCounter("supersededMeshEvictions") == evictions,
            "M01 a retransmitted fragment is counted once and cannot evict or re-time either slot");
        MeshInvoke("HandlePlayerMesh", n2);
        Check(MeshDisplaySequence(target, id) == 10u && MeshRemoteOrigin(target, id) == older
            && MeshRemoteVertices(target, id) == 80,
            "M01 the displaced frame completes and renders at its own native origin while the newer frame is partial");
        Check(MeshCounter("pendingPlayerMeshBytes") == pendingBefore + frameBytes
            && MeshCounter("supersededPlayerMeshBytes") == supersededBefore,
            "M01 publishing the older frame releases exactly the slot it occupied");
        Check(MeshCounter("supersededMeshCompletions") >= 1,
            "M01 the completed displaced frame is counted as a two-slot recovery, not a drop");
        Check((bool)MeshInvoke("HandlePlayerMesh", m2) && MeshDisplaySequence(target, id) == 11u
            && MeshRemoteOrigin(target, id) == newer && MeshCounter("pendingPlayerMeshBytes") == pendingBefore
            && MeshCounter("supersededPlayerMeshBytes") == supersededBefore
            && MeshSlotFrame("pendingPlayerMeshes", target, id) == null
            && MeshSlotFrame("supersededPlayerMeshes", target, id) == null,
            "M01 the newer frame advances the display and both slots release exactly their own bytes");
        Check((bool)MeshInvoke("HandlePlayerMesh", n2) && MeshDisplaySequence(target, id) == 11u
            && MeshRemoteOrigin(target, id) == newer
            && MeshSlotFrame("pendingPlayerMeshes", target, id) == null
            && MeshSlotFrame("supersededPlayerMeshes", target, id) == null,
            "M01 a late fragment of the displayed-over frame cannot rewind the committed geometry");
    }

    // R5-M02: third frame, conflicting duplicate, 250ms window, ending first.
    private void RunMeshTwoSlotBounds(byte target, uint id, Vector3 origin)
    {
        byte[] f10 = InterleaveMeshMessage(target, id, 10u, 0, origin);
        byte[] f10b = InterleaveMeshMessage(target, id, 10u, 72, origin);
        byte[] f11 = InterleaveMeshMessage(target, id, 11u, 0, origin + Vector3.up);
        byte[] f11b = InterleaveMeshMessage(target, id, 11u, 72, origin + Vector3.up);
        byte[] f12 = InterleaveMeshMessage(target, id, 12u, 0, origin + Vector3.up * 2f);
        MeshInvoke("HandlePlayerMesh", f10);
        MeshInvoke("HandlePlayerMesh", f11);
        long evictions = MeshCounter("supersededMeshEvictions");
        Check((bool)MeshInvoke("HandlePlayerMesh", f12)
            && MeshFrameSequence(MeshSlotFrame("pendingPlayerMeshes", target, id)) == 12u
            && MeshFrameSequence(MeshSlotFrame("supersededPlayerMeshes", target, id)) == 11u,
            "M02 a third newer sequence keeps exactly two bounded slots and evicts the oldest");
        Check(MeshCounter("supersededMeshEvictions") == evictions + 1,
            "M02 the oldest incomplete slot's eviction is counted with its byte release");
        MeshInvoke("HandlePlayerMesh", f10b);
        Check(MeshFrameSequence(MeshSlotFrame("supersededPlayerMeshes", target, id)) == 11u
            && MeshFrameSequence(MeshSlotFrame("pendingPlayerMeshes", target, id)) == 12u
            && MeshSlotFrame("teammateMeshes", target, id) == null,
            "M02 a fragment of the evicted frame cannot open a third slot or resurrect it");

        MeshInvoke("ClearPlayerMeshState");
        MeshInvoke("HandlePlayerMesh", f10);
        long conflicts = MeshCounter("meshConflictRejects");
        byte[] conflict = (byte[])f10.Clone();
        Array.Copy(BitConverter.GetBytes((short)1234), 0, conflict, 56, 2);
        Check(!(bool)MeshInvoke("HandlePlayerMesh", conflict)
            && MeshSlotFrame("pendingPlayerMeshes", target, id) == null && MeshCounter("pendingPlayerMeshBytes") == 0
            && MeshCounter("meshConflictRejects") == conflicts + 1,
            "M02 a same-index conflicting fragment rejects its frame instead of being counted twice");
        MeshInvoke("HandlePlayerMesh", f10b);
        Check(MeshSlotFrame("teammateMeshes", target, id) == null
            && MeshSlotFrame("pendingPlayerMeshes", target, id) == null,
            "M02 no partial visual survives a rejected frame");

        MeshInvoke("ClearPlayerMeshState");
        MeshInvoke("HandlePlayerMesh", f10);
        SetProductField(MeshSlotFrame("pendingPlayerMeshes", target, id), "pendingSince", Time.unscaledTime - 0.4f);
        MeshInvoke("HandlePlayerMesh", f10);
        object heldFrame = MeshSlotFrame("pendingPlayerMeshes", target, id);
        Check(heldFrame != null && Value<float>(heldFrame, "pendingSince") <= Time.unscaledTime - 0.39f,
            "M02 a retransmitted fragment cannot slide the fixed reassembly window forward");
        MeshInvoke("TickPlayerMeshes", 0.01f);
        Check(MeshSlotFrame("pendingPlayerMeshes", target, id) == null && MeshCounter("pendingPlayerMeshBytes") == 0,
            "M02 the fixed first-fragment deadline expires the incomplete frame without leaving bytes behind");

        MeshInvoke("ClearPlayerMeshState");
        MeshInvoke("HandlePlayerMesh", f10);
        MeshInvoke("HandlePlayerMesh", f11);
        SetProductField(MeshSlotFrame("pendingPlayerMeshes", target, id), "pendingSince", Time.unscaledTime - 0.4f);
        SetProductField(MeshSlotFrame("supersededPlayerMeshes", target, id), "pendingSince", Time.unscaledTime - 0.4f);
        MeshInvoke("TickPlayerMeshes", 0.01f);
        Check(MeshSlotFrame("pendingPlayerMeshes", target, id) == null
            && MeshSlotFrame("supersededPlayerMeshes", target, id) == null
            && MeshCounter("pendingPlayerMeshBytes") == 0 && MeshCounter("supersededPlayerMeshBytes") == 0,
            "M02 the 250ms deadline releases both in-flight slots with non-negative counters");

        MeshInvoke("ClearPlayerMeshState");
        MeshInvoke("HandlePlayerMesh", f10);
        MeshInvoke("HandlePlayerMesh", f11);
        MeshInvoke("HandlePlayerMeshEnds", InterleaveMeshEnding(target, id, f10[7]));
        Check(MeshSlotFrame("pendingPlayerMeshes", target, id) == null
            && MeshSlotFrame("supersededPlayerMeshes", target, id) == null
            && MeshCounter("pendingPlayerMeshBytes") == 0 && MeshCounter("supersededPlayerMeshBytes") == 0,
            "M02 a reliable mesh ending releases both in-flight slots, not just the pending one");
        MeshInvoke("HandlePlayerMesh", f11b);
        Check(MeshSlotFrame("teammateMeshes", target, id) == null
            && MeshSlotFrame("pendingPlayerMeshes", target, id) == null
            && MeshSlotFrame("supersededPlayerMeshes", target, id) == null,
            "M02 fragments arriving after an ending cannot resurrect the beam from either slot");
        MeshInvoke("ClearPlayerMeshState");
    }

    private void ObserveMeshTrail(Projectile projectile, float scalar)
    {
        if (!meshTrailObservation) return;
        meshTrailProjectile = projectile;
        meshTrailNative = projectile.GetComponentInChildren<TrailController>(true);
        projectile.specRigidbody.CollideWithTileMap = false;
        projectile.specRigidbody.CollideWithOthers = false;
    }

    private IEnumerator RunPlayerMeshesScenario()
    {
        yield return RunFoyerScenario();
        if (failed) yield break;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.ClearInputOverride("etgm-four-test");
        player.CurrentInputState = PlayerInputState.NoMovement;
        int ownSlot = Field<byte>("mySlot");
        Gun template = FindMeshTestGun(ownSlot);
        Check(template != null, "native beam family is available for slot " + ownSlot);
        if (failed) yield break;
        meshTestGun = player.inventory.AddGunToInventory(template, true);
        Check(meshTestGun != null && player.CurrentGun == meshTestGun, "native inventory equips the actual beam weapon");
        if (failed) yield break;
        yield return YieldUnscaled(0.5f);
        yield return BossBarrier("mesh-weapons-equipped");
        for (int slot = 0; slot < 4; slot++)
        {
            string stage = "mesh-" + slot;
            if (slot == ownSlot) BeginNativeBeamFire();
            yield return WaitFor(stage + " native geometry is visible", delegate { return MeshVisible(slot, false); }, 12f);
            if (failed)
            {
                Log("MESH DIAG local=" + Map("localPlayerMeshes").Count + " remote=" + Map("teammateMeshes").Count
                    + " pending=" + Map("pendingPlayerMeshes").Count + " activeBeams=" + meshTestGun.ActiveBeams.Count);
                yield break;
            }
            MeshFilter visual = MeshForSlot(slot, false);
            if (slot == ownSlot)
            {
                yield return YieldUnscaled(0.3f);
                TraceNativeBeamMesh();
                Check(LocalTestBeam() != null && player.IsFiring, "native held-fire input sustains the actual beam weapon");
                Check(meshTestGun.ActiveBeams.Count == (meshTestGun.Volley != null ? meshTestGun.Volley.projectiles.Count : 1),
                    "one native input press creates exactly the weapon's beam modules");
            }
            if (slot != ownSlot)
                Check(visual.GetComponent<Projectile>() == null && visual.GetComponent<BeamController>() == null
                    && visual.GetComponent<SpeculativeRigidbody>() == null && visual.GetComponents<Collider>().Length == 0,
                    stage + " replica has no attack logic or collision components");
            yield return BossBarrier(stage + "-visible");
            if (failed) yield break;
            WriteMeshState(stage, slot, FindMeshTestGun(slot));
            yield return CheckMeshPixels(slot, false);
            yield return Capture(stage);
            yield return BossBarrier(stage + "-captured");
            if (failed) yield break;
            uint before = MeshGeometryHash(MeshForSlot(slot, false));
            if (slot == ownSlot) { meshTestSweep = true; meshSweepStarted = Time.unscaledTime; }
            yield return YieldUnscaled(0.8f);
            Check(MeshVisible(slot, false) && MeshGeometryHash(MeshForSlot(slot, false)) != before,
                stage + " native beam geometry follows the changing aim");
            yield return BossBarrier(stage + "-moved");
            if (slot == ownSlot) EndNativeBeamFire();
            yield return WaitFor(stage + " all beam visuals retire", delegate { return !MeshVisible(slot, false); }, 12f);
            if (failed) yield break;
            yield return BossBarrier(stage + "-ended");
        }
        BeginNativeBeamFire();
        yield return WaitFor("four simultaneous native beam families", delegate
        {
            for (int slot = 0; slot < 4; slot++) if (!MeshVisible(slot, false)) return false;
            return true;
        }, 12f);
        if (failed) yield break;
        yield return Capture("meshes-simultaneous");
        yield return BossBarrier("meshes-simultaneous");
        EndNativeBeamFire();
        yield return WaitFor("all simultaneous mesh replicas retired", delegate { return Map("teammateMeshes").Count == 0; }, 12f);
        if (failed) yield break;
        player.inventory.RemoveGunFromInventory(meshTestGun);
        UnityEngine.Object.Destroy(meshTestGun.gameObject);
        meshTestGun = null;
        yield return BossBarrier("meshes-beams-removed");
        Gun trailGun = null;
        if (role == "B")
        {
            Gun trailTemplate = FindMeshTestGun(4);
            Check(trailTemplate != null, "a native ordinary projectile has a tiled trail");
            if (failed) yield break;
            trailGun = player.inventory.AddGunToInventory(trailTemplate, true);
            Log("TRAIL FIRE gun=" + trailGun.PickupObjectId + " name=" + trailGun.name);
            player.PostProcessProjectile += ObserveMeshTrail;
            meshTrailObservation = true;
            Vector2 aim = player.CenterPosition + Vector2.right * 15f;
            player.forceAimPoint = aim;
            trailGun.HandleAimRotation(aim);
            ProjectileData data = new ProjectileData();
            data.SetAll(trailGun.DefaultModule.projectiles[0].baseData);
            data.speed = 3f; data.range = 40f;
            trailGun.ClearCooldowns(); trailGun.ClearReloadData();
            Check(trailGun.Attack(data) == Gun.AttackResult.Success, "native ordinary weapon emits a tiled trail");
        }
        yield return WaitFor("ordinary projectile trail reaches all four processes", delegate { return MeshVisible(1, true); }, 10f);
        if (failed) yield break;
        yield return YieldUnscaled(0.7f);
        yield return CheckMeshPixels(1, true);
        yield return Capture("mesh-trail");
        yield return BossBarrier("mesh-trail-captured");
        if (role == "B")
        {
            if (meshTrailProjectile != null) UnityEngine.Object.Destroy(meshTrailProjectile.gameObject);
            meshTrailObservation = false;
            player.PostProcessProjectile -= ObserveMeshTrail;
            player.inventory.RemoveGunFromInventory(trailGun);
            UnityEngine.Object.Destroy(trailGun.gameObject);
        }
        yield return WaitFor("ordinary trail expires on all peers", delegate { return !MeshVisible(1, true); }, 12f);
        if (failed) yield break;
        yield return BossBarrier("mesh-trail-ended");
        player.CurrentInputState = PlayerInputState.AllInput;
        player.SetInputOverride("etgm-four-test");
        yield return RunCombatScenario();
        if (failed) yield break;
        Check(Math.Abs(TotalDamage() - 60d) < 0.001d, "beam and trail visuals do not duplicate authoritative combat damage");
        if (role != "A") Check(lostMeshFragment && lostMeshEnd, "mesh recovery encountered both missing geometry and ending messages");
        Log("MESH TRAFFIC local-payload-bytes=" + Field<long>("playerMeshBytesSent")
            + " complete-remote-frames=" + Field<long>("playerMeshFramesReceived")
            + " displaced-completions=" + Field<long>("supersededMeshCompletions")
            + " evictions=" + MeshCounter("supersededMeshEvictions") + " conflict-rejects=" + MeshCounter("meshConflictRejects")
            + " stale-completions=" + MeshCounter("meshStaleCompletions")
            + " pending-bytes=" + MeshCounter("pendingPlayerMeshBytes")
            + " superseded-bytes=" + MeshCounter("supersededPlayerMeshBytes"));
        // R5-M01/M02 (plan 8.4/8.6): every role drives the two in-flight slots
        // for a slot it does not own, so the reassembly ordering is verified in
        // all four processes without depending on network timing.
        byte interleaveTarget = (byte)((Field<byte>("mySlot") + 1) % 4);
        uint interleaveId = 0x7F000000u + Field<byte>("mySlot") + 1u;
        Vector3 interleaveOrigin = GameManager.Instance.PrimaryPlayer.CenterPosition + new Vector2(9f, 24f);
        RunMeshTwoSlotInterleave(interleaveTarget, interleaveId, interleaveOrigin);
        RunMeshTwoSlotBounds(interleaveTarget, interleaveId + 1u, interleaveOrigin + Vector3.right * 8f);
        // Real-UDP variant (plan 8.6 R5-M02): host -> slot 3 through the socket.
        yield return RunMeshTwoSlotRealUdp(MeshUdpMeshSlot, MeshUdpObserverSlot,
            MeshUdpBaseId + MeshUdpMeshSlot, interleaveOrigin + Vector3.down * 6f);
        MeshInvoke("ClearPlayerMeshState");
        Check(MeshSlotFrame("teammateMeshes", interleaveTarget, interleaveId) == null
            && MeshSlotFrame("teammateMeshes", interleaveTarget, interleaveId + 1u) == null
            && MeshCounter("pendingPlayerMeshBytes") == 0 && MeshCounter("supersededPlayerMeshBytes") == 0,
            "two-slot mesh evidence releases every injected frame and byte counter");
        yield return BossBarrier("mesh-two-slot-matrix");
        yield return BossBarrier("player-meshes-complete");
    }
}
