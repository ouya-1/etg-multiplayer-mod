using System;
using HarmonyLib;
using System.Reflection;
using UnityEngine;

namespace EtgMultiplayer
{
    // #78 旧子弹王：独立资源与真实死亡链的观察。通用 #77 接管适用于同一个
    // BulletKingDeathController，原生 king_die / 爆炸 / 王座由它恢复，不另造一份精灵驱动。
    // 在插件 Awake 的现有 Harmony 链中接线，并复用 EnemyEnableHook 的 AIActor.OnEnable。
    // 这里不改原生 intro，也不改变任何伤害或房间权威。
    public partial class EtgMultiplayerPlugin
    {
        private const string OldKingGuid = "5729c8b5ffa7415bb3d01205663a33ef";
        private const string OldKingCollectionName = "Boss_Old_Bullet_King_Collection";
        private const string OldKingAnimationName = "Boss_Old_Bullet_King_Animation";
        private const string OldKingThroneName = "OldBulletKingThrone";

        private static Harmony oldKingHarmony;
        private static int oldKingBindLogs;
        internal int oldKingDeathEntries;
        internal int oldKingDeathRetirements;
        internal string oldKingDeathLastPhase = "-";
        internal bool oldKingIdentityBound;
        internal int oldKingTrackedToken;
        internal int oldKingLedgerBegunAtDeath;
        internal int oldKingActiveAtRetire;
        internal string oldKingRetireReason = "-";
        internal int oldKingLedgerDisposedAtDeath;
        internal int oldKingLedgerDisposedAtRetire;
        internal int oldKingLedgerMismatchesAtRetire;
        internal bool oldKingRetireTokenMatched;

        private void EnsureOldKingPresentationHooks(Harmony harmony)
        {
            if (oldKingHarmony != null || harmony == null) return;
            try
            {
                System.Text.StringBuilder detail = new System.Text.StringBuilder();
                int installed = 0;
                oldKingHarmony = new Harmony("etgm.oldking.presentation." + Guid.NewGuid().ToString("N"));
                // Replay/retire are product-owned methods with direct observation calls below.
                // Only the original native controller needs Harmony here.
                installed += InstallOldKingPatch(AccessTools.Method(typeof(BulletKingDeathController), "OnBossDeath",
                    new Type[] { typeof(Vector2) }),
                    OldKingStatic("OldKingDeathEntryPrefix"), null, "BulletKingDeathController.OnBossDeath", detail);
                LogBoth("OLDKING-HOOK installed=" + installed + " detail=" + detail);
            }
            catch (Exception error)
            {
                try { if (oldKingHarmony != null) oldKingHarmony.UnpatchSelf(); } catch (Exception) { }
                oldKingHarmony = null;
                LogBoth("OLDKING-HOOK installed=0 error=" + error.GetType().Name + ":" + error.Message);
            }
        }

        private void ObserveOldKingReplay(EnemyState st)
        {
            if (!IsClient || st == null || st.actor == null || st.actor.EnemyGuid != OldKingGuid) return;
            AIActor actor = st.actor;
            oldKingTrackedToken = actor.gameObject != null ? actor.gameObject.GetInstanceID() : 0;
            oldKingLedgerBegunAtDeath = (int)retiringVisuals.Begun;
            oldKingLedgerDisposedAtDeath = (int)retiringVisuals.Disposed;
            oldKingDeathLastPhase = "replay";
        }

        private void ObserveOldKingRetireEntry(int token)
        {
            if (oldKingTrackedToken == 0 || token != oldKingTrackedToken) return;
            oldKingRetireTokenMatched = true;
            oldKingActiveAtRetire = (int)retiringVisuals.Active;
            oldKingDeathLastPhase = "retire-entry";
        }

        private static MethodInfo OldKingStatic(string name)
        {
            return typeof(EtgMultiplayerPlugin).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
        }

        private static int InstallOldKingPatch(MethodInfo target, MethodInfo prefix, MethodInfo postfix,
            string label, System.Text.StringBuilder detail)
        {
            if (target == null || (prefix == null && postfix == null))
            {
                detail.Append(" missing:").Append(label);
                return 0;
            }
            try
            {
                oldKingHarmony.Patch(target,
                    prefix == null ? null : new HarmonyMethod(prefix),
                    postfix == null ? null : new HarmonyMethod(postfix));
                return 1;
            }
            catch (Exception error)
            {
                detail.Append(" fail:").Append(label).Append('(').Append(error.GetType().Name).Append(')');
                return 0;
            }
        }

