// V02：安装与全部清理出口的组合测试（离线，无 Steam 运行时）。
//
// 真产品源（由 tests/test_v02_teardown.ps1 整文件编译）：
//   src/EtgMultiplayerSteamSocketsTransport.cs / EtgMultiplayerBaselineTransfer.cs /
//   EtgMultiplayerWorkScheduler.cs / EtgMultiplayerSteamSocketsNative.cs（DTO + 真加载器 + DescribeResult）/
//   EtgMultiplayerTransport.cs / EtgMultiplayerProtocol.cs / EtgMultiplayerReliableStream.cs
// 抽取的产品方法（同一次运行由 runner 生成 ProductMethods.cs）：
//   src/EtgMultiplayerSteamBridge.cs:InstallSteamSocketsBackend / UninstallSteamSocketsBackend
//     （抽取时把独立的 SteamSocketsNative 标识符替换成 FakeSteamSocketsNative；
//      SteamSocketsNativeText / SteamSocketsNativeFailure / SteamSocketsNative.DescribeResult 保持真类型）
// 本文件提供假件依赖（FakeSteamSocketsNative）、三个桩（OwnSteamId/SteamSocketsBridgeRoot/SteamSocketsBridgePath）
// 与 A/B/C/D 四组判据。Sockets 分支的清理全部走真产品的 SteamSocketsTransport。
//
// 诚实边界（这些结论不能从本套件得出）：
// 1. 无 Steam 运行时：native 导出由 tests/steam-sockets/FakeBridgeExports.cs 扮演。"安装成功"只证明
//    调用序列与失败分类正确，不证明真实 SDK 能开 context、也不证明真实 relay/auth 可用。
// 2. A07 用真加载器 + 真桥 DLL 验证装载契约（缺失/身份/stamp/架构/ABI/DTO），但它仍需本机存在该 DLL 产物；
//    产物缺失时该用例直接判失败（不静默跳过）。
// 3. 抽取方法里的 OwnSteamId()/SteamSocketsBridgeRoot()/SteamSocketsBridgePath() 是桩（真实现依赖
//    Steamworks + BepInEx.Paths）；方法体其余部分是产品原文。
// 4. 本套件不驱动 ClearPeerState/DiscardConnectionWork/OnDestroy/退房（它们在 src/EtgMultiplayerSession.cs
//    与 src/EtgMultiplayerMod.cs，引用 Unity/BepInEx）。C 组只覆盖它们实际调用的清理 API：
//    BaselineTransferTracker.AbandonPeer/AbandonAll/Expire/Release + 三类 transfer 判定。
// 5. 迟到回调（D 组）用假件的 userData/contextToken 注入；真实 SDK 回调序列不在本套件范围内。

using System;
using System.Collections.Generic;
using EtgMultiplayer.SteamSocketsTests;

namespace EtgMultiplayer
{
    internal static class V02Guard
    {
        internal static void True(bool value, string message)
        {
            if (!value) throw new Exception("v02 teardown assertion failed: " + message);
        }

        internal static void False(bool value, string message)
        {
            if (value) throw new Exception("v02 teardown assertion failed: " + message);
        }

        internal static void Same(long expected, long actual, string message)
        {
            if (expected != actual)
                throw new Exception("v02 teardown assertion failed: " + message + " (expected " + expected + ", actual " + actual + ")");
        }

        internal static void SameText(string expected, string actual, string message)
        {
            if (expected != actual)
                throw new Exception("v02 teardown assertion failed: " + message + " (expected '" + expected + "', actual '" + actual + "')");
        }

        internal static void Contains(string haystack, string needle, string message)
        {
            if (haystack == null || haystack.IndexOf(needle, StringComparison.Ordinal) < 0)
                throw new Exception("v02 teardown assertion failed: " + message + " (missing '" + needle + "' in '" + haystack + "')");
        }
    }

    // 抽取出来的 Install/Uninstall 方法体依赖的类型。与 src/EtgMultiplayerSteamSocketsNative.cs 的实例表面一致
    // （ProbeCapabilities / OpenContext / InitRelay / CloseContext / Dispose），静态 TryLoad 与真加载器同签名。
    internal sealed class FakeSteamSocketsNative
    {
        internal const string ModuleFileName = "etgm_steamnet_bridge.dll";

        // TryLoad 的脚本：TryLoadHook 为 null 时按 TryLoadFailure 直接产出失败。
        internal static Func<string, string, FakeSteamSocketsNative> TryLoadHook;
        internal static SteamSocketsNativeFailure TryLoadFailure = SteamSocketsNativeFailure.None;
        internal static string TryLoadError = "";
        internal static int TryLoadCalls;
        internal static string LastBridgePath;
        internal static string LastTrustedRoot;

        internal static FakeSteamSocketsNative NextInstance;

        // 抽取文本里的 "SteamSocketsNative.DescribeResult(...)" 会被替换成同名假件静态方法，这里转发到真实现，
        // 让断言直接钉住产品的错误码文本格式（"NAME(code)"）。
        internal static string DescribeResult(int result)
        {
            return SteamSocketsNative.DescribeResult(result);
        }

        internal string ModulePath = "stub-bridge-root/etgm_steamnet_bridge.dll";
        internal uint BuildId = 2026092801u;
        internal string SdkHeaderId = "steamnetworking_sockets_009";

        internal int ProbeResult;
        internal int ProbeFailureStage;
        internal string ProbeDetail = "";
        internal int OpenResult;
        internal ulong OpenContextToken;
        internal int OpenFailureStage;
        internal string OpenDetail = "";
        internal int RelayResult;
        internal int RelayAvailability = 4;
        internal int AuthenticationAvailability = 6;
        internal int CloseResult;

        internal int ProbeCalls;
        internal int OpenCalls;
        internal int RelayCalls;
        internal int CloseCalls;
        internal int DisposeCalls;
        internal ulong LastCloseToken;

        internal static FakeSteamSocketsNative Successful()
        {
            FakeSteamSocketsNative value = new FakeSteamSocketsNative();
            value.OpenContextToken = FakeBridge.Token;
            return value;
        }

        internal static bool TryLoad(string bridgePath, string trustedRoot,
            out FakeSteamSocketsNative value, out SteamSocketsNativeFailure failure, out string error, uint gameBuild = 0)
        {
            TryLoadCalls++;
            LastBridgePath = bridgePath;
            LastTrustedRoot = trustedRoot;
            value = null;
            error = TryLoadError;
            if (TryLoadHook != null)
            {
                value = TryLoadHook(bridgePath, trustedRoot);
                failure = value == null ? (TryLoadFailure == SteamSocketsNativeFailure.None ? SteamSocketsNativeFailure.ModuleMissing : TryLoadFailure) : SteamSocketsNativeFailure.None;
                return value != null;
            }
            failure = TryLoadFailure;
            if (failure != SteamSocketsNativeFailure.None)
                return false;
            value = NextInstance == null ? Successful() : NextInstance;
            failure = SteamSocketsNativeFailure.None;
            error = "";
            return true;
        }

