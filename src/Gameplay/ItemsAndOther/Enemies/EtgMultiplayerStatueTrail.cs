using System;
using System.Collections.Generic;
using UnityEngine;
using Dungeonator;

namespace EtgMultiplayer
{
    // Statue-eye COMBAT trail replay (r87, WORLD-point revision).
    // BossStatueController.LevelUpCR swaps in CurrentLevel.EyeTrailVFX after a
    // level-up: a GameObject whose only children are Transform + TrailRenderer (no
    // script, no collider).  The intro sprite glow (the blue eyes) is a completely
    // separate authored VFX and stays in EtgMultiplayerStatueEye.cs; this file only
    // reproduces the red combat trails.
    //
    // The authority samples each *live* TrailRenderer with the real Unity API -
    // TrailRenderer.GetPositions(Vector3[]) - and ships the WORLD-space point history
    // plus the authored width/colour-application parameters and material name.  The
    // client draws those exact world points on a FRESH pure LineRenderer
    // (SetPositions + useWorldSpace = true) using the exact authored widthCurve /
    // colour gradient / material / alignment / texture mode / caps / corners.  No
    // root offset is applied to the world points, so there is no double -20 depth.
    // No native AI, damage, reward or controller runs on the client: only the
    // LineRenderer's own geometry properties are touched.
    //
    // A snapshot is split into bounded chunks (StatueTrailWire.Encode) and drawn only
    // once every chunk has arrived, so a partial snapshot is never shown.
    public partial class EtgMultiplayerPlugin
    {
        private sealed class StatueTrailOwner
        {
            public AIActor actor;
            public BossStatueController statue;
            public byte level;
            public float visibleAt;
        }

        private sealed class StatueTrailView
        {
            public AIActor actor;
            public uint sequence;
            public byte level;
            public GameObject staging;         // inactive-until-posed parent (world-anchored)
            public GameObject resource;        // authored prefab the view was cloned from
            public readonly HashSet<uint> usedIds = new HashSet<uint>();
            public readonly Dictionary<uint, LineRenderer> trails = new Dictionary<uint, LineRenderer>();
        }

        // One in-flight bounded-multipart snapshot for a single enemy.  Chunks for a
        // NEWER sequence replace any older pending set; chunks of an OLDER or EQUAL
        // sequence are dropped.  Nothing is drawn until every chunk is present.
        private sealed class StatueTrailAssembler
        {
            public uint sequence;
            public int expected;
            public int total;
            public byte level;
            public bool visible;
            public float startedAt;
            public byte[][] chunks;
            public bool Complete
            {
                get
                {
                    if (chunks == null || chunks.Length != expected) return false;
                    for (int c = 0; c < chunks.Length; c++) if (chunks[c] == null) return false;
                    return true;
                }
            }
        }

        private readonly Dictionary<int, StatueTrailOwner> statueTrailOwners = new Dictionary<int, StatueTrailOwner>();
        private readonly Dictionary<int, StatueTrailView> statueTrailViews = new Dictionary<int, StatueTrailView>();
        private sealed class StatueTrailTailState
        {
            public readonly List<int> statueTrailIds = new List<int>();
            public float statueTrailAt;
            public int statueTrailSent, statueTrailDrawn, statueTrailReceived;
            // Bumped whenever the room/floor/epoch context changes, so a view built under
            // one context is never silently reused in another.
            public int statueTrailEpoch;
        }

        private readonly StatueTrailTailState statueTrailTailState = new StatueTrailTailState();
        private readonly Dictionary<ushort, StatueTrailAssembler> statueTrailPending =
            new Dictionary<ushort, StatueTrailAssembler>();
        private readonly Dictionary<ushort, StatueTrailWire.Replay.Entry> statueTrailReplay =
            new Dictionary<ushort, StatueTrailWire.Replay.Entry>();
        private uint statueTrailSequence;
        private int statueTrailErrors;

        private void StatueTrailFailed(Exception error)
        { if (++statueTrailErrors <= 8) LogBoth("Statue trail observation/render failed: " + error); }

        private void TickStatueTrailGlow(float now, RoomHandler room)
        {
            if (IsClient) { TickStatueTrailClient(now, room); return; }
            TickStatueTrailHost(now, room);
        }

        private readonly List<ushort> statueTrailPendingIds = new List<ushort>();

