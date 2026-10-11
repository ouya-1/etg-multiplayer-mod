using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using InControl;
using UnityEngine;

// P4-8（D27 矿车）四端夹具。契约要证的四件事：
//   1. 四个人依次上车 ⇒ host 权威表的乘员表 = 上车顺序的四个槽位，驾驶位 = 第一个上车者；
//   2. **只有驾驶者的方向输入能推进这辆车** —— 另外三人按住满舵，车的 `PathMover.AbsPathSpeed` 与位置
//      都不动；换成驾驶者按住满舵，车才真的沿路径推进（两端数值都记进 `cart-state.tsv`）；
//   3. 驾驶者下车 ⇒ 驾驶权顺延给车上最早者，接任者在本端走原生上车；
//   4. 四端对"哪辆车、谁在车上、谁在开"完全一致（runner 比对四份 tsv）。
//
// 车从哪来：vanilla 的矿车由 `MineCartFactory` 放在房间里，它 spawn 时把
// `room.area.runtimePrototypeData.paths[TargetPathIndex]` 灌进 `PathMover.Path`。**路径不是可选项**：
// `PathMover.Start` 在 `Path == null` 时会 `Destroy(this)` 自毁，而 `MineCartController.Update` 第一行就是
// `if (!m_pathMover) return;` —— 没有路径的车既不能转向也不会处理骑手。种子里恰好有车的房间不保证存在，
// 所以夹具用游戏自己的 prefab（`RobotDave.GetMineCartPrefab()`，与 R9.11 活性道具用例同一来源）
// 在四端各实例化一辆**同身份**的车：身份 = 房间基准格 + 路径起点格（产品 `MineCartKey`），所以四端只要
// 选中同一房间、同一条路径，键就一致。
//
// 方向输入怎么注入：native `MineCartController.HandlePlayerRiderInput` 读的是
// `BraveInput.GetInstanceForPlayer(PlayerIDX).ActiveActions.Move.Vector`（InControl 的轴控件）。
// 夹具在 `TwoAxisInputControl.get_Vector` 上挂一个 Harmony 前缀，只在本端那个 Move 实例上、只在测量窗口内
// 返回注入值 —— 相当于一个虚拟摇杆：游戏自己的"骑手输入 → PathSpeed"那条链一字未改，改的只是人手推的方向。
// 注入真的进了游戏由阶段 D 的实测证明（驾驶者那一端 `AbsPathSpeed` 因此抬头）。
//
// 驾驶者下车走 native 的公开入口 `EvacuateSpecificPlayer(player, false)`：这正是
// `HandlePlayerRiderInput` 里按下交互键所调的那条（`Interact` 按下 ⇒ `Evacuate(doRoll:false)`），
// 产品对它的预期写在 `TickLocalCartDriver`（"原生下车 ⇒ 交回驾驶权"）。
public sealed partial class FourPlayerScenario
{
    // 与 `FourPlayerRoutesScenario` 同一个种子：一条已在四端跑通的种子路由（固定 = 可复现）。
    private const int CartRunSeed = 438270;
    private const int CartNoDriverSlot = 255;
    // 车上的人不动就算没被推进：速度 0（产品的非驾驶端每帧把 PathSpeed 钉成 0）。
    // 位移给 0.15 个世界单位：真被"推进"了至少是半个单位起步（车会一路沿路径跑），这点余量只吸收物理亚像素噪声。
    private const float CartZeroSpeed = 0.001f;
    private const float CartStillDistance = 0.05f;
    private const float CartProbeStillDistance = 0.15f;
    private const int CartProbePassengerSeconds = 2;
    // 驾驶者满舵的窗口：满舵时 PathSpeed 以 ~7/s 涨，但**能走多远取决于这一窗里有几个原生 tick**，
    // 而 tick 数随帧率变（实测同一段 0.12s 里 `AbsPathSpeed` 峰值 0.73~5.05）。固定时长在低帧率的
    // 那一跑只走 ~0.05 个世界单位 —— 车的读数（`SpeculativeRigidbody.UnitCenter`）是**按像素**给的
    // （1 像素 = 1/16 世界单位），不足 1 像素就是**恰好 0**，于是"只有驾驶者能推进"这条断言变成了掷硬币
    // （实跑：peak=0.7285 但 moved=0，因为车在窗口结束后才靠惯性滑出那半格）。
    // 所以改成**以读数收口**：注满舵直到车的中心真的挪了 ≥ 2 像素，硬上限 `CartProbeDriverSeconds`。
    // 这不是放宽：2 像素的行程要求峰值速度 ≥ 2*0.125/0.35 ≈ 0.71（远高于 0.3 的门槛），
    // 而"没走到 2 像素"就是真的没被推进 —— 断言反而更硬。
    private const float CartProbeDriverSeconds = 0.35f;
    private const float CartProbeDriverMinTravel = 0.125f;   // 2 像素
    private static readonly BindingFlags CartStatics = BindingFlags.Static | BindingFlags.NonPublic;

    // 本端自己种的那辆车（四端各一辆，靠产品算出的路径身份互相认得）。
    private MineCartController cartFixture;
    private PathMover cartFixtureMover;
    private RoomHandler cartFixtureRoom;
    private int cartFixtureKey;
    private Vector2 cartFixtureDirection;
    // 虚拟摇杆的状态（静态前缀读 activeScenario 上的这几个字段）。
    private TwoAxisInputControl cartMoveControl;
    private bool cartInjectArmed;
    private Vector2 cartInjectVector;
    private long cartInjectFrames;
    private float cartWindowPeak;
    private float cartWindowDelta;
    private long cartWindowFrames;
    private PlayerController cartLocalPlayer;
    private Vector2 cartWaitingDirection = Vector2.up;
    private int cartProbeDriverSlot = -1;
    // `CART-NATIVE` 的每秒节拍（窗口/收尾里的高频采样都从这里过）。
    private float cartNativeNextSample;