        internal void ObserveOldKingActor(AIActor actor)
        {
            if (actor == null || actor.EnemyGuid != OldKingGuid || oldKingBindLogs >= 4) return;
            oldKingBindLogs++;
            try
            {
                string collection = actor.sprite != null && actor.sprite.Collection != null
                    ? actor.sprite.Collection.name : "-";
                string library = actor.spriteAnimator != null && actor.spriteAnimator.Library != null
                    ? actor.spriteAnimator.Library.name : "-";
                BulletKingDeathController death = actor.GetComponent<BulletKingDeathController>();
                string throne = death != null && death.thronePrefab != null ? death.thronePrefab.name : "-";
                AIAnimator root = actor.aiAnimator;
                string child = root != null && root.ChildAnimator != null ? root.ChildAnimator.name : "-";
                GenericIntroDoer intro = actor.GetComponent<GenericIntroDoer>();
                string card = intro != null && intro.portraitSlideSettings != null
                    ? intro.portraitSlideSettings.bossNameString + "|" + intro.portraitSlideSettings.bossSubtitleString
                    : "-";
                bool bound = collection == OldKingCollectionName && library == OldKingAnimationName
                    && throne == OldKingThroneName;
                if (bound) oldKingIdentityBound = true;
                LogBoth("OLDKING-BIND side=" + (IsClient ? "client" : "host")
                    + " guid=" + actor.EnemyGuid + " collection=" + collection + " library=" + library
                    + " throne=" + throne + " child=" + child + " card=" + card
                    + " bound=" + (bound ? "ok" : "mismatch"));
            }
            catch (Exception error)
            {
                LogBoth("OLDKING-BIND error=" + error.GetType().Name + ":" + error.Message);
            }
        }

        private static void OldKingDeathEntryPrefix(BulletKingDeathController __instance)
        {
            try
            {
                AIActor actor = __instance == null ? null : __instance.GetComponent<AIActor>();
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null || actor == null || actor.EnemyGuid != OldKingGuid) return;
                plugin.oldKingDeathEntries++;
                plugin.oldKingDeathLastPhase = "entry";
                plugin.LogBoth("OLDKING-DEATH phase=entry side=" + (plugin.IsClient ? "client" : "host")
                    + " count=" + plugin.oldKingDeathEntries + " t=" + Time.unscaledTime.ToString("F2"));
            }
            catch (Exception) { }
        }

        private void ObserveOldKingRetired(int token, RetiringVisualReason reason)
        {
            if (!oldKingRetireTokenMatched || token != oldKingTrackedToken) return;
            oldKingDeathRetirements++;
            oldKingRetireReason = reason.ToString();
            oldKingLedgerDisposedAtRetire = (int)retiringVisuals.Disposed;
            oldKingLedgerMismatchesAtRetire = (int)retiringVisuals.Mismatches;
            oldKingDeathLastPhase = "retire:" + reason;
            // Do not match a later unrelated actor if Unity reuses this completed instance id.
            oldKingTrackedToken = 0;
            LogBoth("OLDKING-DEATH phase=retire reason=" + reason
                + " token=" + token + " count=" + oldKingDeathRetirements
                + " disposedDelta=" + (oldKingLedgerDisposedAtRetire
                    - oldKingLedgerDisposedAtDeath)
                + " t=" + Time.unscaledTime.ToString("F2"));
        }

        // Statue visuals share these original per-plugin owners; this is the engine/transport boundary.
        internal sealed class StatueTrailOwner
        {
            public AIActor actor;
            public BossStatueController statue;
            public byte level;
            public float visibleAt;
        }

        internal sealed class StatueTrailView
        {
            public AIActor actor;
            public uint sequence;
            public byte level;
            public GameObject staging;         // inactive-until-posed parent (world-anchored)
            public GameObject resource;        // authored prefab the view was cloned from
            public readonly System.Collections.Generic.HashSet<uint> usedIds = new System.Collections.Generic.HashSet<uint>();
            public readonly System.Collections.Generic.Dictionary<uint, LineRenderer> trails = new System.Collections.Generic.Dictionary<uint, LineRenderer>();
        }

        // One in-flight bounded-multipart snapshot for a single enemy.  Chunks for a
        // NEWER sequence replace any older pending set; chunks of an OLDER or EQUAL
        // sequence are dropped.  Nothing is drawn until every chunk is present.
        internal sealed class StatueTrailAssembler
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