        private void TickStatueTrailClient(float now, RoomHandler room)
        {
            if (statueTrailPending.Count > 0)
            {
                statueTrailPendingIds.Clear();
                statueTrailPendingIds.AddRange(statueTrailPending.Keys);
                foreach (ushort id in statueTrailPendingIds)
                    if (IsEnemyTombstoned(id) || !StatueTrailWire.Fresh(statueTrailPending[id].startedAt, now))
                        statueTrailPending.Remove(id);
            }
            foreach (KeyValuePair<ushort, StatueTrailWire.Replay.Entry> pair in statueTrailReplay)
            {
                EnemyState state;
                // Unlike the intro glow, the combat trails ARE the attack telegraph, so
                // they follow the same visible gate as Beholster charge: skip while the
                // authoritative actor is gone/dead rather than keep drawing stale fire.
                if (!IsEnemyTombstoned(pair.Key) && StatueTrailWire.Fresh(pair.Value.At, now)
                    && enemyStates.TryGetValue(pair.Key, out state) && state.floor == myFloor
                    && state.actor != null && state.actor.gameObject.activeInHierarchy
                    && StatueEyeReplicaInRoom(state, room) && state.actor.healthHaver != null
                    && !state.actor.healthHaver.IsDead)
                {
                    try { DrawStatueTrail(pair.Key, state.actor, pair.Value.Frame); }
                    catch (Exception error) { DestroyStatueTrailView(pair.Key); StatueTrailFailed(error); }
                }
                else DestroyStatueTrailView(pair.Key);
            }
        }

        private void TickStatueTrailHost(float now, RoomHandler room)
        {
            if (now < statueTrailTailState.statueTrailAt) return;
            statueTrailTailState.statueTrailAt = now + StatueTrailWire.SampleInterval;
            foreach (KeyValuePair<int, EnemyState> pair in hostBossCandidates)
            {
                AIActor actor = pair.Value.actor;
                if (actor == null || pair.Value.floor != hostFloorCounter || actor.ParentRoom != room) continue;
                BossStatueController statue = actor.GetComponent<BossStatueController>();
                if (statue == null) continue;
                StatueTrailOwner owner;
                if (!statueTrailOwners.TryGetValue(pair.Key, out owner) || owner.actor != actor)
                {
                    if (statueTrailOwners.Count >= StatueTrailWire.MaxOwners) continue;
                    statueTrailOwners[pair.Key] = owner = new StatueTrailOwner { actor = actor, statue = statue };
                }
                try { SampleStatueTrail(pair.Key, owner, now); }
                catch (Exception error) { StatueTrailFailed(error); }
            }
            statueTrailTailState.statueTrailIds.Clear();
            foreach (KeyValuePair<int, StatueTrailOwner> pair in statueTrailOwners)
                if (!enemyStates.ContainsKey(pair.Key) || pair.Value.actor == null) statueTrailTailState.statueTrailIds.Add(pair.Key);
            foreach (int id in statueTrailTailState.statueTrailIds) statueTrailOwners.Remove(id);
        }

        private void SampleStatueTrail(int id, StatueTrailOwner owner, float now)
        {
            bool alive = owner.actor.healthHaver != null && !owner.actor.healthHaver.IsDead;
            int level = StatueTrailResources.LevelOf(owner.statue);
            // A live authored eye VFX only exists after a level-up; before that the
            // level is 0/unset and the sampler authoritatively reports "no trails yet".
            StatueTrailResources.Node[] nodes = null;
            bool visible = false;
            bool hasTrails = alive && level >= 0
                && StatueTrailResources.Sample(owner.statue, out nodes, out visible)
                && nodes.Length > 0;
            if (hasTrails)
            {
                // L3: BossStatueController.LevelUpCR increments m_level BEFORE swapping m_currentEyeVfx
                // (old level=2 has 1 trail while new level=3 expects 2 trails). Wait until the live
                // EyeTrailVFX node count matches the authored prefab for `level` (or stick to owner.level).
                GameObject levelPrefab = StatueTrailResources.PrefabForLevel(owner.statue, level);
                int expectedNodes = levelPrefab != null ? levelPrefab.GetComponentsInChildren<TrailRenderer>(true).Length : 0;
                if (expectedNodes > 0 && nodes.Length == expectedNodes)
                {
                    owner.level = (byte)level;
                    owner.visibleAt = now;
                }
                else
                {
                    GameObject prevPrefab = StatueTrailResources.PrefabForLevel(owner.statue, owner.level);
                    int prevExpected = prevPrefab != null ? prevPrefab.GetComponentsInChildren<TrailRenderer>(true).Length : 0;
                    if (prevExpected > 0 && nodes.Length == prevExpected)
                        owner.visibleAt = now;
                    else
                        hasTrails = false;
                }
            }
            else if (now - owner.visibleAt > StatueTrailWire.EndReplayFor && owner.level == 0) return;
            if (++statueTrailSequence == 0) ++statueTrailSequence;
            StatueTrailWire.Frame frame = BuildStatueTrailFrame(id, owner, hasTrails ? nodes : null, visible);
            byte[][] packets = StatueTrailWire.Encode(frame, ProtocolRevision);
            if (packets == null) throw new InvalidOperationException("Statue trail frame rejected");
            bool sent = true;
            for (int c = 0; c < packets.Length; c++) sent &= BroadcastWorldPacket(packets[c]);
            if (sent && ++statueTrailTailState.statueTrailSent <= 24)
                LogBoth("STATUE TRAIL emit enemy=" + id + " seq=" + statueTrailSequence
                    + " level=" + frame.Level + " trails=" + frame.Trails.Length
                    + " chunks=" + packets.Length + " visible=" + frame.Visible);
        }