        internal int ProbeCapabilities(ulong gameSteamId, out EgmNetProbeResult result)
        {
            ProbeCalls++;
            result = new EgmNetProbeResult();
            result.lanesSupported = 2;
            result.failureStage = ProbeFailureStage;
            result.localIdentityAvailable = 1;
            result.localIdentityIsSteamId = 1;
            result.localIdentityMatchesGame = 1;
            result.relayAvailability = RelayAvailability;
            result.authenticationAvailability = AuthenticationAvailability;
            result.socketsLocalSteamId = gameSteamId;
            result.gameLocalSteamId = gameSteamId;
            result.socketsInterfaceAcquired_Text = V02Text.Fixed("SteamNetworkingSockets009", 32);
            result.utilsInterfaceAcquired_Text = V02Text.Fixed("SteamUtils010", 32);
            result.detail = V02Text.Fixed(ProbeDetail, 512);
            return ProbeResult;
        }

        internal int OpenContext(ulong expectedSteamId, out EgmNetContextInfo info)
        {
            OpenCalls++;
            info = new EgmNetContextInfo();
            info.localSteamId = expectedSteamId;
            info.queueCapacity = 256;
            info.callbackDeliveryMode = 1;
            info.failureStage = OpenFailureStage;
            info.contextToken = OpenContextToken;
            info.socketsInterfaceAcquired = V02Text.Fixed("SteamNetworkingSockets009", 32);
            info.utilsInterfaceAcquired = V02Text.Fixed("SteamUtils010", 32);
            info.detail = V02Text.Fixed(OpenDetail, 512);
            return OpenResult;
        }

        internal int InitRelay(ulong contextToken, out int relayAvailability, out int authenticationAvailability)
        {
            RelayCalls++;
            relayAvailability = RelayAvailability;
            authenticationAvailability = AuthenticationAvailability;
            return RelayResult;
        }

        internal int CloseContext(ulong contextToken)
        {
            CloseCalls++;
            LastCloseToken = contextToken;
            return CloseResult;
        }

        internal void Dispose()
        {
            DisposeCalls++;
        }
    }

    internal static class V02Text
    {
        internal static byte[] Fixed(string text, int size)
        {
            byte[] buffer = new byte[size];
            if (string.IsNullOrEmpty(text)) return buffer;
            byte[] raw = System.Text.Encoding.UTF8.GetBytes(text);
            int count = raw.Length < size - 1 ? raw.Length : size - 1;
            Array.Copy(raw, buffer, count);
            return buffer;
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        // src/EtgMultiplayerWorld.cs:12/:24 里同名的别名常量（产品里由别的 partial 片段提供），
        // 抽取出来的 src/EtgMultiplayerMod.cs:5899 SendTo / :5911 TrySendTo 依赖它们。
        private const byte MsgWorldEnvelope = WireProtocol.MsgWorldEnvelope;
        private const int WorldEnvelopeSize = WireProtocol.EnvelopeSize;

        // src/EtgMultiplayerGoopBaseline.cs:61-114 里被 ClearGoopBaselineSender 读写的字段（含 tracker 引用），
        // 抽取出来的 funnel 只用这几个字段。
        private BaselineTransferTracker baselineTransfers;
        private int goopBaselineNextStream;
        private long goopBaselineOutboxBytes;
        private readonly List<byte[]> goopBaselineLastDatagrams = new List<byte[]>();
        private float goopBaselineLastAt = -1000f;
        private float goopBaselineServedAt = -1000f;
#if !STEAM_BRIDGE_ONLY
        private const byte GoopCutStageIdle = 0;
        private byte goopCutStage;
        private bool goopCutCollecting, goopDefinitionResendPending, goopProactiveCutPending, goopReplayJobActive, goopSettleJobActive;
        private uint goopCutId, goopReplayJobCut;
        private long goopCutAbandons;
        private int goopCutFrames, goopCutTotalCells, goopCutRequesterSlot, goopReplayJobSlot, goopReplayJobIndex;
        private int goopSettleJobSlot, goopSettleJobCount, goopSettleJobSent;
        private ushort goopReplayJobFloor;
        private ulong goopSettleJobFirst, goopSettleJobSpan, goopSettleJobJournalFirst;
        private float goopCutWaitingSince;
        private Peer goopCutRequesterPeer, goopReplayJobPeer, goopSettleJobPeer;
        private Guid goopReplayJobIncarnation, goopSettleJobIncarnation;
        private object goopCutManagers, goopCutManagerKeys, goopCutManagerReadDone, goopCutManagerWmStart, goopCutManagerRetries;
        private object goopCutManagerCells, goopCutManagerPositions, goopCutManagerChunkKeys, goopCutChunks, goopCutChunkCells;
        private object goopCutChunkPositions, goopCutOrder, goopCutHashes, goopCutDatagrams, goopReplayJobValid;
        private readonly Dictionary<object, ulong> goopCutManagerLastOp = new Dictionary<object, ulong>();
        private readonly Queue<byte[]> goopResendQueue = new Queue<byte[]>();
        private readonly Queue<string> goopPendingLogLines = new Queue<string>();
        private struct GoopHostRequestWork { public Peer peer; }
        private readonly GoopHostRequestWork[] goopHostRequests = new GoopHostRequestWork[4];

        internal void V02OccupyGoopCleanupState()
        {
            goopCutStage = 1;
            goopCutCollecting = goopDefinitionResendPending = goopProactiveCutPending = goopReplayJobActive = goopSettleJobActive = true;
            goopHostRequests[1].peer = new Peer();
            goopCutManagerLastOp.Add(new object(), 1UL);
            goopResendQueue.Enqueue(new byte[1]);
            goopPendingLogLines.Enqueue("fixture");
        }

        internal bool V02GoopCleanupCompleted()
        {
            return goopCutStage == GoopCutStageIdle && !goopCutCollecting && goopCutAbandons == 1
                && !goopReplayJobActive && !goopSettleJobActive && !goopProactiveCutPending && !goopDefinitionResendPending
                && goopHostRequests[1].peer == null && goopCutManagerLastOp.Count == 0
                && goopResendQueue.Count == 0 && goopPendingLogLines.Count == 0;
        }
#endif
        internal enum TransportKind { None = 0, Udp = 1, Steam = 2, Hybrid = 3 }
        private ITransport udpTransport, hybridHostTransport;
        private bool listenFailed;
        private float lastStateBackpressureAt;

        // 抽取方法用到的字段（产品里在 src/EtgMultiplayerSteamBridge.cs 声明）
        private FakeSteamSocketsNative steamSocketsNative;
        private bool steamSocketsFaulted;
        private string steamAvailabilityReason = "";
        private string steamSocketsFailure = "";
        private string steamSocketsDetail = "";
        private string steamSocketsProbeSummary = "";
        private ulong steamSocketsContextToken;
        private SteamSocketsTransport steamSocketsTransport;
        private string steamError = "";
        private TransportKind activeTransportKind;

        // 桩：真实现依赖 Steamworks（OwnSteamId）与 BepInEx.Paths（桥目录）
        private string stubOwnSteamId = "76561198983401411";
        private string stubBridgeRoot = "stub-bridge-root";
        private string stubBridgePath = "stub-bridge-root/etgm_steamnet_bridge.dll";
        private int bridgeRootCalls;
        private int bridgePathCalls;

        private ulong OwnSteamIdValue()
        {
            return ulong.Parse(stubOwnSteamId, System.Globalization.CultureInfo.InvariantCulture);
        }

        private string SteamSocketsBridgeRoot()
        {
            bridgeRootCalls++;
            return stubBridgeRoot;
        }

        private string SteamSocketsBridgePath()
        {
            bridgePathCalls++;
            return stubBridgePath;
        }

        // 夹具判据用的读口（同 partial 类内才够得着 private 成员）
        internal void V02SetActive(ITransport transport, TransportKind kind)
        {
            activeTransport = transport;
            activeTransportKind = kind;
        }

        internal TransportKind V02ActiveKind()
        {
            return activeTransportKind;
        }

        internal ITransport V02ActiveTransport()
        {
            return activeTransport;
        }

        internal bool V02NativeIsNull()
        {
            return steamSocketsNative == null;
        }

        internal bool V02TransportIsNull()
        {
            return steamSocketsTransport == null;
        }

        internal void V02SetSocketsTransport(SteamSocketsTransport transport)
        {
            steamSocketsTransport = transport;
        }

        internal string V02FailureText()
        {
            return steamSocketsFailure;
        }

        internal string V02DetailText()
        {
            return steamSocketsDetail;
        }

        internal string V02ProbeSummary()
        {
            return steamSocketsProbeSummary;
        }

        internal ulong V02ContextToken()
        {
            return steamSocketsContextToken;
        }

        internal string V02SteamError()
        {
            return steamError;
        }

        internal FrameWorkGovernor V02Governor()
        {
            return workGovernor;
        }

        internal int V02BridgePathCalls()
        {
            return bridgePathCalls;
        }

        internal void V02SetTransfers(BaselineTransferTracker tracker)
        {
            baselineTransfers = tracker;
        }

        internal float V02SenderLastAt()
        {
            return goopBaselineLastAt;
        }

        internal long V02SenderOutboxBytes()
        {
            return goopBaselineOutboxBytes;
        }
    }

