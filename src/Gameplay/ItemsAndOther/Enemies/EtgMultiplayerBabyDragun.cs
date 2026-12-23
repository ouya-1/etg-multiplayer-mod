using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const float BabyDragunPoseInterval = 0.075f;
        private static readonly System.Reflection.FieldInfo babyDragunOrbitalOwnerField =
            typeof(PlayerOrbital).GetField("m_owner", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        private sealed class BabyDragunCapture
        {
            public PlayerOrbital orbital;
            public PlayerController owner;
            public CompanionProxy remoteProxy;
            public uint ownerBinding;
            public int itemId;
            public uint companionKey;
            public byte ownerSlot;
        }

        // The latest fact per native conversion lives for this floor, including after
        // Terminal. Only the host creates receipt slots; clients retain a private copy
        // of Birth so a fresh pose can restore a suspended view without a second Birth.
        private struct BabyDragunReceipt
        {
            public uint binding, generation;
            public float nextSendAt;
            public int attempts;
            public bool offered, confirmed;
        }

        private sealed class BabyDragunLife
        {
            public uint instanceKey, companionKey, ownerBinding, sequence;
            public byte ownerSlot;
            public byte[] packet;
            public BabyDragunReceipt[] receipts;
            public bool detached;
        }

        private readonly List<BabyDragunLife> babyDragunLives = new List<BabyDragunLife>();

        private sealed class BabyDragunState
        {
            // Recovery can release and re-enumerate LocalCompanion entries while the
            // original PlayerOrbital survives. Retain that exact witness, never guess by item ID.
            internal readonly Dictionary<ulong, PlayerOrbital> babyDragunOrbitals = new Dictionary<ulong, PlayerOrbital>();
            internal Guid babyDragunSession;
            internal uint babyDragunEpoch, babyDragunLatest;
            internal int babyDragunFloor;
            internal bool babyDragunClient;
            internal BabyDragunCapture babyDragunCapture;
            internal BabyDragunController existingNativeBabyDragun;
            internal uint babyDragunNextInstance;
            internal int babyDragunMissingIdentity;
            internal int babyDragunBuildRejected;
        }

        private readonly BabyDragunState babyDragunState = new BabyDragunState();

        private sealed class BabyDragunHost
        {
            public BabyDragunLife life;
            public byte[] pose;
            public bool sendingPose;
            public BabyDragunController controller;
            public uint instanceKey;
            public uint companionKey;
            public uint sequence;
            public int itemId;
            public int roomX;
            public int roomY;
            public byte ownerSlot;
            public float nextPoseAt;
            public readonly BabyDragunPart[] parts = new BabyDragunPart[BabyDragunWire.MaxParts];
        }

        private sealed class BabyDragunView
        {
            public uint instanceKey;
            public uint companionKey;
            public uint sequence;
            public int segmentCount;
            public int roomX;
            public int roomY;
            public byte ownerSlot;
            public GameObject root;
            public tk2dSprite[] sprites;
            public bool hidden, hasPose;
            public float lastPoseAt;
            public readonly BabyDragunPart[] parts = new BabyDragunPart[BabyDragunWire.MaxParts];
        }

        private BabyDragunHost babyDragunHost;
        private BabyDragunView babyDragunView;
        private readonly SceneAssetCache<GameObject, BabyDragunController> babyDragunPrefabChecks =
            new SceneAssetCache<GameObject, BabyDragunController>();

        private void CaptureConvertedBabyDragun(BabyDragunController baby)
        {
            babyDragunState.babyDragunCapture = null;
            if (IsClient || !hosting || baby == null || baby.IsEnemy) return;
            BabyDragunCapture capture = new BabyDragunCapture();
            capture.orbital = baby.GetComponent<PlayerOrbital>();
            if (capture.orbital == null)
            {
                if (babyDragunState.babyDragunMissingIdentity++ < 3) LogBoth("BABY613 capture skipped: no PlayerOrbital");
                return;
            }
            capture.owner = capture.orbital != null ? capture.orbital.Owner : null;
            foreach (KeyValuePair<int, Dictionary<uint, CompanionProxy>> slot in companionProxies)
                foreach (CompanionProxy proxy in slot.Value.Values)
                {
                    if (proxy.go != baby.gameObject) continue;
                    capture.remoteProxy = proxy;
                    capture.ownerSlot = (byte)slot.Key;
                    capture.companionKey = proxy.key;
                    capture.ownerBinding = companionCursors[slot.Key].binding;
                    capture.itemId = proxy.itemId;
                    // 副本没有本地库存，只借同步Decouple的上下文；postfix恢复，不能借到OnDestroy去重排主机orbitals。
                    babyDragunOrbitalOwnerField.SetValue(capture.orbital, GameManager.Instance.PrimaryPlayer);
                    babyDragunState.babyDragunCapture = capture;
                    return;
                }
            if (capture.orbital != null && capture.orbital.SourceItem != null)
                capture.itemId = capture.orbital.SourceItem.PickupObjectId;
            capture.ownerSlot = (byte)CompanionOwnerSlot();
            capture.ownerBinding = LocalOriginBinding();
            capture.companionKey = 0;
            for (int index = 0; index < companionLocalLive.Count; index++)
            {
                LocalCompanion entry = companionLocalLive[index];
                if (entry.target != capture.orbital) continue;
                capture.itemId = entry.itemId;
                capture.companionKey = entry.key;
                break;
            }
            babyDragunState.babyDragunCapture = capture;
        }

        private void RegisterConvertedBabyDragun(BabyDragunController baby)
        {
            BabyDragunCapture capture = babyDragunState.babyDragunCapture;
            babyDragunState.babyDragunCapture = null;
            if (capture != null && capture.remoteProxy != null)
                babyDragunOrbitalOwnerField.SetValue(capture.orbital, capture.owner);
            if (IsClient || !hosting || baby == null || !baby.IsEnemy || capture == null) return;
            // A native postfix, not a successful packet send, is the handoff. Never
            // leave the Boss-owned object in the map if wire metadata is unavailable.
            if (capture.remoteProxy != null)
            {
                CompanionProxy proxy = capture.remoteProxy;
                if (proxy.go != baby.gameObject || proxy.babyAnimations == null) return;
                foreach (MonoBehaviour animator in proxy.babyAnimations)
                    if (animator != null) animator.enabled = true;
                SetCompanionProxyVisible(proxy, true);
                proxy.go = null;
                RetireBabyDragunProxy(capture.ownerSlot, capture.companionKey);
            }
            if (!EnsureBabyDragunScope())
            {
                if (babyDragunState.babyDragunMissingIdentity++ < 3)
                    LogBoth("BABY613 capture skipped: session=" + sessionStarted + " floor=" + hostFloorCounter);
                return;
            }
            int wireItem = pickupWireMap != null ? pickupWireMap.ToWirePickupId(capture.itemId) : -1;
            if (wireItem <= 0 || capture.companionKey == 0 || capture.ownerSlot > 3 || baby.Segments == null
                || baby.Segments.Count < 1 || baby.Segments.Count > BabyDragunWire.MaxSegments)
            {
                if (babyDragunState.babyDragunMissingIdentity++ < 3)
                    LogBoth("BABY613 capture skipped: item=" + capture.itemId + " companion="
                        + capture.companionKey + " owner=" + capture.ownerSlot + " segments="
                        + (baby.Segments == null ? 0 : baby.Segments.Count));
                return;
            }
            DraGunController parent = baby.Parent;
            if (parent == null || parent.aiActor == null || parent.aiActor.ParentRoom == null
                || capture.orbital == null) return;
            for (int index = companionLocalLive.Count - 1; index >= 0; index--)
            {
                LocalCompanion entry = companionLocalLive[index];
                if (entry.key != capture.companionKey || entry.target != capture.orbital) continue;
                companionLocalLive.RemoveAt(index);
                companionLocalPool.Add(entry);
                if (!companionRemovedKeys.Contains(entry.key)) companionRemovedKeys.Add(entry.key);
            }
            RetireBabyDragunHost("replaced");
            BabyDragunHost host = new BabyDragunHost();
            host.controller = baby;
            host.instanceKey = ++babyDragunState.babyDragunNextInstance;
            if (host.instanceKey == 0) host.instanceKey = ++babyDragunState.babyDragunNextInstance;
            host.companionKey = capture.companionKey;
            host.itemId = capture.itemId;
            host.ownerSlot = capture.ownerSlot;
            host.roomX = parent.aiActor.ParentRoom.area.basePosition.x;
            host.roomY = parent.aiActor.ParentRoom.area.basePosition.y;
            byte[] birth = BabyDragunWire.BuildBirth(++host.sequence, host.instanceKey, host.companionKey,
                wireItem, baby.Segments.Count, host.roomX, host.roomY, host.ownerSlot, BabyDragunWire.Revision);
            if (birth == null) return;
            host.life = new BabyDragunLife {
                instanceKey = host.instanceKey, companionKey = host.companionKey,
                ownerSlot = host.ownerSlot, ownerBinding = capture.ownerBinding,
                packet = birth, receipts = new BabyDragunReceipt[CompanionsWire.MaxSlot + 1]
            };
            babyDragunLives.Add(host.life);
            babyDragunHost = host;
            ServiceBabyDragunFacts();
            SendBabyDragunPose(host);
            LogBoth("BABY613 converted host instance=" + host.instanceKey + " companion=" + host.companionKey
                + " item=" + host.itemId + " segments=" + baby.Segments.Count);
        }

        private bool BabyDragunScopeCurrent()
        {
            return IsWorldSessionEnvelopeReady() && babyDragunState.babyDragunClient == IsClient && babyDragunState.babyDragunFloor > 0
                && babyDragunState.babyDragunSession == wireSessionId
                && babyDragunState.babyDragunEpoch == sessionEpoch && babyDragunState.babyDragunFloor == (IsClient ? myFloor : hostFloorCounter);
        }

        private bool EnsureBabyDragunScope()
        {
            if (BabyDragunScopeCurrent()) return true;
            babyDragunHost = null;
            RetireBabyDragunView("scope changed");
            babyDragunLives.Clear();
            babyDragunState.babyDragunOrbitals.Clear();
            babyDragunState.babyDragunLatest = 0;
            babyDragunState.babyDragunClient = IsClient;
            babyDragunState.babyDragunSession = wireSessionId;
            babyDragunState.babyDragunEpoch = sessionEpoch;
            babyDragunState.babyDragunFloor = IsClient ? myFloor : hostFloorCounter;
            return IsWorldSessionEnvelopeReady() && babyDragunState.babyDragunFloor > 0;
        }

        private void RememberBabyDragunOrbital(uint companionKey, PlayerOrbital orbital)
        {
            if (!EnsureBabyDragunScope()) return;
            babyDragunState.babyDragunOrbitals[((ulong)LocalOriginBinding() << 32) | companionKey] = orbital;
        }

        private uint BabyDragunOwnerBinding(byte slot)
        {
            if (slot == mySlot) return LocalOriginBinding();
            Peer player;
            return remotePlayers.TryGetValue(slot, out player) && player != null ? player.originBinding : 0;
        }

        private bool IsConvertedBabyDragun(int slot, uint key, uint binding)
        {
            if (babyDragunLives.Count == 0 || !BabyDragunScopeCurrent()) return false;
            foreach (BabyDragunLife life in babyDragunLives)
                if (life.ownerSlot == slot && life.companionKey == key && life.ownerBinding == binding) return true;
            return false;
        }

        private void ServiceBabyDragunFacts()
        {
            if (babyDragunLives.Count == 0 || !TransportReady || localSessionLeftNatively
                || (gunSoulReset != null && gunSoulReset.worldStarted && gunSoulReset.frame.phase < 3)) return;
            float now = Time.unscaledTime;
            foreach (BabyDragunLife life in babyDragunLives)
                foreach (Peer peer in peers.Values)
                {
                    int slot = peer.assignedSlot;
                    if (slot <= 0 || slot > CompanionsWire.MaxSlot) continue;
                    if (peer.recoveryRequired || peer.originBinding == 0 || peer.lastRx >= PeerTimeout
                        || !PeerSendable(peer.handle))
                    {
                        life.receipts[slot] = new BabyDragunReceipt();
                        continue;
                    }
                    BabyDragunReceipt receipt = life.receipts[slot];
                    if (receipt.binding != peer.originBinding || receipt.generation != peer.connectionGeneration)
                        receipt = new BabyDragunReceipt { binding = peer.originBinding, generation = peer.connectionGeneration };
                    if (receipt.confirmed || now < receipt.nextSendAt) continue;
                    // Like relayed poses, name the original owner in the existing floor
                    // envelope. A replacement player must not lose an unrelated orbital.
                    SendResult sent = SendWrappedPoseForOrigin(life.packet, CurrentWorldFloor(),
                        life.ownerBinding, peer.handle);
                    if (sent == SendResult.Sent || sent == SendResult.BufferConsumed) receipt.offered = true;
                    // Legacy clients never echo. Back off; local UDP success is NOT an ACK.
                    receipt.nextSendAt = now + (++receipt.attempts < 5 ? 0.35f : 2f);
                    life.receipts[slot] = receipt;
                }
        }

        // HandleClientWorldPacket is the host's validated inner dispatch. Observe
        // only 0xF4; never skip dispatch or accept client-origin gameplay as a fact.
        private static void CompanionBabyReceiptPostfix(EtgMultiplayerPlugin __instance, byte[] packet, PeerHandle source)
        {
            if (packet[4] == BabyDragunWire.Message) __instance.ConfirmBabyDragunFact(packet, source);
        }

        private void ConfirmBabyDragunFact(byte[] packet, PeerHandle source)
        {
            Peer peer;
            if (IsClient || !hosting || !BabyDragunScopeCurrent() || !peers.TryGetValue(source, out peer)
                || peer.assignedSlot <= 0 || peer.assignedSlot > CompanionsWire.MaxSlot
                || peer.transportRecoveryPending || peer.recoveryRequired || !recoveryReadiness.GameplayAllowed
                || currentEnvelopeBinding == 0 || currentEnvelopeBinding != peer.originBinding) return;
            foreach (BabyDragunLife life in babyDragunLives)
            {
                BabyDragunReceipt receipt = life.receipts[peer.assignedSlot];
                if (!receipt.offered || receipt.confirmed || receipt.binding != currentEnvelopeBinding
                    || receipt.generation != peer.connectionGeneration || packet.Length != life.packet.Length) continue;
                int index = 0;
                while (index < packet.Length && packet[index] == life.packet[index]) index++;
                if (index == packet.Length)
                {
                    life.receipts[peer.assignedSlot].confirmed = true;
                    return;
                }
            }
        }

        private void TickBabyDragun()
        {
            if (!EnsureBabyDragunScope()) return;
            if (IsClient)
            {
                BabyDragunView view = babyDragunView;
                if (view == null) return;
                if (view.root == null || Time.unscaledTime - view.lastPoseAt > CompanionProxyGraceSeconds)
                    RetireBabyDragunView("pose lost");
                else if (view.hasPose) UpdateBabyDragunViewRoom(view);
                return;
            }
            if (!hosting) return;
            BabyDragunHost host = babyDragunHost;
            if (host != null)
            {
                if (host.controller == null) EndBabyDragunHost(host, "destroyed");
                else if (Time.unscaledTime >= host.nextPoseAt) SendBabyDragunPose(host);
            }
            ServiceBabyDragunFacts();
        }

        private void PrepareRemoteBabyDragun()
        {
            if (IsClient || !hosting || !sessionStarted || babyDragunHost != null || !companionReplicaHooksInstalled) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.PrimaryPlayer == null || gm.Dungeon == null || gm.Dungeon.data == null
                || gm.Dungeon.tileIndices == null
                || gm.Dungeon.tileIndices.tilesetId != GlobalDungeonData.ValidTilesets.FORGEGEON) return;
            foreach (Dictionary<uint, CompanionProxy> map in companionProxies.Values)
                foreach (CompanionProxy proxy in map.Values)
                {
                    if (!proxy.sineMotion || proxy.go == null) continue;
                    if (proxy.babyAnimations != null) return;
                    GameObject prefab;
                    if (!TryResolveCompanionPrefab(proxy.kind, proxy.guid, proxy.itemId, proxy.variant, out prefab)
                        || !IsBabyDragunPrefab(prefab)) continue;
                    Vector2 anchor;
                    if (!TryCompanionAnchor(proxy.slot, out anchor)) continue;
                    RoomHandler room = gm.Dungeon.data.GetAbsoluteRoomFromPosition(((Vector3)anchor).IntXY(VectorConversions.Floor));
                    if (room == null) continue;
                    List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                    if (enemies == null) continue;
                    bool needsBaby = false;
                    foreach (AIActor enemy in enemies)
                    {
                        if (enemy == null) continue;
                        DraGunController dragun = enemy.GetComponent<DraGunController>();
                        if (dragun != null && !dragun.isAdvanced && !dragun.HasConvertedBaby && enemy.HasBeenEngaged)
                        { needsBaby = true; break; }
                    }
                    if (!needsBaby) continue;
                    if (babyDragunState.existingNativeBabyDragun == null || !babyDragunState.existingNativeBabyDragun.gameObject.activeInHierarchy)
                        babyDragunState.existingNativeBabyDragun = UnityEngine.Object.FindObjectOfType<BabyDragunController>();
                    if (babyDragunState.existingNativeBabyDragun != null) return;
                    GameObject previous = proxy.go;
                    // 与 BuildCompanionProxy 同语义：本 mod 自己实例化出来、代表远端玩家物品的对象，
                    // 不能借 AIActor.OnEnable 被主机登记成场上敌人（它若带 AIActor 会变成第四份敌兵）。
                    bool previousSpawningDummy = enemyReplicaAdmission.IsSpawningDummy;
                    enemyReplicaAdmission.BeginDummySpawn();
                    GameObject native;
                    try
                    {
                        native = (GameObject)UnityEngine.Object.Instantiate(prefab,
                            previous.transform.position, previous.transform.rotation);
                    }
                    finally { enemyReplicaAdmission.EndDummySpawn(previousSpawningDummy); }
                    native.name = previous.name;
                    native.transform.localScale = previous.transform.localScale;
                    proxy.babyAnimations = new List<MonoBehaviour>();
                    foreach (MonoBehaviour behaviour in native.GetComponentsInChildren<MonoBehaviour>(true))
                        if ((behaviour is AIAnimator || behaviour is tk2dSpriteAnimator) && behaviour.enabled)
                        {
                            proxy.babyAnimations.Add(behaviour);
                            behaviour.enabled = false;
                        }
                    foreach (SpeculativeRigidbody body in native.GetComponentsInChildren<SpeculativeRigidbody>(true))
                        body.CollideWithOthers = false;
                    previous.SetActive(false);
                    UnityEngine.Object.Destroy(previous);
                    proxy.go = native;
                    proxy.renderers = native.GetComponentsInChildren<Renderer>(true);
                    proxy.luteRenderers = null;
                    proxy.sprite = native.GetComponentInChildren<tk2dBaseSprite>(true);
                    proxy.appliedFrame = -1;
                    ApplyCompanionFrame(proxy);
                    SetCompanionProxyVisible(proxy, proxy.visible);
                    // 此入口只在LateUpdate：下一帧Start先初始化分段路径，再由DraGun.Update自然转换。
                    return;
                }
        }

        private void UpdateBabyDragunViewRoom(BabyDragunView view)
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null
                || gm.PrimaryPlayer == null || gm.PrimaryPlayer.CurrentRoom == null || view.root == null) return;
            IntVector2 viewerRoom = gm.PrimaryPlayer.CurrentRoom.area.basePosition;
            bool hidden = viewerRoom.x != view.roomX || viewerRoom.y != view.roomY;
            if (hidden == view.hidden) return;
            view.hidden = hidden;
            view.root.SetActive(!hidden);
        }

        private void SendBabyDragunPose(BabyDragunHost host)
        {
            if (host == null || host.controller == null || host.sendingPose) return;
            tk2dBaseSprite head = host.controller.HeadAnimator != null ? host.controller.HeadAnimator.sprite : null;
            int segmentCount = host.controller.Segments != null ? host.controller.Segments.Count : 0;
            if (head == null || segmentCount < 1 || segmentCount > BabyDragunWire.MaxSegments)
                return;
            int count = segmentCount + 1;
            SampleBabyDragunPart(head, 0, ref host.parts[0]);
            for (int index = 0; index < segmentCount; index++)
            {
                Transform segment = host.controller.Segments[index];
                tk2dBaseSprite sprite = segment != null ? segment.GetComponent<tk2dBaseSprite>() : null;
                if (sprite == null) return;
                SampleBabyDragunPart(sprite, index + 1, ref host.parts[index + 1]);
            }
            uint sequence = ++host.sequence;
            if (sequence == 0) sequence = ++host.sequence;
            // The wire factory owns its returned array. Seed the exact shape once,
            // then update only the changing fields before each synchronous send.
            if (host.pose == null || host.pose[6] != count)
                host.pose = BabyDragunWire.BuildPose(sequence, host.instanceKey, host.companionKey,
                    host.parts, count, host.ownerSlot, BabyDragunWire.Revision);
            else
            {
                byte[] pose = host.pose;
                ProjectileWire.WriteUInt32(pose, BabyDragunWire.SequenceOffset, sequence);
                for (int i = 0; i < count; i++)
                {
                    int at = BabyDragunWire.HeaderSize + i * BabyDragunWire.PartSize;
                    BabyDragunPart p = host.parts[i];
                    pose[at + BabyDragunWire.PartFlagsOffset] = p.Flags;
                    ProjectileWire.WriteUInt16(pose, at + BabyDragunWire.PartSpriteOffset, p.SpriteId);
                    ProjectileWire.WriteSingle(pose, at + BabyDragunWire.PartXOffset, p.X);
                    ProjectileWire.WriteSingle(pose, at + BabyDragunWire.PartYOffset, p.Y);
                    ProjectileWire.WriteSingle(pose, at + BabyDragunWire.PartZOffset, p.Z);
                    ProjectileWire.WriteSingle(pose, at + BabyDragunWire.PartAngleOffset, p.Angle);
                    ProjectileWire.WriteSingle(pose, at + BabyDragunWire.PartScaleXOffset, p.ScaleX);
                    ProjectileWire.WriteSingle(pose, at + BabyDragunWire.PartScaleYOffset, p.ScaleY);
                    ProjectileWire.WriteSingle(pose, at + BabyDragunWire.PartHeightOffset, p.HeightOffGround);
                }
            }
            host.nextPoseAt = Time.unscaledTime + BabyDragunPoseInterval;
            host.sendingPose = true;
            try { BroadcastWorldPacket(host.pose); }
            finally { host.sendingPose = false; }
        }

        private static void SampleBabyDragunPart(tk2dBaseSprite sprite, int index, ref BabyDragunPart part)
        {
            Transform spriteTransform = sprite.transform;
            Vector3 position = spriteTransform.position;
            Vector3 scale = spriteTransform.lossyScale;
            part.Index = (byte)index;
            part.Flags = 0;
            if (sprite.renderer != null && sprite.renderer.enabled && sprite.gameObject.activeInHierarchy)
                part.Flags |= BabyDragunWire.FlagVisible;
            if (sprite.FlipX) part.Flags |= BabyDragunWire.FlagFlipX;
            if (sprite.FlipY) part.Flags |= BabyDragunWire.FlagFlipY;
            part.SpriteId = (ushort)sprite.spriteId;
            part.X = position.x;
            part.Y = position.y;
            part.Z = position.z;
            part.Angle = spriteTransform.eulerAngles.z;
            part.ScaleX = scale.x;
            part.ScaleY = scale.y;
            part.HeightOffGround = sprite.HeightOffGround;
        }

        private void HandleBabyDragun(byte[] data)
        {
            if (!IsClient || mySlot == 0 || ClientRecoveryBlocked || !EnsureBabyDragunScope()
                || !BabyDragunWire.Valid(data, BabyDragunWire.Revision)) return;
            uint instanceKey = BitConverter.ToUInt32(data, BabyDragunWire.InstanceKeyOffset);
            uint companionKey = BitConverter.ToUInt32(data, BabyDragunWire.CompanionKeyOffset);
            uint sequence = BitConverter.ToUInt32(data, BabyDragunWire.SequenceOffset);
            byte slot = data[BabyDragunWire.OwnerSlotOffset];
            BabyDragunLife life = null;
            foreach (BabyDragunLife candidate in babyDragunLives)
                if (candidate.instanceKey == instanceKey) { life = candidate; break; }
            if (life != null && (life.ownerSlot != slot || life.companionKey != companionKey)) return;

            if (data[5] == BabyDragunWire.KindPose)
            {
                if (life == null || instanceKey != babyDragunState.babyDragunLatest || life.packet[5] != BabyDragunWire.KindBirth
                    || unchecked((int)(sequence - life.sequence)) <= 0) return;
                BabyDragunView view = babyDragunView;
                if (view == null || view.root == null)
                {
                    view = BuildBabyDragunView(life.packet);
                    if (view == null) return;
                    babyDragunView = view;
                }
                if (!ApplyBabyDragunPose(view, data)) return;
                view.lastPoseAt = Time.unscaledTime;
                view.hasPose = true;
                life.sequence = view.sequence = sequence;
                return;
            }

            bool terminal = data[5] == BabyDragunWire.KindTerminal;
            bool newest = babyDragunState.babyDragunLatest == 0 || unchecked((int)(instanceKey - babyDragunState.babyDragunLatest)) > 0;
            if (life == null)
            {
                if (!terminal && !newest) return;
                uint binding = currentEnvelopeBinding;
                if (binding == 0) return;
                // Legacy hosts always used the host binding, even for a remote owner's item.
                if (slot != 0 && binding == BabyDragunOwnerBinding(0)) binding = BabyDragunOwnerBinding(slot);
                life = new BabyDragunLife { instanceKey = instanceKey, companionKey = companionKey,
                    ownerSlot = slot, ownerBinding = binding };
            }
            if (life.packet == null || (terminal && life.packet[5] != BabyDragunWire.KindTerminal))
            {
                if (life.packet != null && unchecked((int)(sequence - life.sequence)) <= 0) return;
                BabyDragunView next = terminal ? null : BuildBabyDragunView(data);
                if (!terminal && next == null) return; // No receipt: replay when assets are ready.
                if (life.packet == null) babyDragunLives.Add(life);
                life.packet = (byte[])data.Clone();
                life.sequence = sequence;
                if (newest || instanceKey == babyDragunState.babyDragunLatest)
                {
                    babyDragunState.babyDragunLatest = instanceKey;
                    RetireBabyDragunView(terminal ? "terminal" : "replaced");
                    babyDragunView = next;
                }
            }
            else
            {
                // A Terminal is final, even when the first thing we saw was Terminal.
                // A duplicate re-issues its receipt; it never resets the pose clock.
                if (life.packet.Length != data.Length) return;
                for (int i = 0; i < data.Length; i++) if (life.packet[i] != data[i]) return;
            }

            if (!life.detached)
            {
                if (slot == mySlot)
                {
                    ulong key = ((ulong)life.ownerBinding << 32) | companionKey;
                    PlayerOrbital orbital;
                    if (!babyDragunState.babyDragunOrbitals.TryGetValue(key, out orbital) && life.ownerBinding == LocalOriginBinding())
                    {
                        foreach (LocalCompanion entry in companionLocalLive)
                            if (entry.key == companionKey) { orbital = entry.target as PlayerOrbital; break; }
                        if (orbital == null) return; // No evidence yet: do not acknowledge the owner's detach.
                    }
                    if (orbital != null && orbital.GetComponent<BabyDragunController>() != null)
                    {
                        if (orbital.Owner == null) return; // Retry the fact, not a partial detach.
                        if (orbital.Owner.orbitals.Contains(orbital))
                        {
                            GameObject root = orbital.gameObject;
                            orbital.DecoupleBabyDragun();
                            root.SetActive(false);
                            UnityEngine.Object.Destroy(root);
                        }
                    }
                    babyDragunState.babyDragunOrbitals.Remove(key);
                }
                else if (life.ownerBinding == BabyDragunOwnerBinding(slot))
                    RetireBabyDragunProxy(slot, companionKey);
                life.detached = true;
            }
            // Unchanged 0xF4 shape in the reverse direction. This echoes the fact,
            // not an inferred pose receipt or the transport's send result.
            SendWorldPacket(life.packet, manualPeer);
        }

        private BabyDragunView BuildBabyDragunView(byte[] birth)
        {
            int itemId = pickupWireMap != null ? pickupWireMap.FromWirePickupId(BabyDragunWire.ReadItemId(birth)) : -1;
            int segmentCount = BabyDragunWire.ReadSegmentCount(birth);
            int roomX = BitConverter.ToInt32(birth, BabyDragunWire.BirthRoomXOffset);
            int roomY = BitConverter.ToInt32(birth, BabyDragunWire.BirthRoomYOffset);
            PickupObject pickup = itemId > 0 ? PickupObjectDatabase.GetById(itemId) : null;
            PlayerOrbitalItem item = pickup as PlayerOrbitalItem;
            if (item == null || item.OrbitalPrefab == null)
            {
                if (++babyDragunState.babyDragunBuildRejected <= 8)
                    LogBoth("BABY613 client source rejected item=" + itemId);
                return null;
            }
            PlayerOrbital orbitalPrefab = item.OrbitalPrefab;
            BabyDragunController source = orbitalPrefab.GetComponent<BabyDragunController>();
            if (source == null || source.Segments == null || source.HeadAnimator == null
                || source.HeadAnimator.sprite == null || source.Segments.Count != segmentCount)
            {
                if (++babyDragunState.babyDragunBuildRejected <= 8)
                    LogBoth("BABY613 client prefab mismatch item=" + itemId);
                return null;
            }
            GameObject root = new GameObject("EtgmBabyDragun_" + BitConverter.ToUInt32(birth, 12));
            tk2dSprite[] sprites = new tk2dSprite[segmentCount + 1];
            sprites[0] = CreateBabyDragunSprite(source.HeadAnimator.sprite, "head");
            if (sprites[0] != null)
            {
                sprites[0].transform.SetParent(root.transform, true);
                sprites[0].automaticallyManagesDepth = false;
            }
            for (int index = 0; index < segmentCount; index++)
            {
                tk2dBaseSprite segment = source.Segments[index] != null
                    ? source.Segments[index].GetComponent<tk2dBaseSprite>() : null;
                if (segment == null)
                {
                    UnityEngine.Object.Destroy(root);
                    if (++babyDragunState.babyDragunBuildRejected <= 8) LogBoth("BABY613 client segment source missing");
                    return null;
                }
                sprites[index + 1] = CreateBabyDragunSprite(segment, "segment_" + index);
                if (sprites[index + 1] != null)
                {
                    sprites[index + 1].transform.SetParent(root.transform, true);
                    sprites[index + 1].automaticallyManagesDepth = false;
                }
            }
            BabyDragunView view = new BabyDragunView();
            view.instanceKey = BitConverter.ToUInt32(birth, BabyDragunWire.InstanceKeyOffset);
            view.companionKey = BitConverter.ToUInt32(birth, BabyDragunWire.CompanionKeyOffset);
            view.sequence = BitConverter.ToUInt32(birth, BabyDragunWire.SequenceOffset);
            view.ownerSlot = birth[BabyDragunWire.OwnerSlotOffset];
            view.segmentCount = segmentCount;
            view.roomX = roomX;
            view.roomY = roomY;
            view.root = root;
            view.sprites = sprites;
            root.SetActive(false);
            view.hidden = true;
            view.lastPoseAt = Time.unscaledTime;
            return view;
        }

        private static tk2dSprite CreateBabyDragunSprite(tk2dBaseSprite source, string name)
        {
            GameObject go = new GameObject(name);
            go.layer = source.gameObject.layer;
            tk2dSprite sprite = tk2dSprite.AddComponent(go, source.Collection, source.spriteId);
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
                sprite.usesOverrideMaterial = true;
                sprite.renderer.sharedMaterial = source.renderer.sharedMaterial;
            }
            return sprite;
        }

        private bool ApplyBabyDragunPose(BabyDragunView view, byte[] packet)
        {
            int count = BabyDragunWire.ReadPartCount(packet);
            if (view == null || view.sprites == null || count != view.sprites.Length) return false;
            BabyDragunPart[] parts = view.parts;
            for (int partIndex = 0; partIndex < count; partIndex++)
            {
                BabyDragunPart part = BabyDragunWire.ReadPart(packet, partIndex);
                parts[part.Index] = part;
            }
            for (int index = 0; index < count; index++)
            {
                tk2dSprite sprite = view.sprites[index];
                BabyDragunPart part = parts[index];
                if (sprite == null || part.SpriteId >= sprite.Collection.spriteDefinitions.Length) return false;
            }
            for (int index = 0; index < count; index++)
            {
                tk2dSprite sprite = view.sprites[index];
                BabyDragunPart part = parts[index];
                if (sprite.spriteId != part.SpriteId) sprite.SetSprite(part.SpriteId);
                sprite.transform.position = new Vector3(part.X, part.Y, part.Z);
                sprite.transform.rotation = Quaternion.Euler(0f, 0f, part.Angle);
                sprite.transform.localScale = new Vector3(part.ScaleX, part.ScaleY, 1f);
                sprite.HeightOffGround = part.HeightOffGround;
                sprite.FlipX = (part.Flags & BabyDragunWire.FlagFlipX) != 0;
                sprite.FlipY = (part.Flags & BabyDragunWire.FlagFlipY) != 0;
                sprite.renderer.enabled = (part.Flags & BabyDragunWire.FlagVisible) != 0;
            }
            UpdateBabyDragunViewRoom(view);
            return true;
        }

        private void RetireBabyDragunProxy(byte slot, uint companionKey)
        {
            Dictionary<uint, CompanionProxy> map;
            if (!companionProxies.TryGetValue(slot, out map)) return;
            CompanionProxy proxy;
            if (map.TryGetValue(companionKey, out proxy))
                DestroyCompanionProxy(map, companionKey, proxy, "baby converted");
            if (map.Count == 0) companionProxies.Remove(slot);
        }

        private void EndBabyDragunHost(BabyDragunHost host, string reason)
        {
            if (host == null) return;
            if (babyDragunHost == host) babyDragunHost = null;
            if (!BabyDragunScopeCurrent()) return;
            uint sequence = ++host.sequence;
            if (sequence == 0) sequence = ++host.sequence;
            host.life.packet = BabyDragunWire.BuildTerminal(sequence, host.instanceKey, host.companionKey,
                host.ownerSlot, BabyDragunWire.Revision);
            Array.Clear(host.life.receipts, 0, host.life.receipts.Length);
            ServiceBabyDragunFacts();
            LogBoth("BABY613 host ended instance=" + host.instanceKey + " reason=" + reason);
        }

        private void RetireBabyDragunHost(string reason)
        {
            BabyDragunHost host = babyDragunHost;
            if (host == null) return;
            EndBabyDragunHost(host, reason);
        }

        private void RetireBabyDragunView(string reason)
        {
            BabyDragunView view = babyDragunView;
            if (view == null) return;
            babyDragunView = null;
            if (view.root != null)
            {
                view.root.SetActive(false);
                UnityEngine.Object.Destroy(view.root);
            }
            LogBoth("BABY613 client view retired instance=" + view.instanceKey + " reason=" + reason);
        }

        private void ClearBabyDragun()
        {
            babyDragunState.babyDragunCapture = null;
            babyDragunState.existingNativeBabyDragun = null;
            babyDragunPrefabChecks.Clear();
            EnsureBabyDragunScope();
            RetireBabyDragunHost("clear");
            RetireBabyDragunView("clear");
        }

        private bool IsBabyDragunPrefab(GameObject prefab)
        {
            float now = Time.unscaledTime;
            BabyDragunController controller;
            if (!babyDragunPrefabChecks.TryGet(prefab, now, out controller))
            {
                controller = prefab.GetComponent<BabyDragunController>();
                babyDragunPrefabChecks.Record(prefab, controller, now);
            }
            return controller != null;
        }
    }
}