        private StatueTrailWire.Frame BuildStatueTrailFrame(int id, StatueTrailOwner owner,
            StatueTrailResources.Node[] nodes, bool visible)
        {
            StatueTrailWire.TrailNode[] trails = new StatueTrailWire.TrailNode[nodes == null ? 0 : nodes.Length];
            // Material names are de-duplicated into the packet's bounded table; each node
            // carries a 1-based index (0 == "no hint").  Only authored names ever travel;
            // no process-local id is shipped.
            List<string> materials = new List<string>();
            if (nodes != null)
            {
                for (int i = 0; i < nodes.Length; i++)
                {
                    StatueTrailResources.Node node = nodes[i];
                    if (node == null || node.Id == 0u)
                        throw new InvalidOperationException("Statue trail sampled node unavailable");
                    uint materialIndex = 0u;
                    if (!string.IsNullOrEmpty(node.MaterialKey))
                    {
                        int found = materials.IndexOf(node.MaterialKey);
                        if (found < 0)
                        {
                            if (materials.Count >= StatueTrailWire.MaxMaterials)
                                throw new InvalidOperationException("Statue trail material table overflow");
                            materials.Add(node.MaterialKey);
                            found = materials.Count - 1;
                        }
                        materialIndex = (uint)(found + 1);
                    }
                    trails[i] = new StatueTrailWire.TrailNode {
                        Id = node.Id, WorldPoints = node.WorldPoints, MaterialIndex = materialIndex,
                        Enabled = node.Enabled, StartWidth = node.StartWidth, EndWidth = node.EndWidth,
                        WidthMultiplier = node.WidthMultiplier, NumCornerVertices = node.NumCornerVertices,
                        NumCapVertices = node.NumCapVertices, Alignment = node.Alignment,
                        TextureMode = node.TextureMode };
                }
            }
            return new StatueTrailWire.Frame {
                Level = owner.level, Enemy = (ushort)id, Sequence = statueTrailSequence,
                Visible = visible && trails.Length > 0, Trails = trails,
                Materials = materials.ToArray() };
        }

        // Resolves a 1-based material index to the packet's bounded name table.  An
        // out-of-range index answers null, which the caller treats as "no valid hint"
        // and fails closed; TryReadChunk already rejects indices beyond the table.
        private static string MaterialNameOf(StatueTrailWire.Frame frame, uint index)
        {
            if (frame.Materials == null || index == 0u || index > (uint)frame.Materials.Length) return null;
            return frame.Materials[index - 1];
        }