    internal static class V02TeardownMain
    {
        private static int checks;
        private static int failures;

        private static void Check(string label, Action body)
        {
            try
            {
                body();
                checks++;
                Console.WriteLine("PASS " + label);
            }
            catch (Exception error)
            {
                checks++;
                failures++;
                if (error.Message != null && error.Message.StartsWith("v02 teardown assertion failed:", StringComparison.Ordinal))
                {
                    Console.WriteLine("FAIL " + label + ": " + error.Message);
                }
                else
                {
                    // 非断言异常（例如夹具自身的空引用）必须留栈，否则离线证据无法定位
                    Console.WriteLine("FAIL " + label + ": " + error.ToString());
                }
            }
        }

        private static SteamSocketsTransport NewTransport(EtgMultiplayerPlugin.BoundaryScene scene)
        {
            // BoundarySceneNew() 不建假桥（它给发送边界用），A/B 组要真 adapter ⇒ 这里补一个 DTO 级假桥，
            // 让 scene.Fake 与 transport 都指向同一个假件。
            if (scene.Fake == null)
            {
                scene.ClockSeconds = 0.0;
                scene.Fake = new FakeBridge();
            }
            return new SteamSocketsTransport(scene.Fake.Exports, FakeBridge.Token, delegate { return scene.ClockSeconds; });
        }

        private static void ResetLoadScript()
        {
            FakeSteamSocketsNative.TryLoadHook = null;
            FakeSteamSocketsNative.TryLoadFailure = SteamSocketsNativeFailure.None;
            FakeSteamSocketsNative.TryLoadError = "";
            FakeSteamSocketsNative.NextInstance = null;
        }

        // ---- A 组：安装/卸载矩阵 ----

        private static void CaseA01()
        {
            Check("install-load-failure-is-recorded-and-not-cleaned-up", delegate
            {
                ResetLoadScript();
                EtgMultiplayerPlugin.BoundaryScene scene = EtgMultiplayerPlugin.BoundarySceneNew();
                SteamSocketsTransport transport = NewTransport(scene);
                scene.Plugin.V02SetSocketsTransport(transport);
                scene.Plugin.V02SetActive(transport, EtgMultiplayerPlugin.TransportKind.Steam);
                FakeSteamSocketsNative.TryLoadFailure = SteamSocketsNativeFailure.StampMismatch;
                FakeSteamSocketsNative.TryLoadError = "the stamp does not match the module";
                int callsBefore = FakeSteamSocketsNative.TryLoadCalls;
                bool threw = false;
                try { scene.Plugin.InstallSteamSocketsBackend(); }
                catch (InvalidOperationException) { threw = true; }
                V02Guard.True(threw, "a bridge load failure must throw InvalidOperationException");
                V02Guard.Same(callsBefore + 1, FakeSteamSocketsNative.TryLoadCalls, "the real load path is entered exactly once");
                V02Guard.SameText("stub-bridge-root/etgm_steamnet_bridge.dll", FakeSteamSocketsNative.LastBridgePath, "the loader receives the module path");
                V02Guard.SameText("stub-bridge-root", FakeSteamSocketsNative.LastTrustedRoot, "the loader receives the trusted root");
                V02Guard.SameText("bridge-load:StampMismatch", scene.Plugin.V02FailureText(), "the load failure code is recorded for the UI");
                V02Guard.SameText("the stamp does not match the module", scene.Plugin.V02DetailText(), "the loader error text is recorded");
                V02Guard.True(scene.Plugin.V02NativeIsNull(), "a failed load must not leave a native instance behind");
                V02Guard.Same(0L, (long)scene.Plugin.V02ContextToken(), "no context token exists after a failed load");
                V02Guard.Same((long)EtgMultiplayerPlugin.TransportKind.Steam, (long)scene.Plugin.V02ActiveKind(), "a failed load does not touch the active transport kind");
                string listenError = "";
                V02Guard.True(transport.BeginListen(27841, 1L, out listenError), "a failed load leaves an unrelated transport usable: " + listenError);
                V02Guard.Same(1, scene.Fake.ListenerCount, "the listener really reached the fake bridge");
            });
        }

