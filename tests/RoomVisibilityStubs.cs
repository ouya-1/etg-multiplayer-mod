using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

// Compile-surface stubs for the Issue #21 offline counterexample.
//
// The three owned product files are `partial class EtgMultiplayerPlugin` and
// reference the rest of the plugin (session state, peers, logging, targets).
// The counterexample must NOT edit those owned files to make a test compile, so
// this file supplies the missing members.
//
// Every stub here is a compile-surface stand-in.  None of it is executed by the
// test: the test only loads method bodies and reads their IL.  Where a stub
// could be mistaken for product behaviour it throws, so an accidental execution
// is a loud failure rather than a silent fake.
namespace EtgMultiplayer
{
    public sealed class PlayerVitals
    {
        public byte flags;
        public float health;
        public float armor;
    }

    public sealed class RoomFootprint
    {
        public bool Present;
        public int MinX;
        public int MinY;
        public int MaxX;
        public int MaxY;
    }

    public static class RoomFootprintWire
    {
        public static void Write(byte[] packet, RoomFootprint footprint) { throw new NotSupportedException("stub"); }
        public static bool Valid(RoomFootprint footprint) { throw new NotSupportedException("stub"); }
    }

    public sealed class EnemyState
    {
        public AIActor actor;
    }

    public sealed class Peer
    {
        public int assignedSlot;
        public bool hasPos;
        public int floor;
        public float lastPacketTime;
        public RoomFootprint roomFootprint = new RoomFootprint();
        public RoomHandler remoteOccupiedRoom;
        public int remoteOccupiedFloor = -1;
    }

    public partial class EtgMultiplayerPlugin
    {
        public bool sessionStarted;
        public bool hosting;
        public bool IsClient;
        public int myFloor;
        public int hostFloorCounter;
        public bool localDowned;
        public readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        public readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        public readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        public readonly Dictionary<int, SpeculativeRigidbody> remoteTargetBodies = new Dictionary<int, SpeculativeRigidbody>();

        // --- Instance: control-injection surface for the E2 positive/negative control. ---
        // The counterexample must be able to call the REAL product prefix
        // `KeepOccupiedRoomVisible` and observe its true/false outcome, which requires
        // driving `Instance`.
        //
        // Semantics that matter for the control:
        //   * The real plugin's `Instance` is a plain auto-property; it returns null
        //     before Awake and returns the plugin afterwards.
        //   * The product prefix's FIRST gate is `plugin == null`, so a control that
        //     wants to exercise that branch must see a *null* Instance, not a throw.
        //     (An earlier stub threw on null, which made the negative control
        //     unreachable and got counted as a test failure, not a product failure.)
        //   * The getter therefore mirrors the product: null in, null out.
        public static EtgMultiplayerPlugin InstanceControl;
        public static EtgMultiplayerPlugin Instance { get { return InstanceControl; } }

        public BepInEx.Configuration.ConfigFile Config { get { throw new NotSupportedException("stub"); } }

        public void LogBoth(string message) { throw new NotSupportedException("stub"); }
        public void MarkFrameEvent(string name) { throw new NotSupportedException("stub"); }
        public void BroadcastWorldPacket(byte[] packet) { throw new NotSupportedException("stub"); }
        public bool CanCreateEnemyDummies() { throw new NotSupportedException("stub"); }
        public bool BossAssemblyHolding(RoomHandler room) { throw new NotSupportedException("stub"); }
        public bool IsRemoteTargetEligible(int slot, Peer peer) { throw new NotSupportedException("stub"); }
        public byte BossWallRoomFlag(RoomHandler room) { throw new NotSupportedException("stub"); }
        public string RoomName(RoomHandler room) { throw new NotSupportedException("stub"); }
        public void ResetRemotePoseSpatialState(Peer peer) { throw new NotSupportedException("stub"); }
        public void TickBossWalls() { throw new NotSupportedException("stub"); }
        internal void TickClientRoomMusic(RoomHandler room, object state) { throw new NotSupportedException("stub"); }
        public void ReconcileClearedRoomDarkness(RoomHandler room, byte flags, int enemies) { throw new NotSupportedException("stub"); }

        // --- Compile-surface members owned by sibling partials of the plugin. ---
        // Room lighting / music / boss-wall subsystems live in their own product
        // files; the counterexample only needs them to resolve by name.
        public const uint Magic = 0x4D475445;
        public const byte ProtocolRevision = 1;
        public bool currentRoomSealed;

        public bool BossAssemblyOwnsArrival(RoomHandler room) { throw new NotSupportedException("stub"); }
        public static RoomHandler BossIntroRoom(Component instance) { throw new NotSupportedException("stub"); }
        public void InstallRoomLightingHooks(Harmony harmony) { throw new NotSupportedException("stub"); }
        public void InstallRoomMusicHooks(Harmony harmony) { throw new NotSupportedException("stub"); }
        public void InstallBossWallHooks(Harmony harmony) { throw new NotSupportedException("stub"); }
        public void ClearRoomLightingObservation() { throw new NotSupportedException("stub"); }
        public void ClearBossWalls() { throw new NotSupportedException("stub"); }
        public void ClearClientRoomMusic() { throw new NotSupportedException("stub"); }
    }

