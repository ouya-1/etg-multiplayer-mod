// #643 运行端：血红围巾（ID 436 BlinkPassiveItem）的持续飘动网格。
//
// 采集端不挂 Harmony：每 `ProjectileSnapshotInterval`（0.05s，与玩家网格同拍）扫**本机**
// `PrimaryPlayer.passiveItems` 里那件 `BlinkPassiveItem`，直接读它的 `m_scarf`，再读
// 原生 `ScarfAttachmentDoer` 的 `m_mesh` / `m_mr`，热路径不做反射。
// 这样会话开始前就拿到物品、之后被 Drop/销毁的情形都能被看见：读到 null 就发**缺席**包
// （退场连发，之后低频校正），下一拍仍在扫，重建后自然恢复。
//
// 身份不靠 `PickupObjectDatabase.GetId`（那是 `Objects.IndexOf(clone)`，背包里是克隆，
// 恒 -1 —— #640/#647 已经踩过这条），只用 `BlinkPassiveItem` 这个类型 + 它的 `m_scarf` 实例。
//
// 接收端只重建**表现**：自建 `MeshFilter`+`MeshRenderer` + Mesh，顶点是原生写在
// **世界坐标**里的那一份（`ScarfAttachmentDoer.cs:160-163` 用 `ToVector3ZisY` 写的绝对坐标），
// 所以根节点留在原点、**不 parent 到 ghost**（否则会被 ghost 的位移再平移一次）。
// 拓扑（54 索引）与零 UV 是原生固定的（`:64-78`），本地建；材质取自同一件物品模板上的
// `(PickupObjectDatabase.GetById(436) as BlinkPassiveItem).ScarfPrefab.ScarfMaterial`，
// 与原生 `:82` 同一份，不 new Material、不改原生 mesh/材质。
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using ScarfMeshPort = EtgMultiplayer.EtgMultiplayerPlugin.ScarfMeshPort;
using ScarfMeshDisplayState = EtgMultiplayer.EtgMultiplayerPlugin.ScarfMeshDisplayState;

namespace EtgMultiplayer
{
    internal static class ScarfMeshReplication
    {
        private const int ScarfMeshLogLimit = 40;
        private const int ScarfMeshTriangleCount = 54;
        private const int ScarfMeshSegmentCount = 9;

        internal sealed class ScarfMeshView
        {
            public GameObject root;
            public MeshFilter filter;
            public MeshRenderer renderer;
            public Mesh mesh;
            public bool sourceVisible;
            public Vector3[] pointScratch;
        }

