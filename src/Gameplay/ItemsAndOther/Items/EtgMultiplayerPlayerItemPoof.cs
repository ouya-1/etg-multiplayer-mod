// #640/#647/#660 捕获端 + 运行端：玩家道具的一次性世界特效。
//
// 生产者身份用**引用相等 + 来源白名单**钉住，不靠名字形状猜：
//   `PlayEffectOnActor` 的 postfix 观察非 attached、非 hitbox 的已完成调用，
//   从原返回实例读取最终世界位置，不重算 offset、锚点或量化；
//   再从**当前玩家身上**的道具实例里找"哪个公开 GameObject 字段的引用正好等于 effect"。
//   命中还必须落在本票的原生来源里（`BlinkPassiveItem.BlinkpoofVfx` /
//   `ConsumableStealthItem.poofVfx`、`MachoBraceItem.DustUpVFX/BurstVFX`），否则丢弃并计数。
//
//   为什么要有白名单：同一个调用形状在原生里有 13 处，其中 `BankBagItem.DropVFX`
//   也会打在**玩家**身上。只按引用相等识别会把硬币包洒币的 VFX 一并同步出去 ——
//   那超出本通道的具名来源范围，也让票面判据变成一个"所有玩家 VFX"通道。
//   白名单只标识道具字段的资源，不据此推断原调用栈来自哪个协同处理器。
//
// 客机侧按同一个 itemId 从 `PickupObjectDatabase.GetById` 取同一件物品，反射同名字段，
// 拿到的 prefab 是同一份资源，先 `SpawnManager.SpawnVFX(prefab)` 一次，再写回记录的最终位置。
// 不跑 DoEffect、不改潜行位/碰撞/无敌、不碰 `OnDidUnstealthyAction` 之类的原生事件。
//
// 落点取原返回实例的 transform.position，包含 `GameActor.PlayEffectOnActor:923-950`
// 已完成的摆位；两种 Macho 资源分别缓存，不能只按物品 id 复用首个字段。
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int PlayerItemPoofQueueLimit = 32;
        private const int PlayerItemPoofLogLimit = 40;
        // 反射扫字段的缓存：per itemId → (字段名, FieldInfo)。物品类型是固定的，扫一次就够。
        private static readonly Dictionary<int, KeyValuePair<string, FieldInfo>[]> playerItemPoofFields
            = new Dictionary<int, KeyValuePair<string, FieldInfo>[]>();
        // KeyValuePair 的默认 ValueType 比较会在每次命中时装箱。
        private sealed class PlayerItemPoofComparer : IEqualityComparer<KeyValuePair<int, string>>
        {
            public bool Equals(KeyValuePair<int, string> x, KeyValuePair<int, string> y)
            {
                return x.Key == y.Key && x.Value == y.Value;
            }

            public int GetHashCode(KeyValuePair<int, string> key) { return key.Key ^ key.Value.GetHashCode(); }
        }

        private static readonly PlayerItemPoofComparer playerItemPoofComparer = new PlayerItemPoofComparer();
        private static readonly Dictionary<KeyValuePair<int, string>, GameObject> playerItemPoofPrefabs
            = new Dictionary<KeyValuePair<int, string>, GameObject>(playerItemPoofComparer);
        private static readonly Dictionary<KeyValuePair<int, string>, string> playerItemPoofLookupFailure
            = new Dictionary<KeyValuePair<int, string>, string>(playerItemPoofComparer);

        private readonly Queue<PlayerItemPoofWire.Record> playerItemPoofQueue
            = new Queue<PlayerItemPoofWire.Record>();
        private readonly Dictionary<int, PlayerVfxWindow> playerItemPoofSeen = new Dictionary<int, PlayerVfxWindow>();
        // GunSoul 的普通广播队列只保存内包，释放时会改用主机绑定。
        private struct HeldPlayerItemPoof
        {
            internal byte[] Packet;
            internal uint Binding;
            internal object ResetKey;
        }
        private readonly Queue<HeldPlayerItemPoof> heldPlayerItemPoofs = new Queue<HeldPlayerItemPoof>();
        // 实例期内共用序号；被校验拒绝的记录也消耗序号，只有入队后才累计捕获数。
        private sealed class ItemPoofCaptureCounterCore
        {
            private uint playerItemPoofNextSeq;
            private long playerItemPoofCaptured;

            internal uint AllocateSequence() { return ++playerItemPoofNextSeq; }
            internal void RecordEnqueued() { playerItemPoofCaptured++; }
        }

        private readonly ItemPoofCaptureCounterCore itemPoofCaptureCounter = new ItemPoofCaptureCounterCore();
        private sealed class PlayerItemPoofDisplayState
        {
            internal long playerItemPoofUnidentified, playerItemPoofQueueFull;
            internal long playerItemPoofSent, playerItemPoofSendFailed;
            internal long playerItemPoofReceived, playerItemPoofReplayed, playerItemPoofRejected;
            internal long playerItemPoofOwnSlot, playerItemPoofReplayFailures, playerItemPoofPrefabMissing;
            internal long playerItemPoofLogLines, playerItemPoofDuplicate;
        }

        private readonly PlayerItemPoofDisplayState playerItemPoofDisplayState = new PlayerItemPoofDisplayState();
        private sealed class PlayerItemPoofDisconnectedCountCore
        {
            private long playerItemPoofSendNotConnected;

            internal void RecordDisconnected(int recordCount)
            {
                playerItemPoofSendNotConnected += recordCount;
            }
        }

        private readonly PlayerItemPoofDisconnectedCountCore playerItemPoofDisconnects =
            new PlayerItemPoofDisconnectedCountCore();

        private void DiscardDisconnectedPlayerItemPoofs()
        {
            playerItemPoofDisconnects.RecordDisconnected(playerItemPoofQueue.Count);
            playerItemPoofQueue.Clear();
        }

        private static bool playerItemPoofHooksReady;
        private static MethodInfo playerItemPoofEffectMethod;

        private void InstallPlayerItemPoofHooks(Harmony harmony)
        {
            playerItemPoofHooksReady = false;
            playerItemPoofFields.Clear();
            playerItemPoofPrefabs.Clear();
            playerItemPoofLookupFailure.Clear();
            MethodInfo effect = AccessTools.Method(typeof(GameActor), "PlayEffectOnActor",
                new[] { typeof(GameObject), typeof(Vector3), typeof(bool), typeof(bool), typeof(bool) });
            if (effect == null)
                throw new MissingMemberException("GameActor.PlayEffectOnActor(GameObject,Vector3,bool,bool,bool)");
            playerItemPoofEffectMethod = effect;
            harmony.Patch(effect,
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerItemPoofPostfix"));
            playerItemPoofHooksReady = true;
            LogBoth("[item-poof] hooks ready target=" + effect.Name);
        }

        // 绝不抛异常穿透到原生这一帧。
        public static void PlayerItemPoofPostfix(GameActor __instance, GameObject effect,
            bool attached, bool useHitbox, GameObject __result)
        {
            if (!attached && !useHitbox)
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null || !playerItemPoofHooksReady || !plugin.sessionStarted) return;
                // 主机与客机都要捕获：R1 判据是"主客互换"——客机操作者翻滚/用烟幕弹时，
                // 主机和其余客机也要看到这两次 poof。客机走上行，主机收下后转发。
                if (!plugin.hosting && !plugin.IsClient) return;
                if (plugin.IsClient && plugin.mySlot <= 0) return;
                // 只捕获**本机自己那名玩家**。ghost 是剥了逻辑的视觉体、没有 PlayerController，
                // 所以本来也不会走到这里；这一句是为了挡住同进程里其它 PlayerController
                // （未来合作模式、原生 SecondaryPlayer）把自己的事件算到本槽位上。
                GameManager gm = GameManager.Instance;
                if (gm == null || gm.PrimaryPlayer == null
                    || !ReferenceEquals(gm.PrimaryPlayer, __instance)) return;
                try { plugin.CapturePlayerItemPoof(__instance, effect, __result.transform.position); }
                catch (Exception e) { plugin.PlayerItemPoofLog("capture failed: " + e.Message); }
            }
        }

        private void CapturePlayerItemPoof(GameActor actor, GameObject effect, Vector3 position)
        {
            PlayerController player = actor as PlayerController;
            if (player == null || effect == null) return;
            int itemId;
            string field;
            if (!PlayerItemPoofIdentify(player, effect, out itemId, out field))
            {
                playerItemPoofDisplayState.playerItemPoofUnidentified++;
                return;
            }
            if (playerItemPoofQueue.Count >= PlayerItemPoofQueueLimit)
            {
                playerItemPoofQueue.Dequeue();
                playerItemPoofDisplayState.playerItemPoofQueueFull++;
            }
            PlayerItemPoofWire.Record record;
            record.itemId = (uint)itemId;
            record.eventSeq = itemPoofCaptureCounter.AllocateSequence();
            record.field = field;
            record.x = position.x;
            record.y = position.y;
            record.z = position.z;
            if (!PlayerItemPoofWire.ValidRecord(record))
            {
                playerItemPoofDisplayState.playerItemPoofUnidentified++;
                return;
            }
            playerItemPoofQueue.Enqueue(record);
            itemPoofCaptureCounter.RecordEnqueued();
            PlayerItemPoofLog("capture item=" + itemId + " field=" + field + " seq=" + record.eventSeq
                + " at=" + record.x.ToString("0.000") + "," + record.y.ToString("0.000"));
        }

        // 在**当前玩家自己**的被动道具与主动道具里找引用相等的那个 GameObject 字段。
        // 只认公开实例 GameObject 字段；值必须非空且引用相等。
        private static bool PlayerItemPoofIdentify(PlayerController player, GameObject effect,
            out int itemId, out string field)
        {
            itemId = 0;
            field = null;
            if (player.passiveItems != null)
                for (int i = 0; i < player.passiveItems.Count; i++)
                {
                    PassiveItem item = player.passiveItems[i];
                    if (item == null) continue;
                    if (PlayerItemPoofMatch(item, effect, out field))
                    {
                        itemId = PlayerItemPoofId(item);
                        return itemId > 0;
                    }
                }
            if (player.activeItems != null)
                for (int i = 0; i < player.activeItems.Count; i++)
                {
                    PlayerItem item = player.activeItems[i];
                    if (item == null) continue;
                    if (PlayerItemPoofMatch(item, effect, out field))
                    {
                        itemId = PlayerItemPoofId(item);
                        return itemId > 0;
                    }
                }
            field = null;
            return false;
        }

        // `PickupObjectId` 是克隆继承的本机模板号；入队保留本机号，组包时换成 wire ID。
        //
        // 这里**不能**再用 `PickupObjectDatabase.GetId(item)` 做交叉校验：那条实现是
        // `Objects.IndexOf(obj)`（`decompiled/ObjectDatabase.cs:9-12`），而玩家背包里放的是
        // `Instantiate` 出来的**克隆**（`PassiveItem.cs:301` → `PickupObject.Pickup` →
        // `PlayerController.AcquirePassiveItem(this)`，`PlayerController.cs:5207`），
        // 克隆不在 `Objects` 里 ⇒ IndexOf 恒 -1 ⇒ 校验恒失败 ⇒ 整条通道静默丢弃。
        private static int PlayerItemPoofId(PickupObject item)
        {
            return item.PickupObjectId > 0 ? item.PickupObjectId : 0;
        }

        // 三类道具的四个资源字段。`StealthOnReloadPressed.poofVfx` 字段同名但属 #228
        //（装填潜行），不在本票范围，故意不列。判据是"类型 + 字段"，不是字段名单独。
        private static readonly Dictionary<Type, string[]> playerItemPoofSources
            = new Dictionary<Type, string[]>
        {
            { typeof(BlinkPassiveItem), new[] { "BlinkpoofVfx" } },          // #640
            { typeof(ConsumableStealthItem), new[] { "poofVfx" } },          // #647
            { typeof(MachoBraceItem), new[] { "DustUpVFX", "BurstVFX" } },
            { typeof(TeleporterPrototypeItem), new[] { "TelefragVFXPrefab" } },
        };

        private static bool PlayerItemPoofMatch(PickupObject item, GameObject effect, out string field)
        {
            field = null;
            string[] allowed;
            if (!playerItemPoofSources.TryGetValue(item.GetType(), out allowed)) return false;
            int itemId = PlayerItemPoofId(item);
            if (itemId <= 0) return false;
            KeyValuePair<string, FieldInfo>[] fields;
            if (!playerItemPoofFields.TryGetValue(itemId, out fields))
            {
                List<KeyValuePair<string, FieldInfo>> found = new List<KeyValuePair<string, FieldInfo>>();
                Type type = item.GetType();
                FieldInfo[] all = type.GetFields(BindingFlags.Public | BindingFlags.Instance);
                for (int i = 0; i < all.Length; i++)
                {
                    FieldInfo candidate = all[i];
                    if (candidate.FieldType != typeof(GameObject)) continue;
                    if (Array.IndexOf(allowed, candidate.Name) < 0) continue;
                    found.Add(new KeyValuePair<string, FieldInfo>(candidate.Name, candidate));
                }
                fields = found.ToArray();
                playerItemPoofFields[itemId] = fields;
            }
            for (int i = 0; i < fields.Length; i++)
            {
                GameObject value;
                try { value = fields[i].Value.GetValue(item) as GameObject; }
                catch (Exception) { continue; }
                if (value == null || !ReferenceEquals(value, effect)) continue;
                field = fields[i].Key;
                return true;
            }
            return false;
        }

        // 客机：按 itemId 从数据库取同一件物品，再按 field 取序列化的特效资源。
        // 成功和失败都按这对键缓存，同一件物品的不同字段互不替代。
        private static GameObject PlayerItemPoofPrefab(int itemId, string field)
        {
            KeyValuePair<int, string> key = new KeyValuePair<int, string>(itemId, field);
            GameObject cached;
            if (playerItemPoofPrefabs.TryGetValue(key, out cached)) return cached;
            string failure;
            if (playerItemPoofLookupFailure.TryGetValue(key, out failure)) return null;
            GameObject resolved = null;
            try
            {
                PickupObject template = PickupObjectDatabase.GetById(itemId);
                // 接收端也要过同一张白名单：包是从对端来的，`itemId` + 任意公开 GameObject
                // 字段名不能被执行端当成"随便取一个 prefab 来生成"的通用入口。
                string[] allowed;
                if (template != null && playerItemPoofSources.TryGetValue(template.GetType(), out allowed)
                    && Array.IndexOf(allowed, field) >= 0)
                {
                    FieldInfo info = template.GetType().GetField(field,
                        BindingFlags.Public | BindingFlags.Instance);
                    if (info != null && info.FieldType == typeof(GameObject))
                        resolved = info.GetValue(template) as GameObject;
                }
            }
            catch (Exception e)
            {
                playerItemPoofLookupFailure[key] = e.GetType().Name;
                return null;
            }
            if (resolved == null)
            {
                playerItemPoofLookupFailure[key] = "field " + field + " empty";
                return null;
            }
            playerItemPoofPrefabs[key] = resolved;
            return resolved;
        }

        private int LocalPlayerItemPoofSlot()
        {
            return IsClient ? mySlot : 0;
        }

        // 每帧：有队列就发一包（≤MaxRecords 条）。无 ACK、不重传，失败如实计数。
        private void TickPlayerItemPoof()
        {
            while (heldPlayerItemPoofs.Count > 0)
            {
                HeldPlayerItemPoof held = heldPlayerItemPoofs.Peek();
                bool current = hosting && !IsClient && IsWorldSessionEnvelopeReady()
                    && gunSoulResetOwnership.MatchesPoofResetKey(held.ResetKey);
                if (current && gunSoulReset.frame.phase < 3) break;
                heldPlayerItemPoofs.Dequeue();
                Peer origin = current ? FindPeerBySlot(held.Packet[6]) : null;
                if (origin != null && origin.originBinding == held.Binding)
                    RelayWrappedPoseForOrigin(held.Packet, (ushort)hostFloorCounter, origin);
                else playerItemPoofDisconnects.RecordDisconnected(held.Packet[5]);
            }
            if (playerItemPoofQueue.Count == 0) return;
            if (!sessionStarted || sessionEpoch == 0 || wireSessionId == Guid.Empty
                || (IsClient && (mySlot <= 0 || !HasManualPeer)))
            {
                DiscardDisconnectedPlayerItemPoofs();
                return;
            }
            int count = playerItemPoofQueue.Count < PlayerItemPoofWire.MaxRecords
                ? playerItemPoofQueue.Count : PlayerItemPoofWire.MaxRecords;
            PlayerItemPoofWire.Record[] records = new PlayerItemPoofWire.Record[count];
            // Both native capture paths (including Teleporter telefrag) queue local item IDs.
            int ready = 0;
            for (int i = 0; i < count; i++)
            {
                PlayerItemPoofWire.Record record = playerItemPoofQueue.Dequeue();
                int wire = pickupWireMap != null ? pickupWireMap.ToWirePickupId((int)record.itemId) : -1;
                if (wire <= 0) { playerItemPoofDisplayState.playerItemPoofUnidentified++; continue; }
                record.itemId = (uint)wire;
                records[ready++] = record;
            }
            count = ready;
            if (count == 0) return;
            byte[] packet = PlayerItemPoofWire.Build((byte)LocalPlayerItemPoofSlot(), records, 0, count,
                ProtocolRevision);
            if (packet == null)
            {
                playerItemPoofDisplayState.playerItemPoofSendFailed += count;
                return;
            }
            if (IsClient)
            {
                SendResult result = TrySendWorldPacketToPeer(packet, manualPeer);
                if (result != SendResult.Sent && result != SendResult.BufferConsumed)
                {
                    playerItemPoofDisplayState.playerItemPoofSendFailed += count;
                    return;
                }
            }
            else if (!BroadcastWorldPacket(packet))
            {
                playerItemPoofDisconnects.RecordDisconnected(count);
                return;
            }
            playerItemPoofDisplayState.playerItemPoofSent += count;
        }

        private void HandlePlayerItemPoof(byte[] data)
        {
            if (!IsClient) return;
            byte ownerSlot;
            PlayerItemPoofWire.Record[] records;
            if (!PlayerItemPoofWire.TryRead(data, ProtocolRevision, out ownerSlot, out records))
            {
                playerItemPoofDisplayState.playerItemPoofRejected++;
                return;
            }
            if (ownerSlot == mySlot)
            {
                playerItemPoofDisplayState.playerItemPoofOwnSlot += records.Length;
                return;
            }
            Peer player;
            if (currentEnvelopeBinding == 0 || !remotePlayers.TryGetValue(ownerSlot, out player)
                || player.originBinding != currentEnvelopeBinding)
            {
                playerItemPoofDisplayState.playerItemPoofRejected++;
                return;
            }
            PlayerItemPoofReplay(records, ownerSlot, currentEnvelopeBinding);
        }

        // 主机收客机上行：本地先播，再按原绑定转发给其余客机。
        private void HandlePlayerItemPoofUplink(byte[] data, Peer connection)
        {
            if (!hosting || IsClient || connection == null) return;
            byte ownerSlot;
            PlayerItemPoofWire.Record[] records;
            if (!PlayerItemPoofWire.TryRead(data, ProtocolRevision, out ownerSlot, out records))
            {
                playerItemPoofDisplayState.playerItemPoofRejected++;
                return;
            }
            uint binding = currentEnvelopeBinding;
            if (ownerSlot != connection.assignedSlot || binding == 0 || binding != connection.originBinding)
            {
                playerItemPoofDisplayState.playerItemPoofRejected++;
                return;
            }
            PlayerItemPoofReplay(records, ownerSlot, binding);
            if (!IsWorldSessionEnvelopeReady() || connection.originBinding != binding)
                playerItemPoofDisconnects.RecordDisconnected(records.Length);
            else if (gunSoulReset != null && gunSoulReset.worldStarted && gunSoulReset.frame.phase < 3)
            {
                if (heldPlayerItemPoofs.Count == PlayerItemPoofQueueLimit)
                    playerItemPoofDisplayState.playerItemPoofQueueFull += heldPlayerItemPoofs.Dequeue().Packet[5];
                heldPlayerItemPoofs.Enqueue(new HeldPlayerItemPoof { Packet = (byte[])data.Clone(),
                    Binding = binding, ResetKey = gunSoulResetOwnership.CapturePoofResetKey() });
            }
            else RelayWrappedPoseForOrigin(data, (ushort)hostFloorCounter, connection);
        }

        private void PlayerItemPoofReplay(PlayerItemPoofWire.Record[] records, byte ownerSlot, uint binding)
        {
            if (records == null) return;
            for (int i = 0; i < records.Length; i++)
            {
                PlayerItemPoofWire.Record record = records[i];
                playerItemPoofDisplayState.playerItemPoofReceived++;
                if (!AcceptPlayerVfxEvent(playerItemPoofSeen, ownerSlot, binding, record.eventSeq))
                {
                    playerItemPoofDisplayState.playerItemPoofDuplicate++;
                    continue;
                }
                int localId = pickupWireMap != null ? pickupWireMap.FromWirePickupId((int)record.itemId) : -1;
                GameObject prefab = localId > 0 ? PlayerItemPoofPrefab(localId, record.field) : null;
                if (prefab == null)
                {
                    playerItemPoofDisplayState.playerItemPoofPrefabMissing++;
                    if (playerItemPoofDisplayState.playerItemPoofLogLines >= PlayerItemPoofLogLimit) continue;
                    string failure;
                    PlayerItemPoofLog("prefab missing item=" + record.itemId + " field=" + record.field
                        + " reason=" + (playerItemPoofLookupFailure.TryGetValue(
                            new KeyValuePair<int, string>(localId, record.field), out failure) ? failure : "unknown"));
                    continue;
                }
                try
                {
                    GameObject instance = SpawnManager.SpawnVFX(prefab);
                    instance.transform.position = new Vector3(record.x, record.y, record.z);
                    playerItemPoofDisplayState.playerItemPoofReplayed++;
                    if (playerItemPoofDisplayState.playerItemPoofLogLines < PlayerItemPoofLogLimit)
                        PlayerItemPoofLog("replay item=" + record.itemId + " field=" + record.field
                            + " seq=" + record.eventSeq + " at=" + record.x.ToString("0.000") + ","
                            + record.y.ToString("0.000"));
                }
                catch (Exception e)
                {
                    playerItemPoofDisplayState.playerItemPoofReplayFailures++;
                    PlayerItemPoofLog("replay failed: " + e.Message);
                }
            }
        }

        private void PlayerItemPoofLog(string line)
        {
            if (playerItemPoofDisplayState.playerItemPoofLogLines >= PlayerItemPoofLogLimit) return;
            playerItemPoofDisplayState.playerItemPoofLogLines++;
            LogBoth("[item-poof] " + line);
        }
    }
}
