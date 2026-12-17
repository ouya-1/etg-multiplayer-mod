using System;
using System.Collections.Generic;
using System.Text;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    // 矿车"一人一辆"（用户裁定；理由：共乘必须仲裁司机，乘客的输入要经网络往返）。
    //
    // 原生契约是**一辆车两个座位**（`m_rider` / `m_secondaryRider`），车数与人数无关：
    //   * 单方块环路房放 1 辆（`RobotRoomMineCartSquareFeature`）；
    //   * **double 房在同一条 path 上放 2 辆**，第二辆靠 `assignedPathStartNode = 2` 错开起点
    //     （`RobotRoomMineCartSquareDoubleFeature`）—— 这就是"同轨多车"的原生先例，本文件直接沿用它的做法。
    //   * 工厂房（`MineCartFactory`）动态刷车（`MaxCarts = 5`），车数随时间变、且带 `ForceActive` 自走，
    //     本文件**不碰**这种房间（见 `RoomHasMineCartFactory`），与 `InfiniteMinecartZone` 一样属已知例外。
    //
    // 本文件做的四件事，全部是**本端实例化 + 本端登记**：不改原生类、不改物理引擎、不动协议、不升版。
    //
    //   1. **确定性补车**（`TickMineCartSeatPlan`）：本层第一次稳定地看到某个房间的矿车时冻结它的"原生车表"，
    //      然后把该房间的车数补齐到 `max(原生车数, 会话人数)`（上限 4 = 会话上限）。补出来的车与母车
    //      **同一条 `SerializedPath`**（原生 double 房就是这么共享的），起点按原生先例"起点 + 2 个节点"
    //      错开、并避开所有已用节点的**格**（车身份 = 房间基准格 + 起点格，见 `MineCartKey`）。
    //      四端的输入（房间原型路径上的车、`SessionPlayerCount()`）相同，冻结规则（两拍一致）与补位规则
    //      （纯函数）也相同 ⇒ **四端算出来的车 key 集合一致**，谁都能上任何一辆车。
    //      会话人数只增不减（中途掉线）时车位只**追加**不回收：回收会让"我正骑着的车"在别人端消失。
    //
    //   2. **车-车碰撞关掉**（`RegisterSeatCollisionExceptions`）：车对之间**双向**登记
    //      `SpeculativeRigidbody.RegisterSpecificCollisionException`。生效点是 `CanCollideWith`
    //      （`SpeculativeRigidbody.cs`），由 `PhysicsEngine.SingleCollision` 走到，所以两车同轨
    //      **不再互相卡位、不再互相施加撞击与击退** —— 用的就是原生自己的设施，物理引擎一行不动。
    //      残留（已核实并写在这里）：原生 `HandlePushCarts` 的"前车被我顶走"那条启发式在**碰撞级**
    //      （`OverlapCast`/`RigidbodyCastWithIgnores` → `PixelCollider.CanCollideWith`）做判定，不看
    //      rigidbody 级的例外，所以那一下"顶"仍会发生；但它只能顶到**本端不是驾驶者的车副本**
    //      （本端驾驶者那辆车在对端的副本是 `PathSpeed = 0 / Paused = true` 的镜像，`HandlePushCarts`
    //      对 `PathSpeed == 0` 直接返回），而副本每帧都被 `MirrorCartPose` 拉回驾驶者上报的权威位姿
    //      ⇒ **推挤改不了任何一个端上"别人那辆车"的权威运动**。无主车的那一份漂移由第 3 条清掉。
    //
    //   3. **无主车归位**（`TickMineCartSeatReconcile`）：从没被骑过的空车一旦离开自己的起点格
    //      （就是第 2 条那一下"顶"），按原生公开入口 `PathMover.WarpToStart()` 拉回起点节点。
    //      ⇒ 空车的位置四端确定，玩家上车时 host 那 2 格交互范围判定不会因为"这辆车在别的端被顶跑过"而落空。
    //      只碰**从没被骑过**的车：有人骑过之后它停在哪就是哪（那是正常的原生状态，不该被本文件搬回来）。
    //
    //   4. **碾敌伤害的归属判据**（D27 实锤）：`LocalCartCrushDamage` 只认"本端身体正原生驾驶着一辆车
    //      （`PrimaryPlayer.currentMineCart`，原生 `BecomeOccupied` 写的那一份）**且**这具身体离那辆车的
    //      中心 ≤ `MineCartCrushRange`"，供 `EtgMultiplayerCombat.BeforeEnemyDamage` 把原生
    //      `"Minecart Damage"` 认成本端玩家的伤害，从而走既有的**客户端→主机命中排队**落地，
    //      而不是被 `BeforeEnemyDamage` 对非白名单来源的 `return false` 静默丢掉。
    //
    // **单人零变化**：`SessionPlayerCount() <= 1` 时整条席位链在入口直接返回 —— 不扫描、不实例化、
    // 不登记例外、不动任何一辆车，原生行为一个字节都不改。
    public partial class EtgMultiplayerPlugin
    {
        // 原生碾压伤害的来源名。全工程只有一处产它：
        // `MineCartController.HandleRigidbodyCollision` 的 `ApplyDamage(50f, direction, "Minecart Damage")`
        // （见 `decompiled/HealthHaver.cs:550` 那段调用链）。判据与它一一对应，见 `LocalCartCrushDamage`。
        private const string MineCartCrushSource = "Minecart Damage";
        // 碾压判据的半径上限（世界单位）。碾压是**刚体接触**触发的：车的碰撞盒与敌人的碰撞盒相交，两者中心的
        // 距离最多是"半个车 + 半个敌人"，实测量级 1 左右；这里给 2.5 是留足大体积敌人的余量，同时仍然是一个
        // **很紧**的局部判据 —— 别的来源的伤害不可能"顺带"落在这个圆里冒充矿车碾压。
        private const float MineCartCrushRange = 2.5f;

        // 席位扫描的节拍（一次全场景 `FindObjectsOfType` ~4.6ms，与其它索引共用 `EnvironmentScanAllowed` 预算）。
        private const float MineCartSeatPassInterval = 0.5f;
        // 一个房间最多 4 辆车（= 会话上限 `MaxPeers + 1`）：再多也没有第 5 个玩家去开。
        private const int MineCartSeatMaxPerRoom = 4;
        // 无主车离起点超过这个距离就归位（原生那一下"顶"是 +1 速度、按 4/s 衰减 ⇒ 单次漂移 0.5 格以内；
        // 0.25 格的门槛既能吃掉漂移，又不会把亚像素的物理噪声当成漂移）。
        private const float MineCartSeatSettleSlack = 0.25f;
        // 例外登记的车辆上限：超了就不登记（记一笔日志），免得一个异常大的车表变成 O(n^2) 的每拍工作。
        private const int MineCartSeatPairLimit = 16;
        // 席位 id 家族（只用来把"房间键"与矿车键/环境 id 分开），与 `MineCartKeyKind` 同一套 FNV-1a 形状。
        private const byte MineCartSeatRoomKind = 0xC8;

        private sealed class MineCartSeatsState
        {
            // 冻结的"原生车表"（按房间）：key / 起点节点号 / 起点格，三者同序（升序）。
            // "起点格"必须与 key 一起冻结：key 就是（房间基准格 + 起点格）算出来的，
            // 后面排补车位时要避开的正是**格**，用活着的车现算会让"某辆车被炸没了"改掉补车位。
            public readonly Dictionary<int, List<int>> cartSeatNativeKeys = new Dictionary<int, List<int>>();
            public readonly Dictionary<int, List<int>> cartSeatNativeStarts = new Dictionary<int, List<int>>();
            public readonly Dictionary<int, List<IntVector2>> cartSeatNativeCells =
                new Dictionary<int, List<IntVector2>>();
            // 已排定的补车位：起点节点号 + 起点格（同序，索引 = 补车位序号）。
            public readonly Dictionary<int, List<int>> cartSeatSlotStart = new Dictionary<int, List<int>>();
            public readonly Dictionary<int, List<IntVector2>> cartSeatSlotCells =
                new Dictionary<int, List<IntVector2>>();
            // 本房间补出来的车的 key（升序），用于托管集合与四端观察。
            public readonly Dictionary<int, List<int>> cartSeatRoomExtras = new Dictionary<int, List<int>>();
            // "两拍一致才冻结"的临时表：房间装配是跨帧的，一拍可能只看到一半的车。
            public readonly Dictionary<int, List<int>> cartSeatPendingKeys = new Dictionary<int, List<int>>();
            // 本次扫描的观察结果（房间键 -> 该房间的车 key，升序）。
            public readonly Dictionary<int, List<int>> cartSeatObserved = new Dictionary<int, List<int>>();
            // 本层**被骑过**的车：归位规则只碰从没被骑过的（见文件头第 3 条）。
            public readonly HashSet<int> cartSeatRidden = new HashSet<int>();
            public readonly List<IntVector2> cartSeatUsedCells = new List<IntVector2>();
            public readonly List<SpeculativeRigidbody> cartSeatBodies = new List<SpeculativeRigidbody>();
            public int cartSeatPairsSignature;
            public float cartSeatNextPassAt;
            public int cartSeatPlayers;
            public int cartSeatPlanTarget;
            // #2005: once a floor's native prototype-path mine carts have settled (2 empty passes or all
            // observed rooms frozen & spawned), stop running full-heap FindObjectsOfType every 0.5s.
            public Dungeon cartSeatSettledDungeon;
            public bool cartSeatFloorSettled;
            public int cartSeatEmptyPasses;
            public int cartSeatSettledPlayers;
            public long cartSeatSpawned, cartSeatFailures, cartSeatPairRegistrations;
            public string cartSeatLastFailure;

            // 全场景扫一遍"房间原型路径上的车"，按房间归成升序表；顺路把 `mineCartHandles` 索引建起来，
            // 后面的每帧对账（归位 / 例外）就只看缓存，不再做任何扫描。
            public readonly HashSet<RoomHandler> infiniteMinecartRooms = new HashSet<RoomHandler>();
            public bool infiniteMinecartRoomsScanned;
        }

        private readonly MineCartSeatsState mineCartSeatsState = new MineCartSeatsState();

        // 本层托管的车（升序）。夹具按它做四端比对，所以顺序必须是确定的。
        private readonly List<int> cartSeatManagedList = new List<int>();

        // 会话人数：与 HUD（`EtgMultiplayerMod.cs:5030`）、敌人状态、玩家网格三条既有调用点**同一个口径**
        // （host 数已分配槽位的连接，客户端数 roster 镜像），所以四端算出来的是同一个数
        // —— 车位集合四端一致的前提就在这条上。
        private int SessionPlayerCount()
        {
            return (IsClient ? remotePlayers.Count : CountAssigned()) + 1;
        }

        private void TickMineCartSeats()
        {
            // 单人：整条席位链不动（原生行为零变化）。每帧一次的人数读取是字典计数，常数级。
            if (SessionPlayerCount() <= 1) return;
            TickMineCartSeatPlan();
            TickMineCartSeatReconcile();
        }

        private MineCartHandle CachedMineCartHandle(int key)
        {
            MineCartHandle handle;
            if (key <= 0 || !mineCartHandles.TryGetValue(key, out handle)) return null;
            return handle != null && handle.cart != null ? handle : null;
        }

        // 房间键：只由房间基准格决定（同一套 FNV-1a 形状，不同家族字节）。
        private static int MineCartRoomKey(RoomHandler room)
        {
            if (room == null || room.area == null) return 0;
            IntVector2 origin = room.area.basePosition;
            unchecked
            {
                uint hash = 2166136261u;
                hash = (hash ^ MineCartSeatRoomKind) * 16777619u;
                hash = (hash ^ (uint)origin.x) * 16777619u;
                hash = (hash ^ (uint)origin.y) * 16777619u;
                return (int)(hash & 0x7fffffff);
            }
        }

        // 车是不是"房间自己放的"：它的路径必须来自房间原型数据。原生放车（`RoomHandler.PlaceObjectsFromLayer`
        // 把 `area.prototypeRoom.paths[assignedPathIDx]` 灌进 `PathMover.Path`）与工厂刷车都是这么接路径的。
        // **外部注入的车**（例如四端夹具自己 `Instantiate` 再配一条自造路径的那一辆）不在这两份表里，
        // 于是不进席位计划 —— 四端算出来的车位集合只由"房间原型"决定，不会被夹具/别的 mod 临时造的车带偏。
        private static bool IsRoomPrototypePath(RoomHandler room, SerializedPath path)
        {
            if (room == null || room.area == null || path == null) return false;
            RuntimePrototypeRoomData runtime = room.area.runtimePrototypeData;
            if (runtime != null && runtime.paths != null && runtime.paths.Contains(path)) return true;
            PrototypeDungeonRoom prototype = room.area.prototypeRoom;
            if (prototype != null && prototype.paths != null && prototype.paths.Contains(path)) return true;
            return false;
        }

        // 工厂房不参与席位计划：它的车是 `MaxCarts = 5 / DelayBetweenCarts = 3` 动态刷出来的（位置与数量
        // 随时间变、还带 `ForceActive` 自走），"补到人数"这件事在那里既没有确定的车位可补，也会被
        // 工厂自己继续刷车打断。这一条与 `InfiniteMinecartZone` 的单人硬编码一样，是**明写的例外**。
        private static bool RoomHasMineCartFactory(RoomHandler room)
        {
            return room != null && room.GetComponentsAbsoluteInRoom<MineCartFactory>().Count > 0;
        }

        private static void InsertSorted(List<int> list, int value)
        {
            int index = list.BinarySearch(value);
            if (index >= 0) return;
            list.Insert(~index, value);
        }

        private static bool SameKeys(List<int> left, List<int> right)
        {
            if (left == null || right == null || left.Count != right.Count) return false;
            for (int i = 0; i < left.Count; i++)
                if (left[i] != right[i]) return false;
            return true;
        }

        private static string JoinKeys(List<int> keys)
        {
            if (keys == null || keys.Count == 0) return "-";
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < keys.Count; i++)
            {
                if (i > 0) text.Append(',');
                text.Append(keys[i].ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            return text.ToString();
        }

        // ------------------------------------------------------------------
        // 1. 补车（0.5s 节拍 + 扫描预算）
        // ------------------------------------------------------------------
        private void TickMineCartSeatPlan()
        {
            float now = Time.unscaledTime;
            if (now < mineCartSeatsState.cartSeatNextPassAt) return;
            mineCartSeatsState.cartSeatNextPassAt = now + MineCartSeatPassInterval;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.IsLoadingLevel) return;
            Dungeon dungeon = gm.Dungeon;
            if (dungeon == null || Dungeon.IsGenerating) return;
            PlayerController player = gm.PrimaryPlayer;
            if (player == null || player.IsGhost || player.CurrentRoom == null) return;
            if (!ReferenceEquals(mineCartSeatsState.cartSeatSettledDungeon, dungeon))
            {
                mineCartSeatsState.cartSeatSettledDungeon = dungeon;
                mineCartSeatsState.cartSeatFloorSettled = false;
                mineCartSeatsState.cartSeatEmptyPasses = 0;
                mineCartSeatsState.cartSeatSettledPlayers = 0;
            }
            mineCartSeatsState.cartSeatPlayers = SessionPlayerCount();
            if (mineCartSeatsState.cartSeatPlayers <= 1) return;
            if (mineCartSeatsState.cartSeatFloorSettled)
            {
                if (mineCartSeatsState.cartSeatPlayers > mineCartSeatsState.cartSeatSettledPlayers)
                {
                    if (mineCartSeatsState.cartSeatNativeKeys.Count > 0) SpawnSeatCarts();
                    mineCartSeatsState.cartSeatSettledPlayers = mineCartSeatsState.cartSeatPlayers;
                }
                return;
            }
            if (!EnvironmentScanAllowed()) return;   // 与其它索引共用每帧扫描预算：这一拍先不做，下一拍再来

            ObserveSeatCandidates();
            FreezeStableRooms();
            SpawnSeatCarts();

            if (mineCartSeatsState.cartSeatObserved.Count == 0 && mineCartSeatsState.cartSeatNativeKeys.Count == 0 && mineCartSeatsState.cartSeatPendingKeys.Count == 0)
            {
                mineCartSeatsState.cartSeatEmptyPasses++;
                if (mineCartSeatsState.cartSeatEmptyPasses >= 2)
                {
                    mineCartSeatsState.cartSeatFloorSettled = true;
                    mineCartSeatsState.cartSeatSettledPlayers = mineCartSeatsState.cartSeatPlayers;
                }
            }
            else
            {
                mineCartSeatsState.cartSeatEmptyPasses = 0;
                if (mineCartSeatsState.cartSeatPendingKeys.Count == 0 && mineCartSeatsState.cartSeatNativeKeys.Count > 0)
                {
                    mineCartSeatsState.cartSeatFloorSettled = true;
                    mineCartSeatsState.cartSeatSettledPlayers = mineCartSeatsState.cartSeatPlayers;
                }
            }
        }

        private bool RoomHasInfiniteMinecartZone(RoomHandler room)
        {
            if (room == null) return false;
            if (!mineCartSeatsState.infiniteMinecartRoomsScanned)
            {
                mineCartSeatsState.infiniteMinecartRoomsScanned = true;
                mineCartSeatsState.infiniteMinecartRooms.Clear();
                InfiniteMinecartZone[] zones = UnityEngine.Object.FindObjectsOfType<InfiniteMinecartZone>();
                if (zones != null)
                {
                    for (int i = 0; i < zones.Length; i++)
                    {
                        InfiniteMinecartZone zone = zones[i];
                        if (zone == null) continue;
                        RoomHandler zoneRoom = zone.transform.position.GetAbsoluteRoom();
                        if (zoneRoom != null) mineCartSeatsState.infiniteMinecartRooms.Add(zoneRoom);
                    }
                }
            }
            return mineCartSeatsState.infiniteMinecartRooms.Contains(room);
        }

        private void ObserveSeatCandidates()
        {
            mineCartSeatsState.cartSeatObserved.Clear();
            foreach (MineCartController cart in UnityEngine.Object.FindObjectsOfType<MineCartController>())
            {
                if (cart == null || !IsMineCartKeyed(cart)) continue;
                // #1: Deterministic prototype filter only (no runtime occupation/bodySize dependency).
                if (cart.AlwaysMoving || cart.ForceActive || cart.carriedCargo != null) continue;
                if (cart.GetComponent<CartTurretController>() != null) continue;
                PathMover mover = cart.GetComponent<PathMover>();
                if (mover == null || mover.Path == null) continue;
                RoomHandler room = cart.transform.position.GetAbsoluteRoom();
                if (room == null || RoomHasMineCartFactory(room) || RoomHasInfiniteMinecartZone(room)) continue;
                if (!IsRoomPrototypePath(room, mover.Path)) continue;
                int key = MineCartKey(cart);
                if (key <= 0) continue;
                FreezeCartIdentity(cart, key, mover.Path);
                RegisterKeyedCart(cart, key);
                int roomKey = MineCartRoomKey(room);
                if (roomKey == 0) continue;
                List<int> keys;
                if (!mineCartSeatsState.cartSeatObserved.TryGetValue(roomKey, out keys))
                {
                    keys = new List<int>();
                    mineCartSeatsState.cartSeatObserved[roomKey] = keys;
                }
                InsertSorted(keys, key);
            }
        }

        // 房间的原生车表要**两拍一致**才冻结：房间装配可能跨帧，一拍只看到一半的话，
        // 后面按"原生车数"算出来的补位会与另外三端不同。冻结之后不再重算（车被炸掉也不改冻结表，
        // 那样只会少补一辆，不会让四端的车位集合分叉）。
        private void FreezeStableRooms()
        {
            foreach (KeyValuePair<int, List<int>> room in mineCartSeatsState.cartSeatObserved)
            {
                int roomKey = room.Key;
                if (mineCartSeatsState.cartSeatNativeKeys.ContainsKey(roomKey)) continue;
                List<int> pending;
                if (mineCartSeatsState.cartSeatPendingKeys.TryGetValue(roomKey, out pending) && SameKeys(pending, room.Value))
                {
                    List<int> frozen = new List<int>(room.Value);
                    List<int> starts = new List<int>();
                    List<IntVector2> cells = new List<IntVector2>();
                    for (int i = 0; i < frozen.Count; i++)
                    {
                        MineCartHandle handle = CachedMineCartHandle(frozen[i]);
                        if (handle == null || handle.mover == null || handle.mover.Path == null)
                        {
                            starts.Add(-1);
                            cells.Add(IntVector2.NegOne);
                            continue;
                        }
                        int start = handle.mover.PathStartNode;
                        starts.Add(start);
                        cells.Add(start >= 0 && start < handle.mover.Path.nodes.Count
                            ? handle.mover.Path.nodes[start].position : IntVector2.NegOne);
                    }
                    mineCartSeatsState.cartSeatNativeKeys[roomKey] = frozen;
                    mineCartSeatsState.cartSeatNativeStarts[roomKey] = starts;
                    mineCartSeatsState.cartSeatNativeCells[roomKey] = cells;
                    mineCartSeatsState.cartSeatPendingKeys.Remove(roomKey);
                    LogBoth("Mine cart seats: room key=" + roomKey + " has " + frozen.Count
                        + " native cart(s) on a room path (keys=" + JoinKeys(frozen) + "); the seat plan tops it up to"
                        + " the session size (" + mineCartSeatsState.cartSeatPlayers + ").");
                    continue;
                }
                mineCartSeatsState.cartSeatPendingKeys[roomKey] = new List<int>(room.Value);
            }
        }

        private void SpawnSeatCarts()
        {
            cartSeatManagedList.Clear();
            mineCartSeatsState.cartSeatBodies.Clear();
            mineCartSeatsState.cartSeatPlanTarget = 0;
            foreach (KeyValuePair<int, List<int>> room in mineCartSeatsState.cartSeatNativeKeys)
            {
                int roomKey = room.Key;
                List<int> natives = room.Value;
                int target = Mathf.Max(natives.Count, mineCartSeatsState.cartSeatPlayers);
                if (target > MineCartSeatMaxPerRoom) target = MineCartSeatMaxPerRoom;
                mineCartSeatsState.cartSeatPlanTarget += target;

                int wanted = target - natives.Count;
                if (wanted > 0) SpawnSeatSlots(roomKey, natives, wanted);

                for (int i = 0; i < natives.Count; i++)
                    if (CachedMineCartHandle(natives[i]) != null) InsertSorted(cartSeatManagedList, natives[i]);
                List<int> extras;
                if (mineCartSeatsState.cartSeatRoomExtras.TryGetValue(roomKey, out extras))
                    for (int i = 0; i < extras.Count; i++)
                        if (CachedMineCartHandle(extras[i]) != null) InsertSorted(cartSeatManagedList, extras[i]);
            }
            int signature = SeatSetSignature();
            if (signature != mineCartSeatsState.cartSeatPairsSignature)
            {
                mineCartSeatsState.cartSeatPairsSignature = signature;
                RegisterSeatCollisionExceptions();
            }
        }

        // 托管集合的指纹（FNV-1a over keys）：集合一动就重登一遍车-车例外（登记本身是幂等的）。
        private int SeatSetSignature()
        {
            unchecked
            {
                uint hash = 2166136261u;
                hash = (hash ^ MineCartSeatRoomKind) * 16777619u;
                for (int i = 0; i < cartSeatManagedList.Count; i++)
                    hash = (hash ^ (uint)cartSeatManagedList[i]) * 16777619u;
                return (int)(hash & 0x7fffffff);
            }
        }

        private void SpawnSeatSlots(int roomKey, List<int> natives, int wanted)
        {
            List<int> slots;
            if (!mineCartSeatsState.cartSeatSlotStart.TryGetValue(roomKey, out slots))
            {
                slots = new List<int>();
                mineCartSeatsState.cartSeatSlotStart[roomKey] = slots;
                mineCartSeatsState.cartSeatSlotCells[roomKey] = new List<IntVector2>();
            }
            for (int slot = slots.Count; slot < wanted; slot++)
                if (!SpawnSeatSlot(roomKey, natives, slot, slots)) break;
        }

        // 排一个补车位（序号 = 补车位下标）并实例化它。规则是**纯函数**：
        //   母车 = 冻结表里的 `natives[slot % natives.Count]`（原生上车表顺序固定 ⇒ 四端同母车）；
        //   候选起点 = 母车起点 + 2 × round（round = 1 + slot / natives.Count），也就是原生 double 房
        //   那条 `assignedPathStartNode = 2` 的推广；从候选起沿节点表找第一个"离所有已用**格**至少 2 格"的
        //   节点，找不到就放宽到"至少 1 格"（车再挤也要把席位补上）。
        private bool SpawnSeatSlot(int roomKey, List<int> natives, int slot, List<int> slots)
        {
            int baseIndex = slot % natives.Count;
            MineCartHandle baseHandle = CachedMineCartHandle(natives[baseIndex]);
            if (baseHandle == null || baseHandle.mover == null || baseHandle.mover.Path == null)
            {
                SeatFailure("the base cart of a seat slot is gone (key=" + natives[baseIndex] + ")");
                return false;
            }
            PathMover baseMover = baseHandle.mover;
            SerializedPath path = baseMover.Path;
            if (path.nodes == null || path.nodes.Count < 2)
            {
                SeatFailure("the room path has fewer than two nodes (nodes="
                    + (path.nodes != null ? path.nodes.Count : -1) + ")");
                return false;
            }
            List<int> nativeStarts = mineCartSeatsState.cartSeatNativeStarts[roomKey];
            List<IntVector2> nativeCells = mineCartSeatsState.cartSeatNativeCells[roomKey];
            mineCartSeatsState.cartSeatUsedCells.Clear();
            for (int i = 0; i < nativeCells.Count; i++)
                if (nativeCells[i] != IntVector2.NegOne) mineCartSeatsState.cartSeatUsedCells.Add(nativeCells[i]);
            List<IntVector2> slotCells = mineCartSeatsState.cartSeatSlotCells[roomKey];
            for (int i = 0; i < slotCells.Count; i++) mineCartSeatsState.cartSeatUsedCells.Add(slotCells[i]);

            int baseStart = baseIndex < nativeStarts.Count ? nativeStarts[baseIndex] : -1;
            if (baseStart < 0) baseStart = baseMover.PathStartNode;
            int round = 1 + slot / natives.Count;
            int startNode = PickSeatStartNode(path, baseStart, round, mineCartSeatsState.cartSeatUsedCells);
            if (startNode < 0)
            {
                SeatFailure("no free start node on the room path (room key=" + roomKey + ", slot=" + slot + ")");
                return false;
            }
            RoomHandler room = baseHandle.cart.transform.position.GetAbsoluteRoom();
            MineCartController created = SpawnSeatCart(room, baseMover, startNode);
            if (created == null) return false;
            if (created.transform.position.GetAbsoluteRoom() != room)
                SeatFailure("the planted cart did not land in the room it was planted for (room key=" + roomKey + ")");
            slots.Add(startNode);
            slotCells.Add(path.nodes[startNode].position);
            int key = MineCartKey(created);
            if (key <= 0)
            {
                SeatFailure("the planted cart has no path identity (start node=" + startNode + ")");
                return true;
            }
            List<int> extras;
            if (!mineCartSeatsState.cartSeatRoomExtras.TryGetValue(roomKey, out extras))
            {
                extras = new List<int>();
                mineCartSeatsState.cartSeatRoomExtras[roomKey] = extras;
            }
            InsertSorted(extras, key);
            mineCartSeatsState.cartSeatSpawned++;
            LogBoth("Mine cart seats: planted a seat cart in room key=" + roomKey + " on the same path (start node="
                + startNode + ", key=" + key + "); every end computes the same seat, so four players can each"
                + " drive their own cart.");
            return true;
        }

        private void SeatFailure(string message)
        {
            mineCartSeatsState.cartSeatFailures++;
            if (mineCartSeatsState.cartSeatLastFailure == message) return;
            mineCartSeatsState.cartSeatLastFailure = message;
            MineCartLog("seat", "Mine cart seats: " + message);
        }

        // 候选起点：原生 double 房先例（起点 + 2 个节点）起，沿节点表找第一处"离所有已用格足够远"的节点。
        private static int PickSeatStartNode(SerializedPath path, int baseStart, int round, List<IntVector2> used)
        {
            int count = path.nodes.Count;
            if (count <= 0) return -1;
            int first = ((baseStart + 2 * round) % count + count) % count;
            for (int pass = 0; pass < 2; pass++)
            {
                int need = pass == 0 ? 2 : 1;
                for (int step = 0; step < count; step++)
                {
                    int index = (first + step) % count;
                    if (SeatNodeIsClear(path.nodes[index].position, used, need)) return index;
                }
            }
            return -1;
        }

        private static bool SeatNodeIsClear(IntVector2 cell, List<IntVector2> used, int minDistance)
        {
            for (int i = 0; i < used.Count; i++)
                if (Mathf.Max(Mathf.Abs(used[i].x - cell.x), Mathf.Abs(used[i].y - cell.y)) < minDistance) return false;
            return true;
        }

        // 本端实例化一辆与母车**同一条路径**的车。写法与四端夹具里那条已验证过的路径一致：
        // `Path` 是 `NonSerialized`，prefab 上永远是 null，所以必须在 `PathMover.Start` 之前灌好
        // （`PathMover.Start` 在 `Path == null` 时会自毁）；刚体先 `Initialize()`，`PathToNextNode` 要往它上面写路径目标。
        private MineCartController SpawnSeatCart(RoomHandler room, PathMover baseMover, int startNode)
        {
            if (room == null)
            {
                SeatFailure("the base cart is not in a room");
                return null;
            }
            DungeonPlaceableBehaviour prefab = null;
            try { prefab = RobotDave.GetMineCartPrefab(); }
            catch (Exception error)
            {
                SeatFailure("RobotDave.GetMineCartPrefab threw: " + error.Message);
                return null;
            }
            if (prefab == null)
            {
                SeatFailure("the game's own mine-cart prefab is not reachable");
                return null;
            }
            Vector2 position = baseMover.GetPositionOfNode(startNode);
            if (!IsFinite(position.x) || !IsFinite(position.y)) position = (Vector2)baseMover.transform.position;
            GameObject created = UnityEngine.Object.Instantiate(prefab.gameObject,
                new Vector3(position.x, position.y, 0f), Quaternion.identity);
            MineCartController cart = created.GetComponent<MineCartController>();
            PathMover mover = created.GetComponent<PathMover>();
            if (cart == null || mover == null)
            {
                SeatFailure("the game's mine-cart prefab carries no MineCartController/PathMover");
                UnityEngine.Object.Destroy(created);
                return null;
            }
            SpeculativeRigidbody body = created.GetComponentInChildren<SpeculativeRigidbody>();
            if (body != null) body.Initialize();
            // 顺序要紧：先路径、再起点、再房间（`PathSpeed` 的 setter 会在符号翻转时走 `HandleDirectionFlip`
            // → `PathToNextNode`，那一步要读 `Path` 与 `RoomHandler`）。
            mover.Path = baseMover.Path;
            mover.PathStartNode = startNode;
            mover.RoomHandler = room;
            mover.nodeOffset = baseMover.nodeOffset;
            mover.IsUsingAlternateTargets = baseMover.IsUsingAlternateTargets;
            mover.PathSpeed = 0f;   // 空车不许自己沿路径跑（`MineCartController.Update` 会把它收停）
            mover.Paused = true;
            cart.AlwaysMoving = false;
            cart.ForceActive = false;
            cart.IsOnlyPlayerMinecart = true;
            cartSeatPendingStaticStart.Add(mover.GetInstanceID());
            int createdKey = MineCartKey(cart);
            if (createdKey > 0)
            {
                FreezeCartIdentity(cart, createdKey, baseMover.Path);
                RegisterKeyedCart(cart, createdKey);
            }
            try { room.RegisterInteractable(cart); }
            catch (Exception error) { SeatFailure("RegisterInteractable threw: " + error.Message); }
            return cart;
        }

        // #1: 按 roomKey 分房双向登记车-车例外，解除全局 16 辆截断并杜绝跨房死引用泄漏。
        private void RegisterSeatCollisionExceptions()
        {
            foreach (KeyValuePair<int, List<int>> roomEntry in mineCartSeatsState.cartSeatNativeKeys)
            {
                mineCartSeatsState.cartSeatBodies.Clear();
                List<int> natives = roomEntry.Value;
                for (int i = 0; i < natives.Count; i++)
                {
                    MineCartHandle handle = CachedMineCartHandle(natives[i]);
                    if (handle != null && handle.cart != null && handle.cart.specRigidbody != null)
                        mineCartSeatsState.cartSeatBodies.Add(handle.cart.specRigidbody);
                }
                List<int> extras;
                if (mineCartSeatsState.cartSeatRoomExtras.TryGetValue(roomEntry.Key, out extras))
                {
                    for (int i = 0; i < extras.Count; i++)
                    {
                        MineCartHandle handle = CachedMineCartHandle(extras[i]);
                        if (handle != null && handle.cart != null && handle.cart.specRigidbody != null)
                            mineCartSeatsState.cartSeatBodies.Add(handle.cart.specRigidbody);
                    }
                }
                for (int i = 0; i < mineCartSeatsState.cartSeatBodies.Count; i++)
                {
                    for (int j = i + 1; j < mineCartSeatsState.cartSeatBodies.Count; j++)
                    {
                        SpeculativeRigidbody left = mineCartSeatsState.cartSeatBodies[i];
                        SpeculativeRigidbody right = mineCartSeatsState.cartSeatBodies[j];
                        if (left == null || right == null || left == right) continue;
                        try
                        {
                            left.RegisterSpecificCollisionException(right);
                            right.RegisterSpecificCollisionException(left);
                            mineCartSeatsState.cartSeatPairRegistrations++;
                        }
                        catch (Exception error) { SeatFailure("collision exception threw: " + error.Message); }
                    }
                }
            }
            mineCartSeatsState.cartSeatBodies.Clear();
        }

        // ------------------------------------------------------------------
        // 3. 每帧对账：无主车归位（主机单一权威 + 0.40s 防抖 + 占格筛查）
        // ------------------------------------------------------------------
        private bool IsAnyPlayerNearCartStart(Vector2 startPos)
        {
            const float radiusSq = 4.84f; // 2.2u^2
            PlayerController local = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.PrimaryPlayer : null;
            if (local != null)
            {
                if (local.IsFalling) return true;
                if (((Vector2)local.CenterPosition - startPos).sqrMagnitude < radiusSq) return true;
            }
            foreach (KeyValuePair<int, Peer> pair in remotePlayers)
            {
                Peer peer = pair.Value;
                if (peer == null || !peer.hasPos) continue;
                Vector2 peerPos = peer.netPos;
                if ((peerPos - startPos).sqrMagnitude < radiusSq) return true;
            }
            return false;
        }

        private void TickMineCartSeatReconcile()
        {
            if (cartSeatManagedList.Count == 0) return;
            float now = Time.unscaledTime;
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            for (int i = 0; i < cartSeatManagedList.Count; i++)
            {
                int key = cartSeatManagedList[i];
                if (cartRiders.ContainsKey(key)) { mineCartSeatsState.cartSeatRidden.Add(key); cartSeatDriftSince.Remove(key); continue; }
                if (mineCartSeatsState.cartSeatRidden.Contains(key)) continue;
                MineCartHandle handle = CachedMineCartHandle(key);
                if (handle == null) continue;
                MineCartController cart = handle.cart;
                PathMover mover = handle.mover;
                if (cart == null || mover == null || mover.Path == null) continue;
                if (cart.occupation != MineCartController.CartOccupationState.EMPTY) continue;
                if (cart.AlwaysMoving || cart.ForceActive || cart.carriedCargo != null) continue;
                if (player != null && player.currentMineCart == cart) continue;
                if (mover.RoomHandler == null || mover.Path.nodes == null
                    || mover.PathStartNode < 0 || mover.PathStartNode >= mover.Path.nodes.Count) continue;
                if (!mover.Paused) mover.Paused = true;
                if (mover.PathSpeed != 0f) mover.PathSpeed = 0f;
                // #1: Clients never independently WarpToStart(); only the host authorizes empty-cart warps.
                if (IsClient) continue;
                Vector2 start = mover.GetPositionOfNode(mover.PathStartNode);
                if (!IsFinite(start.x) || !IsFinite(start.y)) continue;
                if (((Vector2)cart.transform.position - start).sqrMagnitude
                    <= MineCartSeatSettleSlack * MineCartSeatSettleSlack)
                {
                    cartSeatDriftSince.Remove(key);
                    continue;
                }
                float driftAt;
                if (!cartSeatDriftSince.TryGetValue(key, out driftAt))
                {
                    cartSeatDriftSince[key] = now;
                    continue;
                }
                if (now - driftAt < 0.40f) continue;
                if (IsAnyPlayerNearCartStart(start))
                {
                    cartSeatDriftSince[key] = now - 0.15f; // defer 0.25s
                    continue;
                }
                cartSeatDriftSince.Remove(key);
                StaticWarpCartToStart(mover, cart);
                RecordAndBroadcastHostEmptyCartState(key, MineCartEmptyModeWarped, start);
                if (CanMineCartLog("seat-settle"))
                    MineCartLog("seat-settle", "Mine cart seats: host statically warped drifted seat cart (key=" + key + ")");
            }
        }

        // ------------------------------------------------------------------
        // 4. 碾敌伤害：本端驾驶者那辆车真的碰到了这具身体吗？
        // ------------------------------------------------------------------
        // 判据（三条全中才算）：
        //   * `source == "Minecart Damage"`：全工程唯一产出点是 `MineCartController.HandleRigidbodyCollision`
        //     里那条 `ApplyDamage(50f, direction, "Minecart Damage")`（`decompiled/HealthHaver.cs:550`）；
        //   * `PrimaryPlayer.currentMineCart != null` 且 `occupation == PLAYER`：只有本端身体被原生
        //     `BecomeOccupied` 装进过那辆车的骑手槽，原生那条碾压才可能发生（该函数的门槛还有
        //     `CurrentInhabitant is PlayerController` 与 `specRigidbody.Velocity.magnitude > 2f`）；
        //     被 mod 钉在座位上的乘客 `currentMineCart` 是 null，镜像车在原生的 `Paused` 下根本不做碰撞判定；
        //   * 敌人身体与车心的距离 ≤ `MineCartCrushRange`：碾压是**接触**触发，这一条把"别处的
        //     `"Minecart Damage"`"（如果有别的 mod 或以后的原生代码用同一个名字）挡在外面。
        // 三条都过才把这次伤害算到本端玩家头上：客户端于是走 `QueueEnemyHit` 排队给主机落地，
        // 主机侧则把本端玩家的碾压算给 slot 0（与客户端那一发在主机上的归属同一条规则）。
        private bool LocalCartCrushDamage(HealthHaver health)
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            if (player == null || player.IsGhost) return false;
            MineCartController cart = player.currentMineCart;
            if (cart == null || cart.specRigidbody == null) return false;
            if (cart.occupation != MineCartController.CartOccupationState.PLAYER) return false;
            Vector2 centre = cart.specRigidbody.UnitCenter;
            Vector2 target;
            if (health != null && health.specRigidbody != null) target = health.specRigidbody.UnitCenter;
            else if (health != null && health.sprite != null) target = health.sprite.WorldCenter;
            else return false;
            if (!IsFinite(centre.x) || !IsFinite(centre.y) || !IsFinite(target.x) || !IsFinite(target.y))
                return false;
            return (target - centre).sqrMagnitude <= MineCartCrushRange * MineCartCrushRange;
        }

        private void ClearMineCartSeats()
        {
            mineCartSeatsState.cartSeatNativeKeys.Clear();
            mineCartSeatsState.cartSeatNativeStarts.Clear();
            mineCartSeatsState.cartSeatNativeCells.Clear();
            mineCartSeatsState.cartSeatSlotStart.Clear();
            mineCartSeatsState.cartSeatSlotCells.Clear();
            mineCartSeatsState.cartSeatRoomExtras.Clear();
            mineCartSeatsState.cartSeatPendingKeys.Clear();
            mineCartSeatsState.cartSeatObserved.Clear();
            mineCartSeatsState.cartSeatRidden.Clear();
            cartSeatManagedList.Clear();
            mineCartSeatsState.cartSeatUsedCells.Clear();
            mineCartSeatsState.cartSeatBodies.Clear();
            mineCartSeatsState.infiniteMinecartRooms.Clear();
            mineCartSeatsState.infiniteMinecartRoomsScanned = false;
            mineCartSeatsState.cartSeatPairsSignature = 0;
            mineCartSeatsState.cartSeatNextPassAt = 0f;
            mineCartSeatsState.cartSeatPlayers = 0;
            mineCartSeatsState.cartSeatPlanTarget = 0;
            mineCartSeatsState.cartSeatLastFailure = null;
            mineCartSeatsState.cartSeatSettledDungeon = null;
            mineCartSeatsState.cartSeatFloorSettled = false;
            mineCartSeatsState.cartSeatEmptyPasses = 0;
            mineCartSeatsState.cartSeatSettledPlayers = 0;
        }
    }
}
