using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // G/R4 batch: hostile terrain is world state, not decoration.  The host's
    // goop manager really executes every goop primitive; this module captures
    // those real primitives at the low level the plan asks for
    // (AddGoopCircle/AddGoopRing/AddGoopLine/AddGoopRect/RemoveGoopCircle - NOT
    // the Timed* wrappers, whose coroutines expand through the low-level calls
    // and would double-count), batches them per frame and broadcasts them.
    // Clients replay through the same native manager API, so geometry, gameplay
    // effects, lifespan, burning/charging and decay all come from the original
    // code instead of a second implementation.
    //
    // R4 changes the wire contract (src/EtgMultiplayerGoopWire.cs) and the
    // bookkeeping:
    //   * every op carries its own definition index, op id, host tick, source
    //     cause and remaining-ticks, so a frame that mixed definitions is no
    //     longer mislabelled and a replay can preserve the original ids;
    //   * the request is a real structure (floor + cut + want) instead of a
    //     6-byte datagram that the generic length floor rejected;
    //   * the definition table is negotiated (name hash + content fingerprint),
    //     because a definition name alone is not an identity;
    //   * a replayed op is applied only once: the client remembers the op ids it
    //     already applied and never refreshes a lifespan by re-adding terrain.
    public partial class EtgMultiplayerPlugin
    {
        // The ids live in the shared contract; these aliases keep the rest of the
        // plugin (whitelist, completeness, dispatch) reading the same names.
        private const byte MsgGoopOps = GoopWire.MsgGoopOps;
        private const byte MsgGoopRequest = GoopWire.MsgGoopRequest;
        private const byte MsgGoopDefinitions = GoopWire.MsgGoopDefinitions;
        private const byte MsgGoopBaselineBegin = GoopWire.MsgGoopBaselineBegin;
        private const byte MsgGoopChunk = GoopWire.MsgGoopChunk;
        private const byte MsgGoopBaselineEnd = GoopWire.MsgGoopBaselineEnd;
        private const byte MsgGoopBaselineApplied = GoopWire.MsgGoopBaselineApplied;

        private const int GoopJournalCapacity = 512;
        // Two live datagrams normally. Under pressure live may borrow the
        // two replay slots only when neither replay nor settle work is due.
        private const int GoopLiveDatagramsPerFrame = 2;
        private const int GoopLiveLimit = 2 * GoopJournalCapacity;
        // The journal prunes in runs when it exceeds the capacity by this many ops (GoopRecord).
        private const int GoopJournalPruneSlack = 64;
        private const float GoopReplayRequestSeconds = 0.5f;
        // D1 (#253): no-progress escalation gate - the 32-attempt give-up is gone; a repair
        // that stops moving escalates to the baseline channel instead of counting to 32.
        private const int GoopRepairNoProgressLimit = 2;
        // At the episode cap pause one poll and reset the counters, not the
        // outstanding request: an unconfirmed transfer can last several episodes.
        private const float GoopRepairSnapshotWaitMaxSeconds = 10f;
        private const int GoopRepairSnapshotWaitCap = 7;
        // D1: one unresolved id may be asked for at most this many times.
        private const int GoopRepairAskPerIdCap = 2;
        // The unresolved window is bounded; the cut only needs its lowest member,
        // so dropping a high id keeps the cut conservative (a wider replay).
        private const int GoopUnresolvedCapacity = 512;
        private long goopFreshBaselineThrottled;
        private long goopFreshBaselineInFlight;

        // Goop op containment (2026-09-20).  The op apply path used to let a native failure escape
        // into the receive pump, which discarded the rest of the datagram *and* the rest of the
        // frame's datagrams while every counter still looked consistent: the clients held 432 of the
        // host's 956 ops while reporting `ops432/432`.  A fault now leaves the op unresolved and is
        // counted here instead.  `:gl` counts the ops deferred because the game was loading the
        // level (the native entry silently discards cells then), and `:sk`/`:skc` count the settle
        // bands this host sends for ids its journal can no longer replay.
        private long goopOpApplyFaults;
        private long goopOpsDeferredWhileLoading;
        private long goopSettleMarkersSent;
        private long goopSettleBandClamped;
        // Round 2: whole-datagram stale drops (live stream only), the local game asking for a goop
        // mutation on a non-host end, and the prompt re-ask that follows a loading deferral.
        private long goopStaleDatagramDrops;
        private long goopLocalAuthorRejects;
        private bool goopDeferredPrompt;
        // One band is bounded like the journal it replaces: the band is self-continuing, because the
        // receiver's next request reports the cut it reached and the host derives the rest.
        private const int GoopSettleBandMaxIds = GoopJournalCapacity;
        // A replayed op younger than this is one frame or two behind, which is what the live path is
        // anyway; correcting it would cost a scan per op for no visible difference.
        private const float GoopReplayAgeFloorSeconds = 0.5f;

        // One captured primitive with its wire identity: the id and tick are
        // assigned at capture time and survive every replay, and the definition
        // index is resolved per op instead of per datagram.
        private sealed class GoopOp
        {
            public byte op;
            public ushort definitionIndex;
            public ulong opId;
            public uint tick;
            public uint sourceCauseId;
            // The host's own `suppressSplashes` argument for this op (only Circle/Ring take one).
            public bool suppressSplashes;
            public bool friendlySource;
            public float ax, ay, bx, by, cx;
            public float recordedAt;
            public float lifespanSeconds;
            public float burnRefreshSeconds; // burn only; the underlying oil is still eternal

            // Host only. One journal ID can own several native iterators (a line).
            // The latest resume bounds even an empty final slice conservatively.
            public int suspendedFloods, pendingFloodStarts;
            public bool chargeRepairRequired;
            public float lastFloodResume;
            public Guid?[] deferredChargePeers;
            // Only cell records are recycled. The journal, live queue and
            // multi-frame replay each own an independent reference.
            public int references;
            public void Release(Stack<GoopOp> free)
            {
                if (--references == 0 && GoopWire.IsCellKind(op) && free.Count < GoopLiveLimit)
                    free.Push(this);
            }

            public bool MayHaveChargeTail
            {
                get
                {
                    return suspendedFloods > 0 || (lastFloodResume > recordedAt
                        && BraveTime.ScaledTimeSinceStartup < lastFloodResume + lifespanSeconds);
                }
            }
        }

        private readonly Stack<GoopOp> goopFreeCells = new Stack<GoopOp>();
        private readonly byte[][] goopLiveBuffers = new byte[GoopWire.MaxOpsPerMessage + 1][];
        private ulong goopDeferredLiveFrom;
        private bool goopLiveDebtPending;
        private struct GoopLiveCoverage
        {
            public Peer peer;
            public Guid incarnation;
            public int floor;
            public uint offered;
            public ulong offeredCut, confirmed, debtThrough;

            public void Bind(Peer target, int currentFloor)
            {
                if (peer != target || incarnation != target.incarnationId || floor != currentFloor)
                    this = new GoopLiveCoverage { peer = target, incarnation = target.incarnationId, floor = currentFloor };
            }
        }
        private readonly GoopLiveCoverage[] goopLiveCoverage = new GoopLiveCoverage[GoopHostRequestSlots];
        private readonly List<GoopOp> goopBatch = new List<GoopOp>();
        private readonly List<GoopOp> goopJournal = new List<GoopOp>();
        private readonly Queue<byte[]> goopResendQueue = new Queue<byte[]>();
        private const int GoopReceiveOpsPerFrame = 56;
        private readonly List<GoopOpWire> receivedGoopOps = new List<GoopOpWire>(GoopWire.MaxOpsPerMessage);
        private readonly Queue<PendingGoopOp> pendingGoopOps = new Queue<PendingGoopOp>();
        private struct PendingGoopOp
        {
            public GoopOpWire op;
            public bool replay;
            public float admittedAt;
        }
        private uint goopSequence;
        private uint appliedGoopSequence;   // datagram-level "this whole frame is old" filter
        private bool hasAppliedGoopSequence;
        private bool goopSnapshotRequired;
        private ulong nextGoopOpId = 1UL;
        // How far into goopBatch the paced flush has sent (see TickGoop).
        private int goopBatchSent;
        private long goopLiveFlushPaced;
        // The wire and native lifetimes share scaled game time. TickGoop runs per
        // frame: counting calls here would make the fade boundary depend on FPS.
        private struct GoopTickClock
        {
            private uint origin, sequence;
            private bool aligned;

            private static uint LocalTick
            {
                get { return unchecked((uint)(long)Math.Round((double)BraveTime.ScaledTimeSinceStartup * GoopWire.TicksPerSecond)); }
            }

            public uint Now { get { return unchecked(LocalTick - origin); } }
            public bool Aligned { get { return aligned; } }

            public static float Elapsed(uint newer, uint older)
            {
                return Math.Max(0, unchecked((int)(newer - older))) / (float)GoopWire.TicksPerSecond;
            }

            public float AgeSince(uint hostTick)
            {
                // Only the extra, clock-estimated delay requires an ops header.
                // The baseline carries both of its own host-side time references.
                return aligned ? Elapsed(Now, hostTick) : 0f;
            }

            public void Reset()
            {
                origin = LocalTick;
                aligned = false;
            }

            // The validated ops header carries the host's send tick, including
            // on repair. Older datagrams must not wind the estimate backwards.
            public void Observe(uint packetSequence, uint hostTick)
            {
                if (aligned && unchecked((int)(packetSequence - sequence)) <= 0) return;
                origin = unchecked(LocalTick - hostTick);
                sequence = packetSequence;
                aligned = true;
            }
        }

        private GoopTickClock goopClock;
        private uint goopHostTick { get { return goopClock.Now; } }
        private uint goopSelfTestFrame;
        private bool applyingNetworkGoop;
        private float goopFlushAt = -1f;
        private float goopDiagAt;
        private long goopStamps, goopReplayDuplicates, goopExpiredReplayRejects, goopUnknownDefinitions;
        private long goopOpsReceived, goopOpsApplied, goopOpsSkipped, goopInvalidDrops;
        // Per-epoch attribution (user ruling 2026-09-21): `stamps/applied/gap` used to be cumulative
        // only, so a run could not say *which phase* lost the ids - a boss fight spans several
        // floor/session epochs (`ClearGoopState` runs on each; measured ~4 in `20260921-034758-058`).
        // An epoch is exactly one `ClearGoopState`, `:epn` is its 1-based index, and every `:ep*` value
        // is (cumulative - value at the epoch's start), so two samples with the same `:epn` compare
        // directly while the closing values of the epoch that just ended stay readable as `:eplast`.
        private long goopEpochIndex;
        private long goopEpochStartStamps, goopEpochStartOpsReceived, goopEpochStartOpsApplied;
        private long goopEpochStartOpsSkipped, goopEpochStartReplayDuplicates;
        private long goopEpochStartOpsDeferred, goopEpochStartPumpFrames;
        // `goopGapDetected` is a ulong (`:goopGapDetected` below), so the epoch snapshots of it are too.
        private ulong goopEpochStartGap, goopLastEpochGap;
        private long goopLastEpochStamps, goopLastEpochApplied;
        private long goopDefinitionMismatches, goopDefinitionOverflow, goopRequestsReceived;
        // Round 3: the two apply-path refusals that used to return false without incrementing anything,
        // which makes them invisible to the counters even though they are counted in `:skip` (found by
        // exhausting `skip = dup + exp + gl` on the boss floor; both stayed 0 there, which is how the
        // duplicate-refusal question got settled).  A refusal that no counter explains is a refusal no
        // diagnosis can attribute.
        private long goopMissingManagerRejects, goopUnknownOpKindRejects;
        // Round 3: the duplicate refusals that named an id the receiver still reports as a hole (see the
        // dup branch in ApplyGoopOp).  Non-zero here is the pin's own signature; the log lines carry it.
        private long goopUnresolvedDuplicateLogs;
        // E6 诊断计数（限量记录未解析的表项名字，见 Apply 路径）。
        private long goopDefinitionResolveMisses;
        // E6 诊断计数（限量记录基线格引用的未知定义索引，见 baseline 解码路径）。
        private long goopBaselineUnknownLogged;
        private long goopBaselineRequestsUnserved, goopDefinitionResends, goopUncoverableCuts;
        // The host's proactive offer of the real cells after a burst too big for any receiver to
        // follow from the journal (see TickGoop), and its throttle.
        private long goopBaselineProactiveOffers;
        private float goopBaselineProactiveAt = -1000f;
        private const float GoopBaselineProactiveSeconds = 2f;
        private long goopTransformUnknowns;
        // Source causality (see GoopWire.CauseFormExact).  `goopSourceCauseZeroCaptured` counts a
        // host cause that really was 0; `goopSourceCauseReplays` counts replayed adds that handed
        // the native entry a known cause rather than the "no known cause" default;
        // `goopCauseFormUnknowns` counts records whose form byte is neither legacy nor exact, which
        // are read as legacy rather than guessed at.
        private long goopSourceCauseZeroCaptured, goopSourceCauseReplays, goopCauseFormUnknowns;

        // ---- #254: per-cell capture (ticket: native ignite / decay removal / force-clear / beam add)
        // Four native entries change goop one cell at a time and none of them enters the five
        // primitives: `IgniteCell` (LateUpdate spread and self ignition), `RemoveGoopedPosition`
        // (decay and every clear), the static `ForceClearGoopsInCell` (platforms/spawners/trapdoors)
        // and `AddGoopPoints` (the beam floor, which iterates `AddGoopedPosition` itself).  Each is
        // published as its own op kind so the receiver replays the same native entry it replays for
        // every other goop primitive; the counters below are the per-class account the run table
        // needs (`native_calls == published + excluded`, every exclusion bucket has a line here).
        // Depth counters (prefix ++ / postfix --) keep one native change from being stamped twice:
        // the five primitives and six transformations already publish an area op that replays their
        // inner per-cell calls, so whatever they reach is excluded instead of re-recorded.
        private int goopPrimitiveDepth, goopTransformDepth, goopAddPointsDepth, goopAddPositionDepth,
            goopForceClearDepth;
        private static DeadlyDeadlyGoopManager goopTimedRectScope;
        // Adapter-initiated native writes (a baseline sweep removing a stale cell) are replays, not the
        // client authoring goop: the capture gate skips them instead of counting them as :glc.
        private int goopCellReplayGuard;
        // Per-call decisions made in a prefix and consumed by the paired postfix (the pre-state has to
        // be read before the native body runs).
        private bool goopIgniteCellPublishable, goopRemoveCellPublishable, goopForceClearPublishable,
            goopAddPointsAuthority;
        private long goopCellPublishedAdd, goopCellPublishedRemove, goopCellPublishedIgnite,
            goopCellPublishedForceClear;
        private long goopCellNestedPrim, goopCellNestedTransform, goopCellNestedAddPos, goopCellRmReadd,
            goopCellRmOp4, goopCellRmForceClear, goopCellRmAbsent, goopCellRmOther,
            goopCellRmBulkSnapshot, goopCellApplySuppressed, goopCellInstallSuppressed,
            goopCellAddArgs, goopCellDedupe,
            goopCellNoDefinition, goopCellInjected, goopCellHookFailures;
        private bool goopCellCaptureUnsupported;
        // Receive side: parsed per kind, applied per kind, and the two refusal classes.
        private long goopCellRecvAdd, goopCellRecvRemove, goopCellRecvIgnite, goopCellRecvForceClear;
        private long goopCellAppliedAdd, goopCellAppliedRemove, goopCellAppliedIgnite,
            goopCellAppliedForceClear;
        private long goopCellRefused, goopCellFaults;
        // Client-side effect verification of an applied cell op (the selftest samples are included;
        // the host's own injection is counted separately as `:injected`).
        private long goopCellInjectedIgniteVerified, goopCellInjectedRemoveVerified,
            goopCellInjectedForceClearApplied;
        // R2 fix2: the positive control is done only when each of the four classes injected at least
        // once, so a landed ④②③ attempt cannot hide a missing ①.  The free cell ④ created is kept so a
        // later attempt can retry ②/③ against the same cell instead of opening a new one each time.
        private long goopCellInjectedAdd, goopCellInjectedRemove, goopCellInjectedIgnite,
            goopCellInjectedForceClear;
        private IntVector2 goopCellSelfTestCell;
        private bool goopCellSelfTestCellValid;
        // Default off: unset means the run behaves exactly like the shipped build (negative control).
        private static readonly bool GoopCellSelfTestEnabled =
            Environment.GetEnvironmentVariable("ETGM_GOOP_CAPTURE_SELFTEST") == "1";
        private bool goopCellSelfTestDone;
        // #254 R1: an attempt that injected nothing is not "done" (plan §10.4: retry every 10 ticks
        // until the floor ends).  The retry gate is the frame count, and the attempt count is visible in
        // the diagnostic line so a run can tell "never sampled" from "sampled too early".
        //
        // R2 (PREREG v1.5): the retry budget is *per floor*.  A floor that owns no cell-bearing goop
        // manager may burn at most `GoopCellSelfTestAttemptCap` attempts (one every
        // `GoopCellSelfTestRetryTicks` ticks), then stops logging/attempting on that floor; entering a
        // new floor resets the budget, so a later floor can still land the positive control.  The run
        // total stays in `goopCellSelfTestAttempts` (`:injTry`).
        private const int GoopCellSelfTestRetryTicks = 10;
        private const int GoopCellSelfTestAttemptCap = 600;
        private int goopCellSelfTestAttempts;
        private int goopCellSelfTestFloorAttempts;
        private int goopCellSelfTestFloor = -1;
        private uint goopCellSelfTestRetryAt;
        // Epoch window (PREREG fixed口径: extend ClearGoopState rather than a log-diff script).
        private long goopEpochStartCellPubAdd, goopEpochStartCellPubRemove, goopEpochStartCellPubIgnite,
            goopEpochStartCellPubForceClear;
        private long goopEpochStartCellNatAdd, goopEpochStartCellNatRemove, goopEpochStartCellNatIgnite,
            goopEpochStartCellNatForceClear;
        private long goopLastEpochCellPubAdd, goopLastEpochCellPubRemove, goopLastEpochCellPubIgnite,
            goopLastEpochCellPubForceClear;
        private long goopLastEpochCellNatAdd, goopLastEpochCellNatRemove, goopLastEpochCellNatIgnite,
            goopLastEpochCellNatForceClear;

        private struct GoopDefinitionKey : IEquatable<GoopDefinitionKey>
        {
            public readonly string Name;
            public readonly ulong Content;
            public GoopDefinitionKey(string name, ulong content) { Name = name; Content = content; }
            public bool Equals(GoopDefinitionKey other) { return Name == other.Name && Content == other.Content; }
            public override bool Equals(object value) { return value is GoopDefinitionKey && Equals((GoopDefinitionKey)value); }
            public override int GetHashCode() { return (Name == null ? 0 : Name.GetHashCode()) ^ Content.GetHashCode(); }
        }

        private static readonly Dictionary<GoopDefinitionKey, GoopDefinition> GoopDefinitionCache =
            new Dictionary<GoopDefinitionKey, GoopDefinition>();
        private static readonly Dictionary<string, List<GoopDefinition>> GoopNamedDefinitionCache =
            new Dictionary<string, List<GoopDefinition>>(StringComparer.Ordinal);
        private static bool goopDefinitionCatalogLoaded, goopDefinitionCatalogRefreshPending;
        private static int goopDefinitionCatalogScene;
        private static float goopDefinitionCatalogRetryAt;
        private static readonly Dictionary<GoopDefinition, GoopDefinitionKey> GoopVerifiedDefinitions =
            new Dictionary<GoopDefinition, GoopDefinitionKey>(new ReferenceComparer<GoopDefinition>());
        private static int goopDefinitionVerifiedFrame;

        private static bool RefreshGoopDefinitionCatalog()
        {
            int scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetHashCode();
            float now = Time.unscaledTime;
            if (goopDefinitionCatalogLoaded && scene == goopDefinitionCatalogScene
                && (!goopDefinitionCatalogRefreshPending || now < goopDefinitionCatalogRetryAt)) return false;
            goopDefinitionCatalogLoaded = true;
            goopDefinitionCatalogScene = scene;
            goopDefinitionCatalogRefreshPending = false;
            goopDefinitionCatalogRetryAt = now + 2f;

            GoopDefinitionCache.Clear();
            GoopNamedDefinitionCache.Clear();
            GoopDefinition[] resources = Resources.FindObjectsOfTypeAll<GoopDefinition>();
            HashSet<GoopDefinition> seen = new HashSet<GoopDefinition>(resources);
            List<DeadlyDeadlyGoopManager> allGoops = StaticReferenceManager.AllGoops;
            if (allGoops != null)
                foreach (DeadlyDeadlyGoopManager manager in allGoops)
                    if (manager != null && seen.Add(manager.goopDefinition)) IndexGoopCatalogEntry(manager.goopDefinition);
            foreach (GoopDefinition definition in resources) IndexGoopCatalogEntry(definition);
            return true;
        }

        private static void IndexGoopCatalogEntry(GoopDefinition definition)
        {
            if (definition == null) return;
            string name = definition.name;
            if (string.IsNullOrEmpty(name) || CompatCustomGoopRegistry.IsWireKey(name)) return;
            ulong hash = GoopDefinitionFingerprint(definition);
            if (hash != 0) GoopDefinitionCache[new GoopDefinitionKey(name, hash)] = definition;
            List<GoopDefinition> entries;
            if (!GoopNamedDefinitionCache.TryGetValue(name, out entries))
                GoopNamedDefinitionCache.Add(name, entries = new List<GoopDefinition>());
            entries.Add(definition);
        }

        private static GoopDefinition ResolveGoopDefinition(string key, ulong contentHash = 0)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (contentHash != 0)
            {
                GoopDefinition cached;
                if (GoopDefinitionCache.TryGetValue(new GoopDefinitionKey(key, contentHash), out cached) && cached != null)
                    return cached;
                goopDefinitionCatalogRefreshPending = true;
                return null;
            }

            if (CompatCustomGoopRegistry.IsWireKey(key)) return null;
            List<GoopDefinition> entries;
            GoopNamedDefinitionCache.TryGetValue(key, out entries);
            for (int pass = entries == null ? 1 : 0; pass <= 1; pass++)
            {
                if (pass == 1)
                {
                    // A named friendly-fire hit is consumed once; it cannot wait for the catalog tick.
                    if (entries == null) entries = new List<GoopDefinition>();
                    else entries.Clear();
                    foreach (GoopDefinition definition in Resources.FindObjectsOfTypeAll<GoopDefinition>())
                        if (definition != null && definition.name == key) entries.Add(definition);
                    List<DeadlyDeadlyGoopManager> managers = StaticReferenceManager.AllGoops;
                    if (managers != null)
                        foreach (DeadlyDeadlyGoopManager manager in managers)
                            if (manager != null && manager.goopDefinition != null && manager.goopDefinition.name == key
                                && !entries.Contains(manager.goopDefinition)) entries.Add(manager.goopDefinition);
                    if (entries.Count != 0) GoopNamedDefinitionCache[key] = entries;
                }
                GoopDefinition result = null;
                ulong resolvedHash = 0;
                foreach (GoopDefinition definition in entries)
                {
                    if (definition == null) continue;
                    GoopDefinitionKey identity = VerifyGoopDefinitionForFrame(definition);
                    if (identity.Name != key || identity.Content == 0) continue;
                    if (result != null && resolvedHash != identity.Content)
                    {
                        goopDefinitionCatalogRefreshPending = true;
                        return null;
                    }
                    result = definition;
                    resolvedHash = identity.Content;
                }
                if (result != null) return result;
            }
            goopDefinitionCatalogRefreshPending = true;
            return null;
        }

        private static GoopDefinitionKey VerifyGoopDefinitionForFrame(GoopDefinition definition)
        {
            int frame = Time.frameCount;
            if (frame != goopDefinitionVerifiedFrame)
            {
                goopDefinitionVerifiedFrame = frame;
                GoopVerifiedDefinitions.Clear();
            }
            GoopDefinitionKey identity;
            if (!GoopVerifiedDefinitions.TryGetValue(definition, out identity))
            {
                identity = new GoopDefinitionKey(definition.name, GoopDefinitionFingerprint(definition));
                GoopVerifiedDefinitions.Add(definition, identity);
            }
            return identity;
        }

        // ---- definition table ---------------------------------------------

        private readonly List<GoopDefinition> goopDefinitions = new List<GoopDefinition>();
        private readonly List<GoopDefinitionKey> goopRegisteredDefinitionKeys = new List<GoopDefinitionKey>();
        private readonly List<GoopDefinitionKey> goopReceivedDefinitionKeys = new List<GoopDefinitionKey>();
        private readonly Dictionary<GoopDefinitionKey, ushort> goopDefinitionIndex =
            new Dictionary<GoopDefinitionKey, ushort>();
        private readonly Dictionary<string, GoopDefinition> goopDefinitionByName = new Dictionary<string, GoopDefinition>();
        private CompatCustomGoopRegistry goopCustomRegistry = null;
        private bool goopDefinitionsDirty;
        private long goopDefinitionTablesSent, goopDefinitionTablesReceived;

        private CompatCustomGoopRegistry ActiveCustomGoops()
        {
            return goopCustomRegistry ?? CompatApi.CustomGoops;
        }

        [ThreadStatic]
        private static List<GoopDefinition> goopDefinitionPath;

        // Custom definitions bind by stable registration key, never by a local
        // Unity asset/clone name. Both paths share the same gameplay projection.
        internal static ulong GoopDefinitionFingerprint(GoopDefinition definition, bool includeAssetNames = true)
        {
            if (definition == null) return 0;
            uint hash = 2166136261u;
            List<GoopDefinition> visited = goopDefinitionPath ?? (goopDefinitionPath = new List<GoopDefinition>());
            // Cheese effects can refer back to their own goop. Encode the cycle,
            // and reject oversized graphs rather than aliasing a truncated hash.
            while (definition != null)
            {
                int seen = visited.IndexOf(definition);
                if (seen >= 0) { hash = MixBits(hash, 0xFFFFFFFFu); hash = MixBits(hash, (uint)seen); break; }
                if (visited.Count >= 64) { visited.Clear(); return 0; }
                visited.Add(definition);
                if (includeAssetNames) hash = MixGoopString(hash, definition.name);
                if (!MixGoopDefinition(ref hash, definition)) { visited.Clear(); return 0; }
                definition = definition.CheeseModifierEffect == null ? null : definition.CheeseModifierEffect.CheeseGoop;
            }
            visited.Clear();
            hash = MixBits(hash, 0xFFFFFFFEu);
            return hash == 0u ? 1UL : hash;
        }

        private static uint MixGoopString(uint hash, string value)
        {
            if (value == null) return MixBits(hash, uint.MaxValue);
            hash = MixBits(hash, (uint)value.Length);
            for (int i = 0; i < value.Length; i++) hash = MixBits(hash, value[i]);
            return hash;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct GoopFloatBits
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public float Value;
            [System.Runtime.InteropServices.FieldOffset(0)] public uint Bits;
        }

        private struct GoopFingerprintMixer
        {
            public uint Value;
            public GoopFingerprintMixer(uint value) { Value = value; }
            public void Add(float value) { Value = MixBits(Value, new GoopFloatBits { Value = value }.Bits); }
            public void Add(bool value) { Value = MixBits(Value, value ? 1u : 0u); }
            public void Add(int value) { Value = MixBits(Value, (uint)value); }
        }

        private static bool MixGoopDefinition(ref uint result, GoopDefinition definition)
        {
            GoopFingerprintMixer hash = new GoopFingerprintMixer(result);
            hash.Add(definition.usesLifespan);
            hash.Add(definition.lifespan);
            hash.Add(definition.fadePeriod);
            hash.Add(definition.lifespanRadialReduction);
            hash.Add(definition.damagesPlayers);
            hash.Add(definition.damageToPlayers);
            hash.Add(definition.delayBeforeDamageToPlayers);
            hash.Add((int)definition.damageTypes);
            hash.Add(definition.damagesEnemies);
            hash.Add(definition.damagePerSecondtoEnemies);
            hash.Add(definition.isOily);
            hash.Add(definition.eternal);
            hash.Add(definition.CanBeIgnited);
            hash.Add(definition.igniteSpreadTime);
            hash.Add(definition.SelfIgnites);
            hash.Add(definition.selfIgniteDelay);
            hash.Add(definition.ignitionChangesLifetime);
            hash.Add(definition.ignitedLifetime);
            hash.Add(definition.playerStepsChangeLifetime);
            hash.Add(definition.playerStepsLifetime);
            hash.Add(definition.fireDamageToPlayer);
            hash.Add(definition.fireDamagePerSecondToEnemies);
            hash.Add(definition.fireBurnsEnemies);
            hash.Add(definition.CanBeElectrified);
            hash.Add(definition.electrifiedDamageToPlayer);
            hash.Add(definition.electrifiedDamagePerSecondToEnemies);
            hash.Add(definition.electrifiedTime);
            hash.Add(definition.CanBeFrozen);
            hash.Add(definition.freezeLifespan);
            hash.Add(definition.freezeSpreadTime);
            hash.Add(definition.UsesGreenFire);
            hash.Add(definition.AppliesSpeedModifier);
            hash.Add(definition.AppliesSpeedModifierContinuously);
            hash.Add(definition.AppliesDamageOverTime);
            hash.Add(definition.DrainsAmmo);
            hash.Add(definition.PercentAmmoDrainPerSecond);
            hash.Add(definition.AppliesCharm);
            hash.Add(definition.AppliesCheese);
            if (!MixGoopEffect(ref hash.Value, definition.fireEffect)
                || !MixGoopEffect(ref hash.Value, definition.SpeedModifierEffect)
                || !MixGoopEffect(ref hash.Value, definition.HealthModifierEffect)
                || !MixGoopEffect(ref hash.Value, definition.CharmModifierEffect)
                || !MixGoopEffect(ref hash.Value, definition.CheeseModifierEffect)) return false;
            List<GoopDefinition.GoopDamageTypeInteraction> interactions = definition.goopDamageTypeInteractions;
            int count = interactions == null ? 0 : interactions.Count;
            if (count > 64) return false;
            hash.Add(count);
            for (int i = 0; i < count; i++)
            {
                GoopDefinition.GoopDamageTypeInteraction interaction = interactions[i];
                hash.Add(interaction != null);
                if (interaction == null) continue;
                hash.Add((int)interaction.damageType);
                hash.Add(interaction.electrifiesGoop);
                hash.Add(interaction.freezesGoop);
                hash.Add((int)interaction.ignitionMode);
            }
            result = hash.Value;
            return true;
        }

        private static bool MixGoopEffect(ref uint result, GameActorEffect effect)
        {
            GoopFingerprintMixer hash = new GoopFingerprintMixer(MixBits(result, effect == null ? 0u : 1u));
            if (effect == null) { result = hash.Value; return true; }
            Type type = effect.GetType();
            // Unknown effect subclasses can carry additional gameplay fields.
            if (type != typeof(GameActorSpeedEffect) && type != typeof(GameActorHealthEffect)
                && type != typeof(GameActorFireEffect) && type != typeof(GameActorCharmEffect)
                && type != typeof(GameActorCheeseEffect)) return false;
            hash.Value = MixGoopString(hash.Value, type.FullName);
            hash.Value = MixGoopString(hash.Value, effect.effectIdentifier);
            hash.Add(effect.AffectsPlayers);
            hash.Add(effect.AffectsEnemies);
            hash.Add((int)effect.resistanceType);
            hash.Add((int)effect.stackMode);
            hash.Add(effect.duration);
            hash.Add(effect.maxStackedDuration);
            GameActorSpeedEffect speed = effect as GameActorSpeedEffect;
            if (speed != null)
            {
                hash.Add(speed.SpeedMultiplier); hash.Add(speed.CooldownMultiplier);
                hash.Add(speed.OnlyAffectPlayerWhenGrounded);
            }
            GameActorHealthEffect health = effect as GameActorHealthEffect;
            if (health != null) { hash.Add(health.DamagePerSecondToEnemies); hash.Add(health.ignitesGoops); }
            GameActorFireEffect fire = effect as GameActorFireEffect;
            if (fire != null) hash.Add(fire.IsGreenFire);
            GameActorCheeseEffect cheese = effect as GameActorCheeseEffect;
            if (cheese != null) { hash.Add(cheese.CheeseAmount); hash.Add(cheese.CheeseGoopRadius); }
            result = hash.Value;
            return true;
        }

        private static uint MixBits(uint hash, uint value)
        {
            for (int i = 0; i < 4; i++)
            {
                hash ^= (byte)(value >> (i * 8));
                hash *= 16777619u;
            }
            return hash;
        }

        // Host side: the index this definition travels under, registering it (and
        // marking the table dirty) when it is new.
        private ushort GoopDefinitionIndexFor(GoopDefinition definition)
        {
            if (definition == null) return ushort.MaxValue;
            string name;
            ulong contentHash;
            CompatCustomGoopRegistry custom = ActiveCustomGoops();
            if (!custom.TryGetWireIdentity(definition, out name, out contentHash))
            {
                // A changed registration must not silently fall back to a vanilla name.
                if (custom.TryGetKey(definition, out name)) return ushort.MaxValue;
                name = definition.name;
                if (string.IsNullOrEmpty(name) || CompatCustomGoopRegistry.IsWireKey(name))
                    return ushort.MaxValue;
                contentHash = GoopDefinitionFingerprint(definition);
                if (contentHash == 0 || Encoding.UTF8.GetByteCount(name) > GoopWire.MaxDefinitionName)
                    return ushort.MaxValue;
            }
            GoopDefinitionKey identity = new GoopDefinitionKey(name, contentHash);
            ushort index;
            if (goopDefinitionIndex.TryGetValue(identity, out index)) return index;
            if (goopDefinitions.Count >= GoopWire.MaxDefinitions) return 0xFFFF;
            index = (ushort)goopDefinitions.Count;
            goopDefinitions.Add(definition);
            goopRegisteredDefinitionKeys.Add(identity);
            goopDefinitionIndex[identity] = index;
            goopDefinitionByName[name] = definition;
            goopDefinitionsDirty = true;
            return index;
        }

        private GoopDefinition GoopDefinitionByIndex(ushort index)
        {
            if (index >= goopDefinitions.Count) return null;
            List<GoopDefinitionKey> keys = goopReceivedDefinitionKeys.Count != 0
                ? goopReceivedDefinitionKeys : goopRegisteredDefinitionKeys;
            if (index >= keys.Count) return null;
            GoopDefinition definition = goopDefinitions[index];
            GoopDefinitionKey identity = keys[index];
            if (definition == null) return null;
            if (CompatCustomGoopRegistry.IsWireKey(identity.Name))
                return ActiveCustomGoops().MatchesWireIdentity(definition, identity.Name, identity.Content)
                    ? definition : null;
            if (VerifyGoopDefinitionForFrame(definition).Equals(identity)) return definition;
            if (goopReceivedDefinitionKeys.Count != 0) goopDefinitionCatalogRefreshPending = true;
            return null;
        }

        private byte[] BuildGoopDefinitionTable()
        {
            List<GoopDefinitionWire> table = new List<GoopDefinitionWire>();
            for (int i = 0; i < goopDefinitions.Count; i++)
            {
                GoopDefinitionKey identity = goopRegisteredDefinitionKeys[i];
                GoopDefinitionWire entry = new GoopDefinitionWire();
                entry.index = (ushort)i;
                entry.name = identity.Name;
                entry.nameBytes = Encoding.UTF8.GetBytes(entry.name);
                entry.nameHash = GoopWire.StableStringHash(entry.name);
                entry.contentHash = identity.Content;
                table.Add(entry);
            }
            return GoopWire.BuildDefinitions(table, ProtocolRevision);
        }

        // The client resolves a name against its own content: the name hash is
        // checked, so a truncated or aliased name cannot silently bind to a
        // different definition.
        private void HandleGoopDefinitions(byte[] packet)
        {
            List<GoopDefinitionWire> table;
            GoopWireError error;
            if (!GoopWire.ValidateDefinitions(packet, ProtocolRevision, out table, out error))
            {
                goopInvalidDrops++;
                NoteGoopDefinitionNeed();
                return;
            }
            if (table.Count < goopReceivedDefinitionKeys.Count) { goopInvalidDrops++; return; }
            for (int i = 0; i < table.Count; i++)
            {
                GoopDefinitionKey identity = new GoopDefinitionKey(table[i].name, table[i].contentHash);
                if (table[i].index != i || (i < goopReceivedDefinitionKeys.Count
                    && !goopReceivedDefinitionKeys[i].Equals(identity)))
                { goopInvalidDrops++; return; }
            }
            List<GoopDefinition> resolved = new List<GoopDefinition>(table.Count);
            for (int i = 0; i < table.Count; i++)
            {
                if (CompatCustomGoopRegistry.IsWireKey(table[i].name))
                {
                    GoopDefinition customDef;
                    CompatCustomGoopResolveResult customStatus =
                        ActiveCustomGoops().TryResolveWireEntry(table[i].name, table[i].contentHash, out customDef);
                    if (customStatus == CompatCustomGoopResolveResult.InvalidKey)
                    {
                        goopInvalidDrops++;
                        NoteGoopDefinitionNeed();
                        return;
                    }
                    if (customStatus == CompatCustomGoopResolveResult.HashMismatch)
                    {
                        goopDefinitionMismatches++;
                        NoteGoopDefinitionNeed();
                        LogBoth("Goop definition table refused: custom gameplay/hash version mismatch for '" + table[i].name + "'");
                        return;
                    }
                    if (customStatus == CompatCustomGoopResolveResult.Unregistered)
                    {
                        resolved.Add(null);
                        if (goopDefinitionResolveMisses < 8)
                        {
                            goopDefinitionResolveMisses++;
                            LogBoth("Goop definition table entry UNREGISTERED custom key: index=" + i.ToString()
                                + " key='" + table[i].name + "' entries=" + table.Count.ToString());
                        }
                        continue;
                    }
                    resolved.Add(customDef);
                    continue;
                }
                if (table[i].contentHash == 0)
                {
                    // Same name, different content: refuse the whole table rather
                    // than blend two definitions.
                    goopDefinitionMismatches++;
                    NoteGoopDefinitionNeed();
                    LogBoth("Goop definition table refused: missing fingerprint for '" + table[i].name + "'");
                    return;
                }
                GoopDefinition definition = ResolveGoopDefinition(table[i].name, table[i].contentHash);
                if (definition == null)
                {
                    // Keep the slot so indices stay aligned; the op that uses it
                    // is refused with an explicit counter.
                    resolved.Add(null);
                    // E6 诊断（2026-09-19）：弱网 goop 用例里客户端收到表 11 次（`def0/11`）、无指纹不符（`mm0`），
                    // 却把 index 0 解析成 null ⇒ 所有引用该 index 的格/操作被拒（实测 `ops35/11 skip24 unk16`），
                    // 毒池因此在客户端永不出现。把**未解析项的原始名字**记下来（限量，避免 11 次表重复刷屏），
                    // 才能区分"名字对但本端没有该定义"与"名字/指纹传输有损"。
                    if (goopDefinitionResolveMisses < 8)
                    {
                        goopDefinitionResolveMisses++;
                        LogBoth("Goop definition table entry UNRESOLVED: index=" + i.ToString()
                            + " name='" + table[i].name + "' hash=" + table[i].contentHash.ToString()
                            + " entries=" + table.Count.ToString());
                    }
                    continue;
                }
                resolved.Add(definition);
            }
            goopDefinitions.Clear();
            goopDefinitions.AddRange(resolved);
            goopReceivedDefinitionKeys.Clear();
            goopDefinitionIndex.Clear();
            goopDefinitionByName.Clear();
            for (int i = 0; i < table.Count; i++)
            {
                GoopDefinitionKey identity = new GoopDefinitionKey(table[i].name, table[i].contentHash);
                goopReceivedDefinitionKeys.Add(identity);
                goopDefinitionIndex[identity] = (ushort)i;
                if (resolved[i] != null) goopDefinitionByName[table[i].name] = resolved[i];
            }
            goopDefinitionsDirty = false;
            goopDefinitionTablesReceived++;
            goopDefinitionTableNeed = false;
            // E6 修复（2026-09-19）：表就绪后若"分片已挂载、但 Begin 从未被接受"（`clientGoopBaselineId == 0`），
            // 说明此前每一次基线传输的 Begin 都被**缺表检查**挡掉了（`HandleGoopBaselineBegin` 的
            // `goopDefinitions.Count == 0` 分支只请求"表/重放"，不会让主机再发一次 Begin）。
            // 实测（弱网 80/20/3，`r1-20260920-020751-385`）B 端 `brej4`、`bwhole5`（已有 5 块收齐）、
            // 日志里**没有任何 `announced:` 行**（Begin 从未被接受）⇒ 组装永远不进入验证/安装（`installs=0`），
            // 用例以 `baseline install matches the host's native cells [deadline expired]` 收场。
            // 这里在表就绪的**同一刻**把"要真实格子"的意图打开（受既有 `GoopBaselineWantAllowed` 限流，
            // 不会造成 P0-1 的快照风暴），让主机重发 Begin + 分片后能真正组装。
            if (clientGoopBaselineId == 0 && clientGoopBaselineParts.Count > 0)
            {
                goopBaselineRequested = true;
                RequestGoopReplay("baseline-begin-missing");
            }
        }

        // Sent on a floor's first ops and whenever a new definition enters the
        // table, so a client joining mid-floor can still resolve every op.
        private void TickGoopDefinitions()
        {
            if (!sessionStarted) return;
            TickGoopDefinitionCatalog();
            if (!hosting) return;
            // #256: the handler only marks the need.  The table bytes are built once per version and
            // the same datagram answers every peer that asks while the version is current.
            if (!goopDefinitionsDirty && !goopDefinitionResendPending) return;
            if (goopDefinitions.Count == 0) { goopDefinitionResendPending = false; return; }
            bool wasDirty = goopDefinitionsDirty;
            BroadcastWorldPacket(GoopDefinitionTableBytesOrBuild());
            if (wasDirty) goopDefinitionTablesSent++;
            if (goopDefinitionResendPending)
            {
                goopDefinitionResends++;
                goopDefinitionResendPending = false;
            }
        }

        private void TickGoopDefinitionCatalog()
        {
            if (!RefreshGoopDefinitionCatalog() || goopReceivedDefinitionKeys.Count == 0) return;
            goopDefinitionByName.Clear();
            for (int i = 0; i < goopReceivedDefinitionKeys.Count; i++)
            {
                GoopDefinitionKey key = goopReceivedDefinitionKeys[i];
                GoopDefinition definition = goopDefinitions[i];
                if (!CompatCustomGoopRegistry.IsWireKey(key.Name))
                {
                    GoopDefinitionCache.TryGetValue(key, out definition);
                    goopDefinitions[i] = definition;
                }
                if (definition != null) goopDefinitionByName[key.Name] = definition;
            }
        }

        private byte[] GoopDefinitionTableBytesOrBuild()
        {
            if (goopDefinitionTableBytes != null && !goopDefinitionsDirty) return goopDefinitionTableBytes;
            goopDefinitionTableBytes = BuildGoopDefinitionTable();
            goopDefinitionsDirty = false;
            goopDefinitionTablesBuilt++;
            return goopDefinitionTableBytes;
        }

        // ---- host-side capture (G1) ----

        private void InstallGoopHooks(Harmony harmony)
        {
            MethodInfo circle = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "AddGoopCircle");
            MethodInfo ring = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "AddGoopRing");
            MethodInfo line = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "AddGoopLine");
            MethodInfo rect = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "AddGoopRect");
            MethodInfo remove = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "RemoveGoopCircle");
            MethodInfo timedRect = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "TimedAddGoopRect_CR",
                new Type[] { typeof(Vector2), typeof(Vector2), typeof(float) });
            int installed = 0;
            if (circle != null) { harmony.Patch(circle, postfix: new HarmonyMethod(GetType().GetMethod("GoopCirclePostfix"))); installed++; }
            if (ring != null) { harmony.Patch(ring, postfix: new HarmonyMethod(GetType().GetMethod("GoopRingPostfix"))); installed++; }
            if (line != null) { harmony.Patch(line, postfix: new HarmonyMethod(GetType().GetMethod("GoopLinePostfix"))); installed++; }
            if (rect != null) { harmony.Patch(rect, postfix: new HarmonyMethod(GetType().GetMethod("GoopRectPostfix"))); installed++; }
            if (remove != null) { harmony.Patch(remove, postfix: new HarmonyMethod(GetType().GetMethod("GoopRemoveCirclePostfix"))); installed++; }
            if (timedRect != null)
                harmony.Patch(timedRect, postfix: new HarmonyMethod(GetType().GetMethod("GoopTimedRectIteratorPostfix")));
            // Transformations are separate native entries: a real run showed
            // creation replicating while every client's cells stayed un-ignited,
            // because ignite/freeze/electrify never entered the five primitives.
            // Only the *singular* entries are patched; the plural helpers they may
            // call are not, so one native change is recorded exactly once.
            string[] transformCircles = new string[] { "IgniteGoopCircle", "FreezeGoopCircle", "ElectrifyGoopCircle" };
            string[] transformLines = new string[] { "IgniteGoopLine", "FreezeGoopLine", "ElectrifyGoopLine" };
            int transforms = 0;
            foreach (string name in transformCircles)
            {
                MethodInfo method = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), name,
                    new Type[] { typeof(Vector2), typeof(float) });
                if (method == null) continue;
                harmony.Patch(method, postfix: new HarmonyMethod(GetType().GetMethod("GoopTransformPostfix")));
                transforms++;
            }
            foreach (string name in transformLines)
            {
                MethodInfo method = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), name,
                    new Type[] { typeof(Vector2), typeof(Vector2), typeof(float) });
                if (method == null) continue;
                harmony.Patch(method, postfix: new HarmonyMethod(GetType().GetMethod("GoopTransformLinePostfix")));
                transforms++;
            }
            LogBoth("Goop sync hooks applied: " + installed + "/5 primitives, " + transforms
                + "/6 transformations.");
            goopNativeAdapterReady = true;
            MethodInfo effect = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "DoGoopEffect");
            if (effect != null)
            {
                harmony.Patch(effect, prefix: new HarmonyMethod(GetType().GetMethod("GoopEffectPrefix")),
                    postfix: new HarmonyMethod(GetType().GetMethod("GoopEffectPostfix")));
            }
            MethodInfo timelessEffect = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "DoTimelessGoopEffect");
            if (timelessEffect != null)
            {
                harmony.Patch(timelessEffect, prefix: new HarmonyMethod(GetType().GetMethod("GoopTimelessEffectPrefix")),
                    postfix: new HarmonyMethod(GetType().GetMethod("GoopEffectPostfix")));
            }
            MethodInfo processActor = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "ProcessGameActor",
                new Type[] { typeof(GameActor) });
            if (processActor != null)
                harmony.Patch(processActor, prefix: new HarmonyMethod(GetType().GetMethod("GoopProcessActorPrefix")),
                    transpiler: new HarmonyMethod(GetType().GetMethod("GoopPlayerStepTranspiler")));
            // The per-cell ignite entry is counted so a rebuilt cell that starts burning
            // again can be attributed to the native rule instead of to the rebuild.
            MethodInfo igniteCell = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "IgniteCell",
                new Type[] { typeof(IntVector2) });
            if (igniteCell != null)
            {
                harmony.Patch(igniteCell, postfix: new HarmonyMethod(GetType().GetMethod("GoopIgniteCellPostfix")));
            }
            MethodInfo recursiveElectrify = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "HandleRecursiveElectrification",
                new Type[] { typeof(IntVector2) });
            if (recursiveElectrify != null)
            {
                harmony.Patch(recursiveElectrify, postfix: new HarmonyMethod(GetType().GetMethod("GoopRecursiveElectrifyPostfix")));
            }
            MethodInfo freezeCell = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "FreezeCell",
                new Type[] { typeof(IntVector2) });
            if (freezeCell != null)
            {
                harmony.Patch(freezeCell,
                    prefix: new HarmonyMethod(GetType().GetMethod("GoopFreezeCellPrefix")),
                    postfix: new HarmonyMethod(GetType().GetMethod("GoopFreezeCellPostfix")));
            }
            // #255: keep __state separate from host capture (notably FreezeCell's bool).
            MethodInfo electrifyCell = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "ElectrifyCell",
                new Type[] { typeof(IntVector2) });
            bool freezeTiming = PatchGoopCellHook(harmony, freezeCell, "FreezePrefix", "Postfix", typeof(GoopTransformWrite));
            bool igniteTiming = PatchGoopCellHook(harmony, igniteCell, "IgnitePrefix", "Postfix", typeof(GoopTransformWrite));
            bool electricTiming = PatchGoopCellHook(harmony, electrifyCell, "ElectrifyPrefix", "Postfix", typeof(GoopTransformWrite));
            goopTransformTimerHooksReady = freezeTiming && igniteTiming && electricTiming && recursiveElectrify != null;
            // #254: the four per-cell native entries and the nesting depths that keep them from being
            // stamped twice.  Installed as prefix/postfix pairs; a missing target is counted
            // (`:cellHooks`) and reported as UNCOVERED by the run table instead of half-installed.
            InstallGoopCellHooks(harmony, igniteCell);
            InstallGoopFriendlyAuthorHooks(harmony);
        }

        private void InstallGoopCellHooks(Harmony harmony, MethodInfo igniteCell)
        {
            InstallGoopAuthorityHooks(harmony);
            Type manager = typeof(DeadlyDeadlyGoopManager);
            int expected = 0, installed = 0;
            // The five primitives and the six transformations already publish an area op; their
            // prefixes only mark the depth so the per-cell hooks below exclude what they cause.
            string[] primitives = new string[] { "AddGoopCircle", "AddGoopRing", "AddGoopLine",
                "AddGoopRect", "RemoveGoopCircle" };
            foreach (string name in primitives)
            {
                expected++;
                if (PatchGoopCellHook(harmony, AccessTools.Method(manager, name), "Prefix", null,
                    typeof(GoopPrimitiveScope), "Finalizer"))
                    installed++;
            }
            Type[] circleArgs = new Type[] { typeof(Vector2), typeof(float) };
            foreach (string name in new string[] { "IgniteGoopCircle", "FreezeGoopCircle", "ElectrifyGoopCircle" })
            {
                expected++;
                if (PatchGoopCellHook(harmony, AccessTools.Method(manager, name, circleArgs), "CirclePrefix", null,
                    typeof(GoopTransformScope), "Finalizer"))
                    installed++;
            }
            Type[] lineArgs = new Type[] { typeof(Vector2), typeof(Vector2), typeof(float) };
            foreach (string name in new string[] { "IgniteGoopLine", "FreezeGoopLine", "ElectrifyGoopLine" })
            {
                expected++;
                if (PatchGoopCellHook(harmony, AccessTools.Method(manager, name, lineArgs), "LinePrefix", null,
                    typeof(GoopTransformScope), "Finalizer"))
                    installed++;
            }
            MethodInfo addPoints = AccessTools.Method(manager, "AddGoopPoints",
                new Type[] { typeof(List<Vector2>), typeof(float), typeof(Vector2), typeof(float) });
            expected++;
            if (PatchGoopCellHook(harmony, addPoints, "GoopAddPointsPrefix", null,
                finalizerName: "GoopAddPointsFinalizer")) installed++;
            MethodInfo addPosition = AccessTools.Method(manager, "AddGoopedPosition",
                new Type[] { typeof(IntVector2), typeof(float), typeof(bool), typeof(int), typeof(int) });
            expected++;
            bool addCapture = PatchGoopCellHook(harmony, addPosition, "Prefix", "Postfix",
                typeof(GoopAddPositionScope), "Finalizer");
            bool addCausality = PatchGoopCellHook(harmony, addPosition, null, null,
                transpilerName: "GoopCausalAddTranspiler");
            bool addObservation = PatchGoopCellHook(harmony, addPosition, null, null,
                transpilerName: "GoopObserveAddTranspiler");
            if (addCapture && addCausality && addObservation) installed++;
            MethodInfo removePosition = AccessTools.Method(manager, "RemoveGoopedPosition",
                new Type[] { typeof(IntVector2) });
            expected++;
            bool removeCapture = PatchGoopCellHook(harmony, removePosition, "GoopRemovePositionPrefix", "GoopRemovePositionPostfix");
            bool removeCausality = PatchGoopCellHook(harmony, removePosition, "GoopCausalRemovePrefix", "GoopCausalRemovePostfix");
            bool clearCausality = PatchGoopCellHook(harmony, AccessTools.Method(manager, "ClearPerLevelData"),
                "GoopClearBurnsPrefix", "GoopCausalClearPostfix");
            if (removeCapture && removeCausality && clearCausality) installed++;
            MethodInfo forceClear = AccessTools.Method(manager, "ForceClearGoopsInCell",
                new Type[] { typeof(IntVector2) });
            expected++;
            if (PatchGoopCellHook(harmony, forceClear, "Prefix", "Postfix",
                typeof(GoopForceClearScope), "Finalizer")) installed++;
            // The IgniteCell *postfix* is the one the original surface already installed; only the
            // prefix (transition pre-state) is added here.
            expected++;
            if (PatchGoopCellHook(harmony, igniteCell, "GoopIgniteCellPrefix", null)) installed++;
            goopCellCaptureUnsupported = installed != expected;
            LogBoth("Goop cell capture hooks: " + installed + "/" + expected + " group(s) installed, failures="
                + goopCellHookFailures + (goopCellCaptureUnsupported ? " (UNCOVERED)" : ""));
        }

        public static void GoopClearBurnsPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            plugin.goopCellBurns.Clear();
            plugin.goopRestoredBurns.Clear();
        }

        private void InstallGoopAuthorityHooks(Harmony harmony)
        {
            Type manager = typeof(DeadlyDeadlyGoopManager);
            foreach (string name in new string[] { "AddGoopCircle", "AddGoopRing", "AddGoopLine",
                "AddGoopRect", "RemoveGoopCircle", "IgniteGoopCircle", "FreezeGoopCircle",
                "ElectrifyGoopCircle", "IgniteGoopLine", "FreezeGoopLine", "ElectrifyGoopLine",
                "AddGoopPoints", "DelayedClearGoopsInRadius", "ForceClearGoopsInCell", "IgniteCell",
                "FreezeCell", "ProcessProjectile" })
                PatchGoopCellHook(harmony, AccessTools.Method(manager, name), "GoopClientWritePrefix", null);
            PatchGoopCellHook(harmony, AccessTools.Method(manager, "AddGoopedPosition",
                new Type[] { typeof(IntVector2), typeof(float), typeof(bool), typeof(int), typeof(int) }),
                "GoopClientWritePrefix", "GoopAddPositionFireVisualPostfix");
            PatchGoopCellHook(harmony, AccessTools.Method(manager, "RemoveGoopedPosition",
                new Type[] { typeof(IntVector2) }), "GoopClientRemoveCellWritePrefix", null);
            PatchGoopCellHook(harmony, AccessTools.Method(manager, "RemoveGoopedPosition",
                new Type[] { typeof(List<IntVector2>) }), "GoopClientRemoveListPrefix", null,
                finalizerName: "GoopClientRemoveListFinalizer");
        }

        private bool goopClientNativeDecayRemoving;

        internal static float SanitizeGoopFadePeriod(GoopDefinition def)
        {
            if (def == null) return 0f;
            float fade = def.fadePeriod;
            if (float.IsNaN(fade) || float.IsInfinity(fade) || fade < 0f) return 0f;
            return fade;
        }

        internal static bool IsFiniteGoopCell(DeadlyDeadlyGoopManager.GoopPositionData data)
        {
            // IgniteCell may give originally eternal oil a finite, overridden life.
            if (data == null || (data.eternal && !data.lifespanOverridden)) return false;
            float life = data.remainingLifespan;
            return !float.IsNaN(life) && !float.IsInfinity(life) && life < float.MaxValue * 0.5f;
        }

        // Unified baseline-install check (Batch 3 #4 + Batch 4 #E4 inbound chunk drain queue).
        internal static bool IsClientGoopBaselineInstalling(EtgMultiplayerPlugin plugin)
        {
            if (plugin == null) return false;
            return plugin.goopNativeInstalling
                || plugin.goopBaselineInstallStage != GoopBaselineStageIdle
                || plugin.GoopInstallQueued > 0
                || plugin.goopChunkInboundQueue.Count > 0
                || plugin.pendingGoopBaselineEndPacket != null;
        }

        [HarmonyPriority(Priority.First)]
        public static bool GoopClientWritePrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.IsClient || !plugin.sessionStarted
                || plugin.applyingNetworkGoop || plugin.goopNativeInstalling;
        }

        [HarmonyPriority(Priority.First)]
        public static bool GoopClientRemoveCellWritePrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.IsClient || !plugin.sessionStarted
                || plugin.applyingNetworkGoop || plugin.goopNativeInstalling
                || plugin.goopClientNativeDecayRemoving;
        }

        [HarmonyPriority(Priority.First)]
        public static bool GoopClientRemoveListPrefix(DeadlyDeadlyGoopManager __instance, List<IntVector2> __0, out bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted
                || plugin.applyingNetworkGoop || plugin.goopNativeInstalling)
                return true;
            if (__instance == null || __0 == null) return false;
            if (!IsClientGoopBaselineInstalling(plugin) && ReferenceEquals(__0, __instance.m_removalPositions))
            {
                plugin.goopClientNativeDecayRemoving = true;
                __state = true;
                return true;
            }
            return false;
        }

        public static Exception GoopClientRemoveListFinalizer(Exception __exception, bool __state)
        {
            if (__state)
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null) plugin.goopClientNativeDecayRemoving = false;
            }
            return __exception;
        }

        [HarmonyPriority(Priority.Low)]
        public static void GoopAddPositionFireVisualPostfix(DeadlyDeadlyGoopManager __instance, IntVector2 __0)
        {
            if (__instance == null || __instance.goopDefinition == null || __instance.m_goopedCells == null) return;
            DeadlyDeadlyGoopManager.GoopPositionData data;
            if (!__instance.m_goopedCells.TryGetValue(__0, out data) || data == null) return;
            if (data.HasPlayedFireOutro && IsFiniteGoopCell(data))
            {
                float fade = SanitizeGoopFadePeriod(__instance.goopDefinition);
                if (data.remainingLifespan > fade + 1f)
                    data.HasPlayedFireOutro = false;
            }
        }

        private bool PatchGoopCellHook(Harmony harmony, MethodBase target, string prefixName,
            string postfixName, Type scope = null, string finalizerName = null, string transpilerName = null)
        {
            if (target == null)
            {
                goopCellHookFailures++;
                LogBoth("Goop cell hook: native entry missing (" + (scope == null ? "" : scope.Name + ".")
                    + (prefixName ?? postfixName ?? transpilerName) + ")");
                return false;
            }
            try
            {
                BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                HarmonyMethod prefix = prefixName == null ? null
                    : new HarmonyMethod((scope ?? GetType()).GetMethod(prefixName, flags));
                HarmonyMethod postfix = postfixName == null ? null
                    : new HarmonyMethod((scope ?? GetType()).GetMethod(postfixName, flags));
                HarmonyMethod finalizer = finalizerName == null ? null
                    : new HarmonyMethod((scope ?? GetType()).GetMethod(finalizerName, flags));
                HarmonyMethod transpiler = transpilerName == null ? null
                    : new HarmonyMethod(GetType().GetMethod(transpilerName, flags));
                harmony.Patch(target, prefix: prefix, postfix: postfix, finalizer: finalizer, transpiler: transpiler,
                    ilmanipulator: null);
                return true;
            }
            catch (Exception exception)
            {
                goopCellHookFailures++;
                LogBoth("Goop cell hook failed: " + target.Name + " " + exception.GetType().Name
                    + ": " + exception.Message);
                return false;
            }
        }

        private static bool GoopEffectAllowed(EtgMultiplayerPlugin plugin, GameActor actor)
        {
            if (plugin == null || !plugin.sessionStarted) return true;
            if (plugin.goopNativeInstalling || plugin.applyingNetworkGoop) return false;
            if (plugin.hosting) return true;
            // Existing victim-local health handling (BeforePlayerDamage) is not
            // enemy authority. Remote bodies and all client AI effects stay blocked.
            GameManager gm = GameManager.Instance;
            return actor is PlayerController && plugin.mySlot > 0 && plugin.mySlot <= MaxPeers
                && gm != null && !gm.IsFoyer && !gm.IsLoadingLevel && gm.PrimaryPlayer == actor;
        }

        public static bool GoopEffectPrefix(DeadlyDeadlyGoopManager __instance, GameActor actor)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (!GoopEffectAllowed(plugin, actor)) return false;
            if (plugin != null && plugin.ShouldSuppressFriendlyGoopDamage(__instance, actor)) return false;
            return true;
        }

        private static bool EnforceFiniteGoopDecayAtCell(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            if (manager == null || manager.m_goopedCells == null) return false;
            DeadlyDeadlyGoopManager.GoopPositionData data;
            if (!manager.m_goopedCells.TryGetValue(cell, out data) || data == null) return false;
            if (!IsFiniteGoopCell(data)) return false;
            float fade = SanitizeGoopFadePeriod(manager.goopDefinition);
            if (data.IsOnFire && data.remainingLifespan < fade)
            {
                data.IsOnFire = false;
                data.remainingFireTimer = 0f;
            }
            if (data.remainingLifespan <= 0f && !data.IsElectrified)
                return true; // expired non-electrified cell: suppress effect
            return false;
        }

        public static bool GoopTimelessEffectPrefix(DeadlyDeadlyGoopManager __instance, GameActor actor, IntVector2 goopPosition)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (!GoopEffectAllowed(plugin, actor)) return false;
            if (EnforceFiniteGoopDecayAtCell(__instance, goopPosition)) return false;
            if (plugin != null && plugin.ShouldSuppressFriendlyGoopDamage(__instance, actor)) return false;
            return true;
        }

        public static bool GoopProcessActorPrefix(DeadlyDeadlyGoopManager __instance, GameActor actor, ref bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (!GoopEffectAllowed(plugin, actor))
            {
                __result = false;
                return false;
            }
            if (__instance != null && actor != null && actor.specRigidbody != null)
            {
                Vector2 actorCenter = actor.specRigidbody.UnitCenter;
                IntVector2 actorCell = (actorCenter / DeadlyDeadlyGoopManager.GOOP_GRID_SIZE).ToIntVector2(VectorConversions.Floor);
                if (EnforceFiniteGoopDecayAtCell(__instance, actorCell))
                {
                    __result = false;
                    return false;
                }
            }
            if (plugin == null || !plugin.ShouldSuppressFriendlyGoopDamage(__instance, actor))
                return true;
            if (__instance == null || actor == null || actor.specRigidbody == null)
            {
                __result = false;
                return false;
            }
            Vector2 center = actor.specRigidbody.UnitCenter;
            if (!__instance.IsPositionInGoop(center))
                return true;
            IntVector2 cell = (center / DeadlyDeadlyGoopManager.GOOP_GRID_SIZE).ToIntVector2(VectorConversions.Floor);
            PlayerController pc = actor as PlayerController;
            if (pc != null && GoopPlayerStepAllowed() && __instance.goopDefinition != null
                && __instance.goopDefinition.playerStepsChangeLifetime
                && pc.IsGrounded && !pc.IsSlidingOverSurface && __instance.m_goopedCells != null)
            {
                for (int i = -2; i <= 2; i++)
                {
                    for (int j = -2; j <= 2; j++)
                    {
                        if (Mathf.Abs(i) + Mathf.Abs(j) > 3.5f) continue;
                        DeadlyDeadlyGoopManager.GoopPositionData stepData;
                        if (__instance.m_goopedCells.TryGetValue(new IntVector2(cell.x + i, cell.y + j), out stepData))
                            GoopApplyPlayerStep(stepData, __instance.goopDefinition.playerStepsLifetime, __instance);
                    }
                }
            }
            if (actor.IsFlying)
            {
                DeadlyDeadlyGoopManager.GoopPositionData data;
                if (__instance.m_goopedCells == null
                    || !__instance.m_goopedCells.TryGetValue(cell, out data)
                    || !data.IsOnFire)
                {
                    __result = false;
                    return false;
                }
            }
            if (pc != null && pc.CurrentGun != null && pc.CurrentGun.gunName == "Mermaid Gun")
            {
                __result = false;
                return false;
            }
            if (__instance.m_containedActors != null)
            {
                if (!__instance.m_containedActors.ContainsKey(actor))
                {
                    __instance.m_containedActors.Add(actor, 0f);
                    __instance.InitialGoopEffect(actor);
                }
                else
                {
                    __instance.m_containedActors[actor] += BraveTime.DeltaTime;
                }
            }
            __result = true;
            return false;
        }

        public static bool GoopPlayerStepAllowed()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.sessionStarted
                || (plugin.hosting && !plugin.goopNativeInstalling && !plugin.applyingNetworkGoop);
        }

        // Both the friendly-damage substitute and the native actor loop use
        // this one store. A player step has no op ID to replay after a cut.
        public static void GoopApplyPlayerStep(DeadlyDeadlyGoopManager.GoopPositionData cell,
            float lifetime, DeadlyDeadlyGoopManager manager)
        {
            if (!GoopPlayerStepAllowed() || !(cell.remainingLifespan > lifetime)) return;
            cell.remainingLifespan = lifetime;
            EtgMultiplayerPlugin plugin = Instance;
            if (GoopCellAuthorityHost(plugin)) plugin.NoteGoopUnjournaledMutation(manager);
        }

        public static IEnumerable<CodeInstruction> GoopPlayerStepTranspiler(
            IEnumerable<CodeInstruction> original, MethodBase __originalMethod, ILGenerator generator)
        {
            MethodInfo process = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "ProcessGameActor",
                new Type[] { typeof(GameActor) });
            Type cell = typeof(DeadlyDeadlyGoopManager).GetNestedType("GoopPositionData", BindingFlags.NonPublic);
            FieldInfo lifetime = cell == null ? null : AccessTools.Field(cell, "remainingLifespan");
            if (!Equals(__originalMethod, process) || lifetime == null || lifetime.IsStatic
                || lifetime.FieldType != typeof(float))
                throw new InvalidOperationException("Unrecognized goop player-step lifetime contract");
            List<CodeInstruction> body = new List<CodeInstruction>();
            int stores = 0;
            foreach (CodeInstruction instruction in original)
            {
                if (instruction.blocks.Count != 0)
                    throw new InvalidOperationException("Unexpected goop player-step exception region");
                body.Add(new CodeInstruction(instruction));
                if (instruction.opcode == OpCodes.Stfld && Equals(instruction.operand, lifetime)) stores++;
            }
            if (stores != 1)
                throw new InvalidOperationException("Goop player-step requires exactly one lifetime store");
            for (int i = 0; i < body.Count; i++)
            {
                CodeInstruction store = body[i];
                if (store.opcode != OpCodes.Stfld || !Equals(store.operand, lifetime)) continue;
                // The existing stack holds [cell, lifetime]. Keep the original
                // branch labels on ldarg.0 and pass the manager as argument 3.
                store.opcode = OpCodes.Ldarg_0;
                store.operand = null;
                body.Insert(i + 1, new CodeInstruction(OpCodes.Call,
                    AccessTools.Method(typeof(EtgMultiplayerPlugin), "GoopApplyPlayerStep")));
                break;
            }
            return body;
        }

        // A restored cell cannot run actor effects during installation. Afterwards
        // only the host or the existing victim-local player path may run them.
        // Every per-cell ignition is native dynamics (spread, self ignition, an enemy
        // attack), which is why the rebuild's fidelity is measured in-frame instead of
        // across them; the counter makes that attribution checkable in a run.
        public static void GoopIgniteCellPostfix(DeadlyDeadlyGoopManager __instance, IntVector2 __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            plugin.goopNativeIgnitions++;
            if (plugin.goopNativeInstalling) plugin.goopNativeIgnitionsDuringInstall++;
            // #254: the transition itself, published as the native per-cell entry.  The prefix read
            // the pre-state (absent/already burning is not a transition); the rest of the nesting
            // matrix was decided there too.  Arguments are bound by index (__0) because the native
            // parameter names are not part of what this ticket verified.
            if (!plugin.goopIgniteCellPublishable) return;
            plugin.goopIgniteCellPublishable = false;
            GoopRecordCell(plugin, __instance, GoopWire.OpIgniteCell, __0.x, __0.y, 0f);
        }

        // Only unfinished owners fence a cut. A line can own several iterators.
        private readonly HashSet<GoopOp> goopSuspendedHostFloods = new HashSet<GoopOp>();
        private GoopOp goopPublishingFlood;

        // A factory can return an iterator that Unity has not advanced yet. Fence
        // its owner immediately, not at the first yield, and keep the generation
        // on the lease itself. A line shares one journal record across all seeds.
        private readonly GoopTransformFlood.Pool goopFloodPool = new GoopTransformFlood.Pool();

        private IEnumerator GoopObserveHostFlood(DeadlyDeadlyGoopManager manager, IEnumerator native, GoopOp owner)
        {
            return goopFloodPool.Rent(this, manager, native, owner, default(GoopTransformTiming));
        }

        private void ResetGoopFloods()
        {
            unchecked { goopTransformGeneration++; }
            goopSuspendedHostFloods.Clear();
            goopPublishingFlood = null;
            goopTransformTiming = default(GoopTransformTiming);
            // A reentrant reset must leave a moving lease visible (and invalid)
            // to the cell hook until its MoveNext finally unwinds the scope.
            goopFloodPool.CancelAll(this);
        }

        public static void GoopRecursiveElectrifyPostfix(DeadlyDeadlyGoopManager __instance, IntVector2 __0,
            ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            // The factory returns before the first cell is written. Each circle (including
            // every step of a line) owns its own native iterator and semaphore, but all
            // steps share one admission lag, not one deadline. Never leave scope set at yield.
            bool timed = plugin != null && plugin.goopTransformTiming.kind == GoopWire.OpElectrifyCircle
                && ReferenceEquals(plugin.goopTransformTiming.manager, __instance);
            // Even an eternal wire op can yield and outlive this visit. Timing
            // selects the optional clamp, never whether to lease a client iterator.
            if (__result != null && plugin != null && (timed || plugin.applyingNetworkGoop
                || (plugin.sessionStarted && !plugin.hosting)))
            {
                __result = plugin.goopFloodPool.Rent(plugin, __instance, __result, null,
                    timed ? plugin.goopTransformTiming : default(GoopTransformTiming));
            }
            else if (__result != null && GoopCellAuthorityHost(plugin))
            {
                // A direct factory publishes below. Inside a shape, share the
                // pending record until the outermost circle/line postfix stamps it.
                if (plugin.goopTransformDepth == 0 || plugin.goopPublishingFlood == null)
                    plugin.goopPublishingFlood = new GoopOp();
                __result = plugin.GoopObserveHostFlood(__instance, __result, plugin.goopPublishingFlood);
            }
            if (!GoopPublishAllowed(plugin, __instance)) return;
            if (plugin.goopPrimitiveDepth > 0 || plugin.goopTransformDepth > 0) return;
            if (__instance.goopDefinition == null || !__instance.goopDefinition.CanBeElectrified) return;
            DeadlyDeadlyGoopManager.GoopPositionData data;
            if (__instance.m_goopedCells == null || !__instance.m_goopedCells.TryGetValue(__0, out data)
                || data == null || data.IsFrozen || data.remainingLifespan < __instance.goopDefinition.fadePeriod)
            {
                return;
            }
            float cx = (__0.x + 0.5f) * DeadlyDeadlyGoopManager.GOOP_GRID_SIZE;
            float cy = (__0.y + 0.5f) * DeadlyDeadlyGoopManager.GOOP_GRID_SIZE;
            GoopRecord(plugin, __instance, GoopWire.OpElectrifyCircle, cx, cy, 0.5f, 0f, 0f, -1, false);
        }

        public static void GoopFreezeCellPrefix(DeadlyDeadlyGoopManager __instance, IntVector2 __0, out bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (!GoopPublishAllowed(plugin, __instance)) return;
            if (plugin.goopPrimitiveDepth > 0 || plugin.goopTransformDepth > 0) return;
            if (__instance.goopDefinition == null || !__instance.goopDefinition.CanBeFrozen) return;
            DeadlyDeadlyGoopManager.GoopPositionData data;
            // Native FreezeCell always writes the full timer, even on ice.
            // As for a circle, only an already-full frozen cell is a no-op.
            if (__instance.m_goopedCells != null
                && __instance.m_goopedCells.TryGetValue(__0, out data)
                && data != null && (!data.IsFrozen || data.remainingFreezeTimer != __instance.goopDefinition.freezeLifespan))
            {
                __state = true;
            }
        }

        public static void GoopFreezeCellPostfix(DeadlyDeadlyGoopManager __instance, IntVector2 __0, bool __state)
        {
            if (!__state) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (!GoopPublishAllowed(plugin, __instance)) return;
            if (plugin.goopPrimitiveDepth > 0 || plugin.goopTransformDepth > 0) return;
            if (__instance.goopDefinition == null || !__instance.goopDefinition.CanBeFrozen) return;
            float cx = (__0.x + 0.125f) * DeadlyDeadlyGoopManager.GOOP_GRID_SIZE;
            float cy = (__0.y + 0.125f) * DeadlyDeadlyGoopManager.GOOP_GRID_SIZE;
            GoopRecord(plugin, __instance, GoopWire.OpFreezeCircle, cx, cy,
                DeadlyDeadlyGoopManager.GOOP_GRID_SIZE * 0.9f, 0f, 0f, -1, false);
        }

        public static void GoopEffectPostfix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.goopNativeInstalling) return;
            plugin.goopNativeEffectsDuringInstall++;
        }

        private static bool GoopPublishAllowed(EtgMultiplayerPlugin plugin, DeadlyDeadlyGoopManager manager)
        {
            // Local replays (client applying a network op, or any process
            // replaying world state) must never be re-published.
            if (plugin == null || !plugin.sessionStarted || !plugin.hosting || plugin.applyingNetworkGoop
                || manager == null || manager.goopDefinition == null)
            {
                // A non-host's *own* game asking to change goop is counted: this postfix only
                // suppresses the publication, so that mutation still happened locally and nothing on
                // this end will ever remove it except the next snapshot's sweep (measured: `ex25452`
                // cells swept as extras on all three clients).  `:glc` is the number that decides
                // whether the clients have to stop mutating goop at all.
                if (plugin != null && plugin.sessionStarted && !plugin.hosting && !plugin.applyingNetworkGoop)
                    plugin.goopLocalAuthorRejects++;
                return false;
            }
            return true;
        }

        private static void GoopRecord(EtgMultiplayerPlugin plugin, DeadlyDeadlyGoopManager manager,
            byte op, float ax, float ay, float bx, float by, float cx, int sourceCause,
            bool suppressSplashes)
        {
            if (!GoopWire.IsGeometryValid(op, ax, ay, bx, by, cx)) return;
            GoopDefinition def = manager.goopDefinition;
            if (def == null) return;
            ushort index = plugin.GoopDefinitionIndexFor(def);
            if (index == 0xFFFF) { plugin.goopDefinitionOverflow++; return; }
            plugin.goopStamps++;
            bool electric = op == GoopWire.OpElectrifyCircle || op == GoopWire.OpElectrifyLine;
            GoopOp record = electric && plugin.goopPublishingFlood != null ? plugin.goopPublishingFlood : new GoopOp();
            if (electric) plugin.goopPublishingFlood = null;
            record.op = op;
            record.definitionIndex = index;
            record.opId = plugin.nextGoopOpId++;
            if (plugin.nextGoopOpId == 0UL) plugin.nextGoopOpId = 1UL;
            record.tick = plugin.goopHostTick;
            record.recordedAt = BraveTime.ScaledTimeSinceStartup;
            record.lifespanSeconds = IsGoopTransformKind(op)
                ? GoopTransformLifespanSeconds(op, def)
                : (op != GoopWire.OpRemoveCircle && def.usesLifespan
                    ? def.lifespan + def.fadePeriod : float.MaxValue);
            if (op <= GoopWire.OpRect && plugin.goopPrimitiveBurnRefresh)
                record.burnRefreshSeconds = GoopTransformLifespanSeconds(GoopWire.OpIgniteCell, def);
            if (sourceCause == 0) plugin.goopSourceCauseZeroCaptured++;
            record.sourceCauseId = GoopWire.EncodeSourceCause(sourceCause);
            // Preserve the host's native suppressSplashes argument for area replay.
            record.suppressSplashes = suppressSplashes;
            record.friendlySource = plugin.goopFriendlyAuthorDepth > 0;
            record.ax = ax; record.ay = ay; record.bx = bx; record.by = by; record.cx = cx;
            GoopAppend(plugin, manager, record);
            // The shape's rounded tick can be wrong on either side of fade.
            // Follow it with the observed cell outcomes: timed for a reset,
            // eternal for a faded neighbor. Both keep the shape's cause.
            if (op <= GoopWire.OpRect && plugin.goopPrimitiveBurnEvidence.Count != 0)
            {
                foreach (var outcome in plugin.goopPrimitiveBurnEvidence)
                    GoopRecordCell(plugin, manager, GoopWire.OpAddCell, outcome.cell.x, outcome.cell.y,
                        outcome.fraction, outcome.refreshed, sourceCause);
                plugin.goopPrimitiveBurnEvidence.Clear();
            }
        }

        // #254: the tail every published op shares.  Journaled the moment the id exists, not when its
        // datagram happens to go out: the live flush is paced across frames (see TickGoop), so an id
        // must already be replayable while the rest of its burst is still being sent - a peer that
        // asks inside that window is answered from the journal instead of a fresh snapshot.  Pruning
        // in runs keeps the List.RemoveAt(0) cost from being paid per captured op.  A per-cell op can
        // come from a static native entry with no manager (ForceClear), hence the null guard.
        private static void GoopAppend(EtgMultiplayerPlugin plugin, DeadlyDeadlyGoopManager manager,
            GoopOp record)
        {
            record.references = 1;
            // Never evict an unsent head to admit a new op. The journal
            // cursor tracks live work; snapshot-only gaps belong to each peer.
            if (plugin.goopDeferredLiveFrom == 0)
            {
                if (plugin.goopBatch.Count < GoopLiveLimit)
                {
                    record.references++;
                    plugin.goopBatch.Add(record);
                }
                else plugin.goopDeferredLiveFrom = record.opId;
            }
            plugin.goopJournal.Add(record);
            // A static force-clear can change any manager, including one whose
            // cells have already been sampled. Track it even outside a cut.
            if (manager == null && record.op == GoopWire.OpForceClearCell)
            {
                unchecked { plugin.goopGlobalClearWatermark++; }
            }
            else if (plugin.goopCutCollecting && manager != null)
                plugin.NoteGoopCutManagerMutation(manager);
            int effectiveJournalCap = plugin.goopCutStage != GoopCutStageIdle
                ? GoopJournalCapacity * 2 : GoopJournalCapacity;
            if (plugin.goopJournal.Count > effectiveJournalCap + GoopJournalPruneSlack)
            {
                int trim = plugin.goopJournal.Count - effectiveJournalCap;
                for (int i = 0; i < trim; i++) plugin.goopJournal[i].Release(plugin.goopFreeCells);
                plugin.goopJournal.RemoveRange(0, trim);
                plugin.goopExpiredReplayRejects += trim;
            }
            // Batch everything the same frame produced into one datagram.
            if (plugin.goopFlushAt < 0f) plugin.goopFlushAt = Time.unscaledTime;
        }

        // Ignition and a subsequent native burning-oil refresh have independent timers.
        // Do not turn an ordinary AddCell into a finite terrain creation.
        // ForceClear comes from a static entry and applies before definition resolution.
        private static void GoopRecordCell(EtgMultiplayerPlugin plugin, DeadlyDeadlyGoopManager manager,
            byte op, int x, int y, float fraction, bool burnRefresh = false, int? areaSource = null)
        {
            if (!GoopWire.CellCoordinateInRangeForKind(op, x)
                || !GoopWire.CellCoordinateInRangeForKind(op, y))
                return;
            ushort index = 0;
            if (manager != null)
            {
                GoopDefinition definition = manager.goopDefinition;
                if (definition == null) { plugin.goopCellNoDefinition++; return; }
                index = plugin.GoopDefinitionIndexFor(definition);
                if (index == 0xFFFF) { plugin.goopDefinitionOverflow++; return; }
            }
            GoopOp record = plugin.goopFreeCells.Count == 0 ? new GoopOp() : plugin.goopFreeCells.Pop();
            record.burnRefreshSeconds = 0f;
            record.op = op;
            record.definitionIndex = index;
            record.opId = plugin.nextGoopOpId++;
            if (plugin.nextGoopOpId == 0UL) plugin.nextGoopOpId = 1UL;
            record.tick = plugin.goopHostTick;
            record.recordedAt = BraveTime.ScaledTimeSinceStartup;
            record.lifespanSeconds = op == GoopWire.OpIgniteCell && manager != null
                ? GoopTransformLifespanSeconds(op, manager.goopDefinition)
                : float.MaxValue;
            if (burnRefresh)
                record.burnRefreshSeconds = GoopTransformLifespanSeconds(GoopWire.OpIgniteCell, manager.goopDefinition);
            // A boundary follow-up must not overwrite the shape's source or splash twice.
            record.sourceCauseId = GoopWire.EncodeSourceCause(areaSource ?? GoopWire.SourceCauseNone);
            record.suppressSplashes = areaSource.HasValue;
            record.friendlySource = plugin.goopFriendlyAuthorDepth > 0;
            record.ax = x; record.ay = y; record.bx = fraction; record.by = 0f; record.cx = 0f;
            GoopAppend(plugin, manager, record);
            if (op == GoopWire.OpAddCell) plugin.goopCellPublishedAdd++;
            else if (op == GoopWire.OpRemoveCell) plugin.goopCellPublishedRemove++;
            else if (op == GoopWire.OpIgniteCell) plugin.goopCellPublishedIgnite++;
            else if (op == GoopWire.OpForceClearCell) plugin.goopCellPublishedForceClear++;
        }

        public static void GoopCirclePostfix(DeadlyDeadlyGoopManager __instance,
            Vector2 center, float radius, int sourceID, bool suppressSplashes)
        {
            GoopPrimitiveExit();
            EtgMultiplayerPlugin plugin = Instance;
            if (!GoopPublishAllowed(plugin, __instance)) return;
            if (plugin.goopPrimitiveDepth > 0 || !plugin.goopPrimitiveChanged) return;
            GoopRecord(plugin, __instance, GoopWire.OpCircle, center.x, center.y, radius, 0f, 0f, sourceID,
                suppressSplashes);
        }

        public static void GoopRingPostfix(DeadlyDeadlyGoopManager __instance,
            Vector2 center, float minRadius, float maxRadius, int sourceID, bool suppressSplashes)
        {
            GoopPrimitiveExit();
            EtgMultiplayerPlugin plugin = Instance;
            if (!GoopPublishAllowed(plugin, __instance)) return;
            if (plugin.goopPrimitiveDepth > 0 || !plugin.goopPrimitiveChanged) return;
            GoopRecord(plugin, __instance, GoopWire.OpRing, center.x, center.y, minRadius, maxRadius, 0f,
                sourceID, suppressSplashes);
        }

        // AddGoopLine/AddGoopRect have no source parameter at all: their bodies call
        // AddGoopedPosition with the -1 literal (AddGoopLine IL_0203-0205, AddGoopRect
        // IL_0070-0072), so "no known cause" is the host's real value and the only one a
        // receiver may replay.  Recording anything else here would invent causality.
        public static void GoopLinePostfix(DeadlyDeadlyGoopManager __instance,
            Vector2 p1, Vector2 p2, float radius)
        {
            GoopPrimitiveExit();
            EtgMultiplayerPlugin plugin = Instance;
            if (!GoopPublishAllowed(plugin, __instance)) return;
            if (plugin.goopPrimitiveDepth > 0 || !plugin.goopPrimitiveChanged) return;
            GoopRecord(plugin, __instance, GoopWire.OpLine, p1.x, p1.y, p2.x, p2.y, radius, GoopWire.SourceCauseNone, false);
        }

        public static void GoopRectPostfix(DeadlyDeadlyGoopManager __instance, Vector2 min, Vector2 max)
        {
            GoopPrimitiveExit();
            EtgMultiplayerPlugin plugin = Instance;
            if (!GoopPublishAllowed(plugin, __instance)) return;
            if (plugin.goopPrimitiveDepth > 0 || !plugin.goopPrimitiveChanged) return;
            GoopRecord(plugin, __instance, GoopWire.OpRect, min.x, min.y, max.x, max.y, 0f, GoopWire.SourceCauseNone, false);
        }

        public static void GoopRemoveCirclePostfix(DeadlyDeadlyGoopManager __instance,
            Vector2 center, float radius)
        {
            GoopPrimitiveExit();
            EtgMultiplayerPlugin plugin = Instance;
            if (!GoopPublishAllowed(plugin, __instance)) return;
            if (plugin.goopPrimitiveDepth > 0 || !plugin.goopPrimitiveChanged) return;
            GoopRecord(plugin, __instance, GoopWire.OpRemoveCircle, center.x, center.y, radius, 0f, 0f, GoopWire.SourceCauseNone, false);
        }

        // One postfix per shape for the six transformation entries: the method
        // name decides the kind, so a rename cannot silently record the wrong
        // family (an unknown name is counted instead).
        public static void GoopTransformPostfix(DeadlyDeadlyGoopManager __instance,
            Vector2 center, float radius, MethodBase __originalMethod)
        {
            GoopTransformExit();
            EtgMultiplayerPlugin plugin = Instance;
            if (!GoopPublishAllowed(plugin, __instance)) return;
            if (plugin.goopTransformDepth > 0 || !plugin.goopTransformChanged) return;
            byte kind;
            if (!GoopTransformKind(__originalMethod.Name, out kind))
            {
                plugin.goopTransformUnknowns++;
                return;
            }
            // A transformation stamps neither lastSourceID nor frameGooped on the cells it
            // converts (verified against the shipping IL), so it has no cause to carry.
            GoopRecord(plugin, __instance, kind, center.x, center.y, radius, 0f, 0f, GoopWire.SourceCauseNone, false);
        }

        public static void GoopTransformLinePostfix(DeadlyDeadlyGoopManager __instance,
            Vector2 p1, Vector2 p2, float radius, MethodBase __originalMethod)
        {
            GoopTransformExit();
            EtgMultiplayerPlugin plugin = Instance;
            if (!GoopPublishAllowed(plugin, __instance)) return;
            if (plugin.goopTransformDepth > 0 || !plugin.goopTransformChanged) return;
            byte kind;
            if (!GoopTransformKind(__originalMethod.Name, out kind))
            {
                plugin.goopTransformUnknowns++;
                return;
            }
            GoopRecord(plugin, __instance, kind, p1.x, p1.y, p2.x, p2.y, radius, GoopWire.SourceCauseNone, false);
        }

        private static bool GoopTransformKind(string name, out byte kind)
        {
            kind = 0;
            if (name == "IgniteGoopCircle") kind = GoopWire.OpIgniteCircle;
            else if (name == "IgniteGoopLine") kind = GoopWire.OpIgniteLine;
            else if (name == "FreezeGoopCircle") kind = GoopWire.OpFreezeCircle;
            else if (name == "FreezeGoopLine") kind = GoopWire.OpFreezeLine;
            else if (name == "ElectrifyGoopCircle") kind = GoopWire.OpElectrifyCircle;
            else if (name == "ElectrifyGoopLine") kind = GoopWire.OpElectrifyLine;
            else return false;
            return true;
        }

        // ---- #254: per-cell capture ---------------------------------------------------------------

        // True only on the end that owns world state and is not replaying/installing; the same
        // predicate GoopPublishAllowed encodes, split out because the depth counters need it without
        // a manager identity.
        private static bool GoopCellAuthorityHost(EtgMultiplayerPlugin plugin)
        {
            return plugin != null && plugin.sessionStarted && plugin.hosting
                && !plugin.applyingNetworkGoop && !plugin.goopNativeInstalling;
        }

        // The capture gate every per-cell hook passes through once per *native call* (not per cell it
        // internally touches).  A client's own game asking to change goop is counted in the existing
        // `:glc` bucket - the number that decides whether clients must stop mutating goop at all -
        // while a replay or an install is expected work, not authorship, and is counted separately.
        private static bool GoopCellCaptureGate(EtgMultiplayerPlugin plugin)
        {
            if (plugin == null || !plugin.sessionStarted) return false;
            if (!plugin.hosting)
            {
                // Only a *top-level* client-authored change is that fact: an inner per-cell call
                // belongs to the area entry whose postfix already counted it in `:glc`, and counting
                // each of its cells would make one transform look like dozens of client mutations.
                if (!plugin.applyingNetworkGoop && !plugin.goopNativeInstalling
                    && plugin.goopCellReplayGuard == 0
                    && plugin.goopPrimitiveDepth == 0 && plugin.goopTransformDepth == 0
                    && plugin.goopAddPositionDepth == 0 && plugin.goopAddPointsDepth == 0
                    && plugin.goopForceClearDepth == 0)
                    plugin.goopLocalAuthorRejects++;
                return false;
            }
            if (plugin.applyingNetworkGoop) { plugin.goopCellApplySuppressed++; return false; }
            if (plugin.goopNativeInstalling) { plugin.goopCellInstallSuppressed++; return false; }
            return true;
        }

        public static void GoopPrimitivePrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null)
            {
                if (plugin.goopPrimitiveDepth == 0)
                {
                    plugin.goopPrimitiveChanged = plugin.goopPrimitiveBurnRefresh = false;
                    plugin.goopPrimitiveBurnEvidence.Clear();
                }
                plugin.goopPrimitiveDepth++;
            }
        }

        public static void GoopPrimitiveExit()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.goopPrimitiveDepth > 0) plugin.goopPrimitiveDepth--;
        }

        private static class GoopPrimitiveScope
        {
            public static void Prefix(out int? __state)
            {
                EtgMultiplayerPlugin plugin = Instance;
                __state = plugin == null ? (int?)null : plugin.goopPrimitiveDepth;
                GoopPrimitivePrefix();
            }

            public static Exception Finalizer(int? __state, Exception __exception)
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null && __state.HasValue) plugin.goopPrimitiveDepth = __state.Value;
                return __exception;
            }
        }

        public static void GoopTimedRectIteratorPostfix(DeadlyDeadlyGoopManager __instance,
            ref IEnumerator __result)
        {
            if (__instance == null || __result == null) return;
            __result = new ScopedNativeIterator<DeadlyDeadlyGoopManager>(__result, __instance,
                delegate { return goopTimedRectScope; },
                delegate(DeadlyDeadlyGoopManager value) { goopTimedRectScope = value; }, null);
        }

        public static void GoopTransformPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null)
            {
                if (plugin.goopTransformDepth == 0)
                {
                    plugin.goopTransformChanged = false;
                    plugin.goopPublishingFlood = null;
                }
                plugin.goopTransformDepth++;
            }
        }

        private bool goopPrimitiveChanged, goopTransformChanged, goopPrimitiveBurnRefresh;
        private struct GoopPrimitiveBurnOutcome
        {
            public IntVector2 cell;
            public float fraction;
            public bool refreshed;
        }
        private readonly List<GoopPrimitiveBurnOutcome> goopPrimitiveBurnEvidence =
            new List<GoopPrimitiveBurnOutcome>();

        public static void GoopTransformCirclePrefix(DeadlyDeadlyGoopManager __instance,
            Vector2 __0, float __1, MethodBase __originalMethod)
        {
            GoopTransformPrefix();
            EtgMultiplayerPlugin plugin = Instance;
            if (!GoopCellAuthorityHost(plugin) || plugin.goopTransformChanged) return;
            byte kind;
            if (!GoopTransformKind(__originalMethod.Name, out kind)) return;
            GoopDefinition definition = __instance == null ? null : __instance.goopDefinition;
            if (definition == null || (kind == GoopWire.OpIgniteCircle && !definition.CanBeIgnited)
                || (kind == GoopWire.OpFreezeCircle && !definition.CanBeFrozen)
                || (kind == GoopWire.OpElectrifyCircle && !definition.CanBeElectrified)) return;
            var cells = GoopNativeCells(__instance);
            if (cells == null) { plugin.goopTransformChanged = true; return; }
            if (cells.Count == 0) return;
            float grid = DeadlyDeadlyGoopManager.GOOP_GRID_SIZE;
            int minX = Mathf.CeilToInt((__0.x - __1) / grid), maxX = Mathf.FloorToInt((__0.x + __1) / grid);
            int minY = Mathf.CeilToInt((__0.y - __1) / grid), maxY = Mathf.FloorToInt((__0.y + __1) / grid);
            Vector2 center = __0 / grid;
            float radiusSquared = (__1 / grid) * (__1 / grid);
            for (int cellX = minX; cellX < maxX; cellX++)
                for (int cellY = minY; cellY < maxY; cellY++)
                {
                    if (kind != GoopWire.OpIgniteCircle
                        && (new Vector2(cellX, cellY) - center).sqrMagnitude > radiusSquared) continue;
                    GoopNativeLightCell before;
                    if (!plugin.GoopNativeTryReadLight(cells, new IntVector2(cellX, cellY), out before)) continue;
                    bool changes = kind == GoopWire.OpIgniteCircle
                        ? !before.isOnFire || (definition.ignitionChangesLifetime
                            && (!before.lifespanOverridden || before.remainingLifespan > definition.ignitedLifetime))
                        : kind == GoopWire.OpFreezeCircle
                            ? !before.isFrozen || before.remainingFreezeTimer != definition.freezeLifespan
                            : !before.isFrozen && before.remainingLifespan >= definition.fadePeriod;
                    if (changes) plugin.goopTransformChanged = true;
                    if (changes || kind == GoopWire.OpElectrifyCircle) return;
                }
        }

        public static void GoopTransformExit()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.goopTransformDepth > 0) plugin.goopTransformDepth--;
        }

        private static class GoopTransformScope
        {
            public static void CirclePrefix(DeadlyDeadlyGoopManager __instance,
                Vector2 __0, float __1, MethodBase __originalMethod, out int? __state)
            {
                EtgMultiplayerPlugin plugin = Instance;
                __state = plugin == null ? (int?)null : plugin.goopTransformDepth;
                GoopTransformCirclePrefix(__instance, __0, __1, __originalMethod);
            }

            public static void LinePrefix(out int? __state)
            {
                EtgMultiplayerPlugin plugin = Instance;
                __state = plugin == null ? (int?)null : plugin.goopTransformDepth;
                GoopTransformPrefix();
            }

            public static Exception Finalizer(int? __state, Exception __exception)
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null && __state.HasValue) plugin.goopTransformDepth = __state.Value;
                return __exception;
            }
        }

        // ④ AddGoopPoints: the beam floor.  The depth it opens is what lets the AddGoopedPosition
        // postfix publish the per-cell adds the bitmap produced; the gate runs once here, so a client
        // replay of the same call does not count every inner add.
        public static void GoopAddPointsPrefix(DeadlyDeadlyGoopManager __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            if (plugin.goopAddPointsDepth++ == 0)
                plugin.goopAddPointsAuthority = GoopCellCaptureGate(plugin);
            if (plugin.goopAddPointsAuthority) plugin.goopNativeCellAddPointsCalls++;
        }

        public static void GoopAddPointsPostfix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            if (plugin.goopAddPointsDepth > 0 && --plugin.goopAddPointsDepth == 0)
                plugin.goopAddPointsAuthority = false;
        }

        public static Exception GoopAddPointsFinalizer(Exception __exception)
        {
            GoopAddPointsPostfix();
            return __exception;
        }

        public struct GoopAddObservation
        {
            internal bool entered, active, created, hasBefore, ownershipChanged;
            internal bool replayHandled, replayBlocked;
            internal float priorBurnRemaining;
            internal DeadlyDeadlyGoopManager.GoopPositionData refreshed;
            internal GoopNativeAddRefresh before;
        }

        private GoopAddObservation goopAddObservation;
        private static class GoopAddObservationHook { internal static bool installed; }

        public static IEnumerable<CodeInstruction> GoopObserveAddTranspiler(IEnumerable<CodeInstruction> original)
        {
            List<CodeInstruction> body = new List<CodeInstruction>(original);
            FieldInfo cells = AccessTools.Field(typeof(DeadlyDeadlyGoopManager), "m_goopedCells");
            MethodInfo add = cells == null ? null : cells.FieldType.GetMethod("Add");
            MethodInfo read = cells == null ? null : cells.FieldType.GetMethod("get_Item");
            int creation = -1, refresh = -1;
            for (int index = 0; add != null && read != null && index < body.Count; index++)
            {
                if (body[index].Calls(add))
                {
                    if (creation >= 0) { creation = -1; break; }
                    creation = index;
                }
                else if (creation >= 0 && refresh < 0 && body[index].Calls(read)) refresh = index;
            }
            GoopAddObservationHook.installed = creation >= 0 && refresh > creation;
            if (!GoopAddObservationHook.installed) return body;
            Type plugin = typeof(EtgMultiplayerPlugin);
            body.Insert(refresh + 1, new CodeInstruction(OpCodes.Dup));
            body.Insert(refresh + 2, new CodeInstruction(OpCodes.Call, AccessTools.Method(plugin, "GoopObserveAddRefresh")));
            body.Insert(creation + 1, new CodeInstruction(OpCodes.Call, AccessTools.Method(plugin, "GoopObserveAddCreation")));
            return body;
        }

        public static void GoopObserveAddCreation()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.goopAddObservation.active) plugin.goopAddObservation.created = true;
        }

        public static void GoopObserveAddRefresh(DeadlyDeadlyGoopManager.GoopPositionData cell)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.goopAddObservation.active) return;
            plugin.goopAddObservation.refreshed = cell;
            if (plugin.hosting)
                plugin.goopAddObservation.hasBefore = GoopReadAddRefresh(cell, out plugin.goopAddObservation.before);
            if (cell != null && cell.IsOnFire)
                // The native add resets a positive clock even if LateUpdate has not
                // yet cleared the fire bit below fade. Its post-state is not evidence.
                plugin.goopAddObservation.priorBurnRemaining = cell.remainingLifespan;
        }

        public static bool GoopAddPositionPrefix(DeadlyDeadlyGoopManager __instance, IntVector2 __0,
            out GoopAddObservation __state)
        {
            __state = default(GoopAddObservation);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return true;
            // Run both ordering gates here: a superseded write is terminal,
            // unlike a native refusal. Independent Harmony prefixes can skip one another.
            if (plugin.goopApplyingCreation && (!GoopCausalAddPrefix(__0)
                || GoopTransformTiming.HasBurnAtOrAfter(plugin, __0, plugin.goopApplyingOpId)))
            {
                plugin.goopAddObservation.replayHandled = true;
                return false;
            }
            plugin.goopAddPositionDepth++;
            // Plain client adds need the same write witness as timed oil adds: a
            // skipped native call can leave a pre-existing cell at this position.
            __state = plugin.goopAddObservation;
            __state.entered = true;
            plugin.goopAddObservation = new GoopAddObservation {
                active = plugin.goopApplyingCreation || GoopCellAuthorityHost(plugin) };
            return true;
        }

        private struct GoopCellRefreshKey : IEquatable<GoopCellRefreshKey>
        {
            public int managerId;
            public int x;
            public int y;

            public bool Equals(GoopCellRefreshKey other)
            {
                return managerId == other.managerId && x == other.x && y == other.y;
            }

            public override int GetHashCode()
            {
                return ((managerId * 397) ^ x) * 397 ^ y;
            }
        }

        private readonly Dictionary<GoopCellRefreshKey, float> goopCellRefreshSentAt =
            new Dictionary<GoopCellRefreshKey, float>();
        private readonly Queue<KeyValuePair<GoopCellRefreshKey, float>> goopCellRefreshExpiry =
            new Queue<KeyValuePair<GoopCellRefreshKey, float>>();
        private const float GoopCellRefreshCooldownSeconds = 0.15f;

        private bool ShouldThrottleGoopCellRefresh(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            if (manager == null) return false;
            float now = Time.unscaledTime;
            GoopCellRefreshKey key = new GoopCellRefreshKey
            {
                managerId = manager.GetInstanceID(),
                x = cell.x,
                y = cell.y
            };
            float lastAt;
            if (goopCellRefreshSentAt.TryGetValue(key, out lastAt)
                && now - lastAt < GoopCellRefreshCooldownSeconds)
            {
                return true;
            }
            while (goopCellRefreshExpiry.Count > 0 && now - goopCellRefreshExpiry.Peek().Value >= GoopCellRefreshCooldownSeconds)
            {
                KeyValuePair<GoopCellRefreshKey, float> expired = goopCellRefreshExpiry.Dequeue();
                float current;
                if (goopCellRefreshSentAt.TryGetValue(expired.Key, out current) && current == expired.Value)
                    goopCellRefreshSentAt.Remove(expired.Key);
            }
            goopCellRefreshSentAt[key] = now;
            goopCellRefreshExpiry.Enqueue(new KeyValuePair<GoopCellRefreshKey, float>(key, now));
            return false;
        }

        public static void GoopAddPositionPostfix(DeadlyDeadlyGoopManager __instance,
            IntVector2 __0, float __1, bool __2, int __3, int __4, GoopAddObservation __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !__state.entered) return;
            if (plugin.goopAddObservation.created || plugin.goopAddObservation.refreshed != null)
                plugin.TrackFriendlyGoopCellAdd(__instance, __0);
            GoopAddObservation observation = plugin.goopAddObservation;
            plugin.goopAddObservation = __state;
            if (plugin.goopApplyingCreation)
            {
                if (observation.created || observation.refreshed != null)
                    plugin.goopAddObservation.replayHandled = true;
                else
                {
                    // Shapes can also hit walls or permanent cells. Only a replaceable
                    // foreign owner still occupying the target proves a missed overwrite.
                    DeadlyDeadlyGoopManager owner;
                    DeadlyDeadlyGoopManager.GoopPositionData old;
                    if (DeadlyDeadlyGoopManager.allGoopPositionMap.TryGetValue(__0, out owner)
                        && owner != __instance && owner.m_goopedCells.TryGetValue(__0, out old) && !old.eternal)
                        plugin.goopAddObservation.replayBlocked = true;
                }
            }
            bool observedAdd = plugin.goopApplyingCreation && plugin.goopTransformTiming.manager != null;
            if (!plugin.hosting && !observedAdd)
            {
                // A plain creation supersedes a locally expired burn, even if the
                // new terrain belongs to another manager at this coordinate.
                if (plugin.goopApplyingCreation && plugin.goopCellBurns.ContainsKey(__0)
                    && plugin.GoopNativeCellExists(__instance, __0))
                    GoopTransformTiming.RetireBurn(plugin, __instance, __0);
                if (plugin.goopAddPositionDepth > 0) plugin.goopAddPositionDepth--;
                return;
            }
            ulong changedAtId = 0;
            try
            {
                if (observedAdd)
                {
                    plugin.goopTransformTiming.FinishBurnRefresh(plugin, __instance, __0, observation);
                    return;
                }
                bool oil = observation.refreshed != null && !__instance.goopDefinition.usesLifespan
                    && __instance.goopDefinition.ignitionChangesLifetime;
                bool burnRefresh = oil && observation.refreshed.IsOnFire && observation.refreshed.remainingLifespan > 0f;
                if (oil && plugin.goopPrimitiveDepth > 0)
                {
                    if (burnRefresh) plugin.goopPrimitiveBurnRefresh = true;
                    // Ignition, native cap and add tick round independently. LateUpdate
                    // clears the fire bit below fade, then native add restores eternal
                    // oil, so only the pre-write sample still holds that faded clock.
                    float prior = burnRefresh ? observation.priorBurnRemaining : observation.before.remainingLifespan;
                    float fade = SanitizeGoopFadePeriod(__instance.goopDefinition);
                    const float margin = 2f / GoopWire.TicksPerSecond;
                    bool ambiguous = burnRefresh ? prior > 0f && prior != observation.refreshed.remainingLifespan
                        : observation.hasBefore && !observation.refreshed.IsOnFire && prior >= fade - margin;
                    if (ambiguous && prior <= fade + margin && __1 >= 0f && __1 <= 1f)
                        plugin.goopPrimitiveBurnEvidence.Add(new GoopPrimitiveBurnOutcome {
                            cell = __0, fraction = __1, refreshed = burnRefresh
                        });
                }
                bool fromAddPoints = plugin.goopAddPointsDepth > 0;
                bool fromTimedRect = !fromAddPoints && ReferenceEquals(goopTimedRectScope, __instance);
                if (observation.active && plugin.goopPrimitiveDepth > 0 && !plugin.goopPrimitiveChanged)
                    plugin.goopPrimitiveChanged = GoopAddChanged(ref observation);
                if (!fromAddPoints && !fromTimedRect)
                {
                    // An add reached from one of the five primitives: the area op that made the call
                    // already carries this cell, so it is excluded.  Counted only for the host's own
                    // authoritative calls, so replaying an area op on a client does not inflate it.
                    if (GoopCellAuthorityHost(plugin)) plugin.goopCellNestedAddPos++;
                    // Standalone native refreshes have no enclosing area op.
                    if (plugin.goopPrimitiveDepth == 0 && observation.active && GoopAddChanged(ref observation))
                        plugin.NoteGoopUnjournaledMutation(__instance);
                    return;
                }
                if (fromAddPoints)
                {
                    if (!plugin.goopAddPointsAuthority) return;
                }
                else if (!GoopCellCaptureGate(plugin)) return;
                if (!observation.active || !GoopAddChanged(ref observation)) return;
                changedAtId = plugin.nextGoopOpId;
                plugin.goopNativeCellAdds++;
                // The module's only AddGoopPoints caller (BasicBeamController::HandleGoopFrame) hands
                // the native entry the literal (fraction, false, -1, -1).  Anything else is not the
                // shape this kind was defined for, so it is refused loudly instead of guessed at.
                if (__2 || __3 != -1 || __4 != -1)
                {
                    plugin.goopCellAddArgs++;
                    if (plugin.goopCellAddArgs <= 3 || plugin.goopCellAddArgs % 50 == 0)
                        plugin.LogBoth("Goop AddCell refused: unexpected AddGoopedPosition arguments"
                            + " fraction=" + __1 + " suppress=" + __2
                            + " source=" + __3 + " frame=" + __4
                            + " (n=" + plugin.goopCellAddArgs + ")");
                    return;
                }
                if (fromAddPoints && !(__1 >= 0f && __1 <= 1f))
                {
                    plugin.goopCellAddArgs++;
                    return;
                }
                // GoopAddChanged already dropped no-ops. Each real burn reset moves
                // the fade deadline, including the last write inside the cooldown.
                if (!burnRefresh && !observation.ownershipChanged && observation.refreshed != null
                    && plugin.ShouldThrottleGoopCellRefresh(__instance, __0)) return;
                GoopRecordCell(plugin, __instance, GoopWire.OpAddCell, __0.x, __0.y, __1, burnRefresh);
            }
            finally
            {
                if (plugin.goopAddPositionDepth > 0) plugin.goopAddPositionDepth--;
                // A cooldown or rejected publication must not hide the write.
                // A successful GoopAppend already advanced the revision.
                if (changedAtId != 0 && changedAtId == plugin.nextGoopOpId)
                    plugin.NoteGoopUnjournaledMutation(__instance);
            }
        }

        private static bool GoopAddChanged(ref GoopAddObservation observation)
        {
            if (observation.created || observation.ownershipChanged || !GoopAddObservationHook.installed) return true;
            if (observation.refreshed == null) return false;
            GoopNativeAddRefresh after;
            return !observation.hasBefore || !GoopReadAddRefresh(observation.refreshed, out after)
                || !observation.before.SameAs(ref after);
        }

        private static class GoopAddPositionScope
        {
            public static bool Prefix(DeadlyDeadlyGoopManager __instance, IntVector2 __0, out GoopAddObservation __state)
            {
                return GoopAddPositionPrefix(__instance, __0, out __state);
            }

            public static void Postfix(DeadlyDeadlyGoopManager __instance, IntVector2 __0, float __1,
                bool __2, int __3, int __4, ref GoopAddObservation __state)
            {
                GoopAddObservation previous = __state;
                __state.entered = false;
                GoopAddPositionPostfix(__instance, __0, __1, __2, __3, __4, previous);
            }

            public static Exception Finalizer(GoopAddObservation __state, Exception __exception)
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null && __state.entered && plugin.goopAddPositionDepth > 0)
                {
                    plugin.goopAddObservation = __state;
                    plugin.goopAddPositionDepth--;
                }
                return __exception;
            }
        }

        // ② RemoveGoopedPosition: decay/expiry (LateUpdate removes through the List overload, which
        // loops this single-cell one), plus everything else that clears cells.  The pre-state decides
        // between "the host really dropped a cell" and "a parent entry this op family already covers".
        public static void GoopRemovePositionPrefix(DeadlyDeadlyGoopManager __instance, IntVector2 __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            plugin.goopRemoveCellPublishable = false;
            if (!GoopCellCaptureGate(plugin)) return;
            plugin.goopNativeCellRemoves++;
            if (plugin.goopAddPositionDepth > 0)
            {
                // The parent add publishes for the incoming manager, not the
                // displaced owner. Invalidate the latter even if no op follows.
                plugin.NoteGoopCutManagerMutation(__instance);
                plugin.goopCellRmReadd++;
                return;
            }
            if (plugin.goopPrimitiveDepth > 0)
            {
                plugin.goopCellRmOp4++;
                bool primitiveExists, primitiveOnFire;
                if (!plugin.goopPrimitiveChanged && (!plugin.GoopNativeCellState(__instance, __0,
                    out primitiveExists, out primitiveOnFire) || primitiveExists)) plugin.goopPrimitiveChanged = true;
                return;
            }
            if (plugin.goopForceClearDepth > 0)
            {
                plugin.goopCellRmForceClear++;
                if (!plugin.goopForceClearPublishable)
                {
                    bool fcExists, fcOnFire;
                    if (!plugin.GoopNativeCellState(__instance, __0, out fcExists, out fcOnFire) || fcExists)
                        plugin.goopForceClearPublishable = true;
                }
                return;
            }
            bool exists, onFire;
            if (!plugin.GoopNativeCellState(__instance, __0, out exists, out onFire))
            {
                // The native map could not be read (adapter unsupported), so the removal cannot be
                // attributed; it is still authoritative terrain news, published and counted here.
                plugin.goopCellRmOther++;
                plugin.goopRemoveCellPublishable = true;
                return;
            }
            if (!exists) { plugin.goopCellRmAbsent++; return; }
            plugin.goopRemoveCellPublishable = true;
        }

        public static void GoopRemovePositionPostfix(DeadlyDeadlyGoopManager __instance, IntVector2 __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            plugin.TrackFriendlyGoopCellRemove(__instance, __0);
            // LateUpdate can erase the native cell between two drains. Only an
            // authoritative removal retires its pending burn (including force-clear).
            if (plugin.applyingNetworkGoop && plugin.goopCellBurns.Count != 0)
                GoopTransformTiming.RetireBurn(plugin, __instance, __0);
            if (plugin.goopTransformOwners.Count != 0 && !plugin.GoopNativeCellExists(__instance, __0))
                plugin.goopTransformOwners.Remove(__0);
            if (!plugin.goopRemoveCellPublishable) return;
            plugin.goopRemoveCellPublishable = false;
            // A removal burst the journal cannot carry is the case the proactive snapshot offer exists
            // for (TickGoop); counted here so the run table can name the exclusion instead of it
            // looking like a missing publish.
            if (plugin.goopJournal.Count >= GoopJournalCapacity + GoopJournalPruneSlack)
                plugin.goopCellRmBulkSnapshot++;
            GoopRecordCell(plugin, __instance, GoopWire.OpRemoveCell, __0.x, __0.y, 0f);
        }

        // ③ ForceClearGoopsInCell: a static entry that walks every manager and removes the cells its
        // argument maps to (the shipping IL; the old adapter comment said "effect only" and is fixed
        // with this ticket).  One native call is one op: replaying the same call reproduces the set.
        public static void GoopForceClearPrefix(IntVector2 __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            plugin.goopForceClearDepth++;
            bool allowed = GoopCellCaptureGate(plugin);
            plugin.goopForceClearPublishable = false;
            if (allowed) plugin.goopNativeCellForceClears++;
        }

        public static void GoopForceClearPostfix(IntVector2 __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            try
            {
                if (!plugin.goopForceClearPublishable) return;
                plugin.goopForceClearPublishable = false;
                GoopRecordCell(plugin, null, GoopWire.OpForceClearCell, __0.x, __0.y, 0f);
            }
            finally
            {
                if (plugin.goopForceClearDepth > 0) plugin.goopForceClearDepth--;
            }
        }

        private static class GoopForceClearScope
        {
            public static void Prefix(IntVector2 __0, out int? __state)
            {
                EtgMultiplayerPlugin plugin = Instance;
                __state = plugin == null ? (int?)null : plugin.goopForceClearDepth;
                GoopForceClearPrefix(__0);
            }

            public static void Postfix(IntVector2 __0)
            {
                EtgMultiplayerPlugin.GoopForceClearPostfix(__0);
            }

            public static Exception Finalizer(int? __state, Exception __exception)
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null && __state.HasValue)
                {
                    plugin.goopForceClearDepth = __state.Value;
                    if (__state.Value == 0) plugin.goopForceClearPublishable = false;
                }
                return __exception;
            }
        }

        // ① IgniteCell: the per-cell entry (LateUpdate spread/self ignition and the re-add of a
        // burning cell).  Only a real transition is published: a cell that is absent was not lit,
        // and a cell already burning does not change.  The pre-state is read before the body runs;
        // the postfix publishes if this call decided to.
        public static void GoopIgniteCellPrefix(DeadlyDeadlyGoopManager __instance, IntVector2 __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            plugin.goopIgniteCellPublishable = false;
            if (!GoopCellCaptureGate(plugin)) return;
            plugin.goopNativeCellIgnites++;
            if (plugin.goopPrimitiveDepth > 0) { plugin.goopCellNestedPrim++; return; }
            if (plugin.goopTransformDepth > 0) { plugin.goopCellNestedTransform++; return; }
            if (plugin.goopAddPositionDepth > 0) { plugin.goopCellNestedAddPos++; return; }
            if (plugin.goopAddPointsDepth > 0) { plugin.goopCellNestedAddPos++; return; }
            GoopDefinition definition = __instance == null ? null : __instance.goopDefinition;
            if (definition != null && !definition.CanBeIgnited) return;
            bool exists, onFire;
            if (plugin.GoopNativeCellState(__instance, __0, out exists, out onFire))
            {
                if (!exists) return;
                if (onFire) { plugin.goopCellDedupe++; return; }
            }
            plugin.goopIgniteCellPublishable = true;
        }

        // #254 PREREG §7: the positive control is injected on the host, gated by an env var read once
        // at class load.  Unset means this method is never entered and the run is byte-for-byte the
        // shipped behaviour (the negative control).
        //
        // R1 correction (plan §10.4): a floor's first rooms can have no manager that owns a single goop
        // cell, so an attempt that injected nothing must NOT end the sampling.  Only the successful
        // branch sets `goopCellSelfTestDone`; a failed attempt retries every
        // `GoopCellSelfTestRetryTicks` frames.
        //
        // R2 (PREREG v1.5): that retry is bounded per floor.  The first attempt of each floor logs
        // `:injRetry`, every 100th attempt logs `:injRetry100`, and when the floor's budget is spent
        // the floor stops with one `:injRetryCap` line; the next floor starts a fresh budget.  The
        // log cannot be flooded by a cell-less stretch and the sampling cannot spin for a whole run.
        private void MaybeRunGoopCellCaptureSelfTest()
        {
            if (!GoopCellSelfTestEnabled || goopCellSelfTestDone) return;
            if (!hosting || !sessionStarted || hostFloorCounter <= 0) return;
            if (GameManager.Instance == null || GameManager.Instance.IsLoadingLevel) return;
            if (goopCellSelfTestFloor != hostFloorCounter)
            {
                goopCellSelfTestFloor = hostFloorCounter;
                goopCellSelfTestFloorAttempts = 0;
                goopCellSelfTestRetryAt = 0u;
            }
            if (goopCellSelfTestFloorAttempts >= GoopCellSelfTestAttemptCap) return;
            if (goopSelfTestFrame < goopCellSelfTestRetryAt) return;
            goopCellSelfTestFloorAttempts++;
            goopCellSelfTestAttempts++;
            if (goopCellSelfTestFloorAttempts == 1)
            {
                LogBoth("Goop capture selftest :injRetry floor=" + hostFloorCounter
                    + " attempt=1 injected nothing (no goop manager with cells yet); retrying every "
                    + GoopCellSelfTestRetryTicks + " ticks, cap " + GoopCellSelfTestAttemptCap
                    + " attempts on this floor");
            }
            else if (goopCellSelfTestFloorAttempts % 100 == 0)
            {
                LogBoth("Goop capture selftest :injRetry100 floor=" + hostFloorCounter
                    + " attempts=" + goopCellSelfTestFloorAttempts);
            }
            bool injected = RunGoopCellCaptureSelfTest();
            if (injected)
            {
                goopCellSelfTestDone = true;
                return;
            }
            goopCellSelfTestRetryAt = goopSelfTestFrame + GoopCellSelfTestRetryTicks;
            if (goopCellSelfTestFloorAttempts >= GoopCellSelfTestAttemptCap)
            {
                LogBoth("Goop capture selftest :injRetryCap floor=" + hostFloorCounter
                    + " attempts=" + goopCellSelfTestFloorAttempts
                    + " injected nothing; stopping on this floor");
            }
        }

        // Per-attempt detail is only worth a line on the same cadence as the retry counters; without
        // this a cell-less stretch produced one "injected=0" line per attempt (462 measured).
        private bool SelfTestAttemptShouldLog()
        {
            return goopCellSelfTestFloorAttempts == 1 || goopCellSelfTestFloorAttempts % 100 == 0;
        }

        // Only a common receipt can trim retained ops. A gap BEFORE the
        // journal is different: it is snapshot-only for each uncovered peer,
        // not a reason to hold back the live suffix (even an Applied can be lost).
        private void PrepareGoopLiveBatch()
        {
            ulong common = ulong.MaxValue;
            ulong first = goopDeferredLiveFrom == 0 ? 0UL : goopJournal[0].opId;
            ulong lostThrough = first > goopDeferredLiveFrom ? first - 1UL : 0UL;
            goopLiveDebtPending = false;
            foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
            {
                Peer peer = pair.Value;
                int slot = peer.assignedSlot;
                if (slot <= 0 || slot >= goopLiveCoverage.Length) continue;
                GoopLiveCoverage state = goopLiveCoverage[slot];
                state.Bind(peer, GoopTransferFloor);
                common = Math.Min(common, state.confirmed);
                if (lostThrough > state.confirmed) state.debtThrough = Math.Max(state.debtThrough, lostThrough);
                goopLiveCoverage[slot] = state;
                if (state.debtThrough == 0) continue;
                // Retry even on an otherwise quiet floor after refusal, expiry
                // or a cut which was pinned too early to cover the whole gap.
                goopLiveDebtPending = true;
                if (goopNativeAdapterReady && goopCutStage == GoopCutStageIdle
                    && (!goopHostRequests[slot].hasBaseline || !goopHostRequests[slot].freshCut)
                    && Time.unscaledTime - goopBaselineServedAt >= GoopBaselineServedWindowSeconds
                    && CanOpenBaselineTransfers(peer))
                    NoteGoopHostRequest(peer, (ushort)GoopTransferFloor, (uint)Math.Min(state.confirmed, uint.MaxValue),
                        GoopWire.RequestWantBaseline, true, true, false, false);
            }
            if (common == ulong.MaxValue) common = 0;
            while (goopBatchSent < goopBatch.Count && goopBatch[goopBatchSent].opId <= common)
            {
                goopBatch[goopBatchSent].Release(goopFreeCells);
                goopBatch[goopBatchSent++] = null;
            }
            if (goopDeferredLiveFrom == 0) return;
            goopDeferredLiveFrom = Math.Max(first, Math.Max(goopDeferredLiveFrom, common + 1UL));
            if (goopDeferredLiveFrom < nextGoopOpId) goopFlushAt = Time.unscaledTime;
            // Refill from the exact uncovered suffix. Stop at the hard bound,
            // even if the cut journal temporarily holds twice its normal size.
            while (goopDeferredLiveFrom < nextGoopOpId && goopBatch.Count < GoopLiveLimit)
            {
                GoopOp record = goopJournal[(int)(goopDeferredLiveFrom - first)];
                record.references++;
                goopBatch.Add(record);
                goopDeferredLiveFrom++;
            }
            if (goopDeferredLiveFrom >= nextGoopOpId) goopDeferredLiveFrom = 0;
        }

        private int GoopLiveBudget(int pending)
        {
            if (pending <= GoopJournalCapacity / 4 || goopReplayJobActive || goopSettleJobActive
                || goopResendQueue.Count != 0) return GoopLiveDatagramsPerFrame;
            for (int i = 1; i < goopHostRequests.Length; i++)
                if (goopHostRequests[i].hasReplay || goopHostRequests[i].hasSettle)
                    return GoopLiveDatagramsPerFrame;
            return GoopLiveDatagramsPerFrame + 2;
        }

        // Ops keep capture order. The live and resend lanes together never
        // schedule more than four 14-record datagrams in a frame.
        private void TickGoop()
        {
            goopSelfTestFrame++;
            // #256: flush the bounded request-log ring outside the receive pump.
            FlushGoopPendingLogLines();
            CheckGoopRepairResidual();
            MaybeRunGoopCellCaptureSelfTest();
            TickGoopDefinitions();
            if (pendingGoopOps.Count != 0) DrainReceivedGoopOps();
            TickGoopPostBurstConvergence();
            if (hosting && sessionStarted)
            {
                TickGoopWatermark();
                if (goopBatch.Count != 0 || goopDeferredLiveFrom != 0 || goopLiveDebtPending) PrepareGoopLiveBatch();
            }
            bool flushDue = goopFlushAt >= 0f && Time.unscaledTime >= goopFlushAt;
            // A paced flush continues on the frames after it started: the batch's ids are already in
            // the journal (GoopRecord), so the rest of the burst is replayable while it is still going
            // out, and the receivers see a bounded number of op datagrams per frame instead of the
            // whole burst in one.
            if (goopBatchSent > 0) flushDue = true;
            if (!flushDue) return;
            goopFlushAt = -1f;
            if (goopBatch.Count == 0) { goopBatchSent = 0; return; }
            if (hosting && sessionStarted)
            {
                // Plan 7.3 by construction: a burst bigger than the journal cannot be followed by
                // any receiver from the ops alone, and a receiver that silently resolves the gap is
                // not converged - it is missing real terrain.  Measured: one item's own line laid
                // 1000 cells in one flush against a 512-op journal, and peers ended up holding none
                // of them while asking nothing further.  The real cells are therefore offered
                // without waiting to be asked, throttled so a goop-heavy stretch cannot turn into a
                // baseline storm.
                int pendingOps = goopBatch.Count - goopBatchSent;
                if (pendingOps > GoopJournalCapacity
                    && Time.unscaledTime - goopBaselineProactiveAt >= GoopBaselineProactiveSeconds)
                {
                    goopBaselineProactiveAt = Time.unscaledTime;
                    goopBaselineProactiveOffers++;
                    LogBoth("Goop backlog of " + pendingOps + " ops exceeds the journal ("
                        + GoopJournalCapacity + "): offering the real cells to every peer");
                    QueueGoopProactiveCutOffer();
                }
                // Round 3: paced.  A floor-start burst used to go out as 10-70 datagrams inside one
                // frame; the receivers are still loading their floor then, their receive pump is past
                // its soft deadline and its bounded backlog is full, and the overflow path DROPS what
                // arrives next - measured on the boss floor (run 20260921-010842-859) as three clients
                // missing the same ids at the same moment (`gap570`, `gl17`, `applied` frozen while
                // `recv` grew by 13k) and differing from the host by the same 192 cells afterwards.
                int datagrams = 0;
                int budget = GoopLiveBudget(pendingOps);
                while (goopBatchSent < goopBatch.Count && datagrams < budget)
                {
                    int count = Math.Min(GoopWire.MaxOpsPerMessage, goopBatch.Count - goopBatchSent);
                    goopSequence++;
                    // Broadcast wraps the inner packet synchronously. Replay
                    // packets may outlive this call and never use this cache.
                    bool needsCut;
                    byte[] packet = BuildGoopOps(goopBatch, goopBatchSent, count, goopSequence, false,
                        out needsCut, null, goopLiveBuffers);
                    if (packet != null) BroadcastWorldPacket(packet);
                    for (int index = goopBatchSent; index < goopBatchSent + count; index++)
                    {
                        goopBatch[index].Release(goopFreeCells);
                        goopBatch[index] = null;
                    }
                    goopBatchSent += count;
                    datagrams++;
                }
                if (goopBatchSent > 0 && goopBatchSent < goopBatch.Count) goopLiveFlushPaced++;
            }
            if (goopBatchSent >= goopBatch.Count)
            {
                goopBatch.Clear();
                goopBatchSent = 0;
            }
            else if (goopBatchSent >= GoopJournalCapacity && goopBatchSent >= goopBatch.Count / 2)
            {
                goopBatch.RemoveRange(0, goopBatchSent);
                goopBatchSent = 0;
                goopFlushAt = Time.unscaledTime;
            }
        }

        private readonly List<GoopOpWire> goopOpWireScratch = new List<GoopOpWire>(64);
        private const uint GoopMinimumLiveTicks = 1u;

        private byte[] BuildGoopOps(List<GoopOp> ops, int start, int count, uint sequence, bool replay)
        {
            bool needsCut;
            return BuildGoopOps(ops, start, count, sequence, replay, out needsCut);
        }

        private byte[] BuildGoopOps(List<GoopOp> ops, int start, int count, uint sequence, bool replay,
            out bool needsCut, Peer requester = null, byte[][] liveBuffers = null)
        {
            needsCut = false;
            List<GoopOpWire> wire = goopOpWireScratch;
            wire.Clear();
            for (int i = start; i < start + count; i++)
            {
                GoopOp op = ops[i];
                GoopOpWire entry = new GoopOpWire();
                entry.opId = op.opId;
                entry.tick = op.tick;
                entry.definitionIndex = op.definitionIndex;
                entry.sourceCauseId = op.sourceCauseId;
                entry.suppressSplashes = op.suppressSplashes;
                entry.friendlySource = op.friendlySource;
                entry.kind = op.op;
                entry.ax = op.ax; entry.ay = op.ay; entry.bx = op.bx; entry.by = op.by; entry.cx = op.cx;
                uint remaining = RemainingTicks(op.recordedAt, op.lifespanSeconds);
                // One op cannot describe a spent seed and distinct later visits.
                // Never settle this ID or extend the seed to the tail's deadline.
                // The final ID may never be followed by a gap. Retain its repair
                // separately from the best-effort proactive backlog offer.
                if (remaining <= (replay ? 0u : GoopMinimumLiveTicks) && op.MayHaveChargeTail)
                {
                    needsCut = true;
                    if (!replay || requester != null) QueueGoopChargeRepair(op, requester);
                    continue;
                }
                // A live packet can be consumed before Unity starts the seed.
                // Remember its recipients now, but only repair a genuinely late
                // start. An ordinary yield after the first advance is not a start.
                if (op.pendingFloodStarts != 0 && remaining != GoopWire.EternalRemainingTicks
                    && (!replay || requester != null))
                    QueueGoopChargeRepair(op, requester, provisional: true);
                // The validator reserves zero for replay. Live transforms with less than
                // one complete tick left (RemainingTicks rounds up) use the same spent
                // marker as expired ones; the receiver must not restart the native timer.
                entry.remainingTicks = replay ? remaining : Math.Max(GoopMinimumLiveTicks, remaining);
                // Eternal oil has no terrain clock. Use its otherwise eternal remainder
                // for the refreshed burn. Keep one tick even on replay: zero settles the
                // whole shape and would discard any unlit oil the same add created.
                if (op.burnRefreshSeconds > 0f)
                    entry.remainingTicks = Math.Max(GoopMinimumLiveTicks, RemainingTicks(op.recordedAt, op.burnRefreshSeconds));
                wire.Add(entry);
            }
            return wire.Count == 0 ? null : GoopWire.BuildOps(wire, sequence, goopHostTick, replay, ProtocolRevision, liveBuffers);
        }

        // Remaining lifetime as the receiver will need it: a replay must hand over
        // the *real* remainder in scaled game time (matching DeadlyDeadlyGoopManager.LateUpdate,
        // which decrements remainingLifespan by BraveTime.DeltaTime and skips paused/timeScale<=0 frames).
        private uint RemainingTicks(float recordedAt, float lifespanSeconds)
        {
            if (lifespanSeconds == float.MaxValue) return GoopWire.EternalRemainingTicks;
            float remaining = recordedAt + lifespanSeconds - BraveTime.ScaledTimeSinceStartup;
            if (float.IsNaN(remaining) || float.IsInfinity(remaining) || remaining <= 0f)
                return GoopWire.MissingRemainingTicks;
            double ticks = remaining * GoopWire.TicksPerSecond;
            if (ticks >= GoopWire.EternalRemainingTicks - 1u) return GoopWire.EternalRemainingTicks - 1u;
            return (uint)ticks + 1u;
        }

        // ---- client replay ----

        private int goopOpsAreaOutOfRangeLogs;
        private const int MaxGoopOpsAreaOutOfRangeLogs = 8;

        private static void LogGoopOpsAreaOutOfRange(string source, byte kind, ulong opId, float ax, float ay, int length)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.goopOpsAreaOutOfRangeLogs >= MaxGoopOpsAreaOutOfRangeLogs) return;
            plugin.goopOpsAreaOutOfRangeLogs++;
            plugin.LogBoth("Goop ops AreaOutOfRange: source=" + source + " kind=" + kind
                + " opId=" + opId + " ax=" + ax.ToString("G9", System.Globalization.CultureInfo.InvariantCulture)
                + " ay=" + ay.ToString("G9", System.Globalization.CultureInfo.InvariantCulture)
                + " len=" + length);
        }

        private void HandleGoopOps(byte[] packet)
        {
            if (!IsClient) return;
            uint sequence;
            GoopWireError error;
            if (!GoopWire.TryReadOpsInto(packet, ProtocolRevision, null, receivedGoopOps, out sequence, out error))
            {
                int packetLen = packet == null ? 0 : packet.Length;
                goopInvalidDrops++;
                if (error == GoopWireError.AreaOutOfRange)
                {
                    GoopWireError diagError;
                    byte failedKind;
                    ulong failedOpId;
                    float failedAx, failedAy;
                    GoopWire.ValidateOpsRange(packet, 0, packetLen, ProtocolRevision, null,
                        out diagError, out failedKind, out failedOpId, out failedAx, out failedAy);
                    LogGoopOpsAreaOutOfRange("handler", failedKind, failedOpId, failedAx, failedAy, packetLen);
                }
                else if (goopInvalidDrops <= 3)
                    LogBoth("Goop ops refused: " + error + " (len=" + packetLen + ")");
                return;
            }
            // The staleness filter is per stream.  A replay datagram is numbered from the same counter
            // as a live one and is drained two per frame, so a live flush - sent the moment it is
            // produced - routinely overtakes the replay that carries an older sequence.  Dropping the
            // whole replay as "old" is how the settle bands and the journal resends were silently
            // discarded (measured on the boss floor: `sk1700` markers sent, `exp473` settled,
            // `dup1316`), which is why the cut crawled to 59 instead of jumping to the journal's
            // boundary on the first answer.  What makes a replay safe is the per-op id, not the
            // sequence, so the check stays only for live traffic, where reordering is the thing it
            // protects against.
            bool replay = packet.Length > GoopWire.OpsFlagsOffset
                && packet[GoopWire.OpsFlagsOffset] == GoopWire.OpsFlagReplay;
            if (!replay)
            {
                uint advance = unchecked(sequence - appliedGoopSequence);
                if (hasAppliedGoopSequence && (advance == 0 || advance >= 0x80000000u))
                { goopStaleDatagramDrops++; return; }
                appliedGoopSequence = sequence;
                hasAppliedGoopSequence = true;
            }
            goopClock.Observe(sequence, GoopWire.ReadUInt32(packet, 12));
            int excess = pendingGoopOps.Count + receivedGoopOps.Count - GoopJournalCapacity;
            if (excess > 0)
            {
                for (int index = 0; index < excess; index++) pendingGoopOps.Dequeue();
                if (!goopSnapshotRequired)
                {
                    goopSnapshotRequired = true;
                    RequestGoopBaseline("receive-capacity");
                }
            }
            float admittedAt = BraveTime.ScaledTimeSinceStartup;
            for (int index = 0; index < receivedGoopOps.Count; index++)
                pendingGoopOps.Enqueue(new PendingGoopOp { op = receivedGoopOps[index], replay = replay, admittedAt = admittedAt });
            goopOpsReceived += receivedGoopOps.Count;
        }

        private void DrainReceivedGoopOps()
        {
            int managers = StaticReferenceManager.AllGoops != null ? StaticReferenceManager.AllGoops.Count : 0;
            float now = BraveTime.ScaledTimeSinceStartup;
            for (int index = 0; index < GoopReceiveOpsPerFrame && pendingGoopOps.Count != 0; index++)
            {
                PendingGoopOp pending = pendingGoopOps.Dequeue();
                GoopOpWire op = pending.op;
                // A live op is a single unreliable datagram: an op id beyond the
                // next expected one means the datagram(s) in between were lost.
                // Those ids are recorded as unresolved, and the cut they produce is
                // what asks the host for exactly the missing range.
                if (op.opId > goopNextExpectedOpId)
                {
                    ulong gap = op.opId - goopNextExpectedOpId;
                    goopGapDetected += gap;
                    int scan = (int)Math.Min(gap, (ulong)GoopUnresolvedCapacity);
                    if (gap > (ulong)GoopUnresolvedCapacity)
                    {
                        goopSnapshotRequired = true;
                        RequestGoopBaseline("gap-capacity");
                    }
                    for (int offset = 0; offset < scan; offset++)
                    {
                        ulong missing = goopNextExpectedOpId + (ulong)offset;
                        // Skipped when this end already applied the id (a gap can span ids that
                        // arrived as a replay out of order): re-noting an applied id adds a hole no
                        // replay can ever fill - the replay of it is refused as a duplicate, never
                        // settled - and `GoopCut()` would sit below it for the rest of the floor.
                        // Everything else in the gap *is* a stamped id (it lies between two ids this
                        // end received), so noting it is safe even above `goopCutApplied`: the host
                        // can replay it from the journal, or settle it once the journal has trimmed
                        // past it.  Leaving those out is what lets the cut jump over a real hole -
                        // and the cut is the only channel that can name an id, so the terrain could
                        // then only come back inside a full snapshot.
                        if (IsGoopOpApplied(missing)) continue;
                        NoteGoopUnresolved(missing, true);
                    }
                    RequestGoopReplay("gap");
                }
                if (GoopWire.IsCellKind(op.kind))
                {
                    if (op.kind == GoopWire.OpAddCell) goopCellRecvAdd++;
                    else if (op.kind == GoopWire.OpRemoveCell) goopCellRecvRemove++;
                    else if (op.kind == GoopWire.OpIgniteCell) goopCellRecvIgnite++;
                    else goopCellRecvForceClear++;
                }
                bool repairable;
                bool ok;
                bool faulted = false;
                try
                {
                    ok = ApplyGoopOp(op, pending.replay, out repairable, now - pending.admittedAt);
                }
                catch (Exception exception)
                {
                    // A native failure while resolving the op's manager or entering it (measured:
                    // DeadlyDeadlyGoopManager.Awake and SetTexture throwing NullReferenceException
                    // out of GetGoopManagerForGoopType) must not take the rest of the datagram - or
                    // the frame's whole receive pump - with it, and it must not be invisible: the
                    // receiver's own counters stayed consistent while it held 432 of the host's 956
                    // ops, because `goopOpsReceived` was only reached at the end of this loop.  The
                    // op stays unresolved, so the repair loop asks for it again.
                    goopOpApplyFaults++;
                    if (goopOpApplyFaults <= 3 || goopOpApplyFaults % 50 == 0)
                        LogBoth("Goop op apply fault: opId=" + op.opId + " def=" + op.definitionIndex
                            + " kind=" + op.kind + " (" + exception.GetType().Name + ": "
                            + exception.Message + ")");
                    ok = false;
                    faulted = true;
                    repairable = true;
                }
                if (!ok)
                {
                    goopOpsSkipped++;
                    // A refusal the host can answer (its table never arrived here, the level was
                    // still loading, the manager could not be resolved) is unresolved; an expired
                    // replay is terminal: re-asking would re-add terrain the host has already
                    // removed.
                    if (repairable) NoteGoopUnresolved(op.opId, false);
                }
                else goopOpsApplied++;
                if (op.opId >= goopNextExpectedOpId) goopNextExpectedOpId = op.opId + 1UL;
                if (faulted || (StaticReferenceManager.AllGoops != null && StaticReferenceManager.AllGoops.Count > managers)) break;
            }
        }

        // Returns false when the op was refused (unknown definition, expired
        // replay, duplicate id); the caller counts it.  \`repairable\` is true only
        // when a host round trip can change the outcome. Live and replay transforms
        // both account for the authority's remainder and the local receive queue.
        private bool ApplyGoopOp(GoopOpWire op, bool replay, out bool repairable, float queueDwell = 0f)
        {
            repairable = false;
            if (IsGoopOpApplied(op.opId))
            {
                goopReplayDuplicates++;
                // The pinned-cut signature: a duplicate refusal for an id this end still reports as a
                // hole.  `MarkGoopOpApplied` removes an applied id from the hole list, so the two can
                // disagree only through the applied window: either the id is in the window (an applied
                // id re-noted as a hole - the gap path skips those by `IsGoopOpApplied`), or it is at
                // or below `appliedGoopOpPrefix`, which is a prefix of *really* applied ids.  On the
                // boss floor (run 20260921-001147-758) the host answered 84 identical "439 ops after
                // cut 51" resends while the receiver's cut never moved, and the old low-water shortcut
                // could explain exactly that (it called an id applied because a *higher* id had been
                // applied earlier).  Bounded to the first few, carrying the numbers that decide it, so
                // one run names the mechanism instead of leaving it inferred.
                if (goopUnresolvedDuplicateLogs < 8 && goopUnresolvedAsks.ContainsKey(op.opId))
                {
                    goopUnresolvedDuplicateLogs++;
                    LogBoth("Goop replay duplicate for a hole: opId=" + op.opId
                        + " cut=" + GoopCut() + " appliedMax=" + goopCutApplied
                        + " appliedPrefix=" + appliedGoopOpPrefix
                        + " appliedWindow=" + appliedGoopOpIds.Count
                        + " holes=" + goopUnresolvedOpIds.Count + " replay=" + replay
                        + " (n=" + goopUnresolvedDuplicateLogs + ")");
                }
                return false;
            }
            bool finiteCreation = !op.Eternal && (op.kind <= GoopWire.OpRect || op.kind == GoopWire.OpAddCell);
            bool finiteTransform = !op.Eternal && IsGoopTransformKind(op.kind);
            if ((finiteCreation || finiteTransform) && (float.IsNaN(queueDwell) || float.IsInfinity(queueDwell)))
            {
                repairable = true;
                return false;
            }
            queueDwell = Math.Max(0f, queueDwell);
            if (finiteTransform && !replay && op.remainingTicks == GoopMinimumLiveTicks)
                op.remainingTicks = GoopWire.MissingRemainingTicks;
            GoopDefinition definition = finiteCreation && op.remainingTicks != GoopWire.MissingRemainingTicks
                ? GoopDefinitionByIndex(op.definitionIndex) : null;
            bool burnRefresh = definition != null && !definition.usesLifespan && definition.ignitionChangesLifetime;
            // A nonzero creation clock may describe only the burn on eternal terrain.
            // Until its definition arrives, fall through to recovery, not expiry.
            bool canExpireInQueue = finiteTransform || (finiteCreation && definition != null && !burnRefresh);
            // A spent ignition is NOT a settle-only marker. Without IgniteCell's override,
            // originally eternal oil survives forever. Replay the native write at zero
            // so LateUpdate can remove it, even when it expired in the local queue.
            if (!IsGoopIgniteKind(op.kind) && (op.remainingTicks == GoopWire.MissingRemainingTicks
                || (canExpireInQueue && queueDwell >= op.remainingTicks / (float)GoopWire.TicksPerSecond)))
            {
                // If the seed expired in our queue, only a fresh host answer can
                // distinguish a settled flood from a still-live propagation tail.
                if (op.remainingTicks != GoopWire.MissingRemainingTicks
                    && (op.kind == GoopWire.OpElectrifyCircle || op.kind == GoopWire.OpElectrifyLine))
                {
                    NoteGoopUnresolved(op.opId, true);
                    RequestGoopReplay("charge-queue");
                    repairable = true;
                    return false;
                }
                // The terrain this op would create has already expired on the
                // host or while waiting in the receive queue.
                // The host answers a replay with exactly this marker for the ids whose
                // terrain is gone, and that is a *settled* answer: neither side holds
                // the terrain, so the id must stop being unresolved - otherwise the cut
                // stays pinned below an id no replay can deliver and the repair loop can
                // never converge (measured before #253 as "Goop repair gave up after 32
                // attempts: unresolved=351 cut=0 expected=392"; the 32-attempt give-up itself
                // was removed by #253 - the marker still settles the id).
                goopExpiredReplayRejects++;
                goopExpiredDistinctIds++;
                SettleGoopOp(op.opId);
                MarkGoopOpApplied(op.opId);
                return false;
            }
            // Independent creations may pass gaps. Suppressed AddCell outcomes
            // must wait for their shape, or its replay could undo the clear.
            if (burnRefresh || (op.suppressSplashes && GoopTransformTiming.IsUnlitOutcome(op))
                || (op.kind >= GoopWire.OpRemoveCircle && op.kind <= GoopWire.OpElectrifyLine)
                || op.kind == GoopWire.OpIgniteCell
                || op.kind == GoopWire.OpRemoveCell || op.kind == GoopWire.OpForceClearCell)
            {
                if (goopSnapshotRequired || clientGoopBaselinePhase != GoopBaselinePhaseIdle)
                {
                    repairable = true;
                    return false;
                }
                for (int i = 0; i < goopUnresolvedOpIds.Count; i++)
                {
                    if (goopUnresolvedOpIds[i] >= op.opId) continue;
                    repairable = true;
                    return false;
                }
            }
            if (op.kind == GoopWire.OpForceClearCell)
            {
                if (GameManager.Instance != null && GameManager.Instance.IsLoadingLevel)
                {
                    goopOpsDeferredWhileLoading++;
                    goopDeferredPrompt = true;
                    NoteGoopUnresolved(op.opId, true);
                    repairable = true;
                    return false;
                }
                bool previousForceClear = applyingNetworkGoop;
                ulong previousForceClearOp = goopApplyingOpId;
                applyingNetworkGoop = true;
                goopApplyingOpId = op.opId;
                try
                {
                    if (!GoopReplayCellForceClear((int)op.ax, (int)op.ay))
                    {
                        goopCellFaults++;
                        repairable = true;
                        return false;
                    }
                }
                catch (Exception exception)
                {
                    goopCellFaults++;
                    LogBoth("Goop force-clear replay fault: " + exception.GetType().Name + ": "
                        + exception.Message);
                    repairable = true;
                    return false;
                }
                finally { applyingNetworkGoop = previousForceClear; goopApplyingOpId = previousForceClearOp; }
                goopCellAppliedForceClear++;
                goopCellInjectedForceClearApplied++;
                MarkGoopOpApplied(op.opId);
                return true;
            }
            if (!finiteCreation) definition = GoopDefinitionByIndex(op.definitionIndex);
            if (definition == null)
            {
                // No table entry: ask for the table and for the ops above the cut,
                // which still contains this op because the cut stops right below
                // the oldest unresolved id.
                repairable = true;
                RequestGoopReplay("definition");
                goopUnknownDefinitions++;
                NoteGoopDefinitionNeed();
                if (Time.unscaledTime - goopDiagAt > 5f)
                {
                    goopDiagAt = Time.unscaledTime;
                    LogBoth("Unknown goop definition index " + op.definitionIndex
                        + " (total=" + goopUnknownDefinitions + ")");
                }
                if (GoopWire.IsCellKind(op.kind)) goopCellRefused++;
                return false;
            }
            // The native entry discards every cell while the game is loading the level:
            // DeadlyDeadlyGoopManager.AddGoopedPosition starts with
            // `if (GameManager.Instance.IsLoadingLevel) return;`.  Applying the op anyway marks it
            // done (MarkGoopOpApplied moves the cut past it) while its terrain never exists - a hole
            // no later repair can see, because the receiver no longer asks for that id.  Each end
            // has its own load window (measured: clients spent 11-30 s in one window while the host
            // was already laying goop), so this is exactly the asymmetry that left the four windows
            // holding different amounts of green.  Deferred, not applied: the id stays unresolved
            // and the repair loop asks again once the floor is live.
            if (GameManager.Instance != null && GameManager.Instance.IsLoadingLevel)
            {
                goopOpsDeferredWhileLoading++;
                goopDeferredPrompt = true;
                // Noted as a hole that must not be filtered by the applied high-water: the op *did*
                // arrive, so the host stamped it and can replay or settle it, while the refusal path's
                // guard would drop it silently as soon as any later op has been applied - which is the
                // exact hole "no later repair can see" this branch exists to avoid.
                NoteGoopUnresolved(op.opId, true);
                repairable = true;
                return false;
            }
            DeadlyDeadlyGoopManager manager = DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(definition);
            if (manager == null)
            {
                // The game's factory registers a manager only after it has built its render arrays,
                // so a failure here means "not there yet" rather than "never": retry instead of
                // dropping the op silently.
                goopMissingManagerRejects++;
                if (GoopWire.IsCellKind(op.kind)) goopCellRefused++;
                repairable = true;
                return false;
            }
            bool creation = op.kind <= GoopWire.OpRect || op.kind == GoopWire.OpAddCell;
            bool observeOilAdd = burnRefresh || (op.Eternal && creation
                && !definition.usesLifespan && definition.ignitionChangesLifetime);
            bool electric = op.kind == GoopWire.OpElectrifyCircle || op.kind == GoopWire.OpElectrifyLine;
            if (((finiteTransform || electric) && !goopTransformTimerHooksReady)
                || (creation && !GoopAddObservationHook.installed))
            {
                repairable = true;
                return false;
            }
            GoopTransformTiming previousTiming = goopTransformTiming;
            bool previous = applyingNetworkGoop;
            ulong previousOp = goopApplyingOpId;
            bool previousCreation = goopApplyingCreation;
            bool previousFriendly = goopApplyingFriendly;
            applyingNetworkGoop = true;
            goopApplyingOpId = op.opId;
            GoopAddObservation previousAdd = goopAddObservation;
            goopApplyingCreation = creation;
            if (creation) goopAddObservation = default(GoopAddObservation);
            goopApplyingFriendly = op.friendlySource;
            try
            {
                goopTransformTiming = finiteTransform || observeOilAdd
                    ? GoopAgeTransformOp(definition, manager, op, replay, queueDwell) : default(GoopTransformTiming);
                // Replay the host's own cause token and its own `suppressSplashes`, signed and
                // verbatim (int32, 0 included); only these two entries take either.  Line/Rect have
                // no such parameter and the transformations stamp no causality, so sourcing them
                // would invent it.  The frame argument is the native -1 sentinel, never the host's
                // process-local frame number.
                if (op.causeFormUnknown) goopCauseFormUnknowns++;
                int sourceCause = unchecked((int)op.sourceCauseId);
                if (sourceCause != GoopWire.SourceCauseNone) goopSourceCauseReplays++;
                if (op.kind == GoopWire.OpCircle)
                    manager.AddGoopCircle(new Vector2(op.ax, op.ay), op.bx, sourceCause,
                        op.suppressSplashes, GoopWire.SourceFrameCountCurrent);
                else if (op.kind == GoopWire.OpRing)
                    manager.AddGoopRing(new Vector2(op.ax, op.ay), op.bx, op.by, sourceCause,
                        op.suppressSplashes, GoopWire.SourceFrameCountCurrent);
                else if (op.kind == GoopWire.OpLine)
                    manager.AddGoopLine(new Vector2(op.ax, op.ay), new Vector2(op.bx, op.by), op.cx);
                else if (op.kind == GoopWire.OpRect) manager.AddGoopRect(new Vector2(op.ax, op.ay), new Vector2(op.bx, op.by));
                else if (op.kind == GoopWire.OpRemoveCircle) manager.RemoveGoopCircle(new Vector2(op.ax, op.ay), op.bx);
                // Transformations replay through the same native entries the host
                // used, so cells really ignite/freeze/electrify instead of merely
                // looking different.
                else if (op.kind == GoopWire.OpIgniteCircle) manager.IgniteGoopCircle(new Vector2(op.ax, op.ay), op.bx);
                else if (op.kind == GoopWire.OpFreezeCircle) manager.FreezeGoopCircle(new Vector2(op.ax, op.ay), op.bx);
                else if (op.kind == GoopWire.OpElectrifyCircle) manager.ElectrifyGoopCircle(new Vector2(op.ax, op.ay), op.bx);
                else if (op.kind == GoopWire.OpIgniteLine)
                    manager.IgniteGoopLine(new Vector2(op.ax, op.ay), new Vector2(op.bx, op.by), op.cx);
                else if (op.kind == GoopWire.OpFreezeLine)
                    manager.FreezeGoopLine(new Vector2(op.ax, op.ay), new Vector2(op.bx, op.by), op.cx);
                else if (op.kind == GoopWire.OpElectrifyLine)
                    manager.ElectrifyGoopLine(new Vector2(op.ax, op.ay), new Vector2(op.bx, op.by), op.cx);
                // #254: the per-cell kinds replay the native single-cell entries.  Note the add carries
                // the host's bitmap fraction (the fourth field the shape kinds do not have), so the
                // replayed cell starts at the same share of its lifespan the host's cell did.
                else if (op.kind == GoopWire.OpAddCell)
                {
                    if (!GoopReplayCellAdd(manager, new IntVector2((int)op.ax, (int)op.ay), op.bx,
                        op.suppressSplashes, sourceCause))
                    { goopCellFaults++; repairable = true; return false; }
                }
                else if (op.kind == GoopWire.OpRemoveCell)
                {
                    IntVector2 cell = new IntVector2((int)op.ax, (int)op.ay);
                    if (!GoopReplayCellRemove(manager, cell))
                    { goopCellFaults++; repairable = true; return false; }
                    // The native adapter skips the remove hook for an absent cell.
                    GoopTransformTiming.RetireBurn(this, manager, cell);
                }
                else if (op.kind == GoopWire.OpIgniteCell)
                {
                    if (!GoopReplayCellIgnite(manager, new IntVector2((int)op.ax, (int)op.ay)))
                    { goopCellFaults++; repairable = true; return false; }
                }
                else { goopUnknownOpKindRejects++; return false; }
                if (creation && (!goopAddObservation.replayHandled || goopAddObservation.replayBlocked))
                {
                    // Even below a later applied id this is a real journal hole.
                    NoteGoopUnresolved(op.opId, true);
                    repairable = true;
                    return false;
                }
            }
            finally
            {
                goopAddObservation = previousAdd;
                goopTransformTiming = previousTiming;
                applyingNetworkGoop = previous;
                goopApplyingOpId = previousOp;
                goopApplyingCreation = previousCreation;
                goopApplyingFriendly = previousFriendly;
            }
            MarkGoopOpApplied(op.opId);
            // #254: per-kind receive accounting, and the client-side effect check the run table uses
            // as its "the receiver really changed state" evidence for the per-cell classes.
            if (op.kind == GoopWire.OpAddCell) goopCellAppliedAdd++;
            else if (op.kind == GoopWire.OpRemoveCell)
            {
                goopCellAppliedRemove++;
                bool exists, onFire;
                if (GoopNativeCellState(manager, new IntVector2((int)op.ax, (int)op.ay), out exists, out onFire)
                    && !exists) goopCellInjectedRemoveVerified++;
            }
            else if (op.kind == GoopWire.OpIgniteCell)
            {
                // IsOnFire can still be set until LateUpdate. A spent burn is not
                // a verified active ignition even when the native write succeeded.
                goopCellAppliedIgnite++;
                var cells = GoopNativeCells(manager);
                DeadlyDeadlyGoopManager.GoopPositionData data;
                if (cells != null && cells.TryGetValue(new IntVector2((int)op.ax, (int)op.ay), out data)
                    && data != null && data.IsOnFire && data.remainingLifespan > 0f
                    && data.remainingLifespan >= SanitizeGoopFadePeriod(definition)) goopCellInjectedIgniteVerified++;
            }
            if (finiteCreation && (replay || queueDwell > 0f))
                GoopAgeReplayedOp(definition, manager, op, replay, queueDwell);
            return true;
        }

        private static bool IsGoopTransformKind(byte kind)
        {
            return (kind >= GoopWire.OpIgniteCircle && kind <= GoopWire.OpElectrifyLine)
                || kind == GoopWire.OpIgniteCell;
        }

        private static bool IsGoopIgniteKind(byte kind)
        {
            return kind == GoopWire.OpIgniteCircle || kind == GoopWire.OpIgniteLine || kind == GoopWire.OpIgniteCell;
        }

        private static float GoopTransformLifespanSeconds(byte op, GoopDefinition def)
        {
            if (def == null) return float.MaxValue;
            if (op == GoopWire.OpFreezeCircle || op == GoopWire.OpFreezeLine)
                return def.CanBeFrozen && def.freezeLifespan > 0f
                    && !float.IsNaN(def.freezeLifespan) && !float.IsInfinity(def.freezeLifespan)
                    ? def.freezeLifespan : float.MaxValue;
            if (op == GoopWire.OpElectrifyCircle || op == GoopWire.OpElectrifyLine)
                return def.CanBeElectrified && def.electrifiedTime > 0f
                    && !float.IsNaN(def.electrifiedTime) && !float.IsInfinity(def.electrifiedTime)
                    ? def.electrifiedTime : float.MaxValue;
            if (IsGoopIgniteKind(op))
                return def.CanBeIgnited && def.ignitionChangesLifetime && def.ignitedLifetime > 0f
                    && !float.IsNaN(def.ignitedLifetime) && !float.IsInfinity(def.ignitedLifetime)
                    ? def.ignitedLifetime : float.MaxValue;
            return float.MaxValue;
        }

        // #255: arm the exact native write sites before invoking the original entry.
        // Even a full-duration op needs a scope: its flood can resume many frames later.
        private bool goopTransformTimerHooksReady;
        private int goopTransformGeneration;
        private ulong? goopTransformBaselineCut; // null until publication; zero is a valid cut
        // One clock per oil cell, not per shape. Keep it across local fade/expiry
        // for lost refreshes, without retaining the native cell or its neighbors.
        private readonly Dictionary<IntVector2, GoopTransformTiming.Burn> goopCellBurns =
            new Dictionary<IntVector2, GoopTransformTiming.Burn>(GoopCellComparer);
        // Installation spans frames. Publish only the accepted baseline's
        // finite oil clocks, including the unlit tail between fade and expiry.
        private uint goopRestoredBurnId;
        private readonly Dictionary<IntVector2, GoopTransformTiming.Burn> goopRestoredBurns =
            new Dictionary<IntVector2, GoopTransformTiming.Burn>(GoopCellComparer);
        private GoopTransformTiming goopTransformTiming;
        private GoopTransformFlood goopTransformFlood;
        private readonly Dictionary<IntVector2, GoopTransformWrite.Owners> goopTransformOwners =
            new Dictionary<IntVector2, GoopTransformWrite.Owners>(GoopCellComparer);

        private struct GoopTransformTiming
        {
            public DeadlyDeadlyGoopManager manager;
            public byte kind;
            public ulong opId;
            public int generation;
            public uint opTick;
            public bool preserveUnknown, counted, plainAdd, unlitOutcome;
            public float opAge, targetRemaining;

            public float Remaining()
            {
                if (float.IsNaN(targetRemaining) || float.IsInfinity(targetRemaining)) return 0f;
                // Native starts a fresh clock on each visit (even after a yield).
                // Charge only for lag already incurred when we admitted this op.
                return kind == GoopWire.OpElectrifyCircle
                    ? Math.Max(0f, manager.goopDefinition.electrifiedTime - opAge) : targetRemaining;
            }

            public struct Burn
            {
                public DeadlyDeadlyGoopManager manager;
                public ulong burnOpId;
                public uint burnFadeTick;
                public bool lit;

                public static Burn FromLife(DeadlyDeadlyGoopManager owner, ulong id, uint tick, float life,
                    bool onFire = true)
                {
                    // A native ignition can cap life below the definition's duration.
                    // Use that original cap, never its (possibly zero) replay remainder.
                    double ticks = Math.Round(((double)life - SanitizeGoopFadePeriod(owner.goopDefinition))
                        * GoopWire.TicksPerSecond);
                    // A snapshot taken during fade has a deadline in the past.
                    // Preserve that signed offset even across the tick wrap.
                    int delta = (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, ticks));
                    return new Burn { manager = owner, burnOpId = id, lit = onFire,
                        burnFadeTick = unchecked(tick + (uint)delta) };
                }

                public bool BurningAt(uint tick)
                {
                    // Both ticks are host-authored. Keep the deadline exclusive across wrap.
                    return lit && unchecked((int)(tick - burnFadeTick)) < 0;
                }

                public float LifeAt(uint tick)
                {
                    // The signed distance goes negative inside the fade tail, including across wrap.
                    int untilFade = unchecked((int)(burnFadeTick - tick));
                    return SanitizeGoopFadePeriod(manager.goopDefinition) + untilFade / (float)GoopWire.TicksPerSecond;
                }
            }

            public static bool HasBurnAtOrAfter(EtgMultiplayerPlugin plugin, IntVector2 cell, ulong id)
            {
                Burn burn;
                return plugin.goopCellBurns.TryGetValue(cell, out burn) && burn.burnOpId >= id;
            }

            public void RememberBurn(EtgMultiplayerPlugin plugin, IntVector2 cell, float originalLife)
            {
                if (manager.goopDefinition.usesLifespan) return;
                // IgniteCell only takes a minimum. Even at or past fade the receiver
                // can still hold the snapshot's longer remainder. Advance ordering
                // without moving this owner's cap; authoritative resets retire it.
                Burn burn;
                if (IsGoopIgniteKind(kind) && plugin.goopCellBurns.TryGetValue(cell, out burn)
                    && ReferenceEquals(burn.manager, manager))
                {
                    burn.burnOpId = opId;
                    burn.lit = true;
                }
                else
                    burn = Burn.FromLife(manager, opId, opTick, originalLife);
                plugin.goopCellBurns[cell] = burn;
            }

            public static void RetireBurn(EtgMultiplayerPlugin plugin, DeadlyDeadlyGoopManager owner,
                IntVector2 cell)
            {
                Burn burn;
                if (plugin.goopCellBurns.TryGetValue(cell, out burn) && burn.burnOpId < plugin.goopApplyingOpId
                    && (ReferenceEquals(burn.manager, owner) || plugin.goopApplyingCreation))
                    plugin.goopCellBurns.Remove(cell);
            }

            private void ClearFire(EtgMultiplayerPlugin plugin, IntVector2 cell,
                DeadlyDeadlyGoopManager.GoopPositionData data, bool spent, bool created)
            {
                data.IsOnFire = data.HasPlayedFireIntro = data.HasPlayedFireOutro = false;
                data.remainingFireTimer = 0f;
                // Native marks an existing unlit refresh overridden even when
                // GetLifespan returns float.MaxValue. A new plain cell starts unset.
                data.lifespanOverridden = spent || !created;
                data.remainingLifespan = spent ? 0f : float.MaxValue;
                data.hasBeenFrozen = 0;
                plugin.MarkGoopCellDirty(manager, cell);
            }

            // Standalone oil adds and area follow-ups both carry a timer for a
            // real burn refresh. An eternal AddCell wins over a rounded deadline.
            public static bool IsUnlitOutcome(GoopOpWire op)
            {
                return op.kind == GoopWire.OpAddCell && op.Eternal;
            }

            public void FinishBurnRefresh(EtgMultiplayerPlugin plugin, DeadlyDeadlyGoopManager owner,
                IntVector2 cell, GoopAddObservation add)
            {
                if (!ReferenceEquals(manager, owner) || plugin.GoopHasNewerCellCreation(cell, opId)) return;
                var data = add.refreshed;
                if (!add.created && data == null) return;
                Burn burn;
                bool known = plugin.goopCellBurns.TryGetValue(cell, out burn);
                if (known && opId <= burn.burnOpId) return;
                bool same = known && ReferenceEquals(burn.manager, owner);
                float fade = SanitizeGoopFadePeriod(manager.goopDefinition);
                bool beforeFade = same && burn.BurningAt(opTick);
                if (plainAdd)
                {
                    // An untimed creation cannot refresh a faded burn. Native may
                    // just have reset a stale fire bit to the full ignited lifetime.
                    if (known) plugin.goopCellBurns.Remove(cell);
                    if (unlitOutcome && add.created)
                    {
                        var map = GoopNativeCells(manager);
                        if (map == null || !map.TryGetValue(cell, out data)) return;
                    }
                    if (data != null && (unlitOutcome || (data.IsOnFire && add.priorBurnRemaining <= fade)
                        || (same && !beforeFade)))
                        ClearFire(plugin, cell, data, false, add.created);
                    return;
                }
                // A timed AddCell proves this exact cell was refreshed, even if
                // rounding puts its tick at the old deadline. Only mixed shapes
                // need to infer which cells were burning when the host wrote them.
                bool burning = kind == GoopWire.OpAddCell || (same ? beforeFade : add.priorBurnRemaining > fade);
                if (!burning)
                {
                    if (known) plugin.goopCellBurns.Remove(cell);
                    if (data != null && data.IsOnFire)
                        ClearFire(plugin, cell, data, !same && targetRemaining == 0f, add.created);
                    return;
                }
                if (add.created)
                {
                    var map = GoopNativeCells(manager);
                    if (map == null || !map.TryGetValue(cell, out data) || data == null) return;
                }
                // Native may reset to full burn, skip a zero clock, or restore
                // eternal oil after fade. The refresh's own remainder wins.
                data.IsOnFire = true;
                data.lifespanOverridden = true;
                data.remainingLifespan = targetRemaining;
                RememberBurn(plugin, cell, manager.goopDefinition.ignitedLifetime);
                plugin.MarkGoopCellDirty(manager, cell);
            }
        }

        // Pool the large scope, never the scheduler-visible identity. Returning a
        // slot itself would let a late MoveNext/Dispose target its next renter.
        private sealed class GoopTransformFlood
        {
            public GoopTransformTiming timing;
            public uint? semaphore;
            private EtgMultiplayerPlugin plugin;
            private DeadlyDeadlyGoopManager manager;
            private GoopOp owner;
            private IEnumerator native;
            private object current;
            private int generation;
            private bool moving, cancelled, pendingStart;
            private Lease lease;

            // One small token per factory call; no delegates, iterator state
            // machines, or per-advance allocations. Reference equality cannot wrap.
            private sealed class Lease : IEnumerator, IDisposable
            {
                private readonly GoopTransformFlood slot;
                public Lease(GoopTransformFlood slot) { this.slot = slot; }
                private bool OwnsSlot { get { return ReferenceEquals(slot.lease, this); } }
                public object Current { get { return OwnsSlot ? slot.current : null; } }
                public void Reset() { throw new NotSupportedException(); }
                public bool MoveNext() { return OwnsSlot && slot.MoveNext(); }
                public void Dispose() { if (OwnsSlot) slot.Dispose(); }
            }

            public bool IsCurrent(EtgMultiplayerPlugin p)
            {
                return !cancelled && ReferenceEquals(plugin, p) && generation == p.goopTransformGeneration
                    && (owner != null || (!p.goopNativeInstalling
                        && p.clientGoopBaselinePhase != GoopBaselinePhaseCommitting
                        && p.clientGoopBaselinePhase != GoopBaselinePhaseInstalling));
            }

            private bool MoveNext()
            {
                if (native == null) return false;
                if (moving) throw new InvalidOperationException("Recursive goop flood advance");
                EtgMultiplayerPlugin p = plugin;
                GoopTransformFlood previous = p.goopTransformFlood;
                bool keep = false;
                moving = true;
                try
                {
                    if (!IsCurrent(p)) return false;
                    p.goopTransformFlood = this;
                    if (owner != null)
                    {
                        // The first advance can itself be delayed and terminal.
                        owner.lastFloodResume = BraveTime.ScaledTimeSinceStartup;
                        if (pendingStart)
                        {
                            pendingStart = false;
                            owner.pendingFloodStarts--;
                            if (owner.deferredChargePeers != null && owner.lastFloodResume > owner.recordedAt)
                                owner.chargeRepairRequired = true;
                        }
                        p.NoteGoopCutManagerMutation(manager);
                    }
                    if (!IsCurrent(p) || !native.MoveNext() || !IsCurrent(p)) return false;
                    current = native.Current;
                    keep = IsCurrent(p);
                    return keep;
                }
                finally
                {
                    p.goopTransformFlood = previous;
                    moving = false;
                    if (!keep) Dispose();
                }
            }

            private void Dispose()
            {
                if (native == null) return;
                if (moving) { cancelled = true; return; }
                IDisposable inner = native as IDisposable;
                lease = null; // invalidate before any reentrant cleanup
                native = null;
                try
                {
                    if (pendingStart) owner.pendingFloodStarts--;
                    if (owner != null && --owner.suspendedFloods == 0)
                    {
                        plugin.goopSuspendedHostFloods.Remove(owner);
                        if (generation == plugin.goopTransformGeneration && owner.chargeRepairRequired
                            && owner.deferredChargePeers != null)
                            plugin.QueueGoopChargeRepair(owner, null);
                        owner.deferredChargePeers = null;
                    }
                }
                finally
                {
                    try { if (inner != null) inner.Dispose(); }
                    finally
                    {
                        plugin.goopFloodPool.active--;
                        owner = null;
                        manager = null;
                        timing = default(GoopTransformTiming);
                        semaphore = null;
                        current = null;
                        cancelled = false;
                        plugin = null; // release last: never rent during cleanup
                    }
                }
            }

            public sealed class Pool
            {
                // Unity runs advances serially. Never evict a live lease or let an
                // unguarded native iterator escape when its budget is exhausted.
                public const int Capacity = 512;
                private readonly GoopTransformFlood[] slots = new GoopTransformFlood[Capacity];
                private int cursor;
                public int active;

                public Pool()
                {
                    for (int i = 0; i < slots.Length; i++) slots[i] = new GoopTransformFlood();
                }

                public IEnumerator Rent(EtgMultiplayerPlugin p, DeadlyDeadlyGoopManager manager,
                    IEnumerator native, GoopOp owner, GoopTransformTiming timing)
                {
                    for (int n = 0; n < slots.Length; n++)
                    {
                        GoopTransformFlood slot = slots[cursor];
                        if (++cursor == slots.Length) cursor = 0;
                        if (slot.plugin != null) continue;
                        slot.lease = new Lease(slot);
                        slot.plugin = p;
                        slot.manager = manager;
                        slot.native = native;
                        slot.owner = owner;
                        slot.generation = p.goopTransformGeneration;
                        slot.timing = timing;
                        active++;
                        slot.pendingStart = owner != null;
                        if (owner != null)
                        {
                            owner.pendingFloodStarts++;
                            if (owner.suspendedFloods++ == 0) p.goopSuspendedHostFloods.Add(owner);
                        }
                        return slot.lease;
                    }
                    IDisposable rejected = native as IDisposable;
                    if (rejected != null) rejected.Dispose();
                    throw new InvalidOperationException("Goop flood capacity exhausted");
                }

                public void CancelAll(EtgMultiplayerPlugin p)
                {
                    for (int i = 0; i < slots.Length && active != 0; i++)
                    {
                        GoopTransformFlood slot = slots[i];
                        if (slot.plugin == null || slot.generation == p.goopTransformGeneration) continue;
                        // A moving slot stays busy until its finally runs. Dispose
                        // invalidates the scheduler token before releasing the slot.
                        try { slot.Dispose(); }
                        catch (Exception ex) { p.LogBoth("Goop flood disposal failed: " + ex.Message); }
                    }
                }

                public void CountAged(EtgMultiplayerPlugin p, ulong id)
                {
                    // Value copies for all seeds of one line still count as one op.
                    if (p.goopTransformTiming.opId == id) p.goopTransformTiming.counted = true;
                    if (active == 1 && p.goopTransformFlood != null && p.goopTransformFlood.timing.opId == id)
                        p.goopTransformFlood.timing.counted = true;
                    else if (active != 0)
                        for (int i = 0; i < slots.Length; i++)
                            if (slots[i].plugin != null && slots[i].timing.opId == id)
                                slots[i].timing.counted = true;
                    p.goopReplayAgedOps++;
                }
            }
        }

        private GoopTransformTiming GoopAgeTransformOp(GoopDefinition definition, DeadlyDeadlyGoopManager manager,
            GoopOpWire op, bool replay, float queueDwell)
        {
            if (definition == null || manager == null) return default(GoopTransformTiming);
            bool refresh = op.kind <= GoopWire.OpRect || op.kind == GoopWire.OpAddCell;
            if (op.Eternal) return refresh ? new GoopTransformTiming {
                manager = manager, opId = op.opId, opTick = op.tick, kind = op.kind, plainAdd = true,
                unlitOutcome = GoopTransformTiming.IsUnlitOutcome(op)
            } : default(GoopTransformTiming);
            float total = GoopTransformLifespanSeconds(refresh ? GoopWire.OpIgniteCell : op.kind, definition);
            if (total == float.MaxValue) return default(GoopTransformTiming); // e.g. ignitionChangesLifetime=false
            // An oil refresh carries RemainingTicks' one-tick bias even at expiry.
            uint ticks = refresh && op.remainingTicks > 0u ? op.remainingTicks - GoopMinimumLiveTicks : op.remainingTicks;
            float targetRemaining = Math.Min(total, Math.Max(0f, ticks / (float)GoopWire.TicksPerSecond - queueDwell));
            return new GoopTransformTiming {
                manager = manager, opId = op.opId, opTick = op.tick, generation = goopTransformGeneration,
                // The baseline owns restored timers through its cut. A later tail
                // write is a fresh reset; explicit per-effect owners still win.
                preserveUnknown = (replay || op.opId < goopCutApplied)
                    && (!goopTransformBaselineCut.HasValue || op.opId <= goopTransformBaselineCut.Value),
                kind = refresh ? op.kind : IsGoopIgniteKind(op.kind) ? GoopWire.OpIgniteCircle
                    : op.kind == GoopWire.OpFreezeCircle || op.kind == GoopWire.OpFreezeLine
                        ? GoopWire.OpFreezeCircle : GoopWire.OpElectrifyCircle,
                opAge = total - targetRemaining, targetRemaining = targetRemaining
            };
        }

        // The transported remainder an op carries is the authority's own age for the terrain it
        // describes, and the apply path can only use it for the expired sentinel: the native entry
        // starts every cell it creates at that cell's full lifespan.  Without this correction a
        // replay that arrives seconds late leaves this end holding terrain the authority has already
        // spent - the receiver's next snapshot then sweeps it as an "extra" (`ex25452` on all three
        // clients) and, in between, the four windows simply show different amounts of green.
        // Keep the replay age threshold separate from the measured local queue dwell.
        private void GoopAgeReplayedOp(GoopDefinition definition, DeadlyDeadlyGoopManager manager, GoopOpWire op,
            bool replay, float queueDwell)
        {
            if (definition == null || manager == null || !definition.usesLifespan) return;
            float total = definition.lifespan + definition.fadePeriod;
            float age = Math.Max(0f, queueDwell);
            if (replay)
            {
                float replayAge = total - op.remainingTicks / (float)GoopWire.TicksPerSecond;
                if (replayAge >= GoopReplayAgeFloorSeconds && replayAge < total) age += replayAge;
            }
            if (age <= 0f || age >= total) return;
            int aged = GoopNativeAgeCells(manager, op, age, definition.lifespan);
            if (aged <= 0) return;
            goopReplayAgedCells += aged;
            goopReplayAgedOps++;
            if (goopReplayAgedOps <= 3 || goopReplayAgedOps % 50 == 0)
                LogBoth("Goop replay aged " + aged + " cells by " + age.ToString("F2") + "s (opId="
                    + op.opId + " kind=" + op.kind + " remaining=" + op.remainingTicks + ")");
        }

        // A bounded window of already-applied op ids plus the largest id P such that *every* id <= P
        // has been applied.  The window alone is a FIFO of arrivals, so its oldest entry is not a bound
        // over the ids behind it: treating that entry as "and everything below is applied too" (the
        // previous `appliedGoopOpLowWater`) calls an id applied merely because a *higher* id was applied
        // earlier - and a receiver that applies out of order (a replay delivering an older id after a
        // live op) does exactly that.  A real hole refused as a duplicate can never be filled by any
        // later replay, so the receiver keeps asking for a range the host keeps re-sending, which is the
        // pinned cut measured on the boss floor (`439 ops after cut 51` answered 84 times while the
        // receiver's hole count never moved).  The prefix advances only over ids that are actually
        // present, so `IsGoopOpApplied` answers true only by construction.
        private readonly HashSet<ulong> appliedGoopOpIds = new HashSet<ulong>();
        private readonly Queue<ulong> appliedGoopOpOrder = new Queue<ulong>();
        private ulong appliedGoopOpPrefix;

        private bool IsGoopOpApplied(ulong opId)
        {
            if (opId <= appliedGoopOpPrefix) return true;
            return appliedGoopOpIds.Contains(opId);
        }

        private void MarkGoopOpApplied(ulong opId)
        {
            if (opId > goopCutApplied) goopCutApplied = opId;
            if (goopUnresolvedOpIds.Count > 0 && goopUnresolvedAsks.Remove(opId))
            {
                goopUnresolvedOpIds.Remove(opId);
                if (goopUnresolvedOpIds.Count == 0) GoopRepairSettled();
            }
            if (opId <= appliedGoopOpPrefix) return;
            appliedGoopOpIds.Add(opId);
            appliedGoopOpOrder.Enqueue(opId);
            if (appliedGoopOpOrder.Count > GoopJournalCapacity)
                appliedGoopOpIds.Remove(appliedGoopOpOrder.Dequeue());
            // Fold every id that is now provably applied into the prefix: ids the window evicted are
            // still covered by it, and the set keeps only the ids above it, so both stay bounded.
            while (appliedGoopOpIds.Remove(appliedGoopOpPrefix + 1UL)) appliedGoopOpPrefix++;
        }

        private void HandleGoopRequest(byte[] packet, Peer connection)
        {
            long handlerStart = System.Diagnostics.Stopwatch.GetTimestamp();
            if (!hosting || connection == null || connection.assignedSlot <= 0) return;
            ushort floor;
            uint cut;
            byte want;
            GoopWireError error;
            if (!GoopWire.TryReadRequest(packet, ProtocolRevision, out floor, out cut, out want, out error))
            {
                goopInvalidDrops++;
                return;
            }
            // A late inner request must not replace the current slot or arm a
            // definition resend / settlement before the outbox checks its floor.
            if (floor != (ushort)GoopTransferFloor) { goopHostRequestFloorDrops++; return; }
            goopRequestsReceived++;
            // #256: this handler only parses, applies the arrival-time gates and records the work.
            // The snapshot cut, the definition-table build, the replay/settle datagrams and every
            // log flush run in the tick (TickGoopBaselineCut / TickGoopDefinitions / TickGoopResend),
            // so the receive pump is never held by a 20ms+ snapshot.
            bool canOpen = CanOpenBaselineTransfers(connection);
            bool inFlightCounted = false;
            // S11 (#253): one fixed-length integer line per request so the stall -> request -> cut
            // sequence can be checked from the log alone.  #256 only moves the file flush into the
            // tick's bounded log ring; the text and the per-request count are unchanged.
            if (verboseLogs)
                EnqueueGoopLogLine("Goop request: cut=" + cut + " want=" + want + " inFlight=" + (canOpen ? 0 : 1) + " floor=" + floor);
            // The band starts where this peer's cut is *now*: the settle path hands back exactly
            // [cut+1, journalFirst-1].  GoopSettleBandMaxIds clamps the count and the peer's next
            // request continues from its advanced cut, so nothing is lost by re-deriving here.
            connection.goopBandFirst = cut + 1UL;
            bool hasDefinitions = (want & GoopWire.RequestWantDefinitions) != 0 && goopDefinitions.Count > 0;
            if (hasDefinitions) goopDefinitionResendPending = true;
            bool hasBaseline = false;
            bool freshCut = false;
            bool hasSettle = false;
            if ((want & GoopWire.RequestWantBaseline) != 0)
            {
                // The receiver cannot follow the journal any more (long outage, history overflow, late
                // join): the tick sends the real cells instead - through the same in-flight coalescing
                // rule the uncoverable-cut branch below documents, because the want bit stays set at
                // the receiver until its stream is whole again (GoopRepairSettled).
                if (!canOpen)
                {
                    // The peer's slot already holds a transfer: that transfer IS this request's answer.
                    if (!inFlightCounted)
                    {
                        goopFreshBaselineThrottled++;
                        goopFreshBaselineInFlight++;
                        inFlightCounted = true;
                    }
                }
                else if (goopNativeAdapterReady)
                {
                    connection.goopFreshBaselineAt = Time.unscaledTime;
                    hasBaseline = true;
                }
                else goopBaselineRequestsUnserved++;
            }
            bool hasReplay = (want & GoopWire.RequestWantReplay) != 0;
            if (hasReplay)
            {
                // Plan 7.3: a cut the journal cannot cover is unrecoverable by replay.  This is the
                // O(1) coverage test only; the journal scan itself is the tick's job.
                bool journalCoversCut = goopJournal.Count == 0 || goopJournal[0].opId <= cut + 1UL;
                if (!journalCoversCut)
                {
                    goopUncoverableCuts++;
                    if (!goopNativeAdapterReady)
                    {
                        goopBaselineRequestsUnserved++;
                        return;
                    }
                    // A fresh snapshot is only cut when the peer's transfer slot can take it.  A peer
                    // whose cut sits below the journal asks on every repair attempt; cutting a new
                    // baseline each time is the storm (id 658 -> 671+, each 46 chunks / 31896 cells
                    // re-queued at the receiver).  Inside the window the request is acknowledged by
                    // the in-flight transfer instead of a new one.
                    if (!canOpen)
                    {
                        if (!inFlightCounted)
                        {
                            goopFreshBaselineThrottled++;
                            goopFreshBaselineInFlight++;
                            inFlightCounted = true;
                        }
                        return;
                    }
                    connection.goopFreshBaselineAt = Time.unscaledTime;
                    // The snapshot that answers this cut does carry the cells of every id the journal
                    // has already evicted, but the receiver's own covered prefix cannot move past an
                    // id it never applied; the band is settled explicitly in the op channel next to
                    // the snapshot that covers it.
                    hasBaseline = true;
                    freshCut = true;
                    hasSettle = true;
                    hasReplay = false;
                }
            }
            if (hasBaseline || hasReplay || hasSettle)
                NoteGoopHostRequest(connection, floor, cut, want, hasBaseline, freshCut, hasSettle, hasReplay);
            long handlerTicks = System.Diagnostics.Stopwatch.GetTimestamp() - handlerStart;
            goopHostHandlerTicks += handlerTicks;
            goopHostHandlerCount++;
            if (handlerTicks > goopHostHandlerMaxTicks) goopHostHandlerMaxTicks = handlerTicks;
        }
        // ---- #256 host request outbox -------------------------------------------------
        // One slot per assigned peer (fixed array, no per-request allocation).  A repeat request
        // for the same peer merges into the pending slot; the cut job serves at most one slot at a
        // time and re-checks the peer identity (slot + incarnation) before spending any work.
        private void NoteGoopHostRequest(Peer connection, ushort floor, uint cut, byte want,
            bool hasBaseline, bool freshCut, bool hasSettle, bool hasReplay)
        {
            int slot = connection.assignedSlot;
            if (slot <= 0 || slot >= goopHostRequests.Length) return;
            GoopHostRequestWork work = goopHostRequests[slot];
            if (work.peer != connection || work.incarnation != connection.incarnationId || work.floor != floor)
            {
                work = new GoopHostRequestWork();
                work.peer = connection;
                work.slot = slot;
                work.incarnation = connection.incarnationId;
                work.firstAt = Time.unscaledTime;
                work.cut = cut;
                work.floor = floor;
            }
            work.lastAt = Time.unscaledTime;
            work.arrivals++;
            // Baseline-only arrivals cannot narrow an outstanding settle band.
            if (hasSettle)
                work.bandFirst = work.hasSettle ? Math.Min(work.bandFirst, cut + 1UL) : cut + 1UL;
            if (hasReplay)
                work.cut = work.hasReplay ? Math.Min(work.cut, cut) : cut;
            else if (!work.hasReplay && cut > work.cut) work.cut = cut;
            work.want |= want;
            work.hasBaseline |= hasBaseline;
            work.freshCut |= freshCut;
            work.hasSettle |= hasSettle;
            work.hasReplay |= hasReplay;
            goopHostRequests[slot] = work;
            goopHostRequestQueued++;
        }

        private void ConsumeGoopHostRequest(int slot, bool baseline, bool replay, bool settle)
        {
            if (slot <= 0 || slot >= goopHostRequests.Length) return;
            GoopHostRequestWork work = goopHostRequests[slot];
            if (work.peer == null) return;
            if (baseline) work.hasBaseline = false;
            if (replay) work.hasReplay = false;
            if (settle) work.hasSettle = false;
            if (!work.hasBaseline && !work.hasReplay && !work.hasSettle)
            {
                goopHostRequests[slot] = new GoopHostRequestWork();
                goopHostRequestHandled++;
            }
            else goopHostRequests[slot] = work;
        }

        private void ClearGoopHostRequestSlots()
        {
            Array.Clear(goopChargeRepairs, 0, goopChargeRepairs.Length);
            for (int i = 0; i < goopHostRequests.Length; i++)
                goopHostRequests[i] = new GoopHostRequestWork();
        }

        // ---- #256 bounded log ring ----------------------------------------------------
        // LogBoth writes the Unity log and an AutoFlush file.  A request-rate file flush inside the
        // receive pump measurably inflates the receive p99 (see the SLOW PACKET comment in
        // EtgMultiplayerMod.cs), so the handler only enqueues the line and TickGoop flushes a
        // bounded number of lines per frame in arrival order.
        private void EnqueueGoopLogLine(string line)
        {
            if (goopPendingLogLines.Count >= GoopPendingLogCapacity)
            {
                goopPendingLogLines.Dequeue();
                goopLogRingDrops++;
            }
            goopPendingLogLines.Enqueue(line);
        }

        private void FlushGoopPendingLogLines()
        {
            for (int i = 0; i < 8 && goopPendingLogLines.Count > 0; i++)
                LogBoth(goopPendingLogLines.Dequeue());
        }

        // ---- #256 staged replay / settle band build (same 2 datagrams per frame as the send loop) ----
        private bool StartGoopReplayJob()
        {
            if (goopReplayJobActive) return false;
            // A peer can already have another request by the time its job finishes.
            for (int offset = 0; offset < goopHostRequests.Length - 1; offset++)
            {
                int slot = 1 + (goopReplayJobSlot + offset) % (goopHostRequests.Length - 1);
                GoopHostRequestWork work = goopHostRequests[slot];
                if (work.peer == null || !work.hasReplay) continue;
                Peer peer = FindPeerBySlot(slot);
                if (peer == null || peer != work.peer || peer.incarnationId != work.incarnation)
                {
                    goopHostRequests[slot] = new GoopHostRequestWork();
                    goopHostRequestStale++;
                    continue;
                }
                if (work.floor != (ushort)GoopTransferFloor)
                {
                    goopHostRequests[slot] = new GoopHostRequestWork();
                    goopHostRequestFloorDrops++;
                    continue;
                }
                // Defensive recheck: the journal may have moved while the request waited in the slot.
                if (!(goopJournal.Count == 0 || goopJournal[0].opId <= work.cut + 1UL))
                {
                    work.hasReplay = false;
                    work.hasBaseline = true;
                    work.freshCut = true;
                    work.bandFirst = work.hasSettle ? Math.Min(work.bandFirst, work.cut + 1UL) : work.cut + 1UL;
                    work.hasSettle = true;
                    goopHostRequests[slot] = work;
                    goopUncoverableReroutes++;
                    continue;
                }
                List<GoopOp> valid = goopReplayJobValid;
                ulong markerFirst = 0UL, markerLast = 0UL;
                long markers = 0;
                for (int i = 0; i < goopJournal.Count; i++)
                {
                    GoopOp op = goopJournal[i];
                    // Only what the requester is actually missing: an op id at or below its cut was
                    // already applied there, and re-sending it under the same id would be refused.
                    if (op.opId <= work.cut) continue;
                    // Ops whose terrain has since expired travel as *settle markers*: their
                    // remaining-ticks field already carries the missing sentinel.
                    if (op.op != GoopWire.OpRemoveCircle && !IsGoopIgniteKind(op.op) && !op.MayHaveChargeTail
                        && RemainingTicks(op.recordedAt, op.lifespanSeconds)
                            == GoopWire.MissingRemainingTicks)
                    {
                        goopExpiredReplayMarkers++;
                        markers++;
                        if (markerFirst == 0UL) markerFirst = op.opId;
                        markerLast = op.opId;
                    }
                    op.references++;
                    valid.Add(op);
                }
                if (valid.Count == 0)
                {
                    ConsumeGoopHostRequest(slot, false, true, false);
                    continue;
                }
                goopReplayJobActive = true;
                goopReplayJobSlot = slot;
                goopReplayJobPeer = work.peer;
                goopReplayJobIncarnation = work.incarnation;
                goopReplayJobFloor = work.floor;
                goopReplayJobCut = work.cut;
                goopReplayJobIndex = 0;
                goopReplayJobs++;
                // This job owns just the pinned suffix. A later request (even
                // for the same peer) may need an earlier cut or a new tail.
                ConsumeGoopHostRequest(slot, false, true, false);
                if (verboseLogs)
                    LogBoth("Goop journal resend queued: " + valid.Count + " ops after cut " + work.cut
                        + " for slot " + slot + " (floor " + work.floor + ")"
                        + (markers > 0 ? ", " + markers + " of them settle markers for ids " + markerFirst
                            + ".." + markerLast + " (journal " + goopJournal[0].opId + ".."
                            + goopJournal[goopJournal.Count - 1].opId + ")" : ""));
                return true;
            }
            return false;
        }

        private int BuildGoopReplayDatagrams(int slots, byte[][][] sendBuffers = null)
        {
            if (goopReplayJobActive && (goopReplayJobFloor != (ushort)GoopTransferFloor
                || !GoopResendJobSlotOwned(goopReplayJobSlot, goopReplayJobPeer, goopReplayJobIncarnation)))
            {
                goopHostRequestStale++;
                FinishGoopReplayJob();
                return slots;
            }
            while (slots > 0 && goopReplayJobActive)
            {
                int count = Math.Min(GoopWire.MaxOpsPerMessage, goopReplayJobValid.Count - goopReplayJobIndex);
                if (count <= 0) { FinishGoopReplayJob(); break; }
                goopSequence++;
                // A replay keeps the original op ids (plan 7.3): the receiver deduplicates on them
                // instead of refreshing lifespans.
                bool needsCut;
                byte[] packet = BuildGoopOps(goopReplayJobValid, goopReplayJobIndex, count, goopSequence,
                    true, out needsCut, goopReplayJobPeer, sendBuffers == null ? null : sendBuffers[goopResendQueue.Count]);
                if (packet != null)
                {
                    goopResendQueue.Enqueue(packet);
                    goopReplayBuilt++;
                }
                goopReplayJobIndex += count;
                slots--;
            }
            return slots;
        }

        private void FinishGoopReplayJob()
        {
            goopReplayJobActive = false;
            for (int i = 0; i < goopReplayJobValid.Count; i++) goopReplayJobValid[i].Release(goopFreeCells);
            goopReplayJobValid.Clear();
            goopReplayJobPeer = null;
            goopReplayJobIncarnation = Guid.Empty;
        }

        private bool StartGoopSettleJob()
        {
            if (goopSettleJobActive) return false;
            for (int offset = 0; offset < goopHostRequests.Length - 1; offset++)
            {
                int slot = 1 + (goopSettleJobSlot + offset) % (goopHostRequests.Length - 1);
                GoopHostRequestWork work = goopHostRequests[slot];
                if (work.peer == null || !work.hasSettle) continue;
                Peer peer = FindPeerBySlot(slot);
                if (peer == null || peer != work.peer || peer.incarnationId != work.incarnation)
                {
                    goopHostRequests[slot] = new GoopHostRequestWork();
                    goopHostRequestStale++;
                    continue;
                }
                if (work.floor != (ushort)GoopTransferFloor)
                {
                    goopHostRequests[slot] = new GoopHostRequestWork();
                    goopHostRequestFloorDrops++;
                    continue;
                }
                if (!hosting || goopJournal.Count == 0) return false;
                ulong first = work.bandFirst;
                if (first == 0UL || goopJournal[0].opId == 0UL)
                {
                    ConsumeGoopHostRequest(slot, false, false, true);
                    continue;
                }
                ulong last = goopJournal[0].opId - 1UL;
                if (last < first)
                {
                    ConsumeGoopHostRequest(slot, false, false, true);
                    continue;
                }
                ulong span = last - first + 1UL;
                int count = span > (ulong)GoopSettleBandMaxIds ? GoopSettleBandMaxIds : (int)span;
                if (span > (ulong)GoopSettleBandMaxIds) goopSettleBandClamped++;
                goopSettleJobActive = true;
                goopSettleJobSlot = slot;
                goopSettleJobPeer = work.peer;
                goopSettleJobIncarnation = work.incarnation;
                goopSettleJobFloor = work.floor;
                goopSettleJobFirst = first;
                goopSettleJobCount = count;
                goopSettleJobSent = 0;
                goopSettleJobSpan = span;
                goopSettleJobJournalFirst = goopJournal[0].opId;
                goopSettleJobs++;
                ConsumeGoopHostRequest(slot, false, false, true);
                return true;
            }
            return false;
        }

        private int BuildGoopSettleDatagrams(int slots)
        {
            if (goopSettleJobActive && (goopSettleJobFloor != (ushort)GoopTransferFloor
                || !GoopResendJobSlotOwned(goopSettleJobSlot, goopSettleJobPeer, goopSettleJobIncarnation)))
            {
                goopHostRequestStale++;
                FinishGoopSettleJob();
                return slots;
            }
            while (slots > 0 && goopSettleJobActive)
            {
                int remaining = goopSettleJobCount - goopSettleJobSent;
                if (remaining <= 0) { FinishGoopSettleJob(); break; }
                int chunk = Math.Min(GoopWire.MaxOpsPerMessage, remaining);
                goopSequence++;
                // Same records as BuildSettleMarkers, through the reusable ops encoder.
                uint tick = goopHostTick;
                goopOpWireScratch.Clear();
                for (int i = 0; i < chunk; i++)
                    goopOpWireScratch.Add(new GoopOpWire {
                        opId = goopSettleJobFirst + (ulong)(goopSettleJobSent + i), tick = tick,
                        remainingTicks = GoopWire.MissingRemainingTicks, kind = GoopWire.OpCircle,
                        sourceCauseId = GoopWire.EncodeSourceCause(GoopWire.SourceCauseNone), bx = 1f });
                goopResendQueue.Enqueue(GoopWire.BuildOps(goopOpWireScratch, goopSequence, tick, true,
                    ProtocolRevision, goopResendBuffers[goopResendQueue.Count]));
                goopSettleJobSent += chunk;
                goopSettleMarkersBuilt += chunk;
                slots--;
            }
            return slots;
        }

        private void FinishGoopSettleJob()
        {
            int slot = goopSettleJobSlot;
            ulong first = goopSettleJobFirst;
            // A disconnected owner's partial band already reached other peers.
            int count = goopSettleJobFloor == (ushort)GoopTransferFloor ? goopSettleJobSent : 0;
            ulong span = goopSettleJobSpan;
            ulong journalFirst = goopSettleJobJournalFirst;
            goopSettleJobActive = false;
            goopSettleJobPeer = null;
            goopSettleJobIncarnation = Guid.Empty;
            goopSettleMarkersSent += count;
            if (count > 0) goopPostSettleBaselineNeeded = true;
            if (verboseLogs && count > 0)
                LogBoth("Goop settle band sent: ids " + first + ".."
                    + (first + (ulong)count - 1UL) + " ("
                    + count + " of " + span + ") for slot " + slot
                    + ", journalFirst=" + journalFirst);
        }

        private bool GoopResendJobSlotOwned(int slot, Peer peer, Guid incarnation)
        {
            if (slot <= 0 || peer == null) return false;
            Peer current = FindPeerBySlot(slot);
            return current != null && current == peer && current.incarnationId == incarnation;
        }

        // #256 review P2: replay/settle jobs are multi-frame state.  A floor change or a session
        // teardown clears the queue; the jobs must end with it or the next TickGoopResend would rebuild
        // the old floor's ops/settle markers and broadcast them into the new floor.
        private void ClearGoopResendJobs()
        {
            FinishGoopReplayJob();
            goopReplayJobSlot = 0;
            goopReplayJobFloor = 0;
            goopReplayJobCut = 0U;
            goopReplayJobIndex = 0;
            goopSettleJobActive = false;
            goopSettleJobPeer = null;
            goopSettleJobIncarnation = Guid.Empty;
            goopSettleJobSlot = 0;
            goopSettleJobFloor = 0;
            goopSettleJobFirst = 0UL;
            goopSettleJobCount = 0;
            goopSettleJobSent = 0;
            goopSettleJobSpan = 0UL;
            goopSettleJobJournalFirst = 0UL;
            // #256 v2 review P2: clear the queue too, so the direct ClearGoopBaselineSender path
            // (Session/Mod teardown) cannot leave queued old-floor datagrams behind.
            goopResendQueue.Clear();
        }

        // One exact-size cache per simultaneous queue position, separate from
        // live. Broadcast wraps/copies synchronously; never refill a partial queue.
        private readonly byte[][][] goopResendBuffers = {
            new byte[GoopWire.MaxOpsPerMessage + 1][], new byte[GoopWire.MaxOpsPerMessage + 1][] };

        private void TickGoopResend()
        {
            if (!hosting) return;
            int buildSlots = goopResendQueue.Count == 0 ? goopResendBuffers.Length : 0;
            if (buildSlots > 0 && !goopReplayJobActive) StartGoopReplayJob();
            if (buildSlots > 0 && goopReplayJobActive) buildSlots = BuildGoopReplayDatagrams(buildSlots, goopResendBuffers);
            if (buildSlots > 0 && !goopSettleJobActive) StartGoopSettleJob();
            if (buildSlots > 0 && goopSettleJobActive)
                BuildGoopSettleDatagrams(goopResendBuffers.Length - goopResendQueue.Count);
            // Two journal messages per frame keep a reconnect rebuild bounded.
            for (int i = 0; i < 2 && goopResendQueue.Count > 0; i++)
                BroadcastWorldPacket(goopResendQueue.Dequeue());
        }
        // P2-3 (M11): the receiver's baseline assembly and install queue are floor state.
        // A half-received block from the old floor must not linger across a floor change: its
        // chunks name the old floor's rooms, and installing its cells onto the new floor would
        // recreate terrain the host has since rebuilt (a cross-floor leak the pending-queue
        // clear alone did not cover).
        private void ClearGoopBaselineFloorState()
        {
            ClearGoopBaselineSender();
            AbandonGoopBaselineAssembly();
            clientGoopBaselineNewestId = 0;
            clientGoopBaselineVerifiedIds.Clear();
            goopBaselineAppliedReceipt = null;
            goopBaselineSentAggregates.Clear();
            goopBaselineSentOrder.Clear();
        }

        private void ClearGoopCaptureScopes()
        {
            goopPrimitiveDepth = goopTransformDepth = goopAddPointsDepth = goopAddPositionDepth = goopForceClearDepth = 0;
            goopPrimitiveChanged = goopPrimitiveBurnRefresh = goopTransformChanged = goopAddPointsAuthority = false;
            goopPrimitiveBurnEvidence.Clear();
            goopForceClearPublishable = goopRemoveCellPublishable = false;
            goopAddObservation = default(GoopAddObservation);
            goopTimedRectScope = null;
        }

        // Identity (not the dungeon generation) owns operation ids and the
        // contiguous applied prefix. Binding refreshes keep this namespace.
        private void ResetGoopWireSession()
        {
            nextGoopOpId = goopNextExpectedOpId = 1UL;
            appliedGoopOpPrefix = goopCutApplied = 0UL;
            appliedGoopOpIds.Clear();
            appliedGoopOpOrder.Clear();
            goopSequence = appliedGoopSequence = hostGoopBaselineId = 0;
            goopBaselineAppliedReceipt = null;
            hasAppliedGoopSequence = false;
            goopRepairResidualPending = false;
        }

        private void ClearGoopState()
        {
            goopOpsAreaOutOfRangeLogs = 0;
            ClearPendingGoopBaselineRefusal();
            ResetGoopFloods();
            goopTransformBaselineCut = null;
            goopCellBurns.Clear();
            goopRestoredBurns.Clear();
            goopRestoredBurnId = 0u;
            goopTransformOwners.Clear();
            ClearGoopCaptureScopes();
            goopCellCreations.Clear();
            goopCellRefreshSentAt.Clear();
            goopCellRefreshExpiry.Clear();
            // S8 (#253): a floor that ends with holes is *pending*, not failed - the switch happens
            // before the next floor's first tick, and a teardown (session end / lobby) is counted
            // separately so a disconnect is never reported as an unconverged floor.
            // C10: the floor this clear ends.  The host never writes myFloor (client-only field), its
            // floor end is hostFloorCounter - already the previous floor at this point of BeginHostFloor.
            int checkpointFloor = hosting ? hostFloorCounter : myFloor;
            long residualUnresolved = goopUnresolvedOpIds.Count;
            if (residualUnresolved > 0)
            {
                if (sessionStarted && myFloor > 0)
                {
                    goopRepairResidualPending = true;
                    goopRepairResidualUnresolved = (int)residualUnresolved;
                    goopRepairResidualCut = GoopCut();
                    goopRepairResidualExpected = goopNextExpectedOpId;
                    goopRepairResidualFloor = myFloor;
                    goopRepairResidualEpoch = (int)sessionEpoch;
                    goopRepairResidualWire = GoopResidualWireToken();
                }
                else
                {
                    goopRepairResidualTeardowns++;
                    LogBoth("Goop repair residual at teardown: unresolved=" + residualUnresolved
                        + " cut=" + GoopCut() + " expected=" + goopNextExpectedOpId
                        + " floor=" + checkpointFloor + " epoch=" + sessionEpoch);
                    LogGoopConvergenceCheckpoint("teardown", checkpointFloor);
                }
            }
            // P1 (momus): the closing checkpoint belongs to the *floor*, not to the residual.  The
            // host never carries unresolved ids, so a checkpoint only inside the residual block made
            // acceptance 4 unpairable (host silent; client only on a holey floor).  One row per end
            // per floor end; the teardown case above has its own stage and is not paired.
            // C10: myFloor is the client's own floor field (only the descriptor path writes it), so
            // the host must use its own counter or it would never log a checkpoint at all.
            if (sessionStarted && checkpointFloor > 0) LogGoopConvergenceCheckpoint("floor-end", checkpointFloor);
            // Close the ending epoch before anything is cleared: the counters a reader compares are
            // cumulative, so its closing stamps/applied/gap are captured here and the new epoch's
            // baseline is taken from this same instant (`:eplast` is the epoch that just ended).
            // The receive-pump peak is epoch-scoped too, because `pumpLeftoverPeak` is a global max.
            goopLastEpochStamps = goopStamps - goopEpochStartStamps;
            goopLastEpochApplied = goopOpsApplied - goopEpochStartOpsApplied;
            goopLastEpochGap = goopGapDetected - goopEpochStartGap;
            // #254: the per-cell classes are compared per floor epoch, so the four published and the
            // four native counts close here with everything else and the new epoch's baselines are
            // taken from the same instant.
            goopLastEpochCellPubAdd = goopCellPublishedAdd - goopEpochStartCellPubAdd;
            goopLastEpochCellPubRemove = goopCellPublishedRemove - goopEpochStartCellPubRemove;
            goopLastEpochCellPubIgnite = goopCellPublishedIgnite - goopEpochStartCellPubIgnite;
            goopLastEpochCellPubForceClear = goopCellPublishedForceClear - goopEpochStartCellPubForceClear;
            goopLastEpochCellNatAdd = goopNativeCellAdds - goopEpochStartCellNatAdd;
            goopLastEpochCellNatRemove = goopNativeCellRemoves - goopEpochStartCellNatRemove;
            goopLastEpochCellNatIgnite = goopNativeCellIgnites - goopEpochStartCellNatIgnite;
            goopLastEpochCellNatForceClear = goopNativeCellForceClears - goopEpochStartCellNatForceClear;
            goopEpochIndex++;
            goopEpochStartStamps = goopStamps;
            goopEpochStartOpsReceived = goopOpsReceived;
            goopEpochStartOpsApplied = goopOpsApplied;
            goopEpochStartOpsSkipped = goopOpsSkipped;
            goopEpochStartReplayDuplicates = goopReplayDuplicates;
            goopEpochStartOpsDeferred = goopOpsDeferredWhileLoading;
            goopEpochStartGap = goopGapDetected;
            goopEpochStartCellPubAdd = goopCellPublishedAdd;
            goopEpochStartCellPubRemove = goopCellPublishedRemove;
            goopEpochStartCellPubIgnite = goopCellPublishedIgnite;
            goopEpochStartCellPubForceClear = goopCellPublishedForceClear;
            goopEpochStartCellNatAdd = goopNativeCellAdds;
            goopEpochStartCellNatRemove = goopNativeCellRemoves;
            goopEpochStartCellNatIgnite = goopNativeCellIgnites;
            goopEpochStartCellNatForceClear = goopNativeCellForceClears;
            goopEpochStartPumpFrames = pumpFramesWithLeftover;
            pumpLeftoverEpochPeak = 0;
            goopBatch.Clear();
            pendingGoopOps.Clear();
            receivedGoopOps.Clear();
            goopBatchSent = 0;
            goopClientNativeDecayRemoving = false;
            goopPeerSentDefFingerprints.Clear();
            goopJournal.Clear();
            goopResendQueue.Clear();
            ClearGoopResendJobs();
            goopFlushAt = -1f;
            appliedGoopSequence = 0;
            hasAppliedGoopSequence = false;
            goopSnapshotRequired = false;
            goopDeferredPrompt = false;
            goopRepairSigLowest = goopRepairSigExpected = 0UL;
            goopRepairSigCut = 0;
            goopRepairSigCount = 0;
            goopBaselineProactiveAt = -1000f;
            goopWatermarkThrough = 0;
            goopWatermarkAt = 0f;
            goopWatermarkPacket = null;
            goopDeferredLiveFrom = 0;
            goopClock.Reset();
            goopSelfTestFrame = 0;
            // The op-id space is *session* state and deliberately survives the floor.  Both ends clear
            // here at their own floor change - the host in BeginHostFloor, the receiver when it accepts
            // the descriptor, and the lock-step load puts those seconds apart - so a per-floor restart
            // lets the receiver judge the new floor's ids against the *previous* floor's applied set:
            // an id it already applied comes back a duplicate, its cells are never laid, and the hole
            // pins the cut.  That is also the one hazard that makes widening the hole list unsafe
            // below, and it is the most likely cause of the E6 regression this file records: noting a
            // refused id that belongs to a generation the host can no longer deliver leaves a hole
            // nothing can fill, so the clean-link case (`T06-01/024-reset-clean`) never converged while
            // the wi-fi counters stayed literally unchanged.  With one id space for the session the
            // receiver's "already applied" answer is about *this* sequence, so a refused id is always
            // something the host stamped and can still replay or settle.
            // This run's boss floor (`20260921-001147-758`) does *not* prove the collision fired:
            // `applied` was still 1 when the floor started, so the applied set held no previous-floor
            // ids there.  It is kept as the structural precondition, not as this run's diagnosis.
            // `appliedGoopOpPrefix` and the applied window are part of the same dedup state and stay
            // with it.
            goopUnresolvedOpIds.Clear();
            goopUnresolvedAsks.Clear();
            goopUnresolvedDropped = 0;
            goopRepairPending = false;
            goopBaselineTailPending = false;
            goopRepairNextAt = 0f;
            goopRepairNoProgress = 0;
            goopRepairSnapshotWait = 0;
            goopRepairStalls = 0;
            goopRepairLastCut = 0u;
            goopRepairStallAt = -1f;
            goopRepairStallLogged = false;
            goopRepairWaitLogged = false;
            goopRepairReason = "";
            // P0-1: the baseline-request throttle is per floor/generation, like the rest.
            goopBaselineRequested = false;
            goopBaselineRequestedAt = -1000f;
            // D2: the table need is per floor too; the shape-reject baseline is re-read so a
            // counter that did not move on this floor cannot arm the ask.
            goopDefinitionTableNeed = false;
            goopDefinitionNeedAt = -1000f;
            goopDefinitionShapeSeen = goopBaselineShapeRejects;
            goopDefinitions.Clear();
            goopReceivedDefinitionKeys.Clear();
            goopRegisteredDefinitionKeys.Clear();
            goopDefinitionIndex.Clear();
            goopDefinitionByName.Clear();
            goopDefinitionsDirty = false;
            // #256: the cached table bytes belong to the cleared definitions; pending request work and
            // the log ring are floor state too.
            goopDefinitionTableBytes = null;
            goopDefinitionResendPending = false;
            ClearGoopHostRequestSlots();
            goopPendingLogLines.Clear();
            goopProactiveCutPending = false;
            goopCutCollecting = false;
            goopRequestedFloor = -1;
            // P2-3 (M11): the baseline assembly/install queue is floor state too.
            ClearGoopBaselineFloorState();
            ClearFriendlyGoopFloorState();
        }

        // E6 判别诊断（只读，2026-09-19）：基线"分片到了却没装"的两种候选——
        // ① 每个已挂载的 chunk 都缺个别 part（分片级丢失、无重传）；② Begin 从未被接受（`chunks` 恒 0）。
        // 这里报告：已挂载块数 / 已收齐块数 / 缺的分片总数 / 第一个缺失样本 / 陈旧丢弃数。
        private string DescribeGoopBaselineAssembly()
        {
            int mounted = clientGoopBaselineParts.Count;
            int completeChunks = 0;
            int missingParts = 0;
            string sample = "none";
            foreach (KeyValuePair<long, GoopBaselineChunk> pair in clientGoopBaselineParts)
            {
                bool whole = true;
                bool[] received = pair.Value.received;
                for (int i = 0; i < received.Length; i++)
                {
                    if (received[i]) continue;
                    whole = false;
                    missingParts++;
                    if (sample == "none")
                        sample = pair.Key + "#" + i + "/" + received.Length;
                }
                if (whole) completeChunks++;
            }
            return ":bmount" + mounted + ":bwhole" + completeChunks + ":bmiss" + missingParts
                + ":bsample" + sample + ":bstale" + goopBaselineStaleDrops
                + ":brej" + goopBaselineShapeRejects + ":bparts" + goopBaselinePartsReceived;
        }

        private string DescribeGoopCounters()
        {
            return "gp=" + goopStamps + ":req" + goopRequestsReceived + ":ops" + goopOpsReceived
                + "/" + goopOpsApplied + ":skip" + goopOpsSkipped
                + ":dup" + goopReplayDuplicates + ":exp" + goopExpiredReplayRejects
                + ":unk" + goopUnknownDefinitions + ":inv" + goopInvalidDrops
                + ":def" + goopDefinitionTablesSent + "/" + goopDefinitionTablesReceived
                + ":mm" + goopDefinitionMismatches + ":of" + goopDefinitionOverflow
                + ":bl" + goopBaselineRequestsUnserved + ":dr" + goopDefinitionResends
                + ":uc" + goopUncoverableCuts
                + ":fbt" + goopFreshBaselineThrottled
                + ":brs" + goopBaselineRequestsSuppressed
                + ":gap" + goopGapDetected + ":rr" + goopReplayRequests + ":ru" + goopUnresolvedOpIds.Count
                + ":rd" + goopUnresolvedDropped
                // #253 D1/D2/D3: repair progress, per-id ask cap, in-flight suppression, residual
                // and the definition-table need counters (:exp keeps its old meaning = marker
                // receipts; :expi is the distinct-id count).
                + ":rqmax" + goopRepairAskMax + ":rcap" + goopRepairAskCapped
                + ":rwait" + goopRepairWaits + ":rescal" + goopRepairEscalations
                + ":stl" + goopRepairStallEvents + ":s2w" + goopRepairStallToAskMaxMs
                + ":rgf" + goopRepairResidualFloorEnds + ":rgtd" + goopRepairResidualTeardowns
                + ":expi" + goopExpiredDistinctIds
                + ":dmn" + goopDefinitionNeedEpisodes + ":drs" + goopDefinitionAsks
                + ":bpb" + goopRepairBaselineAckWhileBusy
                + ":fib" + goopFreshBaselineInFlight
                // #256: host request outbox and staged cut.  :h49n/:h49ms/:h49max are the handler's
                // own stopwatch samples (n, mean us, max us), so the ticket's handler-internal time
                // is readable from the same line as the frame-level samples.  :hqr queued, :hqd
                // handled, :hqs stale slot, :hqx floor drop, :hbp proactive offers, :hbu
                // execution-time CanOpen refusals, :hbc budget defers, :hba abandons (:hbj journal,
                // :hbd definitions, :hbf floor), :hbo starvation grants, :hcb hard-budget stops,
                // :hbr manager re-reads, :hbrs retry-cap abandons, :dbs table bytes built, :rq/:rb
                // replay jobs/datagrams, :skc settle markers built, :ucd uncoverable reroutes.
                + ":h49n" + goopHostHandlerCount
                + ":h49ms" + (goopHostHandlerCount > 0 ? (goopHostHandlerTicks * 1000000L) / System.Diagnostics.Stopwatch.Frequency / goopHostHandlerCount : 0L)
                + ":h49max" + (goopHostHandlerMaxTicks * 1000000L) / System.Diagnostics.Stopwatch.Frequency
                + ":hqr" + goopHostRequestQueued + ":hqd" + goopHostRequestHandled
                + ":hqs" + goopHostRequestStale + ":hqx" + goopHostRequestFloorDrops
                + ":hbp" + goopBaselineProactiveOffers + ":hbu" + goopHostRequestDeferred
                + ":hbc" + goopCutDeferredFrames
                + ":hba" + goopCutAbandons + ":hbj" + goopCutAbandonJournal
                + ":hbd" + goopCutAbandonDefinition + ":hbf" + goopCutAbandonFloor
                + ":hbo" + goopCutStarvedGrants + ":hcb" + goopCutBudgetOvershoots
                + ":hbr" + goopCutRetries + ":hbrs" + goopCutRetryAbandons
                + ":dbs" + goopDefinitionTablesBuilt
                + ":rq" + goopReplayJobs + ":rb" + goopReplayBuilt
                + ":skc" + goopSettleMarkersBuilt
                + ":ucd" + goopUncoverableReroutes
                + ":gx" + goopOpApplyFaults + ":gl" + goopOpsDeferredWhileLoading
                + ":gmm" + goopMissingManagerRejects + ":gko" + goopUnknownOpKindRejects
                + ":gdu" + goopUnresolvedDuplicateLogs
                // Round 3: op-family datagrams the receive backlog dropped (must stay 0 now that the
                // family is exempt from the soft budget), and how often the live flush was paced across
                // frames instead of bursting.
                + ":obd" + goopOpBacklogDrops + ":glp" + goopLiveFlushPaced
                // Round 3: how many journal ops the replay answers with a settle marker, and the id span
                // of the last such answer (see the resend builder).
                + ":erm" + goopExpiredReplayMarkers
                + ":sk" + goopSettleMarkersSent + "/" + goopSettleBandClamped
                + ":gds" + goopStaleDatagramDrops + ":glc" + goopLocalAuthorRejects
                + ":gao" + goopReplayAgedOps + ":gac" + goopReplayAgedCells
                + "/" + goopNativeAgeBoxSkips
                + ":tu" + goopTransformUnknowns
                // Source causality: `sc0` is a host cause that really was 0, `scr` is replayed adds
                // that handed the native entry a known cause instead of its -1 default, `scu` is
                // records whose form byte is an unknown format.
                + ":sc0" + goopSourceCauseZeroCaptured + ":scr" + goopSourceCauseReplays
                + ":scu" + goopCauseFormUnknowns
                // Per-epoch attribution (user ruling): the cumulative numbers above cannot say which
                // phase of a fight lost the ids.  `:epg` is the gap *of this epoch* and
                // `:epl<peak>f<frames>` carries the receive-pump leftovers of the same epoch
                // (`pumpLeftoverPeak` is a global max, so a per-epoch peak is tracked separately) - the
                // two sit next to each other so "the gap grew while the pump was overflowing" is one
                // line instead of two guesses.  `:eplast` is the epoch that just ended (stamps/applied/gap).
                + ":epn" + goopEpochIndex
                + ":eps" + (goopStamps - goopEpochStartStamps)
                + ":epr" + (goopOpsReceived - goopEpochStartOpsReceived)
                + ":epa" + (goopOpsApplied - goopEpochStartOpsApplied)
                + ":epk" + (goopOpsSkipped - goopEpochStartOpsSkipped)
                + ":epd" + (goopReplayDuplicates - goopEpochStartReplayDuplicates)
                + ":epw" + (goopOpsDeferredWhileLoading - goopEpochStartOpsDeferred)
                + ":epg" + (goopGapDetected - goopEpochStartGap)
                + ":epl" + pumpLeftoverEpochPeak + "f"
                + (pumpFramesWithLeftover - goopEpochStartPumpFrames)
                + ":eplast" + goopLastEpochStamps + "/" + goopLastEpochApplied + "/" + goopLastEpochGap
                // #254: per-cell classes.  Published (host) and native entry counts per kind, the
                // receive/apply/verify counts (client), then the exclusion buckets in the plan's
                // matrix order, the selftest injection count, hook failures and the per-epoch deltas.
                + ":gcpub" + goopCellPublishedAdd + "/" + goopCellPublishedRemove + "/"
                + goopCellPublishedIgnite + "/" + goopCellPublishedForceClear
                + ":gcnat" + goopNativeCellAdds + "/" + goopNativeCellRemoves + "/"
                + goopNativeCellIgnites + "/" + goopNativeCellForceClears
                + ":gcrecv" + goopCellRecvAdd + "/" + goopCellRecvRemove + "/"
                + goopCellRecvIgnite + "/" + goopCellRecvForceClear
                + ":gcapl" + goopCellAppliedAdd + "/" + goopCellAppliedRemove + "/"
                + goopCellAppliedIgnite + "/" + goopCellAppliedForceClear
                + ":gcvfy" + goopCellInjectedIgniteVerified + "/" + goopCellInjectedRemoveVerified
                + "/" + goopCellInjectedForceClearApplied
                + ":gcx" + goopCellFaults + "/" + goopCellRefused
                + ":gcex" + goopCellNestedPrim + "/" + goopCellNestedTransform + "/"
                + goopCellNestedAddPos + "/" + goopCellRmReadd + "/" + goopCellRmOp4 + "/"
                + goopCellRmForceClear + "/" + goopCellRmAbsent + "/" + goopCellRmOther + "/"
                + goopCellRmBulkSnapshot + "/" + goopCellApplySuppressed + "/"
                + goopCellInstallSuppressed + "/" + goopCellAddArgs + "/0/0/"
                + goopCellDedupe + "/" + goopCellNoDefinition
                + ":injected" + goopCellInjected + ":injTry" + goopCellSelfTestAttempts
                + ":cellHooks" + goopCellHookFailures + "/" + (goopCellCaptureUnsupported ? 1 : 0)
                + ":epgc" + (goopCellPublishedAdd - goopEpochStartCellPubAdd) + "/"
                + (goopCellPublishedRemove - goopEpochStartCellPubRemove) + "/"
                + (goopCellPublishedIgnite - goopEpochStartCellPubIgnite) + "/"
                + (goopCellPublishedForceClear - goopEpochStartCellPubForceClear) + "n"
                + (goopNativeCellAdds - goopEpochStartCellNatAdd) + "/"
                + (goopNativeCellRemoves - goopEpochStartCellNatRemove) + "/"
                + (goopNativeCellIgnites - goopEpochStartCellNatIgnite) + "/"
                + (goopNativeCellForceClears - goopEpochStartCellNatForceClear)
                + ":epgcL" + goopLastEpochCellPubAdd + "/" + goopLastEpochCellPubRemove + "/"
                + goopLastEpochCellPubIgnite + "/" + goopLastEpochCellPubForceClear + "n"
                + goopLastEpochCellNatAdd + "/" + goopLastEpochCellNatRemove + "/"
                + goopLastEpochCellNatIgnite + "/" + goopLastEpochCellNatForceClear
                + ", " + DescribeGoopNative()
                + ", " + DescribeGoopBaseline()
                + DescribeGoopBaselineAssembly()
                + " " + DescribeCorpseSync();
        }

        // ---- request ------------------------------------------------------
        // ---- #256 host request outbox -------------------------------------------------
        // The receive handler only parses, applies the arrival-time gates and records work here.
        // TickGoopBaselineCut owns the snapshot cut, TickGoopDefinitions owns the cached table
        // broadcast and TickGoopResend owns the replay/settle datagram build, so the receive pump
        // is never held by a snapshot.
        private struct GoopHostRequestWork
        {
            public Peer peer;
            public int slot;
            public Guid incarnation;
            public ushort floor;
            public uint cut;
            public ulong bandFirst;
            public byte want;
            public bool hasBaseline;
            public bool freshCut;
            public bool hasSettle;
            public bool hasReplay;
            public float firstAt;
            public float lastAt;
            public int arrivals;
        }
        private const int GoopHostRequestSlots = MaxPeers + 1;
        private readonly GoopHostRequestWork[] goopHostRequests = new GoopHostRequestWork[GoopHostRequestSlots];
        private const int GoopPendingLogCapacity = 64;
        private readonly Queue<string> goopPendingLogLines = new Queue<string>();
        private byte[] goopDefinitionTableBytes;
        private bool goopDefinitionResendPending;
        private long goopDefinitionTablesBuilt;
        private long goopHostRequestQueued, goopHostRequestHandled, goopHostRequestStale, goopHostRequestFloorDrops, goopHostRequestDeferred;
        private long goopHostHandlerCount, goopHostHandlerTicks, goopHostHandlerMaxTicks;
        private long goopLogRingDrops;
        private bool goopCutCollecting;
        private ulong goopGlobalClearWatermark;
        private bool goopProactiveCutPending;
        private float goopProactiveCutAt = -1000f;
        private int goopProactiveCutFloor;
        private bool goopReplayJobActive;
        private Peer goopReplayJobPeer;
        private Guid goopReplayJobIncarnation;
        private int goopReplayJobSlot;
        private ushort goopReplayJobFloor;
        private uint goopReplayJobCut;
        private readonly List<GoopOp> goopReplayJobValid = new List<GoopOp>();
        private int goopReplayJobIndex;
        private long goopReplayJobs, goopReplayBuilt;
        private bool goopSettleJobActive;
        private Peer goopSettleJobPeer;
        private Guid goopSettleJobIncarnation;
        private int goopSettleJobSlot;
        private ushort goopSettleJobFloor;
        private ulong goopSettleJobFirst;
        private int goopSettleJobCount;
        private int goopSettleJobSent;
        private ulong goopSettleJobSpan;
        private ulong goopSettleJobJournalFirst;
        private long goopSettleJobs, goopSettleMarkersBuilt;
        private long goopUncoverableReroutes;

        // A client asks for the floor's journal (and, when its cut is older than
        // the journal, the cell baseline) once per floor, after the native load
        // finished and the descriptor is live.
        private int goopRequestedFloor = -1;

        // 0x49 is already a floor-scoped reliable control row. In the reverse
        // direction the host asks peers to compare their cut with its head.
        // Repeat even when the map is empty or no more ops follow a UDP loss.
        private float goopWatermarkAt;
        private uint goopWatermarkThrough;
        private byte[] goopWatermarkPacket;

        private void TickGoopWatermark()
        {
            if (hostFloorCounter <= 0 || sessionEpoch == 0 || Time.unscaledTime < goopWatermarkAt) return;
            goopWatermarkAt = Time.unscaledTime + 1f;
            if (goopWatermarkPacket == null)
                goopWatermarkPacket = GoopWire.BuildRequest((ushort)hostFloorCounter, 0,
                    GoopWire.RequestWantReplay, ProtocolRevision);
            // Operation ids span floors, but old-floor gaps cannot be replayed
            // here. An empty journal means this floor has no published ops.
            ulong head = goopJournal.Count == 0 ? 0UL : nextGoopOpId - 1UL;
            GoopWire.WriteUInt32(goopWatermarkPacket, 8, (uint)Math.Min(head, uint.MaxValue));
            BroadcastWorldPacket(goopWatermarkPacket);
        }

        private void HandleGoopWatermark(byte[] packet)
        {
            byte want;
            uint published;
            ushort floor;
            GoopWireError error;
            if (!GoopWire.TryReadRequest(packet, ProtocolRevision, out floor, out published, out want, out error)
                || want != GoopWire.RequestWantReplay || floor != myFloor || published < goopWatermarkThrough)
                return;
            goopWatermarkThrough = published;
            if (clientGoopBaselineId != 0 || goopSnapshotRequired) return;
            if (GoopCut() < published)
            {
                // Allow queued or reordered live packets a short head start.
                // Later announcements never postpone an outstanding repair.
                if (!goopBaselineTailPending && !goopRepairPending && goopUnresolvedOpIds.Count == 0)
                    goopRepairNextAt = Math.Max(goopRepairNextAt, Time.unscaledTime + 0.25f);
                goopBaselineTailPending = true;
            }
            else if (published == 0 || !goopTransformBaselineCut.HasValue || published >= goopTransformBaselineCut.Value)
                goopBaselineTailPending = false;
        }

        // D2 (#253): record one "the table is really missing" episode.  The 2s debounce keeps a
        // single lost table from being counted once per refused op; the bit itself is cleared as
        // soon as a request carries it (GoopDefinitionWant), so the host answers at most once.
        private void NoteGoopDefinitionNeed()
        {
            float now = Time.unscaledTime;
            if (!goopDefinitionTableNeed || now - goopDefinitionNeedAt > 2f)
                goopDefinitionNeedEpisodes++;
            goopDefinitionTableNeed = true;
            goopDefinitionNeedAt = now;
        }

        // D2 (#253): the Definitions want bit, consumed on use.  The request itself is unchanged
        // (14 bytes, offset 13 still 0), so the revision stays whatever the GO base carries.
        private byte GoopDefinitionWant()
        {
            if (!goopDefinitionTableNeed) return 0;
            goopDefinitionTableNeed = false;
            goopDefinitionAsks++;
            return GoopWire.RequestWantDefinitions;
        }

        private void TickGoopRequest()
        {
            if (!IsClient || !sessionStarted || sessionEpoch == 0) return;
            if (currentFloorDescriptor == null || clientLoadingFloor != null
                || pendingStartSeen || followLoadTimer >= 0f) return;
            if (myFloor <= 0 || myFloor == goopRequestedFloor) return;
            goopRequestedFloor = myFloor;
            // Replay + the negotiated table: a client that loads the floor after the host's
            // one-shot table send has no way to resolve any op - but only an end that has
            // evidence it lacks the table asks for it (:dr <= :drs <= :dmn).
            if (goopDefinitions.Count == 0) NoteGoopDefinitionNeed();
            byte want = (byte)(GoopWire.RequestWantReplay | GoopDefinitionWant());
            if (goopBaselineRequested && GoopBaselineWantAllowed(Time.unscaledTime)) want |= GoopWire.RequestWantBaseline;
            SendWorldPacket(GoopWire.BuildRequest((ushort)myFloor, GoopCut(), want, ProtocolRevision), manualPeer);
        }

        // P0-1: allow the baseline want bit at most once per GoopBaselineRepeatSeconds.
        // The throttle is armed by the first request and by every granted request, so
        // the receiver keeps its original prompt ask but cannot re-ask while the host
        // is still assembling/sending the answer.
        private bool GoopBaselineWantAllowed(float now)
        {
            // D3 (#253): a snapshot whose install is in progress IS the answer in flight; asking
            // for another one only makes the host cut again.  The suppression covers exactly
            // Installing/Committing (Committing is #252's new phase, matched by symbol - never by
            // a numeric phase value) and leaves AwaitingParts/AwaitingEnd free so the watchdog can
            // still re-ask on an assembly timeout.
            if (clientGoopBaselineId != 0
                && (clientGoopBaselinePhase == GoopBaselinePhaseInstalling
                    || clientGoopBaselinePhase == GoopBaselinePhaseCommitting))
            {
                goopRepairBaselineAckWhileBusy++;
                return false;
            }
            if (now - goopBaselineRequestedAt < GoopBaselineRepeatSeconds)
            {
                goopBaselineRequestsSuppressed++;
                return false;
            }
            goopBaselineRequestedAt = now;
            return true;
        }

        // The next op id this client expects and the ids it knows are still
        // missing or unappliable.  A gap in a received datagram and a refusal the
        // host can answer (its definition table never arrived) both land here, so
        // one bounded repair loop covers both.
        private ulong goopNextExpectedOpId = 1UL;
        private ulong goopCutApplied;
        private readonly List<ulong> goopUnresolvedOpIds = new List<ulong>();
        private long goopUnresolvedDropped;
        private bool goopRepairPending;
        private bool goopBaselineTailPending;
        private float goopRepairNextAt;
        private string goopRepairReason = "";
        // #1447：goopRepairGaveUp（:rg）已退役——#253 C4 已移除放弃路径，改由无进展/达上限后升级基线快照（goopRepairEscalations）。
        private long goopExpiredReplaySettled;
        private ulong goopGapDetected;
        private long goopExpiredReplayMarkers;
        private long goopReplayRequests;
        private bool goopBaselineRequested;
        // P0-1: the moment the receiver last asked the host for its real cells.  A
        // baseline transfer is a bulk snapshot (tens of thousands of cells on a
        // goop-heavy floor); asking again before the previous answer has had a
        // chance to arrive and drain only makes the host cut a fresh snapshot each
        // time, which is exactly the "baseline id 658 -> 671+, one every 0.1-0.5s"
        // storm.  The first ask is immediate; repeats are rate-limited.
        private float goopBaselineRequestedAt = -1000f;
        private const float GoopBaselineRepeatSeconds = 1.5f;
        private long goopBaselineRequestsSuppressed;
        // R9.3 follow-up: a replay that stops moving the cut is escalated to the baseline channel.
        private const int GoopRepairStallLimit = 3;
        private uint goopRepairLastCut;
        private int goopRepairStalls;
        private long goopBaselineEscalations;

        // D2 (#253): the definition wire table is only asked for when this end has evidence it
        // is missing; the bit is cleared on send and only re-armed by a new need episode (2s
        // debounce), so the host answers at most once per request and :dr <= :drs <= :dmn.
        private bool goopDefinitionTableNeed;
        private float goopDefinitionNeedAt = -1000f;
        private long goopDefinitionNeedEpisodes, goopDefinitionAsks;
        private long goopDefinitionShapeSeen;
        // D1 (#253): per-id replay ask counts, bounded by GoopUnresolvedCapacity by construction
        // (entries are added with the unresolved id and removed when it is applied or settled).
        private readonly Dictionary<ulong, byte> goopUnresolvedAsks = new Dictionary<ulong, byte>();
        private int goopRepairNoProgress;
        private int goopRepairSnapshotWait;
        private float goopRepairStallAt = -1f;
        // C11 (momus): the stall diagnostics used to print every repair tick (10250 lines in R1).
        // Only the *edges* are logged now; :stl/:rescal/:s2w keep their counter semantics.
        private bool goopRepairStallLogged, goopRepairWaitLogged;
        private long goopRepairStallEvents, goopRepairAskMax, goopRepairAskCapped, goopRepairWaits;
        private long goopRepairEscalations, goopRepairStallToAskMaxMs, goopRepairBaselineAckWhileBusy;
        private long goopExpiredDistinctIds;
        private ulong goopRepairSigLowest, goopRepairSigExpected;
        private uint goopRepairSigCut;
        private int goopRepairSigCount;
        // S8 (#253): a floor that ends with holes is reported once on the *next* floor (so the
        // :rgf residual is not counted from a teardown), and a teardown is counted separately.
        private bool goopRepairResidualPending;
        private int goopRepairResidualFloor, goopRepairResidualEpoch, goopRepairResidualUnresolved;
        private uint goopRepairResidualCut;
        private ulong goopRepairResidualExpected;
        private uint goopRepairResidualWire;
        private long goopRepairResidualFloorEnds, goopRepairResidualTeardowns;

        // Used by the receiver itself and by the in-case baseline check: keep asking
        // for the snapshot through the bounded repair loop until it is installed.
        private void RequestGoopBaseline(string reason)
        {
            if (!IsClient || !sessionStarted || sessionEpoch == 0) return;
            // P0-1: a fresh escalation should ask promptly, so the throttle is armed
            // to "long ago" whenever the baseline want transitions from off to on.
            if (!goopBaselineRequested) goopBaselineRequestedAt = -1000f;
            goopBaselineRequested = true;
            goopRepairNoProgress = 0;
            goopRepairSnapshotWait = 0;
            RequestGoopReplay(reason);
        }

        // The inverse of NoteGoopUnresolved for an id the host has settled: the terrain it described
        // does not exist on the host any more, so this receiver is not missing anything by not having
        // it, and the cut can move past it.
        private void SettleGoopOp(ulong opId)
        {
            if (!goopUnresolvedAsks.Remove(opId)) return;
            goopUnresolvedOpIds.Remove(opId);
            goopExpiredReplaySettled++;
            // A settle is new information: the host has just said this id needs no delivery, so the
            // covered prefix can move and the next request can ask for a cut the journal now covers.
            // D1: the settle is progress, so the no-progress counter restarts; only when something is
            // still missing is there anything to ask for (otherwise the snapshot want goes with it).
            if (goopUnresolvedOpIds.Count > 0)
            {
                goopRepairNoProgress = 0;
                goopRepairPending = true;
            }
            else GoopRepairSettled();
        }

        // The receiver's op stream is whole again: stop asking for bulk snapshots.  The want bit does not
        // clear itself (`RequestGoopBaseline` sets it; only a floor change or this reset clears it), so
        // one stalled repair kept every later request dragging a fresh snapshot with it: measured on the
        // boss floor as `bparts3062` on a client and ~34 snapshots of 26 chunks inside one fight, each
        // re-queueing 4077 cells and 90-odd datagrams.  That flood shares the link with the op replay
        // that is trying to close the same gap, so it starves the very channel it was meant to unblock.
        private void GoopRepairSettled()
        {
            goopRepairNoProgress = 0;
            goopRepairSnapshotWait = 0;
            // Settling an unrelated op gap cannot supply the missing baseline End.
            if (clientGoopBaselineId != 0 && goopBaselineRequested) return;
            goopRepairPending = goopSnapshotRequired;
            goopBaselineRequested = goopSnapshotRequired;
        }

        private void PublishGoopBaselineCut(ulong opCut)
        {
            ResetGoopFloods(); // pre-install writes must never reach the restored terrain
            goopTransformBaselineCut = opCut;
            goopCellBurns.Clear();
            if (goopRestoredBurnId == clientGoopBaselineId)
            {
                foreach (var pair in goopRestoredBurns)
                {
                    GoopTransformTiming.Burn burn = pair.Value;
                    burn.burnOpId = opCut;
                    goopCellBurns[pair.Key] = burn;
                }
            }
            goopRestoredBurns.Clear();
            goopTransformOwners.Clear();
            goopCellCreations.Clear();
            for (int remaining = pendingGoopOps.Count; remaining > 0; remaining--)
            {
                PendingGoopOp pending = pendingGoopOps.Dequeue();
                if (pending.op.opId > opCut) pendingGoopOps.Enqueue(pending);
            }
            // Installation replaces terrain, so pre-cut operations must never replay it.
            // Post-cut traffic is requested afresh after the install barrier releases.
            appliedGoopOpPrefix = opCut;
            goopCutApplied = opCut;
            goopNextExpectedOpId = opCut + 1UL;
            appliedGoopOpIds.Clear();
            appliedGoopOpOrder.Clear();
            goopUnresolvedOpIds.Clear();
            goopUnresolvedAsks.Clear();
            goopSnapshotRequired = false;
            goopBaselineRequested = false;
            goopRepairNoProgress = 0;
            goopRepairSnapshotWait = 0;
            goopWatermarkThrough = 0;
            goopBaselineTailPending = true;
            RequestGoopReplay("baseline-tail");
        }

        private void NoteGoopUnresolved(ulong opId, bool stamped)
        {
            // E6 实验记录（2026-09-19）：曾把这里的早退条件从 `opId <= goopCutApplied` 改成
            // `IsGoopOpApplied(opId)`，试图让"定义缺失时被拒、随后 cut 前移"的 op 继续参与重放。
            // 结果：**弱网下计数逐字不变**（`r1-20260920-014357-092` 与修前同签名），
            // 而**干净链路出现回归**——同用例 `r1-20260920-014924-129` 变成 `infra=INVALID`
            // （`coordinator T06-01/024-reset-clean: not all roles completed their predicate`），
            // 改动前 `r1-20260920-004239-633` 是 `infra=PASS product=PASS`。
            // ⇒ 对**被拒**的 op 仍用原判据（`goopCutApplied` 是"已应用的最大 id"）：被拒的 id 在旧实现里
            // 可能属于主机再也投不出的世代（每层重置 id + 两端各自清账），把这类 id 记成缺口会让
            // 收敛判据永远不满足——这正是当时那次回归的机理。id 空间改成整场会话单调（见 `ClearGoopState`）
            // 且 `IsGoopOpApplied` 变成按构造为真之后，被拒的 id 也一定可被投递，这条保守判据就只是保守，
            // 不再是正确性必需；要放开它，得先用 `T06-01/024-reset-clean` 当门。
            // 但**收包缺口**（`stamped`）是另一回事：它夹在两个本端已收到的 id 之间，主机必然盖过这个
            // 号，因此一定可被投递（日志重放，或日志裁掉后由 settle band/snapshot 收尾），记下来才是
            // 安全的——否则 `goopCutApplied` 已经越过它时会被静默丢弃，cut 直接跳过这个真实的洞，
            // 而 cut 是唯一能指名要 id 的通道（见 `GoopCut()`/`BuildRequest`）。已应用的 id 由**调用方**
            // 用 `IsGoopOpApplied` 过滤掉：把一个已应用的 id 记成缺口，等于让 cut 永远停在它下面
            // （它的重放只会被判重），那种洞谁也填不上。
            if (!stamped && opId <= goopCutApplied) return;
            // The ask ledger already indexes every tracked hole. Check duplicates
            // before capacity, including repeated refusals while the window is full.
            if (!goopUnresolvedAsks.ContainsKey(opId))
            {
                if (goopUnresolvedOpIds.Count >= GoopUnresolvedCapacity)
                {
                    goopUnresolvedDropped++;
                    // Several small gaps or a dependent op after exactly 512
                    // holes can overflow without tripping the single-gap gate.
                    if (!goopSnapshotRequired)
                    {
                        goopSnapshotRequired = true;
                        RequestGoopBaseline("unresolved-capacity");
                    }
                    return;
                }
                goopUnresolvedOpIds.Add(opId);
                goopUnresolvedAsks.Add(opId, 0);
            }
            goopRepairPending = true;
            if (string.IsNullOrEmpty(goopRepairReason)) goopRepairReason = "new-gap";
        }

        private ulong MinGoopUnresolved()
        {
            ulong lowest = ulong.MaxValue;
            for (int i = 0; i < goopUnresolvedOpIds.Count; i++)
                if (goopUnresolvedOpIds[i] < lowest) lowest = goopUnresolvedOpIds[i];
            return lowest;
        }

        private void RequestGoopReplay(string reason)
        {
            if (!IsClient || !sessionStarted || sessionEpoch == 0) return;
            goopRepairPending = true;
            if (string.IsNullOrEmpty(goopRepairReason)) goopRepairReason = reason;
        }

        // Bounded repair: while the covered prefix is broken, ask for the table
        // and for everything above the cut.  Every answer keeps the original op
        // ids, so a repair that overlaps what already arrived is a no-op there.
        // N7: an integer token for the wire session (first four Guid bytes as 8 hex digits); the
        // diag and log lines carry integers only, never a variable-length string.
        private uint GoopResidualWireToken()
        {
            byte[] raw = wireSessionId.ToByteArray();
            return raw.Length >= 4 ? System.BitConverter.ToUInt32(raw, 0) : 0u;
        }

        // S7/§6.1: one fixed-length checkpoint per floor end so both ends can be aligned by
        // (floor, epoch) - the digest is the same one the periodic diag publishes.
        private void LogGoopConvergenceCheckpoint(string stage, int floor)
        {
            DescribeGoopCellDigest();
            LogBoth("Goop convergence checkpoint " + stage + " floor=" + floor + " epoch=" + sessionEpoch
                + " cells=" + goopDigestCells + "/" + goopDigestSum.ToString("X8")
                + " raw" + goopDigestRawCells + "/" + goopDigestRawSum.ToString("X8")
                + " managers=" + goopDigestManagers + " samples=" + goopDigestSampleCount);
        }

        // S8: the pending residual is settled on the next floor's first client tick, never counted
        // from the floor that produced it (a teardown is counted in ClearGoopState instead).
        private void CheckGoopRepairResidual()
        {
            if (!goopRepairResidualPending) return;
            if (!sessionStarted || myFloor <= 0) { goopRepairResidualPending = false; return; }
            if (myFloor == goopRepairResidualFloor) return;
            goopRepairResidualPending = false;
            goopRepairResidualFloorEnds++;
            LogBoth("Goop repair residual at floor end: unresolved=" + goopRepairResidualUnresolved
                + " cut=" + goopRepairResidualCut + " expected=" + goopRepairResidualExpected
                + " floor=" + goopRepairResidualFloor + " epoch=" + goopRepairResidualEpoch
                + " wire=" + goopRepairResidualWire.ToString("X8"));
        }

        private void TickGoopRepair()
        {
            if (!IsClient || !sessionStarted || sessionEpoch == 0) return;
            // P0-2: re-pull a baseline that was announced but never completed.
            TickGoopBaselineWatchdog();
            // D2: a rejected Begin/chunk is evidence the op stream cannot be followed from the
            // journal (the same reason the unknown-definition branch asks), so it re-arms the
            // table ask; the 2s debounce keeps one rejected baseline from counting as many.
            if (goopBaselineShapeRejects != goopDefinitionShapeSeen)
            {
                goopDefinitionShapeSeen = goopBaselineShapeRejects;
                NoteGoopDefinitionNeed();
            }
            // Ops deferred because this end was still loading the level are the *only* thing that can
            // pin the cut at that moment (`:gl`), and every frame spent waiting is a frame in which
            // the host's journal may trim past them.  The moment the floor is live, ask again instead
            // of waiting for the 0.5 s cadence or for the stall detector to escalate.
            if (goopDeferredPrompt && !(GameManager.Instance != null && GameManager.Instance.IsLoadingLevel))
            {
                goopDeferredPrompt = false;
                goopRepairPending = true;
                goopRepairNoProgress = 0;
                goopRepairNextAt = 0f;
            }
            // A trigger can overtake its live packet. Re-check the observed
            // watermark after draining instead of requesting a redundant replay.
            if (goopBaselineTailPending && goopWatermarkThrough != 0 && GoopCut() >= goopWatermarkThrough
                && (!goopTransformBaselineCut.HasValue || goopWatermarkThrough >= goopTransformBaselineCut.Value))
                goopBaselineTailPending = false;
            if (!goopRepairPending && !goopBaselineTailPending && goopUnresolvedOpIds.Count == 0) return;
            if (myFloor <= 0) return;
            float now = Time.unscaledTime;
            if (now < goopRepairNextAt) return;
            bool busy = clientGoopBaselineId != 0 && clientGoopBaselinePhase != GoopBaselinePhaseIdle;
            // S1 (D1): while a snapshot is in flight, or the gap-capacity flag raised one, a replay
            // cannot apply - every op would be refused by the snapshot gate above.  Only the
            // baseline channel is asked, and only within its 1.5s window, so one episode cannot
            // turn into a request storm. An unconfirmed host transfer can coalesce
            // every ask for 30s. A sent request is not evidence of a replacement.
            if (busy || goopSnapshotRequired)
            {
                goopRepairPending = true;
                goopRepairNextAt = now + GoopReplayRequestSeconds;
                if (goopRepairSnapshotWait >= GoopRepairSnapshotWaitCap)
                {
                    goopRepairSnapshotWait = 0;
                    goopRepairNoProgress = 0;
                    if (goopSnapshotRequired) goopBaselineRequested = true;
                    return;
                }
                if (!goopBaselineRequested) return;
                goopRepairSnapshotWait++;
                if (!GoopBaselineWantAllowed(now))
                {
                    goopRepairWaits++;
                    return;
                }
                goopReplayRequests++;
                byte wantBusy = (byte)(GoopWire.RequestWantBaseline | GoopDefinitionWant());
                SendWorldPacket(GoopWire.BuildRequest((ushort)myFloor, GoopCut(), wantBusy, ProtocolRevision), manualPeer);
                return;
            }
            // S0 (D1): the replay path.  Progress is measured on (lowest unresolved id, cut,
            // expected id, hole count): unchanged across GoopRepairNoProgressLimit attempts means
            // replaying cannot help, and the host's real cells are the only answer left.
            ulong lowest = MinGoopUnresolved();
            uint cut = GoopCut();
            bool changed = lowest != goopRepairSigLowest || cut != goopRepairSigCut
                || goopNextExpectedOpId != goopRepairSigExpected
                || goopUnresolvedOpIds.Count != goopRepairSigCount;
            if (changed)
            {
                goopRepairSigLowest = lowest;
                goopRepairSigCut = cut;
                goopRepairSigExpected = goopNextExpectedOpId;
                goopRepairSigCount = goopUnresolvedOpIds.Count;
                goopRepairNoProgress = 0;
            }
            else if (!goopBaselineTailPending || goopUnresolvedOpIds.Count != 0) goopRepairNoProgress++;
            int capped = 0;
            for (int i = 0; i < goopUnresolvedOpIds.Count; i++)
            {
                byte asked;
                if (goopUnresolvedAsks.TryGetValue(goopUnresolvedOpIds[i], out asked)
                    && asked >= GoopRepairAskPerIdCap) capped++;
            }
            goopRepairAskCapped = capped;
            if (goopUnresolvedOpIds.Count > 0 && cut == goopRepairLastCut) goopRepairStalls++;
            else
            {
                goopRepairStalls = 0;
                goopRepairStallLogged = false;
                goopRepairWaitLogged = false;
            }
            goopRepairLastCut = cut;
            bool escalate = goopRepairNoProgress >= GoopRepairNoProgressLimit
                || (goopUnresolvedOpIds.Count > 0 && capped >= goopUnresolvedOpIds.Count)
                || goopRepairStalls >= GoopRepairStallLimit;
            if (escalate)
            {
                bool stallEvent = goopRepairStalls >= GoopRepairStallLimit;
                goopBaselineRequested = true;
                goopRepairEscalations++;
                goopRepairSnapshotWait = 0;
                if (stallEvent)
                {
                    goopRepairStallEvents++;
                    goopRepairStallAt = now;
                    if (!goopRepairStallLogged)
                    {
                        goopRepairStallLogged = true;
                        LogBoth("Goop replay stalled at cut=" + cut + " for " + goopRepairStalls
                            + " attempts (unresolved=" + goopUnresolvedOpIds.Count
                            + " expected=" + goopNextExpectedOpId
                            + "): asking for the host's real cells instead");
                    }
                }
                goopRepairPending = true;
                goopRepairNextAt = now;      // same tick: the baseline-only request goes out here
                if (GoopBaselineWantAllowed(now))
                {
                    byte wantEscalated = (byte)(GoopWire.RequestWantBaseline | GoopDefinitionWant());
                    goopReplayRequests++;
                    SendWorldPacket(GoopWire.BuildRequest((ushort)myFloor, cut, wantEscalated, ProtocolRevision), manualPeer);
                    // C10: the escalation ask is the evidence a stall line is paired with; the normal
                    // replay path has its own line but this branch used to send silently.
                    goopRepairWaitLogged = false;
                    LogBoth("Goop repair escalate (stall): cut=" + cut + " expected=" + goopNextExpectedOpId
                        + " unresolved=" + goopUnresolvedOpIds.Count + " want=" + wantEscalated
                        + " stall=" + (stallEvent ? 1 : 0));
                    if (stallEvent)
                    {
                        long stallMs = (long)((now - goopRepairStallAt) * 1000f);
                        if (stallMs > goopRepairStallToAskMaxMs) goopRepairStallToAskMaxMs = stallMs;
                    }
                }
                else
                {
                    goopRepairWaits++;
                    if (!goopRepairWaitLogged)
                    {
                        goopRepairWaitLogged = true;
                        LogBoth("Goop repair escalate (stall): cut=" + cut + " expected=" + goopNextExpectedOpId
                            + " unresolved=" + goopUnresolvedOpIds.Count + " wait=1 stall=" + (stallEvent ? 1 : 0));
                    }
                }
                return;
            }
            // Replay: ask for every hole (the host answers with the ids above the cut), counting the
            // per-id asks so one id cannot be asked for more than GoopRepairAskPerIdCap times.
            goopRepairNextAt = now + GoopReplayRequestSeconds;
            goopReplayRequests++;
            long maxAsk = 0;
            for (int i = 0; i < goopUnresolvedOpIds.Count; i++)
            {
                ulong id = goopUnresolvedOpIds[i];
                byte asked;
                goopUnresolvedAsks.TryGetValue(id, out asked);
                if (asked < GoopRepairAskPerIdCap) { asked++; goopUnresolvedAsks[id] = asked; }
                if (asked > maxAsk) maxAsk = asked;
            }
            if (maxAsk > goopRepairAskMax) goopRepairAskMax = maxAsk;
            byte want = (byte)(GoopWire.RequestWantReplay | GoopDefinitionWant());
            // A receiver whose cut is older than the journal, or one told to start
            // from the host's real cells, asks for the baseline instead of a replay
            // it can no longer follow (plan 7.3).  P0-1: the baseline want bit is
            // rate-limited so a stall cannot turn the host into a snapshot pump.
            if (goopBaselineRequested && GoopBaselineWantAllowed(now)) want |= GoopWire.RequestWantBaseline;
            SendResult result = TrySendWorldPacketToPeer(
                GoopWire.BuildRequest((ushort)myFloor, GoopCut(), want, ProtocolRevision), manualPeer);
            // A baseline-tail request has no holes to wake it again after local backpressure.
            goopRepairPending = result != SendResult.Sent && result != SendResult.BufferConsumed;
            if (goopRepairPending && (want & GoopWire.RequestWantDefinitions) != 0)
            {
                goopDefinitionTableNeed = true;
                if (goopDefinitionAsks > 0) goopDefinitionAsks--;
            }
            // Local acceptance is not coverage. Wait for the next host head;
            // a mixed-version host without announcements gets a slow re-poll.
            if (!goopRepairPending && goopBaselineTailPending && goopUnresolvedOpIds.Count == 0
                && GoopCut() >= goopWatermarkThrough)
                goopRepairNextAt = now + GoopBaselineRepeatSeconds;
            if (goopReplayRequests <= 3 || goopReplayRequests % 10 == 0)
                LogBoth("Goop repair " + goopReplayRequests + " (" + goopRepairReason + "): cut=" + GoopCut()
                    + " expected=" + goopNextExpectedOpId + " unresolved=" + goopUnresolvedOpIds.Count
                    + " gaps=" + goopGapDetected);
            if (!goopRepairPending && goopUnresolvedOpIds.Count == 0) goopRepairReason = "";
        }

        // The covered range is the contiguous prefix, not the newest id: after a
        // refusal the op above it applied fine, but the receiver still needs the
        // refused one, and the host never replays at or below the cut.
        private uint GoopCut()
        {
            // A dropped hole is not in the list. Until the host replaces the
            // terrain, only the proved prefix can be advertised as covered.
            if (goopSnapshotRequired) return (uint)Math.Min(appliedGoopOpPrefix, uint.MaxValue);
            ulong newest = goopCutApplied;
            if (goopUnresolvedOpIds.Count > 0)
            {
                ulong lowest = MinGoopUnresolved();
                newest = lowest > 0 ? lowest - 1UL : 0UL;
            }
            return newest > uint.MaxValue ? uint.MaxValue : (uint)newest;
        }
    }
}