        private readonly System.Collections.Generic.Dictionary<int, StatueTrailOwner> statueTrailOwners = new System.Collections.Generic.Dictionary<int, StatueTrailOwner>();
        private readonly System.Collections.Generic.Dictionary<int, StatueTrailView> statueTrailViews = new System.Collections.Generic.Dictionary<int, StatueTrailView>();
        internal sealed class StatueTrailTailState
        {
            public readonly System.Collections.Generic.List<int> statueTrailIds = new System.Collections.Generic.List<int>();
            public float statueTrailAt;
            public int statueTrailSent, statueTrailDrawn, statueTrailReceived;
            // Bumped whenever the room/floor/epoch context changes, so a view built under
            // one context is never silently reused in another.
            public int statueTrailEpoch;
        }

        private readonly StatueTrailTailState statueTrailTailState = new StatueTrailTailState();
        private readonly System.Collections.Generic.Dictionary<ushort, StatueTrailAssembler> statueTrailPending =
            new System.Collections.Generic.Dictionary<ushort, StatueTrailAssembler>();
        private readonly System.Collections.Generic.Dictionary<ushort, StatueTrailWire.Replay.Entry> statueTrailReplay =
            new System.Collections.Generic.Dictionary<ushort, StatueTrailWire.Replay.Entry>();
        private uint statueTrailSequence;
        private int statueTrailErrors;

        private void StatueTrailFailed(Exception error)
        { if (++statueTrailErrors <= 8) LogBoth("Statue trail observation/render failed: " + error); }

        private void TickStatueTrailGlow(float now, Dungeonator.RoomHandler room)
        {
            if (IsClient) { TickStatueTrailClient(now, room); return; }
            TickStatueTrailHost(now, room);
        }

        private readonly System.Collections.Generic.List<ushort> statueTrailPendingIds = new System.Collections.Generic.List<ushort>();