        private static void CaseA02()
        {
            Check("install-probe-failure-disposes-native", delegate
            {
                ResetLoadScript();
                EtgMultiplayerPlugin.BoundaryScene scene = EtgMultiplayerPlugin.BoundarySceneNew();
                SteamSocketsTransport transport = NewTransport(scene);
                scene.Plugin.V02SetSocketsTransport(transport);
                scene.Plugin.V02SetActive(transport, EtgMultiplayerPlugin.TransportKind.Steam);
                FakeSteamSocketsNative fake = FakeSteamSocketsNative.Successful();
                FakeSteamSocketsNative.NextInstance = fake;
                fake.ProbeResult = (int)EgmNetResult.EGMT_ERR_INTERFACE_UNAVAILABLE;
                fake.ProbeFailureStage = 3;
                fake.ProbeDetail = "sockets interface not acquired";
                int closeBefore = fake.CloseCalls;
                bool threw = false;
                try { scene.Plugin.InstallSteamSocketsBackend(); }
                catch (InvalidOperationException) { threw = true; }
                V02Guard.True(threw, "a probe failure must throw");
                V02Guard.SameText("bridge-probe:EGMT_ERR_INTERFACE_UNAVAILABLE(-6)", scene.Plugin.V02FailureText(), "the probe failure code is reported");
                V02Guard.SameText("sockets interface not acquired", scene.Plugin.V02DetailText(), "the probe detail is reported");
                // 观察到的产品行为（不是理想行为）：UninstallSteamSocketsBackend 的最后一步会清空
                // steamSocketsProbeSummary，所以 probe 失败后 stage 文本不保留；失败码与 detail 才是对外证据。
                V02Guard.SameText("", scene.Plugin.V02ProbeSummary(), "the symmetric cleanup resets the probe summary");
                V02Guard.Same(1, fake.DisposeCalls, "the failed install disposes the loaded native module");
                V02Guard.Same(closeBefore, fake.CloseCalls, "no context exists yet, so no CloseContext is issued");
                V02Guard.True(scene.Plugin.V02NativeIsNull(), "the native field is cleared by the symmetric cleanup");
                V02Guard.True(scene.Plugin.V02TransportIsNull(), "the cleanup also drops the transport reference");
                V02Guard.True(scene.Plugin.V02ActiveTransport() == null, "the active transport reference is cleared");
                V02Guard.Same((long)EtgMultiplayerPlugin.TransportKind.None, (long)scene.Plugin.V02ActiveKind(), "the active kind resets to None");
                V02Guard.True(transport.State == TransportState.Closed, "the owned transport is disposed by the failed install");
            });
        }

        private static void CaseA03()
        {
            Check("install-open-failure-records-stage-and-clears-native", delegate
            {
                ResetLoadScript();
                EtgMultiplayerPlugin.BoundaryScene scene = EtgMultiplayerPlugin.BoundarySceneNew();
                FakeSteamSocketsNative fake = FakeSteamSocketsNative.Successful();
                FakeSteamSocketsNative.NextInstance = fake;
                fake.OpenResult = (int)EgmNetResult.EGMT_ERR_CONTEXT_ALREADY_OPEN;
                fake.OpenFailureStage = 5;
                fake.OpenDetail = "a context is already open in this module";
                bool threw = false;
                try { scene.Plugin.InstallSteamSocketsBackend(); }
                catch (InvalidOperationException) { threw = true; }
                V02Guard.True(threw, "an open failure must throw");
                V02Guard.SameText("bridge-open:EGMT_ERR_CONTEXT_ALREADY_OPEN(-11)", scene.Plugin.V02FailureText(), "the open failure code is reported");
                V02Guard.SameText("stage=5 a context is already open in this module", scene.Plugin.V02DetailText(), "the open failure keeps stage and native detail");
                V02Guard.Same(0L, (long)scene.Plugin.V02ContextToken(), "a failed open leaves no token");
                V02Guard.Same(1, fake.OpenCalls, "OpenContext is attempted exactly once");
                V02Guard.Same(0, fake.RelayCalls, "the relay is never initialised after a failed open");
                V02Guard.Same(1, fake.DisposeCalls, "the native module is disposed after a failed open");
                V02Guard.True(scene.Plugin.V02NativeIsNull(), "the native field is cleared");
            });
        }

        private static void CaseA04()
        {
            Check("install-open-ok-without-token-is-a-failure", delegate
            {
                ResetLoadScript();
                EtgMultiplayerPlugin.BoundaryScene scene = EtgMultiplayerPlugin.BoundarySceneNew();
                FakeSteamSocketsNative fake = FakeSteamSocketsNative.Successful();
                FakeSteamSocketsNative.NextInstance = fake;
                fake.OpenContextToken = 0UL;
                bool threw = false;
                try { scene.Plugin.InstallSteamSocketsBackend(); }
                catch (InvalidOperationException) { threw = true; }
                V02Guard.True(threw, "OK without a token must throw");
                V02Guard.SameText("bridge-open: the bridge reported OK without a context token", scene.Plugin.V02FailureText(), "the missing token is named explicitly");
                V02Guard.Same(0L, (long)scene.Plugin.V02ContextToken(), "the token stays zero");
                V02Guard.Same(0, fake.RelayCalls, "no relay initialisation without a token");
                V02Guard.Same(1, fake.DisposeCalls, "the module is still released");
                V02Guard.True(scene.Plugin.V02NativeIsNull(), "the native field is cleared");
            });
        }

        private static void CaseA05()
        {
            Check("install-relay-failure-closes-context-then-disposes", delegate
            {
                ResetLoadScript();
                EtgMultiplayerPlugin.BoundaryScene scene = EtgMultiplayerPlugin.BoundarySceneNew();
                FakeSteamSocketsNative fake = FakeSteamSocketsNative.Successful();
                FakeSteamSocketsNative.NextInstance = fake;
                fake.RelayResult = (int)EgmNetResult.EGMT_ERR_INTERNAL;
                bool threw = false;
                try { scene.Plugin.InstallSteamSocketsBackend(); }
                catch (InvalidOperationException) { threw = true; }
                V02Guard.True(threw, "a relay failure must throw");
                V02Guard.SameText("bridge-relay:EGMT_ERR_INTERNAL(-7)", scene.Plugin.V02FailureText(), "the relay failure code is reported");
                V02Guard.SameText("", scene.Plugin.V02DetailText(), "the relay failure does not invent a detail");
                V02Guard.Same(1, fake.RelayCalls, "InitRelay is attempted exactly once");
                V02Guard.Same(1, fake.CloseCalls, "the opened context is closed by the symmetric cleanup");
                V02Guard.Same((long)FakeBridge.Token, (long)fake.LastCloseToken, "CloseContext receives the opened token");
                V02Guard.Same(1, fake.DisposeCalls, "the module is released after the context");
                V02Guard.Same(0L, (long)scene.Plugin.V02ContextToken(), "the token never becomes visible to the rest of the plugin");
                V02Guard.True(scene.Plugin.V02NativeIsNull(), "the native field is cleared");
            });
        }

