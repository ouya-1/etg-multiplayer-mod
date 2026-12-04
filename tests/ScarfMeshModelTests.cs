using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;

// #643 模型测试（**不是 Unity 验收**）：把产品小 partial `src/EtgMultiplayerScarfMesh.cs`
// 与真源 `src/EtgMultiplayerScarfMeshWire.cs` 原样编译进来，只在这里补窄 Unity/游戏类型桩
// （Mesh/MeshRenderer 等的行为按原生用法建模，例如三角索引必须先有顶点）。
// 断言全部通过产品自己的 TickScarfMesh / HandleScarfMesh / HandleScarfMeshUplink /
// ApplyScarfMesh / ReleaseScarfMesh / ReleaseAllScarfMesh 走真实代码路径：
//   * 采集端读**原生实例**（BlinkPassiveItem 的私有 m_scarf → ScarfAttachmentDoer 的私有 m_mesh/m_mr）；
//   * 收端按槽位重建自己的表现（54 索引公式、零 UV、模板材质、layer、显隐）；
//   * 缺席（count 0）真清理、周期重报、旧包不能复活；退会/换人清 seq 记忆；
//   * 主机上行按连接分配槽位校验并转发。
// 桩里没有"注释匹配"——全部是运行期行为。
namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }

    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }

    public class Object
    {
        public bool destroyed;
        public string name = "fixture";
        public static void Destroy(Object target) { if (target != null) target.destroyed = true; }
    }

    public class Material : Object { }

    public class Mesh : Object
    {
        public void GetVertices(List<Vector3> values) { values.Clear(); values.AddRange(vertexArray); }
        private Vector3[] vertexArray = new Vector3[0];
        private int[] indexArray = new int[0];
        private Vector2[] uvArray = new Vector2[0];
        public int boundsRecalculated, normalsRecalculated;
        public Vector3[] verticesView { get { return vertexArray; } }
        public int[] trianglesView { get { return indexArray; } }
        public Vector2[] uvView { get { return uvArray; } }
        public int vertexCount { get { return vertexArray == null ? 0 : vertexArray.Length; } }
        public Vector3[] vertices
        {
            get { return vertexArray; }
            set { vertexArray = value ?? new Vector3[0]; }
        }
        // Unity 的真实约束：索引只能在顶点之后给，且必须落在顶点范围内；
        // 顺序写反的实现在真 UnityEngine 里会抛，这里同样抛（模型，不是宽松桩）。
        public int[] triangles
        {
            get { return indexArray; }
            set
            {
                int[] next = value ?? new int[0];
                if (next.Length > 0 && (vertexArray == null || vertexArray.Length == 0))
                    throw new InvalidOperationException("triangles assigned before vertices");
                for (int i = 0; i < next.Length; i++)
                    if (next[i] < 0 || next[i] >= (vertexArray == null ? 0 : vertexArray.Length))
                        throw new InvalidOperationException("triangle index out of range: " + next[i]);
                indexArray = next;
            }
        }
        public Vector2[] uv
        {
            get { return uvArray; }
            set
            {
                Vector2[] next = value ?? new Vector2[0];
                if (next.Length > 0 && (vertexArray == null || vertexArray.Length == 0))
                    throw new InvalidOperationException("uv assigned before vertices");
                uvArray = next;
            }
        }
        public void RecalculateBounds() { boundsRecalculated++; }
        public void RecalculateNormals() { normalsRecalculated++; }
    }

    public class Component
    {
        public GameObject gameObject;
        public string name { get { return gameObject == null ? "fixture" : gameObject.name; } }
    }

    public class MeshFilter : Component { public Mesh sharedMesh; }

    public class MeshRenderer : Component
    {
        public Material sharedMaterial;
        public bool enabled;
    }

    public class GameObject : Object
    {
        public int layer;
        public bool activeInHierarchy = true;
        public GameObject() { }
        public GameObject(string name) { this.name = name; }
        public T AddComponent<T>() where T : Component, new()
        {
            T component = new T();
            component.gameObject = this;
            return component;
        }
    }
}