        private void TickStatueTrailClient(float now, Dungeonator.RoomHandler room)
        {
            if (statueTrailPending.Count > 0)
            {
                statueTrailPendingIds.Clear();
                statueTrailPendingIds.AddRange(statueTrailPending.Keys);
                foreach (ushort id in statueTrailPendingIds)
                    if (IsEnemyTombstoned(id) || !StatueTrailWire.Fresh(statueTrailPending[id].startedAt, now))
                        statueTrailPending.Remove(id);
            }
            foreach (System.Collections.Generic.KeyValuePair<ushort, StatueTrailWire.Replay.Entry> pair in statueTrailReplay)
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

        private void TickStatueTrailHost(float now, Dungeonator.RoomHandler room)
        {
            if (now < statueTrailTailState.statueTrailAt) return;
            statueTrailTailState.statueTrailAt = now + StatueTrailWire.SampleInterval;
            foreach (System.Collections.Generic.KeyValuePair<int, EnemyState> pair in hostBossCandidates)
            {
                AIActor actor = pair.Value.actor;
                if (actor == null || pair.Value.floor != hostFloorCounter || actor.ParentRoom != room) continue;
                BossStatueController statue = actor.GetComponent<BossStatueController>();
                if (statue == null) continue;
                StatueTrailOwner owner = StatueTrailFlow.GetOwner(statueTrailOwners, pair.Key, actor, statue);
                if (owner == null) continue;
                try { SampleStatueTrail(pair.Key, owner, now); }
                catch (Exception error) { StatueTrailFailed(error); }
            }
            statueTrailTailState.statueTrailIds.Clear();
            foreach (System.Collections.Generic.KeyValuePair<int, StatueTrailOwner> pair in statueTrailOwners)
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
            return StatueTrailFlow.BuildFrame(id, owner.level, statueTrailSequence, nodes, visible);
        }

        private static string MaterialNameOf(StatueTrailWire.Frame frame, uint index)
        { return StatueTrailFlow.MaterialNameOf(frame, index); }

        private void HandleStatueTrail(byte[] packet)
        {
            if (!IsClient || !sessionStarted) return;
            StatueTrailWire.Frame part; byte index, count; string[] materials;
            if (!StatueTrailWire.TryReadChunk(packet, ProtocolRevision, out part, out index, out count, out materials))
                return;
            if (IsEnemyTombstoned(part.Enemy)) return;
            StatueTrailWire.Frame whole = StatueTrailFlow.Assemble(packet, ProtocolRevision, part, index, count,
                materials, Time.unscaledTime, statueTrailPending, statueTrailReplay);
            if (whole == null) return;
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
            StatueTrailFlow.Accept(frame, Time.unscaledTime, statueTrailReplay);
        }

        private void DrawStatueTrail(int id, AIActor actor, StatueTrailWire.Frame frame)
        {
            StatueTrailView view = StatueTrailFlow.GetView(statueTrailViews, id, actor, frame.Level);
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
            System.Collections.Generic.HashSet<uint> used = view.usedIds;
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
                var trails = new System.Collections.Generic.Dictionary<uint, LineRenderer>();
                System.Collections.Generic.HashSet<uint> ids = new System.Collections.Generic.HashSet<uint>();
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
                foreach (System.Collections.Generic.KeyValuePair<uint, LineRenderer> pair in trails) view.trails[pair.Key] = pair.Value;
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
        { StatueTrailFlow.RetireView(statueTrailViews, id); }

        internal static void RetireStatueTrailRenderers(StatueTrailView view)
        {
            if (view.staging != null)
            {
                foreach (LineRenderer line in view.staging.GetComponentsInChildren<LineRenderer>(true))
                    if (line != null) { line.positionCount = 0; line.enabled = false; }
                UnityEngine.Object.Destroy(view.staging);
            }
        }

        private void ClearStatueTrailGlow()
        { StatueTrailFlow.Clear(statueTrailOwners, statueTrailViews, statueTrailPending, statueTrailReplay, statueTrailTailState); }

        // Statue-eye intro bindings; keep diagnostic field owners and room/transport gates on the plugin.
        internal sealed class StatueEyeOwner
        {
            public AIActor actor;
            public BossStatueController statue;
            public uint nextId;
            public float visibleAt = -1000f;
            public readonly System.Collections.Generic.Dictionary<tk2dSprite, uint> sources = new System.Collections.Generic.Dictionary<tk2dSprite, uint>();
        }
        private sealed class StatueEyeView
        {
            public readonly System.Collections.Generic.Dictionary<uint, ReplaySpriteMesh> meshes = new System.Collections.Generic.Dictionary<uint, ReplaySpriteMesh>();
            public AIActor actor;
            public uint sequence;
            public ChargeTemplate template;
            public readonly System.Collections.Generic.Dictionary<uint, tk2dSprite> sprites = new System.Collections.Generic.Dictionary<uint, tk2dSprite>();
        }
        private readonly System.Collections.Generic.Dictionary<int, StatueEyeOwner> statueEyeOwners = new System.Collections.Generic.Dictionary<int, StatueEyeOwner>();
        private sealed class StatueEyeTailState
        {
            public readonly System.Collections.Generic.Dictionary<int, StatueEyeView> statueEyeViews = new System.Collections.Generic.Dictionary<int, StatueEyeView>();
            public readonly System.Collections.Generic.List<int> statueEyeIds = new System.Collections.Generic.List<int>();
            public float statueEyeAt;
            public uint statueEyeSequence;
            public int statueEyeSent, statueEyeDrawn, statueEyeReceived;
        }

        private readonly StatueEyeTailState statueEyeTailState = new StatueEyeTailState();
        private readonly BeholsterChargeWire.Replay statueEyeReplay = new BeholsterChargeWire.Replay();
        private int statueEyeErrors;

        private static BossStatuesIntroDoer StatueEyeIntro(Dungeonator.RoomHandler room)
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
            Dungeonator.RoomHandler room = player == null ? null : player.CurrentRoom;
            TickStatueTrailGlow(now, room);
            if (IsClient)
            {
                foreach (System.Collections.Generic.KeyValuePair<ushort, BeholsterChargeWire.Replay.Entry> pair in statueEyeReplay.Entries)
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
            foreach (System.Collections.Generic.KeyValuePair<int, EnemyState> pair in hostBossCandidates)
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
            foreach (System.Collections.Generic.KeyValuePair<int, StatueEyeOwner> pair in statueEyeOwners)
                if (!enemyStates.ContainsKey(pair.Key) || pair.Value.actor == null) statueEyeTailState.statueEyeIds.Add(pair.Key);
            foreach (int id in statueEyeTailState.statueEyeIds) statueEyeOwners.Remove(id);
        }
        private static bool StatueEyeReplicaInRoom(EnemyState state, Dungeonator.RoomHandler room)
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
            System.Collections.Generic.List<BeholsterChargeWire.Sprite> sprites = StatueEyeVisualReplay.Sample(owner, now);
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
        private static ChargeTemplate StatueEyeTemplate(Dungeonator.RoomHandler room)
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
        private void DrawStatueEye(int id, AIActor actor, BeholsterChargeWire.Frame frame, Dungeonator.RoomHandler room)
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
