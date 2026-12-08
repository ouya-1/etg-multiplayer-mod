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
            public int itemId;
            public uint companionKey;
            public byte ownerSlot;
        }

        private sealed class BabyDragunHost
        {
            public BabyDragunController controller;
            public uint instanceKey;
            public uint companionKey;
            public uint sequence;
            public int itemId;
            public int floor;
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
            public bool hidden;
        }

        private BabyDragunCapture babyDragunCapture;
        private BabyDragunHost babyDragunHost;
        private BabyDragunView babyDragunView;
        private BabyDragunController existingNativeBabyDragun;
        private readonly SceneAssetCache<GameObject, BabyDragunController> babyDragunPrefabChecks =
            new SceneAssetCache<GameObject, BabyDragunController>();
        private uint babyDragunNextInstance;
        private int babyDragunMissingIdentity;
        private int babyDragunBuildRejected;

        private void CaptureConvertedBabyDragun(BabyDragunController baby)
        {
            babyDragunCapture = null;
            if (IsClient || !hosting || baby == null) return;
            BabyDragunCapture capture = new BabyDragunCapture();
            capture.orbital = baby.GetComponent<PlayerOrbital>();
            if (capture.orbital == null)
            {
                if (babyDragunMissingIdentity++ < 3) LogBoth("BABY613 capture skipped: no PlayerOrbital");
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
                    capture.itemId = proxy.itemId;
                    // 副本没有本地库存，只借同步Decouple的上下文；postfix恢复，不能借到OnDestroy去重排主机orbitals。
                    babyDragunOrbitalOwnerField.SetValue(capture.orbital, GameManager.Instance.PrimaryPlayer);
                    babyDragunCapture = capture;
                    return;
                }
            if (capture.orbital != null && capture.orbital.SourceItem != null)
                capture.itemId = capture.orbital.SourceItem.PickupObjectId;
            capture.ownerSlot = (byte)CompanionOwnerSlot();
            capture.companionKey = 0;
            for (int index = 0; index < companionLocalLive.Count; index++)
            {
                LocalCompanion entry = companionLocalLive[index];
                if (entry.target != capture.orbital) continue;
                capture.itemId = entry.itemId;
                capture.companionKey = entry.key;
                break;
            }
            babyDragunCapture = capture;
        }

        private void RegisterConvertedBabyDragun(BabyDragunController baby)
        {
            BabyDragunCapture capture = babyDragunCapture;
            babyDragunCapture = null;
            if (capture != null && capture.remoteProxy != null)
                babyDragunOrbitalOwnerField.SetValue(capture.orbital, capture.owner);
            if (IsClient || !hosting || baby == null || capture == null) return;
            if (!sessionStarted || hostFloorCounter <= 0)
            {
                if (babyDragunMissingIdentity++ < 3)
                    LogBoth("BABY613 capture skipped: session=" + sessionStarted + " floor=" + hostFloorCounter);
                return;
            }
            int wireItem = pickupWireMap != null ? pickupWireMap.ToWirePickupId(capture.itemId) : -1;
            if (wireItem <= 0 || capture.companionKey == 0 || capture.ownerSlot > 3 || baby.Segments == null
                || baby.Segments.Count < 1 || baby.Segments.Count > BabyDragunWire.MaxSegments)
            {
                if (babyDragunMissingIdentity++ < 3)
                    LogBoth("BABY613 capture skipped: item=" + capture.itemId + " companion="
                        + capture.companionKey + " owner=" + capture.ownerSlot + " segments="
                        + (baby.Segments == null ? 0 : baby.Segments.Count));
                return;
            }
            DraGunController parent = baby.Parent;
            if (parent == null || parent.aiActor == null || parent.aiActor.ParentRoom == null
                || capture.orbital == null) return;
            if (capture.remoteProxy != null)
            {
                foreach (MonoBehaviour animator in capture.remoteProxy.babyAnimations) animator.enabled = true;
                // 转换后这是原生敌人，不再受同伴可见性位支配：提前提升时若最后一拍是隐藏，
                // 这里不恢复就会整场隐形（之后同伴记录已按交接身份跳过）。
                SetCompanionProxyVisible(capture.remoteProxy, true);
                // 对象已归 Boss：退休表项走共用的"已提升不销毁"分支。
                RetireBabyDragunProxy(capture.ownerSlot, capture.companionKey);
            }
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
            host.instanceKey = ++babyDragunNextInstance;
            host.companionKey = capture.companionKey;
            host.itemId = capture.itemId;
            host.ownerSlot = capture.ownerSlot;
            host.floor = hostFloorCounter;
            host.roomX = parent.aiActor.ParentRoom.area.basePosition.x;
            host.roomY = parent.aiActor.ParentRoom.area.basePosition.y;
            babyDragunHost = host;
            byte[] birth = BabyDragunWire.BuildBirth(++host.sequence, host.instanceKey, host.companionKey,
                wireItem, baby.Segments.Count, host.roomX, host.roomY, host.ownerSlot, BabyDragunWire.Revision);
            if (birth == null || !BroadcastWorldPacket(birth))
            {
                babyDragunHost = null;
                return;
            }
            SendBabyDragunPose(host);
            LogBoth("BABY613 converted host instance=" + host.instanceKey + " companion=" + host.companionKey
                + " item=" + host.itemId + " segments=" + baby.Segments.Count);
        }

        private void TickBabyDragun()
        {
            if (IsClient)
            {
                BabyDragunView view = babyDragunView;
                if (!sessionStarted || view == null) return;
                if (view.root == null)
                {
                    RetireBabyDragunView("view lost");
                    return;
                }
                UpdateBabyDragunViewRoom(view);
                return;
            }
            BabyDragunHost host = babyDragunHost;
            if (host == null) return;
            if (!sessionStarted || !hosting || host.floor != hostFloorCounter)
            {
                EndBabyDragunHost(host, "session or floor");
                return;
            }
            if (host.controller == null)
            {
                EndBabyDragunHost(host, "destroyed");
                return;
            }
            if (Time.unscaledTime >= host.nextPoseAt) SendBabyDragunPose(host);
        }

        private void PrepareRemoteBabyDragun()
        {
            if (IsClient || !hosting || !sessionStarted || babyDragunHost != null) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null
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
                    if (existingNativeBabyDragun == null || !existingNativeBabyDragun.gameObject.activeInHierarchy)
                        existingNativeBabyDragun = UnityEngine.Object.FindObjectOfType<BabyDragunController>();
                    if (existingNativeBabyDragun != null) return;
                    GameObject previous = proxy.go;
                    // 与 BuildCompanionProxy 同语义：本 mod 自己实例化出来、代表远端玩家物品的对象，
                    // 不能借 AIActor.OnEnable 被主机登记成场上敌人（它若带 AIActor 会变成第四份敌兵）。
                    bool previousSpawningDummy = spawningDummy;
                    spawningDummy = true;
                    GameObject native;
                    try
                    {
                        native = (GameObject)UnityEngine.Object.Instantiate(prefab,
                            previous.transform.position, previous.transform.rotation);
                    }
                    finally { spawningDummy = previousSpawningDummy; }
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
            if (host == null || host.controller == null) return;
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
            byte[] pose = BabyDragunWire.BuildPose(++host.sequence, host.instanceKey, host.companionKey,
                host.parts, count, host.ownerSlot, BabyDragunWire.Revision);
            if (pose != null) BroadcastWorldPacket(pose);
            host.nextPoseAt = Time.unscaledTime + BabyDragunPoseInterval;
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
            if (!IsClient || !BabyDragunWire.Valid(data, BabyDragunWire.Revision)) return;
            uint instanceKey = BitConverter.ToUInt32(data, BabyDragunWire.InstanceKeyOffset);
            uint companionKey = BitConverter.ToUInt32(data, BabyDragunWire.CompanionKeyOffset);
            uint sequence = BitConverter.ToUInt32(data, BabyDragunWire.SequenceOffset);
            if (data[5] == BabyDragunWire.KindTerminal)
            {
                if (babyDragunView != null && babyDragunView.instanceKey == instanceKey
                    && babyDragunView.ownerSlot == data[BabyDragunWire.OwnerSlotOffset]
                    && babyDragunView.sequence < sequence) RetireBabyDragunView("terminal");
                RetireBabyDragunProxy(data[BabyDragunWire.OwnerSlotOffset], companionKey);
                return;
            }
            if (data[5] == BabyDragunWire.KindBirth)
            {
                if (babyDragunView != null && babyDragunView.instanceKey == instanceKey) return;
                BabyDragunView next = BuildBabyDragunView(data);
                if (next == null) return;
                RetireBabyDragunView("replaced");
                babyDragunView = next;
                if (data[BabyDragunWire.OwnerSlotOffset] == mySlot)
                    foreach (LocalCompanion entry in companionLocalLive)
                    {
                        PlayerOrbital orbital = entry.target as PlayerOrbital;
                        if (entry.key != companionKey || orbital == null) continue;
                        GameObject root = orbital.gameObject;
                        orbital.DecoupleBabyDragun();
                        UnityEngine.Object.Destroy(root);
                        break;
                    }
                RetireBabyDragunProxy(data[BabyDragunWire.OwnerSlotOffset], companionKey);
                return;
            }
            if (babyDragunView == null || babyDragunView.instanceKey != instanceKey
                || babyDragunView.companionKey != companionKey
                || babyDragunView.ownerSlot != data[BabyDragunWire.OwnerSlotOffset]
                || babyDragunView.sequence >= sequence) return;
            if (!ApplyBabyDragunPose(babyDragunView, data)) return;
            babyDragunView.sequence = sequence;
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
                if (++babyDragunBuildRejected <= 8)
                    LogBoth("BABY613 client source rejected item=" + itemId);
                return null;
            }
            PlayerOrbital orbitalPrefab = item.OrbitalPrefab;
            BabyDragunController source = orbitalPrefab.GetComponent<BabyDragunController>();
            if (source == null || source.Segments == null || source.HeadAnimator == null
                || source.HeadAnimator.sprite == null || source.Segments.Count != segmentCount)
            {
                if (++babyDragunBuildRejected <= 8)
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
                    if (++babyDragunBuildRejected <= 8) LogBoth("BABY613 client segment source missing");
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
            BabyDragunPart[] parts = new BabyDragunPart[count];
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
            byte[] terminal = BabyDragunWire.BuildTerminal(++host.sequence, host.instanceKey, host.companionKey,
                host.ownerSlot, BabyDragunWire.Revision);
            if (terminal != null) BroadcastWorldPacket(terminal);
            if (babyDragunHost == host) babyDragunHost = null;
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
            if (view.root != null) UnityEngine.Object.Destroy(view.root);
            LogBoth("BABY613 client view retired instance=" + view.instanceKey + " reason=" + reason);
        }

        private void ClearBabyDragun()
        {
            babyDragunCapture = null;
            existingNativeBabyDragun = null;
            babyDragunPrefabChecks.Clear();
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