// ---- 游戏侧窄桩（global namespace，与 decompiled/*.cs 同名同形状） ----
public class PickupObject
{
    public int PickupObjectId = -1;
    // 骗术：物品 GO 上再挂一份 ScarfAttachmentDoer，材质是诱饵。产品若从物品组件取材质就错了。
    public ScarfAttachmentDoer itemSideScarf;
    public T GetComponent<T>() where T : class { return itemSideScarf as T; }
}

public class PassiveItem : PickupObject { }

public class PlayerController
{
    public List<PassiveItem> passiveItems = new List<PassiveItem>();
}

public class GameManager
{
    public static GameManager Instance;
    public PlayerController PrimaryPlayer;
}

public class ScarfAttachmentDoer
{
    public Material ScarfMaterial;
    // 产品必须按这两个**私有**字段名读原生对象（decompiled/ScarfAttachmentDoer.cs:34,40）。
    public Mesh m_mesh;
    public MeshRenderer m_mr;
    public void Fixture(Mesh mesh, MeshRenderer renderer) { m_mesh = mesh; m_mr = renderer; }
}

public class BlinkPassiveItem : PassiveItem
{
    public ScarfAttachmentDoer ScarfPrefab;
    // 产品必须按这个**私有**字段名读原生实例（decompiled/BlinkPassiveItem.cs:23）。
    public ScarfAttachmentDoer m_scarf;
    public void FixtureScarf(ScarfAttachmentDoer scarf) { m_scarf = scarf; }
}

public class PickupObjectDatabase
{
    public static PickupObject Template436;
    public static PickupObject GetById(int id) { return id == 436 ? Template436 : null; }
}

namespace EtgMultiplayer
{
    public enum SendResult { Sent, Dropped, Failed, BufferConsumed, WouldBlock, NotConnected, InvalidPacket }
    public struct PeerHandle { public int id; }

    public partial class EtgMultiplayerPlugin
    {
        private void RemoveDoctorParticipant(int slot) { }
        // 真源里这些都在别的 partial 文件里；模型只补产品代码真正读到的那几个。
        private const byte ProtocolRevision = 155;
        private const float ProjectileSnapshotInterval = 0.05f;
        private bool hosting, sessionStarted, HasManualPeer;
        private int mySlot;
        private uint sessionEpoch;
        private Guid wireSessionId;
        private PeerHandle manualPeer;
        private bool IsClient { get { return HasManualPeer; } }
        private sealed class Peer { public PeerHandle handle; public int assignedSlot; }
        private sealed class RemotePresentation { public bool visible; public Material ghostMaterial; }
        private readonly Dictionary<int, object> coopSignals = new Dictionary<int, object>(),
            playerVitals = new Dictionary<int, object>(), vitalsEquipment = new Dictionary<int, object>(),
            challengeOwnerProfiles = new Dictionary<int, object>();
        private sealed class ChallengeRoomGroup { public readonly Dictionary<int, object> OwnerEvents = new Dictionary<int, object>(); }
        private readonly Dictionary<int, ChallengeRoomGroup> challengeRoomGroups = new Dictionary<int, ChallengeRoomGroup>();
        private sealed class RescueChannel { public int target; }
        private readonly Dictionary<int, RescueChannel> rescueChannels = new Dictionary<int, RescueChannel>();
        private int localRescueTarget = -1;
        private const byte LifeReasonRescuerLost = 0;
        private void CancelRescueChannel(int slot, byte reason) { rescueChannels.Remove(slot); }
        private void ClearPlayerCigaretteSlot(int slot) { }
        private void ClearPlayerDownwellAfterImageSlot(int slot) { }
        private void ClearPlayerBurnBurstSlot(int slot) { }
        private void ClearPlayerCosmicSlot(int slot) { }
        private void ClearCompatPersistentVisualSlot(int slot) { }
        private void ClearPlayerBattleStandardSlot(int slot) { }
        private void ClearPlayerRageFaceSlot(int slot) { }
        private void ClearPlayerJetpackSlot(int slot) { }
        private void ClearGunLightSlot(int slot) { }
        private void ClearTalkingGunSlot(int slot) { }
        private void ClearBlackHolePresentationSlot(int slot) { }
        private void ClearInstantSingleVisualSlot(int slot) { }
        private void ClearCompatProjectileImpactVfxSlot(int slot) { }
        private void ClearCompanionPetSlot(int slot) { }
        private void RemoveBelloParticipant(int slot) { }
        private void ClearGhostShots(int slot) { }
        private void ReleaseGhostCorpse(int slot) { }
        private void ReleaseMinimapMarker(int slot) { }
        private void ReleasePlayerCosmicBody(int slot) { }
        private void RestoreRemoteGhostFormMaterial(RemotePresentation state) { }
        private void ReleaseRemoteHollowPresentation(RemotePresentation state) { }
        private readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, RemotePresentation> remotePresentations =
            new Dictionary<int, RemotePresentation>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, uint> playerItemPoofSeen = new Dictionary<int, uint>();
        private readonly Dictionary<int, uint> kickableKickAudioSeen = new Dictionary<int, uint>();
        private readonly Dictionary<int, byte> ghostIdentity = new Dictionary<int, byte>();
        private readonly Dictionary<int, double> lastFlashDamage = new Dictionary<int, double>();
        private readonly Dictionary<int, object> metalSkinOriginalShader = new Dictionary<int, object>();
        private readonly Dictionary<int, bool> metalSkinLast = new Dictionary<int, bool>();
        private readonly Dictionary<int, float> hideSince = new Dictionary<int, float>();
        private void RetireRemoteIdentity(int slot, Peer peer) { }
        private void InvalidatePingSlot(int slot) { }
        private void RemoveRemoteTarget(int slot) { }
        private void RetirePlayerShotPeer(Peer peer) { }
        private void ReleaseRemoteOutline(int slot, string reason, bool force) { }
        public readonly List<byte[]> fixtureSent = new List<byte[]>();
        public bool fixtureBroadcastOk = true;
        private void LogBoth(string message) { }
        private bool BroadcastWorldPacket(byte[] packet)
        {
            fixtureSent.Add((byte[])packet.Clone());
            return fixtureBroadcastOk;
        }
        private SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle peer)
        {
            fixtureSent.Add((byte[])packet.Clone());
            return SendResult.Sent;
        }
    }
}