        // Receives one chunk.  Chunks are accumulated per enemy and a snapshot is
        // applied only once every chunk is present.  A chunk of an older sequence is
        // dropped; a chunk of a newer sequence starts a fresh pending set.
        private void HandleStatueTrail(byte[] packet)
        {
            if (!IsClient || !sessionStarted) return;
            StatueTrailWire.Frame part; byte index, count; string[] materials;
            if (!StatueTrailWire.TryReadChunk(packet, ProtocolRevision, out part, out index, out count, out materials))
                return;
            if (IsEnemyTombstoned(part.Enemy)) return;
            StatueTrailWire.Replay.Entry prior;
            if (statueTrailReplay.TryGetValue(part.Enemy, out prior))
            {
                if (!BossChildrenWire.IsNewer(part.Sequence, prior.Sequence)) return;
            }
            else if (statueTrailReplay.Count >= StatueTrailWire.MaxOwners) return;
            int total = BitConverter.ToUInt16(packet, 6);
            StatueTrailAssembler assembler;
            if (!statueTrailPending.TryGetValue(part.Enemy, out assembler)
                || BossChildrenWire.IsNewer(part.Sequence, assembler.sequence))
            {
                if (assembler == null && statueTrailPending.Count >= StatueTrailWire.MaxOwners) return;
                statueTrailPending[part.Enemy] = assembler = new StatueTrailAssembler {
                    sequence = part.Sequence, expected = count, total = total, level = part.Level,
                    visible = part.Visible, startedAt = Time.unscaledTime, chunks = new byte[count][] };
            }
            if (assembler.sequence != part.Sequence) return;
            if (assembler.expected != count || assembler.total != total || assembler.level != part.Level
                || assembler.visible != part.Visible)
            { statueTrailPending.Remove(part.Enemy); return; }
            if (assembler.chunks[index] != null) return;
            assembler.chunks[index] = packet;
            if (!assembler.Complete) return;
            statueTrailPending.Remove(part.Enemy);
            // All chunks present: reassemble the complete snapshot atomically.
            List<StatueTrailWire.TrailNode> nodes = new List<StatueTrailWire.TrailNode>();
            HashSet<uint> ids = new HashSet<uint>();
            for (int c = 0; c < assembler.chunks.Length; c++)
            {
                StatueTrailWire.Frame chunk;
                byte ci, cc; string[] table;
                if (!StatueTrailWire.TryReadChunk(assembler.chunks[c], ProtocolRevision, out chunk, out ci, out cc, out table)
                    || chunk.Sequence != assembler.sequence || chunk.Enemy != part.Enemy) return;
                if (c == 0) materials = table;
                for (int i = 0; i < chunk.Trails.Length; i++)
                {
                    if (!ids.Add(chunk.Trails[i].Id)) return;
                    nodes.Add(chunk.Trails[i]);
                }
            }
            StatueTrailWire.Frame whole = new StatueTrailWire.Frame { Level = part.Level, Enemy = part.Enemy,
                Sequence = part.Sequence, Visible = part.Visible, Trails = nodes.ToArray(),
                Materials = materials == null ? new string[0] : materials };
            if (nodes.Count != assembler.total || !StatueTrailWire.ValidFrame(whole, ProtocolRevision, false)) return;
            AcceptStatueTrail(whole);
            if (++statueTrailTailState.statueTrailReceived <= 24)
                LogBoth("STATUE TRAIL rx enemy=" + whole.Enemy + " seq=" + whole.Sequence
                    + " level=" + whole.Level + " trails=" + whole.Trails.Length);
        }

        // Replay bookkeeping: monotonic per-enemy sequence, a MaxOwners cap and a
        // tombstone gate.  ValidFrame (decode policy) re-checks the assembled snapshot.
        private void AcceptStatueTrail(StatueTrailWire.Frame frame)
        {
            if (IsEnemyTombstoned(frame.Enemy)) return;
            StatueTrailWire.Replay.Entry prior;
            if (statueTrailReplay.TryGetValue(frame.Enemy, out prior))
            {
                if (unchecked((int)(frame.Sequence - prior.Sequence)) <= 0) return;
            }
            else if (statueTrailReplay.Count >= StatueTrailWire.MaxOwners) return;
            statueTrailReplay[frame.Enemy] = new StatueTrailWire.Replay.Entry {
                Sequence = frame.Sequence, At = Time.unscaledTime, Frame = frame };
        }