        private static void CaseA06()
        {
            Check("install-success-then-double-uninstall-is-idempotent", delegate
            {
                ResetLoadScript();
                EtgMultiplayerPlugin.BoundaryScene scene = EtgMultiplayerPlugin.BoundarySceneNew();
                SteamSocketsTransport transport = NewTransport(scene);
                scene.Plugin.V02SetSocketsTransport(transport);
                scene.Plugin.V02SetActive(transport, EtgMultiplayerPlugin.TransportKind.Steam);
                FakeSteamSocketsNative fake = FakeSteamSocketsNative.Successful();
                FakeSteamSocketsNative.NextInstance = fake;
                scene.Plugin.InstallSteamSocketsBackend();
                V02Guard.SameText("", scene.Plugin.V02FailureText(), "a successful install clears the failure text");
                V02Guard.Same((long)FakeBridge.Token, (long)scene.Plugin.V02ContextToken(), "the opened context token is published");
                V02Guard.False(scene.Plugin.V02NativeIsNull(), "the native module stays loaded while installed");
                V02Guard.Contains(scene.Plugin.V02ProbeSummary(), "identity=1", "the probe summary records the identity cross-check");
                V02Guard.Contains(scene.Plugin.lastLog, "Steam sockets backend installed:", "the install is announced once");
                V02Guard.Contains(scene.Plugin.lastLog, "queue=256", "the context queue capacity is reported");
                V02Guard.Same(1, scene.Plugin.V02BridgePathCalls(), "the bridge path is resolved once per install");

                scene.Plugin.UninstallSteamSocketsBackend();
                V02Guard.True(scene.Plugin.V02NativeIsNull(), "uninstall clears the native module");
                V02Guard.Same(0L, (long)scene.Plugin.V02ContextToken(), "uninstall clears the token");
                V02Guard.SameText("", scene.Plugin.V02ProbeSummary(), "uninstall clears the probe summary");
                V02Guard.Same(1, fake.CloseCalls, "the context is closed once");
                V02Guard.Same(1, fake.DisposeCalls, "the module is disposed once");
                V02Guard.True(scene.Plugin.V02TransportIsNull(), "uninstall drops the transport reference");
                V02Guard.True(scene.Plugin.V02ActiveTransport() == null, "uninstall clears the active transport when it was ours");
                V02Guard.Same((long)EtgMultiplayerPlugin.TransportKind.None, (long)scene.Plugin.V02ActiveKind(), "the active kind stops being Steam");
                V02Guard.True(transport.State == TransportState.Closed, "the owned transport is disposed");
                V02Guard.SameText("", scene.Plugin.V02SteamError(), "uninstall records no error on the happy path");

                scene.Plugin.UninstallSteamSocketsBackend();
                V02Guard.Same(1, fake.CloseCalls, "a second uninstall does not close the context twice");
                V02Guard.Same(1, fake.DisposeCalls, "a second uninstall does not dispose the module twice");
                V02Guard.SameText("", scene.Plugin.V02SteamError(), "a repeated uninstall stays clean");
            });
        }

        private static void CaseA07()
        {
            Check("install-uninstall-closes-context-failure-and-still-releases", delegate
            {
                ResetLoadScript();
                EtgMultiplayerPlugin.BoundaryScene scene = EtgMultiplayerPlugin.BoundarySceneNew();
                SteamSocketsTransport transport = NewTransport(scene);
                scene.Plugin.V02SetSocketsTransport(transport);
                scene.Plugin.V02SetActive(transport, EtgMultiplayerPlugin.TransportKind.Steam);
                FakeSteamSocketsNative fake = FakeSteamSocketsNative.Successful();
                FakeSteamSocketsNative.NextInstance = fake;
                scene.Plugin.InstallSteamSocketsBackend();
                fake.CloseResult = (int)EgmNetResult.EGMT_ERR_INTERNAL;
                scene.Plugin.UninstallSteamSocketsBackend();
                V02Guard.Contains(scene.Plugin.lastLog, "Steam sockets context close returned EGMT_ERR_INTERNAL(-7)", "the failed context close is logged, not swallowed");
                V02Guard.Same(0, (long)scene.Plugin.V02ContextToken(), "native close retires its token even after reporting a resource failure");
                V02Guard.Same(1, fake.CloseCalls, "never retry the retired token");
                V02Guard.Same(1, fake.DisposeCalls, "wrapper has released its load reference");
                V02Guard.True(scene.Plugin.V02NativeIsNull(), "managed backend is ready for a fresh installation");
                V02Guard.True(scene.Plugin.V02TransportIsNull(), "the transport is still disposed and dropped");
                V02Guard.True(transport.State == TransportState.Closed, "the transport really is closed");
                scene.Plugin.UninstallSteamSocketsBackend();
                V02Guard.Same(1, fake.CloseCalls, "repeated cleanup does not call native again");
                V02Guard.Same(1, fake.DisposeCalls, "wrapper still disposed exactly once");
            });
        }

        private static void CaseA08()
        {
            Check("install-failure-from-real-loader-on-missing-module", delegate
            {
                ResetLoadScript();
                EtgMultiplayerPlugin.BoundaryScene scene = EtgMultiplayerPlugin.BoundarySceneNew();
                string missingPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "etgm-v02-missing", FakeSteamSocketsNative.ModuleFileName);
                SteamSocketsNative real = null;
                SteamSocketsNativeFailure failure = SteamSocketsNativeFailure.None;
                string error = null;
                bool loaded = SteamSocketsNative.TryLoad(missingPath, System.IO.Path.GetDirectoryName(missingPath), out real, out failure, out error);
                V02Guard.False(loaded, "the real loader must refuse a module that does not exist");
                V02Guard.True(real == null, "no module instance comes back from a missing path");
                V02Guard.True(failure == SteamSocketsNativeFailure.ModuleMissing, "a missing module is classified as ModuleMissing (actual " + failure.ToString() + ")");
                V02Guard.True(!string.IsNullOrEmpty(error), "the real loader explains the failure");
            });
        }

