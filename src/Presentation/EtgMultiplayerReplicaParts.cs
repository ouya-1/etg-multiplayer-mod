using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void ReplicaPartsWrite32(byte[] packet, int offset, uint value)
        {
            FloatBytesUnion bytes = default(FloatBytesUnion);
            bytes.bits = value;
            packet[offset] = bytes.b0;
            packet[offset + 1] = bytes.b1;
            packet[offset + 2] = bytes.b2;
            packet[offset + 3] = bytes.b3;
        }

        private sealed class ReplicaBodyPart
        {
            public ReplaySpriteMesh mesh = new ReplaySpriteMesh();
            public tk2dSprite sprite;
            public SpeculativeRigidbody body;
            public byte prefab;
            public Shader phantomRestore;
            public Material ownedMaterial;
            public bool posePrimed;
            public Vector2 offset;
            public float angle;
            public bool collisionPrimed;
            public Vector2 bodyPosition;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct FloatBytesUnion
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public float value;
            [System.Runtime.InteropServices.FieldOffset(0)] public uint bits;
            [System.Runtime.InteropServices.FieldOffset(0)] public byte b0;
            [System.Runtime.InteropServices.FieldOffset(1)] public byte b1;
            [System.Runtime.InteropServices.FieldOffset(2)] public byte b2;
            [System.Runtime.InteropServices.FieldOffset(3)] public byte b3;
        }

        private readonly List<BashelliskSegment> scratchBossParts = new List<BashelliskSegment>();

        private static void WriteSingleLittleEndian(byte[] buffer, int offset, float value)
        {
            FloatBytesUnion u = default(FloatBytesUnion);
            u.value = value;
            if (BitConverter.IsLittleEndian)
            {
                buffer[offset] = u.b0;
                buffer[offset + 1] = u.b1;
                buffer[offset + 2] = u.b2;
                buffer[offset + 3] = u.b3;
            }
            else
            {
                buffer[offset] = u.b3;
                buffer[offset + 1] = u.b2;
                buffer[offset + 2] = u.b1;
                buffer[offset + 3] = u.b0;
            }
        }

        private sealed class ReplicaBodyFrame
        {
            public byte[] packet;
            public uint sequence;
            public float receivedAt;
            public AIActor actor;
            public bool resetPose;
            public float renderedAt = -1f;
            public Vector3 renderedHead;
            public readonly List<ReplicaBodyPart> parts = new List<ReplicaBodyPart>();
        }

        private readonly Dictionary<int, ReplicaBodyFrame> replicaBodyFrames = new Dictionary<int, ReplicaBodyFrame>();

        private void RefreshReplicaPartContactGates()
        {
            foreach (ReplicaBodyFrame frame in replicaBodyFrames.Values)
            {
                if (frame == null || frame.parts == null) continue;
                for (int i = 0; i < frame.parts.Count; i++)
                {
                    ReplicaBodyPart part = frame.parts[i];
                    if (part != null && part.body != null) SyncReplicaContactGateForBody(part.body);
                }
            }
        }
        private uint bossPartsSequence;
        private readonly BossReplicaPartSendCadenceCore bossReplicaPartCadence = new BossReplicaPartSendCadenceCore();

        private sealed class BossReplicaPartSendCadenceCore
        {
            private float bossPartsSendTimer;

            public void Reset()
            {
                bossPartsSendTimer = 0f;
            }

            public bool AdvanceIfDue(float dt)
            {
                bossPartsSendTimer -= dt;
                if (bossPartsSendTimer <= 0f)
                {
                    bossPartsSendTimer = 0.05f;
                    return true;
                }
                return false;
            }
        }

        private bool ScheduleReplicaBodyParts(AIActor actor)
        {
            // Never run Start/Grow/AI on the client. Body hitboxes share the
            // head's health, so existing damage authority handles their hits.
            return actor != null && actor.GetComponent<BashelliskHeadController>() != null;
        }

        private static SpeculativeRigidbody CreateReplicaBodyHitbox(GameObject template,
            tk2dSprite sprite, AIActor actor)
        {
            SpeculativeRigidbody source = template.GetComponent<SpeculativeRigidbody>();
            if (source == null || source.PixelColliders == null) return null;
            List<PixelCollider> colliders = new List<PixelCollider>();
            foreach (PixelCollider original in source.PixelColliders)
            {
                if (original.CollisionLayer != CollisionLayer.EnemyHitBox) continue;
                colliders.Add(new PixelCollider {
                    Enabled = original.Enabled,
                    CollisionLayer = original.CollisionLayer,
                    IsTrigger = original.IsTrigger,
                    ColliderGenerationMode = original.ColliderGenerationMode,
                    BagleUseFirstFrameOnly = original.BagleUseFirstFrameOnly,
                    SpecifyBagelFrame = original.SpecifyBagelFrame,
                    BagelColliderNumber = original.BagelColliderNumber,
                    ManualOffsetX = original.ManualOffsetX, ManualOffsetY = original.ManualOffsetY,
                    ManualWidth = original.ManualWidth, ManualHeight = original.ManualHeight,
                    ManualDiameter = original.ManualDiameter,
                    ManualLeftX = original.ManualLeftX, ManualLeftY = original.ManualLeftY,
                    ManualRightX = original.ManualRightX, ManualRightY = original.ManualRightY,
                    Sprite = sprite
                });
            }
            if (colliders.Count == 0) return null;
            SpeculativeRigidbody body = sprite.gameObject.AddComponent<SpeculativeRigidbody>();
            body.PixelColliders = colliders;
            body.TK2DSprite = sprite;
            body.healthHaver = actor.healthHaver;
            body.aiActor = actor;
            body.gameActor = actor;
            body.CollideWithTileMap = false;
            body.CollideWithOthers = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.SyncReplicaContactGateForBody(body);
            else body.AddCollisionLayerIgnoreOverride(ReplicaPlayerBodyIgnoreMask);
            body.CanPush = body.CanBePushed = body.CanCarry = body.CanBeCarried = false;
            body.UpdateCollidersOnRotation = source.UpdateCollidersOnRotation;
            body.UpdateCollidersOnScale = source.UpdateCollidersOnScale;
            return body;
        }

        private static int BodyPrefabIndex(BashelliskHeadController head, BashelliskSegment segment)
        {
            for (int i = 0; i < head.segmentPrefabs.Count; i++)
                if (segment.name == head.segmentPrefabs[i].name
                    || segment.name == head.segmentPrefabs[i].name + "(Clone)") return i;
            for (int i = 0; i < head.segmentPrefabs.Count; i++)
            {
                tk2dBaseSprite source = head.segmentPrefabs[i].GetComponent<tk2dBaseSprite>();
                if (source != null && segment.sprite != null && source.Collection == segment.sprite.Collection) return i;
            }
            return -1;
        }

        private void BroadcastBossParts()
        {
            if (IsClient || !hosting || !sessionStarted || !HasLiveBosses) return;
            foreach (KeyValuePair<int, EnemyState> pair in hostBossCandidates)
            {
                AIActor actor = pair.Value.actor;
                if (actor == null) continue;
                BashelliskHeadController head = actor.GetComponent<BashelliskHeadController>();
                if (head == null) continue;
                List<BashelliskSegment> parts = scratchBossParts;
                parts.Clear();
                foreach (BashelliskSegment segment in head.Body)
                    if (segment != null && segment != head && segment.sprite != null) parts.Add(segment);
                if (parts.Count > BossPartsWire.MaxParts) continue;
                byte[] packet = new byte[BossPartsWire.HeaderSize + parts.Count * BossPartsWire.RecordSize];
                ReplicaPartsWrite32(packet, 0, unchecked((uint)Magic));
                packet[4] = BossPartsWire.MsgBossParts;
                packet[6] = (byte)parts.Count;
                packet[7] = ProtocolRevision;
                if (++bossPartsSequence == 0) bossPartsSequence++;
                packet[8] = (byte)(bossPartsSequence & 0xff);
                packet[9] = (byte)((bossPartsSequence >> 8) & 0xff);
                packet[10] = (byte)((bossPartsSequence >> 16) & 0xff);
                packet[11] = (byte)((bossPartsSequence >> 24) & 0xff);
                ushort enemyId = (ushort)pair.Key;
                packet[12] = (byte)(enemyId & 0xff);
                packet[13] = (byte)((enemyId >> 8) & 0xff);
                bool valid = true;
                for (int i = 0; i < parts.Count; i++)
                {
                    BashelliskSegment segment = parts[i];
                    tk2dBaseSprite sprite = segment.sprite;
                    int prefab = BodyPrefabIndex(head, segment);
                    if (prefab < 0 || prefab > 255) { valid = false; break; }
                    int at = BossPartsWire.HeaderSize + i * BossPartsWire.RecordSize;
                    packet[at] = (byte)prefab;
                    packet[at + 1] = (byte)((sprite.renderer.enabled && sprite.gameObject.activeInHierarchy ? 1 : 0)
                        | (sprite.FlipX ? 2 : 0) | (sprite.FlipY ? 4 : 0) | (sprite.IsPerpendicular ? 8 : 0));
                    ushort sid = (ushort)sprite.spriteId;
                    packet[at + 2] = (byte)(sid & 0xff);
                    packet[at + 3] = (byte)((sid >> 8) & 0xff);
                    Vector2 offset = sprite.transform.position - actor.transform.position;
                    Vector3 scale = sprite.transform.lossyScale;
                    WriteSingleLittleEndian(packet, at + 4, offset.x);
                    WriteSingleLittleEndian(packet, at + 8, offset.y);
                    WriteSingleLittleEndian(packet, at + 12, sprite.transform.eulerAngles.z);
                    WriteSingleLittleEndian(packet, at + 16, scale.x);
                    WriteSingleLittleEndian(packet, at + 20, scale.y);
                    WriteSingleLittleEndian(packet, at + 24, sprite.HeightOffGround);
                    Color32 color = sprite.color;
                    packet[at + 28] = color.r; packet[at + 29] = color.g;
                    packet[at + 30] = color.b; packet[at + 31] = color.a;
                }
                if (valid) BroadcastWorldPacket(packet);
            }
        }

        private void HandleBossParts(byte[] packet)
        {
            if (!IsClient || !BossPartsWire.Valid(packet, ProtocolRevision)) return;
            int id = BitConverter.ToUInt16(packet, 12);
            if (IsEnemyTombstoned(id)) return;
            uint sequence = BitConverter.ToUInt32(packet, 8);
            ReplicaBodyFrame frame;
            if (!replicaBodyFrames.TryGetValue(id, out frame))
            {
                if (replicaBodyFrames.Count >= 32) return;
                replicaBodyFrames[id] = frame = new ReplicaBodyFrame();
            }
            if (frame.sequence != 0 && unchecked((int)(sequence - frame.sequence)) <= 0) return;
            if (frame.packet == null || frame.packet[6] != packet[6]
                || Time.unscaledTime - frame.receivedAt > 0.25f) frame.resetPose = true;
            frame.sequence = sequence;
            frame.packet = packet;
            frame.receivedAt = Time.unscaledTime;
        }

        private void TickReplicaBodyParts()
        {
            if (!IsClient) return;
            List<int> expired = null;
            foreach (KeyValuePair<int, ReplicaBodyFrame> pair in replicaBodyFrames)
            {
                ReplicaBodyFrame frame = pair.Value;
                EnemyState state;
                if (IsEnemyTombstoned(pair.Key) || !enemyStates.TryGetValue(pair.Key, out state) || state.actor == null)
                {
                    // A body packet may precede its head definition, but it must
                    // not leave detached sprites or occupy pending slots forever.
                    foreach (ReplicaBodyPart part in frame.parts) DestroyBodySprite(part);
                    frame.parts.Clear();
                    if (IsEnemyTombstoned(pair.Key) || Time.unscaledTime - frame.receivedAt > 10f)
                    {
                        if (expired == null) expired = new List<int>();
                        expired.Add(pair.Key);
                    }
                    continue;
                }
                AIActor actor = state.actor;
                if (!object.ReferenceEquals(frame.actor, null) && !object.ReferenceEquals(frame.actor, actor))
                {
                    foreach (ReplicaBodyPart old in frame.parts) DestroyBodySprite(old);
                    if (expired == null) expired = new List<int>();
                    expired.Add(pair.Key);
                    continue;
                }
                frame.actor = actor;
                BashelliskHeadController head = actor.GetComponent<BashelliskHeadController>();
                if (head == null) continue;
                byte[] packet = frame.packet;
                float now = Time.unscaledTime;
                float elapsed = frame.renderedAt < 0f ? 0f : Mathf.Max(0f, now - frame.renderedAt);
                bool resetPose = frame.resetPose || frame.renderedAt < 0f || elapsed > 0.25f
                    || (actor.transform.position - frame.renderedHead).sqrMagnitude > 64f;
                float blend = 1f - Mathf.Exp(-16f * elapsed);
                while (frame.parts.Count > packet[6])
                {
                    int last = frame.parts.Count - 1;
                    DestroyBodySprite(frame.parts[last]);
                    frame.parts.RemoveAt(last);
                }
                for (int i = 0; i < packet[6]; i++)
                {
                    int at = BossPartsWire.HeaderSize + i * BossPartsWire.RecordSize;
                    byte prefab = packet[at];
                    if (prefab >= head.segmentPrefabs.Count) continue;
                    while (frame.parts.Count <= i) frame.parts.Add(new ReplicaBodyPart());
                    ReplicaBodyPart part = frame.parts[i];
                    bool created = part.sprite == null || part.prefab != prefab;
                    if (created)
                    {
                        DestroyBodySprite(part);
                        tk2dBaseSprite source = head.segmentPrefabs[prefab].GetComponent<tk2dBaseSprite>();
                        if (source == null) continue;
                        part.sprite = CreateRocketSprite(source, "EtgmBossPart_" + pair.Key + "_" + i);
                        part.body = CreateReplicaBodyHitbox(head.segmentPrefabs[prefab].gameObject, part.sprite, actor);
                        part.prefab = prefab;
                        // #318 jammed-replica-body-parts：这些节段就是 Bashellisk 的**原生身体精灵**
                        // （0xAC 只发头部根精灵，节段由本模块按 prefab 建视图）。原生
                        // `AIActor.UpdateBlackPhantomShaders` 会把每一具 `healthHaver.bodySprites` 都换成
                        // `Brave/LitCutoutUberPhantom` 并置 `_ApplyFade=0`，节段属于这一群；客机此前
                        // 只给根精灵换了材质，节段保持原色，于是黑化 Boss 的复制体部件仍是彩色。
                        // 只做同一件事：按本端 actor 的 `IsBlackPhantom` 决定，材质参数取本端
                        // `BlackPhantomProperties`，不写任何控制器状态、不改任何通道语义。
                    }
                    ApplyReplicaPartJammed(part, actor);
                    tk2dSprite sprite = part.sprite;
                    int spriteId = BitConverter.ToUInt16(packet, at + 2);
                    bool flipX = (packet[at + 1] & 2) != 0;
                    bool flipY = (packet[at + 1] & 4) != 0;
                    bool perpendicular = (packet[at + 1] & 8) != 0;
                    bool shapeChanged = sprite.FlipX != flipX || sprite.FlipY != flipY
                        || sprite.IsPerpendicular != perpendicular;
                    if (spriteId < sprite.Collection.spriteDefinitions.Length && sprite.spriteId != spriteId)
                    {
                        sprite.SetSprite(spriteId);
                        shapeChanged = true;
                    }
                    Vector3 previousScale = sprite.transform.localScale;
                    float previousAngle = part.angle;
                    ApplyReplicaBodyPose(part, actor.transform.position, packet, at, blend, resetPose);
                    shapeChanged |= previousAngle != part.angle
                        || (previousScale - sprite.transform.localScale).sqrMagnitude > 0f;
                    sprite.FlipX = flipX;
                    sprite.FlipY = flipY;
                    part.mesh.Apply(sprite, perpendicular);
                    sprite.color = new Color32(packet[at + 28], packet[at + 29], packet[at + 30], packet[at + 31]);
                    sprite.renderer.enabled = (packet[at + 1] & 1) != 0 && actor.gameObject.activeInHierarchy;
                    sprite.UpdateZDepth();
                    if (part.body != null)
                    {
                        bool collides = state.hittable && sprite.renderer.enabled
                            && actor.healthHaver != null && !actor.healthHaver.IsDead;
                        bool collisionChanged = part.body.CollideWithOthers != collides;
                        part.body.CollideWithOthers = collides;
                        part.body.Velocity = Vector2.zero;
                        Vector2 position = sprite.transform.position;
                        if (!part.collisionPrimed || collisionChanged || shapeChanged
                            || (position - part.bodyPosition).sqrMagnitude >= 0.0009765625f)
                        {
                            part.body.Reinitialize();
                            part.bodyPosition = position;
                            part.collisionPrimed = true;
                        }
                    }
                }
                frame.resetPose = false;
                frame.renderedAt = now;
                frame.renderedHead = actor.transform.position;
            }
            if (expired != null)
                foreach (int id in expired) replicaBodyFrames.Remove(id);
        }

        private static void ApplyReplicaBodyPose(ReplicaBodyPart part, Vector3 headPosition,
            byte[] packet, int at, float blend, bool reset)
        {
            Vector2 offset = new Vector2(BitConverter.ToSingle(packet, at + 4), BitConverter.ToSingle(packet, at + 8));
            float angle = BitConverter.ToSingle(packet, at + 12);
            Vector3 scale = new Vector3(BitConverter.ToSingle(packet, at + 16),
                BitConverter.ToSingle(packet, at + 20), 1f);
            float height = BitConverter.ToSingle(packet, at + 24);
            if (!part.posePrimed || reset || (part.offset - offset).sqrMagnitude > 64f)
            {
                part.offset = offset;
                part.angle = angle;
                part.posePrimed = true;
            }
            else
            {
                // Filter only the head-relative pose. Filtering world position
                // would apply the head's presentation lag a second time.
                part.offset = Vector2.Lerp(part.offset, offset, blend);
                part.angle = Mathf.LerpAngle(part.angle, angle, blend);
            }
            part.sprite.transform.position = headPosition + (Vector3)part.offset;
            part.sprite.transform.rotation = Quaternion.Euler(0f, 0f, part.angle);
            part.sprite.transform.localScale = scale;
            part.sprite.HeightOffGround = height;
        }

        // #318 jammed-replica-body-parts：节段视图的黑化材质。
        // 与 `AIActor.UpdateBlackPhantomShaders` 对 `bodySprites` 的每个非根精灵做同一件事：
        // 换 `Brave/LitCutoutUberPhantom`、写入本端 `BlackPhantomProperties`、`_ApplyFade=0`。
        // 只用本端 actor 自己的黑化事实与参数；不写控制器私有状态，不改任何通道。
        private static void ApplyReplicaPartJammed(ReplicaBodyPart part, AIActor actor)
        {
            if (part == null || part.sprite == null || part.sprite.renderer == null) return;
            tk2dBaseSprite sprite = part.sprite;
            bool jammed = actor != null && actor.IsBlackPhantom;
            if (part.ownedMaterial == null)
            {
                Material source = sprite.renderer.sharedMaterial;
                if (source == null || source.shader == null) return;
                part.phantomRestore = source.shader;
                part.ownedMaterial = new Material(source);
                sprite.renderer.sharedMaterial = part.ownedMaterial;
            }
            Material material = part.ownedMaterial;
            Shader desired = null;
            if (jammed)
            {
                desired = actor.OverrideBlackPhantomShader != null ? actor.OverrideBlackPhantomShader
                    : ShaderCache.Acquire("Brave/LitCutoutUberPhantom");
                // 与 BossChildren 同一条边界：拿不到 shader 或参数时不假装黑化。
                if (desired == null) jammed = false;
                else if (actor.OverrideBlackPhantomShader == null && actor.BlackPhantomProperties == null) jammed = false;
            }
            sprite.usesOverrideMaterial = true;
            if (!jammed)
            {
                if (material.shader != part.phantomRestore) material.shader = part.phantomRestore;
                return;
            }
            if (material.shader != desired) material.shader = desired;
            if (actor.OverrideBlackPhantomShader != null) return;
            if (material.HasProperty("_PhantomGradientScale"))
                material.SetFloat("_PhantomGradientScale", actor.BlackPhantomProperties.GradientScale);
            if (material.HasProperty("_PhantomContrastPower"))
                material.SetFloat("_PhantomContrastPower", actor.BlackPhantomProperties.ContrastPower);
            if (material.HasProperty("_ApplyFade")) material.SetFloat("_ApplyFade", 0f);
        }

        private static void DestroyBodySprite(ReplicaBodyPart part)
        {
            if (part.body != null)
            {
                part.body.CollideWithOthers = false;
                part.body.enabled = false;
                if (PhysicsEngine.HasInstance) PhysicsEngine.Instance.Deregister(part.body);
            }
            if (part.sprite != null) UnityEngine.Object.Destroy(part.sprite.gameObject);
            if (part.ownedMaterial != null) UnityEngine.Object.Destroy(part.ownedMaterial);
            part.ownedMaterial = null;
            part.body = null;
            part.sprite = null;
            // 视图销毁后原 shader 的出处也没了：换 prefab 重建时必须重新从新精灵捕获，
            // 否则解除黑化会把**上一个** prefab 的原始 shader 回填到新精灵上。
            part.phantomRestore = null;
            part.posePrimed = false;
            part.collisionPrimed = false;
        }

        private void DropReplicaBodyPartsFor(AIActor actor)
        {
            if (actor == null) return;
            foreach (KeyValuePair<int, EnemyState> pair in enemyStates)
                if (pair.Value.actor == actor)
                {
                    DropReplicaBodyParts(pair.Key);
                    break;
                }
        }

        private void DropReplicaBodyParts(int id)
        {
            ReplicaBodyFrame frame;
            if (replicaBodyFrames.TryGetValue(id, out frame))
                foreach (ReplicaBodyPart part in frame.parts) DestroyBodySprite(part);
            replicaBodyFrames.Remove(id);
        }

        private void DropAllReplicaBodyParts()
        {
            foreach (ReplicaBodyFrame frame in replicaBodyFrames.Values)
                foreach (ReplicaBodyPart part in frame.parts) DestroyBodySprite(part);
            replicaBodyFrames.Clear();
            bossPartsSequence = 0;
            bossReplicaPartCadence.Reset();
        }

        // Keep the original diagnostic fields on the plugin: the Twins receipt reads
        // the counters by name. Replay objects are per plugin and per enemy ID.
        private static readonly System.Reflection.FieldInfo BroEnrageActiveField = HarmonyLib.AccessTools.Field(
            typeof(BroController), "m_isEnraged");
        private static readonly System.Reflection.FieldInfo BroOverheadInstanceField = HarmonyLib.AccessTools.Field(
            typeof(BroController), "m_overheadVfxInstance");
        private static readonly System.Reflection.FieldInfo BroOverheadTimerField = HarmonyLib.AccessTools.Field(
            typeof(BroController), "m_overheadVfxTimer");

        private readonly Dictionary<int, BroEnrageVisualReplay.ActorState> bossActorVisuals =
            new Dictionary<int, BroEnrageVisualReplay.ActorState>();
        private long bossActorVisualSent, bossActorVisualReceived;
        internal long bossActorVisualBodySpawned, bossActorVisualOverheadSpawned, bossActorVisualDropped;

        private void TickBossActorVisuals(float dt)
        {
            if (IsClient) { TickClientBossActorVisuals(); return; }
            if (!HasLiveBosses) return;
            foreach (KeyValuePair<int, EnemyState> pair in hostBossCandidates)
            {
                AIActor actor = pair.Value == null ? null : pair.Value.actor;
                if (actor == null) continue;
                BroEnrageVisualReplay.ActorState state = BroEnrageVisualReplay.GetOrCreate(bossActorVisuals, pair.Key);
                byte[] packet = BroEnrageVisualReplay.Capture(state, pair.Key, actor, ProtocolRevision);
                if (packet == null) continue;
                bool active = state.active;
                if (BroadcastWorldPacket(packet)) bossActorVisualSent++;
                if (active) LogBoth("BOSS-ACTOR-VISUAL tx id=" + pair.Key + " seq=" + state.sequence
                    + " sent=" + bossActorVisualSent);
            }
        }

        private void HandleBossActorVisual(byte[] data)
        {
            if (!IsClient || !BossActorVisualWire.Valid(data, ProtocolRevision)) return;
            int id = BossActorVisualWire.ReadId(data);
            if (IsEnemyTombstoned(id)) return;
            uint sequence = BossActorVisualWire.ReadSequence(data);
            BroEnrageVisualReplay.ActorState state = BroEnrageVisualReplay.GetOrCreate(bossActorVisuals, id);
            if (!BroEnrageVisualReplay.Accept(state, sequence, data)) return;
            bossActorVisualReceived++;
            if (state.active) LogBoth("BOSS-ACTOR-VISUAL rx id=" + id + " seq=" + sequence
                + " received=" + bossActorVisualReceived);
            if (!state.active) BroEnrageVisualReplay.DropObjects(state);
        }

        private void TickClientBossActorVisuals()
        {
            List<int> stale = null;
            foreach (KeyValuePair<int, BroEnrageVisualReplay.ActorState> pair in bossActorVisuals)
            {
                int id = pair.Key;
                BroEnrageVisualReplay.ActorState state = pair.Value;
                bool updateOverhead = BroEnrageVisualReplay.AdvanceFace(state);
                EnemyState enemy;
                if (!state.active || !enemyStates.TryGetValue(id, out enemy)
                    || enemy == null || enemy.actor == null)
                {
                    if (BroEnrageVisualReplay.ReleaseMissingOrInactive(state) && !enemyStates.ContainsKey(id))
                    {
                        if (stale == null) stale = new List<int>();
                        stale.Add(id);
                    }
                    continue;
                }
                BroEnrageVisualReplay.Apply(state, id, enemy.actor, updateOverhead, this,
                    ref bossActorVisualBodySpawned, ref bossActorVisualOverheadSpawned);
            }
            if (stale != null) for (int i = 0; i < stale.Count; i++) bossActorVisuals.Remove(stale[i]);
        }

        private void DropBossActorVisual(int id)
        {
            BroEnrageVisualReplay.Drop(bossActorVisuals, id, ref bossActorVisualDropped);
        }

        private void ClearBossActorVisuals()
        {
            BroEnrageVisualReplay.Clear(bossActorVisuals);
        }
    }
}