        private void DrawStatueTrail(int id, AIActor actor, StatueTrailWire.Frame frame)
        {
            StatueTrailView view;
            if (!statueTrailViews.TryGetValue(id, out view) || view.actor != actor)
            {
                DestroyStatueTrailView(id);
                statueTrailViews[id] = view = new StatueTrailView { actor = actor, level = frame.Level };
            }
            if (view.sequence == frame.Sequence) return;
            // The wire level selects the exact authored prefab; a change (a new level-up
            // swapped EyeTrailVFX) rebuilds the view so the material identity can never be
            // carried across resources.
            if (frame.Trails.Length == 0)
            {
                SetStatueTrailVisible(view, false);
                view.sequence = frame.Sequence;
                return;
            }
            if (view.resource == null || view.level != frame.Level)
                AdmitStatueTrailResource(view, frame.Level);
            if (frame.Trails.Length != view.trails.Count)
                throw new InvalidOperationException("Statue trail authored node count mismatch enemy=" + id);
            HashSet<uint> used = view.usedIds;
            used.Clear();
            foreach (StatueTrailWire.TrailNode node in frame.Trails)
            {
                LineRenderer line;
                if (!view.trails.TryGetValue(node.Id, out line) || line == null)
                    throw new InvalidOperationException("Statue trail node has no authored view enemy=" + id);
                used.Add(node.Id);
                float start, end;
                bool widthsOk = StatueTrailGeometry.Widths(node.StartWidth, node.EndWidth, out start, out end);
                bool capsOk = StatueTrailGeometry.CapsOk(node.NumCornerVertices, node.NumCapVertices);
                bool enumOk = StatueTrailGeometry.AlignmentOk(node.Alignment)
                    && StatueTrailGeometry.TextureModeOk(node.TextureMode);
                // The host ships the authored material *name* only when it has one; the
                // client then verifies the cloned line carries the same name before
                // drawing.  A disagreeing hint fails closed instead of quietly drawing a
                // different material - exactly the "never substitute a generic material"
                // rule.
                bool materialOk = true;
                if (node.MaterialIndex != 0u)
                {
                    string expected = MaterialNameOf(frame, node.MaterialIndex);
                    materialOk = expected != null && StatueTrailResources.MaterialKey(line) == expected;
                }
                if (!widthsOk || !capsOk || !enumOk || !materialOk)
                    throw new InvalidOperationException("Statue trail node parameters rejected enemy=" + id);
                int count = node.PointCount;
                Vector3[] world = new Vector3[count];
                for (int p = 0; p < count; p++)
                {
                    StatueTrailGeometry.Point point = StatueTrailGeometry.WorldToReplica(
                        node.WorldPoints[p * 3], node.WorldPoints[p * 3 + 1], node.WorldPoints[p * 3 + 2]);
                    world[p] = new Vector3(point.x, point.y, point.z);
                }
                line.positionCount = count;
                line.SetPositions(world);
                line.useWorldSpace = true;
                line.startWidth = start;
                line.endWidth = end;
                line.widthMultiplier = node.WidthMultiplier;
                line.numCornerVertices = (int)node.NumCornerVertices;
                line.numCapVertices = (int)node.NumCapVertices;
                line.alignment = (LineAlignment)node.Alignment;
                line.textureMode = (LineTextureMode)node.TextureMode;
                line.sortingLayerName = "Foreground";   // matches LevelUpCR
                // The authored renderer's own enabled flag is authoritative: a renderer the
                // host disabled stays disabled on the client rather than being forced on.
                line.enabled = node.Enabled;
            }
            foreach (uint key in view.trails.Keys)
                if (!used.Contains(key)) view.trails[key].enabled = false;
            SetStatueTrailVisible(view, frame.Visible);
            view.sequence = frame.Sequence;
            if (++statueTrailTailState.statueTrailDrawn <= 24)
                LogBoth("STATUE TRAIL draw enemy=" + id + " seq=" + frame.Sequence
                    + " level=" + frame.Level + " trails=" + frame.Trails.Length);
        }

        // PRE-VALIDATES the authored template, then builds ONE fresh pure LineRenderer per
        // authored TrailRenderer child.  Any component other than a Transform or a
        // TrailRenderer on the authored tree (a script, a collider, a particle system, an
        // animator...) means the resource is not a pure trail VFX, so admission fails
        // closed BEFORE instantiating anything.  The clone is only a *source of authored
        // appearance* (width curve / colour gradient / material / alignment / texture mode
        // / caps / corners); the geometry is driven by the wire world points.
        private void AdmitStatueTrailResource(StatueTrailView view, byte level)
        {
            BossStatueController controller = view.actor.GetComponent<BossStatueController>();
            GameObject prefab = StatueTrailResources.PrefabForLevel(controller, level);
            if (prefab == null) throw new InvalidOperationException("Statue trail resource unavailable level=" + level);
            // The pure-tree check runs on the authored prefab itself, so a tree carrying a
            // foreign component is refused before a single object is instantiated.
            StatueTrailResources.AssertPureTrailTree(prefab);
            GameObject staging = null;
            try
            {
                // The staging parent hangs off the actor transform but applies NO extra
                // offset: the world points the client draws are absolute, so any actor /
                // root offset would double onto them.
                staging = new GameObject("EtgmStatueTrail_L" + level);
                staging.SetActive(false);
                staging.transform.parent = view.actor.transform;
                staging.transform.localPosition = Vector3.zero;
                staging.transform.localRotation = Quaternion.identity;
                var trails = new Dictionary<uint, LineRenderer>();
                HashSet<uint> ids = new HashSet<uint>();
                TrailRenderer[] renderers = prefab.GetComponentsInChildren<TrailRenderer>(true);
                if (renderers.Length == 0 || renderers.Length > StatueTrailResources.MaxNodes)
                    throw new InvalidOperationException("Statue trail renderer count out of range level=" + level);
                for (int i = 0; i < renderers.Length; i++)
                {
                    TrailRenderer source = renderers[i];
                    if (source == null || source.sharedMaterial == null)
                        throw new InvalidOperationException("Statue trail renderer missing material");
                    string path = PathInPrefab(prefab.transform, source.transform);
                    uint id = StatueTrailResources.StableId(path);
                    if (id == 0u || !ids.Add(id))
                        throw new InvalidOperationException("Statue trail renderer identity collision level=" + level);
                    GameObject go = new GameObject("EtgmStatueTrailNode_" + id);
                    go.transform.parent = staging.transform;
                    go.transform.localPosition = Vector3.zero;
                    LineRenderer line = go.AddComponent<LineRenderer>();
                    // Copy the authored appearance EXACTLY, never a generic sprite.
                    line.sharedMaterial = source.sharedMaterial;
                    line.widthCurve = source.widthCurve;
                    line.colorGradient = source.colorGradient;
                    line.alignment = (LineAlignment)(int)source.alignment;
                    line.textureMode = (LineTextureMode)(int)source.textureMode;
                    line.numCornerVertices = source.numCornerVertices;
                    line.numCapVertices = source.numCapVertices;
                    line.widthMultiplier = source.widthMultiplier;
                    line.useWorldSpace = true;
                    line.positionCount = 0;
                    line.enabled = false;
                    trails.Add(id, line);
                }
                // Admit-only-after-success: tear down the previous view (if any) before
                // swapping in the new one, so a level change never leaks the old tree.
                GameObject previous = view.staging;
                view.staging = staging; view.resource = prefab; view.level = level;
                view.trails.Clear();
                foreach (KeyValuePair<uint, LineRenderer> pair in trails) view.trails[pair.Key] = pair.Value;
                staging.SetActive(true);
                if (previous != null && previous != staging) DestroyStatueTrailGameObject(previous);
            }
            catch
            {
                if (staging != null) UnityEngine.Object.Destroy(staging);
                throw;
            }
        }

