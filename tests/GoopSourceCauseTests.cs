using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Mono.Cecil;
using UnityEngine;

// Stand-ins exist only for Unity/native object boundaries, the session transport and the
// repair bookkeeping.  The capture postfixes, GoopRecord, BuildGoopOps/RemainingTicks and
// ApplyGoopOp are the *unmodified product members*, extracted from src/EtgMultiplayerGoop.cs
// by tools/extract_product_members.ps1, so this suite exercises the real capture -> wire ->
// apply chain rather than a copy of it.
namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }
    public static class Time { public static float unscaledTime; public static int frameCount; }
}
public struct IntVector2 { public int x, y; public IntVector2(int x, int y) { this.x = x; this.y = y; } }
public static class BraveTime
{
    public static float ScaledTimeSinceStartup { get { return UnityEngine.Time.unscaledTime; } }
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public bool IsLoadingLevel;
}
public class GoopDefinition
{
    public string name = "Green";
    public bool usesLifespan = true;
    public float lifespan = 5f, fadePeriod = 1f;
}
// Mirrors the shipping signatures exactly, optional parameters included, and records every
// native entry with the arguments the product handed it.
public class DeadlyDeadlyGoopManager
{
    public static DeadlyDeadlyGoopManager Current;
    public GoopDefinition goopDefinition = new GoopDefinition();
    public sealed class NativeCall
    {
        public string entry;
        public float ax, ay, bx, by, cx;
        public int sourceId;
        public bool suppressSplashes;
        public int sourceFrameCount;
    }
    public readonly List<NativeCall> Calls = new List<NativeCall>();
    public static DeadlyDeadlyGoopManager GetGoopManagerForGoopType(GoopDefinition d) { return Current; }
    private void Enter(string entry, int sourceId, bool suppressSplashes, int sourceFrameCount,
        float ax, float ay, float bx, float by, float cx)
    {
        NativeCall call = new NativeCall();
        call.entry = entry; call.sourceId = sourceId; call.suppressSplashes = suppressSplashes;
        call.sourceFrameCount = sourceFrameCount;
        call.ax = ax; call.ay = ay; call.bx = bx; call.by = by; call.cx = cx;
        Calls.Add(call);
    }
    // Mirrors the shipping signatures exactly, optional parameters included, records every native
    // entry with the arguments the product handed it, and then invokes the product postfix the way
    // Harmony does after the original body.  Without that second half the capture side would be a
    // copy; with it the chain under test is the real one.
    public void AddGoopCircle(Vector2 center, float radius, int sourceID = -1,
        bool suppressSplashes = false, int sourceFrameCount = -1)
    {
        Enter("AddGoopCircle", sourceID, suppressSplashes, sourceFrameCount, center.x, center.y, radius, 0f, 0f);
        EtgMultiplayer.EtgMultiplayerPlugin.GoopCirclePostfix(this, center, radius, sourceID,
            suppressSplashes);
    }
    public void AddGoopRing(Vector2 center, float minRadius, float maxRadius, int sourceID = -1,
        bool suppressSplashes = false, int sourceFrameCount = -1)
    {
        Enter("AddGoopRing", sourceID, suppressSplashes, sourceFrameCount, center.x, center.y, minRadius, maxRadius, 0f);
        EtgMultiplayer.EtgMultiplayerPlugin.GoopRingPostfix(this, center, minRadius, maxRadius, sourceID,
            suppressSplashes);
    }
    public void AddGoopLine(Vector2 p1, Vector2 p2, float radius)
    {
        Enter("AddGoopLine", -1, false, -1, p1.x, p1.y, p2.x, p2.y, radius);
        EtgMultiplayer.EtgMultiplayerPlugin.GoopLinePostfix(this, p1, p2, radius);
    }
    public void AddGoopRect(Vector2 min, Vector2 max)
    {
        Enter("AddGoopRect", -1, false, -1, min.x, min.y, max.x, max.y, 0f);
        EtgMultiplayer.EtgMultiplayerPlugin.GoopRectPostfix(this, min, max);
    }
    public void RemoveGoopCircle(Vector2 center, float radius)
    {
        Enter("RemoveGoopCircle", -1, false, -1, center.x, center.y, radius, 0f, 0f);
        EtgMultiplayer.EtgMultiplayerPlugin.GoopRemoveCirclePostfix(this, center, radius);
    }
    public void IgniteGoopCircle(Vector2 center, float radius)
    { Enter("IgniteGoopCircle", -1, false, -1, center.x, center.y, radius, 0f, 0f); }
    public void FreezeGoopCircle(Vector2 center, float radius)
    { Enter("FreezeGoopCircle", -1, false, -1, center.x, center.y, radius, 0f, 0f); }
    public void ElectrifyGoopCircle(Vector2 center, float radius)
    { Enter("ElectrifyGoopCircle", -1, false, -1, center.x, center.y, radius, 0f, 0f); }
    public void IgniteGoopLine(Vector2 p1, Vector2 p2, float radius)
    { Enter("IgniteGoopLine", -1, false, -1, p1.x, p1.y, p2.x, p2.y, radius); }
    public void FreezeGoopLine(Vector2 p1, Vector2 p2, float radius)
    { Enter("FreezeGoopLine", -1, false, -1, p1.x, p1.y, p2.x, p2.y, radius); }
    public void ElectrifyGoopLine(Vector2 p1, Vector2 p2, float radius)
    { Enter("ElectrifyGoopLine", -1, false, -1, p1.x, p1.y, p2.x, p2.y, radius); }
}
namespace EtgMultiplayer
{
    // The op record the capture path fills.  Same field names as the product struct.
    public struct GoopOp
    {
        public byte op;
        public ushort definitionIndex;
        public ulong opId;
        public uint tick;
        public uint sourceCauseId;
        public bool suppressSplashes;
        public float recordedAt;
        public float lifespanSeconds;
        public float ax, ay, bx, by, cx;
    }
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = WireProtocol.Revision;
        private static EtgMultiplayerPlugin instance;
        public static EtgMultiplayerPlugin Instance
        {
            get { return instance; }
            set { instance = value; }
        }
        private bool sessionStarted = true, hosting, applyingNetworkGoop;
        private bool goopPrimitiveChanged = true, goopApplyingCreation;
        private int goopPrimitiveDepth;
        private ulong goopApplyingOpId;
        private long goopCellAppliedAdd, goopCellAppliedRemove, goopCellAppliedIgnite,
            goopCellAppliedForceClear, goopCellInjectedForceClearApplied, goopCellInjectedRemoveVerified,
            goopCellInjectedIgniteVerified, goopCellFaults, goopCellRefused;
        private bool GoopNativeCellState(DeadlyDeadlyGoopManager manager, IntVector2 cell, out bool exists, out bool onFire)
        { throw new NotSupportedException(); }
        private bool GoopReplayCellAdd(DeadlyDeadlyGoopManager manager, IntVector2 cell, float fraction) { throw new NotSupportedException(); }
        private bool GoopReplayCellRemove(DeadlyDeadlyGoopManager manager, IntVector2 cell) { throw new NotSupportedException(); }
        private bool GoopReplayCellIgnite(DeadlyDeadlyGoopManager manager, IntVector2 cell) { throw new NotSupportedException(); }
        private bool GoopReplayCellForceClear(int x, int y) { throw new NotSupportedException(); }
        private uint goopHostTick;
        private ulong nextGoopOpId = 1UL;
        private readonly List<GoopOp> goopBatch = new List<GoopOp>();
        private readonly List<GoopOp> goopJournal = new List<GoopOp>();
        private const int GoopJournalCapacity = 512;
        private const int GoopJournalPruneSlack = 64;
        private const int GoopUnresolvedCapacity = 512;
        private const float GoopReplayAgeFloorSeconds = 0.5f;
        private const byte GoopBaselinePhaseIdle = 0;
        private byte clientGoopBaselinePhase = GoopBaselinePhaseIdle;
        private bool goopSnapshotRequired, goopDeferredPrompt;
        private float goopFlushAt = -1f, goopDiagAt;
        // #256: the staged cut's manager-op watermark hook in GoopRecord.
        private bool goopCutCollecting;
        private ulong goopCutApplied, appliedGoopOpPrefix;
        private readonly HashSet<ulong> appliedGoopOpIds = new HashSet<ulong>();
        private readonly List<ulong> goopUnresolvedOpIds = new List<ulong>();
        private readonly HashSet<ulong> appliedIds = new HashSet<ulong>();
        // #253 fixture boundaries retained from the pre-#256 extraction: the counters the
        // extracted members reference but this suite does not drive.
        private long goopExpiredDistinctIds;
        private void NoteGoopCutManagerOp(object manager, ulong opId) { }
        private void NoteGoopDefinitionNeed() { }
        private readonly HashSet<ulong> settledIds = new HashSet<ulong>();
        private readonly HashSet<ulong> notedHoles = new HashSet<ulong>();
        private readonly List<string> log = new List<string>();
        private long goopStamps, goopDefinitionOverflow, goopExpiredReplayRejects, goopReplayDuplicates,
            goopUnknownDefinitions, goopOpsDeferredWhileLoading, goopMissingManagerRejects,
            goopUnknownOpKindRejects, goopSourceCauseZeroCaptured, goopSourceCauseReplays, goopCauseFormUnknowns,
            goopUnresolvedDuplicateLogs, goopReplayAgedCells, goopReplayAgedOps, goopLocalAuthorRejects;
        private ushort GoopDefinitionIndexFor(GoopDefinition definition) { return 0; }
        private void LogBoth(string text) { log.Add(text); }
        private static GoopDefinition GoopDefinitionByIndex(ushort index)
        {
            return index == 0 ? new GoopDefinition() : null;
        }
        private bool IsGoopOpApplied(ulong opId) { return appliedIds.Contains(opId); }
        private void MarkGoopOpApplied(ulong opId) { appliedIds.Add(opId); }
        private void SettleGoopOp(ulong opId) { settledIds.Add(opId); }
        private void NoteGoopUnresolved(ulong opId, bool stamped) { notedHoles.Add(opId); }
        private uint GoopCut() { return goopUnresolvedOpIds.Count == 0 ? 0u : 0u; }
        private void RequestGoopReplay(string reason) { }
        private void GoopAgeReplayedOp(GoopDefinition definition, DeadlyDeadlyGoopManager manager,
            GoopOpWire op, bool replay = true, float queueDwell = 0f) { goopReplayAgedOpCalls++; }
        private int goopReplayAgedOpCalls;