    // ------------------------------------------------------------------
    // Harmony：虚拟摇杆（只对本端 Move 控件、只在测量窗口）
    // ------------------------------------------------------------------
    private void InstallMineCartTestHooks()
    {
        if (Argument(Environment.GetCommandLineArgs(), "-etgm-four-scenario") != "cart") return;
        Harmony harmony = new Harmony("com.local.etg.multiplayer.fourtest.cart");
        MethodInfo getter = AccessTools.PropertyGetter(typeof(TwoAxisInputControl), "Vector");
        if (getter == null)
        {
            Log("CART fixture: TwoAxisInputControl.Vector has no getter, the directional probe is disabled");
            return;
        }
        harmony.Patch(getter, prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("InjectCartMoveVector")));
        Log("CART fixture: the directional probe replaces this end's own move axis while a measurement window is open");
    }

    public static bool InjectCartMoveVector(TwoAxisInputControl __instance, ref Vector2 __result)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || !test.cartInjectArmed || !ReferenceEquals(test.cartMoveControl, __instance)) return true;
        __result = test.cartInjectVector;
        test.cartInjectFrames++;
        return false;
    }

    // ------------------------------------------------------------------
    // 产品状态读取（只读，不改产品）
    // ------------------------------------------------------------------
    private List<int> CartRidersOf(int key)
    {
        IDictionary riders = Map("cartRiders");
        return riders == null ? null : riders[key] as List<int>;
    }

    private static string JoinSlots(List<int> slots)
    {
        if (slots == null) return "-";
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < slots.Count; i++)
        {
            if (i > 0) text.Append(',');
            text.Append(slots[i]);
        }
        return text.ToString();
    }

    private int CartDriverOf(int key)
    {
        IDictionary drivers = Map("cartDrivers");
        object value = drivers == null ? null : drivers[key];
        return value == null ? CartNoDriverSlot : (int)value;
    }

    private bool TryCartAuthorityPose(int key, out Vector2 pose)
    {
        pose = Vector2.zero;
        IDictionary poses = Map("cartAuthoritativePose");
        object value = poses == null ? null : poses[key];
        if (value == null) return false;
        pose = (Vector2)value;
        return true;
    }

    // 产品自己的车辆身份（`private static int MineCartKey(MineCartController)`），夹具不重抄一遍哈希。
    private int FixtureCartKey(MineCartController cart)
    {
        MethodInfo method = typeof(EtgMultiplayerPlugin).GetMethod("MineCartKey", CartStatics);
        if (method == null) return 0;
        return (int)method.Invoke(null, new object[] { cart });
    }

    private static Vector2 CartCentre(MineCartController cart)
    {
        if (cart == null) return Vector2.zero;
        return cart.specRigidbody != null ? cart.specRigidbody.UnitCenter : (Vector2)cart.transform.position;
    }

    private static float CartAbsSpeed(MineCartController cart)
    {
        if (cart == null) return 0f;
        PathMover mover = cart.GetComponent<PathMover>();
        return mover == null ? 0f : mover.AbsPathSpeed;
    }

    // 本端身体离原生座位锚点的距离（乘员被钉住时应当 ≤ 1，锚点周围四个偏移里最远的是 0.5）。
    private float CartSeatDistance(PlayerController player)
    {
        return CartSeatDistanceFor(cartFixture, player);
    }

    private float CartSeatDistanceFor(MineCartController cart, PlayerController player)
    {
        if (cart == null || cart.attachTransform == null || player == null) return -1f;
        return ((Vector2)player.transform.position - (Vector2)cart.attachTransform.position).magnitude;
    }

    // 产品把本端身体钉在座位上靠的是每帧写位置（输入状态在 `SetInputOverride` 打开时会被读成 NoInput，
    // 所以这里读的是玩家自己的 `m_inputState` 字段，看不被 override 遮住的那一份）。
    private int CartRawInputState(PlayerController player)
    {
        FieldInfo field = typeof(PlayerController).GetField("m_inputState", Hidden);
        return field == null || player == null ? -1 : (int)field.GetValue(player);
    }

    private int CartNativeCarts()
    {
        int count = 0;
        foreach (MineCartController cart in UnityEngine.Object.FindObjectsOfType<MineCartController>())
            if (cart != null && cart.GetComponent<PathMover>() != null) count++;
        return count;
    }

    // ------------------------------------------------------------------
    // 原生 rider 槽诊断：`MineCartController.m_rider` / `m_secondaryRider` 是 protected，夹具直接读这两个
    // **原生**字段。产品的 `EnterLocalCartPin` 只写位置与输入状态、从不碰它们，所以"乘员端的原生槽被占"
    // 只可能来自原生的 `BecomeOccupied`，而原生全工程只有两个调用点：
    //   * `MineCartController.Interact`（产品在 `MineCartInteractPrefix` 里对非驾驶者拦掉）；
    //   * `HandlePreRigidbodyCollision` 的"翻滚进车"分支（要求 `IsDodgeRolling && previousMineCart != null`）。
    // 这一行就是用来把"是哪一条"钉死的：`occ=PLAYER` + `rider=<id>` 只在原生上车跑过之后才出现。
    // ------------------------------------------------------------------
    private static string CartObjectId(UnityEngine.Object target)
    {
        return target == null ? "none" : target.GetInstanceID().ToString(CultureInfo.InvariantCulture);
    }

    private static string CartNativeActor(MineCartController cart, string field)
    {
        if (cart == null) return "-";
        FieldInfo info = typeof(MineCartController).GetField(field, Hidden);
        if (info == null) return "?";
        return CartObjectId(info.GetValue(cart) as UnityEngine.Object);
    }

    private static string CartOccupation(MineCartController cart)
    {
        return cart == null ? "-" : cart.occupation.ToString();
    }

    private void LogCartNative(string stage)
    {
        PlayerController player = GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
        Log("CART-NATIVE " + stage + " role=" + role + " slot=" + Field<byte>("mySlot")
            + " cart=" + CartObjectId(cartFixture)
            + " occ=" + CartOccupation(cartFixture)
            + " rider=" + CartNativeActor(cartFixture, "m_rider")
            + " secondary=" + CartNativeActor(cartFixture, "m_secondaryRider")
            + " current=" + CartObjectId(player != null ? player.currentMineCart : null)
            + " localRole=" + Field<int>("cartLocalRole")
            + " driver=" + CartDriverOf(cartFixtureKey)
            + " riders=" + JoinSlots(CartRidersOf(cartFixtureKey)));
    }

    // 每秒一拍（测量窗口与收尾里的 0.4s/0.35s 采样都从这里过）。
    private bool CartNativeDue()
    {
        if (Time.unscaledTime < cartNativeNextSample) return false;
        cartNativeNextSample = Time.unscaledTime + 1f;
        return true;
    }

    // 本端是不是"干净的乘员"：原生主/副骑位都空、`PlayerController.currentMineCart` 也空。
    // 判据写成正面形式（不是"没观测到"），任何一条被原生写脏都会当场失败。
    private bool CartPassengerSeatIsFree(PlayerController player)
    {
        return Field<int>("cartLocalRole") == 2
            && cartFixture != null && cartFixture.occupation == MineCartController.CartOccupationState.EMPTY
            && CartNativeActor(cartFixture, "m_rider") == "none"
            && CartNativeActor(cartFixture, "m_secondaryRider") == "none"
            && player != null && player.currentMineCart == null;
    }

    private string CartPassengerSeatReport(PlayerController player)
    {
        return "occupation=" + CartOccupation(cartFixture)
            + " rider=" + CartNativeActor(cartFixture, "m_rider")
            + " secondary=" + CartNativeActor(cartFixture, "m_secondaryRider")
            + " current=" + CartObjectId(player != null ? player.currentMineCart : null)
            + " localRole=" + Field<int>("cartLocalRole") + " driver=" + CartDriverOf(cartFixtureKey);
    }

    // ------------------------------------------------------------------
    // 房间与路径：一条"车开得动"的直线格（两格边距 + 车格及其两侧都是地板）
    // ------------------------------------------------------------------
    private static bool CartLocalFloor(DungeonData data, RoomHandler room, int x, int y)
    {
        int ax = room.area.basePosition.x + x;
        int ay = room.area.basePosition.y + y;
        return data.CheckInBoundsAndValid(ax, ay) && data[ax, ay].type == CellType.FLOOR;
    }

    // 房间本地坐标。直线沿 axis 轴（true = x），带两格边距，且每一格周围 **3x3 全是地板**：
    // 车的碰撞盒与骑手的身体都会越过车心一格（实测车心在 `(cell.x, cell.y + 0.5)`），
    // 只要有一格是坑/墙，原生就会让骑手掉坑、把人从车上摘下来（权威侧随后按"离车超过 4 格"清人）。
    private static List<IntVector2> CartRun(RoomHandler room, bool horizontal)
    {
        DungeonData data = GameManager.Instance.Dungeon.data;
        IntVector2 size = room.area.dimensions;
        int limit = horizontal ? size.x : size.y;
        int span = horizontal ? size.y : size.x;
        List<IntVector2> best = new List<IntVector2>();
        for (int band = 2; band < span - 2; band++)
        {
            List<IntVector2> run = new List<IntVector2>();
            for (int step = 2; step < limit - 2; step++)
            {
                int x = horizontal ? step : band;
                int y = horizontal ? band : step;
                bool floor = CartLocalFloor(data, room, x, y)
                    && CartLocalFloor(data, room, x - 1, y) && CartLocalFloor(data, room, x + 1, y)
                    && CartLocalFloor(data, room, x, y - 1) && CartLocalFloor(data, room, x, y + 1);
                if (floor)
                {
                    run.Add(new IntVector2(x, y));
                    continue;
                }
                if (run.Count > best.Count) best = new List<IntVector2>(run);
                run.Clear();
            }
            if (run.Count > best.Count) best = new List<IntVector2>(run);
        }
        return best;
    }

    // 房间里若还坐着一个 `MineCartFactory`，四端进房后它会自己 spawn 车（`IsAnyPlayerInRoom` + `DelayBetweenCarts`）：
    // 那些车沿房间自己的轨道跑、互相推（`HandlePushCarts` 每帧给被推的车 +1 速度）、并把碰到的骑手击退。
    // 上一跑的"驾驶者被权威按离车 > 4 清掉"就是这种干扰的形态：骑手输入停了之后车的速度还从 5 涨到 9。
    private static bool CartRoomHasFactory(RoomHandler room)
    {
        return room.GetComponentsAbsoluteInRoom<MineCartFactory>().Count > 0;
    }

    // 先看入口房（四人开局就在那里、通常没有敌人），再按固定顺序看其余房间。
    private static RoomHandler ChooseCartRoom(out List<IntVector2> path)
    {
        path = null;
        DungeonData data = GameManager.Instance.Dungeon.data;
        List<RoomHandler> order = new List<RoomHandler>();
        if (data.Entrance != null) order.Add(data.Entrance);
        List<RoomHandler> rest = new List<RoomHandler>();
        foreach (RoomHandler candidate in data.rooms)
            if (candidate != null && candidate != data.Entrance && candidate.area != null) rest.Add(candidate);
        rest.Sort(delegate(RoomHandler a, RoomHandler b)
        {
            int x = a.area.basePosition.x.CompareTo(b.area.basePosition.x);
            if (x != 0) return x;
            int y = a.area.basePosition.y.CompareTo(b.area.basePosition.y);
            if (y != 0) return y;
            return a.area.dimensions.x.CompareTo(b.area.dimensions.x);
        });
        order.AddRange(rest);
        // 两趟：先只用"没有 MineCartFactory"的房间；一个都没有才退回到有 factory 的房间（把选择记下来）。
        for (int pass = 0; pass < 2; pass++)
        {
            foreach (RoomHandler room in order)
            {
                if (pass == 0 && CartRoomHasFactory(room)) continue;
                List<IntVector2> horizontal = CartRun(room, true);
                List<IntVector2> vertical = CartRun(room, false);
                List<IntVector2> best = horizontal.Count >= vertical.Count ? horizontal : vertical;
                if (best.Count < 3) continue;
                // 只取前 5 格（4 个单位的行程）：驾驶者满舵时车**最多**跑到路径末端，而末端仍在房间里。
                // 第一次跑到这个房间的最长直线（16 格）时，车沿路径冲出房间 ⇒ 权威侧按"离房"把四个人全清了
                // （`rider evicted ... (left the cart)`），夹具后面所有读数都跟着没了。夹具自己把行程框住。
                if (best.Count > 5) best = best.GetRange(0, 5);
                path = best;
                return room;
            }
        }
        return null;
    }

    // ------------------------------------------------------------------
    // 种一辆与产品契约同身份的车
    // ------------------------------------------------------------------
    private MineCartController SpawnCartFixture(RoomHandler room, List<IntVector2> path, out string failure)
    {
        SerializedPath ignored;
        return SpawnCartFixture(room, path, out failure, out ignored);
    }

    private MineCartController SpawnCartFixture(RoomHandler room, List<IntVector2> path, out string failure,
        out SerializedPath serializedPath)
    {
        failure = null;
        serializedPath = null;
        DungeonPlaceableBehaviour prefab = null;
        try { prefab = RobotDave.GetMineCartPrefab(); }
        catch (Exception error) { failure = "RobotDave.GetMineCartPrefab threw: " + error.Message; }
        if (prefab == null)
        {
            // 退路一：场景里任何一辆 `MineCartFactory` 自己引用的 prefab（vanilla 放车用的就是它）。
            foreach (MineCartFactory factory in UnityEngine.Object.FindObjectsOfType<MineCartFactory>())
                if (factory != null && factory.MineCartPrefab != null) { prefab = factory.MineCartPrefab; break; }
            // 退路二：场景里已经有一辆车（vanilla 放的），拿它的 GameObject 当模板克隆 —— `Path` 是
            // NonSerialized，克隆体不会继承路径，下面的代码照样给它灌一条自己的路径。
            if (prefab == null)
                foreach (MineCartController existing in UnityEngine.Object.FindObjectsOfType<MineCartController>())
                    if (existing != null) { prefab = existing; break; }
        }
        if (prefab == null)
        {
            if (failure == null) failure = "no mine-cart prefab is reachable from the game's own resources";
            return null;
        }
        IntVector2 start = path[0];
        Vector3 position = new Vector3(room.area.basePosition.x + start.x,
            room.area.basePosition.y + start.y + 0.5f, 0f);
        GameObject created = UnityEngine.Object.Instantiate(prefab.gameObject, position, Quaternion.identity);
        MineCartController cart = created.GetComponent<MineCartController>();
        PathMover mover = created.GetComponent<PathMover>();
        if (cart == null || mover == null)
        {
            failure = "the game's mine-cart prefab carries no MineCartController/PathMover";
            UnityEngine.Object.Destroy(created);
            return null;
        }
        // 路径必须在 `PathMover.Start` 之前灌好（Path 是 NonSerialized，prefab 上永远是 null）。
        // 刚体也先 Initialize：`PathToNextNode` 要往 `specRigidbody` 上写路径目标。
        SpeculativeRigidbody body = created.GetComponentInChildren<SpeculativeRigidbody>();
        if (body != null) body.Initialize();
        SerializedPath serialized = new SerializedPath(new IntVector2(start.x, start.y));
        serialized.nodes.Clear();
        foreach (IntVector2 cell in path)
        {
            SerializedPathNode node = new SerializedPathNode(cell);
            node.placement = SerializedPathNode.SerializedNodePlacement.Center;   // RoomPosition = 格心
            serialized.nodes.Add(node);
        }
        serialized.wrapMode = SerializedPath.SerializedPathWrapMode.Once;          // 走到头就停，位移可测
        serialized.overrideSpeed = -1f;                                            // 速度只由原生骑手输入决定
        mover.Path = serialized;
        mover.PathStartNode = 0;
        mover.RoomHandler = room;
        mover.PathSpeed = 0f;                                                     // 空车不许自己沿路径跑
        // 无人推的车不许自己动（`MineCartController.Start` 会做 `ForceActive |= AlwaysMoving`）。
        cart.AlwaysMoving = false;
        cart.ForceActive = false;
        room.RegisterInteractable(cart);
        serializedPath = serialized;
        return cart;
    }

    // ------------------------------------------------------------------
    // 测量窗口：本端的虚拟摇杆按住给定位移向量，记录本端那辆车的峰值速度与位移。
    // 四端在窗口里都被接管（不按的那几端注入零向量）—— 真人按键/手柄不能混进这段测量。
    // 窗口里还记录"这次注入真的发生了多少帧"：0 帧说明补丁没落在本端那个 Move 实例上，
    // 那么"车没动"就是**空断言**，所以下面每条判据都要求它 > 0。
    // `minTravel > 0`：车的中心一旦离起点走了这么多就收手（读数按像素量化，见
    // `CartProbeDriverMinTravel` 的注释）；不按的那几端传 0，走满整段时长。
    // ------------------------------------------------------------------
    private IEnumerator CartInputWindow(Vector2 vector, float seconds, float minTravel)
    {
        return CartInputWindow(cartFixture, vector, seconds, minTravel);
    }

    // 参数化版本：追加的"一人一辆"阶段要驱动**本端自己那辆车**（不是夹具种的那辆），所以把车当参数传进来。
    // 上面那个一元版本（第一阶段一直用的那个）转调这里，语义一字不改。
    private IEnumerator CartInputWindow(MineCartController cart, Vector2 vector, float seconds, float minTravel)
    {
        cartWindowPeak = 0f;
        cartWindowDelta = 0f;
        cartWindowFrames = 0;
        if (cart == null) yield break;
        // 手柄热插拔会让 BraveInput 重建实例/动作集，每开一次窗口都重新取一遍本端那个轴。
        if (cartLocalPlayer != null)
        {
            BraveInput input = BraveInput.GetInstanceForPlayer(cartLocalPlayer.PlayerIDX);
            if (input != null && input.ActiveActions != null) cartMoveControl = input.ActiveActions.Move;
        }
        Vector2 before = CartCentre(cart);
        long framesBefore = cartInjectFrames;
        cartInjectVector = vector;
        cartInjectArmed = true;
        float until = Time.unscaledTime + seconds;
        float nextSample = Time.unscaledTime;
        while (Time.unscaledTime < until)
        {
            cartWindowPeak = Mathf.Max(cartWindowPeak, CartAbsSpeed(cart));
            if (minTravel > 0f && (CartCentre(cart) - before).magnitude >= minTravel)
            {
                Log("CART-WINDOW cut role=" + role + " travel=" + Number((CartCentre(cart) - before).magnitude)
                    + " needed=" + Number(minTravel));
                break;
            }
            if (Time.unscaledTime >= nextSample)
            {
                nextSample = Time.unscaledTime + 0.4f;
                LogCartBody("window");
            }
            if (CartNativeDue()) LogCartNative("window");
            yield return null;
        }
        cartInjectArmed = false;
        cartWindowFrames = cartInjectFrames - framesBefore;
        cartWindowDelta = (CartCentre(cart) - before).magnitude;
    }

    // 车停下来 + 10Hz 的位姿上报/镜像走完最后一拍。
    private IEnumerator CartSettle()
    {
        Vector2 previous = CartCentre(cartFixture);
        float stableSince = -1f;
        float until = Time.unscaledTime + 3f;
        float nextSample = Time.unscaledTime;
        // host 侧逐帧采样：权威侧清人只看两个量（离车 > 4、离房），所以这两条在这里逐帧留证。
        float maxSpeed = 0f;
        float maxDriverDistance = 0f;
        int roomMismatchFrames = 0;
        int outOfCartFrames = 0;
        while (Time.unscaledTime < until)
        {
            Vector2 current = CartCentre(cartFixture);
            if ((current - previous).magnitude > CartStillDistance) { previous = current; stableSince = -1f; }
            else if (stableSince < 0f) stableSince = Time.unscaledTime;
            else if (Time.unscaledTime - stableSince > 0.5f) break;
            maxSpeed = Mathf.Max(maxSpeed, CartAbsSpeed(cartFixture));
            PlayerController rider = GameManager.Instance.PrimaryPlayer;
            if (role == "A" && rider != null && cartFixture != null)
            {
                // 权威侧清 slot 0 用的是它**自己**那份量法（`TryRiderPosition(0)` ⇒ `PrimaryPlayer.CenterPosition`），
                // 这里直接调产品那个私有函数，避免"夹具量法 ≠ 产品量法"造成的口径分歧。
                MethodInfo tryRider = typeof(EtgMultiplayerPlugin).GetMethod("TryRiderPosition", Hidden);
                Vector2 authoritative = Vector2.zero;
                bool known = false;
                if (tryRider != null)
                {
                    object[] argv = new object[] { 0, Vector2.zero };
                    known = (bool)tryRider.Invoke(mod, argv);
                    authoritative = (Vector2)argv[1];
                }
                maxDriverDistance = Mathf.Max(maxDriverDistance,
                    known ? (authoritative - current).magnitude : -1f);
                if (known && authoritative.GetAbsoluteRoom() != cartFixture.transform.position.GetAbsoluteRoom())
                    roomMismatchFrames++;
                if (rider.currentMineCart != cartFixture) outOfCartFrames++;
            }
            if (Time.unscaledTime >= nextSample)
            {
                nextSample = Time.unscaledTime + 0.35f;
                LogCartBody("settle");
                LogCartCensus("settle");
            }
            if (CartNativeDue()) LogCartNative("settle");
            yield return null;
        }
        if (role == "A")
            Log("CART-SETTLE role=A maxSpeed=" + Number(maxSpeed) + " maxDriverDistance=" + Number(maxDriverDistance)
                + " roomMismatchFrames=" + roomMismatchFrames + " outOfCartFrames=" + outOfCartFrames
                + " occupation=" + (cartFixture != null ? cartFixture.occupation.ToString() : "-")
                + " evictions=" + Field<long>("cartEvictions")
                + " riders=" + JoinSlots(CartRidersOf(cartFixtureKey)));
        yield return YieldUnscaled(1.1f);
    }

    // 每端每秒打一次"场景里到底有几辆车"：夹具自己那辆 + 原生可能 spawn 出来的那些。
    // 车被推挤（`PathSpeed` 在骑手输入停了之后还在涨）时，这份花名册就是唯一的证据。
    private void LogCartCensus(string stage)
    {
        StringBuilder text = new StringBuilder();
        int count = 0;
        foreach (MineCartController cart in UnityEngine.Object.FindObjectsOfType<MineCartController>())
        {
            if (cart == null) continue;
            count++;
            text.Append(" [id=").Append(cart.GetInstanceID())
                .Append(" at=").Append(Number(cart.transform.position.x)).Append(",")
                .Append(Number(cart.transform.position.y))
                .Append(" occ=").Append(cart.occupation.ToString())
                .Append(" key=").Append(FixtureCartKey(cart)).Append("]");
        }
        Log("CART-CENSUS " + stage + " role=" + role + " carts=" + count + text);
    }

    // 每端在测量窗口/收尾里各打一拍：本端身体在不在车上、有没有在坠落、离车多远、车多快、权威表长什么样。
    // 上一次实跑就是靠这类读数才看清"驾驶者被权威清掉"这件事（清人判据是离房或离车 > 4 格）。
    private void LogCartBody(string stage)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (player == null || cartFixture == null) return;
        Vector2 centre = CartCentre(cartFixture);
        Log("CART-BODY " + stage + " role=" + role + " slot=" + Field<byte>("mySlot")
            + " inCart=" + (player.currentMineCart == cartFixture ? 1 : 0)
            + " falling=" + (player.IsFalling ? 1 : 0)
            + " bodyDistance=" + Number(((Vector2)player.transform.position - centre).magnitude)
            + " centreDistance=" + Number(((Vector2)player.CenterPosition - centre).magnitude)
            + " speed=" + Number(CartAbsSpeed(cartFixture))
            + " pathSpeed=" + Number(cartFixtureMover != null ? cartFixtureMover.PathSpeed : 0f)
            + " occupation=" + (cartFixture != null ? cartFixture.occupation.ToString() : "-")
            + " riders=" + JoinSlots(CartRidersOf(cartFixtureKey))
            + " localRole=" + Field<int>("cartLocalRole"));
    }

    private IEnumerator CartBarrier(string stage)
    {
        Mark(stage);
        yield return WaitFor(stage + " four ends", delegate { return AllMarked(stage); }, 40f);
    }

    // ------------------------------------------------------------------
    // 待命点：产品在 host 侧对**自己**的玩家量的是 `player.CenterPosition`，对**远端**量的是姿态流里
    // 那一份位置 —— 也就是客户端的 `transform`（`WarpToPoint` 里 `transform.position = targetPoint`
    // 送出去的就是它的 transform）。两个点相差一个 `bodyShift`（实测每端 0.3~0.8，且随角色/精灵不同），
    // 所以把这两个点**对称**摆在 `centre + desired * 0.95` 两侧（`spot = 目标 - bodyShift/2`），
    // 最远的一侧也只剩 ~1.4 格，离产品的 2 格上限留 0.6 格余量。
    // 只按 transform 摆 1.5 的那一版就是这么死的：远端那一侧被产品算出 2.03，整晚只看到
    // `board refused, requester out of interact range`。
    // ------------------------------------------------------------------
    private static Vector2 CartWaitingSpot(PlayerController player, Vector2 centre, Vector2 desired)
    {
        Vector2 shift = (Vector2)player.CenterPosition - (Vector2)player.transform.position;
        return centre + desired * 0.95f - shift * 0.5f;
    }

    private static void CartPlace(PlayerController player, Vector2 centre, Vector2 desired)
    {
        player.WarpToPoint(CartWaitingSpot(player, centre, desired), false, true);
        player.specRigidbody.Velocity = Vector2.zero;
    }

    // host 侧对**远端**的量法（与产品自己的量法逐字一致）：姿态流里的位置到车的 `UnitCenter`。
    // 远端上车被拒时，这是唯一能看的证据。同时把 host 自己那一份、以及"车/人是不是还在原来的房间"
    // 一起打出来 —— 权威侧的清人判据（离房 / 离车超过 4 格）就是靠这两个数。
    private void LogCartEdge(int key)
    {
        if (role != "A" || cartFixture == null) return;
        Vector2 centre = CartCentre(cartFixture);
        RoomHandler cartRoom = cartFixture.transform.position.GetAbsoluteRoom();
        PlayerController self = GameManager.Instance.PrimaryPlayer;
        if (self != null)
            Log("CART-EDGE slot=0 netPos=" + Number(self.CenterPosition.x) + "," + Number(self.CenterPosition.y)
                + " distance=" + Number(((Vector2)self.CenterPosition - centre).magnitude)
                + " room=" + (self.CenterPosition.GetAbsoluteRoom() == cartRoom ? 1 : 0));
        foreach (DictionaryEntry entry in Map("remotePlayers"))
        {
            object state = entry.Value;
            if (!Value<bool>(state, "hasPos")) continue;
            Vector2 position = Value<Vector3>(state, "netPos");
            Log("CART-EDGE slot=" + entry.Key + " netPos=" + Number(position.x) + "," + Number(position.y)
                + " distance=" + Number((position - centre).magnitude)
                + " room=" + (position.GetAbsoluteRoom() == cartRoom ? 1 : 0)
                + " age=" + Number(Time.unscaledTime - Value<float>(state, "lastPacketTime")));
        }
        Log("CART-EDGE cart=" + Number(cartFixture.transform.position.x) + "," + Number(cartFixture.transform.position.y)
            + " cartRoom=" + (cartRoom != null && cartFixtureRoom != null ? (cartRoom == cartFixtureRoom ? 1 : 0) : -1)
            + " speed=" + Number(CartAbsSpeed(cartFixture)) + " riders=" + JoinSlots(CartRidersOf(key)));
    }

    // 契约断言同时进两个账本：RESULT 行（夹具）与 PRODUCT-* 行（产品）。
    private void CheckCart(bool passed, string message)
    {
        CheckProduct(passed, message);
        Check(passed, message);
    }

    // ==================================================================
    // P4-8 追加：D27 客户端碾压伤害 + "一人一辆"（席位计划 / 每人一辆 / 同轨不互相卡位）
    //
    // 这一段**不改**上面任何既有阶段：上面那条链（共乘一辆车、只有驾驶者能推进、驾驶权顺延）继续原样跑，
    // 它证明的是"一辆车仍然能载四个人、驾驶者唯一"。追加的两段证明的是新语义：
    //   U：客户端驾驶者碾敌的伤害落到主机上（正例），而"不是驾驶者 / 离得太远"的同名伤害不许被认成矿车碾压（反例）。
    //   S/T：四端算出同一组车位（数量 = max(原生车数, 会话人数)）；每人一辆、每辆一名司机；
    //        四端各自的输入都能推动**自己那辆**车（同一条路径上四辆车同时跑 ⇒ 不互相卡位）。
    // ==================================================================
    private const string CartCrushSource = "Minecart Damage";
    private const int CartSeatRunCells = 7;    // 席位房需要的直道长度（4 辆车各隔 2 格 ⇒ 至少 7 格）
    private const int CartSeatRunCap = 12;     // 直道最多用这么长（别让车跑到房间外）
    private const int CartSlots = 4;

    private MineCartController seatOwnCart;
    private MineCartController seatNativeCart;
    private PathMover seatNativeMover;
    private RoomHandler seatRoom;
    private List<IntVector2> seatPath;
    private Vector2 seatDirection;
    private int seatOwnKey;
    private int seatRoomKey;
    private int seatNativeCount = -1;
    private int seatExtraCount = -1;
    private int seatManagedCount = -1;
    private int seatPlanTarget = -1;
    private int seatPlayers = -1;
    private long seatSpawnedCount = -1L;
    private long seatFailureCount = -1L;
    private long seatPairRegistrations = -1L;
    private float seatMinSpacing = -1f;
    private int seatExceptionVersions;
    // 第 14 轮：等产品自己的托管集合收敛所花的时间（读数，不判红；等不到时两条 Check 照旧红）。
    private int seatConvergeMs = -1;
    private int seatExceptionMissing;
    private bool seatStageRan;
    private bool seatDriveRan;
    private float seatDrivePeak;
    private float seatDriveDelta;
    private long seatDriveFrames;
    private int seatCrushSpawnId;
    private long seatAppliedBefore;
    private long seatRequestsBefore;
    private float seatCrushHealthBefore = -1f;
    private long crushReportedDelta = -1L;
    private float crushNearDistance = -1f;
    private float crushFarDistance = -1f;
    private int crushRole = 0;          // 0 = 这一端没做碾压探针；1 = 驾驶者正例；2 = 乘员反例
    private int crushLanded = -1;       // 主机：这一发客户端碾压有没有真的落到自己那具敌人身上

    private static string Number(int value) { return value.ToString(CultureInfo.InvariantCulture); }

    private static int SeatRoomKey(RoomHandler room)
    {
        MethodInfo method = typeof(EtgMultiplayerPlugin).GetMethod("MineCartRoomKey", CartStatics);
        return method == null ? 0 : (int)method.Invoke(null, new object[] { room });
    }

    private static float SeatCrushRange()
    {
        FieldInfo info = typeof(EtgMultiplayerPlugin).GetField("MineCartCrushRange", CartStatics);
        return info == null ? -1f : (float)info.GetValue(null);
    }

    private List<int> SeatRoomKeys(string field)
    {
        IDictionary table = Map(field);
        if (table == null || seatRoomKey == 0) return null;
        return table[seatRoomKey] as List<int>;
    }

    // 席位房自己的车位表 = 该房的原生车 ∪ 该房补出来的车（升序）。
    // **不能用全层的 `cartSeatManagedList`**：这一层若还有别的矿车房，它的车也在那张全层表里，
    // 那么"这个房间的车数"和"slot -> 车"的映射都会被别的房间带偏。
    private List<int> SeatRoomManaged()
    {
        List<int> natives = SeatRoomKeys("cartSeatNativeKeys");
        List<int> extras = SeatRoomKeys("cartSeatRoomExtras");
        List<int> merged = new List<int>();
        if (natives != null) merged.AddRange(natives);
        if (extras != null) merged.AddRange(extras);
        merged.Sort();
        return merged;
    }

    private MineCartController SeatCartByKey(int key)
    {
        foreach (MineCartController cart in UnityEngine.Object.FindObjectsOfType<MineCartController>())
        {
            if (cart == null) continue;
            if (FixtureCartKey(cart) == key) return cart;
        }
        return null;
    }

    // 席位车的起点格（用产品自己排定的起点节点号换算，断言的是"它排了什么"，不是渲染位置）。
    private float SeatStartSpacing(List<int> managed)
    {
        List<int> nativeStarts = SeatRoomKeys("cartSeatNativeStarts");
        List<int> slotStarts = SeatRoomKeys("cartSeatSlotStart");
        if (nativeStarts == null || slotStarts == null || seatPath == null) return -1f;
        List<IntVector2> cells = new List<IntVector2>();
        foreach (int node in nativeStarts)
            if (node >= 0 && node < seatPath.Count) cells.Add(seatPath[node]);
        foreach (int node in slotStarts)
            if (node >= 0 && node < seatPath.Count) cells.Add(seatPath[node]);
        if (cells.Count != (managed == null ? 0 : managed.Count)) return -1f;
        float min = float.MaxValue;
        for (int i = 0; i < cells.Count; i++)
            for (int j = i + 1; j < cells.Count; j++)
                min = Mathf.Min(min, Mathf.Max(Mathf.Abs(cells[i].x - cells[j].x), Mathf.Abs(cells[i].y - cells[j].y)));
        return cells.Count < 2 ? -1f : min;
    }

    // 车-车例外覆盖：每一对车**双向**都要能读出 `IsSpecificCollisionException`（那是物理引擎里的生效点）。
    private void SeatExceptionCoverage(List<int> managed)
    {
        seatExceptionVersions = 0;
        seatExceptionMissing = 0;
        if (managed == null) return;
        for (int i = 0; i < managed.Count; i++)
        {
            for (int j = i + 1; j < managed.Count; j++)
            {
                MineCartController left = SeatCartByKey(managed[i]);
                MineCartController right = SeatCartByKey(managed[j]);
                if (left == null || right == null || left.specRigidbody == null || right.specRigidbody == null)
                {
                    seatExceptionMissing += 2;
                    continue;
                }
                if (left.specRigidbody.IsSpecificCollisionException(right.specRigidbody)) seatExceptionVersions++;
                else seatExceptionMissing++;
                if (right.specRigidbody.IsSpecificCollisionException(left.specRigidbody)) seatExceptionVersions++;
                else seatExceptionMissing++;
            }
        }
    }

    // 一人一辆 / 每车一名司机：读权威表在本端的镜像。
    //   * 有人的车必须恰好一名司机，而且司机必须是车上的人；
    //   * 一位玩家不能同时当两辆车的司机；
    //   * 追加阶段自己安排的是"一人一辆"，所以有人的车应当恰好一名乘员。
    private bool SeatTableInvariants(out string report)
    {
        IDictionary riders = Map("cartRiders");
        IDictionary drivers = Map("cartDrivers");
        int[] driverCart = new int[CartSlots];
        for (int i = 0; i < driverCart.Length; i++) driverCart[i] = -1;
        StringBuilder text = new StringBuilder();
        bool ok = riders != null;
        if (riders != null)
        {
            foreach (DictionaryEntry entry in riders)
            {
                int key = (int)entry.Key;
                List<int> table = entry.Value as List<int>;
                if (table == null || table.Count == 0) continue;
                object driverValue = drivers == null ? null : drivers[key];
                int driver = driverValue == null ? CartNoDriverSlot : (int)driverValue;
                text.Append(" [key=").Append(Number(key)).Append(" riders=").Append(JoinSlots(table))
                    .Append(" driver=").Append(Number(driver)).Append("]");
                if (driver == CartNoDriverSlot || !table.Contains(driver)) ok = false;
                if (table.Count > 1) ok = false;
                for (int i = 0; i < table.Count; i++)
                {
                    int slot = table[i];
                    if (slot != driver || slot <= 0 || slot >= driverCart.Length) continue;
                    if (driverCart[slot] >= 0 && driverCart[slot] != key) ok = false;
                    driverCart[slot] = key;
                }
            }
        }
        report = text.ToString();
        return ok;
    }

    // 只认"当下没有活敌人"的房间放席位：`HasActiveEnemies` 只看**已经激活**的敌人，
    // 一间没进去过的房间在它眼里是空的，可一旦四个玩家被摆进去，里面休眠的敌人就会醒过来打人。
    // 所以这里直接数房间里的 `AIActor`（含休眠的），只放行"一个活敌人都没有"的房间。
    private static bool SeatRoomIsClean(RoomHandler room)
    {
        if (room == null || room.area == null || room.area.runtimePrototypeData == null) return false;
        if (CartRoomHasFactory(room)) return false;                       // 工厂房不受席位计划管（明写的例外）
        if (room.GetComponentsAbsoluteInRoom<MineCartController>().Count != 0) return false;
        foreach (AIActor actor in room.GetComponentsAbsoluteInRoom<AIActor>())
        {
            if (actor == null || actor.IsGone) continue;
            if (actor.healthHaver != null && actor.healthHaver.IsAlive) return false;
        }
        if (room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS) return false;
        return true;
    }

    private static RoomHandler ChooseSeatRoom(RoomHandler cartRoom, out List<IntVector2> path)
    {
        path = null;
        DungeonData data = GameManager.Instance.Dungeon.data;
        List<RoomHandler> order = new List<RoomHandler>();
        if (data.Entrance != null && data.Entrance != cartRoom) order.Add(data.Entrance);
        List<RoomHandler> rest = new List<RoomHandler>();
        foreach (RoomHandler candidate in data.rooms)
            if (candidate != null && candidate != cartRoom && candidate != data.Entrance) rest.Add(candidate);
        rest.Sort(delegate(RoomHandler a, RoomHandler b)
        {
            if (a == null || a.area == null) return b == null || b.area == null ? 0 : 1;
            if (b == null || b.area == null) return -1;
            int x = a.area.basePosition.x.CompareTo(b.area.basePosition.x);
            if (x != 0) return x;
            int y = a.area.basePosition.y.CompareTo(b.area.basePosition.y);
            if (y != 0) return y;
            return a.area.dimensions.x.CompareTo(b.area.dimensions.x);
        });
        order.AddRange(rest);
        foreach (RoomHandler room in order)
        {
            if (!SeatRoomIsClean(room)) continue;
            List<IntVector2> horizontal = CartRun(room, true);
            List<IntVector2> vertical = CartRun(room, false);
            List<IntVector2> best = horizontal.Count >= vertical.Count ? horizontal : vertical;
            if (best.Count < CartSeatRunCells) continue;
            path = best.GetRange(0, Mathf.Min(best.Count, CartSeatRunCap));
            return room;
        }
        return null;
    }

    // 距离反例的落点：**同一个房间**里离车最远的那一角（换房间会碰上"遥远的房间里敌人不复制"的风险，
    // 同一房间最省事）。返回世界坐标，交给 `GetNearestAvailableCell` 落格。
    private static Vector2 ChooseCartFarSpot(RoomHandler room, Vector2 cartCentre)
    {
        if (room == null || room.area == null) return cartCentre;
        IntVector2 basePosition = room.area.basePosition;
        IntVector2 dimensions = room.area.dimensions;
        Vector2[] corners = new Vector2[]
        {
            new Vector2(basePosition.x + 1.5f, basePosition.y + 1.5f),
            new Vector2(basePosition.x + dimensions.x - 2.5f, basePosition.y + 1.5f),
            new Vector2(basePosition.x + 1.5f, basePosition.y + dimensions.y - 2.5f),
            new Vector2(basePosition.x + dimensions.x - 2.5f, basePosition.y + dimensions.y - 2.5f)
        };
        Vector2 best = cartCentre;
        float bestDistance = -1f;
        foreach (Vector2 corner in corners)
        {
            float distance = (corner - cartCentre).sqrMagnitude;
            if (distance > bestDistance) { bestDistance = distance; best = corner; }
        }
        return best;
    }

    private AIActor CartCrushActor(int id)
    {
        if (id <= 0) return null;
        object state = Map("enemyStates")[id];
        if (state == null) return null;
        return Value<AIActor>(state, "actor");
    }

    private static AIActor CartCrushTemplate()
    {
        if (EnemyDatabase.Instance == null) return null;
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null || string.IsNullOrEmpty(entry.name)) continue;
            string name = entry.name.ToLowerInvariant();
            if (!name.Contains("kin") && !name.Contains("shelleton") && !name.Contains("skeleton")) continue;
            AIActor prefab = EnemyDatabase.GetOrLoadByGuid(entry.myGuid);
            if (prefab == null || prefab.healthHaver == null) continue;
            if (prefab.healthHaver.IsBoss) continue;
            return prefab;
        }
        return null;
    }

    // 主机种一只**无害的**靶子：关掉行为/射击/AI 并钉在原地（与 teleport 夹具同一套手法），
    // 这样它在探针期间不会跑掉也不会反击，"谁在开车"就是唯一被测量的变量。
    private IEnumerator SpawnCartCrushEnemy(RoomHandler room, Vector2 where, string tag)
    {
        seatCrushSpawnId = 0;
        if (room == null || room.area == null) { Log("CART-CRUSH " + tag + ": no room to plant the probe enemy in"); yield break; }
        AIActor template = CartCrushTemplate();
        if (template == null) { Log("CART-CRUSH " + tag + ": no enemy template is reachable in this install"); yield break; }
        // `canPassOccupied: true`：车与四位玩家的格子都是"占用中"，探针靶子要能落在车边
        // （近距正例就必须落在碾压半径里，落到两格开外才是问题）。
        IntVector2? cell = room.GetNearestAvailableCell(where, template.Clearance, template.PathableTiles, true);
        if (!cell.HasValue) { Log("CART-CRUSH " + tag + ": no passable cell near the probe position"); yield break; }
        AIActor owned = AIActor.Spawn(template, cell.Value.ToVector2(), room, false, AIActor.AwakenAnimationType.Default, false);
        if (owned == null) { Log("CART-CRUSH " + tag + ": the native spawn returned nothing"); yield break; }
        if (owned.behaviorSpeculator != null) owned.behaviorSpeculator.enabled = false;
        if (owned.aiShooter != null) owned.aiShooter.enabled = false;
        owned.enabled = false;
        owned.State = AIActor.ActorState.Normal;
        owned.IsGone = false;
        if (owned.knockbackDoer != null) owned.knockbackDoer.SetImmobile(true, "etgm-cart-crush-fixture");
        owned.specRigidbody.Velocity = Vector2.zero;
        owned.specRigidbody.Reinitialize();
        yield return null;
        yield return null;
        foreach (DictionaryEntry pair in Map("enemyStates"))
            if (Value<AIActor>(pair.Value, "actor") == owned) { seatCrushSpawnId = (int)pair.Key; break; }
        Log("CART-CRUSH " + tag + ": planted a frozen probe enemy id=" + Number(seatCrushSpawnId) + " at "
            + cell.Value.x + "," + cell.Value.y + " room=" + room.area.basePosition.x + "," + room.area.basePosition.y);
    }

    // ------------------------------------------------------------------
    // U：客户端驾驶者碾敌的伤害必须落到主机上（D27）
    // ------------------------------------------------------------------
    private IEnumerator RunMineCartCrushStage(RoomHandler cartRoom, PlayerController player)
    {
        int slot = Field<byte>("mySlot");
        string descriptor = Path.Combine(root, "cart-crush-fixture.txt");
        int nearEnemyId = 0;
        int farEnemyId = 0;
        if (role == "A")
        {
            if (File.Exists(descriptor)) File.Delete(descriptor);
            object poseValue = Map("cartAuthoritativePose")[cartFixtureKey];
            Vector2 cartPose = poseValue == null ? CartCentre(cartFixture) : (Vector2)poseValue;
            yield return SpawnCartCrushEnemy(cartRoom, cartPose, "near");
            nearEnemyId = seatCrushSpawnId;
            yield return SpawnCartCrushEnemy(cartRoom, ChooseCartFarSpot(cartRoom, cartPose), "far");
            farEnemyId = seatCrushSpawnId;
            File.WriteAllText(descriptor + ".tmp", Number(nearEnemyId) + "\t" + Number(farEnemyId));
            File.Move(descriptor + ".tmp", descriptor);
        }
        yield return WaitFor("the host published the crush probe enemies", delegate
        {
            return File.Exists(descriptor);
        }, 30f);
        if (failed) yield break;
        string[] published = File.ReadAllText(descriptor).Trim().Split('\t');
        nearEnemyId = int.Parse(published[0], CultureInfo.InvariantCulture);
        farEnemyId = int.Parse(published[1], CultureInfo.InvariantCulture);
        Check(nearEnemyId > 0 && farEnemyId > 0, "cart crush: the host planted both probe enemies (near="
            + Number(nearEnemyId) + " far=" + Number(farEnemyId) + ")");
        if (failed) yield break;
        yield return WaitFor("both probe enemies exist on this end", delegate
        {
            AIActor near = CartCrushActor(nearEnemyId);
            AIActor far = CartCrushActor(farEnemyId);
            return near != null && far != null && near.healthHaver != null && far.healthHaver != null
                && near.specRigidbody != null && far.specRigidbody != null;
        }, 25f);
        if (failed) yield break;
        yield return CartBarrier("cart-crush-replicated");
        if (failed) yield break;

        AIActor nearActor = CartCrushActor(nearEnemyId);
        AIActor farActor = CartCrushActor(farEnemyId);
        bool driving = player != null && player.currentMineCart == cartFixture;
        crushNearDistance = nearActor == null ? -1f
            : (CartCentre(cartFixture) - (Vector2)nearActor.transform.position).magnitude;
        crushFarDistance = farActor == null ? -1f
            : (CartCentre(cartFixture) - (Vector2)farActor.transform.position).magnitude;
        long reportedBefore = Field<long>("enemyHitsReported");
        if (slot == 0)
        {
            seatAppliedBefore = Field<long>("enemyHitsApplied");
            seatRequestsBefore = Field<long>("hostHitRequestsReceived");
            seatCrushHealthBefore = nearActor != null && nearActor.healthHaver != null
                ? nearActor.healthHaver.GetCurrentHealth() : -1f;
            Log("CART-CRUSH host armed hp=" + Number(seatCrushHealthBefore) + " applied=" + seatAppliedBefore
                + " requests=" + seatRequestsBefore);
        }
        yield return CartBarrier("cart-crush-armed");
        if (failed) yield break;
        Log("CART-CRUSH armed role=" + role + " slot=" + slot + " driving=" + (driving ? 1 : 0)
            + " localRole=" + Field<int>("cartLocalRole") + " nearDistance=" + Number(crushNearDistance)
            + " farDistance=" + Number(crushFarDistance) + " range=" + Number(SeatCrushRange()));
        float healthBefore = nearActor != null && nearActor.healthHaver != null
            ? nearActor.healthHaver.GetCurrentHealth() : -1f;
        if (slot == 1)
        {
            // 正例：本端是这辆车的**原生驾驶者**，敌人在碾压半径里 ⇒ 这一发必须排队给主机，而不是被丢掉。
            crushRole = 1;
            CheckCart(driving, "cart crush: the probing client really drives the cart natively");
            CheckCart(crushNearDistance >= 0f && crushNearDistance <= SeatCrushRange(),
                "cart crush: the near probe enemy stands inside the crush radius (" + Number(crushNearDistance)
                + " <= " + Number(SeatCrushRange()) + ")");
            if (!failed && nearActor != null) nearActor.healthHaver.ApplyDamage(50f, cartFixtureDirection, CartCrushSource);
            crushReportedDelta = Field<long>("enemyHitsReported") - reportedBefore;
            float healthAfter = nearActor != null && nearActor.healthHaver != null
                ? nearActor.healthHaver.GetCurrentHealth() : -1f;
            CheckCart(crushReportedDelta > 0L,
                "cart crush: the driving client's crush damage is queued for the host instead of being dropped"
                + " (reported +" + crushReportedDelta + ")");
            CheckCart(Math.Abs(healthAfter - healthBefore) < 0.001f,
                "cart crush: the client does not apply the crush damage locally (health " + Number(healthBefore)
                + " -> " + Number(healthAfter) + ")");
            // 距离反例：同一个来源名、本端仍在驾驶，但敌人在碾压半径之外 ⇒ 不许算成这辆车的碾压。
            if (farActor != null && crushFarDistance > SeatCrushRange())
            {
                long farBefore = Field<long>("enemyHitsReported");
                farActor.healthHaver.ApplyDamage(50f, cartFixtureDirection, CartCrushSource);
                CheckCart(Field<long>("enemyHitsReported") == farBefore,
                    "cart crush: a minecart-source hit outside the crush radius is not attributed to this cart"
                    + " (distance " + Number(crushFarDistance) + " > " + Number(SeatCrushRange()) + ")");
            }
            else Log("CART-CRUSH far-negative not exercised on this end (distance=" + Number(crushFarDistance) + ")");
        }
        else if (slot == 2 || slot == 3)
        {
            // 反例：被钉在座位上的乘员（不是驾驶者），敌人同样在半径内 ⇒ 一样不许算成矿车碾压。
            crushRole = 2;
            CheckCart(!driving && Field<int>("cartLocalRole") == 2,
                "cart crush: the probing passenger really does not drive any cart (role="
                + Field<int>("cartLocalRole") + ")");
            CheckCart(crushNearDistance >= 0f && crushNearDistance <= SeatCrushRange(),
                "cart crush: the same near enemy is inside the radius for the passenger too ("
                + Number(crushNearDistance) + " <= " + Number(SeatCrushRange()) + ")");
            if (!failed && nearActor != null) nearActor.healthHaver.ApplyDamage(50f, cartFixtureDirection, CartCrushSource);
            crushReportedDelta = Field<long>("enemyHitsReported") - reportedBefore;
            CheckCart(crushReportedDelta == 0L,
                "cart crush: a pinned passenger's minecart-source call is not attributed to a cart it does not drive"
                + " (reported +" + crushReportedDelta + ")");
        }
        yield return CartBarrier("cart-crush-fired");
        if (failed) yield break;
        if (slot == 0)
        {
            yield return WaitFor("the client's crush hit lands on the host", delegate
            {
                return Field<long>("enemyHitsApplied") > seatAppliedBefore;
            }, 15f);
            if (failed) yield break;
            CheckCart(Field<long>("hostHitRequestsReceived") > seatRequestsBefore,
                "cart crush: the host received the driving client's hit request");
            CheckCart(Field<int>("hostAttributionSlot") == 1,
                "cart crush: the landed hit is credited to the client that drove the cart (attributed slot="
                + Number(Field<int>("hostAttributionSlot")) + ")");
            AIActor landed = CartCrushActor(nearEnemyId);
            float healthAfter = landed != null && landed.healthHaver != null
                ? landed.healthHaver.GetCurrentHealth() : -1f;
            crushLanded = seatCrushHealthBefore >= 0f && healthAfter < seatCrushHealthBefore ? 1 : 0;
            CheckCart(crushLanded == 1, "cart crush: the authoritative enemy really lost health from the client's"
                + " crush (" + Number(seatCrushHealthBefore) + " -> " + Number(healthAfter) + ")");
        }
        yield return CartBarrier("cart-crush-done");
    }

    // ------------------------------------------------------------------
    // S/T：四人各自一辆车（席位计划 + 每车一名司机 + 同轨不互相卡位）
    // ------------------------------------------------------------------
    private IEnumerator RunMineCartSeatStage(RoomHandler cartRoom, PlayerController player)
    {
        int slot = Field<byte>("mySlot");
        string descriptor = Path.Combine(root, "cart-seat-fixture.txt");
        string absent = descriptor + ".absent";
        List<IntVector2> path = null;
        if (role == "A")
        {
            if (File.Exists(descriptor)) File.Delete(descriptor);
            if (File.Exists(absent)) File.Delete(absent);
            RoomHandler picked = ChooseSeatRoom(cartRoom, out path);
            bool staged = picked != null && path != null;
            Log("CART-SEAT pick room="
                + (staged ? picked.area.basePosition.x + "," + picked.area.basePosition.y : "none")
                + " cells=" + (staged ? path.Count : 0));
            if (staged)
            {
                StringBuilder cells = new StringBuilder();
                foreach (IntVector2 cell in path)
                {
                    if (cells.Length > 0) cells.Append(';');
                    cells.Append(cell.x.ToString(CultureInfo.InvariantCulture)).Append(',')
                        .Append(cell.y.ToString(CultureInfo.InvariantCulture));
                }
                int roomX = picked.area.basePosition.x;
                int roomY = picked.area.basePosition.y;
                File.WriteAllText(descriptor + ".tmp", roomX.ToString(CultureInfo.InvariantCulture) + "\t"
                    + roomY.ToString(CultureInfo.InvariantCulture) + "\t"
                    + GameManager.Instance.CurrentRunSeed.ToString(CultureInfo.InvariantCulture) + "\n" + cells + "\n");
                File.Move(descriptor + ".tmp", descriptor);
            }
            else
            {
                File.WriteAllText(absent + ".tmp", "no clean room");
                File.Move(absent + ".tmp", absent);
            }
        }
        yield return WaitFor("the seat fixture layout", delegate
        {
            return File.Exists(descriptor) || File.Exists(absent);
        }, 30f);
        if (failed) yield break;
        if (!File.Exists(descriptor))
        {
            // 这一层没有第二间"没有敌人 / 没有工厂 / 没有车、而且有一段 ≥ 8 格直道"的房间 ⇒ 席位阶段跑不了。
            // 这是楼层布局限制、不是产品行为，所以**不判失败**；但日志里必须明写"这一跑没有覆盖席位断言"。
            Log("CART-SEAT skipped: the seeded floor has no clean room with a long enough clear run"
                + " (the seat-plan assertions are NOT covered by this run)");
            yield break;
        }
        string[] lines = File.ReadAllText(descriptor).Split('\n');
        string[] head = lines[0].Trim().Split('\t');
        int publishedRoomX = int.Parse(head[0], CultureInfo.InvariantCulture);
        int publishedRoomY = int.Parse(head[1], CultureInfo.InvariantCulture);
        int publishedSeed = int.Parse(head[2], CultureInfo.InvariantCulture);
        path = new List<IntVector2>();
        foreach (string item in lines[1].Trim().Split(';'))
        {
            string[] pair = item.Split(',');
            path.Add(new IntVector2(int.Parse(pair[0], CultureInfo.InvariantCulture),
                int.Parse(pair[1], CultureInfo.InvariantCulture)));
        }
        Check(GameManager.Instance.CurrentRunSeed == publishedSeed, "cart seat: all four ends run the same seed");
        Check(path.Count >= CartSeatRunCells, "cart seat: the published seat path carries at least " + CartSeatRunCells
            + " cells (" + path.Count + ")");
        RoomHandler room = null;
        foreach (RoomHandler candidate in GameManager.Instance.Dungeon.data.rooms)
            if (candidate != null && candidate.area != null
                && candidate.area.basePosition == new IntVector2(publishedRoomX, publishedRoomY)) room = candidate;
        Check(room != null, "cart seat: the published seat room exists on this end (" + publishedRoomX + ","
            + publishedRoomY + ")");
        Check(room != null && room.area != null && room.area.runtimePrototypeData != null,
            "cart seat: the seat room carries runtime prototype data (the seat plan only manages room-path carts)");
        if (failed) yield break;
        string spawnFailure;
        SerializedPath seatPathObject;
        seatNativeCart = SpawnCartFixture(room, path, out spawnFailure, out seatPathObject);
        Check(seatNativeCart != null, "cart seat: this end plants the room's own cart on the published path"
            + (spawnFailure == null ? "" : " (" + spawnFailure + ")"));
        if (failed) yield break;
        // 让这辆车**真的**算"房间自己放的"：产品的席位计划只认房间原型路径上的车（原生放车与工厂刷车都是这么接的），
        // 夹具自造的路径要显式登记进房间原型数据。四端各登记一次，登记的内容（这条路径的格）四端一致。
        if (room.area.runtimePrototypeData.paths == null)
            room.area.runtimePrototypeData.paths = new List<SerializedPath>();
        if (!room.area.runtimePrototypeData.paths.Contains(seatPathObject))
            room.area.runtimePrototypeData.paths.Add(seatPathObject);
        seatNativeMover = seatNativeCart.GetComponent<PathMover>();
        seatRoom = room;
        seatPath = path;
        seatRoomKey = SeatRoomKey(room);
        seatDirection = new Vector2(path[1].x - path[0].x, path[1].y - path[0].y).normalized;
        yield return YieldUnscaled(0.4f);
        Log("CART-SEAT planted key=" + Number(FixtureCartKey(seatNativeCart)) + " roomKey=" + Number(seatRoomKey)
            + " nodes=" + Number(path.Count));
        yield return WaitFor("the seat plan freezes the room and tops it up to the session size", delegate
        {
            List<int> natives = SeatRoomKeys("cartSeatNativeKeys");
            List<int> extras = SeatRoomKeys("cartSeatRoomExtras");
            return natives != null && natives.Count == 1 && natives[0] == FixtureCartKey(seatNativeCart)
                && extras != null && extras.Count == 3;
        }, 30f);
        if (failed) yield break;
        seatStageRan = true;
        List<int> seatNatives = SeatRoomKeys("cartSeatNativeKeys");
        List<int> seatExtras = SeatRoomKeys("cartSeatRoomExtras");
        // 第 14 轮（读数时机修正）：产品的节拍是"**先**扫手柄索引（`mineCartHandles`），**再**补车"，
        // 所以同一拍里补出来的 3 辆 slot 车要等到**下一拍**（0.5s 后）才进 `cartSeatManagedList`，
        // 也因此才进 `cartSeatBodies` / 例外登记。实测 `20260921-022209-251`：四端都读到 plan=4 而
        // `cartSeatManagedList` 只有 1 个键（floor=1283863157）⇒ "都在托管集合里" 与 "12 个方向的例外"
        // 两条判据同时红 —— 那是**读数比产品早一拍**，不是产品缺口（下一拍产品自己会收敛）。
        // 这里先等产品收敛（≤6s，每 0.25s 看一次），**判据不放宽**：等不到时下面两条 Check 照旧红。
        float seatConvergeDeadline = Time.realtimeSinceStartup + 6f;
        while (Time.realtimeSinceStartup < seatConvergeDeadline)
        {
            List<int> plannedKeys = SeatRoomManaged();
            List<int> liveKeys = FieldOr<List<int>>("cartSeatManagedList", new List<int>());
            if (plannedKeys != null && liveKeys != null)
            {
                bool allManaged = true;
                foreach (int key in plannedKeys)
                    if (!liveKeys.Contains(key)) { allManaged = false; break; }
                if (allManaged)
                {
                    SeatExceptionCoverage(plannedKeys);
                    if (seatExceptionMissing == 0) break;
                }
            }
            yield return YieldUnscaled(0.25f);
        }
        seatConvergeMs = Mathf.RoundToInt((Time.realtimeSinceStartup - (seatConvergeDeadline - 6f)) * 1000f);
        Log("CART-SEAT converge waitedMs=" + Number(seatConvergeMs) + " managed="
            + JoinSlots(FieldOr<List<int>>("cartSeatManagedList", new List<int>())));
        List<int> managed = SeatRoomManaged();
        List<int> floorManaged = FieldOr<List<int>>("cartSeatManagedList", new List<int>());
        seatNativeCount = seatNatives == null ? -1 : seatNatives.Count;
        seatExtraCount = seatExtras == null ? -1 : seatExtras.Count;
        seatManagedCount = managed == null ? -1 : managed.Count;
        seatPlanTarget = FieldOr<int>("cartSeatPlanTarget", -1);
        seatPlayers = FieldOr<int>("cartSeatPlayers", -1);
        seatSpawnedCount = FieldOr<long>("cartSeatSpawned", -1L);
        seatFailureCount = FieldOr<long>("cartSeatFailures", -1L);
        seatPairRegistrations = FieldOr<long>("cartSeatPairRegistrations", -1L);
        CheckCart(seatNativeCount == 1 && seatExtraCount == 3 && seatManagedCount == 4,
            "cart seat: the plan tops this room up to one cart per player (native " + Number(seatNativeCount)
            + " + extra " + Number(seatExtraCount) + " = " + Number(seatManagedCount) + ")");
        CheckCart(seatPlayers == 4 && seatExtraCount == Mathf.Max(seatNativeCount, seatPlayers) - seatNativeCount,
            "cart seat: the per-room target is max(native " + Number(seatNativeCount) + ", session "
            + Number(seatPlayers) + ")");
        CheckCart(seatFailureCount == 0L, "cart seat: no seat planting failed (failures=" + seatFailureCount + ")");
        bool covered = floorManaged != null && managed != null;
        if (covered && floorManaged != null && managed != null)
            foreach (int key in managed)
                if (!floorManaged.Contains(key)) covered = false;
        CheckCart(covered, "cart seat: this room's carts are all in the product's managed set (room="
            + JoinSlots(managed) + " floor=" + JoinSlots(floorManaged) + ")");
        seatMinSpacing = SeatStartSpacing(managed);
        CheckCart(seatMinSpacing >= 2f, "cart seat: the four seat carts start on distinct cells at least two cells"
            + " apart on the same path (min spacing " + Number(seatMinSpacing) + ")");
        SeatExceptionCoverage(managed);
        CheckCart(seatExceptionMissing == 0 && seatExceptionVersions >= 6,
            "cart seat: every pair of seat carts carries a two-way specific collision exception (directions "
            + Number(seatExceptionVersions) + ", missing " + Number(seatExceptionMissing) + ")");
        Log("CART-SEAT plan role=" + role + " roomKey=" + Number(seatRoomKey) + " natives=" + JoinSlots(seatNatives)
            + " extras=" + JoinSlots(seatExtras) + " managed=" + JoinSlots(managed) + " minSpacing="
            + Number(seatMinSpacing) + " pairs=" + seatPairRegistrations);
        // 四端一致：把本端算出来的席位表写出去，主机读四份逐字比（"四端车数一致 / 车位一致"就是这条）。
        File.WriteAllText(Path.Combine(directory, "seat-keys.tsv"), Number(seatRoomKey) + "\t" + JoinSlots(seatNatives)
            + "\t" + JoinSlots(seatExtras) + "\t" + JoinSlots(managed) + "\t" + Number(seatPlanTarget) + "\t"
            + Number(seatPlayers));
        yield return CartBarrier("cart-seat-published");
        if (failed) yield break;
        if (role == "A")
        {
            string first = null;
            bool identical = true;
            foreach (string peer in Roles)
            {
                string text = File.ReadAllText(Path.Combine(Path.Combine(root, peer), "seat-keys.tsv")).Trim();
                if (first == null) first = text;
                else if (text != first) identical = false;
            }
            CheckCart(identical, "cart seat: all four ends compute the same seat table (" + first + ")");
        }
        yield return CartBarrier("cart-seat-agreed");
        if (failed) yield break;

        // 先把夹具那辆车上的乘员请下来（他们这一阶段要开自己的车），否则"一人不占两车"会拒绝上车。
        if (slot >= 1)
        {
            if (player.currentMineCart == cartFixture) cartFixture.EvacuateSpecificPlayer(player, false);
            else if (Field<int>("cartLocalRole") == 2) cartFixture.Interact(player);
        }
        yield return WaitFor("the probe cart is empty again", delegate
        {
            List<int> riders = CartRidersOf(cartFixtureKey);
            return riders == null || riders.Count == 0;
        }, 25f);
        if (failed) yield break;
        yield return CartBarrier("cart-seat-cleared");
        if (failed) yield break;
        managed = SeatRoomManaged();
        CheckCart(managed != null && managed.Count > slot, "cart seat: the seat table has an entry for this end"
            + " (slot=" + Number(slot) + " managed=" + JoinSlots(managed) + ")");
        if (failed) yield break;
        seatOwnKey = managed[slot];
        seatOwnCart = SeatCartByKey(seatOwnKey);
        CheckCart(seatOwnCart != null, "cart seat: this end can see the cart it owns (key=" + Number(seatOwnKey) + ")");
        if (failed) yield break;
        Vector2 perpendicular = new Vector2(-seatDirection.y, seatDirection.x);
        CartPlace(player, CartCentre(seatOwnCart), perpendicular);
        yield return CartBarrier("cart-seat-staged");
        if (failed) yield break;
        yield return YieldUnscaled(0.9f);
        CartPlace(player, CartCentre(seatOwnCart), perpendicular);
        seatOwnCart.Interact(player);
        yield return WaitFor("this end owns one cart and holds its driver seat", delegate
        {
            List<int> riders = CartRidersOf(seatOwnKey);
            return riders != null && riders.Count == 1 && riders[0] == slot && CartDriverOf(seatOwnKey) == slot;
        }, 30f);
        if (failed) yield break;
        yield return CartBarrier("cart-seat-boarded");
        if (failed) yield break;
        yield return WaitFor("this end's own body rides its own cart natively", delegate
        {
            return player.currentMineCart == seatOwnCart && Field<int>("cartLocalRole") == 1;
        }, 20f);
        CheckCart(player.currentMineCart == seatOwnCart && Field<int>("cartLocalRole") == 1,
            "cart seat: every end drives its own cart natively (slot=" + Number(slot) + " key=" + Number(seatOwnKey)
            + ")");
        string tableReport;
        CheckCart(SeatTableInvariants(out tableReport),
            "cart seat: one cart per player and one driver per cart hold in the authoritative table ("
            + tableReport + ")");
        yield return CartBarrier("cart-seat-drivers");
        if (failed) yield break;
        yield return CartInputWindow(seatOwnCart, seatDirection, CartProbeDriverSeconds, CartProbeDriverMinTravel);
        seatDrivePeak = cartWindowPeak;
        seatDriveDelta = cartWindowDelta;
        seatDriveFrames = cartWindowFrames;
        seatDriveRan = true;
        Log("CART-SEAT-DRIVE role=" + role + " slot=" + Number(slot) + " key=" + Number(seatOwnKey) + " peak="
            + Number(seatDrivePeak) + " delta=" + Number(seatDriveDelta) + " frames=" + seatDriveFrames);
        CheckCart(seatDriveFrames > 0, "cart seat: this end really fed the game its own move axis for its own cart"
            + " (frames=" + seatDriveFrames + ")");
        CheckCart(seatDrivePeak > 0.3f && seatDriveDelta > 0.05f,
            "cart seat: this player's own input drives its own cart, and the other three carts on the same path do"
            + " not block it (peak " + Number(seatDrivePeak) + ", moved " + Number(seatDriveDelta) + ")");
        File.WriteAllText(Path.Combine(directory, "seat-drive.tsv"), Number(slot) + "\t" + Number(seatOwnKey) + "\t"
            + Number(seatDrivePeak) + "\t" + Number(seatDriveDelta) + "\t" + seatDriveFrames);
        yield return CartBarrier("cart-seat-driven");
        if (failed) yield break;
        if (role == "A")
        {
            List<int> keys = new List<int>();
            int moved = 0;
            int rows = 0;
            foreach (string peer in Roles)
            {
                string[] row = File.ReadAllText(Path.Combine(Path.Combine(root, peer), "seat-drive.tsv")).Trim().Split('\t');
                rows++;
                int key = int.Parse(row[1], CultureInfo.InvariantCulture);
                if (!keys.Contains(key)) keys.Add(key);
                if (float.Parse(row[3], CultureInfo.InvariantCulture) > 0.05f) moved++;
            }
            CheckCart(rows == 4 && moved == 4 && keys.Count == 4,
                "cart seat: four players drove four different carts on one shared path (moved " + moved + "/4, keys "
                + keys.Count + ")");
        }
        yield return CartBarrier("cart-seat-complete");
    }

    // 收尾保持：不注入输入、不改任何状态，只是把当前局面按住若干秒。
    private IEnumerator CartSeatHold(float seconds)
    {
        float until = Time.unscaledTime + seconds;
        while (Time.unscaledTime < until) yield return null;
    }

    // ------------------------------------------------------------------
    // 场景
    // ------------------------------------------------------------------
    private IEnumerator RunMineCartScenario()
    {
        yield return WaitFor("cart main menu", delegate
        {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            return menu != null && GameManager.Instance != null && !GameManager.Instance.IsLoadingLevel
                && (bool)typeof(MainMenuFoyerController).GetField("Initialized", Hidden).GetValue(menu);
        }, 60f);
        if (failed) yield break;
        Screen.SetResolution(960, 540, false);
        typeof(MainMenuFoyerController).GetMethod("NewGameInternal", Hidden).Invoke(
            UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>(), null);
        yield return WaitFor("cart character selector", delegate
        {
            return Foyer.Instance != null && Foyer.Instance.CurrentSelectedCharacterFlag != null;
        }, 20f);
        if (failed) yield break;
        string character = Characters[Array.IndexOf(Roles, role)];
        FoyerCharacterSelectFlag chosen = null;
        foreach (FoyerCharacterSelectFlag flag in UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>())
            if (flag.CharacterPrefabPath == character && !flag.IsAlternateCostume && flag.CanBeSelected())
            { chosen = flag; break; }
        Check(chosen != null, "cart requested character is selectable: " + character);
        if (failed) yield break;
        Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, chosen));
        yield return WaitFor("cart native player", delegate
        {
            return GameManager.Instance.PrimaryPlayer != null && !GameManager.Instance.PrimaryPlayer.IsInputOverridden;
        }, 20f);
        if (failed) yield break;
        Mark("selected");
        yield return WaitFor("four cart character selections", delegate { return AllMarked("selected"); }, 150f);
        if (failed) yield break;
        yield return WaitFor("cart three peers", delegate { return ReadyPlayers(0); }, 30f);
        if (failed) yield break;
        Check(Map("ghosts").Count == 3, "three remote ghost objects exist before the mine-cart stage");
        if (role == "A")
        {
            GameManager.Instance.InitializeForRunWithSeed(CartRunSeed);
            Invoke("OnSessionStartPressed");
        }
        yield return WaitFor("cart native castle", delegate
        {
            return RoutesFloorReady(1, GlobalDungeonData.ValidTilesets.CASTLEGEON);
        }, 60f);
        if (failed) yield break;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        cartLocalPlayer = player;
        // 矿车阶段全程锁输入：夹具要靠 `Move` 轴注入方向，而身体的移动由产品/原生各自管，
        // 输入 override 只挡住"真人按键把玩家走开"这条噪声，不影响原生骑手读的那个轴向量。
        player.SetInputOverride("etgm-cart-test");
        yield return CartBarrier("cart-floor1");
        if (failed) yield break;

        // ---- 选房间、种车（host 决定，四端按同一份描述各造一辆）----
        string descriptor = Path.Combine(root, "cart-fixture.txt");
        int roomX = 0;
        int roomY = 0;
        List<IntVector2> path = null;
        if (role == "A")
        {
            RoomHandler picked = ChooseCartRoom(out path);
            bool staged = picked != null && path != null;
            Check(staged, "the seeded floor has a room with a straight clear run for a mine cart");
            if (staged)
            {
                roomX = picked.area.basePosition.x;
                roomY = picked.area.basePosition.y;
                StringBuilder cells = new StringBuilder();
                foreach (IntVector2 cell in path)
                {
                    if (cells.Length > 0) cells.Append(';');
                    cells.Append(cell.x.ToString(CultureInfo.InvariantCulture)).Append(',')
                        .Append(cell.y.ToString(CultureInfo.InvariantCulture));
                }
                File.WriteAllText(descriptor + ".tmp", roomX.ToString(CultureInfo.InvariantCulture) + "\t"
                    + roomY.ToString(CultureInfo.InvariantCulture) + "\t"
                    + GameManager.Instance.CurrentRunSeed.ToString(CultureInfo.InvariantCulture) + "\n"
                    + cells + "\n");
                File.Move(descriptor + ".tmp", descriptor);
                Log("CART-FIXTURE room=" + roomX + "," + roomY + " cells=" + cells + " nativeCarts=" + CartNativeCarts());
            }
            if (!staged) yield break;
        }
        yield return WaitFor("the host published the mine-cart fixture", delegate { return File.Exists(descriptor); }, 25f);
        if (failed) yield break;
        string[] lines = File.ReadAllText(descriptor).Split('\n');
        string[] head = lines[0].Trim().Split('\t');
        roomX = int.Parse(head[0], CultureInfo.InvariantCulture);
        roomY = int.Parse(head[1], CultureInfo.InvariantCulture);
        int publishedSeed = int.Parse(head[2], CultureInfo.InvariantCulture);
        path = new List<IntVector2>();
        foreach (string item in lines[1].Trim().Split(';'))
        {
            string[] pair = item.Split(',');
            path.Add(new IntVector2(int.Parse(pair[0], CultureInfo.InvariantCulture),
                int.Parse(pair[1], CultureInfo.InvariantCulture)));
        }
        Check(GameManager.Instance.CurrentRunSeed == publishedSeed, "cart all four ends run the same generation seed");
        Check(path.Count >= 3, "cart the published path carries at least three cells");
        RoomHandler room = null;
        foreach (RoomHandler candidate in GameManager.Instance.Dungeon.data.rooms)
            if (candidate != null && candidate.area != null
                && candidate.area.basePosition == new IntVector2(roomX, roomY)) room = candidate;
        Check(room != null, "cart the published room exists on this end (" + roomX + "," + roomY + ")");
        if (failed) yield break;
        Check(Map("cartRiders").Count == 0, "cart no cart riders are registered before the fixture boards");

        string spawnFailure;
        cartFixture = SpawnCartFixture(room, path, out spawnFailure);
        Check(cartFixture != null, "cart this end plants one cart from the game's own prefab"
            + (spawnFailure == null ? "" : " (" + spawnFailure + ")"));
        if (failed) yield break;
        cartFixtureMover = cartFixture.GetComponent<PathMover>();
        cartFixtureRoom = room;
        cartFixtureKey = FixtureCartKey(cartFixture);
        Check(cartFixtureKey > 0, "cart the planted cart carries the contract's path identity (key="
            + cartFixtureKey + ")");
        cartFixtureDirection = new Vector2(path[1].x - path[0].x, path[1].y - path[0].y).normalized;
        yield return YieldUnscaled(0.5f);
        Vector2 expectedStart = room.area.basePosition.ToVector2() + new Vector2(path[0].x, path[0].y + 0.5f);
        Check(((Vector2)cartFixture.transform.position - expectedStart).magnitude < 1f,
            "cart the planted cart sits on the first path node on this end ("
            + Number(cartFixture.transform.position.x) + "," + Number(cartFixture.transform.position.y)
            + " expected " + Number(expectedStart.x) + "," + Number(expectedStart.y) + ")");
        Log("CART-PATH role=" + role + " key=" + cartFixtureKey
            + " nodes=" + (cartFixtureMover != null && cartFixtureMover.Path != null
                ? cartFixtureMover.Path.nodes.Count : -1)
            + " start=" + (cartFixtureMover != null && cartFixtureMover.Path != null
                ? cartFixtureMover.PathStartNode : -1)
            + " index=" + (cartFixtureMover != null && cartFixtureMover.Path != null
                ? cartFixtureMover.CurrentIndex : -1)
            + " pathSpeed=" + (cartFixtureMover != null ? Number(cartFixtureMover.AbsPathSpeed) : "-"));

        // ---- 四端进入这辆车所在的房间，各就各位 ----
        int mySlot = Field<byte>("mySlot");
        Vector2 direction = cartFixtureDirection;
        Vector2 perpendicular = new Vector2(-direction.y, direction.x);
        Vector2 centre = CartCentre(cartFixture);
        // 待命方向只沿**垂直方向**（±0.35 的沿路径分量仍在车自己那一格内）：`CartRun` 对路径每一格都
        // 要求了垂直两侧是地板，所以四条待命点必落在"已知地板"的两行里。半径/对称性见 `CartWaitingSpot`。
        Vector2[] desired = new Vector2[]
        {
            perpendicular,
            -perpendicular,
            (perpendicular * 0.85f + direction * 0.35f).normalized,
            (-perpendicular * 0.85f - direction * 0.35f).normalized
        };
        cartWaitingDirection = desired[Mathf.Clamp(mySlot, 0, 3)];
        CartPlace(player, centre, cartWaitingDirection);
        yield return CartBarrier("cart-staged");
        if (failed) yield break;
        yield return YieldUnscaled(0.9f);   // 姿态流跑到 host 那一端的表里，上车校验才看得到我在车边
        Check(player.CurrentRoom == room, "cart this end's body really stands in the cart's room");
        if (role == "A") LogCartEdge(cartFixtureKey);

        cartMoveControl = BraveInput.GetInstanceForPlayer(player.PlayerIDX) != null
            ? BraveInput.GetInstanceForPlayer(player.PlayerIDX).ActiveActions.Move : null;
        Check(cartMoveControl != null, "cart this end's own move axis is reachable for the probe");
        cartInjectVector = direction;
        if (cartMoveControl == null) yield break;

        // ---- 依次上车：A、B、C、D 各等上一名上车结果落地 ----
        for (int rank = 0; rank < Roles.Length; rank++)
        {
            string boarder = Roles[rank];
            if (role == "A")
            {
                LogCartEdge(cartFixtureKey);
                LogCartCensus("rank-" + rank);
            }
            if (role == boarder)
            {
                // 上车同一帧重摆一次：漂移/擦身都不会把读数带偏，两种量法（体心 / transform）当场复核。
                centre = CartCentre(cartFixture);
                CartPlace(player, centre, cartWaitingDirection);
                float boardBody = ((Vector2)player.CenterPosition - centre).magnitude;
                float boardTransform = ((Vector2)player.transform.position - centre).magnitude;
                Log("CART-RANGE role=" + role + " slot=" + mySlot + " rank=" + rank
                    + " bodyToCart=" + Number(boardBody) + " transformToCart=" + Number(boardTransform));
                CheckCart(Mathf.Max(boardBody, boardTransform) <= 1.6f,
                    "cart this end stands inside the product's two-unit interact range on both measures"
                    + " (body centre " + Number(boardBody) + ", transform " + Number(boardTransform) + ")");
                cartFixture.Interact(player);
                Log("CART-BOARD rank=" + rank + " role=" + role + " slot=" + mySlot + " key=" + cartFixtureKey);
            }
            int expected = rank + 1;
            yield return WaitFor("cart riders after boarding rank " + rank, delegate
            {
                List<int> riders = CartRidersOf(cartFixtureKey);
                return riders != null && riders.Count == expected && CartDriverOf(cartFixtureKey) != CartNoDriverSlot;
            }, 25f);
            if (failed) yield break;
            yield return CartBarrier("cart-board-" + rank);
        }
        List<int> ridersAfterBoarding = CartRidersOf(cartFixtureKey);
        CheckCart(JoinSlots(ridersAfterBoarding) == "0,1,2,3",
            "cart the rider table carries all four slots in boarding order (" + JoinSlots(ridersAfterBoarding) + ")");
        CheckCart(CartDriverOf(cartFixtureKey) == 0, "cart the first rider (slot 0) holds the driver seat");
        if (role == "A")
            CheckCart(Field<long>("cartBoardsApplied") == 4, "cart the host applied exactly four boardings");
        else
            CheckCart(Field<long>("cartStatesReceived") > 0 && Field<long>("cartRequestExpired") == 0,
                "cart this client was answered by the authority without giving up its boarding request");
        LogCartNative("seated");
        yield return Capture("cart-seated");

        // ---- 谁的输入能推进这辆车 ----
        int probeDriver = CartDriverOf(cartFixtureKey);
        cartProbeDriverSlot = probeDriver;
        bool iDrive = probeDriver == mySlot;
        if (!iDrive)
        {
            yield return WaitFor("cart this passenger is pinned to a seat", delegate
            {
                return Field<long>("cartPins") >= 1 && CartSeatDistance(player) >= 0f && CartSeatDistance(player) < 1f;
            }, 12f);
            CheckCart(Field<long>("cartPins") >= 1 && CartSeatDistance(player) < 1f,
                "cart this passenger's body is pinned to the cart's seat anchor (distance "
                + Number(CartSeatDistance(player)) + ")");
        }
        else
        {
            yield return WaitFor("cart the driver's body is inside the native cart", delegate
            {
                return player.currentMineCart == cartFixture;
            }, 12f);
            CheckCart(player.currentMineCart == cartFixture,
                "cart the driver's own body rides the cart natively on this end");
        }
        CheckCart(Field<int>("cartLocalRole") == (iDrive ? 1 : 2),
            "cart this end's own role matches the authority's driver seat (role=" + Field<int>("cartLocalRole")
            + " driver=" + probeDriver + " slot=" + mySlot + ")");

        // 阶段 P：三名乘员按住满舵，驾驶者那一端注入零（真人按键也不许进来）—— 车在哪里都不许动。
        yield return CartInputWindow(iDrive ? Vector2.zero : direction, CartProbePassengerSeconds, 0f);
        float passengerPeak = cartWindowPeak;
        float passengerDelta = cartWindowDelta;
        long passengerFrames = cartWindowFrames;
        Log("CART-PHASE-P role=" + role + " driver=" + (iDrive ? 1 : 0) + " peak=" + Number(passengerPeak)
            + " delta=" + Number(passengerDelta) + " injectFrames=" + passengerFrames
            + " armed=" + (iDrive ? "zero" : "throttle"));
        // `injectFrames > 0` 只对**驾驶者这一端**成立且必须成立：只有本端是原生骑手时，游戏的
        // `HandlePlayerRiderInput` 才会去读这个轴（乘员端谁都不读它，补丁自然不会命中 —— 这不是空断言，
        // 而是"乘员端根本没有原生读点"的直接证据，配合下面 `player.currentMineCart == null` 一起看）。
        if (iDrive)
            CheckCart(passengerFrames > 0,
                "cart the driver's end really fed the game's own move axis in the passenger window (frames="
                + passengerFrames + ")");
        CheckCart(passengerPeak <= CartZeroSpeed && passengerDelta <= CartProbeStillDistance,
            "cart three passengers holding full throttle move the cart nowhere (peak speed "
            + Number(passengerPeak) + ", moved " + Number(passengerDelta) + ")");

        // 阶段 D：只有驾驶者按住满舵（其余端注入零）—— 车才沿路径推进。
        yield return CartInputWindow(iDrive ? direction : Vector2.zero, CartProbeDriverSeconds,
            iDrive ? CartProbeDriverMinTravel : 0f);
        float driverPeak = cartWindowPeak;
        float driverDelta = cartWindowDelta;
        long driverFrames = cartWindowFrames;
        Log("CART-PHASE-D role=" + role + " driver=" + (iDrive ? 1 : 0) + " peak=" + Number(driverPeak)
            + " delta=" + Number(driverDelta) + " injectFrames=" + driverFrames
            + " armed=" + (iDrive ? "throttle" : "zero"));
        if (iDrive)
        {
            CheckCart(driverFrames > 0,
                "cart the driver's end really fed the game's own move axis in the driver window (frames="
                + driverFrames + ")");
            CheckCart(driverPeak > 0.3f && driverDelta > 0.05f,
                "cart the driver's own directional input advances the cart (peak speed " + Number(driverPeak)
                + ", moved " + Number(driverDelta) + ")");
        }
        else
            CheckCart(driverPeak <= CartZeroSpeed,
                "cart a passenger's own cart copy never takes path speed from its input (peak "
                + Number(driverPeak) + ")");
        yield return CartSettle();
        yield return Capture("cart-driven");
        // 车必须还在房间里、四个人一个都没被清：车一离开房间，权威侧的"离房"校验就会把全车人清掉
        // （上一跑就是这个：16 格路径让车沿路径冲出房间，四声 `rider evicted ... (left the cart)`）。
        CheckCart(Field<long>("cartEvictions") == 0, "cart no rider was evicted while the driver drove inside the room"
            + " (evictions=" + Field<long>("cartEvictions") + ")");
        CheckCart(cartFixture != null && cartFixture.transform.position.GetAbsoluteRoom() == room,
            "cart the driver's run ends inside the cart's own room");
        Vector2 authority;
        bool hasAuthority = TryCartAuthorityPose(cartFixtureKey, out authority);
        float mirrorDelta = hasAuthority
            ? ((Vector2)cartFixture.transform.position - authority).magnitude : -1f;
        Log("CART-MIRROR role=" + role + " slot=" + mySlot + " delta=" + Number(mirrorDelta));
        CheckCart(hasAuthority && mirrorDelta < 1f,
            "cart this end's own cart copy rests on the authority's pose (distance " + Number(mirrorDelta) + ")");
        if (iDrive)
            CheckCart(player.currentMineCart == cartFixture,
                "cart the driver still rides the cart natively after its own probe");
        else
        {
            // 乘员端不得持有原生 rider 槽。这条断言必须与"驾驶者下车"**排好序**：slot 1 是顺延后的
            // 新驾驶者，host 一把驾驶权交给它，它就会（合法地）在自己这一端原生上车 —— 上一跑的 FAIL
            // 正是这个竞态：A 端先跑完自己的检查并下车，B 端还在收尾，等 B 端走到这条断言时它已经是新
            // 驾驶者了（B 的 `player.log`：`body left the seat` → `is the driver (native board)` 出现在
            // `CART-MIRROR` 之前）。所以下面先插一条屏障，四端都过了各自检查才允许 A 端下车。
            LogCartNative("seat-check");
            CheckCart(CartPassengerSeatIsFree(player),
                "cart a passenger holds no native rider seat on its own end ("
                + CartPassengerSeatReport(player) + ")");
        }
        // 四端在这里对齐：此后才允许驾驶者下车（否则 slot 1 会在别的端还没检查完时先变成驾驶者）。
        yield return CartBarrier("cart-probe");
        if (failed) yield break;

        // ---- 驾驶者下车：驾驶权顺延给车上最早者 ----
        long transfersBefore = Field<long>("cartDriverTransfers");
        long nativeLeavesBefore = Field<long>("cartDriverNativeLeaves");
        if (iDrive)
        {
            // native 的"按交互下车"分支（`HandlePlayerRiderInput` ⇒ `Evacuate`），产品明确把下车交给它。
            cartFixture.EvacuateSpecificPlayer(player, false);
            Log("CART-LEAVE role=" + role + " native evacuate at " + player.transform.position);
        }
        yield return WaitFor("cart the driver's leave reaches every end", delegate
        {
            List<int> current = CartRidersOf(cartFixtureKey);
            return CartDriverOf(cartFixtureKey) == 1 && JoinSlots(current) == "1,2,3";
        }, 25f);
        if (failed) yield break;
        if (iDrive)
            CheckCart(Field<long>("cartDriverNativeLeaves") >= nativeLeavesBefore + 1,
                "cart the driver's own end observed the native evacuation and handed the seat back");
        if (role == "A")
            CheckCart(Field<long>("cartDriverTransfers") >= transfersBefore + 1,
                "cart the host transferred the driver seat to the earliest rider still aboard");
        if (mySlot == 1)
        {
            yield return WaitFor("cart the second rider becomes the native driver", delegate
            {
                return player.currentMineCart == cartFixture && Field<int>("cartLocalRole") == 1;
            }, 20f);
            CheckCart(player.currentMineCart == cartFixture && Field<int>("cartLocalRole") == 1,
                "cart the earliest rider still aboard boards natively on its own end");
        }
        if (iDrive)
        {
            yield return WaitFor("cart the former driver's body is out of the cart", delegate
            {
                return player.currentMineCart == null && Field<int>("cartLocalRole") == 0;
            }, 15f);
            CheckCart(player.currentMineCart == null && Field<int>("cartLocalRole") == 0,
                "cart the former driver's body left the cart and released its role");
        }

        // ---- 证据 ----
        float seatDistance = CartSeatDistance(player);
        int rawState = CartRawInputState(player);
        Log("CART-END role=" + role + " slot=" + mySlot + " key=" + cartFixtureKey
            + " riders=" + JoinSlots(CartRidersOf(cartFixtureKey)) + " driver=" + CartDriverOf(cartFixtureKey)
            + " localRole=" + Field<int>("cartLocalRole") + " pins=" + Field<long>("cartPins")
            + " seatDistance=" + Number(seatDistance) + " inputState=" + rawState
            + " nativeLeaves=" + Field<long>("cartDriverNativeLeaves"));
        using (StreamWriter file = new StreamWriter(Path.Combine(directory, "cart-state.tsv"), false, Encoding.UTF8))
        {
            file.WriteLine("role\tslot\tcartKey\triders\tdriver\tprobeDriver\tlocalRole\tpins\tpinDistance"
                + "\tboardsApplied\tboardRequests\tboardRejects\tdriverTransfers\tevictions\tstatesSent"
                + "\tstatesReceived\tnativeLeaves\tposeRejects\trequestExpired\tpassPeak\tpassDelta"
                + "\tpassFrames\tdrivePeak\tdriveDelta\tdriveFrames\tmirrorDelta\tlocalX\tlocalY"
                + "\tauthorityX\tauthorityY\tinjectX\tinjectY\tinjectFrames\tseed");
            file.WriteLine(role + "\t" + mySlot + "\t" + cartFixtureKey + "\t"
                + JoinSlots(CartRidersOf(cartFixtureKey)) + "\t" + CartDriverOf(cartFixtureKey)
                + "\t" + cartProbeDriverSlot + "\t" + Field<int>("cartLocalRole")
                + "\t" + Field<long>("cartPins") + "\t" + Number(seatDistance)
                + "\t" + Field<long>("cartBoardsApplied") + "\t" + Field<long>("cartBoardRequests")
                + "\t" + Field<long>("cartBoardRejects") + "\t" + Field<long>("cartDriverTransfers")
                + "\t" + Field<long>("cartEvictions") + "\t" + Field<long>("cartStatesSent")
                + "\t" + Field<long>("cartStatesReceived") + "\t" + Field<long>("cartDriverNativeLeaves")
                + "\t" + Field<long>("cartPoseRejects") + "\t" + Field<long>("cartRequestExpired")
                + "\t" + Number(passengerPeak) + "\t" + Number(passengerDelta) + "\t" + passengerFrames
                + "\t" + Number(driverPeak) + "\t" + Number(driverDelta) + "\t" + driverFrames
                + "\t" + Number(mirrorDelta)
                + "\t" + Number(cartFixture.transform.position.x) + "\t"
                + Number(cartFixture.transform.position.y)
                + "\t" + Number(authority.x) + "\t" + Number(authority.y)
                + "\t" + Number(cartInjectVector.x) + "\t" + Number(cartInjectVector.y)
                + "\t" + cartInjectFrames + "\t" + GameManager.Instance.CurrentRunSeed + "\n");
        }
        yield return CartBarrier("cart-complete");
        if (failed) yield break;

        // ---- 追加阶段（P4-8：D27 客户端碾压 + "一人一辆"）----
        // 刻意放在既有证据**之后**：`cart-state.tsv` 的每一列都要与加这一段之前逐字一致（runner 按列硬判，
        // 例如 `boardsApplied == 4`、`riders == 1,2,3`），追加阶段的读数另写 `seat-state.tsv`。
        // 顺序不能换：碾压探针要的正是上面刚跑完的那个局面 —— slot 1 是这辆车的原生驾驶者、
        // slot 2/3 是被钉住的乘员、slot 0 已经下车。
        yield return RunMineCartCrushStage(room, player);
        if (failed) yield break;
        yield return RunMineCartSeatStage(room, player);
        if (failed) yield break;
        // 收尾保持：`[env-vis cart]` 每 2s 一拍，而乘员**刚到**的那一拍读到的是复述**之前**的值（打印在
        // `Update`、复述在 `LateUpdate`）。不按住几秒的话，整跑每辆车只有那一拍过渡行可判 ⇒ `env-vis cart`
        // 判据永远判不出真值（2026-09-22 实测：`settled=0` 且 `lf=frame-1`，即"复述这一帧还没来得及跑"）。
        // 这里什么都不改、不注入输入，只是把最终局面按住几秒，让每辆车都有 `settled=1` 的稳定行。
        yield return CartSeatHold(4.5f);
        using (StreamWriter file = new StreamWriter(Path.Combine(directory, "seat-state.tsv"), false, Encoding.UTF8))
        {
            file.WriteLine("role\tslot\tseatRan\tseatParticipants\tseatNatives\tseatExtras\tseatManaged"
                + "\tseatPlanTarget\tseatMinSpacing\tseatPairRegistrations\tseatExceptionMissing\tseatSpawned"
                + "\tseatFailures\tseatOwnKey\tseatRole\tseatDrivePeak\tseatDriveDelta\tseatDriveFrames"
                + "\tcrushProbe\tcrushQueued\tcrushNearDistance\tcrushFarDistance\tcrushLanded\tcrushAttributedSlot");
            file.WriteLine(role + "\t" + Field<byte>("mySlot") + "\t" + (seatStageRan ? 1 : 0) + "\t"
                + Number(seatPlayers) + "\t" + Number(seatNativeCount) + "\t" + Number(seatExtraCount) + "\t"
                + Number(seatManagedCount) + "\t" + Number(seatPlanTarget) + "\t" + Number(seatMinSpacing) + "\t"
                + seatPairRegistrations + "\t" + Number(seatExceptionMissing) + "\t" + seatSpawnedCount + "\t"
                + seatFailureCount + "\t" + Number(seatOwnKey) + "\t" + Field<int>("cartLocalRole") + "\t"
                + Number(seatDrivePeak) + "\t" + Number(seatDriveDelta) + "\t" + seatDriveFrames + "\t"
                + Number(crushRole) + "\t" + crushReportedDelta + "\t" + Number(crushNearDistance) + "\t"
                + Number(crushFarDistance) + "\t" + Number(crushLanded) + "\t" + Field<int>("hostAttributionSlot")
                + "\n");
        }
        Log("CART-SEAT-END role=" + role + " seatRan=" + (seatStageRan ? 1 : 0) + " managed="
            + Number(seatManagedCount) + " native=" + Number(seatNativeCount) + " extra=" + Number(seatExtraCount)
            + " minSpacing=" + Number(seatMinSpacing) + " ownKey=" + Number(seatOwnKey) + " driveRan="
            + (seatDriveRan ? 1 : 0) + " drivePeak=" + Number(seatDrivePeak) + " driveDelta="
            + Number(seatDriveDelta) + " crushRole=" + Number(crushRole) + " crushQueued=" + crushReportedDelta
            + " crushLanded=" + Number(crushLanded));
        yield return CartBarrier("cart-seat-end");
    }
}