public static class ScarfMeshModelTests
{
    private static int checks;
    private static int failures;
    private const BindingFlags Instance =
        BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    private static void Check(bool value, string label)
    {
        checks++;
        if (value) return;
        failures++;
        Console.WriteLine("FAIL " + label);
    }

    private static object Field(object target, string name)
    {
        return target.GetType().GetField(name, Instance).GetValue(target);
    }

    private static void SetField(object target, string name, object value)
    {
        target.GetType().GetField(name, Instance).SetValue(target, value);
    }
    private static long Counter(object plugin, string name) { return (long)Field(plugin, name); }

    private static void Invoke(object plugin, string name, params object[] args)
    {
        plugin.GetType().GetMethod(name, Instance).Invoke(plugin, args);
    }

    private static EtgMultiplayerPlugin NewPlugin(bool client, int slot)
    {
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        SetField(plugin, "hosting", !client);
        SetField(plugin, "HasManualPeer", client);
        SetField(plugin, "sessionStarted", true);
        SetField(plugin, "mySlot", slot);
        SetField(plugin, "sessionEpoch", 1u);
        SetField(plugin, "wireSessionId", Guid.NewGuid());
        return plugin;
    }

    private static void Tick(EtgMultiplayerPlugin plugin)
    {
        UnityEngine.Time.unscaledTime += 0.06f;
        Invoke(plugin, "TickScarfMesh");
    }

    private static IDictionary Views(EtgMultiplayerPlugin plugin)
    {
        return (IDictionary)Field(plugin, "scarfMeshViews");
    }

    private static object ViewOf(EtgMultiplayerPlugin plugin, int slot)
    {
        IDictionary views = Views(plugin);
        return views.Contains(slot) ? views[slot] : null;
    }

    private static readonly int[] NativeTriangles = NativeStrip();