        private static int checks, failures;
        private static readonly List<string> failedNames = new List<string>();
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) { failures++; failedNames.Add(name); }
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
            // Unbuffered: a crash mid-suite must still leave the checks that already ran, or a
            // mutation that made the fixture throw would look like a killed assertion.
            Console.Out.Flush();
        }
        private static void CheckEqual(object expected, object actual, string name)
        {
            Check(Equals(expected, actual), name + " expected=" + expected + " actual=" + actual);
        }

        // ---- capture -> wire ---------------------------------------------------
        private static EtgMultiplayerPlugin Host()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Instance = plugin;
            plugin.hosting = true;
            plugin.sessionStarted = true;
            GameManager.Instance.IsLoadingLevel = false;
            DeadlyDeadlyGoopManager.Current = new DeadlyDeadlyGoopManager();
            return plugin;
        }
        private static byte[] WireOf(EtgMultiplayerPlugin plugin, bool replay)
        {
            return plugin.BuildGoopOps(plugin.goopBatch, 0, plugin.goopBatch.Count, 7u, replay);
        }
        private static List<GoopOpWire> Decode(byte[] packet)
        {
            uint sequence;
            List<GoopOpWire> ops;
            GoopWireError error;
            bool ok = GoopWire.TryReadOps(packet, ProtocolRevision, 1, out sequence, out ops, out error);
            if (!ok) throw new Exception("wire rejected the captured batch: " + error);
            return ops;
        }

        private static void CaptureCases()
        {
            // The only computed cause in the build: Random.Range(1, 1000) taken by
            // TimedAddGoopCircle_CR, whose AddGoopRing calls carry it.
            EtgMultiplayerPlugin plugin = Host();
            DeadlyDeadlyGoopManager.Current.AddGoopRing(new Vector2(4f, 5f), 1f, 3f, 777, false, 100);
            List<GoopOpWire> ops = Decode(WireOf(plugin, false));
            CheckEqual(1, ops.Count, "capture-ring-count");
            CheckEqual(777, unchecked((int)ops[0].sourceCauseId), "capture-ring-real-cause");
            CheckEqual(GoopWire.CauseFormExact,
                WireOf(plugin, false)[GoopWire.OpsHeaderSize + GoopWire.OpCauseFormOffset],
                "capture-record-is-marked-exact");

            // Every other call site passes the -1 literal.  It must survive as -1: the native
            // splash gate reads `lastSourceID < 0` as "unknown cause, splash anyway", so a 0
            // would claim a known cause the host never had.
            plugin = Host();
            DeadlyDeadlyGoopManager.Current.AddGoopCircle(new Vector2(1f, 2f), 2.5f, -1, false, 100);
            ops = Decode(WireOf(plugin, false));
            CheckEqual(-1, unchecked((int)ops[0].sourceCauseId), "capture-circle-none-cause");
            CheckEqual(uint.MaxValue, ops[0].sourceCauseId, "capture-none-bits");

            // Shaping entries with no source parameter at all: the native body passes -1.
            plugin = Host();
            DeadlyDeadlyGoopManager.Current.AddGoopLine(new Vector2(0f, 0f), new Vector2(9f, 9f), 1f);
            DeadlyDeadlyGoopManager.Current.AddGoopRect(new Vector2(0f, 0f), new Vector2(4f, 4f));
            DeadlyDeadlyGoopManager.Current.RemoveGoopCircle(new Vector2(3f, 3f), 2f);
            ops = Decode(WireOf(plugin, false));
            CheckEqual(3, ops.Count, "capture-shapeless-count");
            for (int i = 0; i < ops.Count; i++)
                CheckEqual(-1, unchecked((int)ops[i].sourceCauseId), "capture-shapeless-none-" + i);

            // A cause that really is 0 is legal and is counted, not absorbed: the marker byte is
            // what keeps it distinct from a pre-fix sender, so nothing has to be approximated.
            plugin = Host();
            DeadlyDeadlyGoopManager.Current.AddGoopCircle(new Vector2(0f, 0f), 1f, 0, false, 100);
            CheckEqual(1L, plugin.goopSourceCauseZeroCaptured, "capture-zero-cause-counted");
            ops = Decode(WireOf(plugin, false));
            CheckEqual(0, unchecked((int)ops[0].sourceCauseId), "capture-real-zero-survives");

            // Division of labour: the captured cause must be the one the native entry received,
            // not a value the postfix invented.
            plugin = Host();
            DeadlyDeadlyGoopManager.Current.AddGoopCircle(new Vector2(0f, 0f), 1f, 12345, false, 100);
            CheckEqual(12345, DeadlyDeadlyGoopManager.Current.Calls[0].sourceId,
                "capture-observes-native-argument");
            ops = Decode(WireOf(plugin, false));
            CheckEqual(12345, unchecked((int)ops[0].sourceCauseId), "capture-matches-native-argument");

            // The same division of labour for the splash argument, which the host really varies:
            // SlaughterRoom passes true (IL_020D `ldc.i4.1`) and GoopDoer forwards its own field.
            plugin = Host();
            DeadlyDeadlyGoopManager.Current.AddGoopCircle(new Vector2(0f, 0f), 1f, 5, true, 100);
            CheckEqual(true, DeadlyDeadlyGoopManager.Current.Calls[0].suppressSplashes,
                "capture-observes-native-splash-argument");
            ops = Decode(WireOf(plugin, false));
            CheckEqual(true, ops[0].suppressSplashes, "capture-carries-splash-argument");
            CheckEqual(5, unchecked((int)ops[0].sourceCauseId), "capture-splash-keeps-native-cause");

            plugin = Host();
            DeadlyDeadlyGoopManager.Current.AddGoopRing(new Vector2(0f, 0f), 1f, 3f, 9, true, 100);
            ops = Decode(WireOf(plugin, false));
            CheckEqual(true, ops[0].suppressSplashes, "capture-carries-ring-splash-argument");
            CheckEqual(9, unchecked((int)ops[0].sourceCauseId), "capture-ring-splash-keeps-native-cause");

            // Shaping entries have no splash argument of their own: their bodies never suppress.
            plugin = Host();
            DeadlyDeadlyGoopManager.Current.AddGoopLine(new Vector2(0f, 0f), new Vector2(1f, 1f), 1f);
            DeadlyDeadlyGoopManager.Current.RemoveGoopCircle(new Vector2(0f, 0f), 1f);
            ops = Decode(WireOf(plugin, false));
            for (int i = 0; i < ops.Count; i++)
                CheckEqual(false, ops[i].suppressSplashes, "capture-sourceless-does-not-suppress-" + i);
        }

        // ---- wire -> apply -----------------------------------------------------
        private static ulong nextOpId = 1UL;
        private static GoopOpWire Op(byte kind, uint cause, float ax, float ay, float bx, float by, float cx, bool suppressSplashes = false)
        {
            GoopOpWire op = new GoopOpWire();
            // A distinct id per op: re-applying the same id is the receiver's duplicate rule, not
            // the cause rule this suite is about, and conflating them would hide both.
            op.opId = nextOpId++; op.tick = 10; op.remainingTicks = 120; op.definitionIndex = 0;
            op.sourceCauseId = cause; op.suppressSplashes = suppressSplashes; op.kind = kind;
            op.ax = ax; op.ay = ay; op.bx = bx; op.by = by; op.cx = cx;
            return op;
        }
        private static EtgMultiplayerPlugin Client()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Instance = plugin;
            plugin.hosting = false;
            plugin.sessionStarted = true;
            GameManager.Instance.IsLoadingLevel = false;
            DeadlyDeadlyGoopManager.Current = new DeadlyDeadlyGoopManager();
            return plugin;
        }
        private static void ApplyCases()
        {
            EtgMultiplayerPlugin plugin = Client();
            bool repairable;
            bool ok = plugin.ApplyGoopOp(Op(GoopWire.OpRing, GoopWire.EncodeSourceCause(777),
                4f, 5f, 1f, 3f, 0f), false, out repairable);
            Check(ok, "apply-ring-ok");
            CheckEqual(1, DeadlyDeadlyGoopManager.Current.Calls.Count, "apply-ring-native-entries");
            DeadlyDeadlyGoopManager.NativeCall call = DeadlyDeadlyGoopManager.Current.Calls[0];
            CheckEqual("AddGoopRing", call.entry, "apply-ring-native-entry");
            CheckEqual(777, call.sourceId, "apply-ring-real-cause-reaches-native");
            CheckEqual(false, call.suppressSplashes, "apply-ring-splashes-not-suppressed");
            CheckEqual(-1, call.sourceFrameCount, "apply-ring-frame-is-the-current-frame-sentinel");
            // The replay re-enters the native entry, so its own postfix is reached too; the
            // controlled scope must keep it from being re-published as a fresh capture.
            CheckEqual(0, plugin.goopBatch.Count, "apply-is-not-re-published");

            plugin = Client();
            ok = plugin.ApplyGoopOp(Op(GoopWire.OpCircle, GoopWire.EncodeSourceCause(-1),
                1f, 2f, 2.5f, 0f, 0f), false, out repairable);
            Check(ok, "apply-circle-ok");
            call = DeadlyDeadlyGoopManager.Current.Calls[0];
            CheckEqual("AddGoopCircle", call.entry, "apply-circle-native-entry");
            CheckEqual(-1, call.sourceId, "apply-circle-none-stays-none");
            CheckEqual(-1, call.sourceFrameCount, "apply-circle-frame-sentinel");

            // The same cause twice is what the native layer dedups on: the receiver must hand
            // over the same token both times or the dedup can never fire.
            plugin = Client();
            plugin.ApplyGoopOp(Op(GoopWire.OpCircle, GoopWire.EncodeSourceCause(777), 1f, 1f, 2f, 0f, 0f),
                false, out repairable);
            plugin.ApplyGoopOp(Op(GoopWire.OpCircle, GoopWire.EncodeSourceCause(777), 1f, 1f, 2f, 0f, 0f),
                false, out repairable);
            CheckEqual(2, DeadlyDeadlyGoopManager.Current.Calls.Count, "apply-repeat-native-entries");
            CheckEqual(777, DeadlyDeadlyGoopManager.Current.Calls[0].sourceId, "apply-repeat-first-cause");
            CheckEqual(777, DeadlyDeadlyGoopManager.Current.Calls[1].sourceId, "apply-repeat-second-cause");

            // Distinct causes must stay distinct, or an unrelated source would be mistaken for
            // a repeat of the previous one.
            plugin = Client();
            plugin.ApplyGoopOp(Op(GoopWire.OpCircle, GoopWire.EncodeSourceCause(11), 1f, 1f, 2f, 0f, 0f),
                false, out repairable);
            plugin.ApplyGoopOp(Op(GoopWire.OpCircle, GoopWire.EncodeSourceCause(12), 1f, 1f, 2f, 0f, 0f),
                false, out repairable);
            Check(DeadlyDeadlyGoopManager.Current.Calls[0].sourceId
                != DeadlyDeadlyGoopManager.Current.Calls[1].sourceId, "apply-distinct-causes-stay-distinct");

            // A replayed op also decays through the same entry; the cause must ride along.
            plugin = Client();
            ok = plugin.ApplyGoopOp(Op(GoopWire.OpRing, GoopWire.EncodeSourceCause(999), 4f, 5f, 1f, 3f, 0f),
                true, out repairable);
            Check(ok && DeadlyDeadlyGoopManager.Current.Calls[0].sourceId == 999, "apply-replay-keeps-cause");
            Check(plugin.goopReplayAgedOpCalls == 1, "apply-replay-ageing-still-runs");

            // Kinds whose native body hard-codes -1 must not acquire a cause from the wire.
            foreach (byte kind in new byte[] { GoopWire.OpLine, GoopWire.OpRect, GoopWire.OpRemoveCircle })
            {
                plugin = Client();
                plugin.ApplyGoopOp(Op(kind, GoopWire.EncodeSourceCause(777), 1f, 2f, 3f, 4f, 2f),
                    false, out repairable);
                CheckEqual(-1, DeadlyDeadlyGoopManager.Current.Calls[0].sourceId,
                    "apply-sourceless-kind-ignores-wire-cause-" + kind);
            }
        }

        // ---- compatibility -----------------------------------------------------
        private static void CompatibilityCases()
        {
            // The whole int32 domain round-trips exactly, 0 included.  Narrowing 0 would be
            // substituting a rule for the synchronization, so the form lives in the record's spare
            // byte instead of in a reserved value.
            foreach (int cause in new int[] { 0, -1, 1, -2, 777, int.MinValue, int.MaxValue })
            {
                byte[] exact = GoopWire.BuildOps(
                    new List<GoopOpWire> { Op(GoopWire.OpCircle, GoopWire.EncodeSourceCause(cause), 1f, 1f, 2f, 0f, 0f) },
                    1u, 10u, false, ProtocolRevision);
                CheckEqual(GoopWire.CauseFormExact, exact[GoopWire.OpsHeaderSize + GoopWire.OpCauseFormOffset],
                    "exact-marker-" + cause);
                CheckEqual(cause, unchecked((int)Decode(exact)[0].sourceCauseId), "exact-roundtrip-" + cause);
            }

            // A packet from a sender that predates the byte.  What such a packet really did: the
            // old receiver never read the cause word at all - it replayed through the two-argument
            // AddGoopCircle/AddGoopRing overloads, whose native default is -1.  So *whatever* word
            // a legacy record carries, the replay must be "no known cause".  Letting a non-zero
            // legacy word through would hand the sender a causality it never expressed.
            GoopWireError legacyError;
            foreach (int word in new int[] { 0, 4242, -7, int.MinValue, int.MaxValue })
            {
                byte[] legacy = GoopWire.BuildOps(
                    new List<GoopOpWire> { Op(GoopWire.OpCircle, GoopWire.EncodeSourceCause(word), 1f, 1f, 2f, 0f, 0f) },
                    1u, 10u, false, ProtocolRevision);
                legacy[GoopWire.OpsHeaderSize + GoopWire.OpCauseFormOffset] = GoopWire.CauseFormLegacy;
                Check(GoopWire.ValidateOps(legacy, ProtocolRevision, null, out legacyError),
                    "legacy-packet-still-valid-" + word + " error=" + legacyError);
                GoopOpWire back = Decode(legacy)[0];
                CheckEqual(-1, unchecked((int)back.sourceCauseId), "legacy-word-decodes-to-none-" + word);
                CheckEqual(false, back.suppressSplashes, "legacy-word-does-not-suppress-" + word);
                CheckEqual(false, back.causeFormUnknown, "legacy-word-is-a-known-form-" + word);
                // A legacy packet is the pre-fix behaviour end to end: the native entry sees -1.
                EtgMultiplayerPlugin legacyPlugin = Client();
                bool legacyRepairable;
                legacyPlugin.ApplyGoopOp(back, false, out legacyRepairable);
                CheckEqual(-1, DeadlyDeadlyGoopManager.Current.Calls[0].sourceId,
                    "legacy-word-reaches-native-as-none-" + word);
                CheckEqual(false, DeadlyDeadlyGoopManager.Current.Calls[0].suppressSplashes,
                    "legacy-word-reaches-native-unsuppressed-" + word);
            }

            // An unknown form byte is not a synonym for exact: it must never smuggle a word in as a
            // real cause.  It is read as the legacy behaviour (nothing recorded) and counted, so an
            // unrecognised sender is visible instead of silently trusted.
            foreach (byte form in new byte[] { 0x01, 0x25, 0x40, 0x5A, 0xA6, 0xA4, 0xC5, 0xFF })
            {
                byte[] unknown = GoopWire.BuildOps(
                    new List<GoopOpWire> { Op(GoopWire.OpCircle, GoopWire.EncodeSourceCause(4242), 1f, 1f, 2f, 0f, 0f) },
                    1u, 10u, false, ProtocolRevision);
                unknown[GoopWire.OpsHeaderSize + GoopWire.OpCauseFormOffset] = form;
                Check(GoopWire.ValidateOps(unknown, ProtocolRevision, null, out legacyError),
                    "unknown-form-still-valid-" + form + " error=" + legacyError);
                GoopOpWire back = Decode(unknown)[0];
                CheckEqual(-1, unchecked((int)back.sourceCauseId), "unknown-form-is-not-exact-" + form);
                CheckEqual(false, back.suppressSplashes, "unknown-form-does-not-suppress-" + form);
                CheckEqual(true, back.causeFormUnknown, "unknown-form-is-counted-" + form);
                EtgMultiplayerPlugin unknownPlugin = Client();
                bool unknownRepairable;
                unknownPlugin.ApplyGoopOp(back, false, out unknownRepairable);
                CheckEqual(-1, DeadlyDeadlyGoopManager.Current.Calls[0].sourceId,
                    "unknown-form-reaches-native-as-none-" + form);
                CheckEqual(1L, unknownPlugin.goopCauseFormUnknowns, "unknown-form-is-reported-" + form);
            }

            // The splash bit rides the same byte and is only meaningful on an exact form, because a
            // sender that predates the byte never suppressed anything.
            foreach (byte splashKind in new byte[] { GoopWire.OpCircle, GoopWire.OpRing })
            foreach (bool suppress in new bool[] { false, true })
            {
                GoopOpWire shape = splashKind == GoopWire.OpCircle
                    ? Op(GoopWire.OpCircle, GoopWire.EncodeSourceCause(777), 0f, 0f, 1f, 0f, 0f, suppress)
                    : Op(GoopWire.OpRing, GoopWire.EncodeSourceCause(777), 0f, 0f, 1f, 3f, 0f, suppress);
                byte[] carried = GoopWire.BuildOps(new List<GoopOpWire> { shape },
                    1u, 10u, false, ProtocolRevision);
                CheckEqual((byte)(GoopWire.CauseFormExact | (suppress ? GoopWire.CauseFormSplashBit : 0)),
                    carried[GoopWire.OpsHeaderSize + GoopWire.OpCauseFormOffset],
                    "splash-bit-form-" + splashKind + "-" + suppress);
                GoopOpWire back = Decode(carried)[0];
                CheckEqual(suppress, back.suppressSplashes, "splash-bit-roundtrip-" + splashKind + "-" + suppress);
                CheckEqual(777, unchecked((int)back.sourceCauseId), "splash-bit-keeps-the-cause-" + splashKind + "-" + suppress);
                EtgMultiplayerPlugin splashPlugin = Client();
                bool splashRepairable;
                splashPlugin.ApplyGoopOp(back, false, out splashRepairable);
                CheckEqual(suppress, DeadlyDeadlyGoopManager.Current.Calls[0].suppressSplashes,
                    "host-splash-argument-reaches-native-" + splashKind + "-" + suppress);
                CheckEqual(777, DeadlyDeadlyGoopManager.Current.Calls[0].sourceId,
                    "host-cause-reaches-native-with-splash-bit-" + splashKind + "-" + suppress);
            }

            EtgMultiplayerPlugin plugin = Client();
            bool repairable;
            bool zeroApplied = plugin.ApplyGoopOp(
                Op(GoopWire.OpCircle, GoopWire.EncodeSourceCause(0), 1f, 1f, 2f, 0f, 0f), false, out repairable);
            Check(zeroApplied && DeadlyDeadlyGoopManager.Current.Calls.Count == 1,
                "real-zero-op-reaches-the-native-entry calls=" + DeadlyDeadlyGoopManager.Current.Calls.Count);
            CheckEqual(0, DeadlyDeadlyGoopManager.Current.Calls[0].sourceId, "real-zero-reaches-native");
            CheckEqual(1L, plugin.goopSourceCauseReplays, "known-cause-replay-is-counted");

            plugin = Client();
            plugin.ApplyGoopOp(Op(GoopWire.OpCircle, GoopWire.EncodeSourceCause(-1), 1f, 1f, 2f, 0f, 0f),
                false, out repairable);
            CheckEqual(-1, DeadlyDeadlyGoopManager.Current.Calls[0].sourceId, "none-cause-reaches-native");
            CheckEqual(0L, plugin.goopSourceCauseReplays, "none-cause-is-not-counted-as-known");

            plugin = Client();
            plugin.ApplyGoopOp(Op(GoopWire.OpCircle, GoopWire.EncodeSourceCause(int.MinValue), 1f, 1f, 2f, 0f, 0f),
                false, out repairable);
            CheckEqual(int.MinValue, DeadlyDeadlyGoopManager.Current.Calls[0].sourceId, "int-min-reaches-native");

            // Bytes on the wire are untouched by that: an old receiver reading a new packet
            // sees 0xFFFFFFFF where it used to see 0, and its own decode is a plain int cast.
            byte[] packet = GoopWire.BuildOps(
                new List<GoopOpWire> { Op(GoopWire.OpCircle, GoopWire.EncodeSourceCause(-1), 1f, 1f, 2f, 0f, 0f) },
                1u, 10u, false, ProtocolRevision);
            uint raw = GoopWire.ReadUInt32(packet, GoopWire.OpsHeaderSize + 18);
            CheckEqual(uint.MaxValue, raw, "wire-cause-offset-and-bits-unchanged");
            // The field lives where the pre-fix record already put it: no offset, no record size
            // and no revision change, so a peer on the same protocol revision still frames it.
            CheckEqual(44, GoopWire.OpRecordSize, "wire-record-size-unchanged");
            CheckEqual(16, GoopWire.OpsHeaderSize, "wire-header-size-unchanged");
            byte[] second = GoopWire.BuildOps(
                new List<GoopOpWire> { Op(GoopWire.OpCircle, GoopWire.EncodeSourceCause(4242), 1f, 1f, 2f, 0f, 0f) },
                1u, 10u, false, ProtocolRevision);
            CheckEqual(4242, unchecked((int)GoopWire.ReadUInt32(second, GoopWire.OpsHeaderSize + 18)),
                "wire-cause-roundtrips-through-the-existing-field");
            // The marker rides the record's previously unwritten byte, so the record stays 44 bytes
            // and a peer on the same protocol revision still frames every packet identically.
            CheckEqual(GoopWire.CauseFormExact,
                second[GoopWire.OpsHeaderSize + GoopWire.OpCauseFormOffset], "wire-cause-form-byte-written");

            // The settle path carries a whole missing-remaining-ticks batch.  Its cause field is
            // never decoded because the receiver returns on the sentinel first, so a new build's
            // marker value is free - but it must still validate and still stop before the entry.
            byte[] markers = GoopWire.BuildSettleMarkers(40u, 3, 9u, 10u, ProtocolRevision);
            GoopWireError error;
            Check(GoopWire.ValidateOps(markers, ProtocolRevision, null, out error),
                "settle-markers-still-validate error=" + error);
            uint sequence;
            List<GoopOpWire> settleOps;
            Check(GoopWire.TryReadOps(markers, ProtocolRevision, null, out sequence, out settleOps, out error)
                && settleOps.Count == 3, "settle-markers-still-decode");
            plugin = Client();
            for (int i = 0; i < settleOps.Count; i++)
            {
                bool repair;
                bool appliedOp = plugin.ApplyGoopOp(settleOps[i], true, out repair);
                Check(!appliedOp, "settle-marker-not-applied-" + i);
            }
            CheckEqual(0, DeadlyDeadlyGoopManager.Current.Calls.Count,
                "settle-markers-never-reach-a-native-entry");
            CheckEqual(3, plugin.settledIds.Count, "settle-markers-still-settle");

            // An expired replay is terminal in the same way.
            plugin = Client();
            GoopOpWire expired = Op(GoopWire.OpCircle, GoopWire.EncodeSourceCause(-1), 1f, 1f, 2f, 0f, 0f);
            expired.remainingTicks = GoopWire.MissingRemainingTicks;
            bool expiredRepair;
            Check(!plugin.ApplyGoopOp(expired, true, out expiredRepair), "expired-replay-still-refused");
            CheckEqual(0, DeadlyDeadlyGoopManager.Current.Calls.Count,
                "expired-replay-never-reaches-a-native-entry");

            // The validator must not start policing the cause field: every int32 is legal.
            foreach (uint cause in new uint[] { 0u, 1u, 999u, 0x7FFFFFFFu, 0x80000000u, uint.MaxValue })
            {
                byte[] single = GoopWire.BuildOps(
                    new List<GoopOpWire> { Op(GoopWire.OpCircle, cause, 1f, 1f, 2f, 0f, 0f) },
                    1u, 10u, false, ProtocolRevision);
                Check(GoopWire.ValidateOps(single, ProtocolRevision, 1, out error),
                    "validator-accepts-cause-" + cause + " error=" + error);
            }
        }

        // ---- the shipping assembly ---------------------------------------------
        // Binds every claim above to the real DLL: the defaults, and the fact that
        // lastSourceID/frameGooped are consumed nowhere but AddGoopedPosition.
        private static void NativeContract(string path)
        {
            using (AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(path))
            {
                TypeDefinition manager = assembly.MainModule.GetType("DeadlyDeadlyGoopManager");
                Check(manager != null, "native-manager-present");
                TypeDefinition data = manager.NestedTypes.FirstOrDefault(t => t.Name == "GoopPositionData");
                Check(data != null, "native-position-data-present");
                Check(data.Fields.Any(f => f.Name == "lastSourceID" && f.FieldType.FullName == "System.Int32"),
                    "native-lastSourceID-is-signed-int32");
                Check(data.Fields.Any(f => f.Name == "frameGooped" && f.FieldType.FullName == "System.Int32"),
                    "native-frameGooped-is-signed-int32");

                foreach (string name in new string[] { "AddGoopCircle", "AddGoopRing", "AddGoopedPosition" })
                {
                    MethodDefinition method = manager.Methods.FirstOrDefault(m => m.Name == name);
                    Check(method != null, "native-entry-present-" + name);
                    if (method == null) continue;
                    ParameterDefinition cause = method.Parameters.FirstOrDefault(p => p.Name == "sourceID"
                        || p.Name == "sourceId");
                    ParameterDefinition frame = method.Parameters.FirstOrDefault(p => p.Name == "sourceFrameCount");
                    Check(cause != null && cause.ParameterType.FullName == "System.Int32",
                        name + "-takes-a-signed-source-parameter");
                    Check(frame != null && frame.ParameterType.FullName == "System.Int32",
                        name + "-takes-a-signed-frame-parameter");
                }
                MethodDefinition add = manager.Methods.FirstOrDefault(m => m.Name == "AddGoopedPosition");
                Check(add != null, "native-addposition-present");
                if (add == null) return;
                bool order = add.Parameters.Count == 5
                    && add.Parameters[0].Name == "pos" && add.Parameters[1].Name == "radiusFraction"
                    && add.Parameters[2].Name == "suppressSplashes";
                Check(order, "native-addposition-parameter-order count=" + add.Parameters.Count);
                bool last = add.Parameters.Count == 5
                    && (add.Parameters[3].Name == "sourceId" || add.Parameters[3].Name == "sourceID")
                    && add.Parameters[4].Name == "sourceFrameCount";
                Check(last, "native-addposition-cause-parameters-last");

                // The -1 defaults are the whole reason a live op may leave the cause alone.
                foreach (string name in new string[] { "AddGoopCircle", "AddGoopRing" })
                {
                    MethodDefinition method = manager.Methods.First(m => m.Name == name);
                    ParameterDefinition cause = method.Parameters.First(p => p.Name == "sourceID");
                    ParameterDefinition frame = method.Parameters.First(p => p.Name == "sourceFrameCount");
                    Check(cause.HasDefault && cause.Constant != null && Convert.ToInt32(cause.Constant) == -1,
                        name + "-source-default-is-minus-one");
                    Check(frame.HasDefault && frame.Constant != null && Convert.ToInt32(frame.Constant) == -1,
                        name + "-frame-default-is-minus-one");
                }

                // AddGoopLine / AddGoopRect have no source parameter, so their bodies are the
                // evidence that -1 is what the host really stamped on those cells.
                foreach (string name in new string[] { "AddGoopLine", "AddGoopRect" })
                {
                    MethodDefinition method = manager.Methods.First(m => m.Name == name);
                    Check(!method.Parameters.Any(p => p.Name == "sourceID"), name + "-has-no-source-parameter");
                    var minusOnes = method.Body.Instructions
                        .Where(i => i.OpCode == Mono.Cecil.Cil.OpCodes.Ldc_I4_M1).ToArray();
                    Check(minusOnes.Length >= 2, name + "-body-passes-minus-one-literals");
                }

                // Every read of the two fields lives inside AddGoopedPosition; a scan of the whole
                // module is what makes "not an owner reference" a fact instead of a guess.  The
                // nested constructor is allowed to *initialise* them - that is the record being
                // born - but nothing anywhere may act on them.
                var outside = new List<string>();
                foreach (TypeDefinition type in assembly.MainModule.Types)
                    CollectOutside(type, outside);
                Check(outside.Count == 0, "native-cause-fields-read-only-in-addposition: "
                    + string.Join(", ", outside.ToArray()));

                // Inside AddGoopedPosition the two comparisons the fix depends on must exist.
                Mono.Cecil.Cil.Instruction[] instructions = add.Body.Instructions.ToArray();
                Check(HasFieldAccess(instructions, Mono.Cecil.Cil.OpCodes.Ldfld, "lastSourceID"),
                    "native-reads-lastSourceID");
                Check(HasFieldAccess(instructions, Mono.Cecil.Cil.OpCodes.Stfld, "lastSourceID"),
                    "native-writes-lastSourceID");
                Check(HasFieldAccess(instructions, Mono.Cecil.Cil.OpCodes.Stfld, "frameGooped"),
                    "native-writes-frameGooped");
                Check(instructions.Any(i => i.OpCode == Mono.Cecil.Cil.OpCodes.Beq), "native-has-source-equality-gate");
                Check(instructions.Any(i => i.OpCode == Mono.Cecil.Cil.OpCodes.Blt), "native-has-source-sign-gate");
                Check(instructions.Any(i => i.OpCode == Mono.Cecil.Cil.OpCodes.Ldc_I4_M1
                    && i.Next != null && i.Next.OpCode == Mono.Cecil.Cil.OpCodes.Beq),
                    "native-frame-sentinel-compared-to-minus-one");
            }
        }
        private static bool HasFieldAccess(Mono.Cecil.Cil.Instruction[] instructions,
            Mono.Cecil.Cil.OpCode opcode, string field)
        {
            for (int i = 0; i < instructions.Length; i++)
            {
                if (instructions[i].OpCode != opcode) continue;
                FieldReference reference = instructions[i].Operand as FieldReference;
                if (reference != null && reference.Name == field) return true;
            }
            return false;
        }
        private static void CollectOutside(TypeDefinition type, List<string> outside)
        {
            foreach (MethodDefinition method in type.Methods)
            {
                if (!method.HasBody) continue;
                bool isAdd = type.Name == "DeadlyDeadlyGoopManager" && method.Name == "AddGoopedPosition";
                foreach (var instruction in method.Body.Instructions)
                {
                    FieldReference field = instruction.Operand as FieldReference;
                    if (field == null) continue;
                    if (field.Name != "lastSourceID" && field.Name != "frameGooped") continue;
                    // A read anywhere else would be another system acting on the cause token, which
                    // is the claim being checked.  A write elsewhere is only legal as the nested
                    // record's own construction.
                    bool isBirthWrite = instruction.OpCode == Mono.Cecil.Cil.OpCodes.Stfld
                        && method.IsConstructor;
                    if (isAdd || isBirthWrite) continue;
                    outside.Add(type.Name + "." + method.Name + ":" + instruction.OpCode.Name);
                }
            }
            foreach (TypeDefinition nested in type.NestedTypes) CollectOutside(nested, outside);
        }

        public static int Main(string[] args)
        {
            // The fixture runs under the legacy CLR where an unformattable exception would take
            // the whole process down without a message; report the type and message by hand so a
            // failure is diagnosable instead of silent.
            try
            {
                Console.WriteLine("GOOP_SOURCE_CAUSE_START");
                Console.Out.Flush();
                NativeContract(args[0]);
                CaptureCases();
                ApplyCases();
                CompatibilityCases();
            }
            catch (Exception exception)
            {
                Console.WriteLine("CRASH " + exception.GetType().FullName + ": " + exception.Message);
                Console.Out.Flush();
                return 2;
            }
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures
                + " nativeUnityExecution=false realCaptureWireApply=true"
                + (failedNames.Count == 0 ? "" : " failed=" + string.Join(",", failedNames.ToArray())));
            Console.Out.Flush();
            return failures == 0 ? 0 : 1;
        }
    }
}
