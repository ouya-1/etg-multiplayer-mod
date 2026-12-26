using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;
using PickupHighlightCandidate = EtgMultiplayer.EtgMultiplayerPlugin.PickupHighlightCandidate;

namespace EtgMultiplayer
{
    // #375（合并 #294/#295/#296）：地面掉落物、奖励台、商店三处的**统一候选枚举**。
    //
    // 三张子票的根因是同一个：`CollectPickupHighlightCandidates` 只扫 `StaticReferenceManager.AllDebris`
    // 里带 `PickupObject` 的那些，于是
    //   * #294：枪被丢出去时 `Gun.DropGun`（decompiled/Gun.cs:2505-2555）先 `SpawnProjectile("ThrownGunProjectile")`、
    //     再 `Projectile.BecomeDebris`（decompiled/Projectile.cs:1558-1575）给**弹丸的 gameObject**
    //     挂 `DebrisObject`，枪自己是那个对象的**子物体**——`d.GetComponent<PickupObject>()` 取不到；
    //   * #295：奖励台把货放在 `RewardPedestal.contents`，画面是私有字段 `m_itemDisplaySprite`
    //     （decompiled/RewardPedestal.cs:301-311），根本不进 `AllDebris`；
    //   * #296：商店货架是 `ShopItemController.item` + 自己的 `sprite`（decompiled/ShopItemController.cs:16/184），
    //     同样不进 `AllDebris`。
    //
    // 这里只补**来源**，判定口径一个字不改：同一套 2.5f 半径、同一套"真的画得出来"可见性、
    // 同一条同房间规则、同一份排序（最近优先 + InstanceID 稳定序），描边与左侧面板仍然只读这一个"选中"。
    //
    // 枚举方式（性能相关，别改成 `FindObjectsOfType`）：本文件每秒跑 20 次（`PickupHighlightScanInterval`）。
    // 奖励台与商店条目都通过 `RoomHandler.RegisterInteractable` 登记在房间自己的可交互表里
    // （`decompiled/RewardPedestal.cs:181`、`decompiled/BaseShopController.cs:1011/1150`、
    // `decompiled/ShopController.cs:226/282`），所以直接读 `room.GetRoomInteractables()`
    // （`decompiled/Dungeonator/RoomHandler.cs:3863-3866`，一个 `List` 的只读视图）就够了。
    // 绝不用 `room.GetComponentsAbsoluteInRoom<T>()`：它是 `FindObjectsOfType<T>` 全场景扫描
    // （`decompiled/Dungeonator/RoomHandler.cs:1871-1880`），20Hz 跑不起。
    //
    // 三处都**只读**：不写可见性、不改价格、不触发交互、不改拾取归属；本文件零协议、零广播。
    internal sealed class NativePickupSourceScanner
    {
        internal void Collect(Vector2 position, RoomHandler room, float reach,
            List<PickupHighlightCandidate> candidates, PickupHighlightScanCore counters)
        {
            int hits = 0;
            CollectGroundPickupCandidates(position, room, reach, ref hits, candidates, counters);
            CollectRoomPickupCandidates(position, room, reach, ref hits, candidates, counters);
            DedupePickupHighlightCandidates(candidates);
        }

        private static readonly FieldInfo PedestalDisplaySprite =
            AccessTools.Field(typeof(RewardPedestal), "m_itemDisplaySprite");