    private static int[] NativeStrip()
    {
        int[] strip = new int[54];
        int index = 0;
        for (int segment = 0; segment < 9; segment++)
        {
            strip[segment * 6] = index;
            strip[segment * 6 + 1] = index + 2;
            strip[segment * 6 + 2] = index + 1;
            strip[segment * 6 + 3] = index + 2;
            strip[segment * 6 + 4] = index + 3;
            strip[segment * 6 + 5] = index + 1;
            index += 2;
        }
        return strip;
    }

    private static float[] Sample(int salt)
    {
        float[] vertices = new float[60];
        for (int i = 0; i < 20; i++)
        {
            vertices[i * 3] = salt + i * 0.5f;
            vertices[i * 3 + 1] = -i * 0.25f;
            vertices[i * 3 + 2] = -3f + i * 0.125f;
        }
        return vertices;
    }

    private static Mesh PresentMesh()
    {
        Mesh mesh = new Mesh();
        mesh.vertices = new Vector3[20];
        Vector3[] points = new Vector3[20];
        for (int i = 0; i < 20; i++) points[i] = new Vector3(1.5f + i, -0.5f * i, -2.75f);
        mesh.vertices = points;
        int[] indices = NativeStrip();
        // 桩的 triangles 需要先有 20 个顶点（同原生 Initialize 的顺序）。
        mesh.triangles = indices;
        return mesh;
    }

    private static void InstallTemplate(out Material material, out Material decoy)
    {
        material = new Material { name = "scarf-template" };
        decoy = new Material { name = "item-side-decoy" };
        BlinkPassiveItem template = new BlinkPassiveItem { PickupObjectId = 436 };
        ScarfAttachmentDoer prefab = new ScarfAttachmentDoer { ScarfMaterial = material };
        template.ScarfPrefab = prefab;
        // 物品 GO 上另挂一份带诱饵材质的 doer：材质必须来自 ScarfPrefab，不是这里。
        template.itemSideScarf = new ScarfAttachmentDoer { ScarfMaterial = decoy };
        PickupObjectDatabase.Template436 = template;
    }

    private static BlinkPassiveItem MakeItem(Mesh mesh, MeshRenderer renderer, bool attachScarf)
    {
        BlinkPassiveItem item = new BlinkPassiveItem { PickupObjectId = 436 };
        ScarfAttachmentDoer doer = new ScarfAttachmentDoer();
        doer.Fixture(mesh, renderer);
        if (attachScarf) item.FixtureScarf(doer);
        return item;
    }

    private static MeshRenderer MakeRenderer(int layer, bool enabled)
    {
        GameObject go = new GameObject("balloon string") { layer = layer };
        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        renderer.enabled = enabled;
        return renderer;
    }

    private static byte[] HostPacket(int slot, byte flags, byte layer, uint seq, float[] vertices)
    {
        return ScarfMeshWire.Build((byte)slot, 436, flags, layer, seq, vertices,
            vertices == null ? 0 : 20, 155);
    }

    private static void MakeGhostVisible(EtgMultiplayerPlugin plugin, int slot, bool visible)
    {
        IDictionary ghosts = (IDictionary)Field(plugin, "ghosts");
        if (!ghosts.Contains(slot)) ghosts[slot] = new GameObject("ghost" + slot);
        IDictionary presentations = (IDictionary)Field(plugin, "remotePresentations");
        object state = presentations[slot];
        if (state == null)
        {
            state = Activator.CreateInstance(typeof(EtgMultiplayerPlugin).GetNestedType("RemotePresentation",
                BindingFlags.NonPublic), true);
            presentations[slot] = state;
        }
        state.GetType().GetField("visible", Instance).SetValue(state, visible);
        // 对应逐帧ApplyPresentation的已解析可见性输入；不接收任何新网格包。
        Invoke(plugin, "ApplyScarfVisibility", slot, visible);
    }

    private static int boundaryRejected;
    private static void Receive(EtgMultiplayerPlugin plugin, byte[] packet)
    {
        // 与IsCompletePacket的0xDB分支相同，只在边界检查一次。
        if (!ScarfMeshWire.Validate(packet, 155)) { boundaryRejected++; return; }
        Invoke(plugin, "HandleScarfMesh", new object[] { packet });
    }

