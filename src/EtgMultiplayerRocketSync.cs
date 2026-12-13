using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgRocketState = 0x71;
        private const byte MsgRocketEnd = 0x72;
        private const byte MsgRocketAck = 0x73;
        private const int RocketHeaderSize = 80;
        private static readonly FieldInfo RocketNativeState = AccessTools.Field(typeof(SkyRocket), "m_state");
        private static readonly FieldInfo RocketNativeTimer = AccessTools.Field(typeof(SkyRocket), "m_timer");
        private static readonly FieldInfo RocketNativeTarget = AccessTools.Field(typeof(SkyRocket), "m_targetLandPosition");
        private static readonly FieldInfo RocketNativeMarker = AccessTools.Field(typeof(SkyRocket), "m_landingTarget");

        private sealed class RocketFrame
        {
            public int id;
            public uint sequence;
            public byte phase;
            public byte flags;
            public Vector3 position;
            public float rotation;
            public Vector2 scale = Vector2.one;
            public int sprite;
            public Vector2 target;
            public int markerSprite;
            public float radius;
            public float damage;
            public float delay;
            public float height;
            public float markerHeight;
            public string template;
            public string ownerGuid;
        }

        private sealed class HostRocket
        {
            public SkyRocket rocket;
            public SkyRocket template;
            public RocketFrame frame;
        }

        private sealed class RocketVisual
        {
            public RocketFrame frame;
            public SkyRocket template;
            public tk2dSprite body;
            public tk2dSprite marker;
            public Vector3 markerLocalOffset;
            public bool markerOffsetCached;
            public float receivedAt;
        }

        private sealed class RocketEnd
        {
            public RocketFrame frame;
            public byte[] packet;
            public float nextSend;
            public readonly HashSet<Guid> acknowledged = new HashSet<Guid>();
        }

        private struct RocketTemplateKey : IEquatable<RocketTemplateKey>
        {
            public string Owner, Template;
            public bool Equals(RocketTemplateKey other) { return Owner == other.Owner && Template == other.Template; }
            public override bool Equals(object value) { return value is RocketTemplateKey && Equals((RocketTemplateKey)value); }
            public override int GetHashCode()
            {
                return unchecked((Owner == null ? 0 : Owner.GetHashCode()) * 397 ^ (Template == null ? 0 : Template.GetHashCode()));
            }
        }

        private readonly Dictionary<int, HostRocket> hostRockets = new Dictionary<int, HostRocket>();
        private readonly Dictionary<int, RocketVisual> rocketVisuals = new Dictionary<int, RocketVisual>();
        private readonly Dictionary<int, RocketEnd> rocketEnds = new Dictionary<int, RocketEnd>();
        private readonly List<KeyValuePair<int, HostRocket>> hostRocketTick = new List<KeyValuePair<int, HostRocket>>();
        private readonly List<KeyValuePair<int, RocketVisual>> rocketVisualTick = new List<KeyValuePair<int, RocketVisual>>();
        private readonly List<KeyValuePair<int, RocketEnd>> rocketEndTick = new List<KeyValuePair<int, RocketEnd>>();
        private readonly HashSet<int> completedRocketIds = new HashSet<int>();
        private readonly SceneAssetCache<RocketTemplateKey, SkyRocket> rocketTemplates = new SceneAssetCache<RocketTemplateKey, SkyRocket>();
        private int nextRocketId = 1;
        private float rocketSendTimer;
        private long rocketLandingsApplied;

        private void InstallRocketSyncHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(typeof(SpawnManager).GetMethod("SpawnProjectile",
                new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(bool) }),
                postfix: new HarmonyMethod(hooks.GetMethod("NetworkRocketSpawnPostfix")));
            harmony.Patch(typeof(SkyRocket).GetMethod("Update"),
                postfix: new HarmonyMethod(hooks.GetMethod("NetworkRocketUpdatePostfix")));
            harmony.Patch(typeof(SkyRocket).GetMethod("DieInAir"),
                postfix: new HarmonyMethod(hooks.GetMethod("NetworkRocketDiePostfix")));
        }

        public static void NetworkRocketSpawnPostfix(GameObject prefab, GameObject __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || !plugin.hosting
                || prefab == null || __result == null) return;
            SkyRocket template = prefab.GetComponent<SkyRocket>();
            SkyRocket rocket = __result.GetComponent<SkyRocket>();
            if (template == null || rocket == null || plugin.hostRockets.Count >= 256) return;
            HostRocket entry = new HostRocket();
            entry.rocket = rocket;
            entry.template = template;
            entry.frame = new RocketFrame();
            entry.frame.id = plugin.nextRocketId++;
            entry.frame.template = prefab.name;
            entry.frame.ownerGuid = "";
            float nearest = float.MaxValue;
            foreach (EnemyState state in plugin.enemyStates.Values)
            {
                if (state.actor == null || state.actor.healthHaver == null || state.actor.healthHaver.IsDead) continue;
                float distance = (state.actor.transform.position - __result.transform.position).sqrMagnitude;
                if (distance < nearest) { nearest = distance; entry.frame.ownerGuid = state.guid; }
            }
            plugin.hostRockets[rocket.GetInstanceID()] = entry;
        }

        public static void NetworkRocketUpdatePostfix(SkyRocket __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || plugin.IsClient) return;
            if ((SkyRocket.SkyRocketState)RocketNativeState.GetValue(__instance) == SkyRocket.SkyRocketState.Descend
                && (float)RocketNativeTimer.GetValue(__instance) <= 0f)
                plugin.CompleteHostRocket(__instance, true);
        }

        public static void NetworkRocketDiePostfix(SkyRocket __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || plugin.IsClient) return;
            if ((SkyRocket.SkyRocketState)RocketNativeState.GetValue(__instance) != SkyRocket.SkyRocketState.Descend
                || (float)RocketNativeTimer.GetValue(__instance) >= 0.5f)
                plugin.CompleteHostRocket(__instance, false);
        }

        private static void ObserveRocketFrame(HostRocket entry)
        {
            SkyRocket rocket = entry.rocket;
            if (rocket == null || rocket.sprite == null) return;
            RocketFrame frame = entry.frame;
            tk2dBaseSprite body = rocket.sprite;
            frame.sequence++;
            frame.phase = (byte)(SkyRocket.SkyRocketState)RocketNativeState.GetValue(rocket);
            frame.position = body.transform.position;
            frame.rotation = body.transform.eulerAngles.z;
            frame.scale = body.transform.lossyScale;
            frame.sprite = body.spriteId;
            frame.height = body.HeightOffGround;
            frame.target = (Vector3)RocketNativeTarget.GetValue(rocket);
            frame.flags = (byte)((rocket.DoExplosion ? 4 : 0) | (body.FlipX ? 8 : 0) | (body.FlipY ? 16 : 0));
            GameObject marker = (GameObject)RocketNativeMarker.GetValue(rocket);
            tk2dSprite markerSprite = marker == null ? null : marker.GetComponentInChildren<tk2dSprite>();
            if (markerSprite != null && marker.activeInHierarchy && markerSprite.renderer.enabled)
            {
                frame.flags |= 1;
                frame.markerSprite = markerSprite.spriteId;
                frame.markerHeight = markerSprite.HeightOffGround;
            }
            ExplosionData data = rocket.ExplosionData;
            if (data != null && data.useDefaultExplosion) data = GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData;
            if (data != null)
            {
                frame.radius = data.GetDefinedDamageRadius();
                frame.damage = data.doDamage ? data.damageToPlayer : 0f;
                frame.delay = Mathf.Max(0f, data.explosionDelay);
            }
        }

        private void CompleteHostRocket(SkyRocket rocket, bool landed)
        {
            HostRocket entry;
            if (!hostRockets.TryGetValue(rocket.GetInstanceID(), out entry)) return;
            ObserveRocketFrame(entry);
            if (landed) entry.frame.flags |= 2;
            QueueRocketEnd(entry.frame);
            hostRockets.Remove(rocket.GetInstanceID());
        }

        private void QueueRocketEnd(RocketFrame frame)
        {
            if (rocketEnds.ContainsKey(frame.id)) return;
            RocketEnd end = new RocketEnd();
            end.frame = frame;
            end.packet = BuildRocketPacket(MsgRocketEnd, frame);
            rocketEnds[frame.id] = end;
            BroadcastWorldPacket(end.packet);
        }

        private static byte[] BuildRocketPacket(byte type, RocketFrame frame)
        {
            byte[] name = Encoding.UTF8.GetBytes(frame.template ?? "");
            byte[] guid = Encoding.ASCII.GetBytes(frame.ownerGuid ?? "");
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(Magic);
                writer.Write(type);
                writer.Write(frame.phase);
                writer.Write(frame.flags);
                writer.Write(ProtocolRevision);
                writer.Write(frame.id);
                writer.Write(frame.sequence);
                writer.Write(frame.position.x); writer.Write(frame.position.y); writer.Write(frame.position.z);
                writer.Write(frame.rotation);
                writer.Write(frame.scale.x); writer.Write(frame.scale.y);
                writer.Write(frame.sprite);
                writer.Write(frame.target.x); writer.Write(frame.target.y);
                writer.Write(frame.markerSprite);
                writer.Write(frame.radius); writer.Write(frame.damage); writer.Write(frame.delay);
                writer.Write((ushort)name.Length); writer.Write((ushort)guid.Length);
                writer.Write(frame.height); writer.Write(frame.markerHeight);
                writer.Write(name); writer.Write(guid);
                return stream.ToArray();
            }
        }

        private static bool IsCompleteRocketPacket(byte[] packet)
        {
            return IsCompleteRocketPacketSlice(new PacketSlice(packet));
        }

        private static bool IsCompleteRocketPacketSlice(PacketSlice packet)
        {
            return packet.Length >= RocketHeaderSize && packet[7] == ProtocolRevision
                && packet.ReadUInt16(68) > 0 && packet.ReadUInt16(68) <= 96
                && (packet.ReadUInt16(70) == 0 || packet.ReadUInt16(70) == 32)
                && packet.Length == RocketHeaderSize + packet.ReadUInt16(68) + packet.ReadUInt16(70);
        }

        private static RocketFrame ReadRocketPacket(byte[] packet)
        {
            if (!IsCompleteRocketPacket(packet) || packet[5] > 2 || (packet[6] & ~31) != 0) return null;
            RocketFrame frame = new RocketFrame();
            frame.phase = packet[5]; frame.flags = packet[6];
            frame.id = BitConverter.ToInt32(packet, 8);
            frame.sequence = BitConverter.ToUInt32(packet, 12);
            for (int offset = 16; offset <= 36; offset += 4)
                if (!IsFinite(BitConverter.ToSingle(packet, offset))) return null;
            foreach (int offset in new int[] { 44, 48, 56, 60, 64, 72, 76 })
                if (!IsFinite(BitConverter.ToSingle(packet, offset))) return null;
            frame.position = new Vector3(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20),
                BitConverter.ToSingle(packet, 24));
            frame.rotation = BitConverter.ToSingle(packet, 28);
            frame.scale = new Vector2(BitConverter.ToSingle(packet, 32), BitConverter.ToSingle(packet, 36));
            frame.sprite = BitConverter.ToInt32(packet, 40);
            frame.target = new Vector2(BitConverter.ToSingle(packet, 44), BitConverter.ToSingle(packet, 48));
            frame.markerSprite = BitConverter.ToInt32(packet, 52);
            frame.radius = BitConverter.ToSingle(packet, 56);
            frame.damage = BitConverter.ToSingle(packet, 60);
            frame.delay = BitConverter.ToSingle(packet, 64);
            frame.height = BitConverter.ToSingle(packet, 72);
            frame.markerHeight = BitConverter.ToSingle(packet, 76);
            if (frame.id <= 0 || frame.sequence == 0 || frame.sprite < 0 || frame.markerSprite < 0
                || frame.radius < 0f || frame.radius > 100f || frame.damage < 0f || frame.damage > 10f
                || frame.delay < 0f || frame.delay > 10f || Mathf.Abs(frame.scale.x) > 100f
                || Mathf.Abs(frame.scale.y) > 100f) return null;
            try
            {
                int nameLength = BitConverter.ToUInt16(packet, 68);
                frame.template = new UTF8Encoding(false, true).GetString(packet, RocketHeaderSize, nameLength);
                frame.ownerGuid = Encoding.ASCII.GetString(packet, RocketHeaderSize + nameLength,
                    BitConverter.ToUInt16(packet, 70));
            }
            catch (ArgumentException) { return null; }
            return frame;
        }

        private SkyRocket ResolveRocketTemplate(RocketFrame frame)
        {
            RocketTemplateKey key = new RocketTemplateKey { Owner = frame.ownerGuid, Template = frame.template };
            float now = Time.unscaledTime;
            SkyRocket cached;
            if (rocketTemplates.TryGet(key, now, out cached)) return cached;
            if (!string.IsNullOrEmpty(frame.ownerGuid)) ResolveEnemyResourcePrefab(frame.ownerGuid);
            foreach (SkyRocket candidate in Resources.FindObjectsOfTypeAll<SkyRocket>())
                if (candidate != null && !candidate.gameObject.scene.IsValid() && candidate.name == frame.template)
                {
                    rocketTemplates.Record(key, candidate, now);
                    return candidate;
                }
            rocketTemplates.Record(key, null, now);
            return null;
        }

        private void HandleRocketState(byte[] packet)
        {
            RocketFrame frame = ReadRocketPacket(packet);
            if (frame == null || completedRocketIds.Contains(frame.id) || rocketEnds.ContainsKey(frame.id)) return;
            RocketVisual visual;
            if (rocketVisuals.TryGetValue(frame.id, out visual))
            {
                if (unchecked((int)(frame.sequence - visual.frame.sequence)) <= 0
                    || frame.template != visual.frame.template || frame.ownerGuid != visual.frame.ownerGuid) return;
            }
            else
            {
                if (rocketVisuals.Count >= 256) return;
                visual = new RocketVisual();
                rocketVisuals[frame.id] = visual;
            }
            visual.frame = frame;
            visual.receivedAt = Time.unscaledTime;
        }

        private void HandleRocketEnd(byte[] packet)
        {
            RocketFrame frame = ReadRocketPacket(packet);
            if (frame == null) return;
            if (completedRocketIds.Contains(frame.id))
            {
                SendWorldPacket(BuildPickupControl(MsgRocketAck, frame.id), manualPeer);
                return;
            }
            if (rocketEnds.ContainsKey(frame.id) || rocketEnds.Count >= 1024) return;
            DestroyRocketVisual(frame.id);
            RocketEnd end = new RocketEnd();
            end.frame = frame;
            rocketEnds[frame.id] = end;
        }

        private void HandleRocketAck(byte[] packet, PeerHandle source)
        {
            Peer peer;
            RocketEnd end;
            if (peers.TryGetValue(source, out peer)
                && rocketEnds.TryGetValue(BitConverter.ToInt32(packet, 8), out end))
                end.acknowledged.Add(peer.participantId);
        }

        private void TickRocketSync(float dt)
        {
            if (!sessionStarted || !CanCreateEnemyDummies()) return;
            try { TickActiveRocketSync(dt); }
            finally
            {
                hostRocketTick.Clear();
                rocketVisualTick.Clear();
                rocketEndTick.Clear();
            }
        }

        private void TickActiveRocketSync(float dt)
        {
            rocketSendTimer -= dt;
            if (!IsClient)
            {
                if (rocketSendTimer <= 0f)
                {
                    rocketSendTimer = 0.05f;
                    foreach (KeyValuePair<int, HostRocket> pair in hostRockets) hostRocketTick.Add(pair);
                    foreach (KeyValuePair<int, HostRocket> pair in hostRocketTick)
                    {
                        HostRocket entry = pair.Value;
                        if (entry.rocket == null)
                        {
                            entry.frame.sequence++;
                            QueueRocketEnd(entry.frame);
                            hostRockets.Remove(pair.Key);
                        }
                        else if (entry.rocket.sprite != null)
                        {
                            ObserveRocketFrame(entry);
                            BroadcastWorldPacket(BuildRocketPacket(MsgRocketState, entry.frame));
                        }
                    }
                }
                if (rocketEnds.Count == 0) return;
                foreach (KeyValuePair<int, RocketEnd> pair in rocketEnds) rocketEndTick.Add(pair);
                foreach (KeyValuePair<int, RocketEnd> pair in rocketEndTick)
                {
                    RocketEnd end = pair.Value;
                    if (Time.unscaledTime < end.nextSend) continue;
                    end.nextSend = Time.unscaledTime + 0.25f;
                    bool complete = true;
                    foreach (Peer peer in peers.Values)
                        if (peer.assignedSlot > 0 && peer.lastRx < PeerTimeout && !end.acknowledged.Contains(peer.participantId))
                        {
                            SendWorldPacket(end.packet, peer.handle);
                            complete = false;
                        }
                    if (complete) rocketEnds.Remove(pair.Key);
                }
                return;
            }
            foreach (KeyValuePair<int, RocketVisual> pair in rocketVisuals) rocketVisualTick.Add(pair);
            foreach (KeyValuePair<int, RocketVisual> pair in rocketVisualTick)
            {
                RocketVisual visual = pair.Value;
                if (Time.unscaledTime - visual.receivedAt > 2f) { DestroyRocketVisual(pair.Key); continue; }
                if (visual.template == null) visual.template = ResolveRocketTemplate(visual.frame);
                if (visual.template != null) DrawRocketVisual(visual, dt);
            }
            if (rocketEnds.Count == 0) return;
            foreach (KeyValuePair<int, RocketEnd> pair in rocketEnds) rocketEndTick.Add(pair);
            foreach (KeyValuePair<int, RocketEnd> pair in rocketEndTick)
            {
                RocketEnd end = pair.Value;
                if (Time.unscaledTime < end.nextSend) continue;
                end.nextSend = Time.unscaledTime + 0.25f;
                SkyRocket template = (end.frame.flags & 2) != 0 ? ResolveRocketTemplate(end.frame) : null;
                if ((end.frame.flags & 2) != 0 && template == null) continue;
                completedRocketIds.Add(pair.Key);
                rocketEnds.Remove(pair.Key);
                if (template != null) ApplyRocketLanding(end.frame, template);
                SendWorldPacket(BuildPickupControl(MsgRocketAck, pair.Key), manualPeer);
            }
        }

        private const int TeammateShotVisualPoolCapacity = 256;
        private readonly Stack<tk2dSprite> teammateShotVisualPool = new Stack<tk2dSprite>();

        private static void ConfigureRocketSprite(tk2dSprite sprite, tk2dBaseSprite source)
        {
            sprite.IsPerpendicular = source.IsPerpendicular;
            sprite.independentOrientation = source.independentOrientation;
            sprite.ignoresTiltworldDepth = source.ignoresTiltworldDepth;
            sprite.depthUsesTrimmedBounds = source.depthUsesTrimmedBounds;
            sprite.AdditionalFlatForwardPercentage = source.AdditionalFlatForwardPercentage;
            sprite.AdditionalPerpForwardPercentage = source.AdditionalPerpForwardPercentage;
            sprite.HeightOffGround = source.HeightOffGround;
            sprite.color = source.color;
            sprite.renderer.sortingLayerID = source.renderer.sortingLayerID;
            sprite.renderer.sortingOrder = source.renderer.sortingOrder;
            if (source.usesOverrideMaterial)
            {
                bool temporaryOverride;
                Material baseline = ScopedPresentationTint.BaselineForCopy(source.renderer, out temporaryOverride);
                sprite.usesOverrideMaterial = !temporaryOverride;
                sprite.renderer.sharedMaterial = baseline;
            }
        }

        private static tk2dSprite CreateRocketSprite(tk2dBaseSprite source, string name)
        {
            if (source == null) return null;
            GameObject go = new GameObject(name);
            go.layer = source.gameObject.layer;
            tk2dSprite sprite = tk2dSprite.AddComponent(go, source.Collection, source.spriteId);
            ConfigureRocketSprite(sprite, source);
            return sprite;
        }

        private tk2dSprite AcquireTeammateShotVisual(tk2dBaseSprite source, string name)
        {
            if (source == null) return null;
            UnityEngine.SceneManagement.Scene activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            while (teammateShotVisualPool.Count > 0)
            {
                tk2dSprite pooled = teammateShotVisualPool.Pop();
                if (pooled == null || pooled.gameObject == null || pooled.renderer == null
                    || pooled.GetComponent<MeshFilter>() == null
                    || pooled.gameObject.scene != activeScene)
                {
                    if (pooled != null && pooled.gameObject != null)
                        EnqueueDeferredShotDestroy(pooled.gameObject);
                    continue;
                }
                GameObject go = pooled.gameObject;
                go.name = name;
                go.layer = source.gameObject.layer;
                bool hadOverride = pooled.usesOverrideMaterial;
                pooled.usesOverrideMaterial = false;
                pooled.FlipX = false;
                pooled.FlipY = false;
                pooled.scale = Vector3.one;
                go.transform.localScale = Vector3.one;
                pooled.SetSprite(source.Collection, source.spriteId);
                if (hadOverride && !source.usesOverrideMaterial) pooled.ForceBuild();
                ConfigureRocketSprite(pooled, source);
                if (pooled.renderer != null) pooled.renderer.enabled = true;
                go.SetActive(true);
                return pooled;
            }
            return CreateRocketSprite(source, name);
        }

        private const int NeutralShotVisualPoolCapacity = 128;
        private readonly Stack<tk2dSprite> neutralShotVisualPool = new Stack<tk2dSprite>();

        private tk2dSprite AcquireNeutralTeammateShotVisual(string name)
        {
            UnityEngine.SceneManagement.Scene activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            while (neutralShotVisualPool.Count > 0)
            {
                tk2dSprite pooled = neutralShotVisualPool.Pop();
                if (pooled == null || pooled.gameObject == null || pooled.renderer == null
                    || pooled.GetComponent<MeshFilter>() == null
                    || pooled.gameObject.scene != activeScene)
                {
                    if (pooled != null && pooled.gameObject != null)
                        EnqueueDeferredShotDestroy(pooled.gameObject);
                    continue;
                }
                GameObject go = pooled.gameObject;
                go.name = name;
                go.transform.position = Vector3.zero;
                go.transform.rotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;
                pooled.renderer.enabled = true;
                go.SetActive(true);
                return pooled;
            }
            return CompatShotShell.CreateNeutral(name);
        }

        private void ReleaseTeammateShotVisual(PlayerShot shot)
        {
            if (shot == null) return;
            if (shot.afterImage != null) shot.afterImage.Stop();
            shot.afterImage = null;
            tk2dSprite visual = shot.visual;
            shot.visual = null;
            if (visual == null) return;
            if (shot.neutralVisual)
            {
                if (visual.gameObject != null && neutralShotVisualPool.Count < NeutralShotVisualPoolCapacity)
                {
                    if (visual.renderer != null) visual.renderer.enabled = false;
                    visual.gameObject.SetActive(false);
                    neutralShotVisualPool.Push(visual);
                    return;
                }
                if (visual.gameObject != null) EnqueueDeferredShotDestroy(visual.gameObject);
                return;
            }
            if (!shot.neutralVisual && visual.gameObject != null
                && teammateShotVisualPool.Count < TeammateShotVisualPoolCapacity)
            {
                if (visual.renderer != null) visual.renderer.enabled = false;
                visual.gameObject.SetActive(false);
                teammateShotVisualPool.Push(visual);
                return;
            }
            if (visual.gameObject != null) EnqueueDeferredShotDestroy(visual.gameObject);
        }

        private void ClearTeammateShotVisualPool()
        {
            while (teammateShotVisualPool.Count > 0)
            {
                tk2dSprite visual = teammateShotVisualPool.Pop();
                if (visual != null && visual.gameObject != null) UnityEngine.Object.Destroy(visual.gameObject);
            }
            while (neutralShotVisualPool.Count > 0)
            {
                tk2dSprite visual = neutralShotVisualPool.Pop();
                if (visual != null && visual.gameObject != null) UnityEngine.Object.Destroy(visual.gameObject);
            }
        }

        private static void DrawRocketVisual(RocketVisual visual, float dt)
        {
            RocketFrame frame = visual.frame;
            if (visual.body == null)
            {
                visual.body = CreateRocketSprite(visual.template.GetComponentInChildren<tk2dSprite>(), "EtgmRocket_" + frame.id);
                if (visual.body != null) visual.body.transform.position = frame.position;
            }
            if (visual.body != null)
            {
                if (frame.sprite < visual.body.Collection.spriteDefinitions.Length) visual.body.SetSprite(frame.sprite);
                visual.body.transform.position = Vector3.Lerp(visual.body.transform.position, frame.position, 1f - Mathf.Exp(-30f * dt));
                visual.body.transform.rotation = Quaternion.Euler(0f, 0f, frame.rotation);
                visual.body.transform.localScale = new Vector3(frame.scale.x, frame.scale.y, 1f);
                visual.body.FlipX = (frame.flags & 8) != 0;
                visual.body.FlipY = (frame.flags & 16) != 0;
                visual.body.HeightOffGround = frame.height;
                visual.body.UpdateZDepth();
            }
            if ((frame.flags & 1) != 0 && visual.marker == null && visual.template.LandingTargetSprite != null)
            {
                tk2dSprite source = visual.template.LandingTargetSprite.GetComponentInChildren<tk2dSprite>();
                visual.marker = CreateRocketSprite(source, "EtgmRocketTarget_" + frame.id);
                if (source != null)
                {
                    visual.markerLocalOffset = source.transform.position
                        - visual.template.LandingTargetSprite.transform.position;
                    visual.markerOffsetCached = true;
                }
            }
            if (visual.marker != null)
            {
                visual.marker.gameObject.SetActive((frame.flags & 1) != 0);
                if (frame.markerSprite < visual.marker.Collection.spriteDefinitions.Length) visual.marker.SetSprite(frame.markerSprite);
                visual.marker.transform.position = (Vector3)frame.target
                    + (visual.markerOffsetCached ? visual.markerLocalOffset : Vector3.zero);
                visual.marker.HeightOffGround = frame.markerHeight;
                visual.marker.UpdateZDepth();
            }
        }

        private void ApplyRocketLanding(RocketFrame frame, SkyRocket template)
        {
            rocketLandingsApplied++;
            if ((frame.flags & 4) != 0 && template.ExplosionData != null)
            {
                ExplosionData source = template.ExplosionData.useDefaultExplosion
                    ? GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData : template.ExplosionData;
                ExplosionData local = new ExplosionData();
                local.CopyFrom(source);
                local.damage = 0f;
                local.damageToPlayer = frame.damage;
                local.damageRadius = frame.radius;
                local.forceUseThisRadius = true;
                local.explosionDelay = frame.delay;
                local.doDamage = frame.damage > 0f;
                local.doForce = false;
                local.breakSecretWalls = false;
                local.forcePreventSecretWallDamage = true;
                local.doDestroyProjectiles = false;
                local.isFreezeExplosion = false;
                // Only local player health is simulated here. Enemy damage,
                // spawned actors and projectile removal remain host-owned.
                Exploder.Explode(frame.target, local, Vector2.zero, null, template.IgnoreExplosionQueues);
            }
            if (template.SpawnVfx != null) template.SpawnVfx.SpawnAtPosition(frame.target);
            if (template.SpawnObject != null)
                UnityEngine.Object.Instantiate(template.SpawnObject, (Vector3)frame.target, Quaternion.identity);
        }

        private void DestroyRocketVisual(int id)
        {
            RocketVisual visual;
            if (!rocketVisuals.TryGetValue(id, out visual)) return;
            if (visual.body != null) UnityEngine.Object.Destroy(visual.body.gameObject);
            if (visual.marker != null) UnityEngine.Object.Destroy(visual.marker.gameObject);
            rocketVisuals.Remove(id);
        }

        private void ClearRocketState()
        {
            foreach (int id in new List<int>(rocketVisuals.Keys)) DestroyRocketVisual(id);
            hostRockets.Clear();
            rocketEnds.Clear();
            completedRocketIds.Clear();
            rocketTemplates.Clear();
            rocketSendTimer = 0f;
            nextRocketId = 1;
        }
    }
}