        // The authored name path of a child relative to the prefab root, the same path
        // StatueTrailResources.StableId folds on the host, so ids agree on both sides.
        private static string PathInPrefab(Transform root, Transform child)
        {
            if (root == null || child == null || ReferenceEquals(root, child)) return null;
            string path = child.gameObject.name;
            for (Transform current = child.parent; current != null && !ReferenceEquals(current, root); current = current.parent)
                path = current.gameObject.name + "/" + path;
            return path;
        }

        private static void DestroyStatueTrailGameObject(GameObject staging)
        {
            foreach (LineRenderer line in staging.GetComponentsInChildren<LineRenderer>(true))
                if (line != null) { line.positionCount = 0; line.enabled = false; }
            UnityEngine.Object.Destroy(staging);
        }

        private static void SetStatueTrailVisible(StatueTrailView view, bool visible)
        {
            if (view.staging == null || view.staging.activeSelf == visible) return;
            view.staging.SetActive(visible);
        }

        private void DestroyStatueTrailView(int id)
        {
            StatueTrailView view;
            if (!statueTrailViews.TryGetValue(id, out view)) return;
            if (view.staging != null)
            {
                foreach (LineRenderer line in view.staging.GetComponentsInChildren<LineRenderer>(true))
                    if (line != null) { line.positionCount = 0; line.enabled = false; }
                UnityEngine.Object.Destroy(view.staging);
            }
            statueTrailViews.Remove(id);
        }

        private void ClearStatueTrailGlow()
        {
            statueTrailTailState.statueTrailIds.Clear();
            statueTrailTailState.statueTrailIds.AddRange(statueTrailViews.Keys);
            foreach (int id in statueTrailTailState.statueTrailIds) DestroyStatueTrailView(id);
            statueTrailOwners.Clear(); statueTrailReplay.Clear(); statueTrailTailState.statueTrailAt = 0;
            statueTrailPending.Clear();
            statueTrailTailState.statueTrailEpoch++;
        }

        // Statue-eye intro bindings; keep diagnostic field owners and room/transport gates on the plugin.
        internal sealed class StatueEyeOwner
        {
            public AIActor actor;
            public BossStatueController statue;
            public uint nextId;
            public float visibleAt = -1000f;
            public readonly Dictionary<tk2dSprite, uint> sources = new Dictionary<tk2dSprite, uint>();
        }
        private sealed class StatueEyeView
        {
            public readonly Dictionary<uint, ReplaySpriteMesh> meshes = new Dictionary<uint, ReplaySpriteMesh>();
            public AIActor actor;
            public uint sequence;
            public ChargeTemplate template;
            public readonly Dictionary<uint, tk2dSprite> sprites = new Dictionary<uint, tk2dSprite>();
        }
        private readonly Dictionary<int, StatueEyeOwner> statueEyeOwners = new Dictionary<int, StatueEyeOwner>();
        private sealed class StatueEyeTailState
        {
            public readonly Dictionary<int, StatueEyeView> statueEyeViews = new Dictionary<int, StatueEyeView>();
            public readonly List<int> statueEyeIds = new List<int>();
            public float statueEyeAt;
            public uint statueEyeSequence;
            public int statueEyeSent, statueEyeDrawn, statueEyeReceived;
        }

        private readonly StatueEyeTailState statueEyeTailState = new StatueEyeTailState();
        private readonly BeholsterChargeWire.Replay statueEyeReplay = new BeholsterChargeWire.Replay();
        private int statueEyeErrors;