    private static byte[] LastPacket(EtgMultiplayerPlugin plugin)
    {
        IList<byte[]> sent = (IList<byte[]>)Field(plugin, "fixtureSent");
        return sent.Count == 0 ? null : sent[sent.Count - 1];
    }

    public static int Main()
    {
        Material material, decoy;
        InstallTemplate(out material, out decoy);

        // ---------- A. 采集：没有物品 → 周期性的缺席包（不是一次性 end） ----------
        {
            EtgMultiplayerPlugin host = NewPlugin(false, 0);
            GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController() };
            int before = ((IList<byte[]>)Field(host, "fixtureSent")).Count;
            Tick(host);
            byte[] first = LastPacket(host);
            Check(((IList<byte[]>)Field(host, "fixtureSent")).Count == before + 1, "absent source still reports");
            Check(first != null && first[5] == 0 && first.Length == ScarfMeshWire.HeaderSize,
                "absent report carries count 0 and no vertices");
            Check(first != null && BitConverter.ToUInt32(first, 12) == 1u, "absent report carries seq 1");
            Tick(host);
            Check(ReferenceEquals(LastPacket(host), first), "steady absence does not send on the next active-rate tick");
            UnityEngine.Time.unscaledTime += 2f;
            Tick(host);
            byte[] second = LastPacket(host);
            Check(second != null && BitConverter.ToUInt32(second, 12) == 2u, "absent report repeats with next seq");
            Check(Counter(host, "scarfMeshAbsent") == 2, "absent capture counted twice (periodic)");
            Check(Counter(host, "scarfMeshCaptured") == 0, "no present capture without a source");
        }

        // ---------- B. 采集：真原生对象（私有字段）→ 顶点/显隐/layer ----------
        {
            EtgMultiplayerPlugin host = NewPlugin(false, 0);
            PlayerController player = new PlayerController();
            GameManager.Instance = new GameManager { PrimaryPlayer = player };
            Mesh mesh = PresentMesh();
            MeshRenderer renderer = MakeRenderer(22, true);
            BlinkPassiveItem item = MakeItem(mesh, renderer, true);
            player.passiveItems.Add(item);
            Tick(host);
            byte[] packet = LastPacket(host);
            Check(packet != null && packet[5] == 20, "native present source captures 20 vertices");
            Check(packet != null && (packet[10] & ScarfMeshWire.FlagVisible) != 0, "native enabled renderer → visible");
            Check(packet != null && packet[11] == 22, "native renderer layer captured");
            Check(packet != null && BitConverter.ToSingle(packet, 16) == 1.5f
                && BitConverter.ToSingle(packet, 16 + 8) == -2.75f,
                "captured vertex is the native world-space value (z from ToVector3ZisY)");
            object captureBuffer = Field(host, "scarfMeshVertices");
            Vector3[] changed = item.m_scarf.m_mesh.vertices;
            changed[0].x = 4.5f;
            item.m_scarf.m_mesh.vertices = changed;
            Tick(host);
            Check(ReferenceEquals(captureBuffer, Field(host, "scarfMeshVertices")) && BitConverter.ToSingle(LastPacket(host), 16) == 4.5f,
                "stable scarf reuses capture storage while observing current native vertices");
            Check(BitConverter.ToSingle(packet, 16) == 1.5f, "reused scarf scratch cannot mutate an earlier packet");

            // 源 renderer 自己关掉 → 这一拍必须报不可见（客户端不得自行点亮）。
            renderer.enabled = false;
            Tick(host);
            packet = LastPacket(host);
            Check(packet != null && (packet[10] & ScarfMeshWire.FlagVisible) == 0,
                "source renderer disabled wins over any receiver conclusion");

            // 原生 ScarfAttachmentDoer 已销毁（m_scarf = null）→ 缺席。
            item.FixtureScarf(null);
            Tick(host);
            Check(LastPacket(host)[5] == 0, "destroyed native scarf becomes an absent report");

            // 重新拾取（新的 m_scarf）→ 恢复 20 顶点。
            ScarfAttachmentDoer restored = new ScarfAttachmentDoer();
            restored.Fixture(PresentMesh(), MakeRenderer(9, true));
            item.FixtureScarf(restored);
            Tick(host);
            packet = LastPacket(host);
            Check(packet[5] == 20 && packet[11] == 9, "re-pick after destroy resumes the present report");

            // 网格不是 20 顶点（原生被换掉）→ 缺席，而不是发一个错误的拓扑。
            restored.Fixture(new Mesh(), MakeRenderer(9, true));
            Tick(host);
            Check(LastPacket(host)[5] == 0, "a non-20-vertex native mesh is reported absent");
        }