    /// <summary>
    /// Issue #21 诊断测试的受控探针目标（不是替身、不是计数器）。
    ///
    /// 关键：它刻意与被测产品 partial 编译在**同一个程序集**里。产品的
    /// RoomProcessingScope 是 internal 嵌套类型，夹具之外无法构造，所以只有
    /// 同程序集的 prefix 才能把产品自己的令牌作为 __state 交给产品自己的
    /// postfix / finalizer —— 这是让「产品 handler 真的执行并留下产品自身状态
    /// 痕迹（scopeDepth 递减）」成为可观测事实的唯一途径。
    ///
    /// 它绝不触碰 Unity：Run() 只自增一个整数，StatePrefix 只写一个字段。
    /// </summary>
    internal static class RoomVisibilityProbeTarget
    {
        public static int Runs;
        public static EtgMultiplayerPlugin.RoomProcessingScope InjectedState;

        /// <summary>
        /// 自检用：StatePrefix 自己被执行了几次。这是**注入路径**的健康检查，
        /// 不是产品 handler 的执行证据 —— 产品是否执行一律以产品自身的
        /// scopeDepth / 令牌 Close 返回值为准。
        /// </summary>
        public static int PrefixCalls;

        [System.Runtime.CompilerServices.MethodImpl(
            System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public static void Run()
        {
            Runs++;
        }

        /// <summary>
        /// 注入型 prefix：把测试准备好的产品令牌交给后续 postfix / finalizer。
        /// 非 void、非 bool 返回，因此不改变原生执行与异常语义。
        /// </summary>
        public static void StatePrefix(out EtgMultiplayerPlugin.RoomProcessingScope __state)
        {
            PrefixCalls++;
            __state = InjectedState;
        }

        /// <summary>
        /// 注入路径自检用 postfix：记录它收到的 __state 是否为 null。
        /// 同样只用于诊断「注入管道」本身，不作为产品执行证据。
        /// </summary>
        public static int ObserverCalls;
        public static bool ObserverSawNullState;

        /// <summary>
        /// 与产品 postfix **完全相同**的参数形态（__state + PlayerController
        /// __instance + bool __runOriginal）。用来判定：C1 失败到底是产品没执行，
        /// 还是 Harmony 在这种参数形态下根本没把 __state 交给 postfix。
        /// </summary>
        public static void StateObserverPostfix(EtgMultiplayerPlugin.RoomProcessingScope __state,
            PlayerController __instance, bool __runOriginal)
        {
            ObserverCalls++;
            ObserverSawNullState = __state == null;
            if (__state != null) __state.Close();
        }

        /// <summary>
        /// 根因定位探针：与产品 prefix 完全同形态（PlayerController __instance +
        /// out 令牌 __state），但方法体是空的。用来把「形态本身的问题」与
        /// 「产品 prefix 方法体的问题」分开。
        /// </summary>
        public static void MinimalSameShapePrefix(PlayerController __instance,
            out EtgMultiplayerPlugin.RoomProcessingScope __state)
        {
            __state = null;
        }

        /// <summary>
        /// 根因定位探针：目标方法显式声明 PlayerController 形参，使 Harmony 的
        /// __instance 注入直接来自实参，而不需要为目标不存在的参数合成值。
        /// </summary>
        [System.Runtime.CompilerServices.MethodImpl(
            System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public static void RunWithPlayer(PlayerController pc)
        {
            Runs++;
        }
    }

    /// <summary>
    /// 夹具专用的 EtgMultiplayerPlugin partial。
    ///
    /// 存在的唯一理由：Harmony 的 __state 通道按 patch 方法的 **DeclaringType**
    /// 共享，而不是「参数同类型即可」。把注入型 prefix 写在别的类里
    /// （如 RoomVisibilityProbeTarget），再去接产品的 RoomProcessingExitPostfix /
    /// RoomProcessingFinalizer，跨类时 __state 恒为 null —— 那证明的是夹具自己
    /// 接线错误，**不是**产品 handler 没执行。
    ///
    /// 所以这里把注入 prefix 放进与产品 handler **同一个声明类**，让
    /// 「产品 postfix / finalizer 真的收到产品令牌并关闭它」成为可观测事实。
    /// 这一段只存在于离线夹具编译单元里，**不进入产品源码**。
    /// </summary>
    public partial class EtgMultiplayerPlugin
    {
        /// <summary>注入通道使用的令牌；null 表示让 postfix 收到 null（负控）。</summary>
        internal static RoomProcessingScope FixtureInjectedState;

        /// <summary>注入 prefix 被执行了几次——注入路径健康检查，不是产品证据。</summary>
        internal static int FixturePrefixCalls;

        /// <summary>
        /// 与产品 postfix / finalizer 同声明类的注入型 prefix。
        /// 把夹具准备好的产品令牌放进 __state；不改变原生执行与异常语义。
        /// 可见性与产品 handler 保持一致（internal）：令牌类型本身是 internal。
        /// </summary>
        internal static void FixtureStatePrefix(out RoomProcessingScope __state)
        {
            FixturePrefixCalls++;
            __state = FixtureInjectedState;
        }

        /// <summary>
        /// 同声明类的观察者 postfix：只记录收到的 __state 是否为 null，
        /// 用来在跨类负控里划清边界。不关闭令牌，避免干扰被测产品的计数。
        /// </summary>
        internal static int FixtureObserverCalls;
        internal static bool FixtureObserverSawNull;

        internal static void FixtureStateObserver(RoomProcessingScope __state,
            PlayerController __instance, bool __runOriginal)
        {
            FixtureObserverCalls++;
            FixtureObserverSawNull = __state == null;
        }
    }
}