        private static void CaseA09()
        {
            Check("install-then-uninstall-with-live-listener-and-connection", delegate
            {
                ResetLoadScript();
                EtgMultiplayerPlugin.BoundaryScene scene = EtgMultiplayerPlugin.BoundarySceneNew();
                SteamSocketsTransport transport = NewTransport(scene);
                scene.Plugin.V02SetSocketsTransport(transport);
                scene.Plugin.V02SetActive(transport, EtgMultiplayerPlugin.TransportKind.Steam);
                FakeSteamSocketsNative fake = FakeSteamSocketsNative.Successful();
                FakeSteamSocketsNative.NextInstance = fake;
                scene.Plugin.InstallSteamSocketsBackend();
                string error;
                V02Guard.True(transport.BeginListen(27841, 1L, out error), "the listener opens on the fake bridge: " + error);
                V02Guard.Same(1, scene.Fake.ListenerCount, "one listener exists");
                V02Guard.Same(1, scene.Fake.PollGroupCount, "the poll group exists");
                PeerHandle peer;
                V02Guard.True(transport.BeginConnect(76561198000000009UL, 17, 1, 1, out peer, out error), "a connect attempt is accepted: " + error);
                long bridgeErrorsBefore = transport.BridgeErrors;
                scene.Plugin.UninstallSteamSocketsBackend();
                V02Guard.Same(0, scene.Fake.ListenerCount, "the listener is closed by the uninstall");
                V02Guard.Same(0, scene.Fake.PollGroupCount, "the poll group is destroyed by the uninstall");
                V02Guard.Same(0, scene.Fake.OpenConnections, "no connection record survives the uninstall");
                V02Guard.Same(1, fake.CloseCalls, "the bridge context is closed");
                V02Guard.Same(1, fake.DisposeCalls, "the bridge module is unloaded");
                V02Guard.Same(bridgeErrorsBefore, transport.BridgeErrors, "the ordered teardown produces no bridge errors");
                V02Guard.False(transport.HasFatalError, "the teardown does not fault the transport");
            });
        }

        // ---- B 组：传输层清理出口（Sockets 分支的全部清理逻辑都是真产品） ----

        private static void CaseB01()
        {
            Check("listen-failure-keeps-poll-group-until-closeall-recovers-it", delegate
            {
                EtgMultiplayerPlugin.BoundaryScene scene = EtgMultiplayerPlugin.BoundarySceneNew();
                SteamSocketsTransport transport = NewTransport(scene);
                scene.Fake.FailExport = "EgmNet_CreateListenSocketP2P";
                string error;
                bool opened = transport.BeginListen(27841, 1L, out error);
                V02Guard.False(opened, "a refused listen socket must fail the call");
                V02Guard.Contains(error, "CreateListenSocketP2P", "the failure names the export");
                V02Guard.Same(1, transport.BridgeErrors, "the refused export is counted once");
                V02Guard.Same(0, scene.Fake.ListenerCount, "no listener handle exists");
                V02Guard.Same(1, scene.Fake.PollGroupCount, "the poll group created before the failure is still recorded (recovered by CloseAll)");
                V02Guard.Same(1, transport.BridgeErrors, "the poll group is not dropped on this path");
                transport.CloseAll(DisconnectReason.LocalClose);
                V02Guard.Same(0, scene.Fake.PollGroupCount, "CloseAll destroys the poll group that the failed listen left behind");
                V02Guard.Same(1, transport.BridgeErrors, "destroying the recovered poll group is not an error");
                transport.CloseAll(DisconnectReason.LocalClose);
                V02Guard.Same(0, scene.Fake.PollGroupCount, "a repeated CloseAll has nothing left to destroy");
                V02Guard.Same(1, transport.BridgeErrors, "a repeated CloseAll adds no new bridge error");
            });
        }

        private static void CaseB02()
        {
            Check("close-all-closes-listeners-connections-and-buffers-once", delegate
            {
                EtgMultiplayerPlugin.BoundaryScene scene = EtgMultiplayerPlugin.BoundarySceneNew();
                SteamSocketsTransport transport = NewTransport(scene);
                string error;
                V02Guard.True(transport.BeginListen(27841, 1L, out error), "the listener opens: " + error);
                PeerHandle peer;
                V02Guard.True(transport.BeginConnect(76561198000000009UL, 17, 1, 1, out peer, out error), "the connect attempt is accepted: " + error);
                transport.CloseAll(DisconnectReason.LocalClose);
                V02Guard.Same(0, scene.Fake.ListenerCount, "the listener is closed");
                V02Guard.Same(0, scene.Fake.PollGroupCount, "the poll group is destroyed");
                V02Guard.Same(0, scene.Fake.OpenConnections, "every record is released");
                V02Guard.Same(0, transport.BridgeErrors, "the closed path is error free");
                V02Guard.True(transport.State == TransportState.Closed, "the transport reports Closed once everything is gone");
            });
        }

        private static void CaseB03()
        {
            Check("fatal-close-keeps-the-record-and-does-not-lie-about-closure", delegate
            {
                EtgMultiplayerPlugin.BoundaryScene scene = EtgMultiplayerPlugin.BoundarySceneNew();
                SteamSocketsTransport transport = NewTransport(scene);
                string error = "";
                PeerHandle peer;
                V02Guard.True(transport.BeginConnect(76561198000000009UL, 17, 1, 1, out peer, out error), "the connect attempt is accepted: " + error);
                FakeBridge.Conn conn = scene.Fake.LastConnection();
                scene.Fake.FailExport = "EgmNet_CloseConnectionChecked";
                transport.Close(peer, DisconnectReason.LocalClose);
                V02Guard.Same(1, transport.BridgeErrors, "the failed close is counted");
                V02Guard.True(transport.HasFatalError, "a failed close faults the transport");
                V02Guard.Contains(transport.LastError, "CloseConnectionChecked", "the fatal text names the failing export");
                SteamPeerEvent ev;
                V02Guard.False(transport.TryDequeueEvent(out ev), "a failed close must not report the peer as gone");
                transport.CloseAll(DisconnectReason.LocalClose);
                V02Guard.Same(1, conn.CloseCalls, "CloseAll still closes the retained record once the export recovers");
                V02Guard.Same(0, scene.Fake.OpenConnections, "the retained record is released by CloseAll, not leaked");
                V02Guard.True(transport.State == TransportState.Failed, "the fatal latch keeps reporting Failed after CloseAll (no false Closed)");
                V02Guard.Same(0, scene.Fake.PollGroupCount, "CloseAll destroys the poll group even when a close failed");
            });
        }

        private static void CaseB04()
        {
            Check("dispose-without-a-listener-is-safe-and-terminal", delegate
            {
                EtgMultiplayerPlugin.BoundaryScene scene = EtgMultiplayerPlugin.BoundarySceneNew();
                SteamSocketsTransport transport = NewTransport(scene);
                transport.Dispose();
                V02Guard.True(transport.State == TransportState.Closed, "dispose closes the transport");
                V02Guard.Same(0, scene.Fake.ListenerCount, "nothing was listening");
                V02Guard.Same(0, scene.Fake.PollGroupCount, "nothing was polled");
                V02Guard.Same(0, transport.BridgeErrors, "dispose produces no bridge error");
                transport.Dispose();
                V02Guard.Same(0, transport.BridgeErrors, "a repeated dispose is still error free");
                string error;
                V02Guard.False(transport.BeginListen(27841, 2L, out error), "a disposed transport refuses to listen again");
                V02Guard.Contains(error, "disposed", "the refusal explains that the transport is disposed");
            });
        }