        // ---------- C. 客户端重放：54 索引 / 零 UV / 模板材质 / layer / 显隐 ----------
        {
            EtgMultiplayerPlugin client = NewPlugin(true, 1);
            MakeGhostVisible(client, 2, true);
            float[] vertices = Sample(1);
            Invoke(client, "HandleScarfMesh", new object[] { HostPacket(2, ScarfMeshWire.FlagVisible, 17, 4u, vertices) });
            object view = ViewOf(client, 2);
            Check(view != null, "client creates a scarf view for the sender's slot");
            Mesh mesh = (Mesh)Field(view, "mesh");
            Check(mesh != null && mesh.vertexCount == 20, "rebuilt mesh has 20 vertices");
            MeshRenderer viewRenderer = (MeshRenderer)Field(view, "renderer");
            Check(viewRenderer != null && viewRenderer.sharedMaterial == material, "material comes from ScarfPrefab template");
            Check(viewRenderer != null && viewRenderer.sharedMaterial != decoy,
                "material never comes from a component on the item game object");
            Check(((GameObject)Field(view, "root")).layer == 17, "source layer applied to the rebuilt root");
            Check(viewRenderer != null && viewRenderer.enabled, "visible flag + visible ghost → renderer on");
            int[] triangles = mesh.trianglesView;
            bool stripOk = triangles.Length == 54;
            for (int i = 0; stripOk && i < 54; i++) stripOk = triangles[i] == NativeTriangles[i];
            Check(stripOk, "triangles are the native 9-segment strip exactly");
            bool zeroUv = mesh.uvView.Length == 20;
            for (int i = 0; zeroUv && i < mesh.uvView.Length; i++) zeroUv = mesh.uvView[i].x == 0f && mesh.uvView[i].y == 0f;
            Check(zeroUv, "uv stays the native all-zero array");
            Check(mesh.verticesView.Length == 20 && mesh.verticesView[1].x == 1.5f,
                "rebuilt vertices are the received world positions");
            Check(mesh.boundsRecalculated >= 1 && mesh.normalsRecalculated >= 1,
                "rebuilt mesh recalculates bounds and normals like the native LateUpdate");

            // 源侧不可见 → 收端必须跟着关。
            Invoke(client, "HandleScarfMesh", new object[] { HostPacket(2, 0, 17, 5u, vertices) });
            Check(viewRenderer != null && !viewRenderer.enabled, "invisible source turns the rebuilt renderer off");

            // 源侧可见但身体被呈现层藏起来 → 也不亮（使用现役 remotePresentations.visible 门）。
            MakeGhostVisible(client, 2, false);
            Invoke(client, "HandleScarfMesh", new object[] { HostPacket(2, ScarfMeshWire.FlagVisible, 17, 6u, vertices) });
            Check(viewRenderer != null && !viewRenderer.enabled, "hidden ghost keeps the scarf hidden");
            MakeGhostVisible(client, 2, true);
            Invoke(client, "HandleScarfMesh", new object[] { HostPacket(2, ScarfMeshWire.FlagVisible, 17, 7u, vertices) });
            Check(viewRenderer != null && viewRenderer.enabled, "visible ghost restores the scarf");

            long appliedBeforeHide = Counter(client, "scarfMeshApplied");
            MakeGhostVisible(client, 2, false);
            Check(!viewRenderer.enabled, "body hide immediately hides scarf without a new packet");
            MakeGhostVisible(client, 2, true);
            Check(viewRenderer.enabled && Counter(client, "scarfMeshApplied") == appliedBeforeHide,
                "body reveal restores the last visible source without receiving a mesh");
            Invoke(client, "HandleScarfMesh", new object[] { HostPacket(2, 0, 17, 8u, vertices) });
            MakeGhostVisible(client, 2, false);
            MakeGhostVisible(client, 2, true);
            Check(!viewRenderer.enabled, "body reveal never overrides a hidden source");

            // 自己槽位的回环不重复呈现。
            int viewCountBefore = Views(client).Count;
            int own = (int)Counter(client, "scarfMeshOwnSlot");
            Invoke(client, "HandleScarfMesh", new object[] { HostPacket(1, ScarfMeshWire.FlagVisible, 3, 8u, Sample(9)) });
            Check((int)Counter(client, "scarfMeshOwnSlot") == own + 1, "own slot loopback is counted and skipped");
            Check(!Views(client).Contains(1), "own slot never gets a view");
            Check(Views(client).Count == viewCountBefore, "own slot does not add views");
        }