        private static BossStatuesIntroDoer StatueEyeIntro(RoomHandler room)
        {
            GenericIntroDoer intro = FindRoomBossPresentationIntro(room);
            // SpecificIntroDoer is a separate component, NOT a GenericIntroDoer subtype.
            return intro == null ? null : intro.GetComponent<BossStatuesIntroDoer>();
        }
        private void StatueEyeFailed(Exception error)
        { if (++statueEyeErrors <= 8) LogBoth("Statue eye observation/render failed: " + error); }
        private void TickStatueEyeGlow()
        {
            float now = Time.unscaledTime;
            if (!sessionStarted || !CanCreateEnemyDummies())
            {
                statueEyeTailState.statueEyeIds.Clear();
                statueEyeTailState.statueEyeIds.AddRange(statueEyeTailState.statueEyeViews.Keys);
                foreach (int id in statueEyeTailState.statueEyeIds) DestroyStatueEyeView(id);
                ClearStatueTrailGlow();
                return;
            }
            if (!IsClient && !HasLiveBosses && statueEyeOwners.Count == 0 && statueTrailOwners.Count == 0) return;
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            RoomHandler room = player == null ? null : player.CurrentRoom;
            TickStatueTrailGlow(now, room);
            if (IsClient)
            {
                foreach (KeyValuePair<ushort, BeholsterChargeWire.Replay.Entry> pair in statueEyeReplay.Entries)
                {
                    EnemyState state;
                    // Intro deliberately sets IsGone. Do not copy the combat-visible gate.
                    if (!IsEnemyTombstoned(pair.Key) && BeholsterChargeWire.Fresh(pair.Value.At, now)
                        && enemyStates.TryGetValue(pair.Key, out state) && state.floor == myFloor
                        && state.actor != null && state.actor.gameObject.activeInHierarchy
                        && StatueEyeReplicaInRoom(state, room) && state.actor.healthHaver != null
                        && !state.actor.healthHaver.IsDead)
                    {
                        try { DrawStatueEye(pair.Key, state.actor, pair.Value.Frame, room); }
                        catch (Exception error) { DestroyStatueEyeView(pair.Key); StatueEyeFailed(error); }
                    }
                    else DestroyStatueEyeView(pair.Key);
                }
                return;
            }
            if (!hosting || now < statueEyeTailState.statueEyeAt) return;
            statueEyeTailState.statueEyeAt = now + BeholsterChargeWire.SampleInterval;
            foreach (KeyValuePair<int, EnemyState> pair in hostBossCandidates)
            {
                AIActor actor = pair.Value.actor;
                if (actor == null || pair.Value.floor != hostFloorCounter || actor.ParentRoom != room) continue;
                BossStatueController statue = actor.GetComponent<BossStatueController>();
                if (statue == null) continue;
                StatueEyeOwner owner;
                if (!statueEyeOwners.TryGetValue(pair.Key, out owner) || owner.actor != actor)
                {
                    if (statueEyeOwners.Count >= 8) continue;
                    statueEyeOwners[pair.Key] = owner = new StatueEyeOwner { actor = actor, statue = statue };
                }
                try { SampleStatueEye(pair.Key, owner, now); }
                catch (Exception error) { StatueEyeFailed(error); }
            }
            statueEyeTailState.statueEyeIds.Clear();
            foreach (KeyValuePair<int, StatueEyeOwner> pair in statueEyeOwners)
                if (!enemyStates.ContainsKey(pair.Key) || pair.Value.actor == null) statueEyeTailState.statueEyeIds.Add(pair.Key);
            foreach (int id in statueEyeTailState.statueEyeIds) statueEyeOwners.Remove(id);
        }
        private static bool StatueEyeReplicaInRoom(EnemyState state, RoomHandler room)
        {
            // Display-only replicas intentionally never call ConfigureOnPlacement,
            // hence ParentRoom is null. Resolve the authoritative position without
            // registering a native enemy or accepting nearest-room/out-of-map guesses.
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (room == null || gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return false;
            IntVector2 cell = new IntVector2(Mathf.FloorToInt(state.net.x), Mathf.FloorToInt(state.net.y));
            return gm.Dungeon.data.CheckInBoundsAndValid(cell)
                && gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell) == room;
        }
        private void SampleStatueEye(int id, StatueEyeOwner owner, float now)
        {
            List<BeholsterChargeWire.Sprite> sprites = StatueEyeVisualReplay.Sample(owner, now);
            if (sprites == null) return;
            if (++statueEyeTailState.statueEyeSequence == 0) ++statueEyeTailState.statueEyeSequence;
            byte[] packet = StatueEyeWire.Encode(new BeholsterChargeWire.Frame {
                Enemy = (ushort)id, Sequence = statueEyeTailState.statueEyeSequence, Sprites = sprites.ToArray() }, ProtocolRevision);
            if (packet == null) throw new InvalidOperationException("Statue eye frame rejected");
            if (BroadcastWorldPacket(packet) && ++statueEyeTailState.statueEyeSent <= 24)
                LogBoth("STATUE EYE emit enemy=" + id + " seq=" + statueEyeTailState.statueEyeSequence + " sprites=" + sprites.Count);
        }
        private void HandleStatueEye(byte[] packet)
        {
            // 0xB6 carries two payload shapes distinguished by the variant byte at [5];
            // route before decoding so a combat trail frame is never mis-read as intro
            // sprite eyes (and vice versa).
            if (!IsClient || !sessionStarted) return;
            if (StatueEyeWire.Variant(packet) == StatueTrailWire.Variant) { HandleStatueTrail(packet); return; }
            BeholsterChargeWire.Frame frame;
            if (StatueEyeWire.TryRead(packet, ProtocolRevision, out frame))
            {
                bool accepted = statueEyeReplay.Accept(frame, Time.unscaledTime, IsEnemyTombstoned(frame.Enemy));
                if (++statueEyeTailState.statueEyeReceived <= 24)
                    LogBoth("STATUE EYE rx enemy=" + frame.Enemy + " seq=" + frame.Sequence
                        + " sprites=" + frame.Sprites.Length + " accepted=" + accepted);
            }
        }
        private static ChargeTemplate StatueEyeTemplate(RoomHandler room)
        {
            ChargeTemplate template = new ChargeTemplate();
            BossStatuesIntroDoer intro = StatueEyeIntro(room);
            VFXPool pool = intro == null ? null : intro.eyeVfx;
            if (pool == null || pool.effects == null || pool.effects.Length != 1 || pool.effects[0] == null
                || pool.effects[0].effects == null || pool.effects[0].effects.Length != 1
                || pool.effects[0].effects[0] == null || pool.effects[0].effects[0].effect == null)
            { template.valid = false; return template; }
            tk2dBaseSprite[] sprites = pool.effects[0].effects[0].effect.GetComponentsInChildren<tk2dBaseSprite>(true);
            if (sprites.Length != 1 || !(sprites[0] is tk2dSprite) || sprites[0].renderer == null)
            { template.valid = false; return template; }
            template.source = (tk2dSprite)sprites[0];
            AddChargeCollection(template, template.source.Collection);
            tk2dSpriteAnimator animator = template.source.GetComponent<tk2dSpriteAnimator>();
            if (animator != null && animator.Library != null && animator.Library.clips != null)
                foreach (tk2dSpriteAnimationClip clip in animator.Library.clips)
                    if (clip != null && clip.frames != null)
                        foreach (tk2dSpriteAnimationFrame frame in clip.frames)
                            if (frame != null) AddChargeCollection(template, frame.spriteCollection);
            return template;
        }
        private void DrawStatueEye(int id, AIActor actor, BeholsterChargeWire.Frame frame, RoomHandler room)
        {
            StatueEyeView view;
            if (!statueEyeTailState.statueEyeViews.TryGetValue(id, out view) || view.actor != actor)
            {
                DestroyStatueEyeView(id);
                statueEyeTailState.statueEyeViews[id] = view = new StatueEyeView { actor = actor, template = StatueEyeTemplate(room) };
            }
            if (view.sequence == frame.Sequence) return;
            ChargeTemplate template = view.template;
            StatueEyeVisualReplay.Draw(id, frame, template.valid, template.source, template.collections,
                view.sprites, view.meshes, ChargeCreatesCollider, DestroyChargeSprite);
            view.sequence = frame.Sequence;
            if (++statueEyeTailState.statueEyeDrawn <= 24) LogBoth("STATUE EYE draw enemy=" + id + " seq=" + frame.Sequence + " sprites=" + frame.Sprites.Length);
        }
        private void DestroyStatueEyeView(int id)
        {
            StatueEyeView view;
            if (statueEyeTailState.statueEyeViews.TryGetValue(id, out view))
                StatueEyeVisualReplay.Retire(view.sprites, DestroyChargeSprite);
            statueEyeTailState.statueEyeViews.Remove(id);
        }
        private void ClearStatueEyeGlow()
        {
            statueEyeTailState.statueEyeIds.Clear();
            statueEyeTailState.statueEyeIds.AddRange(statueEyeTailState.statueEyeViews.Keys);
            foreach (int id in statueEyeTailState.statueEyeIds) DestroyStatueEyeView(id);
            statueEyeOwners.Clear(); statueEyeReplay.Clear(); statueEyeTailState.statueEyeAt = 0;
            ClearStatueTrailGlow();
        }
    }
}