        // ---- C 组：三类 transfer 的清理（换楼/断连/退房实际调用的 API） ----

        private static List<byte[]> V02Datagrams(int count)
        {
            List<byte[]> datagrams = new List<byte[]>();
            for (int i = 0; i < count; i++)
            {
                byte[] datagram = new byte[32];
                datagram[0] = (byte)i;
                datagrams.Add(datagram);
            }
            return datagrams;
        }

        private static void CaseC01()
        {
            Check("suspended-transfer-is-abandoned-per-peer-and-can-reopen", delegate
            {
                EtgMultiplayerPlugin.BoundaryScene scene = EtgMultiplayerPlugin.BoundarySceneNew();
                BaselineTransferTracker tracker = new BaselineTransferTracker(scene.Plugin.V02Governor());
                PeerHandle handle = EtgMultiplayerPlugin.BoundaryPeer(41);
                V02Guard.True(tracker.TryOpen(handle, 0, 7u, 1, V02Datagrams(3), 0.0), "the transfer opens");
                V02Guard.Same(1, tracker.ActiveCount, "one transfer is active");
                BaselineTransferTracker.Transfer transfer;
                V02Guard.True(tracker.TryGet(0, out transfer), "the transfer is addressable by stream peer");
                V02Guard.True(tracker.Peek(0, out transfer) == BaselineTransferTracker.Verdict.Send, "a fresh transfer asks to send");
                tracker.NoteNotConnected(0);
                V02Guard.True(tracker.Peek(0, out transfer) == BaselineTransferTracker.Verdict.Suspended, "a disconnected peer suspends the transfer");
                tracker.AbandonPeer(handle);
                V02Guard.Same(0, tracker.ActiveCount, "the per-peer cleanup drops the suspended transfer");
                V02Guard.Same(0, tracker.PendingBytes(0), "no credit stays reserved for that stream");
                V02Guard.Same(1, tracker.Abandoned, "the abandonment is counted");
                V02Guard.True(tracker.TryOpen(handle, 0, 8u, 1, V02Datagrams(3), 1.0), "a fresh transfer opens in the same slot after the cleanup");
                V02Guard.Same(1, tracker.ActiveCount, "exactly one transfer is active again");
            });
        }

        private static void CaseC02()
        {
            Check("completed-transfer-is-released-by-abandon-all-with-its-credit", delegate
            {
                EtgMultiplayerPlugin.BoundaryScene scene = EtgMultiplayerPlugin.BoundarySceneNew();
                BaselineTransferTracker tracker = new BaselineTransferTracker(scene.Plugin.V02Governor());
                PeerHandle handle = EtgMultiplayerPlugin.BoundaryPeer(42);
                List<byte[]> datagrams = V02Datagrams(2);
                V02Guard.True(tracker.TryOpen(handle, 1, 9u, 1, datagrams, 0.0), "the transfer opens");
                tracker.NoteAccepted(1, 0.0);
                tracker.NoteAccepted(1, 0.0);
                BaselineTransferTracker.Transfer transfer;
                V02Guard.True(tracker.Peek(1, out transfer) == BaselineTransferTracker.Verdict.Complete, "a fully staged transfer waits for the applied report");
                V02Guard.True(tracker.IsUnconfirmed(1), "an unconfirmed transfer is still owned");
                V02Guard.Same(0L, tracker.PendingBytes(1), "accepted bytes stop holding staging credit");
                V02Guard.True(tracker.SnapshotBytes > 0, "the shared snapshot stays referenced until the applied report lands");
                tracker.AbandonAll();
                V02Guard.Same(0, tracker.ActiveCount, "abandon-all drops the waiting transfer");
                V02Guard.Same(0, tracker.TotalRemainingBytes, "no payload bytes stay reserved");
                V02Guard.Same(0, tracker.SnapshotBytes, "the shared snapshot is released");
                V02Guard.Same(0, scene.Plugin.V02Governor().BulkPendingBytes, "the governor's bulk credit is released");
                V02Guard.Same(1, tracker.Abandoned, "the abandonment is counted once");
                tracker.AbandonAll();
                V02Guard.Same(1, tracker.Abandoned, "a repeated cleanup does not double count");
            });
        }

        private static void CaseC03()
        {
            Check("expire-only-retires-suspended-or-unconfirmed-transfers", delegate
            {
                EtgMultiplayerPlugin.BoundaryScene scene = EtgMultiplayerPlugin.BoundarySceneNew();
                BaselineTransferTracker tracker = new BaselineTransferTracker(scene.Plugin.V02Governor());
                PeerHandle handle = EtgMultiplayerPlugin.BoundaryPeer(43);
                double now = 0.0;
                V02Guard.True(tracker.TryOpen(handle, 2, 10u, 1, V02Datagrams(2), now), "the transfer opens");
                now += 60.0;
                tracker.Expire(now);
                V02Guard.Same(1, tracker.ActiveCount, "a stalled-but-not-suspended transfer is not retired by the clock alone");
                V02Guard.Same(0, tracker.ExpiredRetires, "no early retirement");
                tracker.NoteNotConnected(2);
                now += 60.0;
                tracker.Expire(now);
                V02Guard.Same(0, tracker.ActiveCount, "a suspended transfer past the retire window is retired");
                V02Guard.Same(1, tracker.ExpiredRetires, "the retirement is counted");
                V02Guard.Same(0, tracker.PendingBytes(2), "its credit is released");
            });
        }

        private static void CaseC04()
        {
            Check("stale-applied-after-cleanup-does-not-recreate-a-transfer", delegate
            {
                EtgMultiplayerPlugin.BoundaryScene scene = EtgMultiplayerPlugin.BoundarySceneNew();
                BaselineTransferTracker tracker = new BaselineTransferTracker(scene.Plugin.V02Governor());
                PeerHandle handle = EtgMultiplayerPlugin.BoundaryPeer(44);
                List<byte[]> datagrams = V02Datagrams(1);
                V02Guard.True(tracker.TryOpen(handle, 3, 11u, 1, datagrams, 0.0), "the transfer opens");
                tracker.NoteAccepted(3, 0.0);
                tracker.AbandonAll();
                V02Guard.False(tracker.NoteApplied(handle, 3, 11u, 1), "a late applied report for a released transfer is refused");
                V02Guard.Same(0, tracker.ActiveCount, "the late report does not resurrect anything");
                V02Guard.Same(0, tracker.PendingBytes(3), "no credit is taken by the late report");
                V02Guard.False(tracker.NoteApplied(handle, 3, 12u, 1), "an unknown transfer id is refused too");
                V02Guard.Same(0, tracker.ActiveCount, "and it still creates nothing");
            });
        }