        // ---------- D. 缺席真清理 + 旧包不能复活 + 重报可重建 ----------
        {
            EtgMultiplayerPlugin client = NewPlugin(true, 1);
            MakeGhostVisible(client, 2, true);
            Invoke(client, "HandleScarfMesh", new object[] { HostPacket(2, ScarfMeshWire.FlagVisible, 5, 5u, Sample(2)) });
            Check(ViewOf(client, 2) != null, "present packet creates the view before absence");
            Invoke(client, "HandleScarfMesh", new object[] { HostPacket(2, 0, 0, 6u, null) });
            Check(ViewOf(client, 2) == null, "absent packet destroys the rebuilt root");
            int applied = (int)Counter(client, "scarfMeshApplied");
            Invoke(client, "HandleScarfMesh", new object[] { HostPacket(2, ScarfMeshWire.FlagVisible, 5, 5u, Sample(2)) });
            Check(ViewOf(client, 2) == null && (int)Counter(client, "scarfMeshApplied") == applied,
                "stale present before the absence cannot resurrect the view");
            Invoke(client, "HandleScarfMesh", new object[] { HostPacket(2, ScarfMeshWire.FlagVisible, 5, 7u, Sample(2)) });
            Check(ViewOf(client, 2) != null, "the periodic present report rebuilds the view");
        }

        // ---------- E. 主机上行：按连接分配槽位校验、本地应用并转发 ----------
        {
            EtgMultiplayerPlugin host = NewPlugin(false, 0);
            MakeGhostVisible(host, 2, true);
            MakeGhostVisible(host, 3, true);
            object connection = Activator.CreateInstance(typeof(EtgMultiplayerPlugin).GetNestedType("Peer",
                BindingFlags.NonPublic), true);
            connection.GetType().GetField("assignedSlot", Instance).SetValue(connection, 2);
            int sentBefore = ((IList<byte[]>)Field(host, "fixtureSent")).Count;
            Invoke(host, "HandleScarfMeshUplink", new object[] {
                HostPacket(2, ScarfMeshWire.FlagVisible, 12, 1u, Sample(3)), connection });
            Check(ViewOf(host, 2) != null, "host applies the client's own scarf locally");
            Check(((IList<byte[]>)Field(host, "fixtureSent")).Count == sentBefore + 1,
                "host relays the uplink to the other clients");
            byte[] relayed = LastPacket(host);
            Check(relayed != null && relayed[6] == 2, "relay preserves the source slot");

            int rejected = (int)Counter(host, "scarfMeshRejected");
            Invoke(host, "HandleScarfMeshUplink", new object[] {
                HostPacket(3, ScarfMeshWire.FlagVisible, 12, 1u, Sample(4)), connection });
            Check((int)Counter(host, "scarfMeshRejected") == rejected + 1, "uplink claiming another slot is rejected");
            Check(ViewOf(host, 3) == null, "rejected uplink does not create a view");
            Invoke(host, "HandleScarfMeshUplink", new object[] {
                HostPacket(0, ScarfMeshWire.FlagVisible, 12, 1u, Sample(5)), connection });
            Check((int)Counter(host, "scarfMeshRejected") == rejected + 2, "uplink claiming the host slot is rejected");
            Check(((IList<byte[]>)Field(host, "fixtureSent")).Count == sentBefore + 1,
                "rejected uplinks are not relayed");
        }

