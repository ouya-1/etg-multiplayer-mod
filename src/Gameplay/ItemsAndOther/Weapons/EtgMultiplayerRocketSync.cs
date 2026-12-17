using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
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
        private static readonly UTF8Encoding RocketUtf8 = new UTF8Encoding(false, true);
        private static readonly Func<SkyRocket, SkyRocket.SkyRocketState> RocketNativeState = RocketGetter<SkyRocket.SkyRocketState>("m_state");
        private static readonly Func<SkyRocket, float> RocketNativeTimer = RocketGetter<float>("m_timer");
        private static readonly Func<SkyRocket, Vector3> RocketNativeTarget = RocketGetter<Vector3>("m_targetLandPosition");
        private static readonly Func<SkyRocket, GameObject> RocketNativeMarker = RocketGetter<GameObject>("m_landingTarget");

        private static Func<SkyRocket, T> RocketGetter<T>(string name)
        {
            FieldInfo field = AccessTools.Field(typeof(SkyRocket), name);
            try
            {
                DynamicMethod method = new DynamicMethod("EtgmRocket_" + name, typeof(T),
                    new Type[] { typeof(SkyRocket) }, typeof(SkyRocket), true);
                ILGenerator il = method.GetILGenerator();
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldfld, field);
                il.Emit(OpCodes.Ret);
                return (Func<SkyRocket, T>)method.CreateDelegate(typeof(Func<SkyRocket, T>));
            }
            catch (Exception)
            {
                // Preserve the original read on runtimes that cannot emit a getter.
                return delegate(SkyRocket rocket) { return (T)field.GetValue(rocket); };
            }
        }

        private struct RocketFrame
        {
            public int id;
            public uint sequence;
            public byte phase;
            public byte flags;
            public Vector3 position;
            public float rotation;
            public Vector2 scale;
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
            public RocketFrame frame;
            public byte[] statePacket;
        }

        private sealed class RocketVisual
        {
            public RocketFrame frame;
            public byte[] names;
            public SkyRocket template;
            public tk2dSprite body;
            public tk2dSprite marker;
            public Vector3 markerLocalOffset;
            public bool markerOffsetCached;
            public float receivedAt;
        }

        private struct RocketRecipient
        {
            public PeerHandle handle;
            public Guid participant, incarnation;
            public uint binding, generation;

            public bool Matches(Peer peer)
            {
                return handle.Equals(peer.handle) && participant == peer.participantId
                    && incarnation == peer.incarnationId && binding == peer.originBinding
                    && generation == peer.connectionGeneration;
            }
        }

        private sealed class RocketEnd
        {
            public RocketFrame frame;
            // Host: event time. Client: arrival of the datagram carrying the remaining delay.
            public float eventAt, nextSend;
            public float ImpactAt { get { return eventAt + frame.delay; } }
            public byte[] packet;
            public RocketRecipient[] recipients;
            public int floor;
        }

        private struct RocketTemplateKey : IEquatable<RocketTemplateKey>
        {
            public string Owner, Template;
            public RocketTemplateKey(RocketFrame frame) { Owner = frame.ownerGuid; Template = frame.template; }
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
        private sealed class RocketSyncTailState
        {
            internal readonly List<KeyValuePair<int, HostRocket>> hostRocketTick = new List<KeyValuePair<int, HostRocket>>();
            internal readonly List<KeyValuePair<int, RocketVisual>> rocketVisualTick = new List<KeyValuePair<int, RocketVisual>>();
            internal readonly List<KeyValuePair<int, RocketEnd>> rocketEndTick = new List<KeyValuePair<int, RocketEnd>>();
            internal int nextRocketId = 1;
            internal float rocketSendTimer;
            internal readonly Stack<tk2dSprite> teammateShotVisualPool = new Stack<tk2dSprite>();
            internal readonly Stack<tk2dSprite> neutralShotVisualPool = new Stack<tk2dSprite>();
        }

        private readonly RocketSyncTailState rocketSyncTailState = new RocketSyncTailState();
        private readonly HashSet<int> completedRocketIds = new HashSet<int>();
        private readonly SceneAssetCache<RocketTemplateKey, SkyRocket> rocketTemplates = new SceneAssetCache<RocketTemplateKey, SkyRocket>();
        private long rocketLandingsApplied, rocketMissingLandingVisuals, rocketEndTimeouts;
        private readonly List<RocketEnd> rocketVisualRetries = new List<RocketEnd>();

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
            entry.frame.scale = Vector2.one;
            entry.frame.id = plugin.rocketSyncTailState.nextRocketId++;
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
            if (RocketNativeState(__instance) == SkyRocket.SkyRocketState.Descend
                && RocketNativeTimer(__instance) <= 0f)
                plugin.CompleteHostRocket(__instance, true);
        }

        public static void NetworkRocketDiePostfix(SkyRocket __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || plugin.IsClient) return;
            if (RocketNativeState(__instance) != SkyRocket.SkyRocketState.Descend
                || RocketNativeTimer(__instance) >= 0.5f)
                plugin.CompleteHostRocket(__instance, false);
        }

        private static void ObserveRocketFrame(HostRocket entry)
        {
            SkyRocket rocket = entry.rocket;
            if (rocket == null || rocket.sprite == null) return;
            RocketFrame frame = entry.frame;
            tk2dBaseSprite body = rocket.sprite;
            frame.sequence++;
            frame.phase = (byte)RocketNativeState(rocket);
            frame.position = body.transform.position;
            frame.rotation = body.transform.eulerAngles.z;
            frame.scale = body.transform.lossyScale;
            frame.sprite = body.spriteId;
            frame.height = body.HeightOffGround;
            frame.target = RocketNativeTarget(rocket);
            frame.flags = (byte)((rocket.DoExplosion ? 4 : 0) | (body.FlipX ? 8 : 0) | (body.FlipY ? 16 : 0));
            GameObject marker = RocketNativeMarker(rocket);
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
            entry.frame = frame;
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

        private bool RocketPeerReady(Peer peer)
        {
            return peer.assignedSlot > 0 && peer.assignedSlot <= MaxPeers && peer.lastRx < PeerTimeout
                && peer.loadedFloor == hostFloorCounter && !peer.recoveryRequired && !peer.hostResumeRequired
                && PeerSendable(peer.handle);
        }

        private void QueueRocketEnd(RocketFrame frame)
        {
            if (rocketEnds.ContainsKey(frame.id)) return;
            RocketEnd end = new RocketEnd { frame = frame, eventAt = Time.unscaledTime, floor = hostFloorCounter };
            end.recipients = new RocketRecipient[MaxPeers];
            foreach (Peer peer in peers.Values)
                if (RocketPeerReady(peer))
                    end.recipients[peer.assignedSlot - 1] = new RocketRecipient {
                        handle = peer.handle, participant = peer.participantId, incarnation = peer.incarnationId,
                        binding = peer.originBinding, generation = peer.connectionGeneration };
            end.packet = BuildRocketPacket(MsgRocketEnd, frame);
            rocketEnds.Add(frame.id, end);
            SendRocketEnd(end);
        }

        private void SendRocketEnd(RocketEnd end)
        {
            float now = Time.unscaledTime;
            if (now < end.nextSend) return;
            if (end.floor != hostFloorCounter || now >= end.ImpactAt + PeerTimeout)
            {
                if (end.floor == hostFloorCounter) rocketEndTimeouts++;
                rocketEnds.Remove(end.frame.id);
                return;
            }
            // Do not put a terminal into the reset broadcast backlog: its audience can change.
            if (gunSoulReset != null && gunSoulReset.worldStarted && gunSoulReset.frame.phase < 3) return;
            end.nextSend = now + 0.25f;
            // 0x72 has no timestamp. Old readers already understand a non-landing end.
            // Keep the first packet unchanged and never restart an elapsed delay on retry.
            float age = now - end.eventAt;
            if (age > 0f && (end.frame.flags & 2) != 0)
            {
                if (age >= end.frame.delay) end.packet[6] = (byte)(end.frame.flags & ~2);
                ProjectileWire.WriteSingle(end.packet, 64, Mathf.Max(0f, end.frame.delay - age));
            }
            bool pending = false;
            for (int i = 0; i < end.recipients.Length; i++)
            {
                RocketRecipient target = end.recipients[i];
                if (!target.handle.IsValid) continue;
                Peer peer;
                if (!peers.TryGetValue(target.handle, out peer) || peer.assignedSlot != i + 1
                    || !target.Matches(peer) || !RocketPeerReady(peer))
                {
                    end.recipients[i] = new RocketRecipient();
                    continue;
                }
                pending = true;
                SendWorldPacket(end.packet, target.handle);
            }
            if (!pending) rocketEnds.Remove(end.frame.id);
        }

        private static byte[] BuildRocketPacket(byte type, RocketFrame frame, byte[] packet = null)
        {
            // Only a single flight reuses its state packet. BroadcastWorldPacket copies
            // into its envelope/coalescer before returning. Terminals own a separate array.
            if (packet == null)
            {
                string name = frame.template ?? "", guid = frame.ownerGuid ?? "";
                int n = Encoding.UTF8.GetByteCount(name), g = Encoding.ASCII.GetByteCount(guid);
                packet = new byte[RocketHeaderSize + n + g];
                ProjectileWire.WriteUInt32(packet, 0, Magic);
                packet[4] = type;
                packet[7] = ProtocolRevision;
                ProjectileWire.WriteUInt32(packet, 8, (uint)frame.id);
                ProjectileWire.WriteUInt16(packet, 68, (ushort)n);
                ProjectileWire.WriteUInt16(packet, 70, (ushort)g);
                Encoding.UTF8.GetBytes(name, 0, name.Length, packet, RocketHeaderSize);
                Encoding.ASCII.GetBytes(guid, 0, guid.Length, packet, RocketHeaderSize + n);
            }
            packet[5] = frame.phase;
            packet[6] = frame.flags;
            ProjectileWire.WriteUInt32(packet, 12, frame.sequence);
            ProjectileWire.WriteSingle(packet, 16, frame.position.x);
            ProjectileWire.WriteSingle(packet, 20, frame.position.y);
            ProjectileWire.WriteSingle(packet, 24, frame.position.z);
            ProjectileWire.WriteSingle(packet, 28, frame.rotation);
            ProjectileWire.WriteSingle(packet, 32, frame.scale.x);
            ProjectileWire.WriteSingle(packet, 36, frame.scale.y);
            ProjectileWire.WriteUInt32(packet, 40, (uint)frame.sprite);
            ProjectileWire.WriteSingle(packet, 44, frame.target.x);
            ProjectileWire.WriteSingle(packet, 48, frame.target.y);
            ProjectileWire.WriteUInt32(packet, 52, (uint)frame.markerSprite);
            ProjectileWire.WriteSingle(packet, 56, frame.radius);
            ProjectileWire.WriteSingle(packet, 60, frame.damage);
            ProjectileWire.WriteSingle(packet, 64, frame.delay);
            ProjectileWire.WriteSingle(packet, 72, frame.height);
            ProjectileWire.WriteSingle(packet, 76, frame.markerHeight);
            return packet;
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

        private static bool ReadRocketPacket(byte[] packet, RocketVisual previous, out RocketFrame frame)
        {
            frame = new RocketFrame();
            if (!IsCompleteRocketPacket(packet) || packet[5] > 2 || (packet[6] & ~31) != 0) return false;
            frame.phase = packet[5]; frame.flags = packet[6];
            frame.id = BitConverter.ToInt32(packet, 8);
            frame.sequence = BitConverter.ToUInt32(packet, 12);
            if (previous != null && unchecked((int)(frame.sequence - previous.frame.sequence)) <= 0) return false;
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
                || !IsFinite(frame.position.x) || !IsFinite(frame.position.y) || !IsFinite(frame.position.z)
                || !IsFinite(frame.rotation) || !IsFinite(frame.scale.x) || !IsFinite(frame.scale.y)
                || !IsFinite(frame.target.x) || !IsFinite(frame.target.y) || !IsFinite(frame.radius)
                || !IsFinite(frame.damage) || !IsFinite(frame.delay) || !IsFinite(frame.height) || !IsFinite(frame.markerHeight)
                || frame.radius < 0f || frame.radius > 100f || frame.damage < 0f || frame.damage > 10f
                || frame.delay < 0f || frame.delay > 10f || Mathf.Abs(frame.scale.x) > 100f
                || Mathf.Abs(frame.scale.y) > 100f) return false;
            int nameLength = BitConverter.ToUInt16(packet, 68), guidLength = BitConverter.ToUInt16(packet, 70);
            if (previous != null)
            {
                // Match the exact already-validated UTF-8 and ASCII spans, not just their sum.
                if (guidLength != previous.frame.ownerGuid.Length || previous.names.Length != nameLength + guidLength)
                    return false;
                for (int i = 0; i < previous.names.Length; i++)
                    if (previous.names[i] != packet[RocketHeaderSize + i]) return false;
                frame.template = previous.frame.template;
                frame.ownerGuid = previous.frame.ownerGuid;
                return true;
            }
            try
            {
                frame.template = RocketUtf8.GetString(packet, RocketHeaderSize, nameLength);
                frame.ownerGuid = Encoding.ASCII.GetString(packet, RocketHeaderSize + nameLength, guidLength);
            }
            catch (ArgumentException) { return false; }
            return true;
        }

        private SkyRocket ResolveRocketTemplate(RocketFrame frame)
        {
            RocketTemplateKey key = new RocketTemplateKey(frame);
            float now = Time.unscaledTime;
            SkyRocket cached;
            if (rocketTemplates.TryGet(key, now, out cached)) return cached;
            try
            {
                if (!string.IsNullOrEmpty(frame.ownerGuid)) ResolveEnemyResourcePrefab(frame.ownerGuid);
                foreach (SkyRocket candidate in Resources.FindObjectsOfTypeAll<SkyRocket>())
                    if (candidate != null && !candidate.gameObject.scene.IsValid() && candidate.name == frame.template)
                    {
                        rocketTemplates.Record(key, candidate, now);
                        return candidate;
                    }
            }
            catch (Exception ex)
            {
                // Failed asset loads are also cached misses, not failed player settlements.
                LogBoth("Rocket template unavailable: " + ex.Message);
            }
            rocketTemplates.Record(key, null, now);
            return null;
        }

        private void HandleRocketState(byte[] packet)
        {
            if (packet == null || packet.Length < RocketHeaderSize) return;
            int id = BitConverter.ToInt32(packet, 8);
            if (completedRocketIds.Contains(id) || rocketEnds.ContainsKey(id)) return;
            RocketVisual visual;
            if (!rocketVisuals.TryGetValue(id, out visual) && rocketVisuals.Count >= 256) return;
            RocketFrame frame;
            if (!ReadRocketPacket(packet, visual, out frame)) return;
            if (visual == null)
            {
                visual = new RocketVisual { names = new byte[packet.Length - RocketHeaderSize] };
                Buffer.BlockCopy(packet, RocketHeaderSize, visual.names, 0, visual.names.Length);
                rocketVisuals.Add(id, visual);
            }
            visual.frame = frame;
            visual.receivedAt = Time.unscaledTime;
        }

        private void HandleRocketEnd(byte[] packet)
        {
            RocketFrame frame;
            if (!ReadRocketPacket(packet, null, out frame)) return;
            if (completedRocketIds.Contains(frame.id))
            {
                SendWorldPacket(BuildPickupControl(MsgRocketAck, frame.id), manualPeer);
                return;
            }
            float arrival = SampleArrivalTime();
            RocketEnd end;
            if ((frame.flags & 2) == 0)
            {
                // A cleanup retry can overtake an earlier landing, even while loading.
                DestroyRocketVisual(frame.id);
                SettleRocketEnd(frame.id);
                return;
            }
            if (rocketEnds.TryGetValue(frame.id, out end))
            {
                // A duplicate can shorten a remaining delay, never restart it.
                if (arrival + frame.delay < end.ImpactAt) end.eventAt = arrival + frame.delay - end.frame.delay;
                return;
            }
            if (rocketEnds.Count >= 1024) return;
            DestroyRocketVisual(frame.id);
            rocketEnds[frame.id] = new RocketEnd { frame = frame, eventAt = arrival };
        }

        private void SettleRocketEnd(int id)
        {
            rocketEnds.Remove(id);
            completedRocketIds.Add(id);
            SendWorldPacket(BuildPickupControl(MsgRocketAck, id), manualPeer);
        }

        private void HandleRocketAck(byte[] packet, PeerHandle source)
        {
            Peer peer;
            RocketEnd end;
            if (!peers.TryGetValue(source, out peer) || peer.assignedSlot <= 0 || peer.assignedSlot > MaxPeers
                || !rocketEnds.TryGetValue(BitConverter.ToInt32(packet, 8), out end) || end.recipients == null) return;
            int index = peer.assignedSlot - 1;
            if (!end.recipients[index].Matches(peer)) return;
            end.recipients[index] = new RocketRecipient();
            for (int i = 0; i < end.recipients.Length; i++)
                if (end.recipients[i].handle.IsValid) return;
            rocketEnds.Remove(end.frame.id);
        }

        private void TickRocketSync(float dt)
        {
            if (!sessionStarted) return;
            bool ready = CanCreateEnemyDummies();
            if (!ready && rocketEnds.Count == 0 && rocketVisualRetries.Count == 0) return;
            try { TickActiveRocketSync(dt, ready); }
            finally
            {
                rocketSyncTailState.hostRocketTick.Clear();
                rocketSyncTailState.rocketVisualTick.Clear();
                rocketSyncTailState.rocketEndTick.Clear();
            }
        }

        private void TickActiveRocketSync(float dt, bool ready)
        {
            if (ready) rocketSyncTailState.rocketSendTimer -= dt;
            if (!IsClient)
            {
                if (ready && rocketSyncTailState.rocketSendTimer <= 0f)
                {
                    rocketSyncTailState.rocketSendTimer = 0.05f;
                    foreach (KeyValuePair<int, HostRocket> pair in hostRockets) rocketSyncTailState.hostRocketTick.Add(pair);
                    foreach (KeyValuePair<int, HostRocket> pair in rocketSyncTailState.hostRocketTick)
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
                            entry.statePacket = BuildRocketPacket(MsgRocketState, entry.frame, entry.statePacket);
                            BroadcastWorldPacket(entry.statePacket);
                        }
                    }
                }
                if (rocketEnds.Count == 0) return;
                foreach (KeyValuePair<int, RocketEnd> pair in rocketEnds) rocketSyncTailState.rocketEndTick.Add(pair);
                foreach (KeyValuePair<int, RocketEnd> pair in rocketSyncTailState.rocketEndTick) SendRocketEnd(pair.Value);
                return;
            }
            if (ready)
                foreach (KeyValuePair<int, RocketVisual> pair in rocketVisuals) rocketSyncTailState.rocketVisualTick.Add(pair);
            foreach (KeyValuePair<int, RocketVisual> pair in rocketSyncTailState.rocketVisualTick)
            {
                RocketVisual visual = pair.Value;
                if (Time.unscaledTime - visual.receivedAt > 2f) { DestroyRocketVisual(pair.Key); continue; }
                if (visual.template == null) visual.template = ResolveRocketTemplate(visual.frame);
                if (visual.template != null) DrawRocketVisual(visual, dt);
            }
            float now = Time.unscaledTime;
            // One optional, cache-timed visual retry, never a second damage application.
            for (int i = rocketVisualRetries.Count - 1; i >= 0; i--)
            {
                RocketEnd pending = rocketVisualRetries[i];
                if (now < pending.nextSend) continue;
                rocketVisualRetries.RemoveAt(i);
                SkyRocket recovered = ready && now <= pending.ImpactAt && now <= pending.nextSend + 0.25f
                    ? ResolveRocketTemplate(pending.frame) : null;
                if (recovered == null) NoteMissingRocketVisual(pending.frame);
                else ApplyRocketLandingVisual(pending.frame, recovered);
            }
            if (rocketEnds.Count == 0) return;
            foreach (KeyValuePair<int, RocketEnd> pair in rocketEnds) rocketSyncTailState.rocketEndTick.Add(pair);
            foreach (KeyValuePair<int, RocketEnd> pair in rocketSyncTailState.rocketEndTick)
            {
                RocketEnd end = pair.Value;
                // Allow an immediate landing through the same receive batch (including
                // its measured queue time), not through a subsequent loading pause.
                float remaining = end.frame.delay - (now - end.eventAt);
                bool expired = remaining < (end.frame.delay == 0f ? -0.05f : 0f);
                if (!ready && !expired) continue;
                SettleRocketEnd(pair.Key);
                if (expired) continue;
                SkyRocket template = ResolveRocketTemplate(end.frame);
                ApplyRocketLanding(end.frame, template, Mathf.Max(0f, remaining));
                if (template != null) continue;
                end.nextSend = rocketTemplates.RetryAt(new RocketTemplateKey(end.frame));
                if (end.nextSend <= end.ImpactAt && rocketVisualRetries.Count < 256)
                    rocketVisualRetries.Add(end);
                else NoteMissingRocketVisual(end.frame);
            }
        }

        private void NoteMissingRocketVisual(RocketFrame frame)
        {
            rocketMissingLandingVisuals++;
            if (rocketMissingLandingVisuals == 1)
                LogBoth("Rocket landing settled without visual: template=" + frame.template);
        }

        private const int TeammateShotVisualPoolCapacity = 256;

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
            while (rocketSyncTailState.teammateShotVisualPool.Count > 0)
            {
                tk2dSprite pooled = rocketSyncTailState.teammateShotVisualPool.Pop();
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

        private tk2dSprite AcquireNeutralTeammateShotVisual(string name)
        {
            UnityEngine.SceneManagement.Scene activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            while (rocketSyncTailState.neutralShotVisualPool.Count > 0)
            {
                tk2dSprite pooled = rocketSyncTailState.neutralShotVisualPool.Pop();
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
                if (visual.gameObject != null && rocketSyncTailState.neutralShotVisualPool.Count < NeutralShotVisualPoolCapacity)
                {
                    if (visual.renderer != null) visual.renderer.enabled = false;
                    visual.gameObject.SetActive(false);
                    rocketSyncTailState.neutralShotVisualPool.Push(visual);
                    return;
                }
                if (visual.gameObject != null) EnqueueDeferredShotDestroy(visual.gameObject);
                return;
            }
            if (!shot.neutralVisual && visual.gameObject != null
                && rocketSyncTailState.teammateShotVisualPool.Count < TeammateShotVisualPoolCapacity)
            {
                if (visual.renderer != null) visual.renderer.enabled = false;
                visual.gameObject.SetActive(false);
                rocketSyncTailState.teammateShotVisualPool.Push(visual);
                return;
            }
            if (visual.gameObject != null) EnqueueDeferredShotDestroy(visual.gameObject);
        }

        private void ClearTeammateShotVisualPool()
        {
            while (rocketSyncTailState.teammateShotVisualPool.Count > 0)
            {
                tk2dSprite visual = rocketSyncTailState.teammateShotVisualPool.Pop();
                if (visual != null && visual.gameObject != null) UnityEngine.Object.Destroy(visual.gameObject);
            }
            while (rocketSyncTailState.neutralShotVisualPool.Count > 0)
            {
                tk2dSprite visual = rocketSyncTailState.neutralShotVisualPool.Pop();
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

        private void ApplyRocketLanding(RocketFrame frame, SkyRocket template, float remaining)
        {
            rocketLandingsApplied++;
            if ((frame.flags & 4) != 0)
            {
                // All player damage parameters are already on the wire. A missing prefab
                // can cost us its VFX, but must not delay, erase or duplicate the hit.
                ExplosionData source = template == null ? null : template.ExplosionData;
                if (source != null && source.useDefaultExplosion)
                    source = GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData;
                ExplosionData local = new ExplosionData();
                if (source != null) local.CopyFrom(source);
                else
                {
                    local.effect = null;
                    local.doScreenShake = local.doExplosionRing = local.playDefaultSFX = local.doStickyFriction = false;
                }
                local.useDefaultExplosion = false;
                local.damage = 0f;
                local.damageToPlayer = frame.damage;
                local.damageRadius = frame.radius;
                local.forceUseThisRadius = true;
                local.explosionDelay = remaining;
                local.doDamage = frame.damage > 0f;
                local.doForce = false;
                local.breakSecretWalls = false;
                local.forcePreventSecretWallDamage = true;
                local.doDestroyProjectiles = false;
                local.isFreezeExplosion = false;
                // Only local player health is simulated here. Enemy damage,
                // spawned actors and projectile removal remain host-owned.
                Exploder.Explode(frame.target, local, Vector2.zero, null, template == null || template.IgnoreExplosionQueues);
            }
            if (template != null) ApplyRocketLandingVisual(frame, template);
        }

        private static void ApplyRocketLandingVisual(RocketFrame frame, SkyRocket template)
        {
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
            rocketVisualRetries.Clear();
            completedRocketIds.Clear();
            rocketTemplates.Clear();
            rocketSyncTailState.rocketSendTimer = 0f;
            rocketSyncTailState.nextRocketId = 1;
        }
    }
}