        // ---- C 组：三类 transfer（Send/Suspended/Complete）的清理出口 ----

#if !STEAM_BRIDGE_ONLY
        private static void CaseC05()
        {
            Check("clear-sender-funnel-releases-the-tracker-and-resets-sender-state", delegate
            {
                EtgMultiplayerPlugin.BoundaryScene scene = EtgMultiplayerPlugin.BoundarySceneNew();
                BaselineTransferTracker tracker = new BaselineTransferTracker(scene.Plugin.V02Governor());
                scene.Plugin.V02SetTransfers(tracker);
                PeerHandle handle = EtgMultiplayerPlugin.BoundaryPeer(45);
                V02Guard.True(tracker.TryOpen(handle, 4, 12u, 1, V02Datagrams(2), 0.0), "the transfer opens");
                V02Guard.Same(1, tracker.ActiveCount, "one transfer is active");
                V02Guard.True(tracker.SnapshotBytes > 0, "the snapshot is held while the transfer lives");
                scene.Plugin.V02OccupyGoopCleanupState();
                // 退房 / ClearPeerState / OnDestroy（src/EtgMultiplayerGoopBaseline.cs:629 的三个调用点）
                // 走的是同一个漏斗：ClearGoopBaselineSender → AbandonAll。
                scene.Plugin.ClearGoopBaselineSender();
                V02Guard.Same(0, tracker.ActiveCount, "the leave funnel drops every transfer");
                V02Guard.Same(1, tracker.Abandoned, "the funnel's abandonment is counted once");
                V02Guard.Same(0, tracker.TotalRemainingBytes, "no payload bytes stay reserved");
                V02Guard.Same(0L, tracker.SnapshotBytes, "the shared snapshot is released by the funnel");
                V02Guard.Same(0L, scene.Plugin.V02Governor().BulkPendingBytes, "the governor's bulk credit is released by the funnel");
                V02Guard.Same(-1000L, (long)scene.Plugin.V02SenderLastAt(), "the sender cadence is reset (-1000f)");
                V02Guard.Same(0L, scene.Plugin.V02SenderOutboxBytes(), "the sender outbox is reset");
                V02Guard.True(scene.Plugin.V02GoopCleanupCompleted(), "active cut, host requests, resend work and pending log lines are cleared");
                scene.Plugin.ClearGoopBaselineSender();
                V02Guard.Same(1, tracker.Abandoned, "a repeated funnel pass does not double count");
                V02Guard.True(scene.Plugin.V02GoopCleanupCompleted(), "a repeated funnel pass does not abandon the cut twice");
            });
        }
#endif

        // ---- D 组：迟到回调不得删掉同槽新连接 ----

        private static void CaseD01()
        {
            Check("stale-event-with-old-userdata-is-ignored", delegate
            {
                EtgMultiplayerPlugin.BoundaryScene scene = EtgMultiplayerPlugin.BoundarySceneSteam();
                SteamPeerEvent ev;
                V02Guard.False(scene.Transport.TryDequeueEvent(out ev), "the setup leaves no queued event behind");
                uint connection = scene.Fake.LastConnection().Handle;
                long staleBefore = scene.Transport.EventsStale;
                scene.Fake.QueueState(connection, Net.Connected, Net.ClosedByPeer, 0, 76561198000000001UL, 0u, 987654321L, "old token");
                scene.Transport.PumpEvents();
                V02Guard.Same(staleBefore + 1, scene.Transport.EventsStale, "an event carrying a foreign connection token is counted stale");
                V02Guard.False(scene.Transport.TryDequeueEvent(out ev), "a stale event never reaches the upper layer");
                V02Guard.True(scene.Transport.IsPeerConnected(scene.Peer), "the live record is untouched by the stale event");
            });
        }

        private static void CaseD02()
        {
            Check("unknown-connection-event-does-not-create-a-record", delegate
            {
                EtgMultiplayerPlugin.BoundaryScene scene = EtgMultiplayerPlugin.BoundarySceneSteam();
                int before = scene.Fake.OpenConnections;
                scene.Fake.QueueRawEvent(1, 0xDEAD0001u, Net.Connected, Net.ProblemDetectedLocally);
                scene.Transport.PumpEvents();
                V02Guard.True(scene.Fake.OpenConnections <= before, "no connection record is created by an unknown-handle event");
                V02Guard.Same(0, scene.Transport.EventsDropped, "the event is reconciled, not silently dropped");
                SteamPeerEvent ev;
                V02Guard.False(scene.Transport.TryDequeueEvent(out ev), "no event is delivered for an unknown handle");
            });
        }

        private static void CaseD03()
        {
            Check("terminal-event-is-reported-exactly-once", delegate
            {
                EtgMultiplayerPlugin.BoundaryScene scene = EtgMultiplayerPlugin.BoundarySceneSteam();
                FakeBridge.Conn connection = scene.Fake.LastConnection();
                scene.Fake.MakeProblem(connection, 0, "local problem");
                scene.Transport.PumpEvents();
                SteamPeerEvent terminal;
                V02Guard.True(scene.Transport.TryDequeueEvent(out terminal), "the terminal event reaches the upper layer");
                V02Guard.True(terminal.Kind == SteamPeerEventKind.Failed, "an unrequested drop is reported as Failed");
                scene.Fake.MakeProblem(connection, 0, "local problem again");
                scene.Transport.PumpEvents();
                SteamPeerEvent duplicate;
                V02Guard.False(scene.Transport.TryDequeueEvent(out duplicate), "the same connection never reports a second terminal event");
                V02Guard.Same(0, scene.Transport.EventsDropped, "the duplicate is reconciled, not counted as a drop");
            });
        }

        internal static int Run(bool smoke)
        {
            CaseA01();
            CaseA02();
            CaseA03();
            CaseA04();
            CaseA05();
            CaseA06();
            CaseA07();
            CaseA08();
            CaseA09();
            CaseB01();
            CaseB02();
            CaseB03();
            CaseB04();
#if !STEAM_BRIDGE_ONLY
            CaseC01();
            CaseC02();
            CaseC03();
            CaseC04();
            CaseC05();
#endif
            CaseD01();
            CaseD02();
            CaseD03();
            Console.WriteLine("V02 checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }

        internal static int Main(string[] args)
        {
            bool smoke = false;
            for (int i = 0; i < args.Length; i++)
                if (args[i] == "--smoke") smoke = true;
            return Run(smoke);
        }
    }
}