        // ---------- F. 换人/退会：逐槽位清理 + seq 记忆重置 ----------
        {
            EtgMultiplayerPlugin client = NewPlugin(true, 1);
            MakeGhostVisible(client, 2, true);
            MakeGhostVisible(client, 3, true);
            Invoke(client, "HandleScarfMesh", new object[] { HostPacket(2, ScarfMeshWire.FlagVisible, 5, 3u, Sample(6)) });
            Invoke(client, "HandleScarfMesh", new object[] { HostPacket(3, ScarfMeshWire.FlagVisible, 6, 3u, Sample(7)) });
            object view2 = ViewOf(client, 2);
            object view3 = ViewOf(client, 3);
            Check(view2 != null && view3 != null && !ReferenceEquals(Field(view2, "mesh"), Field(view3, "mesh")),
                "two owners get two independent meshes");
            Invoke(client, "RemoveRemotePlayer", 2);
            Check(ViewOf(client, 2) == null && ViewOf(client, 3) != null, "removing one peer leaves the other scarf intact");
            Check(((GameObject)Field(view2, "root")).destroyed && ((Mesh)Field(view2, "mesh")).destroyed,
                "peer removal destroys the independent root and mesh");
            Check(!((IDictionary)Field(client, "scarfMeshSeen")).Contains(2), "peer removal forgets the retired sequence");
            MakeGhostVisible(client, 2, true);
            Invoke(client, "HandleScarfMesh", new object[] { HostPacket(2, ScarfMeshWire.FlagVisible, 5, 1u, Sample(8)) });
            Check(ViewOf(client, 2) != null, "a new owner starting at seq 1 is accepted after release");
            Invoke(client, "ReleaseAllScarfMesh");
            Check(Views(client).Count == 0, "session cleanup releases every rebuilt scarf");
            Check(((IDictionary)Field(client, "scarfMeshSeen")).Count == 0, "session cleanup clears seq memory");
        }

        // ---------- G. 模板缺材质 / 坏包 ----------
        {
            Material unused, unusedDecoy;
            InstallTemplate(out unused, out unusedDecoy);
            PickupObjectDatabase.Template436 = null;
            EtgMultiplayerPlugin client = NewPlugin(true, 1);
            MakeGhostVisible(client, 2, true);
            Invoke(client, "HandleScarfMesh", new object[] { HostPacket(2, ScarfMeshWire.FlagVisible, 5, 1u, Sample(9)) });
            Check(ViewOf(client, 2) == null, "missing template material creates no view");
            Check((int)Counter(client, "scarfMeshMissingMaterial") >= 1, "missing template material is counted");
            Check((int)Counter(client, "scarfMeshApplied") == 0, "a skipped view is not counted as applied");

            InstallTemplate(out unused, out unusedDecoy);
            int rejected = boundaryRejected;
            byte[] wrongRevision = (byte[])HostPacket(2, ScarfMeshWire.FlagVisible, 5, 2u, Sample(9));
            wrongRevision[7] = 154;
            Receive(client, wrongRevision);
            byte[] truncated = new byte[ScarfMeshWire.HeaderSize + 8];
            Array.Copy(HostPacket(2, ScarfMeshWire.FlagVisible, 5, 2u, Sample(9)), truncated, truncated.Length);
            Receive(client, truncated);
            byte[] nanPacket = (byte[])HostPacket(2, ScarfMeshWire.FlagVisible, 5, 2u, Sample(9));
            Array.Copy(BitConverter.GetBytes(float.NaN), 0, nanPacket, ScarfMeshWire.HeaderSize, 4);
            Receive(client, nanPacket);
            Check(boundaryRejected == rejected + 3,
                "wrong revision / truncated / non-finite payloads are rejected at the boundary");
        }

        Console.WriteLine((failures == 0 ? "PASS " : "FAILURES ") + checks + " checks, " + failures
            + " failures (stub model, not Unity acceptance)");
        return failures == 0 ? 0 : 1;
    }
}