        // 地面：从 `DebrisObject` 取真实拾取物。#294 的补法是——取不到时看**子物体**上的
        // `PickupObject`（丢枪就是这种形态），并按"子物体自身是否被画出来"复用同一套可见性。
        private static void CollectGroundPickupCandidates(Vector2 position, RoomHandler room, float reach,
            ref int hits, List<PickupHighlightCandidate> candidates, PickupHighlightScanCore counters)
        {
            List<DebrisObject> debris;
            try { debris = StaticReferenceManager.AllDebris; }
            catch (Exception) { return; }
            if (debris == null) return;
            counters.SetDebrisCount(debris.Count);
            for (int i = 0; i < debris.Count; i++)
            {
                DebrisObject d = debris[i];
                // `IsPickupObject` 是字段读取（`decompiled/DebrisObject.cs:213`），先拿它把绝大多数纯残渣
                // （弹壳/碎屑）挡在距离计算之前；距离又挡在 `gameObject`/renderer 这些原生调用之前。
                if (d == null || !d.IsPickupObject) continue;
                tk2dBaseSprite drawn = d.sprite;
                bool hasChildMesh = false;
                // #20261129-12: HealPlayerItem (e.g. Orange) disables root sprite.renderer in LateUpdate
                // and renders via a child 3D MeshRenderer / SimpleSpriteRotator. Check child tk2d sprites
                // first, then fall back to root sprite when an active child Renderer is drawing the item.
                if (drawn == null || !PickupHighlightDrawn(drawn))
                {
                    tk2dBaseSprite childSprite = ChildDrawnSpriteOf(d.transform);
                    if (childSprite != null) drawn = childSprite;
                    else if (d.sprite != null && HasDrawnChildRenderer(d.transform, d.sprite.renderer))
                    {
                        drawn = d.sprite;
                        hasChildMesh = true;
                    }
                    else continue;
                }
                Vector2 where = drawn.WorldCenter;
                float squared = (position - where).sqrMagnitude;
                if (squared > reach) continue;
                GameObject go = d.gameObject;
                if (go == null || !go.activeInHierarchy) continue;
                PickupObject pickup = d.GetComponent<PickupObject>();
                if (pickup == null)
                {
                    // #294：碎片父级本身不是拾取物，真正的枪在子级。只在父级确实是「会画的拾取碎片」时
                    // 才去看子物体，避免把纯残渣的子物体也算成候选。
                    pickup = ChildPickupOf(d);
                    if (pickup == null) continue;
                    counters.NoteChildGun();
                }
                if (!EtgMultiplayerPlugin.PickupHighlightIncludeCurrency && pickup is CurrencyPickup) continue;
                if (!pickup.gameObject.activeInHierarchy) continue;
                // #20261129-12: HealPlayerItem (e.g. Orange) hides its 2D sprite renderer while rendering
                // a child 3D mesh; keep pickup.sprite as the panel icon when a child renderer is active.
                tk2dBaseSprite itemSprite = pickup.sprite;
                if (!PickupHighlightDrawn(itemSprite))
                {
                    if (PickupHighlightDrawn(drawn)) itemSprite = drawn;
                    else
                    {
                        tk2dBaseSprite childPickupSprite = ChildDrawnSpriteOf(pickup.transform);
                        if (childPickupSprite != null) itemSprite = childPickupSprite;
                        else if (hasChildMesh && pickup.sprite != null) itemSprite = pickup.sprite;
                        else continue;
                    }
                }
                if (itemSprite == null) continue;
                if (!PickupHighlightSameRoom(where, room)) continue;
                AddPickupHighlightCandidate(candidates, pickup, itemSprite, pickup as IPlayerInteractable,
                    d.GetInstanceID(), squared);
                hits++;
            }
            counters.AddGroundHits(hits);
        }

        private static readonly Stack<List<tk2dBaseSprite>> childSprites = new Stack<List<tk2dBaseSprite>>();
        private static readonly Stack<List<Renderer>> childRenderers = new Stack<List<Renderer>>();

        private static tk2dBaseSprite ChildDrawnSpriteOf(Transform root)
        {
            if (root == null) return null;
            var sprites = childSprites.Count == 0 ? new List<tk2dBaseSprite>() : childSprites.Pop();
            try
            {
                root.GetComponentsInChildren<tk2dBaseSprite>(false, sprites);
                for (int index = 0; index < sprites.Count; index++)
                    if (PickupHighlightDrawn(sprites[index])) return sprites[index];
                return null;
            }
            finally
            {
                sprites.Clear();
                childSprites.Push(sprites);
            }
        }