        private static readonly FieldInfo scarfMeshScarfField = typeof(BlinkPassiveItem).GetField("m_scarf",
            BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo scarfMeshMeshField = typeof(ScarfAttachmentDoer).GetField("m_mesh",
            BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo scarfMeshRendererField = typeof(ScarfAttachmentDoer).GetField("m_mr",
            BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly int[] scarfMeshTriangles = BuildScarfTriangles();

        // 原生索引公式（`ScarfAttachmentDoer.cs:64-76`）：9 段 × [2i, 2i+2, 2i+1, 2i+2, 2i+3, 2i+1]。
        private static int[] BuildScarfTriangles()
        {
            int[] array = new int[ScarfMeshTriangleCount];
            int index = 0;
            for (int segment = 0; segment < ScarfMeshSegmentCount; segment++)
            {
                array[segment * 6] = index;
                array[segment * 6 + 1] = index + 2;
                array[segment * 6 + 2] = index + 1;
                array[segment * 6 + 3] = index + 2;
                array[segment * 6 + 4] = index + 3;
                array[segment * 6 + 5] = index + 1;
                index += 2;
            }
            return array;
        }

        // 每 0.05s 一次：本机自己的那份围巾（host 与 client 都产出自己那一份）。
        internal static void TickScarfMesh(ScarfMeshPort port)
        {
            if (!port.SessionStarted || (!port.Hosting && !port.IsClient)) return;
            // 客机还没拿到座位号时无法署名，等分配后再发（与 #640/#647 的口径一致）。
            if (port.IsClient && port.MySlot <= 0) return;
            if (!port.HasWireSession) return;
            ScarfMeshDisplayState state = port.State;
            if (Time.unscaledTime - state.scarfMeshAt < ScarfMeshPort.Interval) return;
            state.scarfMeshAt = Time.unscaledTime;

            GameManager manager = GameManager.Instance;
            PlayerController player = manager == null ? null : manager.PrimaryPlayer;
            // 按**类型 + prefab 上的物品 id** 认那一件：`PickupObjectId` 是序列化字段（克隆一并复制），
            // 不拿 `PickupObjectDatabase.GetId`（`Objects.IndexOf(clone)` 恒 -1 —— #640/#647 踩过）。
            BlinkPassiveItem item = null;
            if (player != null && player.passiveItems != null)
            {
                for (int i = 0; i < player.passiveItems.Count; i++)
                {
                    BlinkPassiveItem candidate = player.passiveItems[i] as BlinkPassiveItem;
                    if (candidate == null || candidate.PickupObjectId != ScarfMeshWire.ItemId) continue;
                    item = candidate;
                    break;
                }
            }
            byte flags = 0;
            byte layer = 0;
            float[] vertices = null;
            if (item != null)
            {
                ScarfAttachmentDoer scarf = item.m_scarf;
                if (scarf != null)
                {
                    Mesh mesh = scarf.m_mesh;
                    MeshRenderer renderer = scarf.m_mr;
                    if (mesh != null && mesh.vertexCount == ScarfMeshWire.VertexCount)
                    {
                        mesh.GetVertices(state.scarfMeshPoints);
                        List<Vector3> points = state.scarfMeshPoints;
                        vertices = state.scarfMeshVertices;
                        for (int i = 0; i < points.Count; i++)
                        {
                            vertices[i * 3] = points[i].x;
                            vertices[i * 3 + 1] = points[i].y;
                            vertices[i * 3 + 2] = points[i].z;
                        }
                        // 原生每帧自己写 m_mr.enabled 与 layer（`ScarfAttachmentDoer.cs:105-106,117-120`），
                        // 采集的就是这一刻的真实值；renderer 不亮就是不可见，优先于接收端任何结论。
                        if (renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy)
                            flags = ScarfMeshWire.FlagVisible;
                        layer = renderer == null ? (byte)0 : (byte)renderer.gameObject.layer;
                    }
                }
            }
            int count = vertices == null ? ScarfMeshWire.AbsentCount : ScarfMeshWire.VertexCount;
            if (!state.scarfMeshBroadcast.ShouldSend(state.scarfMeshAt, vertices != null)) return;
            uint seq = ++state.scarfMeshNextSeq;
            if (seq == 0u) seq = ++state.scarfMeshNextSeq;
            byte[] packet = ScarfMeshWire.Build(port.IsClient ? port.MySlot : (byte)0,
                (ushort)ScarfMeshWire.ItemId, flags, layer, seq, vertices, count, ScarfMeshPort.Revision);
            if (packet == null) { state.scarfMeshSendFailed++; return; }
            if (vertices == null) state.scarfMeshAbsent++; else state.scarfMeshCaptured++;
            if (port.IsClient)
            {
                SendResult result = port.SendToHost(packet);
                if (result != SendResult.Sent && result != SendResult.BufferConsumed)
                {
                    state.scarfMeshSendFailed++;
                    return;
                }
                state.scarfMeshSent++;
            }
            else if (port.Broadcast(packet)) state.scarfMeshSent++;
            else state.scarfMeshSendNotConnected++;
        }

        // 客机收主机（含主机转发的其它客机）那一份。自己槽位的回环不重复呈现。
        internal static void HandleScarfMesh(ScarfMeshPort port, byte[] data)
        {
            if (!port.IsClient) return;
            byte ownerSlot, flags, layer;
            ushort itemId;
            uint seq;
            float[] vertices;
            ScarfMeshWire.ReadValidated(data, out ownerSlot, out itemId, out flags,
                out layer, out seq, out vertices);
            if (ownerSlot == port.MySlot) { port.State.scarfMeshOwnSlot++; return; }
            ApplyScarfMesh(port, ownerSlot, flags, layer, seq, vertices);
        }

        // 主机收客机上行：槽位取连接的分配结果（不信包内自称），本地先应用，再原样转发给其余客机。
        internal static void HandleScarfMeshUplink(ScarfMeshPort port, byte[] data, int assignedSlot)
        {
            byte ownerSlot, flags, layer;
            ushort itemId;
            uint seq;
            float[] vertices;
            ScarfMeshWire.ReadValidated(data, out ownerSlot, out itemId, out flags,
                out layer, out seq, out vertices);
            if (ownerSlot == 0 || ownerSlot != assignedSlot) { port.State.scarfMeshRejected++; return; }
            ApplyScarfMesh(port, ownerSlot, flags, layer, seq, vertices);
            if (!port.Broadcast(data)) port.State.scarfMeshSendNotConnected++;
        }

        private static void ApplyScarfMesh(ScarfMeshPort port, byte ownerSlot, byte flags, byte layer, uint seq, float[] vertices)
        {
            ScarfMeshDisplayState state = port.State;
            state.scarfMeshReceived++;
            uint highest;
            if (state.scarfMeshSeen.TryGetValue(ownerSlot, out highest)
                && unchecked((int)(seq - highest)) <= 0)
            {
                state.scarfMeshDuplicate++;
                return;
            }
            state.scarfMeshSeen[ownerSlot] = seq;
            if (vertices == null)
            {
                // 这一槽位此刻确实没有源：真清理自己的那一份，不留上一帧的残影；包是周期重发的，
                // 下一拍仍在就再建（不是一次性 end）。seq 记忆**保留**，缺席之前的旧包不能把视图复活。
                DestroyScarfMeshView(state, ownerSlot);
                state.scarfMeshAbsentApplied++;
                return;
            }
            bool ghostVisible = port.PresentationVisible(ownerSlot);
            ScarfMeshView view;
            if (!state.scarfMeshViews.TryGetValue(ownerSlot, out view))
            {
                view = CreateScarfMeshView(port, ownerSlot);
                // 没有模板材质就建不出这一份表现：本拍跳过，下一拍仍在就再来（包是周期重发的）。
                if (view == null) return;
            }
            view.sourceVisible = (flags & ScarfMeshWire.FlagVisible) != 0;
            ApplyScarfVisibility(state, ownerSlot, ghostVisible);
            if (view.root.layer != layer) view.root.layer = layer;
            int pointCount = vertices.Length / 3;
            if (view.pointScratch == null || view.pointScratch.Length != pointCount)
                view.pointScratch = new Vector3[pointCount];
            Vector3[] points = view.pointScratch;
            for (int i = 0; i < pointCount; i++)
                points[i] = new Vector3(vertices[i * 3], vertices[i * 3 + 1], vertices[i * 3 + 2]);
            view.mesh.vertices = points;
            // 原生每帧这两句（`ScarfAttachmentDoer.cs:162-163`）：光照与剔除都用它们。
            view.mesh.RecalculateBounds();
            view.mesh.RecalculateNormals();
            state.scarfMeshApplied++;
            if (state.scarfMeshLogLines < ScarfMeshLogLimit)
                ScarfMeshLog(port, "apply slot=" + ownerSlot + " visible=" + view.renderer.enabled + " layer=" + layer
                    + " seq=" + seq);
        }

        // 收包与逐帧身体呈现共用；身体隐藏不必等下一份网格包。
        internal static void ApplyScarfVisibility(ScarfMeshDisplayState state, int ownerSlot, bool presentationVisible)
        {
            ScarfMeshView view;
            if (!state.scarfMeshViews.TryGetValue(ownerSlot, out view)) return;
            bool visible = view.sourceVisible && presentationVisible;
            if (view.renderer.enabled != visible) view.renderer.enabled = visible;
        }

        private static ScarfMeshView CreateScarfMeshView(ScarfMeshPort port, int ownerSlot)
        {
            Material material = ScarfMeshMaterial(port);
            if (material == null) return null;
            ScarfMeshView view = new ScarfMeshView();
            view.root = new GameObject("EtgmScarf_slot" + ownerSlot);
            view.filter = view.root.AddComponent<MeshFilter>();
            view.renderer = view.root.AddComponent<MeshRenderer>();
            // 与原生 `:82` 同形：共享材质，不 new Material。
            view.renderer.sharedMaterial = material;
            view.renderer.enabled = false;
            view.mesh = new Mesh();
            // 与原生 `Initialize:61-78` 同一顺序：先给 20 个顶点，再给三角索引，最后补零 UV
            // （原生 `uv` 数组建了但从没写过，恒为零）。
            view.mesh.vertices = new Vector3[ScarfMeshWire.VertexCount];
            view.mesh.triangles = (int[])scarfMeshTriangles.Clone();
            view.mesh.uv = new Vector2[ScarfMeshWire.VertexCount];
            view.filter.sharedMesh = view.mesh;
            port.State.scarfMeshViews[ownerSlot] = view;
            ScarfMeshLog(port, "view created slot=" + ownerSlot + " material=" + material.name);
            return view;
        }

        // 材质来自同一件物品模板上的 `BlinkPassiveItem.ScarfPrefab.ScarfMaterial`（两个都是公有字段）。
        private static Material ScarfMeshMaterial(ScarfMeshPort port)
        {
            ScarfMeshDisplayState state = port.State;
            if (state.scarfMeshMaterial != null) return state.scarfMeshMaterial;
            PickupObject template = PickupObjectDatabase.GetById(ScarfMeshWire.ItemId);
            BlinkPassiveItem blink = template as BlinkPassiveItem;
            if (blink != null && blink.ScarfPrefab != null) state.scarfMeshMaterial = blink.ScarfPrefab.ScarfMaterial;
            if (state.scarfMeshMaterial == null)
            {
                state.scarfMeshMissingMaterial++;
                ScarfMeshLog(port, "template material unavailable item=" + ScarfMeshWire.ItemId);
            }
            return state.scarfMeshMaterial;
        }

        // 真正清理：销毁自己建的根与 mesh，并把这个槽位的 seq 记忆一起丢掉（退会/换人后重新从 1 开始）。
        internal static void ReleaseScarfMesh(ScarfMeshDisplayState state, int ownerSlot)
        {
            DestroyScarfMeshView(state, ownerSlot);
            state.scarfMeshSeen.Remove(ownerSlot);
        }

        private static void DestroyScarfMeshView(ScarfMeshDisplayState state, int ownerSlot)
        {
            ScarfMeshView view;
            if (!state.scarfMeshViews.TryGetValue(ownerSlot, out view)) return;
            if (view.root != null) UnityEngine.Object.Destroy(view.root);
            if (view.mesh != null) UnityEngine.Object.Destroy(view.mesh);
            state.scarfMeshViews.Remove(ownerSlot);
        }

        internal static void ReleaseAllScarfMesh(ScarfMeshDisplayState state)
        {
            state.scarfMeshBroadcast = default(IdleBroadcastCadence);
            if (state.scarfMeshViews.Count == 0)
            {
                state.scarfMeshSeen.Clear();
                return;
            }
            List<int> slots = new List<int>(state.scarfMeshViews.Keys);
            for (int i = 0; i < slots.Count; i++) ReleaseScarfMesh(state, slots[i]);
            state.scarfMeshSeen.Clear();
        }

        private static void ScarfMeshLog(ScarfMeshPort port, string line)
        {
            ScarfMeshDisplayState state = port.State;
            if (state.scarfMeshLogLines >= ScarfMeshLogLimit) return;
            state.scarfMeshLogLines++;
            port.Log("[scarf-mesh] " + line);
        }
    }
}