        internal static bool HasDrawnChildRenderer(Transform root, Renderer exclude)
        {
            if (root == null) return false;
            var renderers = childRenderers.Count == 0 ? new List<Renderer>() : childRenderers.Pop();
            try
            {
                root.GetComponentsInChildren<Renderer>(false, renderers);
                for (int index = 0; index < renderers.Count; index++)
                {
                    Renderer renderer = renderers[index];
                    if (renderer == null || renderer == exclude || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                    if (!(renderer is MeshRenderer || renderer is SkinnedMeshRenderer)) continue;
                    string childName = renderer.gameObject.name ?? "";
                    if (childName == "BraveOutlineSprite"
                        || childName.IndexOf("Shadow", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    return true;
                }
                return false;
            }
            finally
            {
                renderers.Clear();
                childRenderers.Push(renderers);
            }
        }

        // 丢枪形态：`DebrisObject` 在弹丸上，枪是子物体且自带 `PickupObject` + 自己的 sprite。
        // 取不到就返回 null（不猜）；多个直接子拾取物时也返回 null（歧义不猜）。
        private static PickupObject ChildPickupOf(DebrisObject debris)
        {
            Transform root = debris.transform;
            if (root == null) return null;
            PickupObject found = null;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (child == null) continue;
                PickupObject pickup = child.GetComponent<PickupObject>();
                if (pickup == null || (pickup.sprite == null && ChildDrawnSpriteOf(child) == null)) continue;
                if (found != null && found != pickup) return null;
                found = pickup;
            }
            return found;
        }

        // #295 + #296：奖励台与商店货架共用**一趟**房间可交互表遍历（都是 `room.RegisterInteractable` 登记过的）。
        // 一趟而不是两趟，是因为这张表里绝大多数是别的东西（拾取物、NPC、传送门），遍历一次就分完类最省。
        private static void CollectRoomPickupCandidates(Vector2 position, RoomHandler room, float reach,
            ref int hits, List<PickupHighlightCandidate> candidates, PickupHighlightScanCore counters)
        {
            ReadOnlyCollection<IPlayerInteractable> items;
            try { items = room.GetRoomInteractables(); }
            catch (Exception) { return; }
            if (items == null) return;
            for (int i = 0; i < items.Count; i++)
            {
                CollectPedestalPickup(items[i] as RewardPedestal, position, room, reach, ref hits, candidates, counters);
                CollectShopPickup(items[i] as ShopItemController, position, room, reach, ref hits, candidates, counters);
            }
        }

        // #295：奖励台上真的摆着的那件。显示 sprite 是私有字段 `m_itemDisplaySprite`；`contents` 是
        // 数据源。两者都在、且显示 sprite 真的画出来才算候选——`contents` 有而画面没摆出来（还没配置、
        // 已被拿走）时不显示，免得面板提示一件玩家根本看不到的东西。
        private static void CollectPedestalPickup(RewardPedestal pedestal, Vector2 position, RoomHandler room,
            float reach, ref int hits, List<PickupHighlightCandidate> candidates, PickupHighlightScanCore counters)
        {
            if (pedestal == null) return;
            if (pedestal.gameObject == null || !pedestal.gameObject.activeInHierarchy) return;
            if (pedestal.pickedUp) return;
            PickupObject contents = pedestal.contents;
            if (contents == null || contents.sprite == null) return;
            tk2dBaseSprite shown = PedestalDisplaySprite != null
                ? PedestalDisplaySprite.GetValue(pedestal) as tk2dBaseSprite : null;
            // 显示 sprite 还没建出来 = 这一帧画面上没有那件东西；兜底支持 3D 子渲染器道具（如 Orange）。
            if (shown == null || (!PickupHighlightDrawn(shown) && !HasDrawnChildRenderer(shown.transform, shown.renderer))) return;
            counters.SeePedestal();
            Vector2 where = shown.WorldCenter;
            float squared = (position - where).sqrMagnitude;
            if (squared > reach) return;
            if (!EtgMultiplayerPlugin.PickupHighlightIncludeCurrency && contents is CurrencyPickup) return;
            if (!PickupHighlightSameRoom(where, room)) return;
            // 内容来自 `contents`，可见性与位置来自台上的展示 sprite；候选身份是台子（两座台子同款时不会并成一件）。
            AddPickupHighlightCandidate(candidates, contents, shown, pedestal, pedestal.GetInstanceID(), squared);
            hits++;
            counters.HitPedestal();
        }

        // #296：商店货架。`ShopItemController.item` 是货，`sprite` 是摆出来的样子；
        // `Acquired`（`pickedUp`）为真表示这格已经卖出/拿走，不再提示。
        private static void CollectShopPickup(ShopItemController shopItem, Vector2 position, RoomHandler room,
            float reach, ref int hits, List<PickupHighlightCandidate> candidates, PickupHighlightScanCore counters)
        {
            if (shopItem == null) return;
            if (shopItem.gameObject == null || !shopItem.gameObject.activeInHierarchy) return;
            if (shopItem.Acquired) return;
            PickupObject item = shopItem.item;
            if (item == null || item.sprite == null) return;
            tk2dBaseSprite shown = shopItem.sprite;
            if (shown == null || (!PickupHighlightDrawn(shown) && !HasDrawnChildRenderer(shown.transform, shown.renderer))) return;
            counters.SeeShop();
            Vector2 where = shown.WorldCenter;
            float squared = (position - where).sqrMagnitude;
            if (squared > reach) return;
            if (!EtgMultiplayerPlugin.PickupHighlightIncludeCurrency && item is CurrencyPickup) return;
            if (!PickupHighlightSameRoom(where, room)) return;
            // 内容来自 `item`，可见性与位置来自货位自己的 sprite；候选身份是货位（同款在两格卖是两件）。
            AddPickupHighlightCandidate(candidates, item, shown, shopItem, shopItem.GetInstanceID(), squared);
            hits++;
            counters.HitShop();
        }

        // 可见性判据与地面路径**逐条相同**（见文件头"可见"的口径）：renderer 在、alpha 不透明。
        internal static bool PickupHighlightDrawn(tk2dBaseSprite sprite)
        {
            return sprite != null && sprite.renderer != null && sprite.renderer.enabled
                && sprite.color.a > EtgMultiplayerPlugin.PickupHighlightMinAlpha;
        }

        // 同房间这条与既有"靠近"语义一致（`src/EtgMultiplayerSharing.cs:39/85-95`）：隔壁房间里隔着墙的
        // 掉落物不该亮。注意：这不等于"墙后/屏幕外"判定（原生没有那种判定）。
        private static bool PickupHighlightSameRoom(Vector2 where, RoomHandler room)
        {
            if (room == null) return false;
            RoomHandler pickupRoom = where.GetAbsoluteRoom();
            if (pickupRoom == null) return false;
            return EtgMultiplayerPlugin.NativePickupRoomsMatch(room, pickupRoom);
        }

        // 唯一的入列口：内容 / 实际展示 / 原生可交互对象 / 候选身份 / 平方距离，五件一起填。
        private static void AddPickupHighlightCandidate(List<PickupHighlightCandidate> candidates, PickupObject pickup, tk2dBaseSprite sprite,
            IPlayerInteractable native, int instanceId, float squared)
        {
            PickupHighlightCandidate entry;
            entry.pickup = pickup;
            entry.sprite = sprite;
            entry.native = native;
            entry.distanceSquared = squared;
            entry.instanceId = instanceId;
            candidates.Add(entry);
        }

        // 每次只按本轮展示来源的 ID 去重；复用容量，不保留拾取物或房间引用。
        private readonly HashSet<int> pickupHighlightSeenIds = new HashSet<int>();

        private void DedupePickupHighlightCandidates(List<PickupHighlightCandidate> candidates)
        {
            int count = candidates.Count;
            if (count < 2) return;
            pickupHighlightSeenIds.Clear();
            int write = 0;
            for (int read = 0; read < count; read++)
            {
                PickupHighlightCandidate candidate = candidates[read];
                if (!pickupHighlightSeenIds.Add(candidate.instanceId)) continue;
                candidates[write++] = candidate;
            }
            if (write < count) candidates.RemoveRange(write, count - write);
        }
    }
}
